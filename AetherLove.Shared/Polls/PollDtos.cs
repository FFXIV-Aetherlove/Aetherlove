using System;
using AetherLove.Shared.Profile.Enums;
using MessagePack;

namespace AetherLove.Shared.Polls;

/// <summary>One piece of poll text in every supported language. English is always set; a blank translation
/// falls back to English. A player's Yapper poll carries only English, whatever language it was written in.</summary>
[MessagePackObject(keyAsPropertyName: true)]
public sealed record PollTextDto(
    string English,
    string? Spanish = null,
    string? French = null,
    string? Russian = null,
    string? German = null,
    string? Portuguese = null)
{
    public string For(Language language)
    {
        var text = language switch
        {
            Language.Spanish => Spanish,
            Language.French => French,
            Language.Russian => Russian,
            Language.German => German,
            Language.Portuguese => Portuguese,
            _ => English,
        };
        return string.IsNullOrWhiteSpace(text) ? English : text;
    }
}

/// <summary>One choice. <see cref="Votes"/> is null while the viewer may not see results.</summary>
[MessagePackObject(keyAsPropertyName: true)]
public sealed record PollOptionDto(
    Guid Id,
    PollTextDto Text,
    int? Votes);

/// <summary>A poll resolved for one viewer: their state, their own picks and comment, and results only when
/// the poll's results setting lets them see results. The News app and the Yapper card both draw this.
/// <see cref="NewsId"/> is the announcement a community poll rides in.</summary>
[MessagePackObject(keyAsPropertyName: true)]
public sealed record PollDto(
    Guid Id,
    PollSource Source,
    PollState State,
    PollTextDto Question,
    PollTextDto? Description,
    PollKind Kind,
    int MaxPicks,
    PollOptionDto[] Options,
    Guid[] MyPicks,
    int? TotalVoters,
    bool ResultsHidden,
    bool CommentsEnabled,
    string? MyComment,
    bool Shareable,
    bool Seen,
    DateTimeOffset? StartsAtUtc,
    DateTimeOffset? EndsAtUtc,
    PollTextDto? Outcome,
    Guid? OwnerYapId,
    bool IsNsfw,
    DateTimeOffset ServerNowUtc,
    Guid? NewsId = null)
{
    public bool HasVoted => MyPicks.Length > 0;
}

/// <summary>The poll a player attaches to a new Yapper post. Single choice, English column only.</summary>
[MessagePackObject(keyAsPropertyName: true)]
public sealed record YapPollDraftDto(
    string[] Options,
    int DurationHours);

/// <summary>Server to the voters of an ended community poll when staff publish what they did with it. The
/// notification opens <see cref="NewsId"/>, the poll's announcement.</summary>
[MessagePackObject(keyAsPropertyName: true)]
public sealed record PollOutcomePushDto(
    Guid Id,
    PollTextDto Question,
    Guid NewsId);
