using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using AetherOS.Apps.VenueGames.Engine;
using AetherOS.Sdk;

namespace AetherOS.Apps.VenueGames.Screens;

/// <summary>Bingo, played over chat with no server. The host sells tickets for gil, keeps the ticket list, starts
/// the game and pulls the numbers one click at a time. Each player's phone works out its own cards from the game
/// number and the player's name, and the player stamps the numbers by hand and calls Bingo with a button. Nothing
/// is checked or stamped for them: the host opens the caller's card, which the host's phone draws from the same
/// game number, and decides. Every Bingo line from chat lands in <see cref="_inbox"/> on the game's thread and is
/// applied on the draw thread.</summary>
internal sealed partial class BingoScreen
{
    private const string PriceKey = "bgPrice";
    private const string ChannelKey = "bgChannel";
    private const string FullCardKey = "bgFullCard";
    private const int DefaultPrice = 5000;

    /// <summary>The most gil one trade window carries.</summary>
    internal const int MaxPrice = 1_000_000;

    private const int InboxCap = 1000;
    private const int RememberCap = 400;

    private enum Role
    {
        None,
        Host,
        Player,
    }

    private enum CallState
    {
        Waiting,
        Refused,
        Won,
    }

    private sealed class Ticket(string name, string? world, int count)
    {
        internal string Name { get; } = name;
        internal string? World { get; } = world;
        internal int Count { get; set; } = count;
    }

    private sealed class CallEntry(string name, int atCount)
    {
        internal string Name { get; } = name;
        internal int AtCount { get; } = atCount;
        internal CallState State { get; set; }
    }

    private static readonly GameChannel[] Channels = [GameChannel.Party, GameChannel.Yell, GameChannel.Shout];

    private readonly IVenueGamesHost _host;
    private readonly IAppStorage _storage;
    private readonly ConcurrentQueue<ChatLine> _inbox = new();

    /// <summary>Each host's Bingo lines since their latest open or start line, so a phone that joins late
    /// catches up. Draw thread only.</summary>
    private readonly Dictionary<string, List<(ChatLine Line, BingoLine Msg)>> _seen = new(StringComparer.OrdinalIgnoreCase);

    private readonly List<int> _pulled = new();
    private readonly List<Ticket> _tickets = new();
    private readonly List<CallEntry> _calls = new();
    private readonly Dictionary<int, HashSet<int>> _stamps = new();
    private readonly Dictionary<(int Ticket, int Cell), double> _stampedAt = new();
    private Role _role;
    private volatile bool _busy;
    private string _hostName = string.Empty;
    private GameChannel _channel;
    private int _price;
    private bool _fullCard;
    private int _gameId;
    private List<string>? _winners;
    private bool _opened;
    private bool _called;
    private string _notice = string.Empty;
    private string _nameInput = string.Empty;
    private string _nameError = string.Empty;
    private CallEntry? _checking;
    private float _checkPanelH;
    private int _checkTicket = 1;
    private bool _showBoard;
    private bool _addOpen;
    private int _lastPage = -1;

    internal BingoScreen(IVenueGamesHost host, IAppStorage storage)
    {
        _host = host;
        _storage = storage;
        _price = Math.Clamp(storage.Get<int?>(PriceKey) ?? DefaultPrice, 1, MaxPrice);
        _channel = Enum.TryParse<GameChannel>(storage.Get<string>(ChannelKey), out var saved) && Channels.Contains(saved)
            ? saved : GameChannel.Party;
        _fullCard = storage.Get<bool?>(FullCardKey) == true;
        host.TalkLineSeen += OnTalk;
        host.Overlay = new CardWindows(this);
    }

    /// <summary>True while this phone hosts or plays a Bingo game. Read from the game's thread.</summary>
    internal bool Busy => _busy;

    internal IReadOnlyDictionary<string, string> DebugState => new Dictionary<string, string>
    {
        ["bgRole"] = _role.ToString(),
        ["bgHost"] = _hostName,
        ["bgGame"] = _gameId.ToString(),
        ["bgPulled"] = _pulled.Count.ToString(),
        ["bgLast"] = _pulled.Count > 0 ? BingoCards.Ball(_pulled[^1]) : "",
        ["bgTickets"] = string.Join("|", _tickets.Select(t => $"{t.Name} x{t.Count}")),
        ["bgCalls"] = string.Join("|", _calls.Select(c => $"{c.Name}:{c.State}")),
        ["bgStamps"] = _stamps.Values.Sum(s => s.Count).ToString(),
        ["bgCalled"] = _called.ToString(),
        ["bgWinners"] = _winners is null ? "" : string.Join("|", _winners),
        ["bgChecking"] = _checking?.Name ?? "",
    };

    private void OnTalk(ChatLine line)
    {
        if (!line.Text.Contains("[AOSBG", StringComparison.Ordinal))
        {
            return;
        }
        _inbox.Enqueue(line);
        while (_inbox.Count > InboxCap && _inbox.TryDequeue(out _))
        {
        }
    }

