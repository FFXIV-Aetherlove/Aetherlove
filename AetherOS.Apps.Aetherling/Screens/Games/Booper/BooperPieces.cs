using System;
using System.IO;
using System.Numerics;
using AetherOS.Apps.Aetherling.Screens.Games.LumiLink;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.Aetherling.Screens.Games.Booper;

/// <summary>How Booper looks: the six Lumi faces under `games/booper/`, the mark, the bolt, and the
/// package's deep-blue palette. The kind order and colours are Lumi-Link's, so kind 2 is purple here
/// too. Chrome (panel, bar, buttons) is drawn from primitives in this palette rather than from the
/// package's outline PNGs, so it scales with every preset and theme without a nine-slice.</summary>
internal static class BooperPieces
{
    public static readonly Vector4[] KindColours = LumiLinkPieces.KindColours;

    public static readonly Vector4 Background = new(0f, 0.145f, 0.298f, 1f);
    public static readonly Vector4 BackgroundDeep = new(0f, 0.09f, 0.2f, 1f);
    public static readonly Vector4 Panel = new(0.012f, 0.149f, 0.294f, 1f);
    public static readonly Vector4 Outline = new(0.176f, 0.749f, 0.937f, 1f);
    public static readonly Vector4 Bright = new(0.349f, 0.918f, 1f, 1f);
    public static readonly Vector4 Action = new(0.075f, 0.749f, 0.906f, 1f);
    public static readonly Vector4 Text = new(0.965f, 0.992f, 1f, 1f);
    public static readonly Vector4 Muted = new(0.671f, 0.796f, 0.89f, 1f);
    public static readonly Vector4 Gold = new(0.98f, 0.82f, 0.36f, 1f);
    public static readonly Vector4 Danger = new(1f, 0.36f, 0.32f, 1f);

    public static string LumiPath(string assetRoot, int kind) =>
        Path.Combine(assetRoot, "games", "booper", $"lumi_{kind}.png");

    public static string MarkPath(string assetRoot) => Path.Combine(assetRoot, "games", "booper", "mark.png");

    public static string BoltPath(string assetRoot) => Path.Combine(assetRoot, "games", "booper", "bolt.png");

    /// <summary>One Lumi at its own aspect inside a square of <paramref name="size"/>, with a soft
    /// drop shadow. Falls back to a coloured disc with two eyes while the games pack is still on its way.</summary>
    public static void Lumi(OsAppContext ctx, ImDrawListPtr dl, string assetRoot, Vector2 centre, float size,
        int kind, float alpha, float tilt, Vector2 squash)
    {
        var half = new Vector2(size * 0.5f * squash.X, size * 0.5f * squash.Y);
        var tint = Look.U32(new Vector4(1f, 1f, 1f, alpha));
        var path = LumiPath(assetRoot, kind);
        if (ctx.Capabilities.Textures.Get(path) is { } handle)
        {
            var texSize = ctx.Capabilities.Textures.GetSize(path);
            var fit = texSize is { } ts && ts.X > 0f && ts.Y > 0f
                ? half * (ts.X >= ts.Y ? new Vector2(1f, ts.Y / ts.X) : new Vector2(ts.X / ts.Y, 1f))
                : half;
            LumiLinkPieces.AddImageRotated(dl, handle, centre + new Vector2(size * 0.03f, size * 0.05f), fit, tilt,
                Look.U32(new Vector4(0f, 0f, 0f, 0.4f * alpha)));
            LumiLinkPieces.AddImageRotated(dl, handle, centre, fit, tilt, tint);
            return;
        }
        var colour = KindColours[kind];
        var r = MathF.Min(half.X, half.Y) * 0.9f;
        dl.AddCircleFilled(centre, r, Look.U32(colour, alpha), 28);
        var ink = Look.U32(new Vector4(0.05f, 0.05f, 0.1f, alpha));
        dl.AddCircleFilled(centre + new Vector2(-r * 0.32f, -r * 0.1f), r * 0.2f, ink, 12);
        dl.AddCircleFilled(centre + new Vector2(r * 0.32f, -r * 0.1f), r * 0.2f, ink, 12);
    }

