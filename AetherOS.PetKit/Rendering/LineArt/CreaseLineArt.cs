namespace AetherOS.PetKit.Rendering.LineArt;

using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;

using static AetherOS.PetKit.Rendering.LineArt.LineShell;

/// <summary>
/// The Crease, drawn: Wind's origami paper bird, hovering face-on. A kite body with its top edge
/// folded down as a pale flap between two raised paper corners (the ear seats), two creased wings
/// raised in a V behind it, and a folded facet low right. Straight edges and flat facet tones
/// everywhere but the face.
///
/// <para>The ambient beat (<see cref="Ch.Theta"/>, run at <see cref="Rate"/>) folds the wings down
/// and back up, swapping their two paper tones as they turn, and sways the whole bird about its
/// middle; <see cref="Ch.Amp"/> is how much of that cycle a clip lets through and
/// <see cref="Ch.Fin"/> is a held fold on top of it. The sway is applied to finished points, so no
/// stroke width is derived through the rotation.</para>
/// </summary>
public static class CreaseLineArt
{
    public const float Cell = 384f;

    public const float CX = 192f;

    /// <summary>Where the bird scales and sways about: the middle of the kite.</summary>
    private const float PivotY = 156f;

    private const float TopY = 41f;
    private const float CornerDx = 36f;
    private const float CornerY = 28.5f;
    private const float FlapHalf = 21f;
    private const float SlopeDx = 39f;
    private const float SlopeY = 53f;
    private const float CrownDx = 33.6f;
    private const float FlapTip = 81f;
    private const float RootDx = 101f;
    private const float RootY = 195f;

    /// <summary>The bottom point. The ground line is 309, and nothing in the pose table may bring
    /// this within reach of it: the bird hovers.</summary>
    private const float PointY = 286f;

    /// <summary>The body, walked from the left wing root: up the flank, over the left corner, along
    /// the folded top edge, over the right corner, down to the right root and the bottom point.</summary>
    private static readonly Vector2[] Kite =
    [
        new(-RootDx, RootY),
        new(-SlopeDx, SlopeY),
        new(-CornerDx, CornerY),
        new(-FlapHalf, TopY),
        new(FlapHalf, TopY),
        new(CornerDx, CornerY),
        new(SlopeDx, SlopeY),
        new(RootDx, RootY),
        new(0f, PointY),
    ];

    /// <summary>The left wing, as offsets from the centre line: tip, root on the kite's corner, the
    /// buried inner root, the lower outer corner, and where the crease meets the lower edge.</summary>
    private static readonly Vector2 WingTip = new(-172.5f, 75.4f);

    private static readonly Vector2 WingRoot = new(-RootDx, RootY);
    private static readonly Vector2 WingInner = new(-57.7f, 213.2f);
    private static readonly Vector2 WingHeel = new(-168f, 175.1f);
    private static readonly Vector2 WingCrease = new(-135.5f, 186.3f);

    /// <summary>How flat a fully folded wing lies, as its height over its raised height.</summary>
    private const float FoldFlat = 0.3f;

    private const float SwayDeg = 2.5f;

    /// <summary>How far the body rises while the wings are down.</summary>
    private const float LiftPx = 3f;

    /// <summary>The beat's rate: one fold every three seconds. Kept above the 0.30 floor the
    /// spline puts on scaling channels.</summary>
    private const float Rate = 1f / 3f;

    private const float NapRate = 0.30f;

    private const float SwingPerUnit = 0.42f;

    private const float NubDx = 68f;
    private const float NubY = 237f;
    private const float NubR = 17f;

    private const float EyeY = 143f;
    private const float MouthY = 186f;
    private const float BlushDx = 63f;
    private const float BlushY = 170f;
    private const float FaceLift = 37f;

    /// <summary>The unfolded paper, between the body's base and its rim.</summary>
    private const float Light = 220f / 255f;

    private const float ToneSwap = 0.65f;
    private const float WingInk = 9f;
    private const float FlapInk = 7f;
    private const float CreaseInk = 4f;

    private static readonly EyeRig Rig = new(
        Dx: 28f, Y: EyeY, Rx: 26.4f, Ry: 31.8f,
        PupilRx: 16.8f, PupilRy: 21.1f, RingW: 8.5f, PupilOut: 3.1f,
        BigDx: 7.9f, BigDy: 11.6f, BigR: 6.4f,
        SmallDx: 6.4f, SmallDy: 9.5f, SmallR: 3.1f,
        ShutBow: 15.6f, LashW: 9.5f);

