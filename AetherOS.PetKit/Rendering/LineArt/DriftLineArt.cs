namespace AetherOS.PetKit.Rendering.LineArt;

using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;

using static AetherOS.PetKit.Rendering.LineArt.LineShell;

/// <summary>
/// The Drift, drawn: Ice's yeti cub. A shaggy dome facing the camera, five fur lobes over the crown
/// and shoulders and one lock down each flank, all one union (outlines first, then fills, as on the
/// Grumble), with the face on a calm heart-shaped plane. It stands on two wide planted feet and
/// sways 5 degrees over them on a 4 s loop while every lobe trails the body by 0.2 to 0.7 s.
///
/// <para>Geometry is authored in the approved concept's own units (<c>drift.svg</c>: 512 canvas,
/// ground at y 440) and mapped into the cell by <see cref="A(float, float)"/>, so the numbers diff
/// against the concept directly.</para>
///
/// <para>Channels: Sx/Sy/Dy as everyone's; <see cref="Ch.Sway"/> is the body's tilt in degrees about
/// the feet; <see cref="Ch.Fin"/> and <see cref="Ch.Neck"/> are the sine and cosine of the lagging
/// fur wave, so each lobe reads its own delay from one pair; <see cref="Ch.Spike"/> is the fur's puff
/// (1 at rest); <see cref="Ch.Amp"/> lifts the fur against the body (positive droops).</para>
/// </summary>
public static class DriftLineArt
{
    public const float Cell = 384f;

    public const float CX = 192f;

    private const float Sole = 309f;

    private const float ArtK = 0.78f;

    private const float ArtCX = 256f;

    private const float ArtGround = 440f;

    /// <summary>The concept sways about (256, 432): the planted feet, just above the ground.</summary>
    private const float PivotY = Sole - (8f * ArtK);

    public static float InkWidth { get; set; } = 12f;

    /// <summary>The union's outline is half-buried by the second fill pass, so it strokes wider
    /// than it shows.</summary>
    private static float UnionInk => InkWidth * 1.5f;

    private const float FootInk = 9f;

    private const float EarInk = 8f;

    private const float TickW = 4f;

    private static readonly Vector2[] BodyPath =
    [
        new(256f, 134f),
        new(190f, 134f), new(136f, 188f), new(136f, 254f),
        new(136f, 300f), new(130f, 334f), new(138f, 364f),
        new(148f, 400f), new(198f, 412f), new(256f, 412f),
        new(314f, 412f), new(364f, 400f), new(374f, 364f),
        new(382f, 334f), new(376f, 300f), new(376f, 254f),
        new(376f, 188f), new(322f, 134f), new(256f, 134f),
    ];

    private static readonly Vector2[] BodyLightPath =
    [
        new(249f, 136.7f),
        new(187.6f, 136.7f), new(137.4f, 186.9f), new(137.4f, 248.3f),
        new(137.4f, 291f), new(131.8f, 322.7f), new(139.3f, 350.6f),
        new(148.6f, 384f), new(195.1f, 395.2f), new(249f, 395.2f),
        new(302.9f, 395.2f), new(349.4f, 384f), new(358.7f, 350.6f),
        new(366.2f, 322.7f), new(360.6f, 291f), new(360.6f, 248.3f),
        new(360.6f, 186.9f), new(310.4f, 136.7f), new(249f, 136.7f),
    ];

    /// <summary>The face plane: a heart with an ape-like hairline dip, so it reads as a face rather
    /// than as a parka hood.</summary>
    private static readonly Vector2[] HeartPath =
    [
        new(256f, 194f),
        new(244f, 186f), new(232f, 184f), new(214f, 184f),
        new(180f, 184f), new(156f, 218f), new(156f, 258f),
        new(156f, 302f), new(202f, 332f), new(256f, 332f),
        new(310f, 332f), new(356f, 302f), new(356f, 258f),
        new(356f, 218f), new(332f, 184f), new(298f, 184f),
        new(280f, 184f), new(268f, 186f), new(256f, 194f),
    ];

    private static readonly Vector2[] FootLPath =
    [
        new(246f, 425f),
        new(243f, 439f), new(213f, 444f), new(180f, 435f),
        new(146f, 427f), new(122f, 409f), new(126f, 395f),
        new(129f, 381f), new(159f, 376f), new(192f, 385f),
        new(226f, 393f), new(250f, 411f), new(246f, 425f),
    ];

