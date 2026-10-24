using System;
using System.Numerics;
using AetherLove.UI;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace AetherOS.Apps.Aetherling.Screens.Games.HillRoll;

/// <summary>The six worlds of one day, in the order the road rolls through them.</summary>
internal enum HillWorld
{
    Pasture,
    Mine,
    Cavern,
    Forge,
    SkyRails,
    Aether,
}

/// <summary>One world's road and its stand-in colours. <see cref="RollAmp"/> is how tall a rolling
/// hill stands, <see cref="Drop"/> how far a descent falls.</summary>
internal sealed record HillWorldDef(
    HillWorld World,
    string Key,
    float RollAmp,
    float Drop,
    Vector4 SkyTop,
    Vector4 SkyBottom,
    Vector4 Bloom,
    Vector4 HillTop,
    Vector4 HillBottom,
    Vector4 Mote);

/// <summary>How Hill Roll is laid out and drawn by name: the world table, the speeds, the mine cart, the hazard
/// sprites with their coded stand-ins and the key caps the tutorial hangs in the sky. The guide
/// draws with the same helpers, so a hazard looks the same on its page as on the road.</summary>
internal static class HillRollPieces
{
    public const float WorldMetres = 900f;
    public const int WorldCount = 6;
    public const float DayMetres = WorldMetres * WorldCount;

    /// <summary>The layers, the road strip and the gate fade in over this stretch, starting before the
    /// boundary and finishing after it.</summary>
    public const float FadeBefore = 30f;
    public const float FadeAfter = 45f;

    /// <summary>The base speed through the tutorial, before the run's own speed takes over.</summary>
    public const float TutorialSpeed = 14f;

    /// <summary>The transparent margin under each hazard's art, as a share of its frame height: the
    /// frame bottom is not where the sprite stands, and standing it there floated every one of them
    /// (owner, 2026-09-21). Measured off the delivered files.</summary>
    public const float RockFoot = 28f / 256f;
    public const float BeamFoot = 36f / 256f;
    public const float StalactiteTip = 44f / 384f;
    public const float StalactiteRoot = 50f / 384f;

    /// <summary>Where the duck hazards meet the creature, in creature heights over the rails: between a
    /// ducked head (0.73) and a standing one (1.18) as it sits in the mine cart.</summary>
    public const float BeamUnderside = 1f;
    public const float StalactiteTipHeight = 0.95f;

    /// <summary>The mine cart's two layers share one 2:1 frame, drawn this many creature heights wide.
    /// The rest are fractions of that frame from its top: the axles (the wheel centres) at 30 and 70
    /// percent across and 86 down, the creature's feet at 58 down, the near rim at 30 and the tub's
    /// bottom at 80.</summary>
    public const float CartWidth = 1.25f;
    private const float CartAxleY = 0.86f;
    private const float CartAxleX = 0.2f;
    private const float CartSeatY = 0.58f;
    private const float CartWheel = 0.14f;

    /// <summary>How far above its base speed a descent can carry the cart.</summary>
    public const float CeilingFactor = GameScoring.HillRollSpeedCeiling;

