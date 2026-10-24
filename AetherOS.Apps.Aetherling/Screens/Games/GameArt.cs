using System;
using System.Numerics;
using AetherOS.Apps.Aetherling.Screens.Games.LumiLink;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.Aetherling.Screens.Games;

/// <summary>The draw primitives every game's loose art shares: a sprite fitted by height, a vertically
/// seamless scrolling layer and a world-anchored strip. Each takes the full file path, so a game's
/// pieces class owns only its folder. Every call fetches by name on every frame and answers false when
/// the file has not landed, so the caller draws its stand-in and never caches a miss.</summary>
internal static class GameArt
{
    public static bool Sprite(OsAppContext ctx, ImDrawListPtr dl, string path, Vector2 centre,
        float height, float? width = null, float alpha = 1f, bool flipX = false, float angle = 0f, Vector4? tint = null)
    {
        var textures = ctx.Capabilities.Textures;
        if (textures.Get(path) is not { } handle)
        {
            return false;
        }
        var size = textures.GetSize(path);
        var aspect = size is { X: > 0f, Y: > 0f } ? size.Value.X / size.Value.Y : 1f;
        var half = new Vector2((width ?? height * aspect) * 0.5f, height * 0.5f);
        var colour = Look.U32((tint ?? new Vector4(1f, 1f, 1f, 1f)) with { W = alpha * (tint?.W ?? 1f) });
        if (flipX)
        {
            if (MathF.Abs(angle) < 0.001f)
            {
                dl.AddImage(handle, centre - half, centre + half, new Vector2(1f, 0f), new Vector2(0f, 1f), colour);
                return true;
            }
            var cos = MathF.Cos(angle);
            var sin = MathF.Sin(angle);
            Vector2 Rot(Vector2 p) => centre + new Vector2((p.X * cos) - (p.Y * sin), (p.X * sin) + (p.Y * cos));
            dl.AddImageQuad(handle,
                Rot(new Vector2(-half.X, -half.Y)), Rot(new Vector2(half.X, -half.Y)),
                Rot(new Vector2(half.X, half.Y)), Rot(new Vector2(-half.X, half.Y)),
                new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), colour);
            return true;
        }
        LumiLinkPieces.AddImageRotated(dl, handle, centre, half, angle, colour);
        return true;
    }

    /// <summary>A vertically seamless layer scrolled by <paramref name="offset"/> screen pixels, drawn as
    /// many tiles as the stage height needs. The tile is twice as tall as it is wide, the shape every
    /// background and wall strip ships in. A negative offset scrolls the other way.</summary>
    public static bool Layer(OsAppContext ctx, ImDrawListPtr dl, string path, float left,
        float width, float top, float height, float offset, float alpha) =>
        Tiled(ctx, dl, path, left, width, top, height, offset, alpha, vertical: true);

    /// <summary>The horizontal twin: a layer twice as wide as it is tall, seamless left to right, scrolled
    /// by <paramref name="offset"/> screen pixels for a side-scroller. <paramref name="fadeTop"/> is the
    /// fraction of the tile's height, from its top edge, faded out to nothing in bands, for a tile whose
    /// top edge lands inside the stage and would otherwise show as a cut.</summary>
    public static bool LayerH(OsAppContext ctx, ImDrawListPtr dl, string path, float left,
        float width, float top, float height, float offset, float alpha, float fadeTop = 0f) =>
        Tiled(ctx, dl, path, left, width, top, height, offset, alpha, vertical: false, fadeTop);

    private static bool Tiled(OsAppContext ctx, ImDrawListPtr dl, string path, float left,
        float width, float top, float height, float offset, float alpha, bool vertical, float fadeTop = 0f)
    {
        if (alpha <= 0.005f)
        {
            return true;
        }
        if (ctx.Capabilities.Textures.Get(path) is not { } handle)
        {
            return false;
        }
        var tile = vertical ? width * 2f : height * 2f;
        var scroll = offset % tile;
        if (scroll < 0f)
        {
            scroll += tile;
        }
        var colour = Look.U32(new Vector4(1f, 1f, 1f, alpha));
        if (vertical)
        {
            for (var y = top - scroll; y < top + height; y += tile)
            {
                dl.AddImage(handle, new Vector2(left, y), new Vector2(left + width, y + tile), Vector2.Zero, Vector2.One, colour);
            }
            return true;
        }
        const int FadeBands = 6;
        for (var x = left - scroll; x < left + width; x += tile)
        {
            if (fadeTop <= 0f)
            {
                dl.AddImage(handle, new Vector2(x, top), new Vector2(x + tile, top + height), Vector2.Zero, Vector2.One, colour);
                continue;
            }
            var bandV = fadeTop / FadeBands;
            for (var b = 0; b < FadeBands; b++)
            {
                var v0 = b * bandV;
                var v1 = v0 + bandV;
                var bandAlpha = alpha * (b + 0.5f) / FadeBands;
                dl.AddImage(handle, new Vector2(x, top + (height * v0)), new Vector2(x + tile, top + (height * v1)),
                    new Vector2(0f, v0), new Vector2(1f, v1), Look.U32(new Vector4(1f, 1f, 1f, bandAlpha)));
            }
            dl.AddImage(handle, new Vector2(x, top + (height * fadeTop)), new Vector2(x + tile, top + height),
                new Vector2(0f, fadeTop), Vector2.One, colour);
        }
        return true;
    }

    /// <summary>One strip anchored in the world rather than scrolled: the bridge between two palettes.</summary>
    public static void Strip(OsAppContext ctx, ImDrawListPtr dl, string path, float left, float width,
        float centreY, float alpha)
    {
        if (alpha <= 0.005f)
        {
            return;
        }
        if (ctx.Capabilities.Textures.Get(path) is not { } handle)
        {
            return;
        }
        var half = width;
        dl.AddImage(handle, new Vector2(left, centreY - half), new Vector2(left + width, centreY + half), Vector2.Zero,
            Vector2.One, Look.U32(new Vector4(1f, 1f, 1f, alpha)));
    }
}