    /// <summary>A thick rim around a pill that cycles through the rainbow along its length and rotates
    /// with time, with a white shine chasing around it: the one thing on screen meant to be looked at.</summary>
    public static void RainbowRim(ImDrawListPtr dl, Vector2 tl, Vector2 br, float thickness, double time)
    {
        const int Segments = 72;
        var radius = (br.Y - tl.Y) * 0.5f;
        var points = new Vector2[Segments];
        for (var i = 0; i < Segments; i++)
        {
            points[i] = PillPoint(tl, br, radius, i / (float)Segments);
        }
        var spin = (float)(time * 0.08 % 1.0);
        for (var i = 0; i < Segments; i++)
        {
            var hue = (i / (float)Segments) + spin;
            dl.AddLine(points[i], points[(i + 1) % Segments], Look.U32(Hue(hue - MathF.Floor(hue))), thickness);
        }
        var shineAt = (float)(time * 0.3 % 1.0);
        for (var i = 0; i < Segments; i++)
        {
            var t = i / (float)Segments;
            var d = MathF.Abs(t - shineAt);
            d = MathF.Min(d, 1f - d);
            if (d > 0.09f)
            {
                continue;
            }
            var a = 1f - (d / 0.09f);
            dl.AddLine(points[i], points[(i + 1) % Segments], Look.U32(new Vector4(1f, 1f, 1f, 0.95f * a * a)), thickness * 0.75f);
        }
    }

    /// <summary>A point on a pill's outline at <paramref name="t"/> in 0..1, starting at the top-left
    /// straight edge and running clockwise.</summary>
    public static Vector2 PillPoint(Vector2 tl, Vector2 br, float radius, float t)
    {
        var straight = MathF.Max(0f, br.X - tl.X - (2f * radius));
        var arc = MathF.PI * radius;
        var total = (2f * straight) + (2f * arc);
        var d = t * total;
        if (d < straight)
        {
            return new Vector2(tl.X + radius + d, tl.Y);
        }
        d -= straight;
        if (d < arc)
        {
            var a = -MathF.PI * 0.5f + (d / arc * MathF.PI);
            return new Vector2(br.X - radius + (MathF.Cos(a) * radius), tl.Y + radius + (MathF.Sin(a) * radius));
        }
        d -= arc;
        if (d < straight)
        {
            return new Vector2(br.X - radius - d, br.Y);
        }
        d -= straight;
        var a2 = MathF.PI * 0.5f + (d / arc * MathF.PI);
        return new Vector2(tl.X + radius + (MathF.Cos(a2) * radius), tl.Y + radius + (MathF.Sin(a2) * radius));
    }

    /// <summary>A fully saturated colour at a hue in 0..1.</summary>
    public static Vector4 Hue(float h)
    {
        var x = h * 6f;
        var r = Math.Clamp(MathF.Abs(x - 3f) - 1f, 0f, 1f);
        var g = Math.Clamp(2f - MathF.Abs(x - 2f), 0f, 1f);
        var b = Math.Clamp(2f - MathF.Abs(x - 4f), 0f, 1f);
        return new Vector4(r, g, b, 1f);
    }

    /// <summary>A rounded plate with the package's cyan outline: the shape every piece of chrome shares.</summary>
    public static void Plate(ImDrawListPtr dl, Vector2 tl, Vector2 br, float radius, float fillAlpha, float outlineAlpha,
        float thickness)
    {
        if (fillAlpha > 0f)
        {
            dl.AddRectFilled(tl, br, Look.U32(Panel, fillAlpha), radius);
        }
        dl.AddRect(tl, br, Look.U32(Outline, outlineAlpha), radius, ImDrawFlags.RoundCornersAll, thickness);
    }
}
