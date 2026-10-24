namespace AetherOS.PetKit.Rendering.LineArt;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

using Dalamud.Bindings.ImGui;

using static AetherOS.PetKit.Rendering.LineArt.LineShell;

/// <summary>
/// The Nuzzle, drawn: the base kit of the kit family, a fox-cat kit sitting face-on with two big
/// drawn ears, a plume tail curled round its right side, a chest ruff and two round front paws.
/// Its idle is the tail's slow sway, with one ear flick per breath.
///
/// <para>Every path is the approved concept's (<c>kits/kit.svg</c>), kept as SVG path text in that
/// file's 512-unit sketch space so the two can be diffed, and mapped into the cell by
/// <see cref="U(Vector2)"/>. The six evolutions share the body, face, paws, nubs and sizes here;
/// keep this structure when a sibling copies it.</para>
///
/// <para>Channels: Sx/Sy/Dy the body; <see cref="Ch.Lean"/> tilts the whole body about the sole;
/// <see cref="Ch.Sink"/> settles the face inside it; <see cref="Ch.Fin"/> spreads both ears
/// (positive droops them outward) and <see cref="Ch.Rock"/> flicks the right one;
/// <see cref="Ch.Phase"/> is the tail's sway, sized by <see cref="Ch.Amp"/> and offset by
/// <see cref="Ch.Sway"/>. Ears and tail read the trim pose, so they trail the body.</para>
/// </summary>
public static class NuzzleLineArt
{
    public const float Cell = 384f;

    public const float CX = 192f;

    private const float Sole = 309f;

    /// <summary>Sketch units to cell units.</summary>
    private const float S = 0.75f;

    private const float SketchCx = 256f;

    private const float SketchGround = 440f;

    private const string BodyD = "M 256 190 C 198 190 152 222 141 276 Q 133 291 117 301 Q 129 309 135 313 Q 126 327 120 336 Q 131 339 137 343 C 132 380 141 410 168 426 C 192 440 224 442 256 442 C 288 442 320 440 344 426 C 371 410 380 380 375 343 Q 381 339 392 336 Q 386 327 377 313 Q 383 309 395 301 Q 379 291 371 276 C 360 222 314 190 256 190 Z";

    private const string BodyRimD = "M 366 300 C 372 344 364 388 330 418";

    private const string BodyGlossD = "M 166 252 C 176 226 202 204 234 198";

    private const string EarD = "M 152 272 C 128 238 108 200 105 162 Q 103 140 124 144 C 162 154 196 178 222 208 Z";

    private const string EarInD = "M 163 254 C 147 222 133 192 126 168 Q 124 159 133 162 C 160 172 186 192 206 216 Z";

    private const string EarTuftD = "M 206 218 Q 186 200 166 194 Q 182 191 192 194 Q 180 180 163 172 Q 186 173 200 190 Q 206 200 214 206 Z";

    private const string TailD = "M 330 398 C 356 382 384 378 404 382 C 418 384 422 374 421 360 Q 428 363 432 349 Q 438 358 446 345 Q 450 356 456 356 Q 452 366 458 375 C 463 406 450 438 418 446 C 388 452 350 448 318 440 Z";

    private const string TailTipD = "M 396 330 L 406 380 Q 418 383 416 395 Q 426 391 430 403 Q 440 397 444 409 Q 454 403 464 411 L 480 440 L 480 330 Z";

    private const string TailGlossD = "M 352 392 C 370 382 390 378 406 378";

    private const string TailFurAD = "M 362 420 C 380 414 396 414 408 418";

    private const string TailFurBD = "M 378 434 C 392 430 404 431 414 434";

    private const string RuffD = "M 208 386 Q 256 366 304 386 Q 314 396 306 404 Q 300 416 284 410 Q 272 422 256 416 Q 240 422 228 410 Q 212 416 206 404 Q 198 396 208 386 Z";

