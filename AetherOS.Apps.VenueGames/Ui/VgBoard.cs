using System;
using System.Numerics;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.VenueGames.Ui;

internal static class VgBoard
{
    internal static void Draw(OsAppContext ctx, string code, float width, string caption, string value)
    {
        VgUi.Wrapped(ctx, caption, VgArt.Hint, width);
        var (top, bottom) = code switch
        {
            "CF" => (691f, 881f),
            "HL" => (898f, 1087f),
            "RR" => (1106f, 1304f),
            "BR" => (1320f, 1514f),
            _ => (486f, 675f),
        };
        var at = ImGui.GetCursorScreenPos();
        var height = width * (bottom - top) / 872f;
        VgArt.ImageRegion(ctx, "home-gamba-clean", at, new Vector2(width, height),
            new Vector2(32f / 935f, top / 1683f), new Vector2(904f / 935f, bottom / 1683f));
        var label = UiText.T(ctx, value);
        var available = width * 0.45f - ctx.Px(20f);
        using (VgFonts.Value(label, available, height - ctx.Px(16f))?.Push())
        {
            var size = ImGui.CalcTextSize(label, false, available);
            ImGui.GetWindowDrawList().AddText(ImGui.GetFont(), ImGui.GetFontSize(),
                at + new Vector2(ctx.Px(16f), (height - size.Y) * 0.5f),
                ImGui.GetColorU32(VgArt.Body), label, available);
        }
        ImGui.Dummy(new Vector2(width, height));
    }
}
