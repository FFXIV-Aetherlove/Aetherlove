using System.Collections.Generic;
using System.Text.RegularExpressions;
using AetherOS.Apps.VenueGames.Engine;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using AetherLove.UI;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.VenueGames.Games;

/// <summary>Two players roll in turn. Each roll caps the next one. The first player to roll a 1 loses.</summary>
internal sealed partial class DeathRollGame : VenueGame
{
    private int _startMax = MaxRoll;
    private int _max;

    internal override string Title => "Death Roll";

    internal override string Code => "DR";

    internal override string Blurb => "Two players. Roll under the last roll. A 1 loses.";

    internal override IReadOnlyList<GameChannel> Channels => [GameChannel.Whisper, GameChannel.Party];

    internal override int MinPlayers => 2;

    internal override int MaxPlayers => 2;

    internal override string Rules =>
        $"Two players take turns. The first rolls up to {_startMax}. Each next roll goes up to the last number. Whoever rolls a 1 loses.";

    internal override string ChatRules => "Each roll sets the top of the next roll. Whoever rolls a 1 loses.";

    internal override string SettingsSummary => $"Starts at {_startMax}.";

    internal override string Descriptor => $"from {_startMax}";

    internal override int RollMax => _max;

    internal override string Prompt => Current is { } p ? $"{p.Name}, your turn: {RollText(_max)}" : "";

    internal override void ApplyDescriptor(string descriptor)
    {
        var m = FromPattern().Match(descriptor);
        if (m.Success && int.TryParse(m.Groups["max"].Value, out var max))
        {
            _startMax = System.Math.Clamp(max, 2, MaxRoll);
        }
    }

    protected override void OnStart()
    {
        _max = _startMax;
    }

    internal override void Resync(Player current, string body)
    {
        base.Resync(current, body);
        if (Running && ChatProtocol.DiceMax(body) is { } max)
        {
            _max = System.Math.Clamp(max, 2, MaxRoll);
        }
    }

    internal override Verdict OnRoll(Player p, ChatRoll roll)
    {
        if (Current != p)
        {
            return Verdict.No($"Not their turn. Waiting for {Current?.Name}.");
        }
        if (CheckRange(roll, _max) is { } bad)
        {
            return bad;
        }
        if (roll.Value <= 1)
        {
            p.Out = true;
            Finish($"{p.Name} rolled a 1 and loses the Death Roll.");
            return Verdict.Ok();
        }
        _max = roll.Value;
        AdvanceTurn();
        return Verdict.Ok($"Next roll is {RollText(_max)}.");
    }

    internal override string PlayerStatus(Player p) => p.Out ? "Lost" : p.LastRoll > 0 ? p.LastRoll.ToString() : "";

    internal override void DrawSettings(OsAppContext ctx, float width)
    {
        VgUi.Number(ctx, $"Starting number (2 to {MaxRoll})", "drStart", ref _startMax, 2, MaxRoll, width);
    }

    internal override void DrawBoard(OsAppContext ctx, float width)
    {
        VgBoard.Draw(ctx, Code, width, "Current number", _max.ToString(ctx.Culture));
    }

    [GeneratedRegex(@"from (?<max>\d+)")]
    private static partial Regex FromPattern();
}
