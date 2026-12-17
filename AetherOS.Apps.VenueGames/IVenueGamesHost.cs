using System;
using System.Collections.Generic;

namespace AetherOS.Apps.VenueGames;

/// <summary>A character by name, with their home world when the game told us (party list, target, the player
/// link on a roll). A private message across worlds needs it.</summary>
public sealed record PlayerRef(string Name, string? World);

/// <summary>One game-generated roll line from the chat log, from <c>/dice</c> or <c>/random</c>. <see cref="Max"/>
/// is null when the roll used the default range. <see cref="ByHand"/> marks a roll the host typed in, which may
/// correct a roll already taken. <see cref="World"/> is the roller's home world when the line named it.</summary>
public sealed record ChatRoll(string Name, int Value, int? Max, bool IsSelf, DateTime Utc, bool ByHand = false,
                              string? World = null);

/// <summary>Where a talk line came from. Say is never read: no game is played in say.</summary>
public enum ChatSource
{
    Party,
    Yell,
    Shout,
    Tell,
    Other,
}

/// <summary>One line a player typed in party, alliance, yell, shout or a private message.</summary>
public sealed record ChatLine(string Name, string Text, DateTime Utc, ChatSource Source = ChatSource.Other,
                              string? World = null);

/// <summary>Any chat line as the game delivered it, kept for the chat check page. <see cref="Payloads"/> lists
/// the line's parts in order ("icon54 text icon73 text icon55").</summary>
public sealed record RawChatLine(int LogKind, bool IsRoll, string Sender, string Text, DateTime Utc, string Payloads);

/// <summary>The public channels a host posts in. Private messages go through <see cref="IVenueGamesHost.Whisper"/>.</summary>
public enum AnnounceChannel
{
    Party,
    Yell,
    Shout,
}

/// <summary>The game side of Venue Games: the chat log in, and the chat lines the app may send out on a click.
/// Rolls are read only from lines the game builds itself, so a roll typed as text never counts.
/// The drains are read-and-clear and safe to call from the draw thread.</summary>
public interface IVenueGamesHost
{
    /// <summary>The largest range <c>/dice</c> and <c>/random</c> accept.</summary>
    const int MaxRoll = 999;

    /// <summary>False outside the game (desktop runner, logged out); sends then do nothing.</summary>
    bool InGame { get; }

    string? LocalPlayerName { get; }

    PlayerRef? TargetPlayer { get; }

    /// <summary>Everyone in the party, the local player included.</summary>
    IReadOnlyList<PlayerRef> PartyMembers { get; }

    /// <summary>Raised on the game's framework thread for every talk line, including while the app is closed,
    /// so an invite can become a notification. The same line is still queued for <see cref="DrainChat"/>.</summary>
    event Action<ChatLine>? TalkLineSeen;

    /// <summary>Raised on the game's framework thread for every roll line, including while the app is closed. The
    /// same roll is still queued for <see cref="DrainRolls"/>.</summary>
    event Action<ChatRoll>? RollSeen;

    IReadOnlyList<ChatRoll> DrainRolls();

    IReadOnlyList<ChatLine> DrainChat();

    /// <summary>The most recent chat lines of every kind, newest last.</summary>
    IReadOnlyList<RawChatLine> RecentRaw();

    /// <summary>Rolls as the local player, clamped to 2..<see cref="MaxRoll"/>: <c>/dice party max</c> for a game in
    /// party chat, otherwise <c>/random max</c>, which everyone nearby sees.</summary>
    void Roll(int max, bool inParty);

    /// <summary>Posts one line of text to the chosen channel. Never runs a command.</summary>
    void Announce(AnnounceChannel channel, string text);

    /// <summary>Sends one private message (<c>/tell Name@World text</c>). Without a world it goes to a character of
    /// that name on the local player's own world. Refuses a name or world that is not a plain character or world
    /// name.</summary>
    void Whisper(PlayerRef to, string text);

    /// <summary>Queues one usage event for the server. Sent in batches when the server is reachable, dropped
    /// quietly when it is not; a game never waits on it.</summary>
    void Report(AetherLove.Shared.VenueGames.VenueGameEventDto usage);

    /// <summary>True while the phone is signed in and connected; Blackjack is dealt by the server and needs it.</summary>
    bool ServerConnected { get; }

    /// <summary>Calls one Blackjack table method on the server ("BlackjackDealAsync" and the rest). Null when the
    /// server could not be reached. Runs off the draw thread; park the answer and apply it on the next frame.</summary>
    System.Threading.Tasks.Task<AetherLove.Shared.VenueGames.BlackjackReplyDto?> Blackjack(string method, params object?[] args);

    /// <summary>Closes the host's table. False when the server could not be reached.</summary>
    System.Threading.Tasks.Task<bool> BlackjackClose(Guid tableId);

    /// <summary>The server's table pushes, raised on a network thread.</summary>
    event Action<AetherLove.Shared.VenueGames.BlackjackTableDto>? BlackjackChanged;

    event Action<Guid>? BlackjackClosed;

    /// <summary>Calls one Poker table method on the server ("PokerDealAsync" and the rest). Null when the server
    /// could not be reached. Runs off the draw thread; park the answer and apply it on the next frame.</summary>
    System.Threading.Tasks.Task<AetherLove.Shared.VenueGames.PokerReplyDto?> Poker(string method, params object?[] args);

    /// <summary>Closes the host's Poker table. False when the server could not be reached.</summary>
    System.Threading.Tasks.Task<bool> PokerClose(Guid tableId);

    /// <summary>The server's Poker pushes, this phone's own copy of the table, raised on a network thread.</summary>
    event Action<AetherLove.Shared.VenueGames.PokerTableDto>? PokerChanged;

    event Action<Guid>? PokerClosed;

    /// <summary>The server connection came back; a phone at a table asks for it again.</summary>
    event Action? ServerReconnected;

    /// <summary>Set by the app; the host draws it outside the phone while the phone is on.</summary>
    IVenueGamesOverlay? Overlay { get; set; }
}
