using System.Collections.Generic;
using System.Numerics;
using AetherOS.Apps.VenueGames.Engine;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace AetherOS.Apps.VenueGames.Screens;

/// <summary>A player's cards as windows of their own outside the phone, one per ticket. They open when the game
/// starts, can be dragged anywhere by their frame, and stamp the same cards the phone shows. ImGui remembers
/// where each one was left. They draw only while the phone is on.</summary>
internal sealed partial class BingoScreen
{
    private readonly HashSet<int> _closedWindows = new();
    private bool _windowsOn = true;
    private OsAppContext? _ctx;

    private sealed class CardWindows(BingoScreen screen) : IVenueGamesOverlay
    {
        public bool Visible => screen.WindowsVisible;

        public void Draw() => screen.DrawWindows();
    }

    private bool WindowsVisible => _ctx is not null && _windowsOn && _role == Role.Player && _gameId != 0
        && TicketsOf(_host.LocalPlayerName) > 0;

    private void ShowWindows()
    {
        _windowsOn = true;
        _closedWindows.Clear();
    }

    private void DrawWindows()
    {
        Drain();
        if (!WindowsVisible || _ctx is not { } ctx)
        {
            return;
        }
        var me = _host.LocalPlayerName!;
        var count = TicketsOf(me);
        for (var ticket = 1; ticket <= count; ticket++)
        {
            if (!_closedWindows.Contains(ticket))
            {
                DrawCardWindow(ctx, me, ticket);
            }
        }
    }

    private void DrawCardWindow(OsAppContext ctx, string me, int ticket)
    {
        var width = ctx.Px(300f);
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.WorkPos + new Vector2(viewport.WorkSize.X * 0.3f + (ticket - 1) * ctx.Px(330f),
            viewport.WorkSize.Y * 0.2f), ImGuiCond.FirstUseEver);
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoScrollbar
            | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.AlwaysAutoResize
            | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoDocking;
        using var style = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(ctx.Px(10f), ctx.Px(10f)))
            .Push(ImGuiStyleVar.WindowRounding, ctx.Px(14f))
            .Push(ImGuiStyleVar.WindowBorderSize, ctx.Px(1.5f))
            .Push(ImGuiStyleVar.ItemSpacing, new Vector2(ctx.Px(6f), ctx.Px(6f)));
        using var colors = ImRaii.PushColor(ImGuiCol.WindowBg, VgArt.Background with { W = 0.96f })
            .Push(ImGuiCol.Border, VgArt.Accent)
            .Push(ImGuiCol.Text, VgArt.Body);
        var open = ImGui.Begin($"##bgCardWindow{ticket}", flags);
        try
        {
            if (open)
            {
                using var font = VgFonts.Body?.Push();
                DrawCardWindowBody(ctx, me, ticket, width);
            }
        }
        finally
        {
            ImGui.End();
        }
    }

    private void DrawCardWindowBody(OsAppContext ctx, string me, int ticket, float width)
    {
        var dl = ImGui.GetWindowDrawList();
        var top = ImGui.GetCursorScreenPos();
        var rowH = ctx.Px(30f);
        var title = UiText.T(ctx, $"Card {ticket}");
        using (VgFonts.Button?.Push())
        {
            var titleSize = ImGui.CalcTextSize(title);
            dl.AddText(top + new Vector2(0f, (rowH - titleSize.Y) * 0.5f), ImGui.GetColorU32(VgArt.Accent), title);
            if (_pulled.Count > 0)
            {
                var ball = BingoCards.Ball(_pulled[^1]);
                var ballSize = ImGui.CalcTextSize(ball);
                dl.AddText(top + new Vector2((width - ballSize.X) * 0.5f, (rowH - ballSize.Y) * 0.5f),
                    ImGui.GetColorU32(VgArt.Body), ball);
            }
        }
        if (VgUi.IconButton(ctx, $"##bgCloseWindow{ticket}", FontAwesomeIcon.Times, "Close",
                top + new Vector2(width - rowH * 0.5f, rowH * 0.5f), ctx.Px(26f)))
        {
            _closedWindows.Add(ticket);
        }
        ImGui.SetCursorScreenPos(top);
        ImGui.Dummy(new Vector2(width, rowH));

        var numbers = BingoCards.Card(_gameId, me, ticket);
        _stamps.TryGetValue(ticket, out var stamps);
        var running = _winners is null;
        var clicked = DrawCard(ctx, $"bgWin{ticket}", numbers, width,
            cell => cell == BingoCards.FreeCell || stamps?.Contains(cell) == true,
            cell => _stampedAt.TryGetValue((ticket, cell), out var at) ? at : -1d, running, indent: false);
        if (clicked >= 0)
        {
            Stamp(ticket, clicked, ImGui.GetTime());
        }

        if (_winners is { } winners)
        {
            var won = winners.Exists(w => string.Equals(w, me, System.StringComparison.OrdinalIgnoreCase));
            var text = won ? "You won" : winners.Count == 0 ? "No winner" : $"Winners: {string.Join(", ", winners)}";
            VgUi.Wrapped(ctx, text, VgArt.Accent, width);
            return;
        }
        if (_pulled.Count == 0)
        {
            VgUi.Wrapped(ctx, "Session starting", VgArt.Accent, width);
        }
        if (DrawBingoButton(ctx, width, !_called))
        {
            CallBingo();
        }
    }
}
