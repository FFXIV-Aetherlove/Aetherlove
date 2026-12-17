using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AetherOS.Apps.VenueGames.Engine;

internal enum BingoLineKind
{
    Open,
    Start,
    Tickets,
    Pull,
    Call,
    NotBingo,
    Result,
}

internal sealed record BingoTicket(string Name, int Count);

/// <summary>One Bingo line. Which fields are set depends on <see cref="Kind"/>.</summary>
internal sealed record BingoLine(
    BingoLineKind Kind,
    int Price,
    bool FullCard,
    int GameId,
    IReadOnlyList<BingoTicket> Tickets,
    int Number,
    int Count,
    string? Name,
    IReadOnlyList<string> Winners);

/// <summary>Bingo's chat lines, tagged <c>[AOSBG]</c> like every Venue Games line. The host posts all but the call;
/// a player's phone posts the call. Shapes, after the tag:
/// <list type="bullet">
/// <item>open: "Bingo is open. Win with one line. A ticket costs 5000 gil. Trade the gil to the host for a card in Venue Games."</item>
/// <item>start: "Session starting. Game 4821. Win with a full card."</item>
/// <item>tickets: "Tickets: Ann Lee, Bea Kay x2." A name's count replaces any count posted before.</item>
/// <item>pull: "Number 12: G 52."</item>
/// <item>call (from the player): "Ann Lee calls Bingo!"</item>
/// <item>not a bingo: "Ann Lee's card is not a bingo. The game goes on."</item>
/// <item>result: "Bingo! Winners: Ann Lee." or "The game is over. No winner."</item>
/// </list></summary>
internal static partial class BingoProtocol
{
    internal const string Code = "BG";
    internal const int MaxTicketsEach = 4;
    private const int TicketChunk = 300;

    internal static string Open(int price, bool fullCard) =>
        $"{ChatProtocol.Tag(Code)} Bingo is open. Win with {Win(fullCard)}. A ticket costs {price.ToString(CultureInfo.InvariantCulture)} gil. Trade the gil to the host for a card in Venue Games.";

    internal static string Start(int gameId, bool fullCard) =>
        $"{ChatProtocol.Tag(Code)} Session starting. Game {gameId.ToString(CultureInfo.InvariantCulture)}. Win with {Win(fullCard)}.";

    /// <summary>The ticket list in as many lines as it takes to stay well under a chat line's length.</summary>
    internal static IReadOnlyList<string> Tickets(IEnumerable<BingoTicket> tickets)
    {
        var lines = new List<string>();
        var current = new StringBuilder();
        foreach (var ticket in tickets)
        {
            var item = ticket.Count > 1 ? $"{ticket.Name} x{ticket.Count}" : ticket.Name;
            if (current.Length > 0 && current.Length + item.Length > TicketChunk)
            {
                lines.Add($"{ChatProtocol.Tag(Code)} Tickets: {current}.");
                current.Clear();
            }
            if (current.Length > 0)
            {
                current.Append(", ");
            }
            current.Append(item);
        }
        if (current.Length > 0)
        {
            lines.Add($"{ChatProtocol.Tag(Code)} Tickets: {current}.");
        }
        return lines;
    }

    internal static string Pull(int count, int number) =>
        $"{ChatProtocol.Tag(Code)} Number {count.ToString(CultureInfo.InvariantCulture)}: {BingoCards.Ball(number)}.";

    internal static string Call(string name) => $"{ChatProtocol.Tag(Code)} {name} calls Bingo!";

    internal static string NotBingo(string name) => $"{ChatProtocol.Tag(Code)} {name}'s card is not a bingo. The game goes on.";

    internal static string Result(IReadOnlyList<string> winners) => winners.Count > 0
        ? $"{ChatProtocol.Tag(Code)} Bingo! Winners: {string.Join(", ", winners)}."
        : $"{ChatProtocol.Tag(Code)} The game is over. No winner.";

    private static string Win(bool fullCard) => fullCard ? "a full card" : "one line";

