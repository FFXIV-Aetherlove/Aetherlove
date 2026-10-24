using System;
using System.IO;
using System.Numerics;
using AetherOS.Apps.Aetherling.Screens.Games.LumiLink;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.Aetherling.Screens.Games.Plummet;

/// <summary>How Plummet looks: the art under `games/plummet/` drawn by name, the five palettes and
/// their scroll factors, and the primitive stand-ins that keep the game playable while a file is still
/// on its way. Every sprite is fetched on every frame, never cached as missing, so art that lands a
/// second later shows up a second later.</summary>
internal static class PlummetPieces
{
    /// <summary>The five palettes in falling order and the depth at which each one begins.</summary>
    public static readonly string[] Palettes = ["sky", "cloudsea", "canopy", "cave", "deep"];

    public static readonly float[] PaletteStartMetres = [0f, 320f, 720f, 1200f, 1800f];

    /// <summary>How far a palette hand-off is spread on either side of its boundary.</summary>
    public const float PaletteFadeMetres = 45f;

    /// <summary>The background layers are 928 wide by 1856 tall, and the walls 200 by 1856, so a tile is
    /// twice the stage width tall and a wall is this fraction of the width.</summary>
    public const float WallWidthFraction = 200f / 928f;

    public const float FarFactor = 0.12f;
    public const float MidFactor = 0.35f;
    public const float NearFactor = 0.75f;

    public static readonly Vector4 Gold = new(0.98f, 0.82f, 0.36f, 1f);
    public static readonly Vector4 Heart = new(1f, 0.55f, 0.65f, 1f);
    public static readonly Vector4 Pipe = new(0.30f, 0.72f, 0.36f, 1f);
    public static readonly Vector4 Spike = new(0.62f, 0.64f, 0.72f, 1f);
    public static readonly Vector4 Wood = new(0.48f, 0.34f, 0.22f, 1f);
    public static readonly Vector4 Flame = new(1f, 0.62f, 0.22f, 1f);
    public static readonly Vector4 Sky = new(0.62f, 0.82f, 0.96f, 1f);
    public static readonly Vector4 Cloud = new(0.86f, 0.88f, 0.94f, 1f);
    public static readonly Vector4 Leaf = new(0.36f, 0.66f, 0.34f, 1f);
    public static readonly Vector4 Stone = new(0.32f, 0.36f, 0.46f, 1f);
    public static readonly Vector4 Glow = new(0.42f, 0.86f, 0.92f, 1f);

    public static readonly Vector4[] PaletteTop =
    [
        new(0.55f, 0.78f, 0.96f, 1f),
        new(0.46f, 0.46f, 0.62f, 1f),
        new(0.26f, 0.48f, 0.30f, 1f),
        new(0.16f, 0.20f, 0.30f, 1f),
        new(0.05f, 0.04f, 0.10f, 1f),
    ];

    public static readonly Vector4[] PaletteBottom =
    [
        new(0.86f, 0.90f, 0.98f, 1f),
        new(0.30f, 0.30f, 0.44f, 1f),
        new(0.14f, 0.30f, 0.18f, 1f),
        new(0.08f, 0.10f, 0.16f, 1f),
        new(0.10f, 0.06f, 0.20f, 1f),
    ];

    public static string Path(string assetRoot, string name) =>
        System.IO.Path.Combine(assetRoot, "games", "plummet", name + ".png");

    /// <summary>Draws a sprite fitted into a box of <paramref name="height"/> screen pixels, its width
    /// from the art's own aspect unless <paramref name="width"/> is given. Returns false when the file
    /// has not landed, so the caller can draw its stand-in.</summary>
    public static bool Sprite(OsAppContext ctx, ImDrawListPtr dl, string assetRoot, string name, Vector2 centre,
        float height, float? width = null, float alpha = 1f, bool flipX = false, float angle = 0f, Vector4? tint = null) =>
        GameArt.Sprite(ctx, dl, Path(assetRoot, name), centre, height, width, alpha, flipX, angle, tint);

    /// <summary>A vertically seamless layer scrolled by <paramref name="offset"/> screen pixels.</summary>
    public static bool Layer(OsAppContext ctx, ImDrawListPtr dl, string assetRoot, string name, float left,
        float width, float top, float height, float offset, float alpha) =>
        GameArt.Layer(ctx, dl, Path(assetRoot, name), left, width, top, height, offset, alpha);

