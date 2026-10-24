using System.Collections.Generic;
using System.Text.RegularExpressions;
using AetherOS.Apps.VenueGames.Engine;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using AetherLove.UI;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.VenueGames.Games;

/// <summary>One player against the house on a 2-sided die: 1 is heads, 2 is tails. The player calls, then rolls.
/// A right call scores for the player, a wrong call for the house; first to the target wins.</summary>
internal sealed partial class CoinFlipGame : VenueGame
{
    private const string Heads = "Heads";
    private const string Tails = "Tails";
    private static readonly string[] LengthLabels = ["1 flip", "Best of 3", "Best of 5"];
    private static readonly string[] Calls = [Heads, Tails];

    private int _length;
    private int _house;

    private int Target => _length + 1;

    internal override string Title => "Coin Flip";

    internal override string Code => "CF";

    internal override string Blurb => "One player. Call heads or tails, then roll 2.";

    internal override IReadOnlyList<GameChannel> Channels => [GameChannel.Whisper, GameChannel.Party];

    internal override bool AgainstHouse => true;

    internal override int MinPlayers => 1;

    internal override int MaxPlayers => 1;

    internal override string Rules => Target == 1
        ? "One player against the house. Call heads or tails, then roll a 2-sided die. A 1 is heads and a 2 is tails. A right call wins."
        : $"One player against the house. Call heads or tails, then roll a 2-sided die. A 1 is heads and a 2 is tails. A right call scores for you, a wrong call for the house. First to {Target} wins.";

    internal override string ChatRules => Target == 1
        ? "A 1 is heads, a 2 is tails. Call it right to win."
        : $"A 1 is heads, a 2 is tails. First to {Target} right calls wins.";

    internal override string SettingsSummary => LengthLabels[_length] + " against the house.";

    internal override string Descriptor => $"first to {Target}";

    internal override int RollMax => 2;

    internal override IReadOnlyList<string> CallOptions => Calls;

    internal override bool NeedsCall(Player p) => Current == p && p.Call is null;

    internal override string Prompt => Current is not { } p
        ? ""
        : p.Call is null
            ? $"{p.Name}, your turn: call heads or tails, then {RollText(2)}"
            : $"{p.Name}, your turn: you called {p.Call}. Roll {RollText(2)}";

    internal override void ApplyDescriptor(string descriptor)
    {
        var m = FirstToPattern().Match(descriptor);
        if (m.Success && int.TryParse(m.Groups["n"].Value, out var n))
        {
            _length = System.Math.Clamp(n - 1, 0, LengthLabels.Length - 1);
        }
    }

    protected override void OnStart()
    {
        _house = 0;
    }

    internal override string? OnChat(Player p, string text)
    {
        if (Current != p)
        {
            return null;
        }
        var words = Words(text);
        var call = words.Contains("heads") || words.Contains("head") ? Heads
            : words.Contains("tails") || words.Contains("tail") ? Tails
            : null;
        if (call is null)
        {
            return null;
        }
        p.Call = call;
        return $"{p.Name} calls {call}.";
    }

    internal override void SetCall(Player p, string call)
    {
        if (p.Call == call)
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
        if (p.Call is null)
        {
            return Verdict.No("No call yet. Call heads or tails first.");
        }
        if (CheckRange(roll, 2) is { } bad)
        {
            return bad;
        }
        var side = roll.Value == 1 ? Heads : Tails;
        var right = side == p.Call;
        p.Call = null;
        if (right)
        {
            p.Score++;
        }
        else
        {
            _house++;
        }
        if (p.Score >= Target)
        {
            Finish(Target == 1 ? $"{side}. {p.Name} wins the coin flip." : $"{p.Name} wins the coin flip {p.Score} to {_house}.");
        }
        else if (_house >= Target)
        {
            p.Out = true;
            Finish(Target == 1 ? $"{side}. The house wins the coin flip." : $"The house wins the coin flip {_house} to {p.Score}.");
        }
        return Verdict.Ok(right ? $"{side}. Right." : $"{side}. Wrong.");
    }

    internal override string PlayerStatus(Player p) => Target == 1 ? "" : $"{p.Score} to {_house}";

    internal override void DrawSettings(OsAppContext ctx, float width)
    {
        VgUi.Label(ctx, "Length");
        VgUi.Choice(ctx, "cfLen", LengthLabels, ref _length, width);
    }

    internal override void DrawBoard(OsAppContext ctx, float width)
    {
        if (Current is not { } p)
        {
            return;
        }
        VgBoard.Draw(ctx, Code, width, Target == 1 ? "One flip" : $"First to {Target}",
            Target == 1 ? p.Call ?? "?" : $"{p.Score} : {_house}");
    }

    [GeneratedRegex(@"first to (?<n>\d+)")]
    private static partial Regex FirstToPattern();
}