    public static readonly HillWorldDef[] Worlds =
    [
        new(HillWorld.Pasture, "pasture", 3f, 6f,
            new Vector4(0.17f, 0.10f, 0.20f, 1f), new Vector4(0.95f, 0.72f, 0.52f, 1f), new Vector4(0.98f, 0.80f, 0.55f, 1f),
            new Vector4(0.42f, 0.30f, 0.42f, 1f), new Vector4(0.16f, 0.11f, 0.20f, 1f), new Vector4(0.98f, 0.88f, 0.65f, 1f)),
        new(HillWorld.Mine, "mine", 3.5f, 8f,
            new Vector4(0.10f, 0.07f, 0.09f, 1f), new Vector4(0.23f, 0.16f, 0.19f, 1f), new Vector4(1f, 0.69f, 0.35f, 1f),
            new Vector4(0.36f, 0.26f, 0.24f, 1f), new Vector4(0.14f, 0.10f, 0.10f, 1f), new Vector4(1f, 0.75f, 0.42f, 1f)),
        new(HillWorld.Cavern, "cavern", 4f, 9f,
            new Vector4(0.05f, 0.12f, 0.16f, 1f), new Vector4(0.12f, 0.23f, 0.29f, 1f), new Vector4(0.37f, 0.88f, 0.85f, 1f),
            new Vector4(0.20f, 0.40f, 0.44f, 1f), new Vector4(0.06f, 0.15f, 0.18f, 1f), new Vector4(0.55f, 0.95f, 0.92f, 1f)),
        new(HillWorld.Forge, "forge", 4.5f, 10f,
            new Vector4(0.16f, 0.06f, 0.06f, 1f), new Vector4(0.42f, 0.16f, 0.10f, 1f), new Vector4(1f, 0.48f, 0.23f, 1f),
            new Vector4(0.30f, 0.14f, 0.12f, 1f), new Vector4(0.10f, 0.05f, 0.05f, 1f), new Vector4(1f, 0.55f, 0.25f, 1f)),
        new(HillWorld.SkyRails, "skyrails", 5f, 11f,
            new Vector4(0.29f, 0.18f, 0.43f, 1f), new Vector4(0.95f, 0.63f, 0.48f, 1f), new Vector4(1f, 0.85f, 0.70f, 1f),
            new Vector4(0.86f, 0.80f, 0.92f, 1f), new Vector4(0.55f, 0.50f, 0.72f, 1f), new Vector4(1f, 0.92f, 0.80f, 1f)),
        new(HillWorld.Aether, "aether", 6f, 13f,
            new Vector4(0.16f, 0.08f, 0.31f, 1f), new Vector4(0.42f, 0.23f, 0.66f, 1f), new Vector4(0.73f, 0.61f, 0.96f, 1f),
            new Vector4(0.36f, 0.24f, 0.55f, 1f), new Vector4(0.12f, 0.07f, 0.22f, 1f), new Vector4(0.85f, 0.65f, 1f, 1f)),
    ];

    public static readonly Vector4 Gold = new(0.98f, 0.84f, 0.46f, 1f);
    public static readonly Vector4 Danger = new(0.95f, 0.30f, 0.24f, 1f);
    public static readonly Vector4 Rust = new(0.82f, 0.41f, 0.23f, 1f);
    public static readonly Vector4 Cream = new(0.94f, 0.92f, 0.88f, 1f);
    public static readonly Vector4 Slate = new(0.29f, 0.28f, 0.34f, 1f);
    public static readonly Vector4 Plum = new(0.35f, 0.27f, 0.45f, 1f);
    public static readonly Vector4 Thorn = new(0.23f, 0.15f, 0.31f, 1f);
    public static readonly Vector4 Timber = new(0.29f, 0.20f, 0.15f, 1f);
    public static readonly Vector4 Feather = new(0.93f, 0.90f, 1f, 1f);
    public static readonly Vector4 Magnet = new(0.95f, 0.40f, 0.42f, 1f);
    public static readonly Vector4 Shield = new(0.62f, 0.94f, 0.96f, 1f);
    public static readonly Vector4 Heart = new(0.95f, 0.48f, 0.60f, 1f);
    public static readonly Vector4 Ember = new(1f, 0.48f, 0.23f, 1f);
    public static readonly Vector4 Lantern = new(1f, 0.75f, 0.42f, 1f);
    public static readonly Vector4 AetherGem = new(0.73f, 0.61f, 0.96f, 1f);

    public static int WorldIndex(float x) => (int)MathF.Floor(MathF.Max(0f, x) / WorldMetres) % WorldCount;

    public static int Day(float x) => (int)MathF.Floor(MathF.Max(0f, x) / DayMetres) + 1;

    /// <summary>Metres into the current world.</summary>
    public static float Local(float x) => MathF.Max(0f, x) - (MathF.Floor(MathF.Max(0f, x) / WorldMetres) * WorldMetres);

    public static HillWorldDef Def(HillWorld world) => Worlds[(int)world];

    public static HillWorldDef Def(int index) => Worlds[((index % WorldCount) + WorldCount) % WorldCount];

    /// <summary>The speed the cart never falls below at x: the tutorial's until its script ends at
    /// <paramref name="tutorialEnd"/>, then half as fast again and rising with no top (owner,
    /// 2026-09-21). It rises by the square root of the distance so the gain is steady in time: a cart
    /// at its base gains <see cref="GameScoring.HillRollSpeedGain"/> m/s every second.</summary>
    public static float BaseSpeed(float x, float tutorialEnd) =>
        x < tutorialEnd
            ? TutorialSpeed
            : MathF.Sqrt((GameScoring.HillRollRunSpeed * GameScoring.HillRollRunSpeed)
                + (2f * GameScoring.HillRollSpeedGain * (x - tutorialEnd)));

