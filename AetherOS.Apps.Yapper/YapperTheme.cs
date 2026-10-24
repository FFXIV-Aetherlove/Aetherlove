using System;
using System.Globalization;
using System.Numerics;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.Yapper;

/// <summary>The player's Yapper look: an accent (a preset, a custom colour, or the phone theme's own accent) and
/// how strongly it tints the background. Stored per install in the app's storage; a missing record means the
/// player has not picked yet.</summary>
internal sealed record YapperAppearance(string? Accent, int Tint)
{
    public const string StorageKey = "appearance_v1";
    public const int DefaultTint = 22;
    public const int MaxTint = 40;

    public static readonly YapperAppearance Default = new(null, DefaultTint);

    [System.Text.Json.Serialization.JsonIgnore]
    public bool MatchesPhone => Accent is null;

    /// <summary>A stored record with an unreadable colour or an out-of-range tint comes back usable.</summary>
    public YapperAppearance Sanitized() => new(
        Accent is { } hex && YapperTheme.TryParseHex(hex, out _) ? hex.ToLowerInvariant() : null,
        Math.Clamp(Tint, 0, MaxTint));
}

/// <summary>A named accent preset. <see cref="Hex"/> is null for "Match my phone".</summary>
internal sealed record YapperAccentPreset(string NameKey, string? Hex);

/// <summary>Every colour Yapper draws with, derived from the appearance once per change. The derivation is the
/// approved v2 design's: plain 8-bit channel mixes toward fixed charcoal bases, and a display accent eased
/// toward warm white until it reads at 4.5:1 on the top of the background.</summary>
internal static class YapperTheme
{
    public static readonly YapperAccentPreset[] Presets =
    [
        new("os.yapper_accent_phone", null),
        new("os.yapper_accent_iris", "#b69ad9"),
        new("os.yapper_accent_rose", "#d598ab"),
        new("os.yapper_accent_ember", "#d4ab80"),
        new("os.yapper_accent_moss", "#9ab69b"),
        new("os.yapper_accent_jade", "#85b9b4"),
        new("os.yapper_accent_graphite", "#b0b2be"),
    ];

    private static readonly Vector3 TopBase = Rgb(0x14, 0x13, 0x19);
    private static readonly Vector3 MiddleBase = Rgb(0x13, 0x12, 0x17);
    private static readonly Vector3 SurfaceBase = Rgb(0x19, 0x18, 0x1e);
    private static readonly Vector3 SheetBase = Rgb(0x1b, 0x1a, 0x21);
    private static readonly Vector3 NavBase = Rgb(0x15, 0x14, 0x1a);
    private static readonly Vector3 WashBase = Rgb(0x23, 0x21, 0x28);
    private static readonly Vector3 WarmWhite = Rgb(0xe8, 0xe4, 0xeb);

    public static readonly Vector4 GradientBottom = Opaque(Rgb(0x11, 0x12, 0x16));
    public static readonly Vector4 Ink = Opaque(Rgb(0xe6, 0xe3, 0xe9));
    public static readonly Vector4 AuthorInk = Opaque(Rgb(0xee, 0xeb, 0xf1));
    public static readonly Vector4 MutedInk = Opaque(Rgb(0xb0, 0xa9, 0xb8));
    public static readonly Vector4 FaintInk = new(0.69f, 0.66f, 0.72f, 0.55f);
    public static readonly Vector4 OnAccent = Opaque(Rgb(0x21, 0x1b, 0x29));
    public static readonly Vector4 Separator = new(1f, 1f, 1f, 0x12 / 255f);
    public static readonly Vector4 CardFill = new(1f, 1f, 1f, 0x04 / 255f);
    public static readonly Vector4 CardLine = new(1f, 1f, 1f, 0x0d / 255f);
    public static readonly Vector4 Hover = new(1f, 1f, 1f, 0.05f);
    public static readonly Vector4 Scrim = new(0.03f, 0.03f, 0.05f, 0.62f);
    public static readonly Vector4 Heart = Opaque(Rgb(0xdf, 0x9e, 0xaf));
    public static readonly Vector4 Repost = new(0.55f, 0.82f, 0.62f, 1f);
    public static readonly Vector4 Unread = new(0.90f, 0.36f, 0.44f, 1f);

    private static YapperAppearance? _builtFor;
    private static Vector3 _builtInput;

    public static Vector4 Accent { get; private set; }
    public static Vector4 AccentInput { get; private set; }
    public static Vector4 GradientTop { get; private set; }
    public static Vector4 GradientMiddle { get; private set; }
    public static Vector4 Surface { get; private set; }
    public static Vector4 Sheet { get; private set; }
    public static Vector4 Nav { get; private set; }
    public static Vector4 Wash { get; private set; }

    public static uint U32(Vector4 c) => ImGui.GetColorU32(c);

