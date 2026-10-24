namespace AetherOS.PetKit.Rendering.LineArt;

using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;

using static AetherOS.PetKit.Rendering.LineArt.LineShell;

/// <summary>
/// The Blaze, drawn: Fire's third form, a round lion cub sitting face-on inside a mane of ten
/// hooked flame tongues, with two small drawn ears and round front paws. Its idle is a flare
/// travelling round the mane, left side up, over the crest and down the right, every 2.4 s.
///
/// <para>The geometry is the approved concept's (<c>attachments/lumi-third-forms/blaze.svg</c>
/// in the vault), kept in that file's own 512-unit sketch space so the two can be diffed, and
/// mapped into the cell by <see cref="U(Vector2)"/>. The mane is a union (every outline first,
/// then every fill), and each tongue fills as a strip between its two edges because a fan would
/// bridge the hook's notch.</para>
///
/// <para>Channels: Sx/Sy/Dy the body; <see cref="Ch.Sink"/> and <see cref="Ch.Lean"/> move the
/// head against the body; <see cref="Ch.Phase"/> is the travelling flare and <see cref="Ch.Amp"/>
/// its size; <see cref="Ch.Spike"/> is the mane's length; <see cref="Ch.Glow"/> is the heat of
/// the flame cores. The mane is drawn from the trim pose, so it trails the head.</para>
/// </summary>
public static class BlazeLineArt
{
    public const float Cell = 384f;

    public const float CX = 192f;

    private const float Sole = 309f;

    /// <summary>Sketch units to cell units.</summary>
    private const float S = 0.75f;

    private const float SketchCx = 256f;

    private const float SketchGround = 440f;

    /// <summary>The flare's peak, a little over the concept's SMIL scale (1.04 by 1.15) so it reads at pet size.</summary>
    private const float FlareWide = 0.05f;

    private const float FlareLong = 0.20f;

    /// <summary>One idle loop per 2.4 s, as a beat rate. Every key carries it so the free beat
    /// and the idle table run the wave at the same speed.</summary>
    private const float WaveRate = 1f / 2.4f;

    /// <summary>How much of a length change the tongues also take in width.</summary>
    private const float SpikeWidth = 0.3f;

    /// <summary>The mane's ink before a tongue's own scale thins it, as the concept's stroke does.</summary>
    private const float ManeInk = 16f;

    private const float EarInk = 7f;

    private const float PawInk = 9f;

    private const float DimDepth = 0.10f;

    /// <summary>One flame tongue as the concept places it: base centre, turn, outer scale (a
    /// negative x mirrors the hook), size against the small crest flame, and whether it carries
    /// a light core.</summary>
    private readonly record struct Tongue(float X, float Y, float Deg, float Sx, float Sy, float Size, bool Core);

    /// <summary>In wave order: up the left side, over the crest, down the right.</summary>
    private static readonly Tongue[] Mane =
    [
        new(148f, 258f, -82f, 0.78f, 0.78f, 1.285f, true),
        new(152f, 212f, -64f, 0.84f, 0.84f, 1.42f, true),
        new(170f, 176f, -44f, 0.84f, 0.84f, 1f, true),
        new(200f, 154f, -22f, 0.8f, 0.62f, 1f, false),
        new(232f, 146f, -4f, -0.7f, 0.5f, 1f, false),
        new(280f, 146f, 4f, 0.7f, 0.5f, 1f, false),
        new(312f, 154f, 22f, -0.8f, 0.62f, 1f, false),
        new(342f, 176f, 44f, -0.84f, 0.84f, 1f, true),
        new(360f, 212f, 64f, -0.84f, 0.84f, 1.42f, true),
        new(364f, 258f, 82f, -0.78f, 0.78f, 1.285f, true),
    ];

    /// <summary>The crest flame's outline in its own units, base on y 0: the outer edge as one
    /// cubic to the tip, the inner edge as two, through the notch under the hook.</summary>
    private static readonly Vector2[] TongueOuter = [new(-28f, 0f), new(-35f, -24f), new(-12f, -49f), new(17f, -53f)];