    /// <summary>Follows another host's game, from their invite. The lines seen since their latest open or start
    /// line are applied in order, so the phone catches up to where the game is.</summary>
    internal void Follow(string hostName, GameChannel channel)
    {
        Drain();
        Reset(Role.Player);
        _hostName = hostName;
        _channel = channel;
        if (_seen.TryGetValue(hostName, out var lines))
        {
            foreach (var (_, msg) in lines)
            {
                Apply(msg);
            }
        }
    }

    private void Reset(Role role)
    {
        _role = role;
        _busy = role != Role.None;
        _hostName = string.Empty;
        _gameId = 0;
        _winners = null;
        _opened = false;
        _called = false;
        _notice = string.Empty;
        _checking = null;
        _showBoard = false;
        _pulled.Clear();
        _tickets.Clear();
        _calls.Clear();
        _stamps.Clear();
        _stampedAt.Clear();
    }

    private void Drain()
    {
        var me = _host.LocalPlayerName;
        while (_inbox.TryDequeue(out var line))
        {
            if (BingoProtocol.TryParse(line.Text) is not { } msg)
            {
                continue;
            }
            var fromMe = me is not null && string.Equals(line.Name, me, StringComparison.OrdinalIgnoreCase);
            if (msg.Kind == BingoLineKind.Call)
            {
                if (_role == Role.Host && _gameId != 0 && _winners is null && !fromMe
                    && string.Equals(line.Name, msg.Name, StringComparison.OrdinalIgnoreCase))
                {
                    OnCall(line.Name);
                }
                continue;
            }
            if (fromMe)
            {
                continue;
            }
            Remember(line, msg);
            if (_role == Role.Player && string.Equals(line.Name, _hostName, StringComparison.OrdinalIgnoreCase))
            {
                Apply(msg);
            }
        }
    }

    private void Remember(ChatLine line, BingoLine msg)
    {
        if (!_seen.TryGetValue(line.Name, out var lines))
        {
            lines = new List<(ChatLine, BingoLine)>();
            _seen[line.Name] = lines;
        }
        var newSession = msg.Kind == BingoLineKind.Open
            || (msg.Kind == BingoLineKind.Start && lines.Any(l => l.Msg.Kind is BingoLineKind.Start or BingoLineKind.Result));
        if (newSession)
        {
            lines.Clear();
        }
        lines.Add((line, msg));
        if (lines.Count > RememberCap)
        {
            lines.RemoveAt(0);
        }
    }

    /// <summary>The hosts whose Bingo is open or running right now, newest first, for the join list.</summary>
    private IEnumerable<string> OpenHosts() => _seen
        .Where(pair => pair.Value.Count > 0 && pair.Value.All(l => l.Msg.Kind != BingoLineKind.Result)
            && DateTime.UtcNow - pair.Value[^1].Line.Utc < TimeSpan.FromHours(2))
        .OrderByDescending(pair => pair.Value[^1].Line.Utc)
        .Select(pair => pair.Key);

    /// <summary>A host line on a player's phone.</summary>
    private void Apply(BingoLine msg)
    {
        switch (msg.Kind)
        {
            case BingoLineKind.Open:
                if (_winners is not null)
                {
                    NewSession(0, msg.FullCard);
                }
                _price = msg.Price;
                _fullCard = msg.FullCard;
                break;
            case BingoLineKind.Start when msg.GameId != _gameId:
                NewSession(msg.GameId, msg.FullCard);
                break;
            case BingoLineKind.Tickets:
                foreach (var ticket in msg.Tickets)
                {
                    SetTickets(ticket.Name, null, ticket.Count);
                }
                break;
            case BingoLineKind.Pull when _gameId != 0 && !_pulled.Contains(msg.Number):
                _pulled.Add(msg.Number);
                break;
            case BingoLineKind.NotBingo when IsMe(msg.Name):
                _called = false;
                _notice = "The host checked your card. It is not a bingo yet.";
                break;
            case BingoLineKind.Result:
                _winners = msg.Winners.ToList();
                _called = false;
                break;
        }
    }

    private void NewSession(int gameId, bool fullCard)
    {
        ShowWindows();
        _gameId = gameId;
        _fullCard = fullCard;
        _winners = null;
        _called = false;
        _notice = string.Empty;
        _pulled.Clear();
        _tickets.Clear();
        _calls.Clear();
        _stamps.Clear();
        _stampedAt.Clear();
    }

    private bool IsMe(string? name) =>
        name is not null && _host.LocalPlayerName is { } me && string.Equals(name, me, StringComparison.OrdinalIgnoreCase);

    private Ticket? FindTicket(string name) =>
        _tickets.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

    private int TicketsOf(string? name) => name is not null && FindTicket(name) is { } t ? t.Count : 0;

