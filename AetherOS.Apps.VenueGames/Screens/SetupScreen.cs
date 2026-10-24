using System;
using System.Collections.Generic;
using System.Numerics;
using AetherLove.Services;
using AetherLove.Shared.VenueGames;
using AetherLove.UI;
using AetherOS.Apps.VenueGames.Engine;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace AetherOS.Apps.VenueGames.Screens;

/// <summary>Setting a game up: first the game (its settings and where it is played), then who plays, with one
/// Start that begins the game and posts it. An open game (Battle Royale) has no players step: its first page
/// starts it.</summary>
internal sealed class SetupScreen
{
    private const int GameStep = 0;
    private const int PlayersStep = 1;
    private static readonly string[] StepLabels = ["1  Game", "2  Players"];

    private readonly IVenueGamesHost _host;
    private readonly PostSettings _post;
    private readonly ChatPoster _poster;
    private readonly Action<Table, VenueGameEventKind> _report;
    private readonly Func<GameChannel, string?> _claimedBy;
    private string _nameInput = string.Empty;
    private string _startError = string.Empty;
    private int _lastStep = -1;
    private Table? _lastTable;

    /// <param name="claimedBy">The other host whose game holds a channel, or null when it is free.</param>
    internal SetupScreen(IVenueGamesHost host, PostSettings post, ChatPoster poster,
                         Action<Table, VenueGameEventKind> report, Func<GameChannel, string?> claimedBy)
    {
        _host = host;
        _post = post;
        _poster = poster;
        _report = report;
        _claimedBy = claimedBy;
    }

    /// <summary>Why the app stopped a game this screen started, shown at the top of the page: the stop arrives
    /// from chat after the page has gone back to its top, where an error under Start would sit out of sight.</summary>
    internal void Refuse(string why)
    {
        _stoppedWhy = why;
    }

    private string _stoppedWhy = string.Empty;

