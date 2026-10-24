using System;
using System.Collections.Generic;
using System.Numerics;
using AetherLove.UI;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.VenueGames.Screens;

/// <summary>For a player at someone else's table: the last rolls seen in chat and one-click roll buttons.
/// Nothing is linked to the host; it reads the same chat the host does.</summary>
internal sealed class HelperScreen
{
    private static readonly int[] Presets = [2, 6, 100, IVenueGamesHost.MaxRoll];

    private readonly IVenueGamesHost _host;
    private readonly IReadOnlyList<ChatRoll> _recent;
    private readonly Action _onRoll;
    private static readonly string[] WhereLabels = ["Party (/dice)", "Nearby (/random)"];
    private int _custom = 100;
    private int _where;

    internal HelperScreen(IVenueGamesHost host, IReadOnlyList<ChatRoll> recent, Action onRoll)
    {
        _onRoll = onRoll;
        _host = host;
        _recent = recent;
    }

    internal void Draw(OsAppContext ctx)
    {
        var width = ImGui.GetWindowSize().X - ctx.Px(VgUi.PadX) * 2f;
        var inGame = _host.InGame;
        var last = _recent.Count > 0 ? _recent[^1] : null;

        ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        VgUi.Choice(ctx, "vgHelpWhere", WhereLabels, ref _where, width);

        VgUi.Section(ctx, "Death Roll");
        VgUi.Card(ctx, width, w =>
        {
            if (last is null)
            {
                VgUi.Wrapped(ctx, "No rolls seen yet. When someone rolls, you can roll up to their number here.",
                    VgArt.Hint, w);
                return;
            }
            VgUi.Text(ctx, VgArt.Hint, $"Last roll: {last.Name}");
            using (ctx.TitleFont?.Push())
            {
                ImGui.TextUnformatted(last.Value.ToString());
            }
            var canRoll = inGame && last.Value > 1;
            if (VgUi.Button(ctx, $"/dice {last.Value}##vgHelpLast", w, primary: true, enabled: canRoll))
            {
                Roll(last.Value);
            }
        });

        VgUi.Section(ctx, "Quick rolls");
        VgUi.Card(ctx, width, w =>
        {
            var gap = ctx.Px(6f);
            var bw = (w - gap * (Presets.Length - 1)) / Presets.Length;
            for (var i = 0; i < Presets.Length; i++)
            {
                if (i > 0)
                {
                    ImGui.SameLine(0f, gap);
                }
                if (VgUi.Button(ctx, $"/dice {Presets[i]}##vgPreset{i}", bw, enabled: inGame))
                {
                    Roll(Presets[i]);
                }
            }
            ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
            var rollW = ctx.Px(90f);
            ImGui.SetNextItemWidth(w - rollW - gap);
            using (VgUi.TallFrame(ctx))
            {
                if (ImGui.InputInt("##vgCustom", ref _custom, 0))
                {
                    _custom = Math.Clamp(_custom, 2, IVenueGamesHost.MaxRoll);
                }
            }
            ImGui.SameLine(0f, gap);
            if (VgUi.Button(ctx, "Roll##vgCustomRoll", rollW, enabled: inGame))
            {
                Roll(_custom);
            }
            if (!inGame)
            {
                VgUi.Text(ctx, VgArt.Hint, "Rolling only works in the game.");
            }
        });

        VgUi.Section(ctx, "Recent rolls");
        VgUi.Card(ctx, width, w =>
        {
            if (_recent.Count == 0)
            {
                VgUi.Text(ctx, VgArt.Hint, "Nothing yet.");
                return;
            }
            for (var i = _recent.Count - 1; i >= 0; i--)
            {
                var r = _recent[i];
                var range = r.Max is { } max ? $" (1-{max})" : "";
                VgUi.Wrapped(ctx, $"{r.Utc.ToLocalTime():HH:mm:ss}  {r.Name}: {r.Value}{range}", VgArt.Body, w);
            }
        });
        ImGui.Dummy(new Vector2(0f, ctx.Px(40f)));
    }

    private void Roll(int max)
    {
        _host.Roll(max, _where == 0);
        _onRoll();
    }
}