    public static string Path(string assetRoot, string name) =>
        System.IO.Path.Combine(assetRoot, "games", "hillroll", name + ".png");

    public static bool Sprite(OsAppContext ctx, ImDrawListPtr dl, string assetRoot, string name, Vector2 centre,
        float height, float? width = null, float alpha = 1f, bool flipX = false, float angle = 0f, Vector4? tint = null) =>
        GameArt.Sprite(ctx, dl, Path(assetRoot, name), centre, height, width, alpha, flipX, angle, tint);

    public static float WheelRadius(float petPx) => petPx * CartWidth * 0.5f * CartWheel;

    /// <summary>The mine cart standing on the rail point <paramref name="rail"/>, tipped by
    /// <paramref name="pitch"/>: the far wall and the dark inside, then <paramref name="rider"/> at the
    /// seat, then the near wall and the wheels over it, so the creature sits in the tub instead of on
    /// its lid. The game and the guide both draw it here. Returns where the creature's feet are.</summary>
    public static Vector2 DrawMinecart(OsAppContext ctx, ImDrawListPtr dl, string root, Vector2 rail, float pitch, float petPx,
        float wheelSpin, float alpha, Action<Vector2>? rider)
    {
        var w = petPx * CartWidth;
        var h = w * 0.5f;
        var wheelR = h * CartWheel;
        var top = -(wheelR * 0.1f) - (CartAxleY * h);
        var (sin, cos) = MathF.SinCos(pitch);
        Vector2 At(float fx, float fy)
        {
            var local = new Vector2(fx * w, top + (fy * h));
            return new Vector2(rail.X + (local.X * cos) - (local.Y * sin), rail.Y + (local.X * sin) + (local.Y * cos));
        }

        var centre = At(0f, 0.5f);
        if (!Sprite(ctx, dl, root, "minecart_back", centre, h, width: w, alpha: alpha, angle: pitch))
        {
            Quad(dl, At(-0.4f, 0.18f), At(0.4f, 0.18f), At(0.44f, 0.31f), At(-0.44f, 0.31f), Look.U32(new Vector4(0.16f, 0.13f, 0.17f, alpha)));
            dl.AddLine(At(-0.4f, 0.18f), At(0.4f, 0.18f), Look.U32(new Vector4(0.6f, 0.45f, 0.32f, alpha)), MathF.Max(1.5f, h * 0.04f));
        }

        var seat = At(0f, CartSeatY);
        rider?.Invoke(seat);

        if (!Sprite(ctx, dl, root, "minecart_front", centre, h, width: w, alpha: alpha, angle: pitch))
        {
            DrawMinecartFront(dl, At, h, alpha);
        }

        foreach (var side in new[] { -CartAxleX, CartAxleX })
        {
            var hub = At(side, CartAxleY);
            if (!Sprite(ctx, dl, root, "minecart_wheel", hub, wheelR * 2.2f, alpha: alpha, angle: wheelSpin + pitch))
            {
                DrawWheelStandIn(dl, hub, wheelR, wheelSpin + pitch, alpha);
            }
        }
        return seat;
    }

    private static void DrawMinecartFront(ImDrawListPtr dl, Func<float, float, Vector2> at, float h, float alpha)
    {
        var iron = Look.U32(new Vector4(0.34f, 0.38f, 0.48f, alpha));
        var strap = Look.U32(new Vector4(0.24f, 0.26f, 0.35f, alpha));
        var brass = Look.U32(new Vector4(0.85f, 0.68f, 0.36f, alpha));
        Quad(dl, at(-0.3f, 0.8f), at(0.3f, 0.8f), at(0.3f, 0.9f), at(-0.3f, 0.9f), strap);
        Quad(dl, at(-0.44f, 0.3f), at(0.44f, 0.3f), at(0.35f, 0.8f), at(-0.35f, 0.8f), iron);
        foreach (var fx in new[] { -0.2f, 0.2f })
        {
            Quad(dl, at(fx - 0.035f, 0.3f), at(fx + 0.035f, 0.3f), at((fx * 0.85f) + 0.035f, 0.8f), at((fx * 0.85f) - 0.035f, 0.8f), strap);
            dl.AddCircleFilled(at(fx, 0.42f), h * 0.03f, brass, 8);
            dl.AddCircleFilled(at(fx * 0.9f, 0.68f), h * 0.03f, brass, 8);
        }
        Quad(dl, at(-0.46f, 0.26f), at(0.46f, 0.26f), at(0.45f, 0.34f), at(-0.45f, 0.34f), Look.U32(new Vector4(0.6f, 0.42f, 0.28f, alpha)));
        dl.AddLine(at(-0.46f, 0.26f), at(0.46f, 0.26f), Look.U32(Cream, 0.6f * alpha), MathF.Max(1f, h * 0.02f));
        var lamp = at(0.47f, 0.4f);
        dl.AddLine(at(0.45f, 0.3f), lamp, strap, MathF.Max(1f, h * 0.02f));
        Look.Halo(dl, lamp, h * 0.22f, Lantern, 0.35f * alpha, 3);
        dl.AddCircleFilled(lamp, h * 0.06f, Look.U32(Lantern, alpha), 10);
    }

