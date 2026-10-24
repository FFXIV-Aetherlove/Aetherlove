using System;
using System.Collections.Generic;

namespace AetherOS.Apps.VenueGames.Engine;

internal enum LogKind
{
    Info,
    Accepted,
    Ignored,
    Result,
}

internal sealed record LogEntry(DateTime Utc, LogKind Kind, string Text);

/// <summary>Where a game is played. Whisper sends every line as a private message to the players (and rolls
/// go out as /random, which the host sees nearby); the others post in that channel.</summary>
internal enum GameChannel
{
    Whisper,
    Party,
    Yell,
    Shout,
}

/// <summary>A seated player. The per-game fields are reset by <see cref="VenueGame.Start"/>; a game reads only
/// the ones it uses.</summary>
internal sealed class Player
{
    internal Player(string name)
    {
        Name = name;
    }

    internal string Name { get; }

    /// <summary>The player's home world when known, for a private message across worlds.</summary>
    internal string? World { get; set; }

    internal bool Out { get; set; }
    internal int Score { get; set; }
    internal int Best { get; set; }
    internal string? Call { get; set; }
    internal int? RoundRoll { get; set; }
    internal int LastRoll { get; set; }
    internal bool Done { get; set; }
}

/// <summary>The host's table: who is seated, the join window, the log, and the one game running on it. Every
/// roll and chat line goes through here first, so a roll from someone who is not seated never reaches a game.</summary>
internal sealed class Table
{
    private const int LogCap = 200;
    private static readonly TimeSpan JoinWindow = TimeSpan.FromSeconds(30);

    private readonly List<LogEntry> _log = new();

    internal Table(VenueGame game)
    {
        Game = game;
        game.Attach(this);
    }

    internal VenueGame Game { get; }
    internal List<Player> Players { get; } = new();

    /// <summary>Where the host is in the setup wizard: 0 rules, 1 players, 2 start.</summary>
    internal int SetupStep { get; set; }
    internal IReadOnlyList<LogEntry> Log => _log;
    internal DateTime? JoinOpenUntilUtc { get; private set; }

    /// <summary>The last wrong roll ("Wrong roll by Nihal. The roll must be 1-391. Roll again."), shown until the
    /// next counted roll.</summary>
    internal string? Notice { get; private set; }

    /// <summary>The verdict on the last roll that reached the game, for the usage report of the player's own roll.</summary>
    internal Verdict? LastVerdict { get; private set; }

    internal bool JoinOpen => JoinOpenUntilUtc is { } until && DateTime.UtcNow < until;

    /// <summary>The local player's name when they seated themselves with "I'm playing". They always go last.</summary>
    internal string? HostSeat { get; private set; }

    /// <summary>Set when this table is a copy of another host's game, followed from their chat lines.</summary>
    internal string? FollowedHost { get; init; }

    /// <summary>The followed host's home world when their line named it, for a private message back.</summary>
    internal string? FollowedHostWorld { get; init; }

    internal bool IsFollower => FollowedHost is not null;

    /// <summary>Where this game is played; a follower takes it from the channel the host's start line came in.</summary>
    internal GameChannel Channel { get; set; } = GameChannel.Party;

    /// <summary>Whether a name is in the local player's party, for an open game played in party chat.</summary>
    internal Func<string, bool> InParty { get; set; } = _ => true;

    /// <summary>Rolls older than this never count on this table: set when a game starts, or to the host's start
    /// line for a followed game, so a roll still queued from before cannot land in a new game.</summary>
    internal DateTime RollsFromUtc { get; set; } = DateTime.MinValue;

    /// <summary>Groups this phone's usage events for one game; a new id at every start.</summary>
    internal Guid SessionId { get; private set; } = Guid.NewGuid();

    internal DateTime StartedUtc { get; private set; }
    internal int RollsCounted { get; private set; }
    internal int WrongRolls { get; private set; }
    internal int HandRolls { get; private set; }

    /// <summary>Set once the finished game has been reported, so it is reported once.</summary>
    internal bool FinishReported { get; set; }