    /// <summary>Re-derives the palette when the appearance or, for "Match my phone", the phone accent moved.</summary>
    public static void Apply(YapperAppearance look, OsTheme phone)
    {
        var input = look.Accent is { } hex && TryParseHex(hex, out var parsed)
            ? parsed
            : new Vector3(Channel(phone.Accent.X), Channel(phone.Accent.Y), Channel(phone.Accent.Z));
        if (look == _builtFor && input == _builtInput)
        {
            return;
        }
        _builtFor = look;
        _builtInput = input;

        var tint = look.Tint / 100f;
        var top = Mix(input, TopBase, tint);
        AccentInput = Opaque(input);
        GradientTop = Opaque(top);
        GradientMiddle = Opaque(Mix(input, MiddleBase, look.Tint / 250f));
        Surface = Opaque(Mix(input, SurfaceBase, 0.045f));
        Sheet = Opaque(Mix(input, SheetBase, 0.075f));
        Nav = Opaque(Mix(input, NavBase, 0.035f));
        Wash = Opaque(Mix(input, WashBase, 0.18f));
        Accent = Opaque(ReadableAccent(input, top));
    }

    /// <summary>Starts at 76% warm white and gives the raw accent less say, 7 points at a time, until the result
    /// reaches 4.5:1 against <paramref name="background"/>.</summary>
    private static Vector3 ReadableAccent(Vector3 input, Vector3 background)
    {
        var bgLum = Luminance(background);
        var result = Mix(input, WarmWhite, 0.76f);
        for (var strength = 0.69f; strength >= 0f && (Luminance(result) + 0.05f) / (bgLum + 0.05f) < 4.5f; strength -= 0.07f)
        {
            result = Mix(input, WarmWhite, MathF.Max(0f, strength));
        }
        return result;
    }

    /// <summary>The v2 mix: each 8-bit channel is <c>round(accent * t + base * (1 - t))</c>, so t = 1 is the accent.</summary>
    private static Vector3 Mix(Vector3 accent, Vector3 baseColor, float t) => new(
        MathF.Round(accent.X * t + baseColor.X * (1f - t)),
        MathF.Round(accent.Y * t + baseColor.Y * (1f - t)),
        MathF.Round(accent.Z * t + baseColor.Z * (1f - t)));

    private static float Luminance(Vector3 rgb) =>
        0.2126f * Linear(rgb.X) + 0.7152f * Linear(rgb.Y) + 0.0722f * Linear(rgb.Z);

    private static float Linear(float channel)
    {
        var c = channel / 255f;
        return c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
    }

    private static float Channel(float unit) => MathF.Round(Math.Clamp(unit, 0f, 1f) * 255f);

    private static Vector3 Rgb(int r, int g, int b) => new(r, g, b);

    private static Vector4 Opaque(Vector3 rgb) => new(rgb.X / 255f, rgb.Y / 255f, rgb.Z / 255f, 1f);

    public static bool TryParseHex(string hex, out Vector3 rgb)
    {
        rgb = default;
        var s = hex.Trim().TrimStart('#');
        if (s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }
        rgb = new Vector3((value >> 16) & 0xFF, (value >> 8) & 0xFF, value & 0xFF);
        return true;
    }

    public static string ToHex(Vector3 unitRgb) =>
        $"#{(int)Channel(unitRgb.X):x2}{(int)Channel(unitRgb.Y):x2}{(int)Channel(unitRgb.Z):x2}";

    /// <summary>The preset colour as a drawable swatch; "Match my phone" shows the phone accent.</summary>
    public static Vector4 SwatchColor(YapperAccentPreset preset, OsTheme phone) =>
        preset.Hex is { } hex && TryParseHex(hex, out var rgb) ? Opaque(rgb) : phone.Accent with { W = 1f };

    /// <summary>The 155-degree background: top at 0%, middle at 37%, bottom from 85% on. A grid of cells is recoloured
    /// per vertex so the angled, three-stop ramp holds without banding.</summary>
    public static void DrawBackground(ImDrawListPtr dl, Vector2 tl, Vector2 br)
    {
        const int cols = 4;
        const int rows = 14;
        var size = br - tl;
        var vtxStart = dl.VtxBuffer.Size;
        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < cols; c++)
            {
                var a = tl + new Vector2(size.X * c / cols, size.Y * r / rows);
                var b = tl + new Vector2(size.X * (c + 1) / cols, size.Y * (r + 1) / rows);
                dl.AddRectFilled(a, b, 0xFFFFFFFFu);
            }
        }
        var angle = 155f * MathF.PI / 180f;
        var dir = new Vector2(MathF.Sin(angle), -MathF.Cos(angle));
        var half = MathF.Abs(size.X * 0.5f * dir.X) + MathF.Abs(size.Y * 0.5f * dir.Y);
        var center = tl + size * 0.5f;
        for (var v = vtxStart; v < dl.VtxBuffer.Size; v++)
        {
            var vert = dl.VtxBuffer[v];
            var t = half <= 0f ? 0f : Math.Clamp((Vector2.Dot(vert.Pos - center, dir) + half) / (2f * half), 0f, 1f);
            vert.Col = ImGui.ColorConvertFloat4ToU32(Ramp(t));
            dl.VtxBuffer[v] = vert;
        }
    }

    private static Vector4 Ramp(float t)
    {
        if (t <= 0.37f)
        {
            return Vector4.Lerp(GradientTop, GradientMiddle, t / 0.37f);
        }
        if (t <= 0.85f)
        {
            return Vector4.Lerp(GradientMiddle, GradientBottom, (t - 0.37f) / 0.48f);
        }
        return GradientBottom;
    }
}
