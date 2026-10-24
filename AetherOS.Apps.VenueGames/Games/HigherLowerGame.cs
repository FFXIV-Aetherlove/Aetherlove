using System.Collections.Generic;
using System.Text.RegularExpressions;
using AetherOS.Apps.VenueGames.Engine;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using AetherLove.UI;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.VenueGames.Games;

/// <summary>One player against the house. The first roll sets the number; then the player calls higher or
/// lower and rolls, and the roll becomes the new number. Reaching the target streak of right calls wins; a wrong
/// call loses. A tie is a push: same call, roll again.</summary>
internal sealed partial class HigherLowerGame : VenueGame
{
    private const string Higher = "Higher";
    private const string Lower = "Lower";
    private const string Exact = "Exact";
    private static readonly string[] RangeLabels = ["1-50", "1-100", "1-500", "1-999"];
    private static readonly int[] Ranges = [50, 100, 500, MaxRoll];
    private static readonly string[] CallsPlain = [Higher, Lower];
    private static readonly string[] CallsExact = [Higher, Lower, Exact];

    private int _rangeIndex = 1;
    private bool _allowExact;
    private int _target = 3;
    private int? _number;

    private int Range => Ranges[_rangeIndex];

    internal override string Title => "Higher or Lower";

    internal override string Code => "HL";

    internal override string Blurb => "One player. Call higher or lower, then roll.";

    internal override IReadOnlyList<GameChannel> Channels => [GameChannel.Whisper, GameChannel.Party];

    internal override bool AgainstHouse => true;

    internal override int MinPlayers => 1;

    internal override int MaxPlayers => 1;

    internal override string Rules =>
        $"One player against the house. The first roll sets the number. Then call higher or lower and roll again. " +
        $"Get {_target} right in a row to win. One wrong call loses. The same number again is a push: roll again.";

    internal override string ChatRules => $"Call higher or lower, then roll. {_target} right in a row wins. A wrong call loses.";

    internal override string SettingsSummary =>
        $"{_target} in a row, rolls of 1-{Range}{(_allowExact ? ", exact calls allowed" : "")}.";

    internal override string Descriptor => $"up to {Range}, {_target} in a row" + (_allowExact ? ", exact calls" : "");

    internal override int RollMax => Range;

    internal override IReadOnlyList<string> CallOptions => _allowExact ? CallsExact : CallsPlain;

    internal override bool NeedsCall(Player p) => Current == p && _number is not null && p.Call is null;

    internal override string Prompt
    {
        get
        {
            if (Current is not { } p)
            {
                return "";
            }
            if (_number is null)
            {
                return $"{p.Name}, your turn: {RollText(Range)} to set the first number";
            }
            return p.Call is null
                ? $"{p.Name}, your turn: the number is {_number}. Call higher or lower, then {RollText(Range)}"
                : $"{p.Name}, your turn: the number is {_number}. You called {p.Call}. Roll {RollText(Range)}";
        }
    }

    internal override void ApplyDescriptor(string descriptor)
    {
        if (ChatProtocol.DiceMax(descriptor) is { } range)
        {
            var index = System.Array.IndexOf(Ranges, range);
            _rangeIndex = index >= 0 ? index : _rangeIndex;
        }
        var target = TargetPattern().Match(descriptor);
        if (target.Success && int.TryParse(target.Groups["n"].Value, out var n))
        {
            _target = System.Math.Clamp(n, 1, 20);
        }
        _allowExact = descriptor.Contains("exact calls", System.StringComparison.OrdinalIgnoreCase);
    }

    protected override void OnStart()
    {
        _number = null;
    }

    internal override void Resync(Player current, string body)
    {
        base.Resync(current, body);
        var m = NumberPattern().Match(body);
        if (Running && m.Success && int.TryParse(m.Groups["n"].Value, out var number))
        {
            _number = number;
        }
    }

    internal override string? OnChat(Player p, string text)
    {
        if (Current != p || _number is null)
        {
            return null;
        }
        var words = Words(text);
        string? call = null;
        if (words.Contains("higher") || words.Contains("high"))
        {
            call = Higher;
        }
        else if (words.Contains("lower") || words.Contains("low"))
        {
            call = Lower;
        }
        else if (_allowExact && words.Contains("exact"))
        {
            call = Exact;
        }
        if (call is null)
        {
            return null;
        }
        p.Call = call;
        return $"{p.Name} calls {call}.";
    }

    internal override void SetCall(Player p, string call)
    {
        if (p.Call == call || _number is null)
        {
            return;
        }
        p.Call = call;
        Table.Note(LogKind.Info, $"{p.Name} calls {call}.");
    }

    internal override Verdict OnRoll(Player p, ChatRoll roll)
    {
        if (Current != p)
        {
            return Verdict.No($"Not their turn. Waiting for {Current?.Name}.");
        }
        if (CheckRange(roll, Range) is { } bad)
        {
            return bad;
        }
        if (_number is not { } previous)
        {
            _number = roll.Value;
            return Verdict.Ok($"The number is {roll.Value}.");
        }
        if (p.Call is null)
        {
            return Verdict.No("No call yet. Call higher or lower first.");
        }
        if (roll.Value == previous && p.Call != Exact)
        {
            return Verdict.Ok("Same number. That is a push, roll again.");
        }
        var right = p.Call switch
        {
            Higher => roll.Value > previous,
            Lower => roll.Value < previous,
            _ => roll.Value == previous,
        };
        p.Call = null;
        _number = roll.Value;
        if (!right)
        {
            p.Out = true;
            Finish($"Wrong call after {p.Score} right. The house wins Higher or Lower.");
            return Verdict.Ok("Wrong.");
        }
        p.Score++;
        if (p.Score >= _target)
        {
            Finish($"{p.Name} gets {p.Score} right in a row and wins Higher or Lower.");
        }
        return Verdict.Ok($"Right. {p.Score} of {_target}.");
    }

    internal override string PlayerStatus(Player p) => $"{p.Score} of {_target}";

    internal override void DrawSettings(OsAppContext ctx, float width)
    {
        VgUi.Label(ctx, "Range");
        VgUi.Choice(ctx, "hlRange", RangeLabels, ref _rangeIndex, width);
        VgUi.Number(ctx, "Right calls in a row to win", "hlTarget", ref _target, 1, 20, width);
        ImGui.Dummy(new System.Numerics.Vector2(0f, ctx.Px(4f)));
        ImGui.Checkbox(UiText.T(ctx, "Allow an exact call") + "##hlExact", ref _allowExact);
        HandOnHover();
    }

    internal override void DrawBoard(OsAppContext ctx, float width)
    {
        VgBoard.Draw(ctx, Code, width,
            Current is { } p ? $"Current number ({p.Score} of {_target} right)" : "Current number",
            _number?.ToString(ctx.Culture) ?? "?");
    }

    [GeneratedRegex(@"(?<n>\d+) in a row")]
    private static partial Regex TargetPattern();

    [GeneratedRegex(@"the number is (?<n>\d+)")]
    private static partial Regex NumberPattern();
}