    /// <summary>Paper: light, a little give, nothing that wobbles.</summary>
    public static readonly Material Stuff = new(Springiness: 0.22f, TrimLag: 0.35f);

    public static float InkWidth { get; set; } = 12f;

    private static Key K(float sx, float sy, float dy, float fin, float amp, float sway, EyeState eye, bool blush = false, float rate = Rate)
    {
        var c = Neutral();
        c[(int)Ch.Sx] = sx;
        c[(int)Ch.Sy] = sy;
        c[(int)Ch.Dy] = dy;
        c[(int)Ch.Fin] = fin;
        c[(int)Ch.Amp] = amp;
        c[(int)Ch.Sway] = sway;
        c[(int)Ch.Spin] = rate;
        return new Key(c, eye, blush);
    }

    private static readonly Key[] Poses =
    [
        // idle 0-7: the fold and the sway come off the beat; the cells only breathe the hover.
        K(1.000f, 1.000f, 0.0f, 0f, 1f, 0f, Open),
        K(1.000f, 1.000f, -0.6f, 0f, 1f, 0f, Open),
        K(1.000f, 1.000f, -1.2f, 0f, 1f, 0f, Open),
        K(1.000f, 1.000f, -1.5f, 0f, 1f, 0f, Open),
        K(1.000f, 1.000f, -1.2f, 0f, 1f, 0f, Open),
        K(1.000f, 1.000f, -0.6f, 0f, 1f, 0f, Open),
        K(1.000f, 1.000f, 0.0f, 0f, 1f, 0f, Open),
        K(1.000f, 1.000f, 0.3f, 0f, 1f, 0f, Open),

        // blink 8-10
        K(1.000f, 1.000f, 0f, 0f, 1f, 0f, Open),
        K(1.000f, 1.000f, 0f, 0f, 1f, 0f, Shut),
        K(1.000f, 1.000f, 0f, 0f, 1f, 0f, HalfShut),

        // boop 11-16: the wings snap flat and flutter back up.
        K(1.030f, 0.970f, 2.0f, 1.00f, 0f, -1.0f, Wide),
        K(1.050f, 0.950f, 4.0f, 1.00f, 0f, -3.5f, Squint),
        K(0.975f, 1.030f, -3.0f, 0.05f, 0f, 2.5f, Wide),
        K(1.010f, 0.990f, -1.0f, 0.75f, 0f, -1.5f, Wide),
        K(0.995f, 1.005f, 0.0f, 0.10f, 0f, 0.8f, Open),
        K(1.000f, 1.000f, 0.0f, 0.30f, 0.5f, 0f, Happy, true),

        // nap 17-22: wings folded most of the way down, barely stirring, the sway slowed.
        K(1.010f, 0.990f, 4.0f, 0.70f, 0.3f, 0f, Shut, true, NapRate),
        K(1.012f, 0.988f, 5.0f, 0.70f, 0.3f, 0f, Shut, true, NapRate),
        K(1.014f, 0.986f, 5.5f, 0.70f, 0.3f, 0f, Shut, true, NapRate),
        K(1.012f, 0.988f, 5.2f, 0.70f, 0.3f, 0f, Shut, true, NapRate),
        K(1.010f, 0.990f, 4.6f, 0.70f, 0.3f, 0f, Shut, true, NapRate),
        K(1.008f, 0.992f, 4.0f, 0.70f, 0.3f, 0f, Shut, true, NapRate),

        // hop 23-32: a beat down on the crouch, up on the rise, one more beat at the top.
        K(1.020f, 0.980f, 2.0f, 0.30f, 0f, 0f, Open),
        K(1.045f, 0.950f, 6.0f, 0.95f, 0f, 0f, Squint),
        K(0.970f, 1.040f, -12.0f, 0.00f, 0f, 0f, Wide),
        K(0.975f, 1.030f, -30.0f, 0.80f, 0f, 0f, Wide),
        K(0.990f, 1.010f, -40.0f, 0.00f, 0f, 0f, Open),
        K(0.990f, 1.010f, -32.0f, 0.50f, 0f, 0f, Open),
        K(0.985f, 1.015f, -14.0f, 0.05f, 0f, 0f, Wide),
        K(1.035f, 0.960f, 5.0f, 0.90f, 0f, 0f, Squint),
        K(1.005f, 0.995f, 1.0f, 0.30f, 0.3f, 0f, Open),
        K(1.000f, 1.000f, 0.0f, 0.00f, 1f, 0f, Open),

        // 33-37: the five rest-registered eye cells.
        K(1.000f, 1.000f, 0f, 0f, 1f, 0f, ThreeQ),
        K(1.000f, 1.000f, 0f, 0f, 1f, 0f, HalfShut),
        K(1.000f, 1.000f, 0f, 0f, 1f, 0f, Quarter),
        K(1.000f, 1.000f, 0f, 0f, 1f, 0f, Drowsy),
        K(1.000f, 1.000f, 0f, 0f, 1f, 0f, Heavy),
    ];