    private static void DrawWheelStandIn(ImDrawListPtr dl, Vector2 hub, float r, float spin, float alpha)
    {
        dl.AddCircleFilled(hub, r, Look.U32(new Vector4(0.2f, 0.21f, 0.27f, alpha)), 18);
        dl.AddCircle(hub, r * 0.85f, Look.U32(new Vector4(0.42f, 0.44f, 0.52f, alpha)), 18, MathF.Max(1f, r * 0.14f));
        for (var i = 0; i < 4; i++)
        {
            var a = spin + (i * MathF.PI * 0.5f);
            dl.AddLine(hub, hub + (new Vector2(MathF.Cos(a), MathF.Sin(a)) * r * 0.8f), Look.U32(new Vector4(0.42f, 0.44f, 0.52f, alpha)),
                MathF.Max(1f, r * 0.14f));
        }
        dl.AddCircleFilled(hub, r * 0.28f, Look.U32(new Vector4(0.85f, 0.68f, 0.36f, alpha)), 10);
    }

    private static void Quad(ImDrawListPtr dl, Vector2 a, Vector2 b, Vector2 c, Vector2 d, uint colour)
    {
        dl.PathLineTo(a);
        dl.PathLineTo(b);
        dl.PathLineTo(c);
        dl.PathLineTo(d);
        dl.PathFillConvex(colour);
    }

    /// <summary>A rock resting on the rails with its base at <paramref name="ground"/>. The stand-in is
    /// a slate lump with a cream highlight and a rust rim, loud on purpose: the first hazards were
    /// rejected for being invisible.</summary>
    public static void DrawRock(OsAppContext ctx, ImDrawListPtr dl, string root, Vector2 ground, float size, int variant, float alpha = 1f)
    {
        var height = size * 2.3f;
        if (Sprite(ctx, dl, root, $"rock_{variant}", ground - new Vector2(0f, height * (0.5f - RockFoot)), height, alpha: alpha))
        {
            return;
        }
        var at = ground - new Vector2(0f, size * 0.95f);
        var body = Look.U32(Slate, alpha);
        var rim = Look.U32(Rust, alpha);
        dl.AddCircleFilled(at + new Vector2(-size * 0.4f, size * 0.25f), size * 0.8f, rim, 16);
        dl.AddCircleFilled(at + new Vector2(size * 0.35f, size * 0.3f), size * 0.7f, rim, 16);
        dl.AddCircleFilled(at - new Vector2(0f, size * 0.15f), size * 0.78f, rim, 16);
        dl.AddCircleFilled(at + new Vector2(-size * 0.4f, size * 0.3f), size * 0.7f, body, 16);
        dl.AddCircleFilled(at + new Vector2(size * 0.35f, size * 0.35f), size * 0.6f, body, 16);
        dl.AddCircleFilled(at - new Vector2(0f, size * 0.1f), size * 0.68f, body, 16);
        dl.AddCircleFilled(at - new Vector2(size * 0.2f, size * 0.45f), size * 0.26f, Look.U32(Cream, 0.85f * alpha), 12);
    }

