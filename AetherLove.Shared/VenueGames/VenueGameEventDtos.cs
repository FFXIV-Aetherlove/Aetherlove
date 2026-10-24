using System;

namespace AetherLove.Shared.VenueGames;

/// <summary>The venue games a usage event can be about. APPEND-ONLY: the server stores the number.</summary>
public enum VenueGameKind : short
{
    None = 0,
    DeathRoll = 1,
    CoinFlip = 2,
    HigherLower = 3,
    RussianRoulette = 4,
    BattleRoyale = 5,
}

/// <summary>What happened. APPEND-ONLY: the server stores the number.</summary>
public enum VenueGameEventKind : short
{
    AppOpened = 1,
    SetupOpened = 2,
    GameStarted = 3,
    GameFinished = 4,
    GameEnded = 5,
    InviteReceived = 6,
    InviteAccepted = 7,
    InviteDeclined = 8,
    InviteWithdrawn = 9,
    Joined = 10,
    Left = 11,
    RollSent = 12,
    RollCounted = 13,
    WrongRoll = 14,
    HandRoll = 15,
    TellSent = 16,
    CallSet = 17,
    RoundOpened = 18,
    RoundClosed = 19,
    ResultPosted = 20,
    PlayAgain = 21,
    HelperRoll = 22,
    ChatCheckOpened = 23,
}

/// <summary>The reporter's part in the game. APPEND-ONLY.</summary>
public enum VenueGameRole : byte
{
    None = 0,
    Host = 1,
    HostPlaying = 2,
    Player = 3,
    Watcher = 4,
}

/// <summary>Where the game was played. APPEND-ONLY.</summary>
public enum VenueGameChannel : byte
{
    None = 0,
    Whisper = 1,
    Party = 2,
    Yell = 3,
    Shout = 4,
}

/// <summary>How a follower came into a game. APPEND-ONLY.</summary>
public enum VenueJoinSource : byte
{
    None = 0,
    Notification = 1,
    Prompt = 2,
    OwnRoll = 3,
}

/// <summary>How a finished game ended for the reporter. APPEND-ONLY.</summary>
public enum VenueGameOutcome : byte
{
    None = 0,
    Won = 1,
    Lost = 2,
    HouseWon = 3,
    OthersWon = 4,
    NoWinner = 5,
    EndedEarly = 6,
}

/// <summary>One usage event from the Venue Games app. The client batches these and sends them when the
/// server is reachable; a game never waits on them. <see cref="SessionId"/> is made by the client once per
/// game it hosts or follows, so every event of one game on one phone groups together. Counters are filled
/// where they mean something (a finished game carries its rolls, rounds and length) and zero elsewhere.
/// <see cref="Settings"/> is the game's settings phrase as posted in chat ("head to head, first to 2").</summary>
public sealed record VenueGameEventDto(
    Guid SessionId,
    VenueGameKind Game,
    VenueGameEventKind Kind,
    VenueGameRole Role,
    VenueGameChannel Channel,
    DateTimeOffset OccurredAt,
    short Players,
    short Rounds,
    short Rolls,
    short WrongRolls,
    short HandRolls,
    int DurationSeconds,
    VenueGameOutcome Outcome,
    VenueJoinSource JoinedVia,
    string? Settings);

/// <summary>Limits the server enforces on a report batch.</summary>
public static class VenueGameEventLimits
{
    public const int MaxBatch = 50;
    public const int MaxSettingsLength = 80;
}