    private static readonly Vector2[] FootRPath = Mirror(FootLPath);

    private static readonly Vector2[] FootLInner =
    [
        new(236f, 420f),
        new(234f, 430f), new(207f, 433f), new(177f, 425f),
        new(147f, 418f), new(125f, 403f), new(128f, 392f),
        new(130f, 382f), new(157f, 379f), new(187f, 387f),
        new(217f, 394f), new(239f, 409f), new(236f, 420f),
    ];

    private static readonly Vector2[] FootRInner =
    [
        new(376f, 392f),
        new(379f, 403f), new(357f, 418f), new(327f, 425f),
        new(297f, 433f), new(270f, 430f), new(268f, 420f),
        new(265f, 409f), new(287f, 394f), new(317f, 387f),
        new(347f, 379f), new(374f, 382f), new(376f, 392f),
    ];

    /// <summary>Toe ticks on the left foot, as (from, to) pairs; the right foot mirrors them.</summary>
    private static readonly Vector2[] Toes =
    [
        new(152f, 424f), new(155f, 410f),
        new(168f, 431f), new(172f, 417f),
        new(186f, 436f), new(189f, 422f),
    ];

    /// <summary>The crown and shoulder lobes, in draw order: a teardrop from a root buried in the
    /// body out to a circle, the delay it trails the sway by, the concept's lit copy (translate
    /// and scale) and how much of the fur lift it takes.</summary>
    private static readonly (Vector2 Root, Vector2 Centre, float R, float Lag, Vector3 Light, float Lift)[] Lobes =
    [
        (new(256f, 196f), new(256f, 147f), 20f, 0.20f, new(60f, 32.8f, 0.75f), 0.6f),
        (new(242f, 160f), new(207f, 157f), 23f, 0.35f, new(47.8f, 35.2f, 0.75f), 0.7f),
        (new(270f, 160f), new(305f, 157f), 23f, 0.35f, new(72.2f, 35.2f, 0.75f), 0.7f),
        (new(200f, 172f), new(167f, 194f), 22f, 0.50f, new(37.8f, 44.5f, 0.75f), 0.85f),
        (new(312f, 172f), new(345f, 194f), 22f, 0.50f, new(82.2f, 44.5f, 0.75f), 0.85f),
    ];

    /// <summary>The left flank lock relative to its root: a comma hanging over the paw. The right
    /// lock mirrors it.</summary>
    private static readonly Vector2[] LockPath =
    [
        new(0f, 0f),
        new(0f, 24f), new(-19.6f, 29.7f), new(-22.8f, 48.1f),
        new(-23.9f, 54.1f), new(-19.9f, 59.8f), new(-13.9f, 60.8f),
        new(-7.9f, 61.9f), new(-2.2f, 57.9f), new(-1.2f, 51.9f),
        new(3.5f, 25.7f), new(10f, 0.7f), new(0f, 0f),
    ];

    /// <summary>The lock is not star-shaped about its centroid; this point is inside its kernel.</summary>
    private static readonly Vector2 LockFan = new(0.5f, 30f);

    private static readonly (Vector2 Root, float Side, Vector3 Light)[] Locks =
    [
        (new(137f, 262f), 1f, new(25.5f, 66.6f, 0.78f)),
        (new(375f, 262f), -1f, new(83.1f, 66.6f, 0.78f)),
    ];

    private const float LockLag = 0.70f;

    /// <summary>How much one unit of fur lift stretches a lock along its length.</summary>
    private const float LockStretch = 0.016f;

    /// <summary>How far each lobe swings about its root against the sway, in degrees.</summary>
    private const float FurSwing = 6f;

    /// <summary>The idle loop the fur delays are measured against, in seconds.</summary>
    private const float SwayPeriod = 4f;

    /// <summary>How much of the spring's own lag behind the sway the fur adds on top, so an
    /// emote's tilt trails too.</summary>
    private const float TrailK = 1.2f;

    private const float MaxFurAngle = 12f;

    private const int ArcSteps = 24;

    private const int CurveSteps = 12;