    internal void Draw(OsAppContext ctx, Table table)
    {
        var game = table.Game;
        if (game.OpenSeating)
        {
            table.SetupStep = GameStep;
        }
        if (table.SetupStep != _lastStep || table != _lastTable)
        {
            _lastStep = table.SetupStep;
            _lastTable = table;
            _startError = string.Empty;
            ImGui.SetScrollY(0f);
        }
        table.Channel = _post.ChannelFor(game);

        var width = ImGui.GetWindowSize().X - ctx.Px(VgUi.PadX) * 2f;
        ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
        if (_stoppedWhy.Length > 0)
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            VgUi.Wrapped(ctx, _stoppedWhy, UiColors.Danger, width);
            ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
        }
        if (!game.OpenSeating)
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            var step = table.SetupStep;
            if (VgUi.Choice(ctx, "vgSteps", StepLabels, ref step, width))
            {
                table.SetupStep = step;
            }
            ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
        }

        if (table.SetupStep == GameStep)
        {
            DrawGame(ctx, table, width);
        }
        else
        {
            DrawPlayers(ctx, table, width);
        }
        ImGui.Dummy(new Vector2(0f, ctx.Px(40f)));
    }

    private void DrawGame(OsAppContext ctx, Table table, float width)
    {
        var game = table.Game;
        VgUi.Card(ctx, width, w => VgUi.Wrapped(ctx, game.Rules, VgArt.Body, w));
        VgUi.Card(ctx, width, w =>
        {
            game.DrawSettings(ctx, w);
            VgUi.Label(ctx, "Play in");
            var labels = new string[game.Channels.Count];
            var index = 0;
            for (var i = 0; i < labels.Length; i++)
            {
                labels[i] = ChannelLabel(game.Channels[i]);
                if (game.Channels[i] == table.Channel)
                {
                    index = i;
                }
            }
            if (VgUi.Choice(ctx, "vgChannel", labels, ref index, w))
            {
                _post.SetChannel(game, game.Channels[index]);
                table.Channel = game.Channels[index];
            }
            VgUi.Wrapped(ctx, ChannelHint(table), VgArt.Hint, w);
            VgUi.Label(ctx, "Start post");
            var style = _post.WithRules ? 1 : 0;
            if (VgUi.Choice(ctx, "vgPostStyle", PostSettings.StyleLabels, ref style, w))
            {
                _post.WithRules = style == 1;
            }
        });

        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (game.OpenSeating)
        {
            DrawStartButton(ctx, table, width);
            return;
        }
        if (VgActionButton.Draw(ctx, VgAction.Players, "Next: players", width))
        {
            table.SetupStep = PlayersStep;
        }
    }

    private void DrawPlayers(OsAppContext ctx, Table table, float width)
    {
        var game = table.Game;
        var me = _host.LocalPlayerName;
        VgUi.Card(ctx, width, w =>
        {
            VgUi.Text(ctx, VgArt.Hint, PlayerCountLine(game));
            ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
            if (me is not null && game.MaxPlayers > 1)
            {
                var playing = table.Find(me) is not null;
                if (DrawToggleSwitch("##vgImPlaying", UiText.T(ctx, "I'm playing (I go last)"), playing))
                {
                    if (playing)
                    {
                        table.Unseat(table.Find(me)!);
                    }
                    else if (table.Players.Count < game.MaxPlayers)
                    {
                        table.SeatHost(me);
                    }
                }
                HandOnHover();
                ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
            }
            DrawPicker(ctx, table, w);
        });

        VgUi.Section(ctx, game.MaxPlayers == 1 ? "Player" : $"Players ({table.Players.Count} of {game.MaxPlayers})");
        DrawSeatedList(ctx, table, width);

        var count = table.Players.Count;
        var ready = count >= game.MinPlayers && count <= game.MaxPlayers;
        ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (ready)
        {
            DrawStartButton(ctx, table, width);
        }
        else
        {
            VgUi.Text(ctx, VgArt.Hint, count < game.MinPlayers ? PlayerCountLine(game) : $"This game takes at most {game.MaxPlayers}.");
        }
    }

    /// <summary>The ways to seat someone: the current target, a party member, or a typed name. A one-player game
    /// swaps its player instead of adding a second.</summary>
    private void DrawPicker(OsAppContext ctx, Table table, float w)
    {
        var game = table.Game;
        var me = _host.LocalPlayerName;
        var gap = ctx.Px(6f);
        var full = table.Players.Count >= game.MaxPlayers && game.MaxPlayers > 1;

        if (_host.TargetPlayer is { } target && table.Find(target.Name) is null && !full)
        {
            if (VgUi.Button(ctx, $"Add my target: {target.Name}##vgTarget", w))
            {
                Pick(table, target.Name, target.World);
            }
        }

        var party = new List<PlayerRef>();
        foreach (var member in _host.PartyMembers)
        {
            if (!string.Equals(member.Name, me, StringComparison.OrdinalIgnoreCase) && table.Find(member.Name) is null)
            {
                party.Add(member);
            }
        }
        if (party.Count > 1 && game.MaxPlayers > 2 && !full)
        {
            if (VgUi.Button(ctx, "Add my whole party##vgWholeParty", w))
            {
                foreach (var member in party)
                {
                    if (table.Players.Count < game.MaxPlayers)
                    {
                        table.Seat(member.Name, member.World);
                    }
                }
            }
        }
        if (party.Count > 0 && !full)
        {
            VgUi.Label(ctx, "From my party");
            foreach (var member in party)
            {
                if (VgUi.Button(ctx, $"{member.Name}##vgParty{member.Name}", w))
                {
                    Pick(table, member.Name, member.World);
                }
            }
        }

        if (full)
        {
            return;
        }
        ImGui.Dummy(new Vector2(0f, ctx.Px(2f)));
        VgUi.Wrapped(ctx, "Or type a name (Name@World)", VgArt.Hint, w);
        var addW = VgUi.ButtonWidth(ctx, "Add", 64f);
        ImGui.SetNextItemWidth(w - addW - gap);
        bool enter;
        using (VgUi.TallFrame(ctx))
        {
            enter = ImGui.InputText("##vgName", ref _nameInput, 40,
                ImGuiInputTextFlags.EnterReturnsTrue);
        }
        ImGui.SameLine(0f, gap);
        var add = VgUi.Button(ctx, "Add##vgAddName", addW, primary: true, enabled: _nameInput.Trim().Length > 0);
        if (enter || add)
        {
            if (Pick(table, _nameInput, null))
            {
                _nameInput = string.Empty;
            }
        }
    }

    private static bool Pick(Table table, string name, string? world)
    {
        if (table.Game.MaxPlayers == 1)
        {
            foreach (var p in table.Players.ToArray())
            {
                table.Unseat(p);
            }
        }
        return table.Seat(name, world);
    }

    private static void DrawSeatedList(OsAppContext ctx, Table table, float width)
    {
        if (table.Players.Count == 0)
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            VgUi.Text(ctx, VgArt.Hint, "Nobody is picked yet.");
            return;
        }
        Player? remove = null;
        var dl = ImGui.GetWindowDrawList();
        for (var i = 0; i < table.Players.Count; i++)
        {
            var p = table.Players[i];
            var nameWidth = width - ctx.Px(80f);
            var nameSize = ImGui.CalcTextSize(p.Name, false, nameWidth);
            var rowH = MathF.Max(ctx.Px(38f), nameSize.Y + ctx.Px(16f));
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            var tl = ImGui.GetCursorScreenPos();
            var br = tl + new Vector2(width, rowH);
            VgArt.Panel(ctx, tl, br - tl);
            var textY = tl.Y + ctx.Px(8f);
            dl.AddText(new Vector2(tl.X + ctx.Px(10f), textY), ImGui.GetColorU32(VgArt.Hint), $"{i + 1}");
            dl.AddText(ImGui.GetFont(), ImGui.GetFontSize(), new Vector2(tl.X + ctx.Px(32f), textY),
                ImGui.GetColorU32(VgArt.Body), p.Name, nameWidth);
            if (VgUi.IconButton(ctx, $"##vgRemove{i}", FontAwesomeIcon.Times, "Remove",
                    new Vector2(br.X - ctx.Px(18f), tl.Y + rowH * 0.5f), ctx.Px(24f)))
            {
                remove = p;
            }
            ImGui.SetCursorScreenPos(new Vector2(tl.X, br.Y + ctx.Px(4f)));
            ImGui.Dummy(Vector2.Zero);
        }
        if (remove is not null)
        {
            table.Unseat(remove);
        }
        if (table.Players.Count > 2)
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            if (VgUi.Button(ctx, "Shuffle the order", width))
            {
                table.Shuffle();
            }
        }
    }

    private void DrawStartButton(OsAppContext ctx, Table table, float width)
    {
        var label = _poster.CanPost ? "Start" : "Start (posting only works in the game)";
        if (VgActionButton.Draw(ctx, VgAction.Start, $"{label}##vgStart", width))
        {
            var game = table.Game;
            if (_claimedBy(table.Channel) is { } other)
            {
                _startError = $"{other} already runs a game in this chat. Start yours when it ends.";
                return;
            }
            if (!game.TryStart(out var why))
            {
                _startError = why;
                return;
            }
            _stoppedWhy = string.Empty;
            _poster.ToTable(table, game.Announcement(_post.WithRules));
            _report(table, VenueGameEventKind.GameStarted);
        }
        if (!_poster.CanPost)
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            VgUi.Wrapped(ctx, "Posting and rolling only work in the game.", VgArt.Hint, width);
        }
        if (_startError.Length > 0)
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            VgUi.Wrapped(ctx, _startError, UiColors.Danger, width);
        }
    }

    private static string PlayerCountLine(VenueGame game) => game.MaxPlayers switch
    {
        1 => "Pick the one player who plays against the house.",
        2 => "Pick 2 players.",
        _ => $"Pick {game.MinPlayers} to {game.MaxPlayers} players.",
    };

    private static string ChannelLabel(GameChannel channel) => channel switch
    {
        GameChannel.Whisper => "Whisper",
        GameChannel.Party => "Party",
        GameChannel.Yell => "Yell",
        _ => "Shout",
    };

    private static string ChannelHint(Table table) => table.Channel switch
    {
        GameChannel.Whisper => "The app sends each post to the players as a whisper. Players roll with /random while nearby.",
        GameChannel.Party => "The app posts in party chat. Players roll with /dice.",
        GameChannel.Yell => "The app yells each post. Anyone nearby can join by rolling /random.",
        _ => "The app shouts each post. Anyone nearby can join by rolling /random.",
    };
}