    private static readonly Vector2[] TongueInner =
    [
        new(28f, 0f), new(31f, -13f), new(23f, -26f), new(12f, -32f), new(10f, -38f), new(9f, -44f), new(17f, -53f),
    ];

    private static readonly Vector2[] CoreOuter = [new(-12f, -16f), new(-16f, -27f), new(-6f, -37f), new(5f, -42f)];

    private static readonly Vector2[] CoreInner =
    [
        new(11f, -16f), new(14f, -20f), new(11f, -27f), new(5f, -30f), new(2f, -34f), new(2f, -37f), new(5f, -42f),
    ];

    private static readonly Vector2[] CoreFoot = [new(11f, -16f), new(6f, -10f), new(-8f, -10f), new(-12f, -16f)];

    private const float CoreScale = 0.75f;

    private const float CoreLift = -6f;

    private static readonly Vector2 ManeC = new(256f, 242f);

    private const float ManeRx = 120f;

    private const float ManeRy = 106f;

    private static readonly Vector2 FaceC = new(256f, 240f);

    private const float FaceRx = 106f;

    private const float FaceRy = 93f;

    private static readonly Vector2 FaceLitC = new(249f, 233f);

    private const float FaceLitRx = 99f;

    private const float FaceLitRy = 86f;

    private static readonly Vector2[] FaceGloss = [new(164f, 252f), new(162f, 232f), new(166f, 212f), new(176f, 198f)];

    /// <summary>The sitting body: a dome, as four cubics from the top centre clockwise.</summary>
    private static readonly Vector2[] Torso =
    [
        new(256f, 274f),
        new(322f, 274f), new(372f, 322f), new(380f, 384f),
        new(386f, 426f), new(350f, 438f), new(256f, 438f),
        new(162f, 438f), new(126f, 426f), new(132f, 384f),
        new(140f, 322f), new(190f, 274f), new(256f, 274f),
    ];

    private static readonly Vector2[] TorsoLit =
    [
        new(248f, 272f),
        new(309f, 272f), new(356f, 317f), new(363f, 374f),
        new(369f, 413f), new(335f, 425f), new(248f, 425f),
        new(161f, 425f), new(127f, 413f), new(133f, 374f),
        new(140f, 317f), new(187f, 272f), new(248f, 272f),
    ];

    private static readonly Vector2 BellyC = new(250f, 382f);

    private const float BellyRx = 64f;

    private const float BellyRy = 38f;

    private static readonly Vector2[] TorsoGloss = [new(150f, 352f), new(140f, 378f), new(142f, 404f), new(156f, 422f)];

    private static readonly Vector2 EarC = new(163f, 179f);

    private const float EarR = 21f;

    private const float EarInnerR = 10f;

    private const float EarInnerIn = 3f;

    private static readonly Vector2 PawC = new(208f, 410f);

    private const float PawR = 20f;

    /// <summary>The hand roots, on the body's flank below the mane.</summary>
    private static readonly Vector2 NubC = new(142f, 349f);

    private const float NubR = 16f;

    private static readonly float HeadCY = U(FaceC).Y;

    private static readonly float NubX = U(NubC).X;

    private static readonly float NubY = U(NubC).Y;

    private const float EyeY = 155f;

    private const float MouthY = 196f;

    private const float BlushDx = 55f;

    private const float BlushY = 184f;

    /// <summary>How far above the eyes the <c>face</c> anchor sits: glasses hang from it.</summary>
    private const float FaceLift = 42f;

    private static readonly EyeRig Rig = new(
        Dx: 29f, Y: EyeY, Rx: 25.3f, Ry: 31.7f,
        PupilRx: 17.5f, PupilRy: 23f, RingW: 8.5f, PupilOut: 3.7f,
        BigDx: 7.9f, BigDy: 12.9f, BigR: 6.8f,
        SmallDx: 6.4f, SmallDy: 10.6f, SmallR: 3.4f,
        ShutBow: 15.6f, LashW: 9.5f);

    public static float InkWidth { get; set; } = 12f;

