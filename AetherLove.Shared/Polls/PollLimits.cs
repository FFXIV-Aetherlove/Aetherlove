namespace AetherLove.Shared.Polls;

/// <summary>Poll sizes shared by the server's validation, the admin editor and the phone composer.</summary>
public static class PollLimits
{
    public const int QuestionMaxLength = 200;
    public const int DescriptionMaxLength = 1000;
    public const int OutcomeMaxLength = 1000;
    public const int CommentMaxLength = 500;

    public const int CommunityMinOptions = 2;
    public const int CommunityMaxOptions = 8;
    public const int CommunityOptionMaxLength = 80;
    public const int CommunityMinDurationHours = 1;
    public const int CommunityMaxDurationHours = 30 * 24;

    public const int YapperMinOptions = 2;
    public const int YapperMaxOptions = 4;
    public const int YapperOptionMaxLength = 40;
    public const int YapperMinDurationHours = 1;
    public const int YapperMaxDurationHours = 7 * 24;
    public const int YapperDefaultDurationHours = 24;

    /// <summary>The composer's duration choices, in hours.</summary>
    public static readonly int[] YapperDurationChoices = [1, 6, 24, 72, 168];
}