    private const int OvalSteps = 20;

    private const int MaxPoints = 96;

    private const float NubR = 16f;

    private static readonly Vector2 NubArt = new(144f, 342f);

    /// <summary>The outer arc of the left nub: the part of its circle outside the body and the
    /// lock at rest. The right nub mirrors it.</summary>
    private static readonly (float From, float To) NubSweep = SolveNub();

    private const float EyeY = 162f;

    private const float MouthY = 204f;

    private const float FaceLift = 42f;

    private const float BlushDx = 60f;

    private const float BlushY = 190f;

    private const float HeadY = 78f;

    private const float BodyY = 220f;

    private const float TailDx = -30f;

    private const float TailY = 272f;

    /// <summary>The face plane's value: the base carried 0.38 of the way to the shadow, opaque so
    /// it never doubles over the union.</summary>
    private const float PlaneV = 175f / 255f;

    private static readonly EyeRig Rig = new(
        Dx: 31f, Y: EyeY, Rx: 27.5f, Ry: 34.5f,
        PupilRx: 19f, PupilRy: 25f, RingW: 9f, PupilOut: 4f,
        BigDx: 8.6f, BigDy: 14f, BigR: 7.4f,
        SmallDx: 7f, SmallDy: 11.5f, SmallR: 3.7f,
        ShutBow: 17f, LashW: 10f);

    /// <summary>A heavy furred mass: enough give that the sway settles rather than arrives, and a
    /// slow trim so the fur's extra trail shows.</summary>
    public static readonly Material Stuff = new(Springiness: 0.30f, TrimLag: 0.55f);

    private static Key K(float sx, float sy, float dy, float sway, float fin, float neck, float puff, float lift, EyeState eye, bool blush = false)
    {
        var c = Neutral();
        c[(int)Ch.Sx] = sx;
        c[(int)Ch.Sy] = sy;
        c[(int)Ch.Dy] = dy;
        c[(int)Ch.Sway] = sway;
        c[(int)Ch.Fin] = fin;
        c[(int)Ch.Neck] = neck;
        c[(int)Ch.Spike] = puff;
        c[(int)Ch.Amp] = lift;
        return new Key(c, eye, blush);
    }

