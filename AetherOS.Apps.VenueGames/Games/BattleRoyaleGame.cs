using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.RegularExpressions;
using AetherOS.Apps.VenueGames.Engine;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using AetherLove.UI;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.VenueGames.Games;

/// <summary>An open game played in rounds the host starts and stops. Nobody is seated up front: whoever rolls
/// during round 1 is in (party members when played in party chat, anyone nearby in yell or shout). Only a player's first roll of a round
/// counts. Stop applies the rule: the elimination rules cut players, "closest" names the roll nearest the target
/// and sends a tie back for another round, and "highest and lowest" names the highest and the lowest roll each
/// round (truth or dare: the highest asks the lowest) without putting anyone out. The host starts each next
/// round.</summary>
internal sealed partial class BattleRoyaleGame : VenueGame
{
    private const int LowestOut = 0;
    private const int HighestOut = 1;
    private const int BottomOut = 2;
    private const int Closest = 3;
    private const int HighestAndLowest = 4;
    private static readonly string[] RuleLabels = ["Lowest", "Highest", "Bottom X", "Closest", "Highest & Lowest"];

    private int _max = MaxRoll;
    private int _rule;
    private int _cut = 2;
    private int _target = 500;
    private bool _roundOpen;
    private Player? _highest;
    private Player? _lowest;
    private int _highestRoll;
    private int _lowestRoll;
    private string? _roundResult;
    private int _roundResultFor;

    internal override string Title => "Battle Royale";

    internal override string Code => "BR";

    internal override string Blurb => "Anyone can play. The lowest roll is out.";

    internal override IReadOnlyList<GameChannel> Channels => [GameChannel.Party, GameChannel.Yell, GameChannel.Shout];

    private string Who => Table.Channel == GameChannel.Party ? "everyone in the party" : "everyone nearby";

    internal override string Rules => _rule switch
    {
        LowestOut => $"Press Start, and {Who} rolls {RollText(_max)}. Press Stop to end the round. The lowest roll is out. Rounds go on until one player is left.",
        HighestOut => $"Press Start, and {Who} rolls {RollText(_max)}. Press Stop to end the round. The highest roll is out. Rounds go on until one player is left.",
        BottomOut => $"Press Start, and {Who} rolls {RollText(_max)}. Press Stop to end the round. The {_cut} lowest rolls are out. Rounds go on until one player is left.",
        HighestAndLowest => $"Press Start, and {Who} rolls {RollText(_max)}. Press Stop to end the round. The app names the highest and the lowest roll. Nobody is out.",
        _ => $"Press Start, and {Who} rolls {RollText(_max)}. Press Stop to end the round. The roll closest to {_target} wins. Tied players roll again.",
    };

    internal override string ChatRules => _rule switch
    {
        LowestOut => "Roll once each round. The lowest roll is out. Only your first roll counts.",
        HighestOut => "Roll once each round. The highest roll is out. Only your first roll counts.",
        BottomOut => $"Roll once each round. The {_cut} lowest rolls are out. Only your first roll counts.",
        HighestAndLowest => "Roll once each round. Each round names the highest and the lowest roll. Only your first roll counts.",
        _ => $"Closest to {_target} wins. Only your first roll counts.",
    };

    private string RuleText => _rule switch
    {
        LowestOut => "lowest out",
        HighestOut => "highest out",
        BottomOut => $"bottom {_cut} out",
        HighestAndLowest => "highest and lowest",
        _ => $"closest to {_target}",
    };

    internal override string StopHint => _rule == HighestAndLowest
        ? "Stop ends the round and names the highest and the lowest roll."
        : base.StopHint;

    internal override string RoundClosedLine(int round) =>
        _roundResult is { } result && _roundResultFor == round
            ? $"{base.RoundClosedLine(round)} {result}"
            : base.RoundClosedLine(round);

    internal override string SettingsSummary =>
        $"{char.ToUpperInvariant(RuleText[0])}{RuleText[1..]}, rolls of 1-{_max}, open to {Who}.";

    internal override string Descriptor => $"{RuleText}, up to {_max}";

    internal override bool GroupRounds => true;

    internal override bool OpenSeating => true;

    internal override bool AcceptsNewPlayers => Running && _roundOpen && (Round == 1 || _rule == HighestAndLowest);

    internal override bool PartyOnly => Table.Channel == GameChannel.Party;

    internal override bool RoundOpen => _roundOpen;

    internal override bool CanOpenRound => Running && !_roundOpen;

    internal override bool CanCloseRound => Running && _roundOpen;

    internal override int MinPlayers => 0;

    internal override Player? Current => null;

    internal override int RollMax => _max;

    internal override string Prompt
    {
        get
        {
            if (!_roundOpen)
            {
                return $"Round {Round} starts when the host presses Start.";
            }
            if (_rule == Closest)
            {
                return Round == 1
                    ? $"Closest to {_target} wins: roll {RollText(_max)} now"
                    : $"Tie-break, closest to {_target}: {string.Join(", ", Names(Alive))}, roll {RollText(_max)} now";
            }
            if (Round == 1)
            {
                return $"Round 1: roll {RollText(_max)} now";
            }
            return _rule == HighestAndLowest
                ? $"Round {Round}: everyone, roll {RollText(_max)} now"
                : $"Round {Round}: everyone still in, roll {RollText(_max)} now";
        }
    }

