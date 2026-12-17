using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AetherLove.Services;
using AetherLove.Services.Localization;
using AetherLove.Shared.Assets;
using AetherLove.Shared.VenueGames;
using AetherLove.UI;
using AetherOS.Apps.VenueGames.Engine;
using AetherOS.Apps.VenueGames.Games;
using AetherOS.Apps.VenueGames.Screens;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace AetherOS.Apps.VenueGames;

/// <summary>Venue Games, proof of concept: the host runs chat roll games (Death Roll, Coin Flip, Higher or
/// Lower, Russian Roulette, Battle Royale) from the phone while players roll in chat, with or without the app.
/// Another player's app spots a game's start line in chat, offers to join, and follows the game from the chat.
/// Usage events go to the server when it is reachable; nothing waits on it.</summary>
public sealed partial class VenueGamesApp : IAetherApp
{
    private const int RecentRollCap = 12;
    private const string InviteTag = "venuegames:invite";
    private const string BlackjackCode = "BJ";

    /// <summary>How long a channel stays claimed after its game's last tagged line, for a host who walked away
    /// without posting a result.</summary>
    private static readonly TimeSpan ClaimQuiet = TimeSpan.FromMinutes(15);

    private enum View
    {
        Home,
        Table,
        Helper,
        ChatCheck,
        Blackjack,
        Bingo,
        Poker,
    }

    private readonly Func<string> _name;
    private readonly IVenueGamesHost _host;
    private readonly IOsShell _shell;
    private readonly UsageReporter _usage;
    private readonly List<Table> _tables;
    private readonly List<ChatRoll> _recent = new();
    private readonly HomeScreen _home;
    private readonly SetupScreen _setup;
    private readonly PlayScreen _play;
    private readonly HelperScreen _helper;
    private readonly ChatCheckScreen _chatCheck;
    private readonly BlackjackScreen _blackjack;
    private readonly BingoScreen _bingo;
    private readonly object _inviteLock = new();
    private View _view = View.Home;
    private Table? _active;
    private bool _setupOverflows;
    private bool _setupHasMore;
    private Table? _followed;
    private Invite? _invite;
    private VenueJoinSource _joinVia;
    private float _invitePanelH;

    /// <summary>The game that owns each shared channel: the first start line seen there, until its host posts a
    /// result or goes quiet. Chat reaches every phone in the same order, so every phone agrees who was first.
    /// Guarded by the invite lock.</summary>
    private readonly Dictionary<GameChannel, (string Host, DateTime LastUtc)> _claims = new();

    /// <summary>Set on the chat thread when this phone's own start line arrived after another host had claimed
    /// the channel; the draw thread stops the game and says why. Guarded by the invite lock.</summary>
    private string? _beatenBy;

