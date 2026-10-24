using System;
using System.Numerics;
using AetherLove.Shared.Aetherling;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.Aetherling.Screens.Games.CrystalCatch;

/// <summary>The seven places a run stands in: the teaching shrine and one realm per element, in the
/// order the run walks them.</summary>
internal enum Realm
{
    Shrine,
    Wind,
    Water,
    Earth,
    Ice,
    Lightning,
    Fire,
}

/// <summary>How Crystal Catch looks: the art under `games/crystalcatch/` drawn by name, the realm table
/// with its stand-in colours, and the layer primitives for a stage that neither scrolls nor
/// moves. Every sprite is fetched on every frame and never cached as missing.</summary>
internal static class CrystalCatchPieces
{
    /// <summary>Realm order after the shrine, and the seconds each one lasts.</summary>
    public static readonly Realm[] Cycle = [Realm.Wind, Realm.Water, Realm.Earth, Realm.Ice, Realm.Lightning, Realm.Fire];

    public const float ShrineSeconds = 18f;
    public const float RealmSeconds = 28f;
    public const float FadeSeconds = 3f;
    public const float LapSpeedStep = 1.12f;

    /// <summary>Background layers are 1392 by 1856, the ground strip 1392 by 256, the foreground 1392 by 320.</summary>
    public const float LayerAspect = 1392f / 1856f;
    public const float GroundHeightFraction = 256f / 1392f;
    public const float ForegroundHeightFraction = 320f / 1392f;
    public const float FloorFraction = 40f / 256f;

    public static string Key(Realm realm) => realm switch
    {
        Realm.Shrine => "shrine",
        Realm.Wind => "wind",
        Realm.Water => "water",
        Realm.Earth => "earth",
        Realm.Ice => "ice",
        Realm.Lightning => "lightning",
        _ => "fire",
    };

    public static Realm ForElement(AetherlingElement element) => element switch
    {
        AetherlingElement.Fire => Realm.Fire,
        AetherlingElement.Ice => Realm.Ice,
        AetherlingElement.Earth => Realm.Earth,
        AetherlingElement.Lightning => Realm.Lightning,
        AetherlingElement.Water => Realm.Water,
        _ => Realm.Wind,
    };

    public static AetherlingElement Element(Realm realm) => realm switch
    {
        Realm.Fire => AetherlingElement.Fire,
        Realm.Ice => AetherlingElement.Ice,
        Realm.Earth => AetherlingElement.Earth,
        Realm.Lightning => AetherlingElement.Lightning,
        Realm.Water => AetherlingElement.Water,
        _ => AetherlingElement.Wind,
    };

    public static string ElementKey(AetherlingElement element) => element.ToString().ToLowerInvariant();

    /// <summary>The realm's dominant hue: its hazards and its toasts wear it.</summary>
    public static Vector4 Hue(Realm realm) => realm switch
    {
        Realm.Shrine => new Vector4(0.73f, 0.62f, 0.95f, 1f),
        Realm.Wind => new Vector4(0.49f, 0.79f, 0.43f, 1f),
        Realm.Water => new Vector4(0.36f, 0.66f, 0.87f, 1f),
        Realm.Earth => new Vector4(0.84f, 0.60f, 0.36f, 1f),
        Realm.Ice => new Vector4(0.60f, 0.84f, 0.93f, 1f),
        Realm.Lightning => new Vector4(0.54f, 0.47f, 0.78f, 1f),
        _ => new Vector4(0.94f, 0.54f, 0.29f, 1f),
    };

    /// <summary>A darker cut of the hue, for hazards drawn without their art.</summary>
    public static Vector4 Dark(Realm realm) => Vector4.Lerp(Hue(realm), new Vector4(0.1f, 0.08f, 0.14f, 1f), 0.45f);

    public static Vector4 SkyTop(Realm realm) => realm switch
    {
        Realm.Shrine => new Vector4(0.10f, 0.08f, 0.20f, 1f),
        Realm.Wind => new Vector4(0.56f, 0.83f, 0.96f, 1f),
        Realm.Water => new Vector4(0.66f, 0.84f, 0.94f, 1f),
        Realm.Earth => new Vector4(0.95f, 0.77f, 0.55f, 1f),
        Realm.Ice => new Vector4(0.44f, 0.65f, 0.85f, 1f),
        Realm.Lightning => new Vector4(0.18f, 0.14f, 0.31f, 1f),
        _ => new Vector4(0.23f, 0.12f, 0.13f, 1f),
    };