    private const string PawD = "M 170 444 C 163 426 175 411 199 411 C 223 411 235 426 228 444 Q 218 449 208 445 Q 199 450 190 445 Q 180 449 170 444 Z";

    private const string ToeAD = "M 190 432 L 189 441";

    private const string ToeBD = "M 208 432 L 209 441";

    private static readonly Seg[] Body = Parse(BodyD);

    private static readonly Seg[] BodyRim = Parse(BodyRimD);

    private static readonly Seg[] BodyGloss = Parse(BodyGlossD);

    private static readonly Seg[][] Ear = [Parse(EarD), Parse(EarD, mirror: true)];

    private static readonly Seg[][] EarIn = [Parse(EarInD), Parse(EarInD, mirror: true)];

    private static readonly Seg[][] EarTuft = [Parse(EarTuftD), Parse(EarTuftD, mirror: true)];

    private static readonly Seg[] Tail = Parse(TailD);

    private static readonly Seg[] TailTip = Parse(TailTipD);

    private static readonly Seg[] TailGloss = Parse(TailGlossD);

    private static readonly Seg[] TailFurA = Parse(TailFurAD);

    private static readonly Seg[] TailFurB = Parse(TailFurBD);

    private static readonly Seg[] Ruff = Parse(RuffD);

    private static readonly Seg[][] Paw = [Parse(PawD), Parse(PawD, mirror: true)];

    private static readonly Seg[][] ToeA = [Parse(ToeAD), Parse(ToeAD, mirror: true)];

    private static readonly Seg[][] ToeB = [Parse(ToeBD), Parse(ToeBD, mirror: true)];

    /// <summary>Each ear turns about the middle of its root, which the body covers.</summary>
    private static readonly Vector2 EarPivot = new(187f, 240f);

    private static readonly Vector2 TailPivot = new(330f, 420f);

    private static readonly Vector2 CrownHi = new(250f, 206f);

    private static readonly Vector2 FlankHi = new(160f, 276f);

    private static readonly Vector2 NubC = new(139f, 356f);

    private const float NubR = 15f;

    private static readonly float NubX = U(NubC).X;

    private static readonly float NubY = U(NubC).Y;

    /// <summary>The top of the crown, and the height the lean tilts over.</summary>
    private static readonly float Crown = U(SketchCx, 190f).Y;

    private static readonly float Tall = Sole - Crown;

    /// <summary>The concept's face group is <c>translate(256 300) scale(0.9)</c>; in the cell that
    /// is a centre at y 204 and a face scale of 0.675.</summary>
    private static readonly float HeadCY = U(SketchCx, 300f).Y;

    private const float FaceK = 0.9f * S;

    private static readonly float EyeY = HeadCY;

    private static readonly float MouthY = HeadCY + (67f * FaceK);

    private const float CheekDx = 98f * FaceK;

    private static readonly float CheekY = HeadCY + (44f * FaceK);

    private const float CheekRx = 19f * FaceK;

    private const float CheekRy = 12f * FaceK;

    /// <summary>How far above the eyes the <c>face</c> anchor sits: glasses hang from it.</summary>
    private const float FaceLift = 42f;

    private static readonly EyeRig Rig = new(
        Dx: 43f * FaceK, Y: HeadCY, Rx: 25.3f, Ry: 31.7f,
        PupilRx: 17.5f, PupilRy: 23f, RingW: 8.5f, PupilOut: 3.7f,
        BigDx: 7.9f, BigDy: 12.9f, BigR: 6.8f,
        SmallDx: 6.4f, SmallDy: 10.6f, SmallR: 3.4f,
        ShutBow: 15.6f, LashW: 9.5f);

    /// <summary>The body's ink in cell units; the concept's 13 at sketch scale.</summary>
    public static float InkWidth { get; set; } = 10f;

    private const float EarInk = 7.5f;

    private const float TailInk = 7.5f;

    private const float PawInk = 6f;