    private static readonly Key[] Poses =
    [
        // idle 0-7, 2 fps, loop: the 4 s sway over the planted feet
        K(1.000f, 1.000f, 0.000f, 0.000f, 0.000f, 1.000f, 1.000f, 0.000f, Open),
        K(1.003f, 0.997f, 0.000f, 3.536f, 0.707f, 0.707f, 1.000f, 0.000f, Open),
        K(1.006f, 0.994f, 0.000f, 5.000f, 1.000f, 0.000f, 1.000f, 0.000f, Open),
        K(1.003f, 0.997f, 0.000f, 3.536f, 0.707f, -0.707f, 1.000f, 0.000f, Open),
        K(1.000f, 1.000f, 0.000f, 0.000f, 0.000f, -1.000f, 1.000f, 0.000f, Open),
        K(1.003f, 0.997f, 0.000f, -3.536f, -0.707f, -0.707f, 1.000f, 0.000f, Open),
        K(1.006f, 0.994f, 0.000f, -5.000f, -1.000f, 0.000f, 1.000f, 0.000f, Open),
        K(1.003f, 0.997f, 0.000f, -3.536f, -0.707f, 0.707f, 1.000f, 0.000f, Open),

        // blink 8-10
        K(1.000f, 1.000f, 0.000f, 0.000f, 0.000f, 0.000f, 1.000f, 0.000f, Open),
        K(1.000f, 1.000f, 0.000f, 0.000f, 0.000f, 0.000f, 1.000f, 0.000f, Shut),
        K(1.000f, 1.000f, 0.000f, 0.000f, 0.000f, 0.000f, 1.000f, 0.000f, HalfShut),

        // boop 11-16, 12 fps: the fur puffs, a small bounce, the lobes shiver back into place
        K(1.030f, 0.970f, 1.000f, 0.000f, 0.000f, 0.000f, 1.150f, -1.000f, Wide),
        K(1.100f, 0.900f, 4.000f, 0.000f, 0.500f, 0.000f, 1.450f, -3.000f, Wide),
        K(0.950f, 1.060f, -5.000f, 0.000f, -0.600f, 0.000f, 1.350f, 3.000f, Squint),
        K(1.030f, 0.970f, 1.000f, 0.000f, 0.350f, 0.000f, 1.180f, -1.000f, Wide),
        K(1.000f, 1.000f, 0.000f, 0.000f, -0.150f, 0.000f, 1.060f, 0.500f, Happy, true),
        K(1.000f, 1.000f, 0.000f, 0.000f, 0.000f, 0.000f, 1.000f, 0.000f, Happy, true),

        // nap 17-22, 2 fps, loop: hunched, the fur settled and drooping, the sway nearly stopped
        K(1.050f, 0.950f, 4.000f, 0.000f, 0.000f, 0.250f, 0.920f, 2.500f, Shut, true),
        K(1.052f, 0.948f, 4.200f, 0.693f, 0.217f, 0.125f, 0.920f, 2.500f, Shut, true),
        K(1.056f, 0.944f, 4.600f, 0.693f, 0.217f, -0.125f, 0.920f, 2.500f, Shut, true),
        K(1.058f, 0.942f, 4.800f, 0.000f, 0.000f, -0.250f, 0.920f, 2.500f, Shut, true),
        K(1.056f, 0.944f, 4.600f, -0.693f, -0.217f, -0.125f, 0.920f, 2.500f, Shut, true),
        K(1.052f, 0.948f, 4.200f, -0.693f, -0.217f, 0.125f, 0.920f, 2.500f, Shut, true),

        // hop 23-32, 12 fps: heavy and short, and the fur lands a beat after the body
        K(1.060f, 0.940f, 3.000f, 0.000f, 0.000f, 0.000f, 1.000f, 0.000f, Open),
        K(1.120f, 0.890f, 6.000f, 0.000f, 0.000f, 0.000f, 1.000f, 1.000f, Squint),
        K(0.950f, 1.060f, -12.000f, 0.000f, 0.000f, 0.000f, 1.000f, 5.000f, Wide),
        K(0.940f, 1.080f, -24.000f, 0.000f, 0.000f, 0.000f, 1.020f, 6.000f, Wide),
        K(0.950f, 1.060f, -27.000f, 0.000f, 0.000f, 0.000f, 1.040f, 2.000f, Open),
        K(0.970f, 1.030f, -20.000f, 0.000f, 0.000f, 0.000f, 1.060f, -3.000f, Open),
        K(0.995f, 1.005f, -7.000f, 0.000f, 0.000f, 0.000f, 1.080f, -6.000f, Wide),
        K(1.140f, 0.880f, 5.000f, 0.000f, 0.000f, 0.000f, 1.100f, -7.000f, Squint),
        K(1.030f, 0.975f, 1.000f, 0.000f, 0.000f, 0.000f, 1.030f, 3.000f, Open),
        K(1.000f, 1.000f, 0.000f, 0.000f, 0.000f, 0.000f, 1.000f, 0.000f, Open),

        // 33-37: the rest-registered eye rungs
        K(1.000f, 1.000f, 0.000f, 0.000f, 0.000f, 0.000f, 1.000f, 0.000f, ThreeQ),
        K(1.000f, 1.000f, 0.000f, 0.000f, 0.000f, 0.000f, 1.000f, 0.000f, HalfShut),
        K(1.000f, 1.000f, 0.000f, 0.000f, 0.000f, 0.000f, 1.000f, 0.000f, Quarter),
        K(1.000f, 1.000f, 0.000f, 0.000f, 0.000f, 0.000f, 1.000f, 0.000f, Drowsy),
        K(1.000f, 1.000f, 0.000f, 0.000f, 0.000f, 0.000f, 1.000f, 0.000f, Heavy),
    ];

    public static Channels WithAmbient(Channels target, int[] frames, float beat, out bool clipDrives, out float driven)
        => LineShell.WithAmbient(target, Poses, frames, beat, out clipDrives, out driven);

    public static Channels PoseAt(int prev, int cell, int next, int after, float phase)
        => LineShell.PoseAt(Poses, prev, cell, next, after, phase);

