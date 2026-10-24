using AetherLove.UI;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;

namespace AetherOS.Apps.VenueGames.Ui;

/// <summary>Uses the phone's prebuilt 19, 20, 26 and 34 pixel handles at their baked size.</summary>
internal static class VgFonts
{
    internal static IFontHandle? Body => Ready(UiFonts.Reader) ?? Ready(UiFonts.Body);
    internal static IFontHandle? Button => Ready(UiFonts.H3) ?? Body;
    internal static IFontHandle? Heading => Ready(UiFonts.H2) ?? Button;

    internal static IFontHandle? Value(string text, float width, float height)
    {
        IFontHandle?[] sizes = [Ready(UiFonts.H1), Heading, Button, Body];
        foreach (var size in sizes)
        {
            if (size is null)
            {
                continue;
            }
            using var font = size.Push();
            var measured = ImGui.CalcTextSize(text);
            if (measured.X <= width && measured.Y <= height)
            {
                return size;
            }
        }
        return Body;
    }

    private static IFontHandle? Ready(IFontHandle? font) => font is { Available: true } ? font : null;
}