    public static Vector4 SkyBottom(Realm realm) => realm switch
    {
        Realm.Shrine => new Vector4(0.29f, 0.21f, 0.45f, 1f),
        Realm.Wind => new Vector4(0.87f, 0.95f, 0.89f, 1f),
        Realm.Water => new Vector4(0.89f, 0.95f, 0.98f, 1f),
        Realm.Earth => new Vector4(0.98f, 0.90f, 0.78f, 1f),
        Realm.Ice => new Vector4(0.90f, 0.95f, 0.98f, 1f),
        Realm.Lightning => new Vector4(0.43f, 0.36f, 0.66f, 1f),
        _ => new Vector4(0.76f, 0.35f, 0.23f, 1f),
    };

    public static Vector4 Ground(Realm realm) => realm switch
    {
        Realm.Shrine => new Vector4(0.42f, 0.40f, 0.52f, 1f),
        Realm.Wind => new Vector4(0.36f, 0.62f, 0.32f, 1f),
        Realm.Water => new Vector4(0.40f, 0.50f, 0.56f, 1f),
        Realm.Earth => new Vector4(0.62f, 0.36f, 0.24f, 1f),
        Realm.Ice => new Vector4(0.82f, 0.90f, 0.96f, 1f),
        Realm.Lightning => new Vector4(0.20f, 0.19f, 0.28f, 1f),
        _ => new Vector4(0.14f, 0.10f, 0.11f, 1f),
    };

    public static Vector4 ElementColour(AetherlingElement element) => element switch
    {
        AetherlingElement.Fire => new Vector4(0.95f, 0.48f, 0.30f, 1f),
        AetherlingElement.Ice => new Vector4(0.62f, 0.86f, 0.94f, 1f),
        AetherlingElement.Wind => new Vector4(0.60f, 0.86f, 0.52f, 1f),
        AetherlingElement.Earth => new Vector4(0.88f, 0.72f, 0.38f, 1f),
        AetherlingElement.Lightning => new Vector4(0.73f, 0.62f, 0.95f, 1f),
        _ => new Vector4(0.45f, 0.68f, 0.90f, 1f),
    };

    public static readonly Vector4 Gold = new(0.98f, 0.82f, 0.36f, 1f);

    /// <summary>The passive red glow every hazard wears, so what costs a heart reads as such before it
    /// is close enough to matter (owner, 2026-09-21).</summary>
    public static readonly Vector4 Danger = new(0.95f, 0.28f, 0.22f, 1f);

    public static void DangerGlow(ImDrawListPtr dl, Vector2 at, float radius, double time, bool reduceMotion)
    {
        var pulse = reduceMotion ? 0.5f : Look.Breathe(time, 0.9f, at.X * 0.01f);
        Look.Halo(dl, at, radius, Danger, 0.2f + (0.12f * pulse), 4);
    }

    public static readonly Vector4 Heart = new(0.95f, 0.48f, 0.60f, 1f);
    public static readonly Vector4 Soot = new(0.15f, 0.15f, 0.18f, 1f);
    public static readonly Vector4 Grey = new(0.42f, 0.42f, 0.51f, 1f);

    public static string Path(string assetRoot, string name) =>
        System.IO.Path.Combine(assetRoot, "games", "crystalcatch", name + ".png");

    public static string PlummetPath(string assetRoot, string name) =>
        System.IO.Path.Combine(assetRoot, "games", "plummet", name + ".png");

    public static bool Sprite(OsAppContext ctx, ImDrawListPtr dl, string assetRoot, string name, Vector2 centre,
        float height, float? width = null, float alpha = 1f, bool flipX = false, float angle = 0f, Vector4? tint = null) =>
        GameArt.Sprite(ctx, dl, Path(assetRoot, name), centre, height, width, alpha, flipX, angle, tint);

    /// <summary>The box a realm layer fills: as tall as the stage, or wider than it when the stage is
    /// squatter than the art, centred on the stage. The overflow is cropped evenly on both sides and
    /// never moves: a layer that leaned with the creature made players motion sick (owner, 2026-09-21).</summary>
    public static (Vector2 TL, Vector2 BR) LayerBox(GameStage stage)
    {
        var h = MathF.Max(stage.Size.Y, stage.Size.X / LayerAspect);
        var w = h * LayerAspect;
        var centreX = stage.Origin.X + (stage.Size.X * 0.5f);
        var top = stage.Origin.Y + ((stage.Size.Y - h) * 0.5f);
        return (new Vector2(centreX - (w * 0.5f), top), new Vector2(centreX + (w * 0.5f), top + h));
    }

    public static float LayerWidth(GameStage stage) => MathF.Max(stage.Size.Y, stage.Size.X / LayerAspect) * LayerAspect;