    /// <summary>Another host's game, read from their start line, with everything seen since so a join can
    /// catch up. Guarded by the invite lock: the chat thread fills it and the draw thread reads it.</summary>
    private sealed class Invite(string code, string title, string descriptor, string host, string? hostWorld,
                                IReadOnlyList<string> players, string startBody, string? firstName, DateTime postedUtc,
                                GameChannel channel, bool open)
    {
        internal string Code { get; } = code;
        internal string Title { get; } = title;
        internal string Descriptor { get; } = descriptor;
        internal string Host { get; } = host;
        internal string? HostWorld { get; } = hostWorld;
        internal IReadOnlyList<string> Players { get; } = players;
        internal string StartBody { get; } = startBody;
        internal string? FirstName { get; } = firstName;
        internal DateTime PostedUtc { get; } = postedUtc;
        internal GameChannel Channel { get; } = channel;

        /// <summary>An open game (Battle Royale): anyone may join by rolling in round 1.</summary>
        internal bool Open { get; } = open;

        internal List<ChatLine> Lines { get; } = new();
        internal List<ChatRoll> Rolls { get; } = new();

        internal bool Lists(string name)
        {
            foreach (var p in Players)
            {
                if (string.Equals(p, name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
    }

    public VenueGamesApp(Func<string> name, IVenueGamesHost host, IAppCapabilities caps, IOsShell shell)
    {
        _name = name;
        _host = host;
        _shell = shell;
        _usage = new UsageReporter(host);
        host.TalkLineSeen += OnTalkLine;
        host.RollSeen += OnRollSeen;
        _tables =
        [
            NewTable(new DeathRollGame()),
            NewTable(new CoinFlipGame()),
            NewTable(new HigherLowerGame()),
            NewTable(new RouletteGame()),
            NewTable(new BattleRoyaleGame()),
        ];
        var post = new PostSettings(caps.Storage("venuegames"));
        var poster = new ChatPoster(host);
        _home = new HomeScreen(_tables, OpenTable, () => _followed, OpenBlackjack, OpenBingo, OpenPoker);
        _blackjack = new BlackjackScreen(host, caps.Storage("venuegames"));
        _bingo = new BingoScreen(host, caps.Storage("venuegames"));
        _poker = new PokerScreen(host, caps.Storage("venuegames"));
        _setup = new SetupScreen(host, post, poster, (t, kind) => _usage.Table(t, kind), ClaimedBy);
        _play = new PlayScreen(host, poster, LeaveFollowed, (t, kind) => _usage.Table(t, kind));
        _helper = new HelperScreen(host, _recent, () => _usage.App(VenueGameEventKind.HelperRoll));
        _chatCheck = new ChatCheckScreen(host);
    }

    public string Id => "venuegames";

    public string Name => _name();

    public FontAwesomeIcon Icon => FontAwesomeIcon.Dice;

    public Vector4 TileTop => VgUi.TileTop;

    public Vector4 TileBottom => VgUi.TileBottom;

    public int Badge => 0;

    public bool HasSurface => true;

    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? Strings => Localization.AppStrings.Packs;

    public IReadOnlyDictionary<string, string>? DebugState => new Dictionary<string, string>
    {
        ["view"] = _view.ToString(),
        ["step"] = (_active?.SetupStep ?? 0).ToString(),
        ["game"] = _active?.Game.Title ?? "",
        ["running"] = (_active?.Game.Running ?? false).ToString(),
        ["finished"] = (_active?.Game.Finished ?? false).ToString(),
        ["players"] = (_active?.Players.Count ?? 0).ToString(),
        ["current"] = _active?.Game.Current?.Name ?? "",
        ["notice"] = _active?.Notice ?? "",
        ["outcome"] = _active?.Game.Outcome ?? "",
        ["lastLog"] = _active is { Log.Count: > 0 } t ? t.Log[^1].Text : "",
        ["log"] = _active is { } logged ? string.Join(" | ", logged.Log.Select(e => e.Text)) : "",
        ["invite"] = _invite is { } waiting ? $"{waiting.Host}:{waiting.Code}" : "",
    }.Concat(_blackjack.DebugState).Concat(_bingo.DebugState).Concat(_poker.DebugState)
        .ToDictionary(pair => pair.Key, pair => pair.Value);

    public void Open()
    {
    }

    public void OnIntent(OsIntent intent)
    {
    }

    public void OnForeground()
    {
        _usage.App(VenueGameEventKind.AppOpened);
    }

    public void Draw(OsAppContext ctx)
    {
        if (!ctx.Capabilities.Assets.IsReady(AssetPacks.VenueGames))
        {
            DrawAssetsPendingCard(AssetPacks.VenueGames, ctx.Capabilities.Assets.Progress(AssetPacks.VenueGames), ctx.ReduceMotion);
            return;
        }
        if (!ctx.Capabilities.Assets.IsReady(AssetPacks.VenueGamesControls))
        {
            DrawAssetsPendingCard(AssetPacks.VenueGamesControls, ctx.Capabilities.Assets.Progress(AssetPacks.VenueGamesControls), ctx.ReduceMotion);
            return;
        }

        var origin = ImGui.GetCursorScreenPos();
        var pageSize = ImGui.GetContentRegionAvail();
        using var bodyFont = VgFonts.Body?.Push();
        ImGui.GetWindowDrawList().AddRectFilled(origin, origin + pageSize, ImGui.GetColorU32(VgArt.Background));
        using var frameBorder = ImRaii.PushStyle(ImGuiStyleVar.FrameBorderSize, ctx.Px(1f));
        using var palette = ImRaii.PushColor(ImGuiCol.ChildBg, VgArt.Background)
            .Push(ImGuiCol.Text, VgArt.Body)
            .Push(ImGuiCol.TextDisabled, VgArt.DisabledInk)
            .Push(ImGuiCol.Border, VgArt.MutedAccent)
            .Push(ImGuiCol.PopupBg, VgArt.PanelFill)
            .Push(ImGuiCol.FrameBg, VgArt.InputFill)
            .Push(ImGuiCol.FrameBgHovered, VgArt.PanelFill)
            .Push(ImGuiCol.FrameBgActive, VgArt.PanelHover)
            .Push(ImGuiCol.Button, VgArt.PanelFill)
            .Push(ImGuiCol.ButtonHovered, VgArt.PanelHover)
            .Push(ImGuiCol.ButtonActive, VgArt.InputFill)
            .Push(ImGuiCol.CheckMark, VgArt.Accent)
            .Push(ImGuiCol.Header, VgArt.PanelHover)
            .Push(ImGuiCol.HeaderHovered, VgArt.PanelHover)
            .Push(ImGuiCol.HeaderActive, VgArt.InputFill);

        Invite? invite;
        bool joinNow;
        VenueJoinSource via;
        lock (_inviteLock)
        {
            invite = _invite;
            via = _joinVia;
            joinNow = via != VenueJoinSource.None && invite is not null;
            if (joinNow)
            {
                _invite = null;
                _joinVia = VenueJoinSource.None;
            }
        }
        if (joinNow)
        {
            Join(invite!, via);
            invite = null;
        }

        Pump();

        var title = _view switch
        {
            View.Table => _active is { } table ? ctx.Localize(HomeScreen.NameKey(table.Game.Code)) : Name,
            View.Helper => "Roll helper",
            View.ChatCheck => "Chat check",
            View.Blackjack => ctx.Localize("os.venuegames_blackjack"),
            View.Bingo => ctx.Localize("os.venuegames_bingo"),
            View.Poker => ctx.Localize("os.venuegames_poker"),
            _ => Name,
        };
        var home = _view == View.Home;
        var headerArt = _view == View.Table && _active is { } active ? HomeScreen.ArtFor(active.Game.Code) : "home-header";
        if (DrawHeader(ctx, title, !home, headerArt))
        {
            _view = View.Home;
        }
        home = _view == View.Home;

        using var scrollColors = ImRaii.PushColor(ImGuiCol.ScrollbarBg, VgArt.Background)
            .Push(ImGuiCol.ScrollbarGrab, VgArt.MutedAccent)
            .Push(ImGuiCol.ScrollbarGrabHovered, VgArt.Accent)
            .Push(ImGuiCol.ScrollbarGrabActive, VgArt.Body);
        var setup = _view == View.Table && _active is { Game.Running: false, Game.Finished: false };
        var cueStrip = setup && _setupOverflows ? ctx.Px(VgUi.ScrollCueStrip) : 0f;
        var bodyHeight = MathF.Max(ctx.Px(100f), ImGui.GetContentRegionAvail().Y - cueStrip -
            (home ? HomeScreen.FooterHeight(ImGui.GetWindowSize().X) : 0f));
        using (var body = ImRaii.Child("##vgBody", new Vector2(0f, bodyHeight), false))
        {
            if (body)
            {
                switch (_view)
                {
                    case View.Table when _active is { Game.Running: true } or { Game.Finished: true }:
                        _play.Draw(ctx, _active);
                        break;
                    case View.Table when _active is not null:
                        _setup.Draw(ctx, _active);
                        var max = ImGui.GetScrollMaxY();
                        _setupOverflows = max > 0f;
                        _setupHasMore = ImGui.GetScrollY() < max - ctx.Px(4f);
                        break;
                    case View.Helper:
                        _helper.Draw(ctx);
                        break;
                    case View.ChatCheck:
                        _chatCheck.Draw(ctx);
                        break;
                    case View.Blackjack or View.Poker when !ctx.Capabilities.Assets.IsReady(AssetPacks.VenueGamesCards):
                        DrawAssetsPendingCard(AssetPacks.VenueGamesCards, ctx.Capabilities.Assets.Progress(AssetPacks.VenueGamesCards),
                            ctx.ReduceMotion);
                        break;
                    case View.Blackjack:
                        _blackjack.Draw(ctx);
                        break;
                    case View.Bingo:
                        _bingo.Draw(ctx);
                        break;
                    case View.Poker:
                        _poker.Draw(ctx);
                        break;
                    default:
                        _home.Draw(ctx, _active);
                        break;
                }
            }
        }

        if (cueStrip > 0f && _setupHasMore)
        {
            var at = ImGui.GetCursorScreenPos();
            VgUi.ScrollCue(ctx, new Vector2(ImGui.GetWindowPos().X + ImGui.GetWindowSize().X * 0.5f, at.Y + cueStrip * 0.5f));
        }

        if (home)
        {
            _home.DrawFooter(ctx);
        }

        if (_view == View.Bingo)
        {
            _bingo.DrawOverlay(ctx, origin, pageSize);
        }
        if (invite is not null)
        {
            DrawInvite(ctx, invite, origin, pageSize);
        }
        else if (home)
        {
            _home.DrawHelp(ctx, origin, pageSize);
        }
    }

    private Table NewTable(VenueGame game) => new(game) { InParty = InParty };

    private bool InParty(string name)
    {
        if (string.Equals(name, _host.LocalPlayerName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        foreach (var member in _host.PartyMembers)
        {
            if (string.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Feeds everything the chat reader collected since the last frame into the active table, the
    /// followed table and the helper's recent list, rolls and talk lines in the order they arrived (a roll read
    /// before the round line ahead of it would miss its round), then reports any game that just finished. Runs only while the
    /// app is drawn; lines that arrive while it is closed wait in the host's queue.</summary>
    private void Pump()
    {
        string? beatenBy;
        lock (_inviteLock)
        {
            beatenBy = _beatenBy;
            _beatenBy = null;
        }
        if (beatenBy is not null && _active is { IsFollower: false, Game.Running: true } mine)
        {
            mine.Game.Stop();
            mine.Note(LogKind.Info, $"{beatenBy} started a game here first. Your game is stopped.");
            _setup.Refuse($"{beatenBy} started a game here first. Your game is stopped.");
            _usage.Table(mine, VenueGameEventKind.GameEnded);
        }
        var rolls = _host.DrainRolls();
        var lines = _host.DrainChat();
        var ri = 0;
        var li = 0;
        while (ri < rolls.Count || li < lines.Count)
        {
            if (li >= lines.Count || (ri < rolls.Count && rolls[ri].Utc < lines[li].Utc))
            {
                OnRoll(rolls[ri]);
                ri++;
            }
            else
            {
                OnLine(lines[li]);
                li++;
            }
        }
        ReportFinished(_active);
        if (_followed != _active)
        {
            ReportFinished(_followed);
        }
    }

    private void OnRoll(ChatRoll roll)
    {
        _recent.Add(roll);
        if (_recent.Count > RecentRollCap)
        {
            _recent.RemoveAt(0);
        }
        if (roll.IsSelf)
        {
            _play.OnSelfRoll();
        }
        Feed(_active, roll);
        if (_followed != _active)
        {
            Feed(_followed, roll);
        }
    }

    private void OnLine(ChatLine line)
    {
        _active?.OnChat(line);
        HandleTagged(_active, line);
        if (_followed is not null && _followed != _active)
        {
            _followed.OnChat(line);
            HandleTagged(_followed, line);
        }
    }

    private void Feed(Table? table, ChatRoll roll)
    {
        if (table is null)
        {
            return;
        }
        var counted = table.RollsCounted;
        var wrong = table.WrongRolls;
        table.OnRoll(roll);
        if (!roll.IsSelf)
        {
            return;
        }
        if (table.RollsCounted > counted)
        {
            _usage.Table(table, VenueGameEventKind.RollCounted);
        }
        else if (table.WrongRolls > wrong)
        {
            _usage.Table(table, VenueGameEventKind.WrongRoll);
        }
    }

    private void ReportFinished(Table? table)
    {
        if (table is { Game.Finished: true, FinishReported: false })
        {
            table.FinishReported = true;
            _usage.Table(table, VenueGameEventKind.GameFinished);
        }
    }

    /// <summary>The tagged lines apps post. A host's table takes a player's own call line (a joiner tapped a call
    /// button). A followed table takes the host's turn, call, round and result lines, and a player's own call line.</summary>
    private void HandleTagged(Table? table, ChatLine line)
    {
        if (table is null || ChatProtocol.TryParse(line.Text) is not { } msg || msg.Code != table.Game.Code)
        {
            return;
        }
        var game = table.Game;
        var fromHost = table.IsFollower && string.Equals(line.Name, table.FollowedHost, StringComparison.OrdinalIgnoreCase);
        if (msg.Kind == AosKind.Call && msg.Name is { } caller && msg.Call is { } call && table.Find(caller) is { } p
            && (fromHost || string.Equals(line.Name, caller, StringComparison.OrdinalIgnoreCase)))
        {
            game.TrySetCall(p, call);
            return;
        }
        if (!fromHost)
        {
            return;
        }
        switch (msg.Kind)
        {
            case AosKind.Turn when msg.Name is { } name && table.Find(name) is { } up:
                game.Resync(up, msg.Body);
                break;
            case AosKind.RoundOpen when game.CanOpenRound:
                game.OpenRound();
                break;
            case AosKind.RoundClosed when game.CanCloseRound && game.Round == msg.Round:
                game.CloseRound();
                break;
            case AosKind.Result:
                game.FinishFromHost(OutcomeText(msg.Body), msg.Winners);
                break;
        }
    }

    private static string OutcomeText(string body)
    {
        var cut = body.LastIndexOf(" Winners:", StringComparison.Ordinal);
        if (cut < 0)
        {
            cut = body.LastIndexOf(" No winner.", StringComparison.Ordinal);
        }
        return cut > 0 ? body[..cut] : body;
    }

    /// <summary>Runs on the game's framework thread for every talk line, so an invite reaches the player while the
    /// app is closed. A start line from someone else becomes one notification, replaced by the next. While an
    /// invite waits, the lines from its host and players are kept for the join to replay.</summary>
    private void OnTalkLine(ChatLine line)
    {
        var me = _host.LocalPlayerName;
        var fromMe = me is not null && string.Equals(line.Name, me, StringComparison.OrdinalIgnoreCase);
        var msg = ChatProtocol.TryParse(line.Text);
        if (msg is { Code: BlackjackCode })
        {
            if (!fromMe)
            {
                OnBlackjackLine(line, msg);
            }
            return;
        }
        if (msg is { Code: BingoProtocol.Code })
        {
            if (!fromMe)
            {
                OnBingoLine(line);
            }
            return;
        }
        if (msg is { Code: PokerCode })
        {
            if (!fromMe)
            {
                OnPokerLine(line, msg);
            }
            return;
        }
        if (msg is not null && !TrackClaim(line, msg, fromMe))
        {
            return;
        }
        if (msg is { Kind: AosKind.Start, Title: { } title, Descriptor: { } descriptor } && !fromMe)
        {
            var probe = GameFor(msg.Code);
            if (probe is null || _active is { IsFollower: false, Game.Running: true })
            {
                return;
            }
            var channel = ChannelOf(line);
            var invite = new Invite(msg.Code, title, descriptor, line.Name, line.World, msg.Players, msg.Body,
                msg.Name, line.Utc, channel, probe.OpenSeating);
            lock (_inviteLock)
            {
                _invite = invite;
                _joinVia = VenueJoinSource.None;
            }
            _usage.Invite(msg.Code, channel, VenueGameEventKind.InviteReceived, msg.Players.Count, descriptor);
            _shell.PostNotification(Id, Name,
                Loc.T("os.venuegames_ui_invite_detected", Loc.T(HomeScreen.NameKey(msg.Code))), () =>
            {
                lock (_inviteLock)
                {
                    _joinVia = VenueJoinSource.Notification;
                }
                _shell.OpenApp(Id);
            }, InviteTag);
            return;
        }

        Invite? withdrawn = null;
        lock (_inviteLock)
        {
            if (_invite is not { } pending || line.Utc < pending.PostedUtc)
            {
                return;
            }
            var fromHost = string.Equals(line.Name, pending.Host, StringComparison.OrdinalIgnoreCase);
            if (fromHost || pending.Lists(line.Name) || fromMe)
            {
                pending.Lines.Add(line);
            }
            if (fromHost && msg is { Kind: AosKind.Result } || fromHost && pending.Open && msg is { Kind: AosKind.RoundClosed })
            {
                withdrawn = pending;
                _invite = null;
            }
        }
        if (withdrawn is not null)
        {
            Withdraw(withdrawn);
        }
    }

    /// <summary>A Blackjack host's line: an open table becomes an invite (unless this phone is already at a table),
    /// and the host's closing line withdraws it. Blackjack lines never claim a channel: the server deals, so a
    /// table and a dice game can share a party.</summary>
    private void OnBlackjackLine(ChatLine line, AosMessage msg)
    {
        var open = BlackjackTablePattern().Match(msg.Body);
        if (open.Success)
        {
            if (_blackjack.Table is not null)
            {
                return;
            }
            var channel = ChannelOf(line);
            var invite = new Invite(BlackjackCode, "Blackjack", open.Groups["code"].Value, line.Name, line.World, [], msg.Body,
                null, line.Utc, channel, true);
            lock (_inviteLock)
            {
                _invite = invite;
                _joinVia = VenueJoinSource.None;
            }
            _shell.PostNotification(Id, Name,
                Loc.T("os.venuegames_ui_invite_detected", Loc.T(HomeScreen.NameKey(BlackjackCode))), () =>
            {
                lock (_inviteLock)
                {
                    _joinVia = VenueJoinSource.Notification;
                }
                _shell.OpenApp(Id);
            }, InviteTag);
            return;
        }
        Invite? withdrawn = null;
        lock (_inviteLock)
        {
            if (_invite is { Code: BlackjackCode } pending && string.Equals(pending.Host, line.Name, StringComparison.OrdinalIgnoreCase))
            {
                withdrawn = pending;
                _invite = null;
            }
        }
        if (withdrawn is not null)
        {
            _shell.DismissByTag(InviteTag);
        }
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"Blackjack table (?<code>[A-Z2-9]{5})\b")]
    private static partial System.Text.RegularExpressions.Regex BlackjackTablePattern();

    private static GameChannel ChannelOf(ChatLine line) => line.Source switch
    {
        ChatSource.Tell => GameChannel.Whisper,
        ChatSource.Yell => GameChannel.Yell,
        ChatSource.Shout => GameChannel.Shout,
        _ => GameChannel.Party,
    };

    /// <summary>Keeps the channel claims current from one tagged line. A start line claims a free channel; a
    /// start line in a channel another host already holds is refused, and when it is this phone's own, the game
    /// it started is marked to stop. A result line frees its host's channel. Returns false when the line must go
    /// no further (a refused start). Whispers are never claimed: a tell reaches only its own players.</summary>
    private bool TrackClaim(ChatLine line, AosMessage msg, bool fromMe)
    {
        var channel = ChannelOf(line);
        if (channel == GameChannel.Whisper)
        {
            return true;
        }
        lock (_inviteLock)
        {
            var now = line.Utc;
            if (_claims.TryGetValue(channel, out var claim) && now - claim.LastUtc > ClaimQuiet)
            {
                _claims.Remove(channel);
                claim = default;
            }
            var held = claim.Host is not null;
            var byHolder = held && string.Equals(claim.Host, line.Name, StringComparison.OrdinalIgnoreCase);
            if (msg.Kind == AosKind.Start)
            {
                if (held && !byHolder)
                {
                    if (fromMe)
                    {
                        _beatenBy = claim.Host;
                    }
                    return false;
                }
                _claims[channel] = (line.Name, now);
                return true;
            }
            if (byHolder)
            {
                if (msg.Kind == AosKind.Result)
                {
                    _claims.Remove(channel);
                }
                else
                {
                    _claims[channel] = (claim.Host!, now);
                }
            }
            return true;
        }
    }

    /// <summary>The other host whose game holds a channel right now, or null when this phone may start there.</summary>
    private string? ClaimedBy(GameChannel channel)
    {
        if (channel == GameChannel.Whisper)
        {
            return null;
        }
        lock (_inviteLock)
        {
            if (!_claims.TryGetValue(channel, out var claim) || DateTime.UtcNow - claim.LastUtc > ClaimQuiet)
            {
                return null;
            }
            var me = _host.LocalPlayerName;
            return me is not null && string.Equals(claim.Host, me, StringComparison.OrdinalIgnoreCase) ? null : claim.Host;
        }
    }

    /// <summary>Runs on the game's framework thread for every roll. While an invite waits, the player's own roll
    /// accepts it (they typed the roll the host asked for) and opens the game. In a turn game, anyone else in it
    /// rolling first means it has started, and nobody joins a game already under way. In an open game everyone
    /// rolls at once, so other rolls are only kept for the join to replay.</summary>
    private void OnRollSeen(ChatRoll roll)
    {
        var accept = false;
        Invite? withdrawn = null;
        lock (_inviteLock)
        {
            if (_invite is not { } pending || ServerDealt(pending.Code) || pending.Code == BingoProtocol.Code
                || roll.Utc < pending.PostedUtc
                || (!pending.Open && !pending.Lists(roll.Name)))
            {
                return;
            }
            pending.Rolls.Add(roll);
            if (roll.IsSelf)
            {
                accept = true;
                _joinVia = VenueJoinSource.OwnRoll;
            }
            else if (!pending.Open)
            {
                withdrawn = pending;
                _invite = null;
            }
        }
        if (withdrawn is not null)
        {
            Withdraw(withdrawn);
        }
        if (accept)
        {
            _shell.OpenApp(Id);
        }
    }

    private void Withdraw(Invite invite)
    {
        _shell.DismissByTag(InviteTag);
        _usage.Invite(invite.Code, invite.Channel, VenueGameEventKind.InviteWithdrawn, invite.Players.Count, invite.Descriptor);
    }

    private void DrawInvite(OsAppContext ctx, Invite invite, Vector2 origin, Vector2 size)
    {
        ImGui.SetCursorScreenPos(origin);
        using var layer = ImRaii.Child("##vgInviteLayer", size, false,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoBackground);
        if (!layer)
        {
            return;
        }
        var me = _host.LocalPlayerName;
        var listed = me is not null && invite.Lists(me);
        var answered = false;
        var dismissed = DrawPageOverlayPanel("vgInvite", ImGui.GetWindowPos(), ImGui.GetWindowSize(),
            ref _invitePanelH, ctx.Px(200f), w =>
            {
                var artHeight = VgArt.GameHeader(ctx, HomeScreen.ArtFor(invite.Code), ImGui.GetCursorScreenPos(), w);
                ImGui.Dummy(new Vector2(w, artHeight));
                using (ctx.HeadingFont?.Push())
                {
                    var title = ctx.Localize(HomeScreen.NameKey(invite.Code));
                    VgUi.Wrapped(ctx, $"Do you want to join {invite.Host}'s {title}?", VgArt.Accent, w);
                }
                ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
                if (invite.Code == BingoProtocol.Code)
                {
                    DrawBingoInviteText(ctx, invite, w);
                }
                else if (invite.Code == BlackjackCode)
                {
                    VgUi.Wrapped(ctx, "The app deals the cards. Trade the hand's gil to the host before each round.", VgArt.Body, w);
                }
                else if (invite.Code == PokerCode)
                {
                    VgUi.Wrapped(ctx, "The app deals the cards. Trade the buy-in to the host to get your chips.", VgArt.Body, w);
                }
                else if (invite.Open)
                {
                    VgUi.Wrapped(ctx, "Anyone who rolls in round 1 is in. Your roll also joins you here.", VgArt.Body, w);
                }
                else
                {
                    VgUi.Wrapped(ctx, $"Players: {string.Join(", ", invite.Players)}.", VgArt.Body, w);
                    if (!listed)
                    {
                        VgUi.Wrapped(ctx, "You are not one of the players. You can watch the game.", VgArt.Hint, w);
                    }
                }
                ImGui.Dummy(new Vector2(0f, ctx.Px(8f)));
                var join = listed || invite.Open;
                if (VgActionButton.Draw(ctx, join ? VgAction.Join : VgAction.Watch, join ? "Join" : "Watch", w))
                {
                    Join(invite, VenueJoinSource.Prompt);
                    answered = true;
                }
                if (VgUi.Button(ctx, "Not now", w))
                {
                    _usage.Invite(invite.Code, invite.Channel, VenueGameEventKind.InviteDeclined, invite.Players.Count, invite.Descriptor);
                    answered = true;
                }
            }, panelColor: VgArt.PanelFill, borderColor: VgArt.MutedAccent,
            panelWidth: MathF.Min(ctx.Px(340f), size.X - ctx.Px(24f)));
        if (dismissed || answered)
        {
            lock (_inviteLock)
            {
                if (_invite == invite)
                {
                    _invite = null;
                }
            }
            _shell.DismissByTag(InviteTag);
        }
    }

    /// <summary>Builds a local copy of another host's game from their start line and follows it. The lines and rolls
    /// seen since the start line are replayed in order, so the copy catches up to where the game is, and the
    /// queue's copies of those rolls are then too old to count twice.</summary>
    private void Join(Invite invite, VenueJoinSource via)
    {
        if (invite.Code == BingoProtocol.Code)
        {
            JoinBingo(invite);
            return;
        }
        if (invite.Code == BlackjackCode)
        {
            _blackjack.JoinFromInvite(invite.Descriptor);
            _view = View.Blackjack;
            _shell.DismissByTag(InviteTag);
            return;
        }
        if (invite.Code == PokerCode)
        {
            _poker.JoinFromInvite(invite.Descriptor);
            _view = View.Poker;
            _shell.DismissByTag(InviteTag);
            return;
        }
        if (GameFor(invite.Code) is not { } game)
        {
            return;
        }
        game.ApplyDescriptor(invite.Descriptor);
        var table = new Table(game)
        {
            FollowedHost = invite.Host,
            FollowedHostWorld = invite.HostWorld,
            Channel = invite.Channel,
            InParty = InParty,
        };
        foreach (var name in invite.Players)
        {
            table.Seat(name);
        }
        if (!game.TryStart(out _))
        {
            return;
        }
        if (invite.FirstName is { } first && table.Find(first) is { } up)
        {
            game.Resync(up, invite.StartBody);
        }
        table.RollsFromUtc = invite.PostedUtc;
        table.Note(LogKind.Info, $"Following {invite.Host}'s {invite.Title}.");

        List<ChatLine> lines;
        List<ChatRoll> rolls;
        lock (_inviteLock)
        {
            lines = new List<ChatLine>(invite.Lines);
            rolls = new List<ChatRoll>(invite.Rolls);
        }
        var li = 0;
        var ri = 0;
        while (li < lines.Count || ri < rolls.Count)
        {
            if (ri >= rolls.Count || (li < lines.Count && lines[li].Utc <= rolls[ri].Utc))
            {
                table.OnChat(lines[li]);
                HandleTagged(table, lines[li]);
                li++;
            }
            else
            {
                table.OnRoll(rolls[ri]);
                ri++;
            }
        }
        if (rolls.Count > 0)
        {
            table.RollsFromUtc = rolls[^1].Utc.AddTicks(1);
        }

        _followed = table;
        _active = table;
        _view = View.Table;
        _shell.DismissByTag(InviteTag);
        _usage.Invite(invite.Code, invite.Channel, VenueGameEventKind.InviteAccepted, invite.Players.Count, invite.Descriptor, via);
        _usage.Table(table, VenueGameEventKind.Joined, via);
    }

    private static VenueGame? GameFor(string code) => code switch
    {
        "DR" => new DeathRollGame(),
        "CF" => new CoinFlipGame(),
        "HL" => new HigherLowerGame(),
        "RR" => new RouletteGame(),
        "BR" => new BattleRoyaleGame(),
        _ => null,
    };

    private void LeaveFollowed(Table table)
    {
        if (table.Game.Running)
        {
            _usage.Table(table, VenueGameEventKind.Left);
        }
        if (_followed == table)
        {
            _followed = null;
        }
        if (_active == table)
        {
            _active = null;
        }
        _view = View.Home;
    }

    private void OpenTable(Table table)
    {
        _active = table;
        _view = View.Table;
        if (!table.Game.Running && !table.Game.Finished && !table.IsFollower)
        {
            _usage.Table(table, VenueGameEventKind.SetupOpened);
        }
    }

    private void OpenBlackjack()
    {
        _view = View.Blackjack;
    }

    private void OpenHelper()
    {
        _view = View.Helper;
    }

    private void OpenChatCheck()
    {
        _view = View.ChatCheck;
        _usage.App(VenueGameEventKind.ChatCheckOpened);
    }

    private bool DrawHeader(OsAppContext ctx, string title, bool back, string art)
    {
        if (!back)
        {
            _home.DrawHeader(ctx);
            return false;
        }
        var at = ImGui.GetCursorScreenPos();
        var width = ImGui.GetWindowSize().X;
        var height = art == "home-header" ? width / 3f : VgArt.GameHeader(ctx, art, at, width);
        if (art == "home-header")
        {
            VgArt.Image(ctx, art, at, new Vector2(width, height));
            using (ctx.TitleFont?.Push())
            {
                var pos = at + new Vector2(ctx.Px(16f), ctx.Px(67f));
                ImGui.GetWindowDrawList().AddText(ImGui.GetFont(), ImGui.GetFontSize(), pos, ImGui.GetColorU32(VgArt.Body), UiText.T(ctx, title),
                    width * 0.56f - ctx.Px(22f));
            }
        }
        var size = ctx.Px(34f);
        var clicked = VgUi.IconButton(ctx, "##vgBack", FontAwesomeIcon.ChevronLeft, "Back",
            at + new Vector2(ctx.Px(23f), ctx.Px(26f)), size);
        ImGui.SetCursorScreenPos(at + new Vector2(0f, height));
        ImGui.Dummy(Vector2.Zero);
        return clicked;
    }
}
