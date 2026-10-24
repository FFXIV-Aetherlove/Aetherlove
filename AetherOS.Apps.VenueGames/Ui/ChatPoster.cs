using System;
using AetherOS.Apps.VenueGames.Engine;

namespace AetherOS.Apps.VenueGames.Ui;

/// <summary>Sends a game's lines the way its channel says. In a whisper game a host's line goes to each player
/// by private message and a follower's line goes back to the host; otherwise the line is posted in the channel.
/// Every send is one click by the player; nothing here runs by itself.</summary>
internal sealed class ChatPoster
{
    private readonly IVenueGamesHost _host;

    internal ChatPoster(IVenueGamesHost host)
    {
        _host = host;
    }

    internal bool CanPost => _host.InGame;

    /// <summary>A line for everyone at the table: the start, a call, a round, the result.</summary>
    internal void ToTable(Table table, string line)
    {
        if (!_host.InGame)
        {
            return;
        }
        if (table.Channel != GameChannel.Whisper)
        {
            _host.Announce(ToAnnounce(table.Channel), line);
            return;
        }
        if (table.FollowedHost is { } host)
        {
            _host.Whisper(new PlayerRef(host, table.FollowedHostWorld), line);
            return;
        }
        var me = _host.LocalPlayerName;
        foreach (var p in table.Players)
        {
            if (!string.Equals(p.Name, me, StringComparison.OrdinalIgnoreCase))
            {
                _host.Whisper(new PlayerRef(p.Name, p.World), line);
            }
        }
    }

    /// <summary>A private line to one player: their turn, or a wrong roll.</summary>
    internal void ToPlayer(Player p, string line)
    {
        if (_host.InGame)
        {
            _host.Whisper(new PlayerRef(p.Name, p.World), line);
        }
    }

    private static AnnounceChannel ToAnnounce(GameChannel channel) => channel switch
    {
        GameChannel.Yell => AnnounceChannel.Yell,
        GameChannel.Shout => AnnounceChannel.Shout,
        _ => AnnounceChannel.Party,
    };
}
