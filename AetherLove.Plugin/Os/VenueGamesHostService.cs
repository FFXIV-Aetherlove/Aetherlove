using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AetherLove.Services.Hub;
using AetherLove.Shared.VenueGames;
using AetherOS.Apps.VenueGames;
using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace AetherLove.Os;

/// <summary>Venue Games' window on the game: reads roll lines and talk lines out of the chat log, samples the
/// player, target and party on the framework tick, and sends a roll or an announcement when the host clicks.</summary>
public sealed partial class VenueGamesHostService : IVenueGamesHost, IDisposable
{
    private const int QueueCap = 500;
    private const int UsageCap = 500;
    private static readonly TimeSpan UsageFlushGap = TimeSpan.FromSeconds(20);
    private const int RawCap = 150;
    private const int MaxLineBytes = 400;
    /// <summary>What the chat input itself accepts, so a sent line never carries more than a player could type.</summary>
    private const AllowedEntities ChatInputEntities = AllowedEntities.UppercaseLetters | AllowedEntities.LowercaseLetters
        | AllowedEntities.Numbers | AllowedEntities.SpecialCharacters | AllowedEntities.CharacterList
        | AllowedEntities.OtherCharacters | AllowedEntities.Payloads | AllowedEntities.CJK;

    private const int DiceStartIcon = 54;
    private const int ValueIcon = 73;
    private static readonly TimeSpan SendGap = TimeSpan.FromSeconds(1);
    private const int OutgoingCap = 20;

    /// <summary>The channels a game is played in. Say is deliberately absent: no game runs in say.</summary>
    private static readonly Dictionary<XivChatType, ChatSource> TalkKinds = new()
    {
        [XivChatType.Party] = ChatSource.Party,
        [XivChatType.CrossParty] = ChatSource.Party,
        [XivChatType.Alliance] = ChatSource.Other,
        [XivChatType.Yell] = ChatSource.Yell,
        [XivChatType.Shout] = ChatSource.Shout,
        [XivChatType.TellIncoming] = ChatSource.Tell,
    };

    private readonly ConcurrentQueue<ChatRoll> _rolls = new();
    private readonly ConcurrentQueue<ChatLine> _chat = new();
    private readonly ConcurrentQueue<RawChatLine> _raw = new();
    private readonly ConcurrentQueue<VenueGameEventDto> _usage = new();
    private readonly ConcurrentQueue<string> _outgoing = new();
    private readonly AetherHubContext _hub;
    private DateTime _nextUsageFlushUtc = DateTime.MinValue;
    private int _flushing;
    private volatile string? _localName;
    private volatile PlayerRef? _target;
    private volatile PlayerRef[] _party = [];
    private volatile bool _inGame;
    private DateTime _lastSendUtc = DateTime.MinValue;

    private readonly Services.VenueGames.BlackjackPushes _blackjack;

    private readonly Services.VenueGames.PokerPushes _poker;

    public VenueGamesHostService(AetherHubContext hub, Services.VenueGames.BlackjackPushes blackjack, Services.VenueGames.PokerPushes poker)
    {
        _hub = hub;
        _blackjack = blackjack;
        _poker = poker;
        blackjack.TableChanged += OnBlackjackTable;
        blackjack.TableClosed += OnBlackjackClosed;
        blackjack.Reconnected += OnReconnected;
        poker.TableChanged += OnPokerTable;
        poker.TableClosed += OnPokerClosed;
        Plugin.ChatGui.ChatMessage += OnChatMessage;
        Plugin.Framework.Update += OnTick;
    }

    public event Action<PokerTableDto>? PokerChanged;

    public event Action<Guid>? PokerClosed;

