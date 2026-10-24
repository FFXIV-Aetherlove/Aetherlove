using System.Numerics;
using AetherLove.UI;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.VenueGames.Screens;

/// <summary>The raw chat lines the reader received, with their log kind, so a tester can see how the game
/// prints a roll in their client language and which lines count as rolls.</summary>
internal sealed class ChatCheckScreen
{
    private static readonly string[] FilterLabels = ["Rolls only", "Everything"];

    private readonly IVenueGamesHost _host;
    private int _filter;

    internal ChatCheckScreen(IVenueGamesHost host)
    {
        _host = host;
    }

    internal void Draw(OsAppContext ctx)
    {
        var width = ImGui.GetWindowSize().X - ctx.Px(VgUi.PadX) * 2f;
        ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        VgUi.Choice(ctx, "vgFilter", FilterLabels, ref _filter, width);
        if (!_host.InGame)
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            VgUi.Text(ctx, VgArt.Hint, "Not in the game. There is no chat to read.");
        }

        var lines = _host.RecentRaw();
        VgUi.Card(ctx, width, w =>
        {
            var shown = 0;
            for (var i = lines.Count - 1; i >= 0; i--)
            {
                var line = lines[i];
                if (_filter == 0 && !line.IsRoll)
                {
                    continue;
                }
                shown++;
                var head = $"{line.Utc.ToLocalTime():HH:mm:ss}  kind {line.LogKind}";
                if (line.Sender.Length > 0)
                {
                    head += $"  {line.Sender}";
                }
                VgUi.Text(ctx, line.IsRoll ? UiColors.SparkGold : VgArt.Hint, head);
                VgUi.Wrapped(ctx, line.Text, VgArt.Body, w);
                ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
            }
            if (shown == 0)
            {
                VgUi.Text(ctx, VgArt.Hint, "Nothing yet.");
            }
        });
        ImGui.Dummy(new Vector2(0f, ctx.Px(40f)));
    }
}
