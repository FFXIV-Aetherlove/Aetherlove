using System;
using System.Collections.Generic;

namespace AetherLove.Shared.VenueGames;

/// <summary>Where a Poker table is. Waiting: before the first hand. Playing: a hand is running. HandOver: the hand is
/// paid out and the results show until the host deals the next one. Buy-ins and cash-outs happen only while no
/// hand runs.</summary>
public enum PokerPhase : byte
{
    Waiting = 0,
    Playing = 1,
    HandOver = 2,
}

public enum PokerStreet : byte
{
    PreFlop = 0,
    Flop = 1,
    Turn = 2,
    River = 3,
}

/// <summary>A move. <see cref="Raise"/> carries the total the seat's bet rises to this street, and is a bet when
/// nobody has bet yet. <see cref="AllIn"/> puts in the whole stack.</summary>
public enum PokerAction : byte
{
    Fold = 0,
    Check = 1,
    Call = 2,
    Raise = 3,
    AllIn = 4,
}

/// <summary>The category of a five-card hand, weakest first. <see cref="None"/> is a hand nobody showed.</summary>
public enum PokerHandRank : byte
{
    None = 0,
    HighCard = 1,
    Pair = 2,
    TwoPair = 3,
    ThreeOfAKind = 4,
    Straight = 5,
    Flush = 6,
    FullHouse = 7,
    FourOfAKind = 8,
    StraightFlush = 9,
}

/// <summary>Why a Poker call was refused. The client turns each into a sentence.</summary>
public enum PokerError : byte
{
    None = 0,
    NoTable = 1,
    NotHost = 2,
    WrongPhase = 3,
    NotYourTurn = 4,
    NotAllowed = 5,
    TableFull = 6,
    NotEnoughPlayers = 7,
    HostCannotSit = 8,
    BadRules = 9,
    BadAmount = 10,
}

/// <summary>The host's two settings. Chips are gil one to one: a player trades <see cref="BuyIn"/> gil to the host
/// and gets that many chips. The small blind is half the big blind, rounded down.</summary>
public sealed record PokerRulesDto(int BuyIn, int BigBlind)
{
    public static PokerRulesDto Default { get; } = new(10_000, 200);
}

/// <summary>A player at the table. <see cref="Cards"/> holds the seat's two hole cards for its own player, face-down
/// codes (0) for everyone else while the hand runs, and the real cards once they are shown at showdown; empty when
/// the seat is not in the hand. <see cref="Bet"/> is what the seat put in this street, <see cref="InPot"/> what it
/// put in this hand. <see cref="Won"/> is what the seat takes from the pots after the hand (its own uncalled chips
/// included). <see cref="BoughtIn"/> is all the gil the player traded to the host.</summary>
public sealed record PokerSeatDto(
    Guid SeatId,
    string Name,
    int Stack,
    int BoughtIn,
    bool InHand,
    bool Folded,
    bool AllIn,
    int Bet,
    int InPot,
    byte[] Cards,
    PokerHandRank Shown,
    int Won,
    bool Left);

/// <summary>One pot after the hand: the main pot first, then each side pot, and who split it.</summary>
public sealed record PokerPotDto(int Amount, Guid[] Winners);

/// <summary>Gil the host owes a player who left the table or was cashed out: their chips, one to one.</summary>
public sealed record PokerCashOutDto(Guid Id, Guid SeatId, string Name, int Amount, bool Traded);

/// <summary>Everything one phone at the table draws. Every phone gets its own copy: hole cards appear only on their
/// owner's copy until showdown, and the host's copy never carries any. Seat indexes are -1 when unset.
/// <see cref="MinRaiseTo"/> is the smallest total a raise may reach; <see cref="Allowed"/> is what the seat whose
/// turn it is may do. <see cref="Version"/> rises with every change, so a phone ignores an older push.</summary>
public sealed record PokerTableDto(
    Guid TableId,
    string Code,
    string HostName,
    PokerRulesDto Rules,
    PokerPhase Phase,
    PokerStreet Street,
    int Hand,
    PokerSeatDto[] Seats,
    byte[] Board,
    int Button,
    int SmallBlindSeat,
    int BigBlindSeat,
    int TurnSeat,
    int CurrentBet,
    int MinRaiseTo,
    PokerPotDto[] Pots,
    PokerAction[] Allowed,
    PokerCashOutDto[] CashOuts,
    long Version,
    DateTimeOffset ServerNowUtc);

/// <summary>The answer to every Poker call: the table as the caller sees it, the caller's seat when they have one,
/// or why the call was refused.</summary>
public sealed record PokerReplyDto(PokerTableDto? Table, Guid? SeatId, PokerError Error);

/// <summary>A five-card hand's value. A higher <see cref="Score"/> wins; equal scores split.
/// <see cref="Best"/> holds the five cards that make it.</summary>
public readonly record struct PokerHandValue(int Score, PokerHandRank Rank, byte[] Best);