    internal Player? Find(string name)
    {
        foreach (var p in Players)
        {
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return p;
            }
        }
        return null;
    }

    /// <summary>Seats a player at the end of the order, ahead of the host when the host plays. A typed name may
    /// carry its world as "Name@World".</summary>
    internal bool Seat(string name, string? world = null)
    {
        var clean = name.Trim();
        var at = clean.IndexOf('@');
        if (at > 0)
        {
            world ??= clean[(at + 1)..].Trim();
            clean = clean[..at].Trim();
        }
        if (clean.Length == 0 || Find(clean) is not null || (Game.Running && !Game.AcceptsNewPlayers))
        {
            return false;
        }
        var hostIndex = HostSeat is { } host && Find(host) is { } hostPlayer ? Players.IndexOf(hostPlayer) : -1;
        Players.Insert(hostIndex >= 0 ? hostIndex : Players.Count,
            new Player(clean) { World = world is { Length: > 0 } ? world : null });
        Note(LogKind.Info, $"{clean} joined.");
        return true;
    }

    /// <summary>Seats the local player last, where they stay as others join or the order is shuffled.</summary>
    internal void SeatHost(string name)
    {
        if (Seat(name))
        {
            HostSeat = name.Trim();
        }
    }

    internal void Unseat(Player p)
    {
        if (Game.Running)
        {
            return;
        }
        Players.Remove(p);
        if (string.Equals(p.Name, HostSeat, StringComparison.OrdinalIgnoreCase))
        {
            HostSeat = null;
        }
        Note(LogKind.Info, $"{p.Name} left.");
    }

    internal void Shuffle()
    {
        var host = HostSeat is { } name ? Find(name) : null;
        if (host is not null)
        {
            Players.Remove(host);
        }
        var rng = Random.Shared;
        for (var i = Players.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (Players[i], Players[j]) = (Players[j], Players[i]);
        }
        if (host is not null)
        {
            Players.Add(host);
        }
        Note(LogKind.Info, "Order shuffled.");
    }

    internal void OpenJoinWindow()
    {
        JoinOpenUntilUtc = DateTime.UtcNow + JoinWindow;
        Note(LogKind.Info, "Join window open for 30 seconds. Anyone who rolls now is seated.");
    }

    internal void CloseJoinWindow()
    {
        JoinOpenUntilUtc = null;
    }

    internal void OnRoll(ChatRoll roll)
    {
        var tag = roll.ByHand ? " (entered by hand)" : "";
        var range = roll.Max is { } max ? $" (1-{max})" : "";
        if (JoinOpen && !Game.Running)
        {
            if (Seat(roll.Name, roll.World))
            {
                return;
            }
        }
        if (Game.Running && !roll.ByHand && roll.Utc < RollsFromUtc)
        {
            return;
        }
        var p = Find(roll.Name);
        if (p is null && Game.AcceptsNewPlayers && (!Game.PartyOnly || InParty(roll.Name)) && Seat(roll.Name, roll.World))
        {
            p = Find(roll.Name);
        }
        if (p is not null && roll.World is { } rollWorld)
        {
            p.World ??= rollWorld;
        }
        if (!Game.Running)
        {
            return;
        }
        if (p is null)
        {
            Note(LogKind.Ignored, $"{roll.Name} rolled {roll.Value}{range}, not in this game.");
            return;
        }
        if (p.Out)
        {
            Note(LogKind.Ignored, $"{p.Name} rolled {roll.Value}{range}, already out.");
            return;
        }
        var at = _log.Count;
        var verdict = Game.OnRoll(p, roll);
        var line = new LogEntry(DateTime.UtcNow, verdict.Accepted ? LogKind.Accepted : LogKind.Ignored,
            $"{p.Name} rolled {roll.Value}{range}{tag}. {verdict.Text}".TrimEnd());
        _log.Insert(Math.Min(at, _log.Count), line);
        TrimLog();
        if (verdict.Accepted)
        {
            Notice = null;
            RollsCounted++;
        }
        else if (verdict.Wrong)
        {
            Notice = $"Wrong roll by {p.Name}. {verdict.Text}";
            WrongRolls++;
        }
        if (roll.ByHand)
        {
            HandRolls++;
        }
        LastVerdict = verdict;
        if (verdict.Accepted)
        {
            p.LastRoll = roll.Value;
        }
    }

    /// <summary>A seated player's chat line, read for calls. Lines an app posted (they start with a "[...]" tag)
    /// are skipped, or a host's own "call heads or tails" prompt would count as a call.</summary>
    internal void OnChat(ChatLine line)
    {
        if (!Game.Running || line.Text.TrimStart().StartsWith('[') || Find(line.Name) is not { Out: false } p)
        {
            return;
        }
        if (Game.OnChat(p, line.Text) is { } heard)
        {
            Note(LogKind.Info, heard);
        }
    }

    internal void Note(LogKind kind, string text)
    {
        _log.Add(new LogEntry(DateTime.UtcNow, kind, text));
        TrimLog();
    }

    private void TrimLog()
    {
        while (_log.Count > LogCap)
        {
            _log.RemoveAt(0);
        }
    }

    internal void BeginSession()
    {
        SessionId = Guid.NewGuid();
        StartedUtc = DateTime.UtcNow;
        RollsCounted = 0;
        WrongRolls = 0;
        HandRolls = 0;
        FinishReported = false;
    }

    internal void ClearNotice()
    {
        Notice = null;
    }

    internal void ClearLog()
    {
        _log.Clear();
    }
}