    public static (EyeState Eye, float Blush) FaceAt(int cell, int next, float phase)
        => (LineShell.EyeAt(Poses, cell, next, phase), LineShell.BlushAt(Poses, cell, next, phase));

    /// <summary>Squash about the sole, then lift. The sway goes on top in <see cref="Frame"/>,
    /// because a rotation is not part of a <see cref="LinePose"/>.</summary>
    public static LinePose Posed(Channels c) =>
        new(c[(int)Ch.Sx], c[(int)Ch.Sy], c[(int)Ch.Dy], CX, Sole);

    /// <summary>The body's transform under a pose: squash and lift, then the sway about the planted
    /// feet. The feet take only the squash and lift.</summary>
    private readonly struct Frame
    {
        private readonly Vector2 pivot;
        private readonly float deg;

        public Frame(Channels ch)
        {
            this.Q = Posed(ch);
            this.pivot = this.Q.Pt(CX, PivotY);
            this.deg = ch[(int)Ch.Sway];
        }

        public LinePose Q { get; }

        public float Radians => this.deg * MathF.PI / 180f;

        public Vector2 Body(Vector2 cell) => Swing(this.Q.Pt2(cell), this.pivot, this.deg, 0f);

        public Vector2 Ground(Vector2 cell) => this.Q.Pt2(cell);
    }

