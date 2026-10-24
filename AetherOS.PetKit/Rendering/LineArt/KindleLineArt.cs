namespace AetherOS.PetKit.Rendering.LineArt;

using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;

using static AetherOS.PetKit.Rendering.LineArt.LineShell;

/// <summary>
/// The Kindle, drawn: the kit family's fire evolution. The base kit's sitting body, face, paws
/// and nubs, with flame-tufted cheeks, big ears ending in a flame tip, and a tall tail that
/// rises into one curling flame. Its idle is the concept's tail flicker about the root, one loop
/// every 2.6 s, carried on <see cref="Ch.Phase"/> so it keeps burning through every other clip.
///
/// <para>Geometry is the approved concept's (<c>kits/fire.svg</c>) in its own 512-unit sketch
/// space, mapped into the cell by <see cref="U(Vector2)"/>. The concept shades every part with
/// shifted copies clipped to the part; those layers are precomputed exactly into
/// <see cref="Sketch"/> by the concept's generator, and every piece is ear-clipped once at load
/// and filled as triangles, because the tufted outlines are not star-shaped about any point.</para>
///
/// <para>Channels: Sx/Sy/Dy the body; <see cref="Ch.Fin"/> the ears' outward tilt;
/// <see cref="Ch.Rock"/> the tail's held angle on top of the flicker, whose size is
/// <see cref="Ch.Amp"/>; <see cref="Ch.Glow"/> the heat of the flame tips; <see cref="Ch.Lean"/>
/// and <see cref="Ch.Sink"/> move the face. Ears and tail read the trim pose, so they trail the
/// body on a hop.</para>
/// </summary>
public static class KindleLineArt
{
    public const float Cell = 384f;

    public const float CX = 192f;

    private const float Sole = 309f;

    /// <summary>Sketch units to cell units.</summary>
    private const float S = 0.75f;

    private const float SketchCx = 256f;

    private const float SketchGround = 440f;

    /// <summary>One idle loop per 2.6 s, as a beat rate.</summary>
    private const float FlickRate = 1f / 2.6f;

    /// <summary>The concept's tail keys in degrees at quarter beats, eased between.</summary>
    private static readonly float[] FlickKeys = [0f, -5f, 1f, -3f, 0f];

    private static readonly Vector2 TailPivot = U(330f, 420f);

    private static readonly Vector2 EarPivotL = U(187f, 240f);

    private static readonly Vector2 EarPivotR = U(325f, 240f);

    /// <summary>Degrees of tilt per unit the trim pose trails the body, for the ears and the tail.</summary>
    private const float EarLag = 0.5f;

    private const float TailLag = 0.35f;

    private const float MaxEar = 22f;

    private const float MaxTail = 25f;

    private const float EarInk = 7.5f;

    private const float TailInk = 7.5f;

    private const float PawInk = 6f;

    private const float CoreV = 0.52f;

    private const float ShadeV = 0.645f;

    private static readonly float FaceCY = U(256f, 300f).Y;

    private static readonly float EyeY = FaceCY;

    private static readonly float MouthY = U(256f, 360f).Y;

    /// <summary>How far above the eyes the <c>face</c> anchor sits: glasses hang from it.</summary>
    private const float FaceLift = 42f;

    private const float CheekDx = 66f;

    private static readonly float CheekY = U(256f, 339.6f).Y;

    private static readonly Vector2 NubC = U(139f, 356f);

    private const float NubR = 15f;

    private static readonly EyeRig Rig = new(
        Dx: 29f, Y: FaceCY, Rx: 25.3f, Ry: 31.7f,
        PupilRx: 17.5f, PupilRy: 23f, RingW: 8.5f, PupilOut: 3.7f,
        BigDx: 7.9f, BigDy: 12.9f, BigR: 6.8f,
        SmallDx: 6.4f, SmallDy: 10.6f, SmallR: 3.4f,
        ShutBow: 15.6f, LashW: 9.5f);

    public static float InkWidth { get; set; } = 10f;

    /// <summary>Soft fur: a little give, and ears and tail that arrive late.</summary>
    public static readonly Material Stuff = new(Springiness: 0.2f, TrimLag: 0.55f);

    private static readonly Piece Tail = new(Sketch.Tail);
    private static readonly Piece TailShadow = new(Sketch.TailShadow);
    private static readonly Piece TailBase = new(Sketch.TailBase);
    private static readonly Piece TailFlame = new(Sketch.TailFlame);
    private static readonly Piece TailFlameLit = new(Sketch.TailFlameLit);
    private static readonly Piece TailCore = new(Sketch.TailCore);
    private static readonly Piece TailCoreLit = new(Sketch.TailCoreLit);

    private static readonly Ear[] Ears =
    [
        new(-1, Sketch.EarL, Sketch.EarLShadow, Sketch.EarLBase, Sketch.EarLIn, Sketch.EarLInLit, Sketch.EarLTip, Sketch.EarLTipLit, Sketch.EarLGlow, Sketch.EarLGlowLit),
        new(1, Sketch.EarR, Sketch.EarRShadow, Sketch.EarRBase, Sketch.EarRIn, Sketch.EarRInLit, Sketch.EarRTip, Sketch.EarRTipLit, Sketch.EarRGlow, Sketch.EarRGlowLit),
    ];

    private static readonly Piece Body = new(Sketch.Body);
    private static readonly Piece BodyShadow = new(Sketch.BodyShadow);
    private static readonly Piece BodyBase = new(Sketch.BodyBase);
    private static readonly Piece Ruff = new(Sketch.Ruff);
    private static readonly Piece RuffLit = new(Sketch.RuffLit);

    private static readonly Piece[][] Paws =
    [
        [new(Sketch.PawL), new(Sketch.PawLBase), new(Sketch.PawLLit)],
        [new(Sketch.PawR), new(Sketch.PawRBase), new(Sketch.PawRLit)],
    ];

    private static readonly Vector2[] BodyGloss = [new(166f, 252f), new(176f, 226f), new(202f, 204f), new(234f, 198f)];

    private static readonly Vector2[] BodyRim = [new(366f, 300f), new(372f, 344f), new(364f, 388f), new(330f, 418f)];

    private static readonly Vector2[] ToesL = [new(190f, 432f), new(189f, 441f), new(208f, 432f), new(209f, 441f)];

    private static readonly Vector2[] TriA = new Vector2[2];

    private static readonly Vector2[] TriB = new Vector2[2];

    private static Key K(
        float sx, float sy, float dy, float fin, float rock, float amp, float glow, float phase,
        EyeState eye, bool blush = false)
    {
        var c = Neutral();
        c[(int)Ch.Sx] = sx;
        c[(int)Ch.Sy] = sy;
        c[(int)Ch.Dy] = dy;
        c[(int)Ch.Fin] = fin;
        c[(int)Ch.Rock] = rock;
        c[(int)Ch.Amp] = amp;
        c[(int)Ch.Glow] = glow;
        c[(int)Ch.Phase] = phase;
        c[(int)Ch.Spin] = FlickRate;
        return new Key(c, eye, blush);
    }