    /// <summary>Soft fur over a round cub: a little give, and a mane that arrives late.</summary>
    public static readonly Material Stuff = new(Springiness: 0.25f, TrimLag: 0.55f);

    private const int EdgeSteps = 16;

    private const int TorsoSteps = 12;

    private static readonly Vector2[] OuterBuf = new Vector2[EdgeSteps + 1];

    private static readonly Vector2[] InnerBuf = new Vector2[EdgeSteps + 1];

    private static readonly Vector2[] TorsoBuf = new Vector2[TorsoSteps * 4];

    private static readonly Vector2[] TorsoLitBuf = new Vector2[TorsoSteps * 4];

    private static Key K(
        float sx, float sy, float dy, float sink, float lean, float spike, float glow, float amp, float phase,
        EyeState eye, bool blush = false)
    {
        var c = Neutral();
        c[(int)Ch.Sx] = sx;
        c[(int)Ch.Sy] = sy;
        c[(int)Ch.Dy] = dy;
        c[(int)Ch.Sink] = sink;
        c[(int)Ch.Lean] = lean;
        c[(int)Ch.Spike] = spike;
        c[(int)Ch.Glow] = glow;
        c[(int)Ch.Amp] = amp;
        c[(int)Ch.Phase] = phase;
        c[(int)Ch.Spin] = WaveRate;
        return new Key(c, eye, blush);
    }