    private const float NubInk = 9f;

    private const float CoreV = 0.46f;

    private const float AccShadeV = 0.86f;

    /// <summary>One sway per 3.4 s, the concept's SMIL period, as a beat rate.</summary>
    private const float TailRate = 1f / 3.4f;

    /// <summary>A little over the concept's sway so it reads at pet size.</summary>
    private const float TailReach = 1.3f;

    /// <summary>Soft fur: a little give, and ears and tail that arrive late.</summary>
    public static readonly Material Stuff = new(Springiness: 0.25f, TrimLag: 0.5f);

    /// <summary>Sketch units of control polygon per curve sample. Spreading samples by length keeps a
    /// fill's centroid in the mass rather than among the tail's notches, where it falls outside the
    /// shape and <see cref="LineCanvas.FillInPoly"/> drops the layer.</summary>
    private const float StepLen = 8f;

    private const int MinSteps = 3;

    private const int MaxSteps = 12;

    private static readonly Vector2[] BodyCell = new Vector2[CountOf(Body)];

    private static readonly Vector2[] BodyScreen = new Vector2[BodyCell.Length];

    private static readonly Vector2[] EarCell = new Vector2[CountOf(Ear[0])];

    private static readonly Vector2[] EarScreen = new Vector2[EarCell.Length];

    private static readonly Vector2[] TailCell = new Vector2[CountOf(Tail)];

    private static readonly Vector2[] TailScreen = new Vector2[TailCell.Length];

    private static readonly Vector2[] PawCell = new Vector2[CountOf(Paw[0])];

    private static readonly Vector2[] PawScreen = new Vector2[PawCell.Length];

    private static readonly Vector2[] Scratch = new Vector2[256];

    private enum Op : byte
    {
        M,
        L,
        C,
        Q,
    }

    private readonly record struct Seg(Op Op, Vector2 A, Vector2 B, Vector2 C, int N);

    private static Key K(
        float sx, float sy, float dy, float sink, float lean, float fin, float rock, float sway, float amp,
        EyeState eye, bool blush = false)
    {
        var c = Neutral();
        c[(int)Ch.Sx] = sx;
        c[(int)Ch.Sy] = sy;
        c[(int)Ch.Dy] = dy;
        c[(int)Ch.Sink] = sink;
        c[(int)Ch.Lean] = lean;
        c[(int)Ch.Fin] = fin;
        c[(int)Ch.Rock] = rock;
        c[(int)Ch.Sway] = sway;
        c[(int)Ch.Amp] = amp;
        c[(int)Ch.Spin] = TailRate;
        return new Key(c, eye, blush);
    }