    /// <summary>Lets the beat keep folding the wings through any clip that does not act it.</summary>
    public static Channels WithAmbient(Channels target, int[] frames, float beat, out bool clipDrives, out float driven)
        => LineShell.WithAmbient(target, Poses, frames, beat, out clipDrives, out driven);

    public static Channels PoseAt(int prev, int cell, int next, int after, float phase)
        => LineShell.PoseAt(Poses, prev, cell, next, after, phase);

    public static (EyeState Eye, float Blush) FaceAt(int cell, int next, float phase)
        => (LineShell.EyeAt(Poses, cell, next, phase), LineShell.BlushAt(Poses, cell, next, phase));

    /// <summary>The scale only, about the pivot; lift and sway go on the finished points.</summary>
    public static LinePose Posed(Channels c) =>
        new(c[(int)Ch.Sx], c[(int)Ch.Sy], 0f, CX, PivotY);

    private static float Cycle(Channels c) => 0.5f - (0.5f * MathF.Cos(MathF.Tau * c[(int)Ch.Theta]));

    private static float Amp(Channels c) => Math.Clamp(c[(int)Ch.Amp], 0f, 1.5f);

    /// <summary>How far the wings are folded down: 0 raised, 1 nearly flat.</summary>
    private static float Fold(Channels c) =>
        Math.Clamp(c[(int)Ch.Fin] + (0.8f * c[(int)Ch.Retreat]) + (Amp(c) * Cycle(c)), 0f, 1f);

    private static float Lean(Channels c) =>
        c[(int)Ch.Sway] + (c[(int)Ch.Shake] * SwingPerUnit) + (SwayDeg * Amp(c) * MathF.Sin(MathF.Tau * c[(int)Ch.Theta]));

    private static float Lift(Channels c) => c[(int)Ch.Dy] - (LiftPx * Amp(c) * Cycle(c));

    private static Vector2 Swung(Channels c, Vector2 p) => Swing(p, new Vector2(CX, PivotY), Lean(c), Lift(c));

    private static Vector2 Off(Channels c, LinePose q, Vector2 d) => Swung(c, q.Pt(CX + d.X, d.Y));

    private static Vector2 NubPt(Channels c, int side) => Off(c, Posed(c), new Vector2(side * NubDx, NubY));

    /// <summary>A wing point, mirrored to its side and folded toward the root line.</summary>
    private static Vector2 WingPt(Channels c, LinePose q, Vector2 p, int side, float fold)
    {
        var y = RootY + ((p.Y - RootY) * (1f - ((1f - FoldFlat) * fold)));
        return Off(c, q, new Vector2(-side * p.X, y));
    }

    public static Vector2 Anchor0(string name) => name switch
    {
        "head" => new Vector2(CX, TopY + 2f),
        "face" => new Vector2(CX, EyeY - FaceLift),
        "body" => new Vector2(CX, 207f),
        "handL" => new Vector2(CX - NubDx, NubY),
        "handR" => new Vector2(CX + NubDx, NubY),
        "mouth" => new Vector2(CX, MouthY),
        "earL" => new Vector2(CX - 31f, 42f),
        "earR" => new Vector2(CX + 31f, 42f),
        "tail" => new Vector2(CX, PointY - 18f),
        _ => new Vector2(CX, 175f),
    };