    /// <summary>A timber beam across the track at head height, standing on two posts with its feet at
    /// <paramref name="ground"/>. A standing creature meets it; a ducked one passes under.</summary>
    public static void DrawBeam(OsAppContext ctx, ImDrawListPtr dl, string root, Vector2 ground, float height, int variant, float alpha = 1f)
    {
        var width = height * 1.5f;
        var centre = ground - new Vector2(0f, height * (0.5f - BeamFoot));
        if (Sprite(ctx, dl, root, $"beam_{variant}", centre, height, width: width, alpha: alpha))
        {
            return;
        }
        var post = Look.U32(Timber, alpha);
        var postW = width * 0.08f;
        var barTop = ground.Y - height * 0.95f;
        var barBottom = ground.Y - height * 0.55f;
        dl.AddRectFilled(new Vector2(ground.X - width * 0.42f, barTop), new Vector2(ground.X - width * 0.42f + postW, ground.Y), post);
        dl.AddRectFilled(new Vector2(ground.X + width * 0.42f - postW, barTop), new Vector2(ground.X + width * 0.42f, ground.Y), post);
        var left = ground.X - width * 0.48f;
        var right = ground.X + width * 0.48f;
        dl.AddRectFilled(new Vector2(left, barTop), new Vector2(right, barBottom), Look.U32(Timber, alpha), height * 0.05f);
        var stripes = 6;
        var stripeW = (right - left) / stripes;
        for (var i = 0; i < stripes; i += 2)
        {
            var sx = left + (i * stripeW);
            dl.AddRectFilled(new Vector2(sx, barTop + height * 0.08f), new Vector2(sx + stripeW, barBottom - height * 0.08f),
                Look.U32(Rust, alpha));
        }
        dl.AddLine(new Vector2(left, barTop), new Vector2(right, barTop), Look.U32(Cream, 0.9f * alpha), MathF.Max(1.5f, height * 0.03f));
    }

    /// <summary>A crystal spike hanging point-down with its tip at <paramref name="tip"/>, from a column
    /// of the world's own rock that reaches up to <paramref name="ceiling"/>: without it the spike hung
    /// from nothing (owner, 2026-09-21). The column is the world's fill tiled, or a dark slab.</summary>
    public static void DrawStalactite(OsAppContext ctx, ImDrawListPtr dl, string root, Vector2 tip, float length, int variant,
        float ceiling, HillWorldDef world, float alpha = 1f)
    {
        var frameTop = tip.Y + (length * StalactiteTip) - length;
        var rootY = frameTop + (length * StalactiteRoot);
        var columnW = length * 0.36f;
        var columnBottom = rootY + (length * 0.08f);
        if (ceiling < columnBottom)
        {
            var left = tip.X - (columnW * 0.5f);
            var right = tip.X + (columnW * 0.5f);
            if (ctx.Capabilities.Textures.Get(Path(root, $"fill_{world.Key}")) is { } fill)
            {
                var tint = Look.U32(new Vector4(0.75f, 0.75f, 0.75f, alpha));
                for (var y = columnBottom; y > ceiling; y -= columnW)
                {
                    var tileTop = MathF.Max(ceiling, y - columnW);
                    dl.AddImage(fill, new Vector2(left, tileTop), new Vector2(right, y), new Vector2(0f, 1f - ((y - tileTop) / columnW)), Vector2.One, tint);
                }
            }
            else
            {
                dl.AddRectFilled(new Vector2(left, ceiling), new Vector2(right, columnBottom), Look.U32(world.HillBottom, alpha));
            }
            dl.AddLine(new Vector2(left, ceiling), new Vector2(left, columnBottom), Look.U32(Cream, 0.25f * alpha), 1.5f);
            dl.AddLine(new Vector2(right, ceiling), new Vector2(right, columnBottom), Look.U32(new Vector4(0f, 0f, 0f, 0.4f), alpha), 1.5f);
        }
        if (Sprite(ctx, dl, root, $"stalactite_{variant}", new Vector2(tip.X, frameTop + (length * 0.5f)), length, alpha: alpha))
        {
            return;
        }
        var half = length * 0.2f;
        var top = tip.Y - length;
        dl.AddTriangleFilled(new Vector2(tip.X - half - 2f, top), new Vector2(tip.X + half + 2f, top), tip + new Vector2(0f, 2f), Look.U32(Cream, 0.8f * alpha));
        dl.AddTriangleFilled(new Vector2(tip.X - half, top), new Vector2(tip.X + half, top), tip, Look.U32(Plum, alpha));
        dl.AddCircleFilled(tip - new Vector2(0f, length * 0.08f), length * 0.06f, Look.U32(Look.Crystal, alpha), 10);
    }