    // sx, sy, dy, sink, lean, spike, glow, amp, phase, eye, blush
    private static readonly Key[] Poses =
    [
        // idle 0-11, 5 fps, loop: one slow breath while the flare goes once round the mane
        K(1.000f, 1.000f, 0.0f, 0.0f, 0f, 1f, 1f, 1f, 0f / 12f, Open),
        K(0.997f, 1.004f, -0.8f, 0.1f, 0f, 1f, 1f, 1f, 1f / 12f, Open),
        K(0.995f, 1.007f, -1.3f, 0.3f, 0f, 1f, 1f, 1f, 2f / 12f, Open),
        K(0.994f, 1.008f, -1.5f, 0.6f, 0f, 1f, 1f, 1f, 3f / 12f, Open),
        K(0.995f, 1.007f, -1.3f, 0.9f, 0f, 1f, 1f, 1f, 4f / 12f, Open),
        K(0.997f, 1.004f, -0.8f, 1.1f, 0f, 1f, 1f, 1f, 5f / 12f, Open),
        K(1.000f, 1.000f, 0.0f, 1.2f, 0f, 1f, 1f, 1f, 6f / 12f, Open),
        K(1.003f, 0.996f, 0.8f, 1.1f, 0f, 1f, 1f, 1f, 7f / 12f, Open),
        K(1.005f, 0.993f, 1.3f, 0.9f, 0f, 1f, 1f, 1f, 8f / 12f, Open),
        K(1.006f, 0.992f, 1.5f, 0.6f, 0f, 1f, 1f, 1f, 9f / 12f, Open),
        K(1.005f, 0.993f, 1.3f, 0.3f, 0f, 1f, 1f, 1f, 10f / 12f, Open),
        K(1.003f, 0.996f, 0.8f, 0.1f, 0f, 1f, 1f, 1f, 11f / 12f, Open),

        // blink 12-14
        K(1f, 1f, 0f, 0f, 0f, 1f, 1f, 1f, 0f, Open),
        K(1f, 1f, 0f, 0f, 0f, 1f, 1f, 1f, 0f, Shut),
        K(1f, 1f, 0f, 0f, 0f, 1f, 1f, 1f, 0f, HalfShut),

        // boop 15-20, 12 fps: every tongue flares at once over a small squash
        K(0.970f, 1.030f, -1.0f, -1.0f, 0.0f, 1.08f, 1.20f, 1f, 0f, Wide),
        K(1.090f, 0.910f, 4.0f, 4.0f, -4.0f, 1.30f, 1.60f, 1f, 0f, Wide),
        K(1.110f, 0.890f, 5.0f, 5.5f, -6.0f, 1.34f, 1.70f, 1f, 0f, Squint),
        K(0.940f, 1.070f, -4.0f, -3.0f, 5.0f, 1.14f, 1.35f, 1f, 0f, Wide),
        K(1.030f, 0.980f, 1.0f, 1.0f, -2.0f, 1.04f, 1.10f, 1f, 0f, Open),
        K(1.000f, 1.000f, 0.0f, 0.0f, 0.0f, 1.00f, 1.00f, 1f, 0f, Happy, true),

        // nap 21-26, 6 fps, loop: the mane burns low like embers and the cores go dim
        K(1.030f, 0.970f, 3.0f, 4.5f, 0.0f, 0.64f, 0.46f, 0.4f, 0f, Shut, true),
        K(1.040f, 0.960f, 3.6f, 5.0f, 0.4f, 0.62f, 0.40f, 0.4f, 0f, Shut, true),
        K(1.045f, 0.955f, 4.0f, 5.4f, 0.6f, 0.60f, 0.36f, 0.4f, 0f, Shut, true),
        K(1.040f, 0.960f, 3.8f, 5.2f, 0.3f, 0.61f, 0.40f, 0.4f, 0f, Shut, true),
        K(1.035f, 0.965f, 3.4f, 4.8f, 0.0f, 0.63f, 0.44f, 0.4f, 0f, Shut, true),
        K(1.030f, 0.970f, 3.1f, 4.5f, -0.2f, 0.64f, 0.46f, 0.4f, 0f, Shut, true),

        // hop 27-36, 12 fps: the head lags the body and the mane trails the head
        K(1.060f, 0.940f, 3f, 3f, 0f, 0.96f, 1.10f, 1f, 0f, Open),
        K(1.120f, 0.880f, 6f, 6f, 0f, 0.92f, 1.20f, 1f, 0f, Open),
        K(0.940f, 1.090f, -8f, -5f, 0f, 1.10f, 1.30f, 1f, 0f, Wide),
        K(0.920f, 1.120f, -26f, -7f, 0f, 1.18f, 1.30f, 1f, 0f, Wide),
        K(0.940f, 1.080f, -34f, -6f, 0f, 1.14f, 1.20f, 1f, 0f, Open),
        K(0.960f, 1.050f, -26f, -4f, 0f, 1.08f, 1.10f, 1f, 0f, Open),
        K(0.980f, 1.020f, -10f, -2f, 0f, 1.04f, 1.10f, 1f, 0f, Wide),
        K(1.140f, 0.870f, 6f, 7f, 0f, 1.20f, 1.40f, 1f, 0f, Squint),
        K(0.970f, 1.050f, -4f, -3f, 0f, 1.02f, 1.10f, 1f, 0f, Open),
        K(1.000f, 1.000f, 0f, 0f, 0f, 1.00f, 1.00f, 1f, 0f, Open),

        // 37-41: the rest-registered eye rungs
        K(1f, 1f, 0f, 0f, 0f, 1f, 1f, 1f, 0f, ThreeQ),
        K(1f, 1f, 0f, 0f, 0f, 1f, 1f, 1f, 0f, HalfShut),
        K(1f, 1f, 0f, 0f, 0f, 1f, 1f, 1f, 0f, Quarter),
        K(1f, 1f, 0f, 0f, 0f, 1f, 1f, 1f, 0f, Drowsy),
        K(1f, 1f, 0f, 0f, 0f, 1f, 1f, 1f, 0f, Heavy),
    ];

    public static Channels WithAmbient(Channels target, int[] frames, float beat, out bool clipDrives, out float driven)
        => LineShell.WithAmbient(target, Poses, frames, beat, out clipDrives, out driven);

    public static Channels PoseAt(int prev, int cell, int next, int after, float phase)
        => LineShell.PoseAt(Poses, prev, cell, next, after, phase);

    public static (EyeState Eye, float Blush) FaceAt(int cell, int next, float phase)
        => (LineShell.EyeAt(Poses, cell, next, phase), LineShell.BlushAt(Poses, cell, next, phase));

