using System;
using AetherLove.Shared.VenueGames;
using AetherOS.Apps.VenueGames.Engine;

namespace AetherOS.Apps.VenueGames;

/// <summary>Builds usage events from the app's own state and hands them to the host bridge, which sends them
/// when the server is reachable. Nothing a game does waits on this.</summary>
internal sealed class UsageReporter
{
    private readonly IVenueGamesHost _host;

    internal UsageReporter(IVenueGamesHost host)
    {
        _host = host;
    }

    internal void App(VenueGameEventKind kind)
    {
        Send(Guid.Empty, VenueGameKind.None, kind, VenueGameRole.None, VenueGameChannel.None, 0, 0, 0, 0, 0, 0,
            VenueGameOutcome.None, VenueJoinSource.None, null);
    }

    /// <summary>An event about one table, with its counters and, once it has ended, its length and outcome.</summary>
    internal void Table(Table table, VenueGameEventKind kind, VenueJoinSource via = VenueJoinSource.None)
    {
        var game = table.Game;
        var ended = kind is VenueGameEventKind.GameFinished or VenueGameEventKind.GameEnded or VenueGameEventKind.Left;
        var duration = ended && table.StartedUtc != default ? (int)(DateTime.UtcNow - table.StartedUtc).TotalSeconds : 0;
        var outcome = kind switch
        {
            VenueGameEventKind.GameFinished => OutcomeFor(table),
            VenueGameEventKind.GameEnded => VenueGameOutcome.EndedEarly,
            _ => VenueGameOutcome.None,
        };
        Send(table.SessionId, KindOf(game.Code), kind, RoleOf(table), ChannelOf(table.Channel), table.Players.Count,
            game.Round, table.RollsCounted, table.WrongRolls, table.HandRolls, duration, outcome, via, game.Descriptor);
    }

    /// <summary>An event about an invite before any table exists for it.</summary>
    internal void Invite(string code, GameChannel channel, VenueGameEventKind kind, int players, string? settings,
                         VenueJoinSource via = VenueJoinSource.None)
    {
        Send(Guid.Empty, KindOf(code), kind, VenueGameRole.None, ChannelOf(channel), players, 0, 0, 0, 0, 0,
            VenueGameOutcome.None, via, settings);
    }

    private VenueGameRole RoleOf(Table table)
    {
        var me = _host.LocalPlayerName;
        var seated = me is not null && table.Find(me) is not null;
        if (table.IsFollower)
        {
            return seated ? VenueGameRole.Player : VenueGameRole.Watcher;
        }
        return seated ? VenueGameRole.HostPlaying : VenueGameRole.Host;
    }

    private VenueGameOutcome OutcomeFor(Table table)
    {
        var game = table.Game;
        var me = _host.LocalPlayerName is { } name ? table.Find(name) : null;
        if (game.Winners.Count == 0)
        {
            return game.AgainstHouse ? me is not null ? VenueGameOutcome.Lost : VenueGameOutcome.HouseWon : VenueGameOutcome.NoWinner;
        }
        if (me is null)
        {
            return VenueGameOutcome.OthersWon;
        }
        foreach (var w in game.Winners)
        {
            if (w == me)
            {
                return VenueGameOutcome.Won;
            }
        }
        return VenueGameOutcome.Lost;
    }

    private void Send(Guid session, VenueGameKind game, VenueGameEventKind kind, VenueGameRole role,
                      VenueGameChannel channel, int players, int rounds, int rolls, int wrongRolls, int handRolls,
                      int duration, VenueGameOutcome outcome, VenueJoinSource via, string? settings)
    {
        _host.Report(new VenueGameEventDto(session, game, kind, role, channel, DateTimeOffset.UtcNow, Clamp(players),
            Clamp(rounds), Clamp(rolls), Clamp(wrongRolls), Clamp(handRolls), Math.Max(0, duration), outcome, via,
            settings));
    }

    private static short Clamp(int value) => (short)Math.Clamp(value, 0, short.MaxValue);

    internal static VenueGameKind KindOf(string code) => code switch
    {
        "DR" => VenueGameKind.DeathRoll,
        "CF" => VenueGameKind.CoinFlip,
        "HL" => VenueGameKind.HigherLower,
        "RR" => VenueGameKind.RussianRoulette,
        "BR" => VenueGameKind.BattleRoyale,
        _ => VenueGameKind.None,
    };

    private static VenueGameChannel ChannelOf(GameChannel channel) => channel switch
    {
        GameChannel.Whisper => VenueGameChannel.Whisper,
        GameChannel.Party => VenueGameChannel.Party,
        GameChannel.Yell => VenueGameChannel.Yell,
        _ => VenueGameChannel.Shout,
    };
}
