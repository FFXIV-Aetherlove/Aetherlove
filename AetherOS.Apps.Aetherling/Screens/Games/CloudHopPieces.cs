using System;
using System.Numerics;

namespace AetherOS.Apps.Aetherling.Screens.Games;

/// <summary>How Cloud Hop looks: the art under `games/cloudhop/` drawn by name, the four palettes the
/// climb passes through and their scroll factors. Every file is fetched on every frame, never cached as
/// missing, and every draw keeps a primitive stand-in for a file still on its way.</summary>
internal static class CloudHopPieces
{
    /// <summary>The palettes in climbing order and the row at which each one begins within a lap. After
    /// <see cref="LapRows"/> the sky comes back round to night and the lap counter goes up.</summary>
    public static readonly string[] Palettes = ["night", "dawn", "day", "aether"];

    public static readonly int[] PaletteStartRow = [0, 60, 130, 210];

    public const int LapRows = 280;

    public static int Lap(int row) => row / LapRows;

    /// <summary>How far the lap meanness has come, as a smooth count of laps: zero through the first
    /// half of the first lap, then rising over the half before the first wrap and one whole unit per
    /// lap after it, so nothing jumps at the boundary.</summary>
    public static float Ramp(int row) => MathF.Max(0f, ((float)row / LapRows) - 0.5f);

    public static float LapRow(float row) => row - (MathF.Floor(row / LapRows) * LapRows);

    /// <summary>How many rows a palette hand-off is spread on either side of its boundary.</summary>
    public const float PaletteFadeRows = 6f;

    public const float FarFactor = 0.12f;
    public const float MidFactor = 0.35f;
    public const float NearFactor = 0.75f;

    /// <summary>The far layer's stand-in gradient per palette, the same colours the art was briefed on.</summary>
    public static readonly Vector4[] PaletteTop =
    [
        new(0.045f, 0.055f, 0.115f, 1f),
        new(0.40f, 0.33f, 0.56f, 1f),
        new(0.37f, 0.66f, 0.91f, 1f),
        new(0.16f, 0.08f, 0.31f, 1f),
    ];

    public static readonly Vector4[] PaletteBottom =
    [
        new(0.10f, 0.11f, 0.20f, 1f),
        new(0.83f, 0.56f, 0.50f, 1f),
        new(0.86f, 0.94f, 1f, 1f),
        new(0.42f, 0.23f, 0.66f, 1f),
    ];

    /// <summary>What the white pad art is multiplied by per palette, so a cloud still reads against
    /// every sky: untouched at night, cool lavender at dawn, violet-blue over the bright day and its
    /// green islands, pale mint in the purple aether.</summary>
    public static readonly Vector4[] PadTint =
    [
        Vector4.One,
        new(0.48f, 0.44f, 0.90f, 1f),
        new(0.52f, 0.52f, 0.92f, 1f),
        new(0.50f, 0.98f, 0.82f, 1f),
    ];

    public static readonly Vector4 Shadow = new(0.16f, 0.12f, 0.34f, 1f);

    public static readonly Vector4 Plum = new(0.44f, 0.32f, 0.52f, 1f);
    public static readonly Vector4 Thorn = new(0.30f, 0.20f, 0.40f, 1f);
    public static readonly Vector4 Gold = new(0.98f, 0.84f, 0.46f, 1f);
    public static readonly Vector4 Ink = new(0.18f, 0.18f, 0.24f, 1f);
    public static readonly Vector4 CrowBody = new(0.14f, 0.14f, 0.18f, 1f);
    public static readonly Vector4 Warn = new(1f, 0.42f, 0.30f, 1f);
    public static readonly Vector4 Bolt = new(0.75f, 0.85f, 1f, 1f);

    public static string Path(string assetRoot, string name) =>
        System.IO.Path.Combine(assetRoot, "games", "cloudhop", name + ".png");

    public static int PaletteIndex(float row)
    {
        var lapRow = LapRow(row);
        var index = 0;
        for (var i = 1; i < PaletteStartRow.Length; i++)
        {
            if (lapRow >= PaletteStartRow[i])
            {
                index = i;
            }
        }
        return index;
    }

    /// <summary>The palette in force at a row and how far the next one has faded in over it; past the
    /// last palette the next one is night again, at the top of the lap.</summary>
    public static (int Index, int Next, float Blend) PaletteBlend(float row)
    {
        var lapRow = LapRow(row);
        var index = PaletteIndex(row);
        var next = (index + 1) % Palettes.Length;
        // The wrap to night finishes its fade before the lap ends, because the lap row jumps back to
        // zero at the boundary and night alone is what draws from there.
        var from = next == 0 ? LapRows - (PaletteFadeRows * 2f) : PaletteStartRow[next] - PaletteFadeRows;
        if (lapRow < from)
        {
            return (index, next, 0f);
        }
        return (index, next, Ui.Look.EaseInOut(System.Math.Min(1f, (lapRow - from) / (PaletteFadeRows * 2f))));
    }
}