    /// <summary>The body's transform: squash about the sole, then lift.</summary>
    public static LinePose Posed(Channels c) =>
        new(c[(int)Ch.Sx], c[(int)Ch.Sy], c[(int)Ch.Dy], CX, Sole);

    /// <summary>The head's transform: carried by the body, sunk and lagged by its own two
    /// channels, and taking half the squash so the face stays readable.</summary>
    private readonly record struct HeadXf(Vector2 At, float Ex, float Ey)
    {
        public Vector2 P(Vector2 cell) =>
            new(this.At.X + ((cell.X - CX) * this.Ex), this.At.Y + ((cell.Y - HeadCY) * this.Ey));
    }

    private static HeadXf Head(LinePose q, Channels c) =>
        new(new Vector2(q.X(CX) + c[(int)Ch.Lean], q.Y(HeadCY) + c[(int)Ch.Sink]), q.Ex, q.Ey);

    /// <summary>Sketch space to cell space.</summary>
    private static Vector2 U(Vector2 p) => new(CX + ((p.X - SketchCx) * S), Sole + ((p.Y - SketchGround) * S));

    private static Vector2 U(float x, float y) => U(new Vector2(x, y));

    public static Vector2 Anchor0(string name) => name switch
    {
        "head" => new Vector2(CX, HeadCY - (FaceRy * S)),
        "face" => new Vector2(CX, EyeY - FaceLift),
        "body" => new Vector2(CX, U(BellyC).Y - 12f),
        "handL" => new Vector2(NubX, NubY),
        "handR" => new Vector2((2f * CX) - NubX, NubY),
        "mouth" => new Vector2(CX, MouthY),
        "earL" => U(EarC),
        "earR" => U((2f * SketchCx) - EarC.X, EarC.Y),
        "tail" => U(196f, 388f),
        _ => new Vector2(CX, U(BellyC).Y),
    };