    /// <summary>A worn pin, moved the way this body moves it: the face takes the half deform the
    /// eyes take, everything else the body's, and all of it the sway and the lift. The hands are
    /// read off the nubs this file draws.</summary>
    public static Vector2 Pin(string name, PinKind kind, Vector2 rest, Channels c)
    {
        var q = Posed(c);
        return kind switch
        {
            PinKind.Hand => NubPt(c, name == "handL" ? -1 : 1),
            PinKind.Face => Swung(c, q.EyePt(rest.X, rest.Y)),
            _ => Swung(c, q.Pt(rest.X, rest.Y)),
        };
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
        c.Begin(dl, bottomCentre, displaySize, Cell, outer, flip);
        var q = Posed(ch);
        var fold = Fold(ch);

        var inner = Tint(body, Shadow + ((Light - Shadow) * ToneSwap * fold));
        var outerTone = Tint(body, Light + ((Shadow - Light) * ToneSwap * fold));
        for (var side = -1; side <= 1; side += 2)
        {
            var tip = WingPt(ch, q, WingTip, side, fold);
            var root = WingPt(ch, q, WingRoot, side, fold);
            var buried = WingPt(ch, q, WingInner, side, fold);
            var heel = WingPt(ch, q, WingHeel, side, fold);
            var crease = WingPt(ch, q, WingCrease, side, fold);

            Tri(c, tip, crease, heel, outerTone);
            Tri(c, tip, root, crease, inner);
            Tri(c, root, buried, crease, inner);

            c.MoveTo(tip);
            c.LineTo(crease);
            c.Stroke(ink with { W = ink.W * 0.45f }, CreaseInk, closed: false);

            c.MoveTo(root);
            c.LineTo(tip);
            c.LineTo(heel);
            c.LineTo(buried);
            c.Stroke(ink, WingInk, closed: false);
        }

        var nubR = NubR * (q.Sx + q.Sy) * 0.5f;
        for (var side = -1; side <= 1; side += 2)
        {
            var at = NubPt(ch, side);
            c.Ellipse(at, nubR, nubR, Tint(body, NubFill));
            c.EllipseStroke(at, nubR, nubR, ink, InkWidth);
        }

        Poly(c, ch, q, Kite);
        c.Fill(Off(ch, q, new Vector2(0f, 149f)), Tint(body, Base));

        Tri(c, Off(ch, q, new(RootDx, RootY)), Off(ch, q, new(0f, PointY)), Off(ch, q, new(0f, 230f)), Tint(body, Shadow));

        for (var side = -1; side <= 1; side += 2)
        {
            var corner = Off(ch, q, new(side * CornerDx, CornerY));
            var crown = Off(ch, q, new(side * CrownDx, TopY));
            Tri(c, corner, Off(ch, q, new(side * SlopeDx, SlopeY)), crown, Tint(body, Shadow));
            Tri(c, corner, Off(ch, q, new(side * FlapHalf, TopY)), crown, Tint(body, Light));
        }

        var fl = Off(ch, q, new(-FlapHalf, TopY));
        var fr = Off(ch, q, new(FlapHalf, TopY));
        var ft = Off(ch, q, new(0f, FlapTip));
        Tri(c, fl, fr, Off(ch, q, new(3f, FlapTip + 8f)), Tint(body, Shadow) with { W = 0.5f });
        Tri(c, fl, fr, ft, Tint(body, Rim));
        c.MoveTo(fl);
        c.LineTo(fr);
        c.LineTo(ft);
        c.Stroke(ink, FlapInk);

        Poly(c, ch, q, Kite);
        c.Stroke(ink, InkWidth);

        if (blush > 0f)
        {
            for (var side = -1; side <= 1; side += 2)
            {
                c.Ellipse(Swung(ch, q.EyePt(CX + (side * BlushDx), BlushY)), 14f * q.Ex, 9f * q.Ey, BlushTint(blush));
            }
        }

        DrawEyes(c, Rig, eye, side => Swung(ch, q.EyePt(CX + (side * Rig.Dx), EyeY)), q.Ex, q.Ey, eyeTint, ink);
    }

    private static void Tri(LineCanvas c, Vector2 a, Vector2 b, Vector2 d, Vector4 colour)
    {
        c.MoveTo(a);
        c.LineTo(b);
        c.LineTo(d);
        c.Fill(colour);
    }

    private static void Poly(LineCanvas c, Channels ch, LinePose q, Vector2[] pts)
    {
        c.MoveTo(Off(ch, q, pts[0]));
        for (var i = 1; i < pts.Length; i++)
        {
            c.LineTo(Off(ch, q, pts[i]));
        }
    }
}