    public static void Draw(
        LineCanvas c,
        ImDrawListPtr dl,
        Vector2 bottomCentre,
        float displaySize,
        Channels ch,
        Channels trimCh,
        EyeState eye,
        float blush,
        Vector4 body,
        Vector4 accent,
        Vector4 eyeTint,
        Vector4 ink,
        Vector2 outer,
        bool flip = false)
    {
        var f = new Frame(ch);
        var q = f.Q;
        c.Begin(dl, bottomCentre, displaySize, Cell, outer, flip);

        var shadow = Tint(body, Shadow);
        var baseTone = Tint(body, Base);
        var rim = Tint(body, Rim);
        Span<Vector2> buf = stackalloc Vector2[MaxPoints];

        var puff = 1f + ((Math.Clamp(ch[(int)Ch.Spike], 0.6f, 1.8f) - 1f) * 0.6f);
        var lift = Math.Clamp(ch[(int)Ch.Amp], -10f, 10f);
        var trail = (trimCh[(int)Ch.Sway] - ch[(int)Ch.Sway]) * TrailK;
        var fin = ch[(int)Ch.Fin];
        var neck = ch[(int)Ch.Neck];

        for (var side = 0; side < 2; side++)
        {
            Trace(c, f, buf[..Sample(side == 0 ? FootLPath : FootRPath, buf)], ground: true);
            c.Fill(shadow);
            c.Stroke(ink, FootInk);
            Trace(c, f, buf[..Sample(side == 0 ? FootLInner : FootRInner, buf)], ground: true);
            c.Fill(baseTone);
            var toe = ink with { W = ink.W * 0.45f };
            for (var t = 0; t < Toes.Length; t += 2)
            {
                c.MoveTo(f.Ground(A(side == 0 ? Toes[t] : Flip(Toes[t]))));
                c.LineTo(f.Ground(A(side == 0 ? Toes[t + 1] : Flip(Toes[t + 1]))));
                c.Stroke(toe, TickW, closed: false);
            }
        }

        for (var side = -1; side <= 1; side += 2)
        {
            var at = new Vector2(ArtCX + (side * 123f), 246f);
            Trace(c, f, buf[..Oval(buf, at, Vector2.Zero, 14f, 17f, side * 24f)], ground: false);
            c.Fill(baseTone);
            c.Stroke(ink, EarInk);
            Trace(c, f, buf[..Oval(buf, at, new Vector2(side * 4f, 0f), 5f, 8f, side * 24f)], ground: false);
            c.Fill(shadow);
        }

        var pieces = Lobes.Length + Locks.Length;
        Span<float> angles = stackalloc float[pieces];
        for (var i = 0; i < pieces; i++)
        {
            angles[i] = FurAngle(i < Lobes.Length ? Lobes[i].Lag : LockLag, fin, neck, trail);
        }

        for (var i = 0; i < pieces; i++)
        {
            FurPiece(c, f, buf, i, angles[i], puff, lift, light: false, shadow);
            c.Stroke(ink, UnionInk);
        }

        var bodyFan = f.Body(A(256f, 280f));
        Trace(c, f, buf[..Sample(BodyPath, buf)], ground: false);
        c.Fill(bodyFan, shadow);
        c.Stroke(ink, UnionInk);

        var nubR = NubR * (q.Sx + q.Sy) * 0.5f;
        for (var side = -1; side <= 1; side += 2)
        {
            c.Ellipse(f.Body(NubAt(side)), nubR, nubR, Tint(body, NubFill));
        }

        for (var i = 0; i < pieces; i++)
        {
            FurPiece(c, f, buf, i, angles[i], puff, lift, light: false, shadow);
        }

        Trace(c, f, buf[..Sample(BodyPath, buf)], ground: false);
        c.Fill(bodyFan, shadow);

        for (var i = 0; i < pieces; i++)
        {
            FurPiece(c, f, buf, i, angles[i], puff, lift, light: true, baseTone);
        }

        Trace(c, f, buf[..Sample(BodyLightPath, buf)], ground: false);
        c.Fill(f.Body(A(249f, 275f)), baseTone);

        c.MoveTo(f.Body(A(160f, 206f)));
        c.CubicTo(f.Body(A(166f, 184f)), f.Body(A(182f, 166f)), f.Body(A(204f, 156f)));
        c.Stroke(rim with { W = rim.W * 0.75f }, 7f, closed: false);

        var tick = ink with { W = ink.W * 0.35f };
        FurTick(c, f, new(231f, 150f), new(230f, 157f), new(226f, 163f), tick);
        FurTick(c, f, new(281f, 150f), new(282f, 157f), new(286f, 163f), tick);
        FurTick(c, f, new(192f, 174f), new(192f, 180f), new(189f, 185f), tick);
        FurTick(c, f, new(320f, 174f), new(320f, 180f), new(323f, 185f), tick);

        c.Ellipse(f.Body(A(248f, 364f)), 60f * ArtK * q.Sx, 24f * ArtK * q.Sy, rim with { W = rim.W * 0.3f }, 32);

        Trace(c, f, buf[..Sample(HeartPath, buf)], ground: false);
        c.Fill(f.Body(A(256f, 262f)), Tint(body, PlaneV));

        for (var side = -1; side <= 1; side += 2)
        {
            var (from, to) = side < 0 ? NubSweep : (MathF.PI - NubSweep.To, MathF.PI - NubSweep.From);
            c.Arc(f.Body(NubAt(side)), nubR, from + f.Radians, to + f.Radians, ink, InkWidth);
        }

        if (blush > 0f)
        {
            for (var side = -1; side <= 1; side += 2)
            {
                c.Ellipse(
                    f.Body(new Vector2(CX + (side * BlushDx), BlushY)),
                    15f * q.Ex, 9f * q.Ey, LineShell.BlushTint(blush));
            }
        }

        var frame = f;
        DrawEyes(
            c, Rig, eye,
            side => frame.Body(new Vector2(CX + (side * Rig.Dx), EyeY)),
            q.Ex, q.Ey, eyeTint, ink);
    }

    /// <summary>A fur piece's swing about its root, relative to the body: the lagging wave read at
    /// this piece's own delay, set against the sway, plus the spring's trail.</summary>
    private static float FurAngle(float lag, float fin, float neck, float trail)
    {
        var phi = MathF.Tau * lag / SwayPeriod;
        var wave = (fin * MathF.Cos(phi)) - (neck * MathF.Sin(phi));
        return Math.Clamp((-FurSwing * wave) + trail, -MaxFurAngle, MaxFurAngle);
    }

