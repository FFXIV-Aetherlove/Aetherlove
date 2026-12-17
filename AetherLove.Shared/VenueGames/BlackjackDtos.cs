using System;

namespace AetherLove.Shared.VenueGames;

/// <summary>How the dealer's second card works. American: the dealer takes a face-down card at once and checks it
/// for blackjack before anyone plays. European: the dealer takes the second card only after every player is
/// done.</summary>
public enum BlackjackVariant : byte
{
    American = 0,
    European = 1,
}

/// <summary>What a player blackjack wins on top of the stake. Append-only: <see cref="SixToFive"/> is no longer
/// offered but keeps its number.</summary>
public enum BlackjackPayout : byte
{
    /// <summary>150%: a 1,000 gil stake comes back as 2,500.</summary>
    ThreeToTwo = 0,
    SixToFive = 1,

    /// <summary>100%: a 1,000 gil stake comes back as 2,000.</summary>
    EvenMoney = 2,

    /// <summary>200%: a 1,000 gil stake comes back as 3,000.</summary>
    TwoToOne = 3,
}

/// <summary>Which two-card totals may double.</summary>
public enum BlackjackDoubleRule : byte
{
    AnyTwo = 0,
    NineToEleven = 1,
    TenToEleven = 2,
}

public enum BlackjackPhase : byte
{
    /// <summary>Between rounds: the host takes the stakes and marks who paid.</summary>
    Betting = 0,

    /// <summary>The dealer shows an ace and the players decide on insurance.</summary>
    Insurance = 1,

    Playing = 2,

    /// <summary>The round is over and the payouts are on the table.</summary>
    Settled = 3,
}

public enum BlackjackAction : byte
{
    Hit = 0,
    Stand = 1,
    Double = 2,
    Split = 3,
    Surrender = 4,
}

public enum BlackjackHandResult : byte
{
    Pending = 0,
    Win = 1,
    Blackjack = 2,
    Push = 3,
    Lose = 4,
    Bust = 5,
    Surrendered = 6,
}

/// <summary>Why a table call was refused. The client turns each into a sentence.</summary>
public enum BlackjackError : byte
{
    None = 0,
    NoTable = 1,
    NotHost = 2,
    WrongPhase = 3,
    NotYourTurn = 4,
    NotAllowed = 5,
    TableFull = 6,
    NobodyPaid = 7,
    HostCannotSit = 8,
    BadRules = 9,
}

/// <summary>A table's rules, set by the host between rounds. <see cref="Stake"/> is the gil each player hands the
/// host before a round; the app never moves gil, it only keeps the count. Players only hit and stand, and the shoe
/// always holds <see cref="BlackjackCards.ShoeDecks"/> decks: the server ignores <see cref="Decks"/>, <see cref="Double"/>, <see cref="DoubleAfterSplit"/>, <see cref="MaxHands"/>, <see cref="ResplitAces"/>,
/// <see cref="HitSplitAces"/>, <see cref="LateSurrender"/> and <see cref="Insurance"/>, which stay on the wire so
/// an older phone still reads the table.</summary>
public sealed record BlackjackRulesDto(
    BlackjackVariant Variant,
    byte Decks,
    bool DealerHitsSoft17,
    BlackjackPayout Payout,
    BlackjackDoubleRule Double,
    bool DoubleAfterSplit,
    byte MaxHands,
    bool ResplitAces,
    bool HitSplitAces,
    bool LateSurrender,
    bool Insurance,
    int Stake)
{
    public static BlackjackRulesDto Default { get; } = new(
        BlackjackVariant.American, BlackjackCards.ShoeDecks, false, BlackjackPayout.EvenMoney, BlackjackDoubleRule.AnyTwo,
        false, 1, false, false, false, false, 10_000);
}

/// <summary>One hand. Cards are <see cref="BlackjackCards"/> codes. <see cref="Stake"/> is the gil riding on it,
/// doubled when the hand doubled; <see cref="Returned"/> is the gil the hand gives back at the end (stake
/// included), 0 while the round runs.</summary>
public sealed record BlackjackHandDto(
    byte[] Cards,
    int Stake,
    bool Doubled,
    bool Done,
    BlackjackHandResult Result,
    int Total,
    bool Soft,
    int Returned);