    public static Vector2 Pin(string name, PinKind kind, Vector2 rest, Channels c)
    {
        var q = Posed(c);
        if (kind == PinKind.Hand)
        {
            var a = Anchor0(name);
            return q.Pt(a.X, a.Y);
        }

        if (kind is PinKind.Face or PinKind.Head)
        {
            return Head(q, c).P(rest);
        }

        return q.Pt(rest.X, rest.Y);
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
        var q = Posed(ch);
        var head = Head(q, ch);
        var mane = Head(Posed(trimCh), trimCh);
        c.Begin(dl, bottomCentre, displaySize, Cell, outer, flip);

        var glow = MathF.Max(0f, ch[(int)Ch.Glow]);
        var maneTone = Tint(body, Shadow - (DimDepth * Math.Clamp(1f - glow, 0f, 1f)));
        var coreTone = CoreTone(maneTone, accent, glow);
        var shade = Tint(body, Shadow);
        var fill = Tint(body, Base);
        var rim = Tint(body, Rim);

        var spike = MathF.Max(0.3f, trimCh[(int)Ch.Spike]);
        var amp = MathF.Max(0f, ch[(int)Ch.Amp]);
        var phase = ch[(int)Ch.Phase];

        var maneAt = mane.P(U(ManeC));
        var maneRx = ManeRx * S * mane.Ex;
        var maneRy = ManeRy * S * mane.Ey;

        c.EllipseStroke(maneAt, maneRx, maneRy, ink, ManeInk * 0.85f, 48);
        for (var i = 0; i < Mane.Length; i++)
        {
            TongueEdges(Mane[i], Flare(phase, i) * amp, spike, mane, core: false);
            c.BandEdges(OuterBuf, InnerBuf);
            c.Stroke(ink, ManeInk * MathF.Sqrt(MathF.Abs(Mane[i].Sx * Mane[i].Sy)));
        }

        c.Ellipse(maneAt, maneRx, maneRy, maneTone, 48);
        for (var i = 0; i < Mane.Length; i++)
        {
            TongueEdges(Mane[i], Flare(phase, i) * amp, spike, mane, core: false);
            c.BandEdges(OuterBuf, InnerBuf);
            c.FillBand(maneTone);
        }

        for (var i = 0; i < Mane.Length; i++)
        {
            if (!Mane[i].Core)
            {
                continue;
            }

            var f = Flare(phase, i) * amp;
            TongueEdges(Mane[i], f, spike, mane, core: true);
            c.BandEdges(OuterBuf, InnerBuf);
            c.FillBand(coreTone);

            c.MoveTo(TonguePt(Mane[i], CorePt(CoreFoot[0]), f, spike, mane));
            c.CubicTo(
                TonguePt(Mane[i], CorePt(CoreFoot[1]), f, spike, mane),
                TonguePt(Mane[i], CorePt(CoreFoot[2]), f, spike, mane),
                TonguePt(Mane[i], CorePt(CoreFoot[3]), f, spike, mane));
            c.Fill(coreTone);
        }

        for (var side = -1; side <= 1; side += 2)
        {
            var at = head.P(U(SketchCx + (side * (SketchCx - EarC.X)), EarC.Y));
            var r = EarR * S * head.Ex;
            c.Ellipse(at, r, r, fill);
            c.EllipseStroke(at, r, r, ink, EarInk);
            var inner = head.P(U(SketchCx + (side * (SketchCx - EarC.X - EarInnerIn)), EarC.Y + EarInnerIn));
            c.Ellipse(inner, EarInnerR * S * head.Ex, EarInnerR * S * head.Ex, shade);
        }

        DrawNubs(c, q, CX, NubX, NubY, NubR, InkWidth, body, ink, fill: true);

        Sample(Torso, q, TorsoBuf);
        Sample(TorsoLit, q, TorsoLitBuf);
        Path(c, TorsoBuf);
        var torsoClip = c.Capture();
        c.Fill(shade);
        Path(c, TorsoLitBuf);
        c.FillInPoly(torsoClip, fill);
        c.Ellipse(q.Pt2(U(BellyC)), BellyRx * S * q.Sx, BellyRy * S * q.Sy, rim with { W = 0.35f });
        Gloss(c, TorsoGloss, q.Pt2, rim with { W = 0.8f }, 9f * S);
        Path(c, TorsoBuf);
        c.Stroke(ink, InkWidth);

        var faceAt = head.P(U(FaceC));
        var faceRx = FaceRx * S * head.Ex;
        var faceRy = FaceRy * S * head.Ey;
        c.Ellipse(faceAt, faceRx, faceRy, shade, 48);
        c.EllipseIn(head.P(U(FaceLitC)), FaceLitRx * S * head.Ex, FaceLitRy * S * head.Ey, faceAt, faceRx, faceRy, fill, 48);
        Gloss(c, FaceGloss, head.P, rim with { W = 0.9f }, 8f * S);
        c.EllipseStroke(faceAt, faceRx, faceRy, ink, InkWidth, 48);

        for (var side = -1; side <= 1; side += 2)
        {
            var at = q.Pt2(U(SketchCx + (side * (SketchCx - PawC.X)), PawC.Y));
            var r = PawR * S * (q.Sx + q.Sy) * 0.5f;
            c.Ellipse(at, r, r, fill);
            c.EllipseStroke(at, r, r, ink, PawInk);
        }

        if (blush > 0f)
        {
            for (var side = -1; side <= 1; side += 2)
            {
                c.Ellipse(
                    head.P(new Vector2(CX + (side * BlushDx), BlushY)),
                    13f * head.Ex, 8f * head.Ey, LineShell.BlushTint(blush));
            }
        }

        DrawEyes(
            c, Rig, eye,
            side => head.P(new Vector2(CX + (side * Rig.Dx), EyeY)),
            head.Ex, head.Ey, eyeTint, ink);

        DrawNubs(c, q, CX, NubX, NubY, NubR, InkWidth, body, ink, fill: false, insideBody: p => LineCanvas.InPoly(p, TorsoBuf));
    }

    /// <summary>How far one tongue is into its flare, 0 to 1: an eased bump that starts a tenth
    /// of a cycle after the tongue before it.</summary>
    private static float Flare(float phase, int i)
    {
        var u = phase - ((float)i / Mane.Length);
        u -= MathF.Floor(u);
        var tri = 1f - MathF.Abs((2f * u) - 1f);
        return tri * tri * (3f - (2f * tri));
    }