    private Ticket? SetTickets(string name, string? world, int count)
    {
        var ticket = FindTicket(name);
        count = Math.Clamp(count, 0, BingoProtocol.MaxTicketsEach);
        if (count == 0)
        {
            if (ticket is not null)
            {
                _tickets.Remove(ticket);
            }
            return null;
        }
        if (ticket is null)
        {
            ticket = new Ticket(name, world, count);
            _tickets.Add(ticket);
        }
        ticket.Count = count;
        return ticket;
    }

    private void HostGame()
    {
        Reset(Role.Host);
        _hostName = _host.LocalPlayerName ?? string.Empty;
    }

    private void SaveRules()
    {
        _storage.Set(PriceKey, _price);
        _storage.Set(ChannelKey, _channel.ToString());
        _storage.Set(FullCardKey, _fullCard);
    }

    private void PostOpen()
    {
        SaveRules();
        _opened = true;
        Post(BingoProtocol.Open(_price, _fullCard));
    }

    private void StartGame()
    {
        SaveRules();
        _gameId = Random.Shared.Next(1000, 10000);
        _winners = null;
        _pulled.Clear();
        _calls.Clear();
        Post(BingoProtocol.Start(_gameId, _fullCard));
        foreach (var line in BingoProtocol.Tickets(_tickets.Select(t => new BingoTicket(t.Name, t.Count))))
        {
            Post(line);
        }
    }

    private void PullNumber()
    {
        var left = Enumerable.Range(1, BingoCards.Balls).Where(n => !_pulled.Contains(n)).ToArray();
        if (left.Length == 0)
        {
            return;
        }
        var number = left[Random.Shared.Next(left.Length)];
        _pulled.Add(number);
        Post(BingoProtocol.Pull(_pulled.Count, number));
    }

    /// <summary>Adds one ticket for a name, or a first ticket for a new name. Once the game runs, the new count
    /// goes out at once so the player's phone shows the card.</summary>
    private bool AddTicket(string typed, string? world)
    {
        _nameError = string.Empty;
        var name = typed.Trim();
        var at = name.IndexOf('@');
        if (at >= 0)
        {
            world ??= name[(at + 1)..].Trim();
            name = name[..at].Trim();
        }
        if (!NamePattern().IsMatch(name))
        {
            _nameError = "Type a character name, like Ann Lee or Ann Lee@Lich.";
            return false;
        }
        var count = TicketsOf(name);
        if (count >= BingoProtocol.MaxTicketsEach)
        {
            _nameError = $"{name} already has {BingoProtocol.MaxTicketsEach} tickets.";
            return false;
        }
        ChangeTickets(name, world, count + 1);
        return true;
    }

    private void ChangeTickets(string name, string? world, int count)
    {
        var ticket = SetTickets(name, world, count);
        if (_gameId != 0 && _winners is null)
        {
            foreach (var line in BingoProtocol.Tickets([new BingoTicket(ticket?.Name ?? name, ticket?.Count ?? 0)]))
            {
                Post(line);
            }
        }
    }

    private void OnCall(string name)
    {
        if (_calls.Any(c => c.State == CallState.Waiting && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }
        _calls.Add(new CallEntry(name, _pulled.Count));
    }

    private void Refuse(CallEntry call)
    {
        call.State = CallState.Refused;
        Post(BingoProtocol.NotBingo(call.Name));
    }

    private void PostWinners()
    {
        _winners = _calls.Where(c => c.State == CallState.Won).Select(c => c.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var call in _calls.Where(c => c.State == CallState.Waiting))
        {
            call.State = CallState.Refused;
        }
        _checking = null;
        Post(BingoProtocol.Result(_winners));
    }

    private void NewGame()
    {
        var host = _hostName;
        Reset(Role.Host);
        _hostName = host;
    }

    private void CallBingo()
    {
        if (_host.LocalPlayerName is not { } me)
        {
            return;
        }
        _called = true;
        _notice = string.Empty;
        Post(BingoProtocol.Call(me));
    }

    private void Post(string line)
    {
        if (!_host.InGame)
        {
            return;
        }
        _host.Announce(_channel switch
        {
            GameChannel.Yell => AnnounceChannel.Yell,
            GameChannel.Shout => AnnounceChannel.Shout,
            _ => AnnounceChannel.Party,
        }, line);
    }

    private void Stamp(int ticket, int cell, double now)
    {
        if (!_stamps.TryGetValue(ticket, out var set))
        {
            set = new HashSet<int>();
            _stamps[ticket] = set;
        }
        if (!set.Remove(cell))
        {
            set.Add(cell);
            _stampedAt[(ticket, cell)] = now;
        }
    }

    [GeneratedRegex(@"^[\p{L}'\-]+(?: [\p{L}'\-]+)?$")]
    private static partial Regex NamePattern();
}