/// <summary>Limits and the hand evaluator, shared so the phone can name a player's hand. Cards are
/// <see cref="BlackjackCards"/> codes.</summary>
public static class PokerCards
{
    public const int MaxSeats = 8;
    public const int MaxChips = 999_999_999;
    public const int MinBigBlind = 2;

    /// <summary>Whether the host's settings are in range: a big blind of at least 2 and a buy-in of at least one
    /// big blind.</summary>
    public static bool Valid(PokerRulesDto rules) =>
        rules.BigBlind >= MinBigBlind && rules.BigBlind <= MaxChips && rules.BuyIn >= rules.BigBlind && rules.BuyIn <= MaxChips;

    public static int SmallBlind(PokerRulesDto rules) => rules.BigBlind / 2;

    /// <summary>2 to 14, an ace high.</summary>
    public static int HighRank(byte code) => BlackjackCards.Rank(code) == 0 ? 14 : BlackjackCards.Rank(code) + 1;

    /// <summary>The best five-card hand among five to seven cards.</summary>
    public static PokerHandValue Evaluate(IReadOnlyList<byte> cards)
    {
        if (cards.Count < 5)
        {
            return new PokerHandValue(0, PokerHandRank.None, []);
        }
        var best = new PokerHandValue(-1, PokerHandRank.None, []);
        var pick = new byte[5];
        var n = cards.Count;
        for (var a = 0; a < n - 4; a++)
        {
            for (var b = a + 1; b < n - 3; b++)
            {
                for (var c = b + 1; c < n - 2; c++)
                {
                    for (var d = c + 1; d < n - 1; d++)
                    {
                        for (var e = d + 1; e < n; e++)
                        {
                            pick[0] = cards[a];
                            pick[1] = cards[b];
                            pick[2] = cards[c];
                            pick[3] = cards[d];
                            pick[4] = cards[e];
                            var (score, rank) = Score(pick);
                            if (score > best.Score)
                            {
                                best = new PokerHandValue(score, rank, (byte[])pick.Clone());
                            }
                        }
                    }
                }
            }
        }
        return best;
    }

    /// <summary>Scores exactly five cards: the category in the top bits, then up to five ranks that break ties, four
    /// bits each, most important first.</summary>
    private static (int Score, PokerHandRank Rank) Score(byte[] five)
    {
        Span<int> ranks = stackalloc int[5];
        for (var i = 0; i < 5; i++)
        {
            ranks[i] = HighRank(five[i]);
        }
        ranks.Sort();
        ranks.Reverse();
        var flush = true;
        for (var i = 1; i < 5; i++)
        {
            flush &= BlackjackCards.Suit(five[i]) == BlackjackCards.Suit(five[0]);
        }
        var straightHigh = 0;
        if (ranks[0] - ranks[4] == 4 && Distinct(ranks) == 5)
        {
            straightHigh = ranks[0];
        }
        else if (ranks[0] == 14 && ranks[1] == 5 && ranks[2] == 4 && ranks[3] == 3 && ranks[4] == 2)
        {
            straightHigh = 5;
        }

        // Groups by count, then by rank: four of a kind before the kicker, a pair of kings before a pair of fives.
        Span<int> counts = stackalloc int[15];
        foreach (var r in ranks)
        {
            counts[r]++;
        }
        Span<int> order = stackalloc int[5];
        var groups = 0;
        for (var size = 4; size >= 1; size--)
        {
            for (var r = 14; r >= 2; r--)
            {
                if (counts[r] == size)
                {
                    order[groups++] = r;
                }
            }
        }
        var top = counts[order[0]];
        var second = groups > 1 ? counts[order[1]] : 0;

        PokerHandRank rank;
        if (straightHigh > 0 && flush)
        {
            rank = PokerHandRank.StraightFlush;
        }
        else if (top == 4)
        {
            rank = PokerHandRank.FourOfAKind;
        }
        else if (top == 3 && second == 2)
        {
            rank = PokerHandRank.FullHouse;
        }
        else if (flush)
        {
            rank = PokerHandRank.Flush;
        }
        else if (straightHigh > 0)
        {
            rank = PokerHandRank.Straight;
        }
        else if (top == 3)
        {
            rank = PokerHandRank.ThreeOfAKind;
        }
        else if (top == 2 && second == 2)
        {
            rank = PokerHandRank.TwoPair;
        }
        else if (top == 2)
        {
            rank = PokerHandRank.Pair;
        }
        else
        {
            rank = PokerHandRank.HighCard;
        }

        var score = (int)rank << 20;
        if (straightHigh > 0)
        {
            return (score | straightHigh << 16, rank);
        }
        for (var i = 0; i < groups; i++)
        {
            score |= order[i] << (16 - i * 4);
        }
        return (score, rank);
    }

    private static int Distinct(ReadOnlySpan<int> sorted)
    {
        var distinct = 1;
        for (var i = 1; i < sorted.Length; i++)
        {
            if (sorted[i] != sorted[i - 1])
            {
                distinct++;
            }
        }
        return distinct;
    }
}