    private static Vector4 CoreTone(Vector4 maneTone, Vector4 accent, float glow)
    {
        var hot = Tint(accent, AccRim);
        if (glow <= 1f)
        {
            return Mix(maneTone, hot, glow);
        }

        return Mix(hot, Spark, MathF.Min(0.6f, (glow - 1f) * 0.8f));
    }

    private static Vector2 CorePt(Vector2 p) => new(p.X * CoreScale, (p.Y * CoreScale) + CoreLift);

    /// <summary>One point of a tongue, from its own units to the cell: flare and length about
    /// its base, then the concept's scale, turn and seat, then the head.</summary>
    private static Vector2 TonguePt(in Tongue t, Vector2 local, float flare, float spike, HeadXf h)
    {
        var x = local.X * t.Size * t.Sx * (1f + (FlareWide * flare)) * (1f + ((spike - 1f) * SpikeWidth));
        var y = local.Y * t.Size * t.Sy * (1f + (FlareLong * flare)) * spike;
        var a = t.Deg * MathF.PI / 180f;
        var cos = MathF.Cos(a);
        var sin = MathF.Sin(a);
        return h.P(U(t.X + (x * cos) - (y * sin), t.Y + (x * sin) + (y * cos)));
    }

    /// <summary>Fills the edge buffers for one tongue or its core, paired base to tip so each
    /// rung of the strip crosses the flame rather than the notch.</summary>
    private static void TongueEdges(in Tongue t, float flare, float spike, HeadXf h, bool core)
    {
        var outerEdge = core ? CoreOuter : TongueOuter;
        var innerEdge = core ? CoreInner : TongueInner;
        for (var i = 0; i <= EdgeSteps; i++)
        {
            var s = (float)i / EdgeSteps;
            var o = Bez(outerEdge, 0, s);
            var n = s < 0.5f ? Bez(innerEdge, 0, s * 2f) : Bez(innerEdge, 3, (s * 2f) - 1f);
            if (core)
            {
                o = CorePt(o);
                n = CorePt(n);
            }

            OuterBuf[i] = TonguePt(t, o, flare, spike, h);
            InnerBuf[i] = TonguePt(t, n, flare, spike, h);
        }
    }

    private static Vector2 Bez(Vector2[] p, int at, float t)
    {
        var u = 1f - t;
        return (p[at] * (u * u * u)) + (p[at + 1] * (3f * u * u * t)) + (p[at + 2] * (3f * u * t * t)) + (p[at + 3] * (t * t * t));
    }

    /// <summary>A closed run of four cubics in sketch space, sampled and posed into the cell.</summary>
    private static void Sample(Vector2[] path, LinePose q, Vector2[] into)
    {
        var k = 0;
        for (var seg = 0; seg < 4; seg++)
        {
            for (var i = 0; i < TorsoSteps; i++)
            {
                into[k] = q.Pt2(U(Bez(path, seg * 3, (float)i / TorsoSteps)));
                k++;
            }
        }
    }

    private static void Path(LineCanvas c, Vector2[] pts)
    {
        c.MoveTo(pts[0]);
        for (var i = 1; i < pts.Length; i++)
        {
            c.LineTo(pts[i]);
        }
    }

    private static void Gloss(LineCanvas c, Vector2[] p, Func<Vector2, Vector2> place, Vector4 colour, float width)
    {
        c.MoveTo(place(U(p[0])));
        c.CubicTo(place(U(p[1])), place(U(p[2])), place(U(p[3])));
        c.Stroke(colour, width, closed: false);
    }

    private static Vector4 Mix(Vector4 a, Vector4 b, float t)
    {
        var u = Math.Clamp(t, 0f, 1f);
        return new Vector4(
            a.X + ((b.X - a.X) * u),
            a.Y + ((b.Y - a.Y) * u),
            a.Z + ((b.Z - a.Z) * u),
            a.W);
    }
}