    internal override void ApplyDescriptor(string descriptor)
    {
        if (ChatProtocol.DiceMax(descriptor) is { } max)
        {
            _max = Math.Clamp(max, 2, MaxRoll);
        }
        var closest = ClosestPattern().Match(descriptor);
        var bottom = BottomPattern().Match(descriptor);
        if (descriptor.Contains("highest and lowest", StringComparison.OrdinalIgnoreCase))
        {
            _rule = HighestAndLowest;
        }
        else if (closest.Success && int.TryParse(closest.Groups["n"].Value, out var target))
        {
            _rule = Closest;
            _target = target;
        }
        else if (bottom.Success && int.TryParse(bottom.Groups["n"].Value, out var cut))
        {
            _rule = BottomOut;
            _cut = Math.Clamp(cut, 1, 20);
        }
        else
        {
            _rule = descriptor.Contains("highest out", StringComparison.OrdinalIgnoreCase) ? HighestOut : LowestOut;
        }
    }

    protected override void OnStart()
    {
        _roundOpen = true;
        _highest = null;
        _lowest = null;
        _roundResult = null;
    }

    internal override void OpenRound()
    {
        if (!CanOpenRound)
        {
            return;
        }
        ClearRolls();
        _roundOpen = true;
        Table.Note(LogKind.Info, $"Round {Round} started.");
    }

    internal override void CloseRound()
    {
        if (!CanCloseRound)
        {
            return;
        }
        _roundOpen = false;
        Resolve();
    }

    internal override bool WaitingFor(Player p) => _roundOpen && !p.Done;

    internal override Verdict OnRoll(Player p, ChatRoll roll)
    {
        if (!_roundOpen)
        {
            return Verdict.No("The round is not running.");
        }
        if (p.Done && !roll.ByHand)
        {
            return p.RoundRoll is { } first
                ? Verdict.No($"Only the first roll counts. {p.Name} already rolled {first} this round.")
                : Verdict.No($"Only the first roll counts. {p.Name}'s first roll this round was not valid.");
        }
        if (CheckRange(roll, _max) is { } bad)
        {
            if (roll.ByHand)
            {
                return bad;
            }
            p.Done = true;
            return Verdict.WrongRoll(
                $"It was not {RollText(_max)}. Only the first roll counts, so {p.Name} has no roll this round.");
        }
        p.RoundRoll = roll.Value;
        p.Done = true;
        return Verdict.Ok();
    }

    internal override string PlayerStatus(Player p)
    {
        if (p.Out)
        {
            return "Out";
        }
        if (p.RoundRoll is { } v)
        {
            return _rule == Closest ? $"{v} (off by {Math.Abs(v - _target)})" : v.ToString();
        }
        if (!_roundOpen && p == _highest)
        {
            return "Highest";
        }
        if (!_roundOpen && p == _lowest)
        {
            return "Lowest";
        }
        return p.Done ? "No roll" : _roundOpen ? "..." : "";
    }

    internal override void DrawSettings(OsAppContext ctx, float width)
    {
        VgUi.Number(ctx, $"Roll range (2 to {MaxRoll})", "brMax", ref _max, 2, MaxRoll, width);
        VgUi.Label(ctx, "Rule");
        VgUi.Choice(ctx, "brRule", RuleLabels, ref _rule, width);
        if (_rule == BottomOut)
        {
            VgUi.Number(ctx, "Players cut each round", "brCut", ref _cut, 1, 20, width);
        }
        else if (_rule == Closest)
        {
            VgUi.Number(ctx, "Target number", "brTarget", ref _target, 1, _max, width);
        }
    }

    internal override void DrawBoard(OsAppContext ctx, float width)
    {
        var rolled = 0;
        foreach (var p in Alive)
        {
            if (p.RoundRoll is not null)
            {
                rolled++;
            }
        }
        if (_highest is { } highest && _lowest is { } lowest)
        {
            using (ctx.TitleFont?.Push())
            {
                VgUi.Wrapped(ctx, $"Highest: {highest.Name} ({_highestRoll})", UiColors.Success, width);
                VgUi.Wrapped(ctx, $"Lowest: {lowest.Name} ({_lowestRoll})", UiColors.Danger, width);
            }
            ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
        }
        VgBoard.Draw(ctx, Code, width, _roundOpen ? $"Round {Round} is running" : $"Round {Round} has not started",
            rolled.ToString(ctx.Culture));
        var countsAll = _rule == HighestAndLowest || Round == 1 && _roundOpen;
        VgUi.Wrapped(ctx, countsAll ? $"{rolled} rolled so far" : $"{AliveCount} still in, {rolled} rolled",
            VgArt.Hint, width);
    }

