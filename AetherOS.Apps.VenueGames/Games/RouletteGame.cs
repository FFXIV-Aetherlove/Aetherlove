using System.Collections.Generic;
using System.Numerics;
using System.Text.RegularExpressions;
using AetherOS.Apps.VenueGames.Engine;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using AetherLove.UI;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.VenueGames.Games;

/// <summary>Six chambers on <c>/dice 6</c>. A roll at or under the number of loaded chambers is a bang.
/// Every roll is a fresh spin, so the odds do not shift as the turns go round.</summary>
internal sealed partial class RouletteGame : VenueGame
{
    private const int Chambers = 6;
    private const int MaxLoaded = Chambers - 1;
    private static readonly string[] ModeLabels = ["First bang", "Last standing", "Rising danger"];

    private int _mode = 1;
    private int _startLoaded = 1;
    private int _loaded;
    private string? _lastShot;
    private bool _lastShotKilled;

    internal override string Title => "Russian Roulette";

    internal override string Code => "RR";

    internal override string Blurb => "A party game for 2 to 8. A bang puts you out.";

    internal override IReadOnlyList<GameChannel> Channels => [GameChannel.Whisper, GameChannel.Party];

    internal override int MinPlayers => 2;

    internal override int MaxPlayers => 8;

    internal override string Rules => _mode switch
    {
        0 => $"Players take turns rolling a 6-sided die. A roll of {LoadedText(_startLoaded)} is a bang. The first player to hit a bang loses.",
        1 => $"Players take turns rolling a 6-sided die. A roll of {LoadedText(_startLoaded)} is a bang and puts you out. The last player left wins.",
        _ => $"Players take turns rolling a 6-sided die. A roll of {LoadedText(_startLoaded)} is a bang and puts you out. Each new round adds one more bang number. The last player left wins.",
    };

    internal override string ChatRules => _mode switch
    {
        0 => $"A roll of {LoadedText(_startLoaded)} is a bang. The first bang loses.",
        1 => $"A roll of {LoadedText(_startLoaded)} is a bang and puts you out. The last player left wins.",
        _ => $"A roll of {LoadedText(_startLoaded)} is a bang and puts you out. Each round adds one more bang number.",
    };

    internal override string SettingsSummary => $"{ModeLabels[_mode]}, bang on {LoadedText(_startLoaded)} of 6.";

    internal override string Descriptor =>
        $"{ModeLabels[_mode].ToLowerInvariant()}, bang on {LoadedText(_startLoaded)}";

    internal override int RollMax => Chambers;

    internal override string Prompt => Current is { } p ? $"{p.Name}, your turn: pull the trigger, {RollText(Chambers)}" : "";

    internal override void ApplyDescriptor(string descriptor)
    {
        for (var i = 0; i < ModeLabels.Length; i++)
        {
            if (descriptor.Contains(ModeLabels[i], System.StringComparison.OrdinalIgnoreCase))
            {
                _mode = i;
            }
        }
        var m = BangPattern().Match(descriptor);
        if (m.Success)
        {
            var top = m.Groups["to"].Success ? m.Groups["to"].Value : m.Groups["from"].Value;
            if (int.TryParse(top, out var loaded))
            {
                _startLoaded = System.Math.Clamp(loaded, 1, MaxLoaded);
            }
        }
    }

    internal override string TellText => Table.Notice ?? (_lastShot is { } shot ? $"{shot} {Prompt}" : Prompt);

    protected override void OnStart()
    {
        _loaded = _startLoaded;
        _lastShot = null;
        _lastShotKilled = false;
    }

    protected override void OnNewRound()
    {
        if (_mode == 2 && _loaded < MaxLoaded)
        {
            _loaded++;
            Table.Note(LogKind.Info, $"Round {Round}: {LoadedText(_loaded)} is now a bang.");
        }
    }

    internal override Verdict OnRoll(Player p, ChatRoll roll)
    {
        if (Current != p)
        {
            return Verdict.No($"Not their turn. Waiting for {Current?.Name}.");
        }
        if (CheckRange(roll, Chambers) is { } bad)
        {
            return bad;
        }
        if (roll.Value > _loaded)
        {
            _lastShot = $"Click. {p.Name} is still alive.";
            _lastShotKilled = false;
            AdvanceTurn();
            return Verdict.Ok(_lastShot);
        }
        p.Out = true;
        _lastShot = $"Bang! {p.Name} is dead.";
        _lastShotKilled = true;
        if (_mode == 0)
        {
            Finish($"Bang! {p.Name} is dead and loses Russian Roulette.");
            return Verdict.Ok(_lastShot);
        }
        if (AliveCount == 1 && FirstAlive() is { } last)
        {
            Finish($"{last.Name} is the last player standing and wins Russian Roulette.");
            return Verdict.Ok(_lastShot);
        }
        AdvanceTurn();
        return Verdict.Ok(_lastShot);
    }

    private static string LoadedText(int loaded) => loaded == 1 ? "1" : $"1 to {loaded}";

    internal override void DrawSettings(OsAppContext ctx, float width)
    {
        VgUi.Label(ctx, "Mode");
        VgUi.Choice(ctx, "rrMode", ModeLabels, ref _mode, width);
        VgUi.Number(ctx, "Bang numbers at the start", "rrLoaded", ref _startLoaded, 1, MaxLoaded, width);
    }

    internal override void DrawBoard(OsAppContext ctx, float width)
    {
        if (_lastShot is { } shot)
        {
            using (ctx.TitleFont?.Push())
            {
                VgUi.Wrapped(ctx, shot, _lastShotKilled ? UiColors.Danger : UiColors.Success, width);
            }
            ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
        }
        VgBoard.Draw(ctx, Code, width, $"Bang on {LoadedText(_loaded)} of {Chambers}", $"{_loaded} / {Chambers}");
    }

    [GeneratedRegex(@"bang on (?<from>\d+)(?: to (?<to>\d+))?")]
    private static partial Regex BangPattern();
}