    public static bool Layer(OsAppContext ctx, ImDrawListPtr dl, string assetRoot, string name, GameStage stage, float alpha)
    {
        if (alpha <= 0.005f)
        {
            return true;
        }
        if (ctx.Capabilities.Textures.Get(Path(assetRoot, name)) is not { } handle)
        {
            return false;
        }
        var (tl, br) = LayerBox(stage);
        dl.AddImage(handle, tl, br, Vector2.Zero, Vector2.One, Look.U32(new Vector4(1f, 1f, 1f, alpha)));
        return true;
    }

    /// <summary>A strip the width of the layer, bottom-aligned to the stage: the ground and the foreground.</summary>
    public static bool BottomStrip(OsAppContext ctx, ImDrawListPtr dl, string assetRoot, string name, GameStage stage,
        float heightFraction, float alpha)
    {
        if (alpha <= 0.005f)
        {
            return true;
        }
        if (ctx.Capabilities.Textures.Get(Path(assetRoot, name)) is not { } handle)
        {
            return false;
        }
        var w = LayerWidth(stage);
        var h = w * heightFraction;
        var centreX = stage.Origin.X + (stage.Size.X * 0.5f);
        var bottom = stage.Origin.Y + stage.Size.Y;
        dl.AddImage(handle, new Vector2(centreX - (w * 0.5f), bottom - h), new Vector2(centreX + (w * 0.5f), bottom),
            Vector2.Zero, Vector2.One, Look.U32(new Vector4(1f, 1f, 1f, alpha)));
        return true;
    }

    /// <summary>A tileable overlay (sandstorm, static, ember rain) laid over the whole stage, drifting.</summary>
    public static bool Overlay(OsAppContext ctx, ImDrawListPtr dl, string assetRoot, string name, GameStage stage,
        Vector2 drift, float alpha)
    {
        if (alpha <= 0.005f)
        {
            return true;
        }
        var path = Path(assetRoot, name);
        var textures = ctx.Capabilities.Textures;
        if (textures.Get(path) is not { } handle)
        {
            return false;
        }
        var tile = MathF.Max(Px(120f), stage.Size.X * 0.6f);
        var colour = Look.U32(new Vector4(1f, 1f, 1f, alpha));
        var ox = drift.X % tile;
        var oy = drift.Y % tile;
        for (var y = stage.Origin.Y - tile + oy; y < stage.Origin.Y + stage.Size.Y; y += tile)
        {
            for (var x = stage.Origin.X - tile + ox; x < stage.Origin.X + stage.Size.X; x += tile)
            {
                dl.AddImage(handle, new Vector2(x, y), new Vector2(x + tile, y + tile), Vector2.Zero, Vector2.One, colour);
            }
        }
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

    /// <summary>A soft chevron at a stage edge, the warning before a crosser enters from that side.</summary>
    public static void Chevron(ImDrawListPtr dl, Vector2 at, float size, bool pointsRight, float alpha)
    {
        var dir = pointsRight ? 1f : -1f;
        var colour = Look.U32(new Vector4(1f, 0.42f, 0.30f, 1f), alpha);
        Look.Halo(dl, at, size * 1.6f, new Vector4(1f, 0.42f, 0.30f, 1f), 0.25f * alpha, 3);
        dl.PathLineTo(at + new Vector2(-dir * size * 0.5f, -size * 0.6f));
        dl.PathLineTo(at + new Vector2(dir * size * 0.5f, 0f));
        dl.PathLineTo(at + new Vector2(-dir * size * 0.5f, size * 0.6f));
        dl.PathLineTo(at + new Vector2(-dir * size * 0.1f, 0f));
        dl.PathFillConvex(colour);
    }

    /// <summary>A fully saturated hue walking the wheel once per unit of <paramref name="t"/>.</summary>
    public static Vector4 Rainbow(float t)
    {
        var h = (t % 1f + 1f) % 1f * 6f;
        var x = 1f - MathF.Abs((h % 2f) - 1f);
        var (r, g, b) = (int)h switch
        {
            0 => (1f, x, 0f),
            1 => (x, 1f, 0f),
            2 => (0f, 1f, x),
            3 => (0f, x, 1f),
            4 => (x, 0f, 1f),
            _ => (1f, 0f, x),
        };
        return new Vector4(0.35f + (0.65f * r), 0.35f + (0.65f * g), 0.35f + (0.65f * b), 1f);
    }

    public static void Ellipse(ImDrawListPtr dl, Vector2 centre, Vector2 radius, uint colour, bool filled, float thickness = 1f)
    {
        const int Segments = 28;
        for (var i = 0; i < Segments; i++)
        {
            var a = MathF.Tau * i / Segments;
            dl.PathLineTo(centre + new Vector2(MathF.Cos(a) * radius.X, MathF.Sin(a) * radius.Y));
        }
        if (filled)
        {
            dl.PathFillConvex(colour);
        }
        else
        {
            dl.PathStroke(colour, ImDrawFlags.Closed, thickness);
        }
    }
}