    // sx, sy, dy, fin, rock, amp, glow, phase, eye, blush
    private static readonly Key[] Poses =
    [
        // idle 0-12, 5 fps, loop: one breath and one tail flicker, the ears lifting on the in-breath
        K(1.000f, 1.000f, 0.0f, 0.0f, 0f, 1f, 1.00f, 0f / 13f, Open),
        K(0.998f, 1.003f, -0.7f, -0.6f, 0f, 1f, 1.05f, 1f / 13f, Open),
        K(0.996f, 1.006f, -1.2f, -1.0f, 0f, 1f, 1.06f, 2f / 13f, Open),
        K(0.995f, 1.007f, -1.5f, -1.2f, 0f, 1f, 1.01f, 3f / 13f, Open),
        K(0.995f, 1.007f, -1.4f, -1.1f, 0f, 1f, 0.96f, 4f / 13f, Open),
        K(0.997f, 1.005f, -1.0f, -0.8f, 0f, 1f, 0.94f, 5f / 13f, Open),
        K(0.999f, 1.002f, -0.4f, -0.3f, 0f, 1f, 0.97f, 6f / 13f, Open),
        K(1.001f, 0.998f, 0.4f, 0.3f, 0f, 1f, 1.03f, 7f / 13f, Open),
        K(1.003f, 0.995f, 1.0f, 0.8f, 0f, 1f, 1.06f, 8f / 13f, Open),
        K(1.005f, 0.993f, 1.4f, 1.1f, 0f, 1f, 1.04f, 9f / 13f, Open),
        K(1.005f, 0.993f, 1.5f, 1.2f, 0f, 1f, 0.99f, 10f / 13f, Open),
        K(1.004f, 0.994f, 1.2f, 1.0f, 0f, 1f, 0.94f, 11f / 13f, Open),
        K(1.002f, 0.997f, 0.7f, 0.6f, 0f, 1f, 0.95f, 12f / 13f, Open),

        // blink 13-15
        K(1f, 1f, 0f, 0f, 0f, 1f, 1f, 0f, Open),
        K(1f, 1f, 0f, 0f, 0f, 1f, 1f, 0f, Shut),
        K(1f, 1f, 0f, 0f, 0f, 1f, 1f, 0f, HalfShut),

        // boop 16-21, 12 fps: the ears flatten, the tail whips and every flame tip flares
        K(0.970f, 1.030f, -1.0f, -3f, -3f, 1f, 1.15f, 0f, Wide),
        K(1.090f, 0.910f, 4.0f, 10f, 6f, 1f, 1.50f, 0f, Wide),
        K(1.110f, 0.890f, 5.0f, 12f, 8f, 1f, 1.60f, 0f, Squint),
        K(0.940f, 1.070f, -4.0f, -6f, -6f, 1f, 1.30f, 0f, Wide),
        K(1.030f, 0.980f, 1.0f, 2f, 2f, 1f, 1.10f, 0f, Open),
        K(1.000f, 1.000f, 0.0f, 0f, 0f, 1f, 1.00f, 0f, Happy, true),

        // nap 22-27, 6 fps, loop: ears droop, the tail settles low and burns down to embers
        K(1.030f, 0.970f, 3.0f, 7.0f, 4.0f, 0.35f, 0.46f, 0f, Shut, true),
        K(1.040f, 0.960f, 3.6f, 7.6f, 4.4f, 0.35f, 0.40f, 0f, Shut, true),
        K(1.045f, 0.955f, 4.0f, 8.0f, 4.8f, 0.35f, 0.36f, 0f, Shut, true),
        K(1.040f, 0.960f, 3.8f, 7.8f, 4.6f, 0.35f, 0.40f, 0f, Shut, true),
        K(1.035f, 0.965f, 3.4f, 7.4f, 4.3f, 0.35f, 0.44f, 0f, Shut, true),
        K(1.030f, 0.970f, 3.1f, 7.1f, 4.1f, 0.35f, 0.46f, 0f, Shut, true),

        // hop 28-37, 12 fps: ears and tail trail the body up and snap back on the landing
        K(1.060f, 0.940f, 3f, 3f, 2f, 1f, 1.05f, 0f, Open),
        K(1.120f, 0.880f, 6f, 6f, 4f, 1f, 1.10f, 0f, Open),
        K(0.940f, 1.090f, -8f, -4f, -4f, 1f, 1.20f, 0f, Wide),
        K(0.920f, 1.120f, -26f, -6f, -6f, 1f, 1.20f, 0f, Wide),
        K(0.940f, 1.080f, -34f, -3f, -4f, 1f, 1.15f, 0f, Open),
        K(0.960f, 1.050f, -26f, 2f, 0f, 1f, 1.10f, 0f, Open),
        K(0.980f, 1.020f, -10f, 5f, 4f, 1f, 1.10f, 0f, Wide),
        K(1.140f, 0.870f, 6f, 10f, 8f, 1f, 1.30f, 0f, Squint),
        K(0.970f, 1.050f, -4f, -2f, -2f, 1f, 1.05f, 0f, Open),
        K(1.000f, 1.000f, 0f, 0f, 0f, 1f, 1.00f, 0f, Open),

        // 38-42: the rest-registered eye rungs
        K(1f, 1f, 0f, 0f, 0f, 1f, 1f, 0f, ThreeQ),
        K(1f, 1f, 0f, 0f, 0f, 1f, 1f, 0f, HalfShut),
        K(1f, 1f, 0f, 0f, 0f, 1f, 1f, 0f, Quarter),
        K(1f, 1f, 0f, 0f, 0f, 1f, 1f, 0f, Drowsy),
        K(1f, 1f, 0f, 0f, 0f, 1f, 1f, 0f, Heavy),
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

    /// <summary>A part's transform: turned about its own root, then carried by the body.</summary>
    private readonly record struct Xf(LinePose Q, Vector2 Pivot, float Deg)
    {
        public Vector2 P(Vector2 cell) => this.Q.Pt2(this.Deg == 0f ? cell : Swing(cell, this.Pivot, this.Deg, 0f));
    }

    /// <summary>The face's transform: carried by the body, taking half its squash so the eyes stay
    /// round, and moved by the emote lean and sink.</summary>
    private readonly record struct FaceXf(Vector2 At, float Ex, float Ey)
    {
        public Vector2 P(Vector2 cell) =>
            new(this.At.X + ((cell.X - CX) * this.Ex), this.At.Y + ((cell.Y - FaceCY) * this.Ey));
    }

    private static FaceXf Face(LinePose q, Channels c) =>
        new(new Vector2(q.X(CX) + c[(int)Ch.Lean], q.Y(FaceCY) + c[(int)Ch.Sink]), q.Ex, q.Ey);

    /// <summary>Sketch space to cell space.</summary>
    private static Vector2 U(Vector2 p) => new(CX + ((p.X - SketchCx) * S), Sole + ((p.Y - SketchGround) * S));

    private static Vector2 U(float x, float y) => U(new Vector2(x, y));

    private static Vector2 Mirror(Vector2 p) => new((2f * SketchCx) - p.X, p.Y);

    private static float EarDeg(int side, float fin) => side * Math.Clamp(fin, -MaxEar, MaxEar);

    private static Vector2 EarPivot(int side) => side < 0 ? EarPivotL : EarPivotR;

    public static Vector2 Anchor0(string name) => name switch
    {
        "head" => U(256f, 190f),
        "face" => new Vector2(CX, EyeY - FaceLift),
        "body" => new Vector2(CX, U(256f, 390f).Y),
        "handL" => NubC,
        "handR" => new Vector2((2f * CX) - NubC.X, NubC.Y),
        "mouth" => new Vector2(CX, MouthY),
        "earL" => U(150f, 200f),
        "earR" => U(362f, 200f),
        "tail" => U(170f, 405f),
        _ => new Vector2(CX, U(256f, 390f).Y),
    };

    public static Vector2 Pin(string name, PinKind kind, Vector2 rest, Channels c)
    {
        var q = Posed(c);
        if (kind == PinKind.Hand)
        {
            var a = Anchor0(name);
            return q.Pt(a.X, a.Y);
        }

        if (kind == PinKind.Face)
        {
            return Face(q, c).P(rest);
        }

        if (name is "earL" or "earR")
        {
            var side = name == "earL" ? -1 : 1;
            return q.Pt2(Swing(rest, EarPivot(side), EarDeg(side, c[(int)Ch.Fin]), 0f));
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
        var face = Face(q, ch);
        c.Begin(dl, bottomCentre, displaySize, Cell, outer, flip);

        var core = Tint(body, CoreV);
        var shade = Tint(body, ShadeV);
        var fill = Tint(body, Base);
        var light = Tint(body, Rim);
        var high = Mix(light, Spark, 0.55f);

        var accShade = Mix(accent, body, 0.35f);
        var accBase = accent;
        var accLight = Mix(accent, Spark, 0.6f);
        var accCore = Mix(accent, fill, 0.6f);

        var glow = Math.Clamp(ch[(int)Ch.Glow], 0f, 2f);
        var heatCore = Heat(accCore, shade, glow);
        var heatShade = Heat(accShade, shade, glow);
        var heatBase = Heat(accBase, shade, glow);
        var heatLight = Heat(accLight, shade, glow);

        var lag = trimCh[(int)Ch.Dy] - ch[(int)Ch.Dy];
        var tailDeg = Math.Clamp(
            (Flicker(ch[(int)Ch.Phase]) * MathF.Max(0f, ch[(int)Ch.Amp])) + trimCh[(int)Ch.Rock] + (lag * TailLag),
            -MaxTail,
            MaxTail);
        var tail = new Xf(q, TailPivot, tailDeg);

        Place(Tail, tail);
        FillPiece(c, Tail, core);
        FillPiece(c, TailShadow, tail, shade);
        FillPiece(c, TailBase, tail, fill);
        FillPiece(c, TailFlame, tail, heatCore);
        FillPiece(c, TailFlameLit, tail, heatShade);
        FillPiece(c, TailCore, tail, heatBase);
        FillPiece(c, TailCoreLit, tail, heatLight);
        StrokeChain(c, Sketch.TailHi0, tail, false, light with { W = 0.9f }, 7f * S);
        StrokeChain(c, Sketch.TailHi1, tail, false, light with { W = 0.9f }, 7f * S);
        Outline(c, Tail, ink, TailInk);
        StrokeChain(c, Sketch.TailFur0, tail, false, ink with { W = ink.W * 0.28f }, 4f * S);
        StrokeChain(c, Sketch.TailFur1, tail, false, ink with { W = ink.W * 0.28f }, 4f * S);

        var fin = trimCh[(int)Ch.Fin] + (lag * EarLag);
        foreach (var ear in Ears)
        {
            var xf = new Xf(q, EarPivot(ear.Side), EarDeg(ear.Side, fin));
            Place(ear.Outline, xf);
            FillPiece(c, ear.Outline, core);
            FillPiece(c, ear.Shadow, xf, shade);
            FillPiece(c, ear.Base, xf, fill);
            FillPiece(c, ear.In, xf, accCore);
            FillPiece(c, ear.InLit, xf, accShade);
            FillPiece(c, ear.Tip, xf, heatShade);
            FillPiece(c, ear.TipLit, xf, heatBase);
            StrokeChain(c, Sketch.EarTipHi, xf, ear.Side > 0, heatLight, 7f * S);
            FillPiece(c, ear.Glow, xf, heatBase);
            FillPiece(c, ear.GlowLit, xf, heatLight);
            StrokeChain(c, Sketch.EarHi, xf, ear.Side > 0, light, 6f * S);
            Outline(c, ear.Outline, ink, EarInk);
        }

        DrawNubs(c, q, CX, NubC.X, NubC.Y, NubR, InkWidth, body, ink, fill: true);

        var still = new Xf(q, Vector2.Zero, 0f);
        Place(Body, still);
        FillPiece(c, Body, core);
        FillPiece(c, BodyShadow, still, shade);
        FillPiece(c, BodyBase, still, fill);
        StrokeChain(c, BodyRim, still, false, light with { W = 0.75f }, 4f * S);
        StrokeChain(c, BodyGloss, still, false, light, 11f * S);
        c.Ellipse(q.Pt2(U(250f, 206f)), 9f * S * q.Sx, 5f * S * q.Sy, high);
        c.Ellipse(q.Pt2(U(160f, 276f)), 4f * S * q.Sx, 4f * S * q.Sy, high);
        Outline(c, Body, ink, InkWidth);

        FillPiece(c, Ruff, still, accShade);
        FillPiece(c, RuffLit, still, accLight);

        for (var i = 0; i < 2; i++)
        {
            var paw = Paws[i];
            Place(paw[0], still);
            FillPiece(c, paw[0], shade);
            FillPiece(c, paw[1], still, fill);
            FillPiece(c, paw[2], still, light);
            Outline(c, paw[0], ink, PawInk);
            for (var t = 0; t < ToesL.Length; t += 2)
            {
                var a = i == 0 ? ToesL[t] : Mirror(ToesL[t]);
                var b = i == 0 ? ToesL[t + 1] : Mirror(ToesL[t + 1]);
                c.MoveTo(q.Pt2(U(a)));
                c.LineTo(q.Pt2(U(b)));
                c.Stroke(ink with { W = ink.W * 0.4f }, 4f * S, closed: false);
            }
        }

        var cheek = Mix(LineShell.Blush, Tint(accent, AccRim), 0.35f) with { W = 0.8f };
        var puff = 1f + (0.2f * Math.Clamp(blush, 0f, 1f));
        for (var side = -1; side <= 1; side += 2)
        {
            c.Ellipse(
                face.P(new Vector2(CX + (side * CheekDx), CheekY)),
                12.8f * face.Ex * puff, 8.1f * face.Ey * puff, cheek);
        }

        DrawEyes(
            c, Rig, eye,
            side => face.P(new Vector2(CX + (side * Rig.Dx), EyeY)),
            face.Ex, face.Ey, eyeTint, ink);

        DrawNubs(c, q, CX, NubC.X, NubC.Y, NubR, InkWidth, body, ink, fill: false, insideBody: p => LineCanvas.InPoly(p, Body.Posed));
    }

    /// <summary>The concept's tail keys at a beat phase, eased like its keySplines.</summary>
    private static float Flicker(float phase)
    {
        var u = (phase - MathF.Floor(phase)) * 4f;
        var k = Math.Min((int)u, 3);
        var t = u - k;
        var e = t * t * (3f - (2f * t));
        return FlickKeys[k] + ((FlickKeys[k + 1] - FlickKeys[k]) * e);
    }

    /// <summary>A flame tone at a heat: dimmed toward the fur's shadow as it burns low, whitened
    /// as it flares.</summary>
    private static Vector4 Heat(Vector4 flame, Vector4 ember, float glow)
    {
        if (glow <= 1f)
        {
            return Mix(flame, ember, (1f - glow) * 0.7f);
        }

        return Mix(flame, Spark, MathF.Min(0.5f, (glow - 1f) * 0.6f));
    }

    private static void Place(Piece p, Xf xf)
    {
        for (var i = 0; i < p.Rest.Length; i++)
        {
            p.Posed[i] = xf.P(p.Rest[i]);
        }
    }

    private static void FillPiece(LineCanvas c, Piece p, Xf xf, Vector4 colour)
    {
        Place(p, xf);
        FillPiece(c, p, colour);
    }

    /// <summary>Fills an already placed piece triangle by triangle, each as a two-rung band.</summary>
    private static void FillPiece(LineCanvas c, Piece p, Vector4 colour)
    {
        var tris = p.Tris;
        for (var i = 0; i < tris.Length; i += 3)
        {
            TriA[0] = p.Posed[tris[i]];
            TriA[1] = p.Posed[tris[i + 1]];
            TriB[0] = p.Posed[tris[i + 2]];
            TriB[1] = TriB[0];
            c.BandEdges(TriA, TriB);
            c.FillBand(colour);
        }
    }

    private static void Outline(LineCanvas c, Piece p, Vector4 ink, float width)
    {
        c.MoveTo(p.Posed[0]);
        for (var i = 1; i < p.Posed.Length; i++)
        {
            c.LineTo(p.Posed[i]);
        }

        c.Stroke(ink, width);
    }

    /// <summary>An open run of cubics in sketch space, optionally mirrored to the right side.</summary>
    private static void StrokeChain(LineCanvas c, Vector2[] pts, Xf xf, bool mirrored, Vector4 colour, float width)
    {
        Vector2 At(int i) => xf.P(U(mirrored ? Mirror(pts[i]) : pts[i]));
        c.MoveTo(At(0));
        for (var i = 1; i + 2 < pts.Length; i += 3)
        {
            c.CubicTo(At(i), At(i + 1), At(i + 2));
        }

        c.Stroke(colour, width, closed: false);
    }

    private static Vector4 Mix(Vector4 a, Vector4 b, float t)
    {
        var u = Math.Clamp(t, 0f, 1f);
        return new Vector4(
            a.X + ((b.X - a.X) * u),
            a.Y + ((b.Y - a.Y) * u),
            a.Z + ((b.Z - a.Z) * u),
            a.W + ((b.W - a.W) * u));
    }

    /// <summary>One filled region: its rest outline in the cell, its triangles, and a scratch copy
    /// placed under the current pose.</summary>
    private sealed class Piece
    {
        public Piece(Vector2[] sketch)
        {
            this.Rest = new Vector2[sketch.Length];
            for (var i = 0; i < sketch.Length; i++)
            {
                this.Rest[i] = U(sketch[i]);
            }

            this.Tris = Triangulate(this.Rest);
            this.Posed = new Vector2[sketch.Length];
        }

        public Vector2[] Rest { get; }

        public int[] Tris { get; }

        public Vector2[] Posed { get; }
    }

    private sealed class Ear
    {
        public Ear(int side, Vector2[] outline, Vector2[] shadow, Vector2[] lit, Vector2[] inner, Vector2[] innerLit, Vector2[] tip, Vector2[] tipLit, Vector2[] glow, Vector2[] glowLit)
        {
            this.Side = side;
            this.Outline = new Piece(outline);
            this.Shadow = new Piece(shadow);
            this.Base = new Piece(lit);
            this.In = new Piece(inner);
            this.InLit = new Piece(innerLit);
            this.Tip = new Piece(tip);
            this.TipLit = new Piece(tipLit);
            this.Glow = new Piece(glow);
            this.GlowLit = new Piece(glowLit);
        }

        public int Side { get; }

        public Piece Outline { get; }

        public Piece Shadow { get; }

        public Piece Base { get; }

        public Piece In { get; }

        public Piece InLit { get; }

        public Piece Tip { get; }

        public Piece TipLit { get; }

        public Piece Glow { get; }

        public Piece GlowLit { get; }
    }

    /// <summary>Ear clipping, run once per piece at load.</summary>
    private static int[] Triangulate(Vector2[] p)
    {
        var idx = new List<int>(p.Length);
        for (var i = 0; i < p.Length; i++)
        {
            idx.Add(i);
        }

        var twice = 0f;
        for (var i = 0; i < p.Length; i++)
        {
            var a = p[i];
            var b = p[(i + 1) % p.Length];
            twice += (a.X * b.Y) - (b.X * a.Y);
        }

        var sign = MathF.Sign(twice);
        var tris = new List<int>((p.Length - 2) * 3);
        while (idx.Count > 3)
        {
            var cut = 0;
            var found = false;
            for (var i = 0; i < idx.Count && !found; i++)
            {
                var a = idx[(i + idx.Count - 1) % idx.Count];
                var b = idx[i];
                var d = idx[(i + 1) % idx.Count];
                if (Turn(p[a], p[b], p[d]) * sign <= 0f || AnyInside(p, idx, a, b, d))
                {
                    continue;
                }

                cut = i;
                found = true;
            }

            var n = idx.Count;
            tris.Add(idx[(cut + n - 1) % n]);
            tris.Add(idx[cut]);
            tris.Add(idx[(cut + 1) % n]);
            idx.RemoveAt(cut);
        }

        tris.AddRange(idx);
        return tris.ToArray();
    }

    private static float Turn(Vector2 a, Vector2 b, Vector2 d) => ((b.X - a.X) * (d.Y - a.Y)) - ((b.Y - a.Y) * (d.X - a.X));

    private static bool AnyInside(Vector2[] p, List<int> idx, int a, int b, int d)
    {
        foreach (var i in idx)
        {
            if (i == a || i == b || i == d)
            {
                continue;
            }

            var d1 = Turn(p[a], p[b], p[i]);
            var d2 = Turn(p[b], p[d], p[i]);
            var d3 = Turn(p[d], p[a], p[i]);
            var neg = d1 < 0f || d2 < 0f || d3 < 0f;
            var pos = d1 > 0f || d2 > 0f || d3 > 0f;
            if (!(neg && pos))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The concept's shapes in sketch units, written by its generator: the outlines, and
    /// every shading layer already clipped to the part it shades.</summary>
    private static class Sketch
    {
        public static readonly Vector2[] BodyShadow =
        [
            new(112.2f, 262f), new(108f, 258f), new(108.3f, 263.1f), new(110.1f, 274.3f), new(114.1f, 286.2f),
            new(117.6f, 293.1f), new(122.9f, 300.5f), new(129f, 305f), new(126.2f, 304.1f), new(127.6f, 305.4f),
            new(134f, 310f), new(122.5f, 305.9f), new(114.7f, 302.1f), new(109.7f, 298.5f), new(102.1f, 290.9f),
            new(103.6f, 303f), new(108.1f, 316.4f), new(111.2f, 322.3f), new(116.2f, 329.2f), new(123.4f, 334.5f),
            new(132f, 338f), new(131.6f, 341.1f), new(137f, 343f), new(135.7f, 359.8f), new(136.5f, 375.4f),
            new(139.6f, 389.7f), new(145f, 402.5f), new(152.8f, 413.5f), new(160.5f, 419.5f), new(167.6f, 423.5f),
            new(177.3f, 427.7f), new(187.6f, 430.9f), new(209.7f, 435f), new(230.1f, 436.6f), new(254f, 437f),
            new(277.8f, 436.3f), new(295.2f, 434.7f), new(309f, 432.2f), new(322.2f, 428.6f), new(334.4f, 423.5f),
            new(343.9f, 417.8f), new(350.4f, 412.5f), new(357.6f, 404.3f), new(363.3f, 395f), new(367.4f, 384.7f),
            new(369.5f, 376.3f), new(371.1f, 364.3f), new(371.2f, 351.5f), new(370f, 338f), new(375.3f, 336.2f),
            new(380.3f, 333.5f), new(386.5f, 328.7f), new(390.8f, 324.2f), new(395.8f, 317.3f), new(398.9f, 311.4f),
            new(401.5f, 305f), new(403.5f, 297.4f), new(399.4f, 300.8f), new(394.1f, 303.9f), new(378f, 310f),
            new(385.6f, 304.3f), new(391.4f, 297.7f), new(384.5f, 300.9f), new(373f, 305f), new(381.8f, 298.1f),
            new(389.4f, 288.1f), new(394.5f, 277.4f), new(397.9f, 264.1f), new(391.9f, 269.2f), new(385.3f, 272.9f),
            new(378.6f, 275.1f), new(371f, 276f), new(369.8f, 270.8f), new(366f, 271f), new(362f, 256.4f),
            new(358.4f, 247.3f), new(354f, 238.8f), new(346.1f, 227.1f), new(338.4f, 218.6f), new(331.1f, 212.8f),
            new(323.3f, 207.5f), new(315f, 203f), new(306.2f, 199.1f), new(287.2f, 193.3f), new(272f, 190.8f),
            new(250.6f, 190.1f), new(240f, 190.8f), new(224.8f, 193.3f), new(205.8f, 199.1f), new(192.8f, 205.2f),
            new(184.7f, 210.1f), new(173.6f, 218.6f), new(166.9f, 225.1f), new(160.9f, 232.1f), new(155.5f, 239.8f),
            new(150.7f, 248f), new(146.7f, 256.8f), new(143.5f, 266.1f), new(141f, 276f), new(133.4f, 275.1f),
            new(125.6f, 272.4f), new(118f, 267.7f),
        ];

        public static readonly Vector2[] BodyBase =
        [
            new(110.4f, 259.7f), new(108f, 258.2f), new(108.8f, 267.7f), new(111.2f, 278.4f), new(114.9f, 288f),
            new(118.6f, 294.7f), new(122.9f, 300.5f), new(127.6f, 305.4f), new(134f, 310f), new(122.5f, 305.9f),
            new(114.7f, 302.1f), new(109.7f, 298.5f), new(104f, 291.9f), new(102.1f, 290.7f), new(104.2f, 305.4f),
            new(108.1f, 316.4f), new(114.8f, 327.5f), new(119.7f, 330.2f), new(125f, 332f), new(124.4f, 336.9f),
            new(125.1f, 337.4f), new(131.7f, 341.2f), new(137f, 343f), new(135.7f, 363f), new(137f, 378.4f),
            new(140.5f, 392.4f), new(146.4f, 404.8f), new(151.7f, 412.2f), new(158.3f, 416.3f), new(167.8f, 420.7f),
            new(178f, 424.2f), new(188.7f, 426.8f), new(211.3f, 429.9f), new(232f, 430.9f), new(256f, 430.9f),
            new(273.8f, 430.1f), new(291f, 428.3f), new(304.7f, 425.6f), new(317.7f, 421.7f), new(329.7f, 416.3f),
            new(339.1f, 410.1f), new(345.3f, 404.6f), new(352.2f, 396.1f), new(356.3f, 389f), new(360.4f, 378.7f),
            new(362.5f, 370.3f), new(364.1f, 358.3f), new(364.2f, 345.5f), new(363f, 332f), new(368.3f, 330.2f),
            new(374.9f, 326.4f), new(381f, 321.3f), new(386.4f, 314.9f), new(392.2f, 304.8f), new(378f, 310f),
            new(385.6f, 304.3f), new(391.3f, 297.7f), new(397.2f, 287.9f), new(397.8f, 282.2f), new(398f, 277f),
            new(393.8f, 283.9f), new(387.4f, 289.8f), new(378.7f, 294.5f), new(366f, 299f), new(372.4f, 294.4f),
            new(378.2f, 288.2f), new(383.3f, 280.5f), new(387.2f, 272f), new(379.7f, 274.8f), new(371f, 276f),
            new(367.8f, 263.8f), new(359f, 265f), new(355f, 250.4f), new(351.4f, 241.3f), new(347f, 232.8f),
            new(341.9f, 224.9f), new(336.2f, 217.5f), new(333.6f, 214.7f), new(327.3f, 210.1f), new(315f, 203f),
            new(296.9f, 195.8f), new(282.2f, 192.3f), new(266.7f, 190.4f), new(245.3f, 190.4f), new(224.8f, 193.3f),
            new(205.8f, 199.1f), new(192.8f, 205.2f), new(184.7f, 210.1f), new(173.6f, 218.6f), new(166.9f, 225.1f),
            new(160.9f, 232.1f), new(155.5f, 239.8f), new(150.7f, 248f), new(146.7f, 256.8f), new(143.5f, 266.1f),
            new(141f, 276f), new(132.3f, 274.8f), new(123.4f, 271.2f), new(116f, 266f),
        ];

        public static readonly Vector2[] EarLShadow =
        [
            new(107.3f, 192.7f), new(106f, 188f), new(98.5f, 188.9f), new(95.6f, 188.3f), new(92.3f, 186.7f),
            new(89.4f, 180.4f), new(88.1f, 173.3f), new(88f, 170f), new(91f, 172.4f), new(93.9f, 173.8f),
            new(96.8f, 174.1f), new(100.2f, 173.2f), new(102.6f, 171.4f), new(104.8f, 168.7f), new(108f, 162f),
            new(102.9f, 143.2f), new(101.3f, 134.8f), new(100.7f, 126.3f), new(101.7f, 117.2f), new(107.8f, 124.7f),
            new(115.5f, 132.5f), new(127.6f, 142.9f), new(132f, 146f), new(145.9f, 151f), new(159f, 157.1f),
            new(177.3f, 167.8f), new(188.5f, 175.9f), new(199f, 184.5f), new(207.2f, 192.1f), new(218f, 204f),
            new(148.5f, 267.5f), new(137f, 251.1f), new(127.7f, 235.6f), new(117f, 213.1f), new(110f, 192f),
        ];

        public static readonly Vector2[] EarLBase =
        [
            new(103.6f, 193f), new(101f, 184f), new(95.6f, 185f), new(90.9f, 184.4f), new(89f, 179.1f),
            new(88f, 171.7f), new(88f, 170f), new(91f, 172.4f), new(93.9f, 173.8f), new(96.8f, 174.1f),
            new(100.2f, 173.2f), new(102.6f, 171.4f), new(104.8f, 168.7f), new(108f, 162f), new(101.5f, 136.2f),
            new(100.7f, 127.7f), new(101.4f, 119f), new(108.4f, 126.4f), new(120.3f, 137f), new(132f, 146f),
            new(145.9f, 151f), new(159f, 157.1f), new(171.4f, 164f), new(183f, 171.7f), new(195.3f, 181.3f),
            new(213f, 200f), new(144.8f, 262.4f), new(132.1f, 243.3f), new(122.5f, 225.5f), new(115.1f, 208.3f),
            new(110f, 192f),
        ];

        public static readonly Vector2[] EarLTip =
        [
            new(156.6f, 155.9f), new(148.1f, 159.4f), new(141.8f, 160.7f), new(135.9f, 160.3f), new(130f, 158f),
            new(130.2f, 166.4f), new(128.1f, 174.2f), new(126.3f, 177.5f), new(123.2f, 181f), new(117.7f, 184.1f),
            new(112.7f, 185.5f), new(107.2f, 185.6f), new(102f, 184.1f), new(97f, 181f), new(97.6f, 186.4f),
            new(97.3f, 191.3f), new(93.1f, 187.7f), new(90.2f, 182.8f), new(88.5f, 176.3f), new(88f, 170f),
            new(91f, 172.4f), new(93.9f, 173.8f), new(96.8f, 174.1f), new(99.5f, 173.5f), new(102f, 171.9f),
            new(104.3f, 169.4f), new(108f, 162f), new(102.9f, 143.2f), new(101.1f, 133.4f), new(100.7f, 124.8f),
            new(102f, 116f), new(107.5f, 123.6f), new(113.6f, 130.6f), new(120.3f, 137f), new(127.6f, 142.9f),
            new(132f, 146f), new(145.9f, 151f),
        ];

        public static readonly Vector2[] EarLTipLit =
        [
            new(150.2f, 152.9f), new(143.3f, 155.7f), new(137f, 156.8f), new(131.3f, 156.2f), new(126f, 154f),
            new(126.3f, 160.6f), new(125.2f, 167.2f), new(123.1f, 172.2f), new(119.2f, 177f), new(112.9f, 180.4f),
            new(105.5f, 181.8f), new(99.4f, 180.7f), new(93f, 177f), new(93.6f, 182.4f), new(93.2f, 187.8f),
            new(91.2f, 184.9f), new(88.7f, 177.7f), new(88f, 170f), new(91f, 172.4f), new(93.9f, 173.8f),
            new(96.8f, 174.1f), new(99.5f, 173.5f), new(102f, 171.9f), new(104.3f, 169.4f), new(108f, 162f),
            new(102.9f, 143.2f), new(101.1f, 133.4f), new(100.7f, 124.8f), new(102f, 116f), new(107.5f, 123.6f),
            new(113.6f, 130.6f), new(126.5f, 142.1f), new(132f, 146f),
        ];

        public static readonly Vector2[] EarLIn =
        [
            new(164f, 254f), new(143f, 210.9f), new(132f, 184f), new(139.8f, 186.8f), new(148.5f, 187.6f),
            new(156.4f, 186f), new(164f, 182f), new(175.2f, 188.8f), new(186.7f, 197.2f), new(196.6f, 205.9f),
            new(206f, 216f),
        ];

        public static readonly Vector2[] EarLInLit =
        [
            new(160f, 250f), new(139f, 206.9f), new(128f, 180f), new(135.8f, 182.8f), new(144.5f, 183.6f),
            new(152.4f, 182f), new(160f, 178f), new(171.2f, 184.8f), new(182.7f, 193.2f), new(192.6f, 201.9f),
            new(202f, 212f),
        ];

        public static readonly Vector2[] EarLGlow =
        [
            new(172f, 236f), new(164.9f, 225.2f), new(158.8f, 213.8f), new(153.7f, 202f), new(150f, 190f),
            new(157.8f, 196.3f), new(161f, 197.6f), new(164f, 198f), new(162.8f, 189.6f), new(162.8f, 182.4f),
            new(163.9f, 175.5f), new(166f, 170f), new(172.6f, 182.1f), new(188f, 204f), new(189.8f, 208.5f),
            new(190.8f, 214f), new(190.6f, 219.4f), new(189.4f, 224.5f), new(187.2f, 229.3f), new(183.5f, 234.5f),
            new(180.1f, 237.6f), new(176.9f, 239f), new(174.1f, 238.4f),
        ];

        public static readonly Vector2[] EarLGlowLit =
        [
            new(169f, 233f), new(161.9f, 222.2f), new(155.8f, 210.8f), new(150.7f, 199f), new(147f, 187f),
            new(154.8f, 193.3f), new(158f, 194.6f), new(161f, 195f), new(159.8f, 186.6f), new(159.8f, 179.4f),
            new(160.9f, 172.5f), new(163f, 167f), new(169.6f, 179.1f), new(185f, 201f), new(186.8f, 205.5f),
            new(187.8f, 211f), new(187.6f, 216.4f), new(186.4f, 221.5f), new(184.2f, 226.3f), new(180.5f, 231.5f),
            new(177.1f, 234.6f), new(173.9f, 236f), new(171.1f, 235.4f),
        ];

        public static readonly Vector2[] PawLBase =
        [
            new(222.4f, 418.1f), new(225.8f, 424f), new(226.9f, 429.7f), new(226.1f, 437.7f), new(225f, 441f),
            new(223.8f, 441.6f), new(219.4f, 443.1f), new(214.4f, 443.8f), new(210f, 443.4f), new(205f, 442f),
            new(200.5f, 443.9f), new(196f, 444.5f), new(191.5f, 443.9f), new(187f, 442f), new(182.6f, 443.3f),
            new(178.3f, 443.8f), new(173.9f, 443.4f), new(169.3f, 442f), new(168.3f, 437.4f), new(168.1f, 432.7f),
            new(169.8f, 425.6f), new(172f, 421.9f), new(175f, 418.6f), new(181.8f, 414.3f), new(186.8f, 412.5f),
            new(192.6f, 411.4f), new(203.4f, 411.2f), new(209.3f, 412.1f), new(214.6f, 413.6f),
        ];

        public static readonly Vector2[] PawLLit =
        [
            new(220.6f, 416.7f), new(223.2f, 422.4f), new(224f, 428.3f), new(222.6f, 436.3f), new(222f, 438f),
            new(220.8f, 438.6f), new(216.4f, 440.1f), new(211.4f, 440.8f), new(207f, 440.4f), new(202f, 439f),
            new(198.1f, 440.7f), new(193.6f, 441.5f), new(189.1f, 441f), new(184f, 439f), new(176.5f, 440.7f),
            new(168.7f, 439.9f), new(168.2f, 431.2f), new(170.4f, 424.4f), new(175f, 418.6f), new(181.8f, 414.3f),
            new(186.8f, 412.5f), new(192.6f, 411.4f), new(203.4f, 411.2f), new(213f, 413f),
        ];

        public static readonly Vector2[] EarRShadow =
        [
            new(419.4f, 173.3f), new(416.8f, 180.9f), new(414.9f, 183.7f), new(411.9f, 186.5f), new(409.3f, 188f),
            new(405.5f, 188.9f), new(398f, 188f), new(392f, 206.7f), new(383f, 226.5f), new(371f, 247.1f),
            new(356f, 268f), new(290.2f, 207.8f), new(308f, 189f), new(326.2f, 173.8f), new(340.6f, 164f),
            new(353f, 157.1f), new(366.1f, 151f), new(380f, 146f), new(387.6f, 140.5f), new(394.6f, 134.4f),
            new(401f, 127.7f), new(407.2f, 120f), new(407.2f, 126.5f), new(406.3f, 133.6f), new(400f, 158f),
            new(403.7f, 165.4f), new(410f, 171.9f), new(414.5f, 174.1f),
        ];

        public static readonly Vector2[] EarRBase =
        [
            new(351.1f, 263.9f), new(366f, 243.1f), new(378f, 222.5f), new(387f, 202.7f), new(393f, 184f),
            new(399.5f, 185f), new(405.2f, 183.5f), new(409.9f, 179.7f), new(413.2f, 173.8f), new(409.4f, 171.4f),
            new(405.7f, 166.1f), new(402.8f, 165.2f), new(399.8f, 162.8f), new(397.2f, 159f), new(395f, 154f),
            new(401.7f, 126.9f), new(391.7f, 137f), new(380f, 146f), new(366.1f, 151f), new(353f, 157.1f),
            new(340.6f, 164f), new(329f, 171.7f), new(318.1f, 180.1f), new(308f, 189f), new(290f, 208f),
        ];

        public static readonly Vector2[] EarRTip =
        [
            new(355.4f, 155.9f), new(363.9f, 159.4f), new(370.2f, 160.7f), new(376.1f, 160.3f), new(382f, 158f),
            new(381.8f, 166.4f), new(383.9f, 174.2f), new(385.8f, 177.5f), new(388.8f, 181f), new(394.3f, 184.1f),
            new(399.3f, 185.5f), new(404.8f, 185.6f), new(410f, 184.1f), new(415f, 181f), new(414.4f, 186.4f),
            new(414.7f, 191.3f), new(418.9f, 187.7f), new(421.8f, 182.8f), new(423.5f, 176.3f), new(424f, 170f),
            new(421f, 172.4f), new(418.1f, 173.8f), new(415.2f, 174.1f), new(412.5f, 173.5f), new(410f, 171.9f),
            new(407.7f, 169.4f), new(404f, 162f), new(409.1f, 143.2f), new(410.9f, 133.4f), new(411.3f, 124.8f),
            new(410f, 116f), new(404.5f, 123.6f), new(398.4f, 130.6f), new(391.7f, 137f), new(384.4f, 142.9f),
            new(380f, 146f), new(366.1f, 151f),
        ];

        public static readonly Vector2[] EarRTipLit =
        [
            new(357.9f, 154.7f), new(363.2f, 156.3f), new(368.5f, 156.8f), new(373.4f, 156f), new(378f, 154f),
            new(377.7f, 159.7f), new(378.4f, 165.7f), new(380.2f, 170.9f), new(383.2f, 175.3f), new(386f, 178f),
            new(389.5f, 179.7f), new(397.7f, 181.7f), new(404.6f, 180.7f), new(411f, 177f), new(410.4f, 184.9f),
            new(412.4f, 192.3f), new(417.5f, 189.2f), new(421.3f, 183.9f), new(423.3f, 177.7f), new(424f, 170f),
            new(421f, 172.4f), new(418.1f, 173.8f), new(415.2f, 174.1f), new(412.5f, 173.5f), new(410f, 171.9f),
            new(407.7f, 169.4f), new(404f, 162f), new(409.1f, 143.2f), new(410.9f, 133.4f), new(411.3f, 124.8f),
            new(410f, 116f), new(404.5f, 123.6f), new(398.4f, 130.6f), new(391.7f, 137f), new(384.4f, 142.9f),
            new(380f, 146f), new(369.5f, 149.7f),
        ];

        public static readonly Vector2[] EarRIn =
        [
            new(348f, 254f), new(369f, 210.9f), new(380f, 184f), new(372.2f, 186.8f), new(363.5f, 187.6f),
            new(355.6f, 186f), new(348f, 182f), new(336.8f, 188.8f), new(325.3f, 197.2f), new(315.4f, 205.9f),
            new(306f, 216f),
        ];

        public static readonly Vector2[] EarRInLit =
        [
            new(344f, 250f), new(365f, 206.9f), new(376f, 180f), new(368.2f, 182.8f), new(359.5f, 183.6f),
            new(351.6f, 182f), new(344f, 178f), new(332.8f, 184.8f), new(321.3f, 193.2f), new(311.4f, 201.9f),
            new(302f, 212f),
        ];

        public static readonly Vector2[] EarRGlow =
        [
            new(340f, 236f), new(347.1f, 225.2f), new(353.3f, 213.8f), new(358.3f, 202f), new(362f, 190f),
            new(354.3f, 196.3f), new(351f, 197.6f), new(348f, 198f), new(349.2f, 189.6f), new(349.2f, 182.4f),
            new(348.1f, 175.5f), new(346f, 170f), new(339.4f, 182.1f), new(324f, 204f), new(322.2f, 208.5f),
            new(321.2f, 214f), new(321.4f, 219.4f), new(322.6f, 224.5f), new(324.8f, 229.3f), new(328.5f, 234.5f),
            new(331.9f, 237.6f), new(335.1f, 239f), new(337.9f, 238.4f),
        ];

        public static readonly Vector2[] EarRGlowLit =
        [
            new(337f, 233f), new(344.1f, 222.2f), new(350.3f, 210.8f), new(355.3f, 199f), new(359f, 187f),
            new(351.3f, 193.3f), new(348f, 194.6f), new(345f, 195f), new(346.2f, 186.6f), new(346.2f, 179.4f),
            new(345.1f, 172.5f), new(343f, 167f), new(336.4f, 179.1f), new(321f, 201f), new(319.2f, 205.5f),
            new(318.2f, 211f), new(318.4f, 216.4f), new(319.6f, 221.5f), new(321.8f, 226.3f), new(325.5f, 231.5f),
            new(328.9f, 234.6f), new(332.1f, 236f), new(334.9f, 235.4f),
        ];

        public static readonly Vector2[] PawRBase =
        [
            new(336.4f, 418.1f), new(339.8f, 424f), new(340.9f, 429.7f), new(340.1f, 437.7f), new(339f, 441f),
            new(337.8f, 441.6f), new(333.4f, 443.1f), new(328.4f, 443.8f), new(324f, 443.4f), new(319f, 442f),
            new(314.5f, 443.9f), new(310f, 444.5f), new(305.5f, 443.9f), new(301f, 442f), new(296.6f, 443.3f),
            new(292.3f, 443.8f), new(287.9f, 443.4f), new(283.3f, 442f), new(282.3f, 437.4f), new(282.1f, 432.7f),
            new(283.8f, 425.6f), new(286f, 421.9f), new(289f, 418.6f), new(295.8f, 414.3f), new(300.8f, 412.5f),
            new(306.6f, 411.4f), new(317.4f, 411.2f), new(323.3f, 412.1f), new(328.6f, 413.6f),
        ];

        public static readonly Vector2[] PawRLit =
        [
            new(334.6f, 416.7f), new(337.2f, 422.4f), new(338f, 428.3f), new(336.6f, 436.3f), new(336f, 438f),
            new(334.8f, 438.6f), new(330.4f, 440.1f), new(325.4f, 440.8f), new(321f, 440.4f), new(316f, 439f),
            new(312.1f, 440.7f), new(307.6f, 441.5f), new(303.1f, 441f), new(298f, 439f), new(290.5f, 440.7f),
            new(282.7f, 439.9f), new(282.2f, 431.2f), new(284.4f, 424.4f), new(289f, 418.6f), new(295.8f, 414.3f),
            new(300.8f, 412.5f), new(306.6f, 411.4f), new(317.4f, 411.2f), new(327f, 413f),
        ];

        public static readonly Vector2[] TailShadow =
        [
            new(447.4f, 244.4f), new(448.6f, 262.2f), new(454.3f, 289.3f), new(455.3f, 312.5f), new(454.3f, 332.8f),
            new(452f, 355f), new(453.8f, 359f), new(454.3f, 363f), new(453.3f, 367f), new(451f, 371f),
            new(452.8f, 382.5f), new(452.8f, 394.6f), new(450.3f, 406.4f), new(446f, 415f), new(447.1f, 420.2f),
            new(445.8f, 424.8f), new(443.7f, 427f), new(435.4f, 432.4f), new(428.2f, 435.9f), new(410.2f, 440.2f),
            new(394.3f, 442.5f), new(377.2f, 443.1f), new(359.7f, 442.4f), new(338.8f, 440.1f), new(319f, 436.4f),
            new(330f, 398f), new(358.3f, 386.3f), new(369.7f, 380.2f), new(378.6f, 374.3f), new(384f, 370f),
            new(391.5f, 357.9f), new(400.2f, 347.5f), new(408.4f, 340.6f), new(420.1f, 333.4f), new(425.7f, 327.2f),
            new(429f, 320.6f), new(431f, 312.9f), new(432.6f, 288.9f), new(435.3f, 273.8f), new(440f, 259.4f),
        ];

        public static readonly Vector2[] TailBase =
        [
            new(442.9f, 252.9f), new(444.8f, 265.1f), new(449f, 283f), new(450f, 294.5f), new(450.3f, 308.5f),
            new(449.3f, 328.8f), new(447f, 351f), new(448.8f, 355f), new(449.3f, 359f), new(448.3f, 363f),
            new(446f, 367f), new(447.8f, 378.5f), new(447.8f, 390.6f), new(445.3f, 402.4f), new(441f, 411f),
            new(442.1f, 416.2f), new(440.8f, 420.8f), new(438.7f, 423f), new(430.4f, 428.4f), new(423.2f, 431.9f),
            new(405.2f, 436.2f), new(392.6f, 438.1f), new(375.7f, 439.1f), new(358.2f, 438.7f), new(340.7f, 437.1f),
            new(319.8f, 433.7f), new(330f, 398f), new(358.3f, 386.3f), new(369.7f, 380.2f), new(378.6f, 374.3f),
            new(384f, 370f), new(391.5f, 357.9f), new(400.2f, 347.5f), new(408.4f, 340.6f), new(420.1f, 333.4f),
            new(425f, 328.2f), new(428.5f, 321.8f), new(431f, 312.9f), new(432.6f, 288.9f), new(434.8f, 276f),
            new(438.5f, 263.4f),
        ];

        public static readonly Vector2[] TailFlame =
        [
            new(459f, 364.8f), new(458f, 362f), new(452.4f, 370.8f), new(449.4f, 373.8f), new(446f, 376f),
            new(436f, 354f), new(430f, 361.5f), new(424f, 366f), new(424.4f, 349.1f), new(426f, 336f),
            new(421.5f, 332.2f), new(426.9f, 325.1f), new(430.4f, 315.5f), new(431.7f, 307.3f), new(433.1f, 284.5f),
            new(434.8f, 276f), new(437.7f, 265.5f), new(444.7f, 249.4f), new(454f, 234f), new(452.5f, 247.7f),
            new(452.8f, 260.3f), new(454.8f, 274.1f), new(459f, 292f), new(460.1f, 305.8f), new(459.8f, 331.2f),
            new(457f, 360f),
        ];

        public static readonly Vector2[] TailFlameLit =
        [
            new(458.5f, 371.6f), new(453f, 357f), new(447.4f, 365.8f), new(444.4f, 368.8f), new(441f, 371f),
            new(431f, 349f), new(425f, 356.5f), new(419f, 361f), new(419.3f, 345.1f), new(420.6f, 333f),
            new(426.3f, 326.2f), new(430.1f, 316.8f), new(431.7f, 307.3f), new(432.8f, 286.7f), new(435.8f, 271.7f),
            new(438.5f, 263.4f), new(442.7f, 253.3f), new(447.9f, 243.5f), new(454f, 234f), new(452.5f, 247.7f),
            new(452.8f, 260.3f), new(454.8f, 274.1f), new(459f, 292f), new(460.2f, 308.2f), new(459.8f, 331.2f),
            new(457f, 360f), new(459.2f, 366f),
        ];

        public static readonly Vector2[] TailCore =
        [
            new(432f, 352f), new(429.5f, 347.3f), new(427.9f, 341.1f), new(427.7f, 334.8f), new(428.8f, 328.5f),
            new(431.4f, 321.3f), new(436f, 314f), new(439.5f, 321.6f), new(441.6f, 323.4f), new(444f, 324f),
            new(443.5f, 312f), new(444.7f, 298f), new(447.5f, 284.3f), new(452f, 270f), new(456.9f, 287.1f),
            new(459.5f, 304.5f), new(459.9f, 321.2f), new(458f, 336f), new(454.3f, 344f), new(451.4f, 347.5f),
            new(448.1f, 350.2f), new(444.5f, 352.1f), new(439.7f, 353.2f), new(435.8f, 353f),
        ];

        public static readonly Vector2[] TailCoreLit =
        [
            new(423.8f, 329.8f), new(423.9f, 337.1f), new(425.5f, 343.3f), new(428f, 348f), new(431.8f, 349f),
            new(438.6f, 348.7f), new(444.1f, 346.2f), new(449.7f, 341f), new(453.2f, 334.5f), new(454.7f, 328.5f),
            new(455.6f, 321.1f), new(455.7f, 302.7f), new(452.9f, 283.1f), new(448f, 266f), new(443.5f, 280.3f),
            new(440.7f, 294f), new(439.5f, 308f), new(440f, 320f), new(437.6f, 319.4f), new(435.5f, 317.6f),
            new(432f, 310f), new(431.3f, 310.9f), new(428.5f, 321.8f),
        ];

        public static readonly Vector2[] Ruff =
        [
            new(208f, 386f), new(223f, 380.7f), new(238f, 377.4f), new(253f, 376f), new(268f, 376.6f),
            new(286f, 379.9f), new(304f, 386f), new(308.5f, 392.1f), new(309.4f, 394.9f), new(309.5f, 397.7f),
            new(308.1f, 401.5f), new(303.4f, 407.9f), new(300.7f, 410.1f), new(297.5f, 411.5f), new(291.4f, 411.9f),
            new(284f, 410f), new(277.8f, 414.9f), new(270.1f, 417.7f), new(263.8f, 417.9f), new(256f, 416f),
            new(249.2f, 417.8f), new(242.8f, 417.8f), new(235.1f, 415.3f), new(228f, 410f), new(222.4f, 411.6f),
            new(217.4f, 412f), new(213.2f, 411.1f), new(209.6f, 408.9f), new(203.9f, 401.5f), new(202.5f, 397.2f),
            new(203.5f, 392.1f),
        ];

        public static readonly Vector2[] RuffLit =
        [
            new(203f, 381f), new(218f, 375.7f), new(233f, 372.4f), new(248f, 371f), new(263f, 371.6f),
            new(281f, 374.9f), new(299f, 381f), new(303.5f, 387.1f), new(304.4f, 389.9f), new(304.5f, 392.7f),
            new(303.1f, 396.5f), new(298.4f, 402.9f), new(295.7f, 405.1f), new(292.5f, 406.5f), new(286.4f, 406.9f),
            new(279f, 405f), new(272.8f, 409.9f), new(265.1f, 412.7f), new(258.8f, 412.9f), new(251f, 411f),
            new(244.2f, 412.8f), new(237.8f, 412.8f), new(230.1f, 410.3f), new(223f, 405f), new(217.4f, 406.6f),
            new(212.4f, 407f), new(208.2f, 406.1f), new(204.6f, 403.9f), new(198.9f, 396.5f), new(197.5f, 392.2f),
            new(198.5f, 387.1f),
        ];

        public static readonly Vector2[] Body =
        [
            new(256f, 190f), new(234.9f, 191.5f), new(215.1f, 195.8f), new(197f, 203f), new(188.7f, 207.5f),
            new(180.9f, 212.8f), new(173.6f, 218.6f), new(166.9f, 225.1f), new(160.9f, 232.1f), new(155.5f, 239.8f),
            new(150.7f, 248f), new(146.7f, 256.8f), new(143.5f, 266.1f), new(141f, 276f), new(131.2f, 274.5f),
            new(122.3f, 270.6f), new(114f, 264.1f), new(108f, 256f), new(108.3f, 263.1f), new(109.6f, 272.1f),
            new(111.8f, 280.4f), new(114.9f, 288f), new(118.6f, 294.7f), new(122.9f, 300.5f), new(127.6f, 305.4f),
            new(134f, 310f), new(121.3f, 305.5f), new(112.6f, 300.8f), new(106.2f, 294.9f), new(102f, 288f),
            new(102.4f, 295.7f), new(104.2f, 305.4f), new(109.1f, 318.4f), new(116.2f, 329.2f), new(120.5f, 333.7f),
            new(126.7f, 338.5f), new(131.7f, 341.2f), new(137f, 343f), new(135.7f, 359.8f), new(136.5f, 375.4f),
            new(139.6f, 389.7f), new(143.7f, 400f), new(147.8f, 407.1f), new(152.8f, 413.6f), new(163.1f, 422.8f),
            new(170.3f, 427.3f), new(177.4f, 430.7f), new(195.3f, 436.6f), new(211.8f, 439.7f), new(232.1f, 441.5f),
            new(262f, 442f), new(285.8f, 441.1f), new(303f, 439.3f), new(319.4f, 435.9f), new(332.2f, 431.7f),
            new(344f, 426f), new(353.3f, 419.4f), new(360.9f, 411.5f), new(367f, 402.5f), new(371.5f, 392.4f),
            new(374.5f, 381.3f), new(376.1f, 369.3f), new(376.2f, 356.5f), new(375f, 343f), new(380.3f, 341.2f),
            new(385.3f, 338.5f), new(391.5f, 333.7f), new(395.8f, 329.2f), new(402.9f, 318.4f), new(407.8f, 305.4f),
            new(409.6f, 295.7f), new(410f, 288f), new(405.8f, 294.9f), new(399.4f, 300.8f), new(390.7f, 305.5f),
            new(378f, 310f), new(384.4f, 305.4f), new(389.1f, 300.5f), new(393.4f, 294.7f), new(397.1f, 288f),
            new(400.2f, 280.4f), new(402.4f, 272.1f), new(403.7f, 263.1f), new(404f, 256f), new(398f, 264.1f),
            new(389.7f, 270.6f), new(380.8f, 274.5f), new(371f, 276f), new(368.5f, 266.1f), new(365.3f, 256.8f),
            new(361.3f, 248f), new(356.5f, 239.8f), new(351.1f, 232.1f), new(345.1f, 225.1f), new(338.4f, 218.6f),
            new(331.1f, 212.8f), new(323.3f, 207.5f), new(315f, 203f), new(296.9f, 195.8f), new(277.1f, 191.5f),
        ];

        public static readonly Vector2[] EarL =
        [
            new(152f, 272f), new(137f, 251.1f), new(125f, 230.5f), new(116f, 210.7f), new(110f, 192f),
            new(103.5f, 193f), new(99.6f, 192.3f), new(96.9f, 191.1f), new(92.4f, 186.9f), new(89.4f, 180.4f),
            new(88f, 170f), new(91f, 172.4f), new(93.9f, 173.8f), new(96.8f, 174.1f), new(99.5f, 173.5f),
            new(102f, 171.9f), new(104.3f, 169.4f), new(108f, 162f), new(102.9f, 143.2f), new(101.1f, 133.4f),
            new(100.7f, 124.8f), new(102f, 116f), new(112.7f, 129.6f), new(119.3f, 136.2f), new(126.5f, 142.1f),
            new(132f, 146f), new(145.9f, 151f), new(159f, 157.1f), new(180.2f, 169.8f), new(191.2f, 178f),
            new(201.5f, 186.8f), new(211.1f, 196f), new(222f, 208f),
        ];

        public static readonly Vector2[] EarR =
        [
            new(360f, 272f), new(375f, 251.1f), new(387f, 230.5f), new(396f, 210.7f), new(402f, 192f),
            new(408.5f, 193f), new(412.4f, 192.3f), new(415.1f, 191.1f), new(419.6f, 186.9f), new(422.6f, 180.4f),
            new(424f, 170f), new(421f, 172.4f), new(418.1f, 173.8f), new(415.2f, 174.1f), new(412.5f, 173.5f),
            new(410f, 171.9f), new(407.7f, 169.4f), new(404f, 162f), new(409.1f, 143.2f), new(410.9f, 133.4f),
            new(411.3f, 124.8f), new(410f, 116f), new(399.3f, 129.6f), new(392.7f, 136.2f), new(385.5f, 142.1f),
            new(380f, 146f), new(366.1f, 151f), new(353f, 157.1f), new(331.8f, 169.8f), new(320.8f, 178f),
            new(310.5f, 186.8f), new(300.9f, 196f), new(290f, 208f),
        ];

        public static readonly Vector2[] Tail =
        [
            new(330f, 398f), new(358.3f, 386.3f), new(369.7f, 380.2f), new(378.6f, 374.3f), new(384f, 370f),
            new(391.5f, 357.9f), new(400.2f, 347.5f), new(408.4f, 340.6f), new(420.1f, 333.4f), new(424.3f, 329.2f),
            new(428f, 322.9f), new(430.7f, 314.2f), new(431.8f, 305.9f), new(432.8f, 286.7f), new(434.3f, 278.1f),
            new(437.1f, 267.6f), new(443.7f, 251.3f), new(454f, 234f), new(452.5f, 245.8f), new(452.6f, 258.5f),
            new(454.5f, 272.4f), new(459f, 292f), new(460.1f, 305.8f), new(460.2f, 319.8f), new(459.3f, 337.8f),
            new(457f, 360f), new(458.8f, 364f), new(459.3f, 368f), new(458.3f, 372f), new(456f, 376f),
            new(457.8f, 387.5f), new(457.8f, 399.6f), new(455.3f, 411.4f), new(451f, 420f), new(452.1f, 425.7f),
            new(450.5f, 430.2f), new(448.3f, 432.3f), new(439.8f, 437.8f), new(432.5f, 441.1f), new(412.1f, 445.8f),
            new(395.9f, 447.7f), new(378.8f, 448.1f), new(357.7f, 446.8f), new(337.1f, 444f), new(318f, 440f),
        ];

        public static readonly Vector2[] PawL =
        [
            new(170f, 444f), new(168.5f, 439f), new(168f, 434.3f), new(168.4f, 429.8f), new(170.4f, 424.4f),
            new(173.9f, 419.7f), new(177.4f, 416.7f), new(181.8f, 414.3f), new(186.8f, 412.5f), new(194.6f, 411.2f),
            new(201.2f, 411f), new(207.4f, 411.7f), new(214.6f, 413.6f), new(219.2f, 415.8f), new(224.1f, 419.7f),
            new(226.9f, 423.1f), new(229.2f, 428.4f), new(229.9f, 435.8f), new(228.6f, 442.3f), new(228f, 444f),
            new(223f, 445.9f), new(215.5f, 446.7f), new(208f, 445f), new(203.5f, 446.9f), new(198.4f, 447.5f),
            new(194.5f, 446.9f), new(190f, 445f), new(184.4f, 446.5f), new(178.1f, 446.6f),
        ];

        public static readonly Vector2[] PawR =
        [
            new(342f, 444f), new(343.5f, 439f), new(344f, 434.3f), new(343.6f, 429.8f), new(341.6f, 424.4f),
            new(338.1f, 419.7f), new(334.6f, 416.7f), new(330.2f, 414.3f), new(325.2f, 412.5f), new(317.4f, 411.2f),
            new(310.8f, 411f), new(304.6f, 411.7f), new(297.4f, 413.6f), new(292.8f, 415.8f), new(287.9f, 419.7f),
            new(285.1f, 423.1f), new(282.8f, 428.4f), new(282.1f, 435.8f), new(283.4f, 442.3f), new(284f, 444f),
            new(289f, 445.9f), new(296.5f, 446.7f), new(304f, 445f), new(308.5f, 446.9f), new(313.6f, 447.5f),
            new(317.5f, 446.9f), new(322f, 445f), new(327.6f, 446.5f), new(333.9f, 446.6f),
        ];

        public static readonly Vector2[] EarHi =
        [
            new(124f, 240f), new(116f, 224f), new(112f, 210f), new(110f, 196f),
        ];

        public static readonly Vector2[] EarTipHi =
        [
            new(108f, 172f), new(106f, 156f), new(106f, 142f), new(108f, 130f),
        ];

        public static readonly Vector2[] TailHi0 =
        [
            new(352f, 390f), new(366f, 384f), new(378f, 376f), new(386f, 366f),
        ];

        public static readonly Vector2[] TailHi1 =
        [
            new(396f, 350f), new(402f, 344f), new(406f, 342f), new(412f, 340f),
        ];

        public static readonly Vector2[] TailFur0 =
        [
            new(362f, 422f), new(380f, 416f), new(396f, 416f), new(408f, 420f),
        ];

        public static readonly Vector2[] TailFur1 =
        [
            new(378f, 436f), new(392f, 432f), new(404f, 433f), new(414f, 436f),
        ];
    }
}