    private void Resolve()
    {
        _roundResult = null;
        var rolled = new List<Player>();
        var missed = new List<Player>();
        foreach (var p in Alive)
        {
            (p.RoundRoll is null ? missed : rolled).Add(p);
        }
        if (rolled.Count == 0)
        {
            Table.Note(LogKind.Info, $"Nobody rolled in round {Round}. Press Start to roll again.");
            return;
        }
        rolled.Sort((a, b) => a.RoundRoll!.Value.CompareTo(b.RoundRoll!.Value));

        if (_rule == Closest)
        {
            ResolveClosest(rolled, missed);
            return;
        }
        if (_rule == HighestAndLowest)
        {
            ResolveHighestAndLowest(rolled);
            return;
        }

        var cut = new List<Player>(missed);
        switch (_rule)
        {
            case LowestOut:
                cut.AddRange(TiedAt(rolled, rolled[0].RoundRoll!.Value));
                break;
            case HighestOut:
                cut.AddRange(TiedAt(rolled, rolled[^1].RoundRoll!.Value));
                break;
            default:
                for (var i = 0; i < _cut && i < rolled.Count; i++)
                {
                    cut.Add(rolled[i]);
                }
                break;
        }

        if (rolled.Count == 1 && missed.Count == 0)
        {
            Finish($"{rolled[0].Name} is the only player and wins the Battle Royale.");
            return;
        }
        if (cut.Count >= AliveCount)
        {
            Table.Note(LogKind.Info, $"Round {Round} would put everyone out. Press Start to roll again.");
            return;
        }

        Eliminate(cut, $"Round {Round} out");
        if (AliveCount == 1 && FirstAlive() is { } last)
        {
            Finish($"{last.Name} wins the Battle Royale.");
            return;
        }
        NextRound();
    }

    private void ResolveClosest(List<Player> rolled, List<Player> missed)
    {
        var best = int.MaxValue;
        foreach (var p in rolled)
        {
            best = Math.Min(best, Math.Abs(p.RoundRoll!.Value - _target));
        }
        var winners = new List<Player>();
        var cut = new List<Player>(missed);
        foreach (var p in rolled)
        {
            (Math.Abs(p.RoundRoll!.Value - _target) == best ? winners : cut).Add(p);
        }
        if (cut.Count > 0)
        {
            Eliminate(cut, "Not closest");
        }
        if (winners.Count == 1)
        {
            var w = winners[0];
            Finish($"{w.Name} wins with {w.RoundRoll}, closest to {_target}.");
            return;
        }
        Table.Note(LogKind.Info, $"Tie at {best} away from {_target}: {string.Join(", ", Names(winners))}. They roll again.");
        NextRound();
    }

    /// <summary>Nobody is out: the round names the highest and the lowest roll, and the rounds go on until the host ends
    /// the game. A tie at either end, or a single roll, replays the round.</summary>
    private void ResolveHighestAndLowest(List<Player> rolled)
    {
        _roundResultFor = Round;
        if (rolled.Count < 2)
        {
            _roundResult = "Only one player rolled. Roll again.";
            Table.Note(LogKind.Info, $"Only one player rolled in round {Round}. Press Start to roll again.");
            return;
        }
        var low = rolled[0];
        var high = rolled[^1];
        if (rolled[1].RoundRoll == low.RoundRoll || rolled[^2].RoundRoll == high.RoundRoll)
        {
            _roundResult = "Tie for the highest or lowest roll. Roll again.";
            Table.Note(LogKind.Info, $"Round {Round} has a tie for the highest or lowest roll. Press Start to roll again.");
            return;
        }
        _highest = high;
        _lowest = low;
        _highestRoll = high.RoundRoll!.Value;
        _lowestRoll = low.RoundRoll!.Value;
        _roundResult = $"Highest: {high.Name} ({_highestRoll}). Lowest: {low.Name} ({_lowestRoll}).";
        Table.Note(LogKind.Result, $"Round {Round}: {_roundResult}");
        NextRound();
    }

    protected override void OnNewRound()
    {
        ClearRolls();
    }

    private void Eliminate(List<Player> cut, string heading)
    {
        var names = new List<string>();
        foreach (var p in cut)
        {
            p.Out = true;
            names.Add(p.RoundRoll is { } v ? $"{p.Name} ({v})" : $"{p.Name} (no roll)");
        }
        Table.Note(LogKind.Result, $"{heading}: {string.Join(", ", names)}.");
    }

    private void ClearRolls()
    {
        foreach (var p in Table.Players)
        {
            if (!p.Out)
            {
                p.RoundRoll = null;
                p.Done = false;
            }
        }
    }

    private static IEnumerable<string> Names(IEnumerable<Player> players)
    {
        foreach (var p in players)
        {
            yield return p.Name;
        }
    }

    private static IEnumerable<Player> TiedAt(List<Player> rolled, int value)
    {
        foreach (var p in rolled)
        {
            if (p.RoundRoll == value)
            {
                yield return p;
            }
        }
    }

    [GeneratedRegex(@"closest to (?<n>\d+)")]
    private static partial Regex ClosestPattern();

    [GeneratedRegex(@"bottom (?<n>\d+) out")]
    private static partial Regex BottomPattern();
}
