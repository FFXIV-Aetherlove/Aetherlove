using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Dalamud.Game.Text;

namespace AetherOS.Apps.VenueGames.Engine;

internal enum AosKind
{
    Start,
    Turn,
    Call,
    RoundOpen,
    RoundClosed,
    Result,
    Other,
}

/// <summary>One line a Venue Games app posted. Which fields are set depends on <see cref="Kind"/>:
/// a start line has the title, settings and players (and the first turn in a turn game); a turn line has
/// <see cref="Name"/>; a call line has <see cref="Name"/> and <see cref="Call"/>; a round line has
/// <see cref="Round"/>; a result line has the winners.</summary>
internal sealed record AosMessage(
    string Code,
    AosKind Kind,
    string Body,
    string? Title,
    string? Descriptor,
    IReadOnlyList<string> Players,
    string? Name,
    string? Call,
    int Round,
    IReadOnlyList<string> Winners);

/// <summary>The lines apps post to chat so another app can follow a game. Every line starts with a tag,
/// <c>[AOS</c> + the game's two-letter code + the game font's dice glyph (<see cref="SeIconChar.Dice"/>, U+E03E,
/// since chat cannot carry emoji) + <c>]</c>. The tag is recognised by its <c>[AOSxx</c> start alone.
/// Line shapes, after the tag:
/// <list type="bullet">
/// <item>start: "Coin Flip (head to head, first to 2). Players: Ann, Bea. [rules] Ann, your turn: ..."; an open
/// game (Battle Royale) has no players list</item>
/// <item>turn: "Bea, your turn: ..."</item>
/// <item>call: "Bea calls Heads."</item>
/// <item>round open (the host pressed Start): "Round 2: everyone still in, roll /dice 999 now"</item>
/// <item>round closed (the host pressed Stop): "Round 2 is closed."</item>
/// <item>result: "[outcome] Winners: Ann, Bea." or "[outcome] No winner."</item>
/// </list></summary>
internal static partial class ChatProtocol
{
    internal static string Tag(string code) => $"[AOS{code}{(char)SeIconChar.Dice}]";

    internal static AosMessage? TryParse(string text)
    {
        var tag = TagPattern().Match(text);
        if (!tag.Success)
        {
            return null;
        }
        var code = tag.Groups["code"].Value;
        var body = tag.Groups["body"].Value.Trim();

        var players = new List<string>();
        var list = PlayersPattern().Match(body);
        if (list.Success)
        {
            players.AddRange(SplitNames(list.Groups["names"].Value));
        }
        var head = HeadPattern().Match(body);
        var turn = TurnPattern().Match(body);
        string? turnName = turn.Success ? turn.Groups["name"].Value.Trim() : null;

        var winners = WinnersPattern().Match(body);
        if (winners.Success || body.EndsWith("No winner.", StringComparison.Ordinal))
        {
            var names = winners.Success ? SplitNames(winners.Groups["names"].Value) : [];
            return new AosMessage(code, AosKind.Result, body, null, null, [], null, null, 0, names);
        }
        if (head.Success)
        {
            return new AosMessage(code, AosKind.Start, body, head.Groups["title"].Value.Trim(),
                head.Groups["desc"].Value.Trim(), players, turnName, null, 0, []);
        }
        var call = CallPattern().Match(body);
        if (call.Success)
        {
            return new AosMessage(code, AosKind.Call, body, null, null, [], call.Groups["name"].Value.Trim(),
                call.Groups["call"].Value, 0, []);
        }
        var round = RoundPattern().Match(body);
        if (round.Success && int.TryParse(round.Groups["round"].Value, out var n))
        {
            return new AosMessage(code, AosKind.RoundClosed, body, null, null, [], null, null, n, []);
        }
        if (turnName is null && OpenPattern().IsMatch(body))
        {
            var opened = OpenedRoundPattern().Match(body);
            var openedRound = opened.Success && int.TryParse(opened.Groups["round"].Value, out var r) ? r : 0;
            return new AosMessage(code, AosKind.RoundOpen, body, null, null, [], null, null, openedRound, []);
        }
        return turnName is not null
            ? new AosMessage(code, AosKind.Turn, body, null, null, [], turnName, null, 0, [])
            : new AosMessage(code, AosKind.Other, body, null, null, [], null, null, 0, []);
    }

    /// <summary>The first "/dice N", "/random N" or "up to N" in a line, or null.</summary>
    internal static int? DiceMax(string body)
    {
        var m = DicePattern().Match(body);
        return m.Success && int.TryParse(m.Groups["max"].Value, out var max) ? max : null;
    }

    private static List<string> SplitNames(string names)
    {
        var result = new List<string>();
        foreach (var name in names.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            result.Add(name);
        }
        return result;
    }

    [GeneratedRegex(@"^\s*\[AOS(?<code>[A-Z]{2})[^\]]*\]\s*(?<body>.*)$")]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"^(?<title>[^(.]+?)\s*\((?<desc>[^)]*)\)\.")]
    private static partial Regex HeadPattern();

    [GeneratedRegex(@"Players:\s*(?<names>[^.]+)\.")]
    private static partial Regex PlayersPattern();

    [GeneratedRegex(@"(?<name>[\p{L}'\- ]+), your turn:")]
    private static partial Regex TurnPattern();

    [GeneratedRegex(@"^(?<name>[\p{L}'\- ]+) calls (?<call>\p{L}+)\.$")]
    private static partial Regex CallPattern();

    [GeneratedRegex(@"^Round (?<round>\d+) is closed\.")]
    private static partial Regex RoundPattern();

    [GeneratedRegex(@"roll /(?:dice|random) \d+ now$")]
    private static partial Regex OpenPattern();

    [GeneratedRegex(@"^Round (?<round>\d+):")]
    private static partial Regex OpenedRoundPattern();

    [GeneratedRegex(@"Winners: (?<names>[^.]+)\.$")]
    private static partial Regex WinnersPattern();

    [GeneratedRegex(@"(?:/dice|/random|up to) (?<max>\d+)")]
    private static partial Regex DicePattern();
}