    /// <summary>One strip anchored in the world rather than scrolled: the bridge between two palettes.</summary>
    public static void Strip(OsAppContext ctx, ImDrawListPtr dl, string assetRoot, string name, float left, float width,
        float centreY, float alpha) =>
        GameArt.Strip(ctx, dl, Path(assetRoot, name), left, width, centreY, alpha);

    /// <summary>A horizontal run of one repeating tile, the body of a pipe or a rope, clipped to the run.</summary>
    public static bool Run(OsAppContext ctx, ImDrawListPtr dl, string assetRoot, string name, Vector2 tl, Vector2 br,
        float alpha = 1f)
    {
        var path = Path(assetRoot, name);
        var textures = ctx.Capabilities.Textures;
        if (textures.Get(path) is not { } handle)
        {
            return false;
        }
        var size = textures.GetSize(path);
        var height = br.Y - tl.Y;
        var aspect = size is { X: > 0f, Y: > 0f } ? size.Value.X / size.Value.Y : 1f;
        var tileW = MathF.Max(1f, height * aspect);
        var colour = Look.U32(new Vector4(1f, 1f, 1f, alpha));
        dl.PushClipRect(tl, br, true);
        for (var x = tl.X; x < br.X; x += tileW)
        {
            dl.AddImage(handle, new Vector2(x, tl.Y), new Vector2(x + tileW, br.Y), Vector2.Zero, Vector2.One, colour);
        }
        dl.PopClipRect();
        return true;
    }

    /// <summary>A vertical run of one repeating tile: the waterfall.</summary>
    public static bool Column(OsAppContext ctx, ImDrawListPtr dl, string assetRoot, string name, Vector2 tl, Vector2 br,
        float scroll, float alpha = 1f)
    {
        var path = Path(assetRoot, name);
        var textures = ctx.Capabilities.Textures;
        if (textures.Get(path) is not { } handle)
        {
            return false;
        }
        var size = textures.GetSize(path);
        var width = br.X - tl.X;
        var aspect = size is { X: > 0f, Y: > 0f } ? size.Value.X / size.Value.Y : 0.5f;
        var tileH = MathF.Max(1f, width / aspect);
        var phase = scroll % tileH;
        if (phase < 0f)
        {
            phase += tileH;
        }
        var colour = Look.U32(new Vector4(1f, 1f, 1f, alpha));
        dl.PushClipRect(tl, br, true);
        for (var y = tl.Y - phase; y < br.Y; y += tileH)
        {
            dl.AddImage(handle, new Vector2(tl.X, y), new Vector2(br.X, y + tileH), Vector2.Zero, Vector2.One, colour);
        }
        dl.PopClipRect();
        return true;
    }

    /// <summary>The stand-in for a sprite whose file is still on its way: a soft rounded block in the
    /// kind's colour, so a hazard is never invisible.</summary>
    public static void Block(ImDrawListPtr dl, Vector2 centre, Vector2 half, Vector4 colour, float alpha = 1f, float rounding = -1f)
    {
        var r = rounding < 0f ? MathF.Min(half.X, half.Y) * 0.5f : rounding;
        dl.AddRectFilled(centre - half, centre + half, Look.U32(colour, 0.85f * alpha), r);
        dl.AddRect(centre - half, centre + half, Look.U32(Look.CrystalPale, 0.5f * alpha), r, ImDrawFlags.RoundCornersAll, 1.2f);
    }

    /// <summary>The colour an element's aura and its meter wear.</summary>
    public static Vector4 ElementColour(AetherLove.Shared.Aetherling.AetherlingElement element) => element switch
    {
        AetherLove.Shared.Aetherling.AetherlingElement.Fire => new Vector4(1f, 0.55f, 0.28f, 1f),
        AetherLove.Shared.Aetherling.AetherlingElement.Water => new Vector4(0.36f, 0.66f, 1f, 1f),
        AetherLove.Shared.Aetherling.AetherlingElement.Ice => new Vector4(0.72f, 0.92f, 1f, 1f),
        AetherLove.Shared.Aetherling.AetherlingElement.Earth => new Vector4(0.80f, 0.62f, 0.36f, 1f),
        AetherLove.Shared.Aetherling.AetherlingElement.Lightning => new Vector4(1f, 0.92f, 0.42f, 1f),
        _ => new Vector4(0.62f, 0.94f, 0.78f, 1f),
    };

    public static string ElementName(AetherLove.Shared.Aetherling.AetherlingElement element) =>
        element.ToString().ToLowerInvariant();
}