    /// <summary>Traces and fills one fur piece: a crown or shoulder lobe, or a flank lock. With
    /// <paramref name="light"/> it is the concept's smaller lit copy instead.</summary>
    private static void FurPiece(
        LineCanvas c, in Frame f, Span<Vector2> buf, int index, float degrees, float puff, float lift, bool light, Vector4 colour)
    {
        if (index < Lobes.Length)
        {
            var (root, centre, r, _, lit, liftW) = Lobes[index];
            var tip = root + (Rotate(centre - root, degrees) * puff) + new Vector2(0f, lift * liftW);
            var n = Teardrop(buf, root, tip, r * puff);
            if (light)
            {
                Lit(buf[..n], lit);
            }

            Trace(c, f, buf[..n], ground: false);
            c.Fill(colour);
            return;
        }

        var (lockRoot, sideX, lockLit) = Locks[index - Lobes.Length];
        var stretch = 1f + (lift * LockStretch);
        var count = SampleLock(buf, lockRoot, sideX, degrees, puff, stretch);
        var fan = lockRoot + Rotate(new Vector2(LockFan.X * sideX, LockFan.Y * stretch) * puff, degrees);
        if (light)
        {
            Lit(buf[..count], lockLit);
            fan = LitPoint(fan, lockLit);
        }

        Trace(c, f, buf[..count], ground: false);
        c.Fill(f.Body(A(fan)), colour);
    }

    private static void FurTick(LineCanvas c, in Frame f, Vector2 from, Vector2 ctrl, Vector2 to, Vector4 colour)
    {
        c.MoveTo(f.Body(A(from)));
        c.QuadTo(f.Body(A(ctrl)), f.Body(A(to)));
        c.Stroke(colour, TickW, closed: false);
    }

    /// <summary>Concept units to the cell.</summary>
    private static Vector2 A(float x, float y) => new(CX + ((x - ArtCX) * ArtK), Sole - ((ArtGround - y) * ArtK));

    private static Vector2 A(Vector2 p) => A(p.X, p.Y);

    private static Vector2 Flip(Vector2 p) => new((2f * ArtCX) - p.X, p.Y);

    private static Vector2[] Mirror(Vector2[] path)
    {
        var outp = new Vector2[path.Length];
        for (var i = 0; i < path.Length; i++)
        {
            outp[i] = Flip(path[i]);
        }

        return outp;
    }

    private static Vector2 Rotate(Vector2 v, float degrees)
    {
        var a = degrees * MathF.PI / 180f;
        var cos = MathF.Cos(a);
        var sin = MathF.Sin(a);
        return new Vector2((v.X * cos) - (v.Y * sin), (v.X * sin) + (v.Y * cos));
    }

    private static Vector2 LitPoint(Vector2 p, Vector3 lit) => new(lit.X + (lit.Z * p.X), lit.Y + (lit.Z * p.Y));

    private static void Lit(Span<Vector2> pts, Vector3 lit)
    {
        for (var i = 0; i < pts.Length; i++)
        {
            pts[i] = LitPoint(pts[i], lit);
        }
    }

    /// <summary>Traces concept-unit points through the body's transform, or the feet's.</summary>
    private static void Trace(LineCanvas c, in Frame f, ReadOnlySpan<Vector2> art, bool ground)
    {
        for (var i = 0; i < art.Length; i++)
        {
            var cell = A(art[i]);
            var p = ground ? f.Ground(cell) : f.Body(cell);
            if (i == 0)
            {
                c.MoveTo(p);
            }
            else
            {
                c.LineTo(p);
            }
        }
    }

    /// <summary>Samples a start point plus cubics into <paramref name="into"/>; returns the count.</summary>
    private static int Sample(ReadOnlySpan<Vector2> path, Span<Vector2> into)
    {
        into[0] = path[0];
        var n = 1;
        for (var s = 1; s + 2 < path.Length; s += 3)
        {
            var a = path[s - 1];
            Vector2 b = path[s], d = path[s + 1], e = path[s + 2];
            for (var i = 1; i <= CurveSteps; i++)
            {
                var t = i / (float)CurveSteps;
                var u = 1f - t;
                into[n++] = (a * (u * u * u)) + (b * (3f * u * u * t)) + (d * (3f * u * t * t)) + (e * (t * t * t));
            }
        }

        return n;
    }

    /// <summary>A lock, scaled, stretched and swung about its root, sampled in concept units.</summary>
    private static int SampleLock(Span<Vector2> into, Vector2 root, float sideX, float degrees, float puff, float stretch)
    {
        Span<Vector2> ctrl = stackalloc Vector2[LockPath.Length];
        for (var i = 0; i < LockPath.Length; i++)
        {
            var p = new Vector2(LockPath[i].X * sideX, LockPath[i].Y * stretch) * puff;
            ctrl[i] = root + Rotate(p, degrees);
        }

        return Sample(ctrl, into);
    }