    public async Task<PokerReplyDto?> Poker(string method, params object?[] args)
    {
        try
        {
            return await _hub.PokerAsync(method, args).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "[VenueGames] {Method} failed.", method);
            return null;
        }
    }

    public async Task<bool> PokerClose(Guid tableId)
    {
        try
        {
            await _hub.PokerCloseAsync(tableId).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "[VenueGames] Closing the Poker table failed.");
            return false;
        }
    }

    private void OnPokerTable(PokerTableDto table) => PokerChanged?.Invoke(table);

    private void OnPokerClosed(Guid tableId) => PokerClosed?.Invoke(tableId);

    public event Action<BlackjackTableDto>? BlackjackChanged;

    public event Action<Guid>? BlackjackClosed;

    public event Action? ServerReconnected;

    public bool ServerConnected => _hub.IsConnected;

    public IVenueGamesOverlay? Overlay { get; set; }

    public async Task<BlackjackReplyDto?> Blackjack(string method, params object?[] args)
    {
        try
        {
            return await _hub.BlackjackAsync(method, args).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "[VenueGames] {Method} failed.", method);
            return null;
        }
    }

    public async Task<bool> BlackjackClose(Guid tableId)
    {
        try
        {
            await _hub.BlackjackCloseAsync(tableId).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "[VenueGames] Closing the Blackjack table failed.");
            return false;
        }
    }

    private void OnBlackjackTable(BlackjackTableDto table) => BlackjackChanged?.Invoke(table);

    private void OnBlackjackClosed(Guid tableId) => BlackjackClosed?.Invoke(tableId);

    private void OnReconnected() => ServerReconnected?.Invoke();

    public event Action<ChatLine>? TalkLineSeen;

    public event Action<ChatRoll>? RollSeen;

    public bool InGame => _inGame;

    public string? LocalPlayerName => _localName;

    public PlayerRef? TargetPlayer => _target;

    public IReadOnlyList<PlayerRef> PartyMembers => _party;

    public IReadOnlyList<ChatRoll> DrainRolls() => Drain(_rolls);

    public IReadOnlyList<ChatLine> DrainChat() => Drain(_chat);

    public IReadOnlyList<RawChatLine> RecentRaw() => _raw.ToArray();

    public void Roll(int max, bool inParty)
    {
        var range = Math.Clamp(max, 2, IVenueGamesHost.MaxRoll);
        Send(inParty ? $"/dice party {range}" : $"/random {range}");
    }

    public void Announce(AnnounceChannel channel, string text)
    {
        var clean = Clean(text);
        if (clean.Length == 0)
        {
            return;
        }
        var prefix = channel switch
        {
            AnnounceChannel.Yell => "/y",
            AnnounceChannel.Shout => "/sh",
            _ => "/p",
        };
        Send($"{prefix} {clean}");
    }

    public void Whisper(PlayerRef to, string text)
    {
        var clean = Clean(text);
        var name = to.Name.Trim();
        var world = to.World?.Trim();
        if (clean.Length == 0 || !CharacterNamePattern().IsMatch(name)
            || (world is { Length: > 0 } && !WorldNamePattern().IsMatch(world)))
        {
            Plugin.Log.Warning("[VenueGames] Refused a tell to {Name}@{World}.", name, world ?? "");
            return;
        }
        var address = world is { Length: > 0 } ? $"{name}@{world}" : name;
        Send($"/tell {address} {clean}");
    }

    public void Report(VenueGameEventDto usage)
    {
        Push(_usage, usage, UsageCap);
    }

    /// <summary>Sends queued usage events in one batch when the hub is already connected. It never opens a
    /// connection for this, and a failed batch is dropped rather than retried, so a retry cannot count twice.</summary>
    private void FlushUsage()
    {
        var now = DateTime.UtcNow;
        if (now < _nextUsageFlushUtc || _usage.IsEmpty || !_hub.IsConnected)
        {
            return;
        }
        _nextUsageFlushUtc = now + UsageFlushGap;
        if (Interlocked.CompareExchange(ref _flushing, 1, 0) != 0)
        {
            return;
        }
        var batch = new List<VenueGameEventDto>();
        while (batch.Count < VenueGameEventLimits.MaxBatch && _usage.TryDequeue(out var usage))
        {
            batch.Add(usage);
        }
        _ = SendUsageAsync(batch.ToArray());
    }

    private async Task SendUsageAsync(VenueGameEventDto[] batch)
    {
        try
        {
            await _hub.ReportVenueGameEventsAsync(batch).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Plugin.Log.Verbose(ex, "[VenueGames] Usage batch dropped.");
        }
        finally
        {
            Interlocked.Exchange(ref _flushing, 0);
        }
    }

    public void Dispose()
    {
        Plugin.ChatGui.ChatMessage -= OnChatMessage;
        Plugin.Framework.Update -= OnTick;
        _blackjack.TableChanged -= OnBlackjackTable;
        _blackjack.TableClosed -= OnBlackjackClosed;
        _blackjack.Reconnected -= OnReconnected;
        _poker.TableChanged -= OnPokerTable;
        _poker.TableClosed -= OnPokerClosed;
    }

    private void OnTick(Dalamud.Plugin.Services.IFramework framework)
    {
        try
        {
            FlushUsage();
            var local = Plugin.ClientState.IsLoggedIn ? Plugin.ObjectTable.LocalPlayer : null;
            _inGame = local is not null;
            if (local is null)
            {
                _localName = null;
                _target = null;
                _party = [];
                _outgoing.Clear();
                return;
            }
            SendNext();
            _localName = local.Name.TextValue;
            _target = Plugin.TargetManager.Target is IPlayerCharacter pc
                ? new PlayerRef(pc.Name.TextValue, pc.HomeWorld.ValueNullable?.Name.ExtractText())
                : null;
            var members = new List<PlayerRef>();
            foreach (var member in Plugin.PartyList)
            {
                var name = member.Name.TextValue;
                if (name.Length > 0)
                {
                    members.Add(new PlayerRef(name, member.World.ValueNullable?.Name.ExtractText()));
                }
            }
            _party = members.ToArray();
        }
        catch (Exception ex)
        {
            Plugin.Log.Verbose(ex, "[VenueGames] Tick sample failed.");
        }
    }

    private void OnChatMessage(IHandleableChatMessage message)
    {
        try
        {
            var kind = message.LogKind;
            var text = message.Message.TextValue;
            var sender = CleanName(message.Sender.TextValue);
            var roll = kind == XivChatType.Say ? null : ParseRoll(kind, message.Message, message.Sender, _localName);
            Push(_raw, new RawChatLine((int)kind, roll is not null, sender, text, DateTime.UtcNow,
                Describe(message.Message)), RawCap);

            if (roll is not null)
            {
                Push(_rolls, roll, QueueCap);
                RollSeen?.Invoke(roll);
                return;
            }
            if (kind == XivChatType.RandomNumber)
            {
                return;
            }
            if (TalkKinds.TryGetValue(kind, out var source))
            {
                var link = PlayerLink(message.Sender);
                var name = link?.PlayerName ?? sender;
                if (name.Length > 0)
                {
                    var world = link?.World.ValueNullable?.Name.ExtractText();
                    var line = new ChatLine(name, text, DateTime.UtcNow, source, world is { Length: > 0 } ? world : null);
                    Push(_chat, line, QueueCap);
                    TalkLineSeen?.Invoke(line);
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Verbose(ex, "[VenueGames] Chat line skipped.");
        }
    }

    /// <summary>Reads one roll line, in any client language. Two shapes count, both built by the game from
    /// icons a player cannot type:
    /// <c>/random</c> arrives as its own log kind, "Random! X rolls a [icon 73]57 (out of 391)." (LogMessage 856
    /// and 3887), with the roller as a player link, or no link when it is the local player's own roll.
    /// <c>/dice</c> arrives in the channel it was sent to, "[icon 54]Random! (1-391) [icon 73]57[icon 55]"
    /// (Addon 3567 and 3568), with the roller as the line's sender.
    /// The value is the number right after icon 73; the range is the largest other number in the line, absent
    /// when the roll used the default range. Character and world names never contain digits.</summary>
    internal static ChatRoll? ParseRoll(XivChatType kind, SeString message, SeString sender, string? localName)
    {
        var isRandom = kind == XivChatType.RandomNumber;
        int? value = null;
        var others = new List<int>();
        var diceStart = false;
        var afterValueIcon = false;
        foreach (var payload in message.Payloads)
        {
            switch (payload)
            {
                case IconPayload icon:
                    var id = (int)icon.Icon;
                    diceStart |= id == DiceStartIcon;
                    afterValueIcon = id == ValueIcon;
                    continue;
                case TextPayload { Text: { } text }:
                    foreach (Match m in NumberPattern().Matches(text))
                    {
                        if (!int.TryParse(m.Value, out var n))
                        {
                            continue;
                        }
                        if (afterValueIcon && value is null && text[..m.Index].Trim().Length == 0)
                        {
                            value = n;
                        }
                        else
                        {
                            others.Add(n);
                        }
                    }
                    break;
            }
            afterValueIcon = false;
        }
        if (value is not { } rolled || (!isRandom && !diceStart))
        {
            return null;
        }

        var link = isRandom ? PlayerLink(message) : PlayerLink(sender);
        var name = isRandom
            ? link?.PlayerName ?? EnglishRoller(message.TextValue) ?? localName
            : link?.PlayerName ?? NonEmpty(CleanName(sender.TextValue)) ?? localName;
        if (name is null)
        {
            return null;
        }
        int? max = others.Count > 0 ? others.Max() : null;
        var isSelf = localName is not null && string.Equals(name, localName, StringComparison.OrdinalIgnoreCase);
        var world = link?.World.ValueNullable?.Name.ExtractText();
        return new ChatRoll(name, rolled, max, isSelf, DateTime.UtcNow, World: world is { Length: > 0 } ? world : null);
    }

    /// <summary>The line's payloads in order, for the chat check page: "icon54 text icon73 text icon55".</summary>
    private static string Describe(SeString message)
    {
        var parts = new List<string>();
        foreach (var payload in message.Payloads)
        {
            parts.Add(payload switch
            {
                IconPayload icon => $"icon{(int)icon.Icon}",
                TextPayload => "text",
                PlayerPayload => "player",
                _ => payload.Type.ToString().ToLowerInvariant(),
            });
        }
        return string.Join(' ', parts);
    }

    private static string? NonEmpty(string s) => s.Length > 0 ? s : null;

    private static string? PlayerName(SeString s) => PlayerLink(s)?.PlayerName;

    private static PlayerPayload? PlayerLink(SeString s) =>
        s.Payloads.OfType<PlayerPayload>().FirstOrDefault(p => p.PlayerName is { Length: > 0 });

    private static string? EnglishRoller(string text)
    {
        var m = EnglishRollerPattern().Match(text);
        if (!m.Success)
        {
            return null;
        }
        var name = m.Groups["name"].Value.Trim();
        return name.Equals("You", StringComparison.OrdinalIgnoreCase) ? null : name;
    }

    /// <summary>Strips the party-slot glyphs (private-use characters) and stray spaces from a sender label.</summary>
    private static string CleanName(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        foreach (var c in raw)
        {
            if (c < 0xE000 || c > 0xF8FF)
            {
                sb.Append(c);
            }
        }
        return sb.ToString().Trim();
    }

    /// <summary>One chat line of plain text: no control characters, no leading slash, capped in bytes.</summary>
    private static string Clean(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (!char.IsControl(c))
            {
                sb.Append(c);
            }
        }
        var clean = sb.ToString().Trim().TrimStart('/');
        while (Encoding.UTF8.GetByteCount(clean) > MaxLineBytes)
        {
            clean = clean[..^1];
        }
        return clean;
    }

    /// <summary>Queues a line for the chat box. The tick sends one line per <see cref="SendGap"/>, so a whispered
    /// start to several players reaches every one of them instead of only the first.</summary>
    private void Send(string line)
    {
        if (_inGame && _outgoing.Count < OutgoingCap)
        {
            _outgoing.Enqueue(line);
        }
    }

    private void SendNext()
    {
        var now = DateTime.UtcNow;
        if (now - _lastSendUtc < SendGap || !_outgoing.TryDequeue(out var line))
        {
            return;
        }
        _lastSendUtc = now;
        SendCore(line);
    }

    private static unsafe void SendCore(string line)
    {
        try
        {
            var ui = UIModule.Instance();
            if (ui == null)
            {
                return;
            }
            var s = Utf8String.FromString(line);
            try
            {
                s->SanitizeString(ChatInputEntities, null);
                var sanitized = s->ToString();
                if (sanitized != line)
                {
                    Plugin.Log.Warning("[VenueGames] The game removed characters from a chat line. Sent={Sent}", sanitized);
                }
                ui->ProcessChatBoxEntry(s);
            }
            finally
            {
                s->Dtor(true);
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "[VenueGames] Chat send failed.");
        }
    }

    private static void Push<T>(ConcurrentQueue<T> queue, T item, int cap)
    {
        queue.Enqueue(item);
        while (queue.Count > cap)
        {
            queue.TryDequeue(out _);
        }
    }

    private static IReadOnlyList<T> Drain<T>(ConcurrentQueue<T> queue)
    {
        if (queue.IsEmpty)
        {
            return Array.Empty<T>();
        }
        var list = new List<T>();
        while (queue.TryDequeue(out var item))
        {
            list.Add(item);
        }
        return list;
    }

    [GeneratedRegex(@"^[A-Za-z'\-]+ [A-Za-z'\-]+$")]
    private static partial Regex CharacterNamePattern();

    [GeneratedRegex(@"^[A-Za-z]+$")]
    private static partial Regex WorldNamePattern();

    [GeneratedRegex(@"\d+")]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"!\s*(?<name>[A-Za-z'\- ]+?)\s+rolls?\b")]
    private static partial Regex EnglishRollerPattern();
}
