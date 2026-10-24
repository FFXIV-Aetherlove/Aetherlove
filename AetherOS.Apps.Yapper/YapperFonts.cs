using AetherLove.UI;
using Dalamud.Interface.ManagedFontAtlas;

namespace AetherOS.Apps.Yapper;

/// <summary>Yapper's text roles, each a design-px size registered with <see cref="UiFonts"/> when the app is
/// built, so all of them bake in the phone's one font load and rebuild with it.</summary>
internal enum YapperText
{
    /// <summary>13: handles, times, counts, reply actions, nav labels.</summary>
    Meta,

    /// <summary>14: profile stats, inbox previews, supporting sheet copy.</summary>
    Support,

    /// <summary>15: buttons, tabs, inputs.</summary>
    Control,

    /// <summary>16: post and reply bodies, author names, bios.</summary>
    Body,

    /// <summary>18: section headings (Replies, Messages, Today).</summary>
    Section,

    /// <summary>19: the focused yap in a conversation.</summary>
    Parent,

    /// <summary>21: screen, sheet and composer titles, and compose text.</summary>
    Title,

    /// <summary>28: the profile display name.</summary>
    Display,

    /// <summary>30: the Yapper wordmark.</summary>
    Wordmark,
}

internal static class YapperFonts
{
    private static readonly float[] Sizes = [13f, 14f, 15f, 16f, 18f, 19f, 21f, 28f, 30f];

    public static void Preload() => UiFonts.RegisterSizes("yapper", Sizes);

    public static float DesignPx(YapperText role) => Sizes[(int)role];

    public static IFontHandle? Get(YapperText role) => UiFonts.Sized(Sizes[(int)role]);
}