    /// <summary>A floating thorn puff centred on <paramref name="centre"/>: a plum cloud wearing
    /// cream-tipped thorns so its outline reads against any sky.</summary>
    public static void DrawSpike(OsAppContext ctx, ImDrawListPtr dl, string root, Vector2 centre, float size, int variant, float alpha = 1f)
    {
        if (Sprite(ctx, dl, root, $"spike_{variant}", centre, size * 2.5f, alpha: alpha))
        {
            return;
        }
        Look.Halo(dl, centre, size * 1.8f, Rust, 0.25f * alpha, 3);
        for (var i = 0; i < 8; i++)
        {
            var a = i * MathF.Tau / 8f;
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
            var side = new Vector2(-dir.Y, dir.X) * size * 0.18f;
            dl.AddTriangleFilled(centre + (dir * size * 0.7f) + side, centre + (dir * size * 0.7f) - side,
                centre + (dir * size * 1.3f), Look.U32(Thorn, alpha));
            dl.AddCircleFilled(centre + (dir * size * 1.25f), size * 0.08f, Look.U32(Cream, alpha), 8);
        }
        dl.AddCircleFilled(centre, size * 0.82f, Look.U32(Plum, alpha), 24);
        dl.AddCircleFilled(centre - new Vector2(size * 0.2f, size * 0.25f), size * 0.35f, Look.U32(Cream, 0.25f * alpha), 16);
        var eye = Look.U32(Cream, alpha);
        dl.AddLine(centre + new Vector2(-size * 0.38f, -size * 0.05f), centre + new Vector2(-size * 0.12f, size * 0.05f), eye, MathF.Max(1.5f, size * 0.12f));
        dl.AddLine(centre + new Vector2(size * 0.38f, -size * 0.05f), centre + new Vector2(size * 0.12f, size * 0.05f), eye, MathF.Max(1.5f, size * 0.12f));
    }

    /// <summary>The jump keys as a row, Space / W / Up, centred on <paramref name="centre"/>.</summary>
    public static void JumpKeys(ImDrawListPtr dl, Vector2 centre, float alpha) =>
        KeyRow(dl, centre, alpha, ("Space", null, 76f), ("W", null, 34f), (null, FontAwesomeIcon.ArrowUp, 34f));

    /// <summary>The duck keys as a row, S / Down, centred on <paramref name="centre"/>.</summary>
    public static void DuckKeys(ImDrawListPtr dl, Vector2 centre, float alpha) =>
        KeyRow(dl, centre, alpha, ("S", null, 34f), (null, FontAwesomeIcon.ArrowDown, 34f));

    private static void KeyRow(ImDrawListPtr dl, Vector2 centre, float alpha, params (string? Label, FontAwesomeIcon? Arrow, float Width)[] keys)
    {
        var gap = Px(18f);
        var total = gap * (keys.Length - 1);
        foreach (var key in keys)
        {
            total += Px(key.Width);
        }
        var x = centre.X - (total * 0.5f);
        for (var i = 0; i < keys.Length; i++)
        {
            var w = Px(keys[i].Width);
            KeyCap(dl, new Vector2(x + (w * 0.5f), centre.Y), keys[i].Label, keys[i].Arrow, alpha, keys[i].Width);
            x += w;
            if (i < keys.Length - 1)
            {
                Look.Centred(dl, "/", x + (gap * 0.5f), centre.Y - (ImGui.GetTextLineHeight() * 0.5f), Look.U32(Look.CrystalPale, alpha));
                x += gap;
            }
        }
    }

    /// <summary>A key cap floating in the sky: a label, or an arrow when <paramref name="arrow"/> is set.
    /// The tutorial hangs one over each hazard it introduces; the guide draws the same caps.</summary>
    public static void KeyCap(ImDrawListPtr dl, Vector2 centre, string? label, FontAwesomeIcon? arrow, float alpha, float width = 34f)
    {
        var side = Px(34f);
        var w = Px(width);
        var tl = centre - new Vector2(w * 0.5f, side * 0.5f);
        var br = centre + new Vector2(w * 0.5f, side * 0.5f);
        dl.AddRectFilled(tl + new Vector2(0f, Px(3f)), br + new Vector2(0f, Px(3f)), Look.U32(new Vector4(0f, 0f, 0f, 0.35f * alpha)), Px(8f));
        dl.AddRectFilled(tl, br, Look.U32(new Vector4(0.08f, 0.09f, 0.16f, 0.85f * alpha)), Px(8f));
        dl.AddRect(tl, br, Look.U32(Look.CrystalPale, 0.9f * alpha), Px(8f), ImDrawFlags.None, Px(1.6f));
        if (arrow is { } icon)
        {
            IconDraw.AddCentered(dl, icon, Px(15f), centre, Look.U32(Look.CrystalPale, alpha));
            return;
        }
        Look.Centred(dl, label ?? string.Empty, centre.X, centre.Y - (ImGui.GetTextLineHeight() * 0.5f), Look.U32(Look.CrystalPale, alpha));
    }
}
