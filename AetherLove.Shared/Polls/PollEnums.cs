namespace AetherLove.Shared.Polls;

/// <summary>Where a poll comes from. Both sources run on one engine; only visibility is decided per source.
/// Append-only: the number is stored on every poll row.</summary>
public enum PollSource : short
{
    /// <summary>Written by staff in the admin panel, shown in the Polls app.</summary>
    Community = 0,

    /// <summary>Attached by a player to their own Yapper post; visible wherever the post is.</summary>
    Yapper = 1,
}

/// <summary>Authoring lifecycle. Open, ended and scheduled are derived from the start and end times of a
/// published poll, never stored.</summary>
public enum PollStatus : short
{
    Draft = 0,
    Published = 1,
    Archived = 2,
}

public enum PollKind : short
{
    Single = 0,
    Multiple = 1,
}

public enum PollResultsVisibility : short
{
    /// <summary>A voter sees the counts as soon as they have voted.</summary>
    AfterVote = 0,

    /// <summary>Nobody but staff sees counts until the poll ends.</summary>
    AfterEnd = 1,
}

/// <summary>Who a community poll is for. Append-only.</summary>
public enum PollAudience : short
{
    Everyone = 0,
}

/// <summary>The state of a poll as one viewer sees it right now.</summary>
public enum PollState : short
{
    Open = 0,
    Ended = 1,
    Locked = 2,
    Scheduled = 3,

    /// <summary>Archived, removed, deleted with its post, or never visible to this viewer.</summary>
    Unavailable = 4,
}