    /// <summary>A teardrop: the root, then the far arc of the circle between the two tangent
    /// points seen from the root. A root inside the circle leaves just the circle.</summary>
    private static int Teardrop(Span<Vector2> into, Vector2 root, Vector2 centre, float r)
    {
        var d = centre - root;
        var dist = d.Length();
        var n = 0;
        float from, to;
        if (dist <= r + 0.5f)
        {
            from = 0f;
            to = MathF.Tau;
        }
        else
        {
            into[n++] = root;
            var back = MathF.Atan2(-d.Y, -d.X);
            var beta = MathF.Acos(Math.Clamp(r / dist, -1f, 1f));
            from = back + beta;
            to = back + MathF.Tau - beta;
        }

        for (var i = 0; i <= ArcSteps; i++)
        {
            var a = from + ((to - from) * i / ArcSteps);
            into[n++] = centre + new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r);
        }

        return n;
    }

    /// <summary>An ellipse turned about <paramref name="at"/>, with its centre at
    /// <paramref name="offset"/> from that pivot before the turn.</summary>
    private static int Oval(Span<Vector2> into, Vector2 at, Vector2 offset, float rx, float ry, float degrees)
    {
        for (var i = 0; i < OvalSteps; i++)
        {
            var a = MathF.Tau * i / OvalSteps;
            into[i] = at + Rotate(offset + new Vector2(MathF.Cos(a) * rx, MathF.Sin(a) * ry), degrees);
        }

        return OvalSteps;
    }

    private static Vector2 NubAt(int side) => side < 0 ? A(NubArt) : A(Flip(NubArt));

    private static (float From, float To) SolveNub()
    {
        Span<Vector2> buf = stackalloc Vector2[MaxPoints];
        var bodyPoly = Cells(buf[..Sample(BodyPath, buf)]);
        var lockPoly = Cells(buf[..SampleLock(buf, Locks[0].Root, 1f, 0f, 1f, 1f)]);
        var at = A(NubArt);
        bool Outside(float a)
        {
            var p = at + new Vector2(MathF.Cos(a) * NubR, MathF.Sin(a) * NubR);
            return !LineCanvas.InPoly(p, bodyPoly) && !LineCanvas.InPoly(p, lockPoly);
        }

        const int Steps = 96;
        var from = MathF.PI;
        var to = MathF.PI;
        for (var k = 1; k <= Steps && Outside(MathF.PI - (MathF.PI * k / Steps)); k++)
        {
            from = MathF.PI - (MathF.PI * k / Steps);
        }

        for (var k = 1; k <= Steps && Outside(MathF.PI + (MathF.PI * k / Steps)); k++)
        {
            to = MathF.PI + (MathF.PI * k / Steps);
        }

        return (from, to);
    }

    private static Vector2[] Cells(ReadOnlySpan<Vector2> art)
    {
        var outp = new Vector2[art.Length];
        for (var i = 0; i < art.Length; i++)
        {
            outp[i] = A(art[i]);
        }

        return outp;
    }

    /// <summary>The anchors at rest, in cell units. The ears sit on the upper crown lobes, the hat
    /// on the middle crown lobe, the tail low behind the body above the feet.</summary>
    public static Vector2 Anchor0(string name) => name switch
    {
        "head" => new Vector2(CX, HeadY),
        "face" => new Vector2(CX, EyeY - FaceLift),
        "body" => new Vector2(CX, BodyY),
        "handL" => NubAt(-1),
        "handR" => NubAt(1),
        "mouth" => new Vector2(CX, MouthY),
        "earL" => A(198f, 160f),
        "earR" => A(314f, 160f),
        "tail" => new Vector2(CX + TailDx, TailY),
        _ => new Vector2(CX, BodyY),
    };

    /// <summary>A worn pin under a pose. Every pin takes the body's transform, sway included, and
    /// never a lobe's lag: a hat rides the crown, not the fur trailing on it.</summary>
    public static Vector2 Pin(string name, PinKind kind, Vector2 rest, Channels c)
    {
        var f = new Frame(c);
        return kind == PinKind.Hand ? f.Body(Anchor0(name)) : f.Body(rest);
    }
}