/// <summary>A player at the table. <see cref="Insurance"/> is always null and a hand's <c>Doubled</c> always
/// false: both stay on the wire for older phones. <see cref="Net"/> is the gil the host hands them after the
/// round, their own stake included.</summary>
public sealed record BlackjackSeatDto(
    Guid SeatId,
    string Name,
    bool Paid,
    bool InRound,
    int? Insurance,
    BlackjackHandDto[] Hands,
    int Net,
    bool Settled);

/// <summary>Everything a phone at the table draws. The dealer's hidden card is code 0. <see cref="TurnSeat"/> and
/// <see cref="TurnHand"/> point at the hand to act, or are -1; <see cref="Allowed"/> is what that hand may do.
/// <see cref="Version"/> rises with every change, so a phone ignores an older push that arrives late.</summary>
public sealed record BlackjackTableDto(
    Guid TableId,
    string Code,
    string HostName,
    BlackjackRulesDto Rules,
    BlackjackPhase Phase,
    int Round,
    BlackjackSeatDto[] Seats,
    byte[] DealerCards,
    int DealerTotal,
    int TurnSeat,
    int TurnHand,
    BlackjackAction[] Allowed,
    long Version,
    DateTimeOffset ServerNowUtc);

/// <summary>The answer to every table call: the table as it now stands, the caller's own seat when they have one,
/// or why the call was refused.</summary>
public sealed record BlackjackReplyDto(BlackjackTableDto? Table, Guid? SeatId, BlackjackError Error);

/// <summary>Card codes 1 to 52 shared by server and client: suit (clubs, diamonds, hearts, spades) times 13 plus
/// rank (ace, 2 to 10, jack, queen, king), plus one. 0 is a face-down card.</summary>
public static class BlackjackCards
{
    public const int MaxSeats = 7;

    /// <summary>Every shoe holds two decks. <see cref="BlackjackRulesDto.Decks"/> stays on the wire for older
    /// phones and is ignored.</summary>
    public const int ShoeDecks = 2;
    public const int MaxNameLength = 32;
    public const int MaxStake = 999_999_999;
    public const int CodeLength = 5;
    public const byte FaceDown = 0;

    private static readonly string[] Suits = ["clubs", "diamonds", "hearts", "spades"];
    private static readonly string[] Ranks = ["a", "2", "3", "4", "5", "6", "7", "8", "9", "10", "j", "q", "k"];

    public static byte Code(int suit, int rank) => (byte)(suit * 13 + rank + 1);

    public static int Suit(byte code) => (code - 1) / 13;

    /// <summary>0 for an ace, 1 to 9 for 2 to 10, 10 to 12 for jack, queen and king.</summary>
    public static int Rank(byte code) => (code - 1) % 13;

    /// <summary>The card's blackjack value, an ace counted as 1.</summary>
    public static int Value(byte code) => Math.Min(Rank(code) + 1, 10);

    /// <summary>The image name in the card pack, e.g. "hearts-q"; "back" for a face-down card.</summary>
    public static string ImageName(byte code) => code == FaceDown ? "back" : $"{Suits[Suit(code)]}-{Ranks[Rank(code)]}";

    /// <summary>The best total of a hand and whether an ace still counts as 11.</summary>
    public static (int Total, bool Soft) Total(ReadOnlySpan<byte> cards)
    {
        var total = 0;
        var aces = false;
        foreach (var card in cards)
        {
            if (card == FaceDown)
            {
                continue;
            }
            total += Value(card);
            aces |= Rank(card) == 0;
        }
        return aces && total + 10 <= 21 ? (total + 10, true) : (total, false);
    }

    /// <summary>Whether the rules are inside the ranges the setup offers.</summary>
    public static bool Valid(BlackjackRulesDto rules) =>
        Enum.IsDefined(rules.Variant) && Enum.IsDefined(rules.Payout) && Enum.IsDefined(rules.Double)
        && rules.Decks is 1 or 2 or 4 or 6 or 8 && rules.MaxHands is >= 1 and <= 4
        && rules.Stake is >= 1 and <= MaxStake;
}