    // sx, sy, dy, sink, lean, fin, rock, sway, amp, eye, blush
    private static readonly Key[] Poses =
    [
        // idle 0-15, 5 fps, loop: one breath, the ears lifting on the in-breath, one flick of the right ear
        K(1.000f, 1.000f, 0.0f, 0f, 0f, 0.0f, 0f, 0f, 1f, Open),
        K(0.998f, 1.003f, -0.6f, 0f, 0f, -0.6f, 0f, 0f, 1f, Open),
        K(0.996f, 1.006f, -1.1f, 0f, 0f, -1.1f, 0f, 0f, 1f, Open),
        K(0.994f, 1.007f, -1.4f, 0f, 0f, -1.4f, 0f, 0f, 1f, Open),
        K(0.994f, 1.008f, -1.5f, 0f, 0f, -1.5f, 0f, 0f, 1f, Open),
        K(0.994f, 1.007f, -1.4f, 0f, 0f, -1.4f, 0f, 0f, 1f, Open),
        K(0.996f, 1.006f, -1.1f, 0f, 0f, -1.1f, 0f, 0f, 1f, Open),
        K(0.998f, 1.003f, -0.6f, 0f, 0f, -0.6f, 0f, 0f, 1f, Open),
        K(1.000f, 1.000f, 0.0f, 0f, 0f, 0.0f, 0f, 0f, 1f, Open),
        K(1.002f, 0.997f, 0.6f, 0f, 0f, 0.6f, 0f, 0f, 1f, Open),
        K(1.004f, 0.994f, 1.1f, 0f, 0f, 1.1f, 10f, 0f, 1f, Open),
        K(1.006f, 0.993f, 1.4f, 0f, 0f, 1.4f, -3f, 0f, 1f, Open),
        K(1.006f, 0.992f, 1.5f, 0f, 0f, 1.5f, 1f, 0f, 1f, Open),
        K(1.006f, 0.993f, 1.4f, 0f, 0f, 1.4f, 0f, 0f, 1f, Open),
        K(1.004f, 0.994f, 1.1f, 0f, 0f, 1.1f, 0f, 0f, 1f, Open),
        K(1.002f, 0.997f, 0.6f, 0f, 0f, 0.6f, 0f, 0f, 1f, Open),

        // blink 16-18
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, Open),
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, Shut),
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, HalfShut),

        // boop 19-24, 12 fps: the ears pin back under the squash and spring up on the rebound
        K(0.970f, 1.030f, -1f, -1f, 0f, -4f, 0f, 0f, 1f, Wide),
        K(1.090f, 0.910f, 4f, 3f, -3f, 12f, 0f, 3f, 1f, Wide),
        K(1.110f, 0.890f, 5f, 4f, -4f, 16f, 0f, 4f, 1f, Squint),
        K(0.940f, 1.070f, -4f, -2f, 3f, -8f, 0f, -3f, 1f, Wide),
        K(1.030f, 0.980f, 1f, 1f, -1f, 3f, 0f, 1f, 1f, Open),
        K(1.000f, 1.000f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, Happy, true),

        // nap 25-30, 6 fps, loop: curled low, ears drooped, the tail barely moving
        K(1.030f, 0.970f, 3.0f, 2.0f, 0.0f, 12f, 0f, 4f, 0.3f, Shut, true),
        K(1.036f, 0.964f, 3.5f, 2.4f, 0.3f, 13f, 0f, 4f, 0.3f, Shut, true),
        K(1.040f, 0.960f, 3.8f, 2.7f, 0.5f, 14f, 0f, 4f, 0.3f, Shut, true),
        K(1.036f, 0.964f, 3.6f, 2.5f, 0.3f, 13.5f, 0f, 4f, 0.3f, Shut, true),
        K(1.033f, 0.967f, 3.3f, 2.2f, 0.0f, 12.5f, 0f, 4f, 0.3f, Shut, true),
        K(1.030f, 0.970f, 3.1f, 2.0f, -0.2f, 12f, 0f, 4f, 0.3f, Shut, true),

        // hop 31-40, 12 fps: the ears and tail trail the body both ways
        K(1.060f, 0.940f, 3f, 1.5f, 0f, 3f, 0f, 0f, 1f, Open),
        K(1.120f, 0.880f, 6f, 3f, 0f, 6f, 0f, 2f, 1f, Open),
        K(0.940f, 1.090f, -8f, -2.5f, 0f, 12f, 0f, 8f, 1f, Wide),
        K(0.920f, 1.120f, -26f, -3.5f, 0f, 10f, 0f, 6f, 1f, Wide),
        K(0.940f, 1.080f, -34f, -3f, 0f, 2f, 0f, 0f, 1f, Open),
        K(0.960f, 1.050f, -26f, -2f, 0f, -8f, 0f, -6f, 1f, Open),
        K(0.980f, 1.020f, -10f, -1f, 0f, -10f, 0f, -8f, 1f, Wide),
        K(1.140f, 0.870f, 6f, 3.5f, 0f, 14f, 0f, 8f, 1f, Squint),
        K(0.970f, 1.050f, -4f, -1.5f, 0f, -3f, 0f, -2f, 1f, Open),
        K(1.000f, 1.000f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, Open),

        // 41-45: the rest-registered eye rungs
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, ThreeQ),
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, HalfShut),
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, Quarter),
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, Drowsy),
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, Heavy),
    ];

    public static Channels WithAmbient(Channels target, int[] frames, float beat, out bool clipDrives, out float driven)
        => LineShell.WithAmbient(target, Poses, frames, beat, out clipDrives, out driven);

    public static Channels PoseAt(int prev, int cell, int next, int after, float phase)
        => LineShell.PoseAt(Poses, prev, cell, next, after, phase);

    public static (EyeState Eye, float Blush) FaceAt(int cell, int next, float phase)
        => (LineShell.EyeAt(Poses, cell, next, phase), LineShell.BlushAt(Poses, cell, next, phase));

    /// <summary>The body's squash about the sole, then lift.</summary>
    public static LinePose Posed(Channels c) =>
        new(c[(int)Ch.Sx], c[(int)Ch.Sy], c[(int)Ch.Dy], CX, Sole);

    /// <summary>The body's whole transform: the pose, then a tilt that leaves the sole in place and
    /// moves the crown by <c>lean</c>, because head and body are one mass.</summary>
    private readonly record struct Xf(LinePose Q, float Lean)
    {
        public Vector2 P(Vector2 cell) => this.Q.Pt2(cell) + new Vector2(this.Lean * (Sole - cell.Y) / Tall, 0f);
    }

    /// <summary>The face: carried by the body at its centre, settled by <see cref="Ch.Sink"/>,
    /// taking half the squash so it stays readable.</summary>
    private readonly record struct FaceXf(Vector2 At, float Ex, float Ey)
    {
        public Vector2 P(Vector2 cell) =>
            new(this.At.X + ((cell.X - CX) * this.Ex), this.At.Y + ((cell.Y - HeadCY) * this.Ey));
    }

    private static Xf Body0(Channels c) => new(Posed(c), c[(int)Ch.Lean]);

    private static FaceXf Face(Xf xf, Channels c) =>
        new(xf.P(new Vector2(CX, HeadCY)) + new Vector2(0f, c[(int)Ch.Sink]), xf.Q.Ex, xf.Q.Ey);

    /// <summary>A part placed on the body: shifted and turned in sketch space, then mapped and posed.</summary>
    private readonly struct Place
    {
        private readonly Xf xf;
        private readonly Vector2 pivot;
        private readonly float degrees;
        private readonly float cos;
        private readonly float sin;
        private readonly Vector2 shift;

        public Place(Xf xf, Vector2 pivot, float degrees, Vector2 shift)
        {
            this.xf = xf;
            this.pivot = pivot;
            this.degrees = degrees;
            var a = degrees * MathF.PI / 180f;
            this.cos = MathF.Cos(a);
            this.sin = MathF.Sin(a);
            this.shift = shift;
        }

        public Place Shifted(float dx, float dy) =>
            new(this.xf, this.pivot, this.degrees, new Vector2(dx, dy));

        public Vector2 Of(Vector2 p)
        {
            var d = p + this.shift - this.pivot;
            var turned = this.pivot + new Vector2((d.X * this.cos) - (d.Y * this.sin), (d.X * this.sin) + (d.Y * this.cos));
            return this.xf.P(U(turned));
        }
    }

    /// <summary>Sketch space to cell space.</summary>
    private static Vector2 U(Vector2 p) => new(CX + ((p.X - SketchCx) * S), Sole + ((p.Y - SketchGround) * S));

    private static Vector2 U(float x, float y) => U(new Vector2(x, y));

    public static Vector2 Anchor0(string name) => name switch
    {
        "head" => new Vector2(CX, 130f),
        "face" => new Vector2(CX, EyeY - FaceLift),
        "body" => new Vector2(CX, U(SketchCx, 380f).Y),
        "handL" => new Vector2(NubX, NubY),
        "handR" => new Vector2((2f * CX) - NubX, NubY),
        "mouth" => new Vector2(CX, MouthY),
        "earL" => U(168f, 222f),
        "earR" => U((2f * SketchCx) - 168f, 222f),
        "tail" => U(170f, 400f),
        _ => new Vector2(CX, U(SketchCx, 380f).Y),
    };

    public static Vector2 Pin(string name, PinKind kind, Vector2 rest, Channels c)
    {
        var xf = Body0(c);
        if (kind == PinKind.Hand)
        {
            return xf.Q.Pt2(Anchor0(name));
        }

        if (kind == PinKind.Face)
        {
            return Face(xf, c).P(rest);
        }

        return xf.P(rest);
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
        var xf = Body0(ch);
        var q = xf.Q;
        var face = Face(xf, ch);
        c.Begin(dl, bottomCentre, displaySize, Cell, outer, flip);

        var core = Tint(body, CoreV);
        var shadow = Tint(body, Shadow);
        var fill = Tint(body, Base);
        var light = Tint(body, Rim);
        var high = Mix(light, Spark, 0.6f);
        var accShade = Tint(accent, AccShadeV);
        var accFill = Tint(accent, AccBase);
        var accLight = Mix(accent, Spark, 0.45f);

        var tailAt = new Place(xf, TailPivot, TailAngle(trimCh), Vector2.Zero);
        Shaded(c, Tail, tailAt, TailCell, TailScreen, core, shadow, 5f, fill, new Vector2(10f, 9f));
        Layer(c, TailTip, tailAt, TailScreen, accShade);
        Layer(c, TailTip, tailAt.Shifted(-5f, -6f), TailScreen, accLight);
        Streak(c, TailGloss, tailAt, light with { W = light.W * 0.9f }, 7f * S);
        Ink(c, TailCell, ink, TailInk);
        Streak(c, TailFurA, tailAt, ink with { W = ink.W * 0.25f }, 4f * S);
        Streak(c, TailFurB, tailAt, ink with { W = ink.W * 0.25f }, 4f * S);

        for (var i = 0; i < 2; i++)
        {
            var side = i == 0 ? -1f : 1f;
            var pivot = new Vector2(SketchCx + (side * (SketchCx - EarPivot.X)), EarPivot.Y);
            var at = new Place(xf, pivot, EarAngle(trimCh, side), Vector2.Zero);
            Shaded(c, Ear[i], at, EarCell, EarScreen, core, shadow, 4f, fill, new Vector2(9f, 8f));
            Layer(c, EarIn[i], at, EarScreen, accShade);
            Layer(c, EarIn[i], at.Shifted(-4f, -4f), EarScreen, accFill);
            Layer(c, EarTuft[i], at, EarScreen, high);
            Ink(c, EarCell, ink, EarInk);
        }

        DrawNubs(c, q, CX, NubX, NubY, NubR, NubInk, body, ink, fill: true);

        var bodyAt = new Place(xf, Vector2.Zero, 0f, Vector2.Zero);
        Shaded(c, Body, bodyAt, BodyCell, BodyScreen, core, shadow, 5f, fill, new Vector2(12f, 11f));
        Streak(c, BodyRim, bodyAt, light with { W = light.W * 0.75f }, 4f * S);
        Streak(c, BodyGloss, bodyAt, light, 11f * S);
        c.Ellipse(bodyAt.Of(CrownHi), 9f * S * q.Sx, 5f * S * q.Sy, high);
        c.Ellipse(bodyAt.Of(FlankHi), 4f * S * q.Sx, 4f * S * q.Sy, high);
        Ink(c, BodyCell, ink, InkWidth);

        Layer(c, Ruff, bodyAt, BodyScreen, accShade);
        Layer(c, Ruff, bodyAt.Shifted(-5f, -5f), BodyScreen, accLight);
        Streak(c, Ruff, bodyAt, Mix(accShade, accLight, 0.5f), 1.2f);

        for (var i = 0; i < 2; i++)
        {
            Shaded(c, Paw[i], bodyAt, PawCell, PawScreen, shadow, fill, 3f, light, new Vector2(6f, 6f));
            Ink(c, PawCell, ink, PawInk);
            Streak(c, ToeA[i], bodyAt, ink with { W = ink.W * 0.4f }, 4f * S);
            Streak(c, ToeB[i], bodyAt, ink with { W = ink.W * 0.4f }, 4f * S);
        }

        var cheek = Mix(accFill, LineShell.Blush, 0.5f) with { W = 0.85f };
        for (var side = -1; side <= 1; side += 2)
        {
            var at = face.P(new Vector2(CX + (side * CheekDx), CheekY));
            c.Ellipse(at, CheekRx * face.Ex, CheekRy * face.Ey, cheek);
            if (blush > 0f)
            {
                c.Ellipse(at, CheekRx * 1.1f * face.Ex, CheekRy * 1.15f * face.Ey, BlushTint(blush));
            }
        }

        DrawEyes(
            c, Rig, eye,
            side => face.P(new Vector2(CX + (side * Rig.Dx), EyeY)),
            face.Ex, face.Ey, eyeTint, ink);

        DrawNubs(c, q, CX, NubX, NubY, NubR, NubInk, body, ink, fill: false, insideBody: p => LineCanvas.InPoly(p, BodyCell));
    }

    /// <summary>Right ear positive, left mirrored: a positive spread droops both tips outward.</summary>
    private static float EarAngle(Channels c, float side) =>
        (side * c[(int)Ch.Fin]) + (side > 0f ? c[(int)Ch.Rock] : 0f);

    private static float TailAngle(Channels c) =>
        (TailWave(c[(int)Ch.Phase]) * TailReach * MathF.Max(0f, c[(int)Ch.Amp])) + c[(int)Ch.Sway];

    /// <summary>The concept's SMIL sway: 0, -5, 0, 3, 0 degrees at 0, 0.3, 0.55, 0.8, 1, eased.</summary>
    private static float TailWave(float u)
    {
        var t = u - MathF.Floor(u);
        if (t < 0.30f)
        {
            return Ease(0f, -5f, t / 0.30f);
        }

        if (t < 0.55f)
        {
            return Ease(-5f, 0f, (t - 0.30f) / 0.25f);
        }

        if (t < 0.80f)
        {
            return Ease(0f, 3f, (t - 0.55f) / 0.25f);
        }

        return Ease(3f, 0f, (t - 0.80f) / 0.20f);
    }

    private static float Ease(float a, float b, float t)
    {
        var u = Math.Clamp(t, 0f, 1f);
        return a + ((b - a) * u * u * (3f - (2f * u)));
    }

    /// <summary>The concept's material: a core fill, a shadow copy shifted up-left, a base copy
    /// shifted further, both clipped to the shape. The outline is the caller's, after any extras.</summary>
    private static void Shaded(
        LineCanvas c, Seg[] path, Place at, Vector2[] cell, Vector2[] screen,
        Vector4 coreTone, Vector4 shadowTone, float shadowShift, Vector4 litTone, Vector2 litShift)
    {
        Sample(path, at, cell);
        for (var i = 0; i < cell.Length; i++)
        {
            screen[i] = c.To(cell[i]);
        }

        Trace(c, cell, cell.Length);
        c.Fill(coreTone);
        Layer(c, path, at.Shifted(-shadowShift, -shadowShift), screen, shadowTone);
        Layer(c, path, at.Shifted(-litShift.X, -litShift.Y), screen, litTone);
    }

    private static void Layer(LineCanvas c, Seg[] path, Place at, Vector2[] clip, Vector4 tone)
    {
        var n = Sample(path, at, Scratch);
        Trace(c, Scratch, n);
        c.FillInPoly(clip, tone);
    }

    private static void Streak(LineCanvas c, Seg[] path, Place at, Vector4 colour, float width)
    {
        var n = Sample(path, at, Scratch);
        Trace(c, Scratch, n);
        c.Stroke(colour, width, closed: false);
    }

    private static void Ink(LineCanvas c, Vector2[] cell, Vector4 ink, float width)
    {
        Trace(c, cell, cell.Length);
        c.Stroke(ink, width);
    }

    private static void Trace(LineCanvas c, Vector2[] pts, int n)
    {
        c.MoveTo(pts[0]);
        for (var i = 1; i < n; i++)
        {
            c.LineTo(pts[i]);
        }
    }

    private static int CountOf(Seg[] path)
    {
        var n = 0;
        foreach (var s in path)
        {
            n += s.N;
        }

        return n;
    }

    /// <summary>Samples a parsed path into cell points; returns how many it wrote.</summary>
    private static int Sample(Seg[] path, Place at, Vector2[] into)
    {
        var k = 0;
        var from = Vector2.Zero;
        foreach (var s in path)
        {
            switch (s.Op)
            {
                case Op.M:
                case Op.L:
                    into[k] = at.Of(s.A);
                    k++;
                    from = s.A;
                    break;
                case Op.C:
                    for (var i = 1; i <= s.N; i++)
                    {
                        var t = (float)i / s.N;
                        var u = 1f - t;
                        into[k] = at.Of((from * (u * u * u)) + (s.A * (3f * u * u * t)) + (s.B * (3f * u * t * t)) + (s.C * (t * t * t)));
                        k++;
                    }

                    from = s.C;
                    break;
                default:
                    for (var i = 1; i <= s.N; i++)
                    {
                        var t = (float)i / s.N;
                        var u = 1f - t;
                        into[k] = at.Of((from * (u * u)) + (s.A * (2f * u * t)) + (s.B * (t * t)));
                        k++;
                    }

                    from = s.B;
                    break;
            }
        }

        return k;
    }

    /// <summary>Parses the absolute M/L/C/Q/Z path text the concept is written in, optionally
    /// mirrored about the sketch's centre line.</summary>
    private static Seg[] Parse(string d, bool mirror = false)
    {
        var tok = d.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var segs = new List<Seg>();
        var i = 0;
        var last = Vector2.Zero;

        Vector2 Pt()
        {
            var x = float.Parse(tok[i], CultureInfo.InvariantCulture);
            var y = float.Parse(tok[i + 1], CultureInfo.InvariantCulture);
            i += 2;
            return new Vector2(mirror ? (2f * SketchCx) - x : x, y);
        }

        while (i < tok.Length)
        {
            var op = tok[i];
            i++;
            switch (op)
            {
                case "M":
                    last = Pt();
                    segs.Add(new Seg(Op.M, last, default, default, 1));
                    break;
                case "L":
                    last = Pt();
                    segs.Add(new Seg(Op.L, last, default, default, 1));
                    break;
                case "C":
                    {
                        var a = Pt();
                        var b = Pt();
                        var e = Pt();
                        var len = Vector2.Distance(last, a) + Vector2.Distance(a, b) + Vector2.Distance(b, e);
                        segs.Add(new Seg(Op.C, a, b, e, StepsFor(len)));
                        last = e;
                        break;
                    }

                case "Q":
                    {
                        var a = Pt();
                        var e = Pt();
                        segs.Add(new Seg(Op.Q, a, e, default, StepsFor(Vector2.Distance(last, a) + Vector2.Distance(a, e))));
                        last = e;
                        break;
                    }

                case "Z":
                    break;
                default:
                    throw new FormatException($"Unsupported path command '{op}'.");
            }
        }

        return segs.ToArray();
    }

    private static int StepsFor(float length) => Math.Clamp((int)MathF.Round(length / StepLen), MinSteps, MaxSteps);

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