    internal static BingoLine? TryParse(string text)
    {
        var tag = TagPattern().Match(text);
        if (!tag.Success)
        {
            return null;
        }
        var body = tag.Groups["body"].Value.Trim();

        var open = OpenPattern().Match(body);
        if (open.Success && int.TryParse(open.Groups["price"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var price))
        {
            return Line(BingoLineKind.Open, price: price, fullCard: IsFull(open));
        }
        var start = StartPattern().Match(body);
        if (start.Success && int.TryParse(start.Groups["id"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            return Line(BingoLineKind.Start, fullCard: IsFull(start), gameId: id);
        }
        var tickets = TicketsPattern().Match(body);
        if (tickets.Success)
        {
            return Line(BingoLineKind.Tickets, tickets: ParseTickets(tickets.Groups["list"].Value));
        }
        var pull = PullPattern().Match(body);
        if (pull.Success && int.TryParse(pull.Groups["count"].Value, out var count)
            && int.TryParse(pull.Groups["n"].Value, out var number) && number is >= 1 and <= BingoCards.Balls)
        {
            return Line(BingoLineKind.Pull, number: number, count: count);
        }
        var call = CallPattern().Match(body);
        if (call.Success)
        {
            return Line(BingoLineKind.Call, name: call.Groups["name"].Value.Trim());
        }
        var refused = NotBingoPattern().Match(body);
        if (refused.Success)
        {
            return Line(BingoLineKind.NotBingo, name: refused.Groups["name"].Value.Trim());
        }
        var winners = WinnersPattern().Match(body);
        if (winners.Success)
        {
            var names = new List<string>();
            foreach (var name in winners.Groups["names"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                names.Add(name);
            }
            return Line(BingoLineKind.Result, winners: names);
        }
        if (body.EndsWith("No winner.", StringComparison.Ordinal))
        {
            return Line(BingoLineKind.Result);
        }
        return null;
    }

    private static bool IsFull(Match match) => match.Groups["win"].Value == "a full card";

    private static List<BingoTicket> ParseTickets(string list)
    {
        var result = new List<BingoTicket>();
        foreach (var item in list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var match = TicketPattern().Match(item);
            if (!match.Success)
            {
                continue;
            }
            var count = match.Groups["n"].Success && int.TryParse(match.Groups["n"].Value, out var n) ? n : 1;
            result.Add(new BingoTicket(match.Groups["name"].Value.Trim(), Math.Clamp(count, 0, MaxTicketsEach)));
        }
        return result;
    }

    private static BingoLine Line(BingoLineKind kind, int price = 0, bool fullCard = false, int gameId = 0,
                                  IReadOnlyList<BingoTicket>? tickets = null, int number = 0, int count = 0,
                                  string? name = null, IReadOnlyList<string>? winners = null) =>
        new(kind, price, fullCard, gameId, tickets ?? [], number, count, name, winners ?? []);

    [GeneratedRegex(@"^\s*\[AOSBG[^\]]*\]\s*(?<body>.*)$")]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"^Bingo is open\. Win with (?<win>one line|a full card)\. A ticket costs (?<price>\d{1,9}) gil\.")]
    private static partial Regex OpenPattern();

    [GeneratedRegex(@"^Session starting\. Game (?<id>\d{1,9})\. Win with (?<win>one line|a full card)\.")]
    private static partial Regex StartPattern();

    [GeneratedRegex(@"^Tickets: (?<list>.+)\.$")]
    private static partial Regex TicketsPattern();

    [GeneratedRegex(@"^(?<name>[\p{L}'\- ]+?)(?: x(?<n>\d))?$")]
    private static partial Regex TicketPattern();

    [GeneratedRegex(@"^Number (?<count>\d{1,2}): [BINGO] (?<n>\d{1,2})\.$")]
    private static partial Regex PullPattern();

    [GeneratedRegex(@"^(?<name>[\p{L}'\- ]+) calls Bingo!$")]
    private static partial Regex CallPattern();

    [GeneratedRegex(@"^(?<name>[\p{L}'\- ]+)'s card is not a bingo\.")]
    private static partial Regex NotBingoPattern();

    [GeneratedRegex(@"Winners: (?<names>[^.]+)\.$")]
    private static partial Regex WinnersPattern();
}
