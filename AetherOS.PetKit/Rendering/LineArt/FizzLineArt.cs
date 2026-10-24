namespace AetherOS.PetKit.Rendering.LineArt;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

using Dalamud.Bindings.ImGui;

using static AetherOS.PetKit.Rendering.LineArt.LineShell;

/// <summary>
/// The Fizz, drawn: the kit family's Lightning evolution. The base kit's body, face, paws and nubs
/// with three static spikes on each shoulder, tall zigzag-notched ears with a bolt for an inner ear,
/// bolt stripes on brow and flanks, and a low spiked tail with a sawtooth tip. Its idle is the
/// concept's double outward ear flick every three seconds, over the base kit's breath.
///
/// <para>Every path is the approved concept's (<c>kits/lightning.svg</c>), kept as SVG path text in
/// that file's 512-unit sketch space so the two can be diffed, and mapped into the cell by
/// <see cref="U(Vector2)"/>. The body, face, paws and nubs follow <see cref="NuzzleLineArt"/>. The
/// notched ears, the spiked tail and the stripes are not star-shaped, so a fan cannot fill them:
/// their tones are cut once into convex pieces in sketch space, and the pose only moves points.</para>
///
/// <para>Channels: the base kit's, with <see cref="Ch.Fin"/> read from the body pose so the flick
/// stays a snap, and <see cref="Ch.Blur"/> as a static crackle round the ears and shoulders.</para>
/// </summary>
public static class FizzLineArt
{
    public const float Cell = 384f;

    public const float CX = 192f;

    private const float Sole = 309f;

    /// <summary>Sketch units to cell units.</summary>
    private const float S = 0.75f;

    private const float SketchCx = 256f;

    private const float SketchGround = 440f;

    private const string BodyD = "M 256 190 C 198 190 152 222 141 276 L 108 266 L 136 290 L 96 304 L 134 318 L 110 336 L 137 343 C 132 380 141 410 168 426 C 192 440 224 442 256 442 C 288 442 320 440 344 426 C 371 410 380 380 375 343 L 402 336 L 378 318 L 416 304 L 376 290 L 404 266 L 371 276 C 360 222 314 190 256 190 Z";

    private const string BodyRimD = "M 366 300 C 372 344 364 388 330 418";

    private const string BodyGlossD = "M 166 252 C 176 226 202 204 234 198";

    private const string MarksD = "M 132 232 L 178 224 L 170 236 L 216 212 L 178 252 L 184 242 L 136 266 Z M 380 232 L 334 224 L 342 236 L 296 212 L 334 252 L 328 242 L 376 266 Z M 124 386 L 168 382 L 160 394 L 200 390 L 162 414 L 168 404 L 124 416 Z M 388 386 L 344 382 L 352 394 L 312 390 L 350 414 L 344 404 L 388 416 Z";

    private const string MarkGlintD = "M 146 234 L 176 228";

    private const string EarD = "M 152 272 L 124 226 L 138 224 L 112 170 L 126 168 L 94 100 C 114 110 134 122 152 134 L 148 150 C 178 166 206 186 222 208 Z";

    private const string EarInD = "M 166 258 L 140 222 L 153 220 L 128 175 L 141 173 L 112 124 L 134 138 L 146 146 L 144 158 L 176 178 L 194 194 L 206 214 Z";

    private const string EarTuftD = "M 208 220 L 172 202 L 190 198 L 166 180 L 198 190 L 214 206 Z";

    private const string TailD = "M 330 396 C 350 380 372 370 390 364 L 406 340 L 408 360 L 430 334 L 430 354 L 456 310 L 450 336 L 464 332 L 458 354 C 466 398 450 436 418 446 C 388 452 350 448 318 440 Z";

    private const string TailTipD = "M 404 290 L 412 372 L 428 364 L 426 384 L 444 378 L 442 398 L 474 392 L 474 290 Z";

    private const string TailGlossD = "M 350 390 C 364 381 378 375 390 372";

    private const string TailFurAD = "M 362 422 L 378 416 L 390 420 L 404 414";

    private const string TailFurBD = "M 376 436 L 392 432 L 410 434";

    private const string RuffD = "M 208 386 Q 256 366 304 386 L 312 400 L 296 402 L 290 416 L 272 408 L 256 420 L 240 408 L 222 416 L 216 402 L 200 400 Z";

    private const string PawD = "M 170 444 C 163 426 175 411 199 411 C 223 411 235 426 228 444 Q 218 449 208 445 Q 199 450 190 445 Q 180 449 170 444 Z";

    private const string ToeAD = "M 190 432 L 189 441";

    private const string ToeBD = "M 208 432 L 209 441";

    /// <summary>Static sparks for the crackle, left side; the right is their mirror.</summary>
    private const string SparkAD = "M 90 126 L 76 138 L 88 142 L 72 156";

    private const string SparkBD = "M 82 318 L 68 326 L 80 332 L 64 346";

    private const int Steps = 10;

    private static readonly Seg[] Body = Parse(BodyD);

    private static readonly Seg[] BodyRim = Parse(BodyRimD);

    private static readonly Seg[] BodyGloss = Parse(BodyGlossD);

    private static readonly Seg[] MarkGlint = Parse(MarkGlintD);

    private static readonly Seg[][] Ear = [Parse(EarD), Parse(EarD, mirror: true)];

    private static readonly Seg[] Tail = Parse(TailD);

    private static readonly Seg[] TailGloss = Parse(TailGlossD);

    private static readonly Seg[] TailFurA = Parse(TailFurAD);

    private static readonly Seg[] TailFurB = Parse(TailFurBD);

    private static readonly Seg[] Ruff = Parse(RuffD);

    private static readonly Seg[][] Paw = [Parse(PawD), Parse(PawD, mirror: true)];

    private static readonly Seg[][] ToeA = [Parse(ToeAD), Parse(ToeAD, mirror: true)];

    private static readonly Seg[][] ToeB = [Parse(ToeBD), Parse(ToeBD, mirror: true)];

    private static readonly Seg[][] Sparks =
    [
        Parse(SparkAD), Parse(SparkAD, mirror: true), Parse(SparkBD), Parse(SparkBD, mirror: true),
    ];

    private static readonly Vector2[][] BodySolid = Solid(Body);

    private static readonly Vector2[][] MarkCore = And(Solid(Parse(MarksD)), BodySolid);

    private static readonly Vector2[][] MarkShade = And(MarkCore, Moved(BodySolid, -5f, -5f));

    private static readonly Vector2[][] MarkLit = And(MarkCore, Moved(BodySolid, -12f, -11f));

    private static readonly Tones[] Ears = [EarTones(false), EarTones(true)];

    private static readonly Vector2[][] TailCore = Solid(Tail);

    private static readonly Vector2[][] TailShade = And(TailCore, Moved(TailCore, -5f, -5f));

    private static readonly Vector2[][] TailLit = And(TailCore, Moved(TailCore, -10f, -9f));

    private static readonly Vector2[][] TipShade = And(Solid(Parse(TailTipD)), TailCore);

    private static readonly Vector2[][] TipLit = And(Moved(Solid(Parse(TailTipD)), -5f, -5f), TailCore);

    /// <summary>The concept's ear pivot: each ear turns about its buried root.</summary>
    private static readonly Vector2 EarPivot = new(180f, 236f);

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

    private const float SparkInk = 7f;

    private const float CoreV = 0.46f;

    private const float AccShadeV = 0.86f;

    private const float AccCoreV = 0.68f;

    /// <summary>One idle loop per 3 s, the concept's SMIL period, as a beat rate.</summary>
    private const float TailRate = 1f / 3f;

    private const float TailReach = 1.3f;

    /// <summary>How far a piece of a cut tone is pushed out, in screen pixels, so two pieces meet
    /// with an overlap rather than a hairline of the tone beneath.</summary>
    private const float SeamPx = 0.6f;

    /// <summary>Soft fur like the base kit; the ears read the body pose, not the trim, so the flick
    /// stays sharp.</summary>
    public static readonly Material Stuff = new(Springiness: 0.25f, TrimLag: 0.5f);

    private static readonly Vector2[] BodyCell = new Vector2[CountOf(Body)];

    private static readonly Vector2[] BodyScreen = new Vector2[BodyCell.Length];

    private static readonly Vector2[] EarCell = new Vector2[CountOf(Ear[0])];

    private static readonly Vector2[] TailCell = new Vector2[CountOf(Tail)];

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

    private readonly record struct Seg(Op Op, Vector2 A, Vector2 B, Vector2 C);

    /// <summary>One ear's tones as convex pieces: its own fill, the two shifted copies clipped to it,
    /// the bolt inner ear in two tones and the tuft.</summary>
    private sealed record Tones(
        Vector2[][] Core, Vector2[][] Shade, Vector2[][] Lit, Vector2[][] InShade, Vector2[][] InLit, Vector2[][] Tuft);

    private static Key K(
        float sx, float sy, float dy, float sink, float lean, float fin, float rock, float sway, float amp, float spark,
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
        c[(int)Ch.Blur] = spark;
        c[(int)Ch.Spin] = TailRate;
        return new Key(c, eye, blush);
    }

    // sx, sy, dy, sink, lean, fin, rock, sway, amp, spark, eye, blush
    private static readonly Key[] Poses =
    [
        // idle 0-15, 16 cells over 3 s, loop: the base kit's breath, and the double flick at 1.1 and 1.5 s
        K(1.000f, 1.000f, 0.0f, 0f, 0f, 0.0f, 0f, 0f, 0.5f, 0f, Open),
        K(0.998f, 1.003f, -0.6f, 0f, 0f, -0.6f, 0f, 0f, 0.5f, 0f, Open),
        K(0.996f, 1.006f, -1.1f, 0f, 0f, -1.1f, 0f, 0f, 0.5f, 0f, Open),
        K(0.994f, 1.007f, -1.4f, 0f, 0f, -1.4f, 0f, 0f, 0.5f, 0f, Open),
        K(0.994f, 1.008f, -1.5f, 0f, 0f, -1.5f, 0f, 0f, 0.5f, 0f, Open),
        K(0.994f, 1.007f, -1.4f, 0f, 0f, -1.4f, 0f, 0f, 0.5f, 0f, Open),
        K(0.995f, 1.006f, -1.3f, 0f, 0f, 7.0f, 0f, -1f, 0.5f, 0.4f, Open),
        K(0.998f, 1.003f, -0.6f, 0f, 0f, -1.4f, 0f, 0f, 0.5f, 0f, Open),
        K(1.000f, 1.000f, -0.2f, 0f, 0f, 4.8f, 0f, -0.6f, 0.5f, 0.2f, Open),
        K(1.002f, 0.997f, 0.6f, 0f, 0f, 0.3f, 0f, 0f, 0.5f, 0f, Open),
        K(1.004f, 0.994f, 1.1f, 0f, 0f, 1.1f, 0f, 0f, 0.5f, 0f, Open),
        K(1.006f, 0.993f, 1.4f, 0f, 0f, 1.4f, 0f, 0f, 0.5f, 0f, Open),
        K(1.006f, 0.992f, 1.5f, 0f, 0f, 1.5f, 0f, 0f, 0.5f, 0f, Open),
        K(1.006f, 0.993f, 1.4f, 0f, 0f, 1.4f, 0f, 0f, 0.5f, 0f, Open),
        K(1.004f, 0.994f, 1.1f, 0f, 0f, 1.1f, 0f, 0f, 0.5f, 0f, Open),
        K(1.002f, 0.997f, 0.6f, 0f, 0f, 0.6f, 0f, 0f, 0.5f, 0f, Open),

        // blink 16-18
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0.5f, 0f, Open),
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0.5f, 0f, Shut),
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0.5f, 0f, HalfShut),

        // boop 19-24, 12 fps: a static jolt, the ears snapping wide and the fur crackling
        K(0.970f, 1.030f, -1f, -1f, 0f, -4f, 0f, -2f, 0.5f, 0.3f, Wide),
        K(1.090f, 0.910f, 4f, 3f, -3f, 14f, 0f, 4f, 0.5f, 1f, Wide),
        K(1.110f, 0.890f, 5f, 4f, -4f, 18f, 0f, 5f, 0.5f, 0.8f, Squint),
        K(0.940f, 1.070f, -4f, -2f, 3f, -6f, 0f, -4f, 0.5f, 0.3f, Wide),
        K(1.030f, 0.980f, 1f, 1f, -1f, 3f, 0f, 1f, 0.5f, 0f, Open),
        K(1.000f, 1.000f, 0f, 0f, 0f, 0f, 0f, 0f, 0.5f, 0f, Happy, true),

        // nap 25-30, 6 fps, loop: curled low, ears drooped, the tail barely moving
        K(1.030f, 0.970f, 3.0f, 2.0f, 0.0f, 12f, 0f, 4f, 0.3f, 0f, Shut, true),
        K(1.036f, 0.964f, 3.5f, 2.4f, 0.3f, 13f, 0f, 4f, 0.3f, 0f, Shut, true),
        K(1.040f, 0.960f, 3.8f, 2.7f, 0.5f, 14f, 0f, 4f, 0.3f, 0f, Shut, true),
        K(1.036f, 0.964f, 3.6f, 2.5f, 0.3f, 13.5f, 0f, 4f, 0.3f, 0f, Shut, true),
        K(1.033f, 0.967f, 3.3f, 2.2f, 0.0f, 12.5f, 0f, 4f, 0.3f, 0f, Shut, true),
        K(1.030f, 0.970f, 3.1f, 2.0f, -0.2f, 12f, 0f, 4f, 0.3f, 0f, Shut, true),

        // hop 31-40, 12 fps: a charged spring, crackling at take-off and landing
        K(1.060f, 0.940f, 3f, 1.5f, 0f, 3f, 0f, 0f, 0.5f, 0f, Open),
        K(1.120f, 0.880f, 6f, 3f, 0f, 6f, 0f, 2f, 0.5f, 0.3f, Squint),
        K(0.940f, 1.090f, -8f, -2.5f, 0f, 12f, 0f, 8f, 0.5f, 0.7f, Wide),
        K(0.920f, 1.120f, -26f, -3.5f, 0f, 10f, 0f, 6f, 0.5f, 0.2f, Wide),
        K(0.940f, 1.080f, -34f, -3f, 0f, 2f, 0f, 0f, 0.5f, 0f, Open),
        K(0.960f, 1.050f, -26f, -2f, 0f, -8f, 0f, -6f, 0.5f, 0f, Open),
        K(0.980f, 1.020f, -10f, -1f, 0f, -10f, 0f, -8f, 0.5f, 0f, Wide),
        K(1.140f, 0.870f, 6f, 3.5f, 0f, 14f, 0f, 8f, 0.5f, 0.8f, Squint),
        K(0.970f, 1.050f, -4f, -1.5f, 0f, -3f, 0f, -2f, 0.5f, 0.2f, Open),
        K(1.000f, 1.000f, 0f, 0f, 0f, 0f, 0f, 0f, 0.5f, 0f, Open),

        // 41-45: the rest-registered eye rungs
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0.5f, 0f, ThreeQ),
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0.5f, 0f, HalfShut),
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0.5f, 0f, Quarter),
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0.5f, 0f, Drowsy),
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0.5f, 0f, Heavy),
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
        "tail" => U(170f, 410f),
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
        var grow = SeamPx / MathF.Max(0.01f, c.Scale * S);

        var core = Tint(body, CoreV);
        var shadow = Tint(body, Shadow);
        var fill = Tint(body, Base);
        var light = Tint(body, Rim);
        var high = Mix(light, Spark, 0.6f);
        var accCore = Tint(accent, AccCoreV);
        var accShade = Tint(accent, AccShadeV);
        var accFill = Tint(accent, AccBase);
        var accLight = Mix(accent, Spark, 0.45f);
        var crackle = Math.Clamp(ch[(int)Ch.Blur], 0f, 1f);

        var tailAt = new Place(xf, TailPivot, TailAngle(trimCh), Vector2.Zero);
        Pieces(c, TailCore, tailAt, core, grow);
        Pieces(c, TailShade, tailAt, shadow, grow);
        Pieces(c, TailLit, tailAt, fill, grow);
        Pieces(c, TipShade, tailAt, accShade, grow);
        Pieces(c, TipLit, tailAt, accFill, grow);
        Streak(c, TailGloss, tailAt, light with { W = light.W * 0.9f }, 7f * S);
        Sample(Tail, tailAt, TailCell);
        Ink(c, TailCell, ink, TailInk);
        Streak(c, TailFurA, tailAt, ink with { W = ink.W * 0.25f }, 4f * S);
        Streak(c, TailFurB, tailAt, ink with { W = ink.W * 0.25f }, 4f * S);

        for (var i = 0; i < 2; i++)
        {
            var side = i == 0 ? -1f : 1f;
            var pivot = new Vector2(SketchCx + (side * (SketchCx - EarPivot.X)), EarPivot.Y);
            var at = new Place(xf, pivot, EarAngle(ch, side), Vector2.Zero);
            var t = Ears[i];
            Pieces(c, t.Core, at, core, grow);
            Pieces(c, t.Shade, at, shadow, grow);
            Pieces(c, t.Lit, at, fill, grow);
            Pieces(c, t.InShade, at, accShade, grow);
            Pieces(c, t.InLit, at, accFill, grow);
            Pieces(c, t.Tuft, at, high, grow);
            Sample(Ear[i], at, EarCell);
            Ink(c, EarCell, ink, EarInk);
            Crackle(c, Sparks[i], at, ink, accLight, crackle);
        }

        DrawNubs(c, q, CX, NubX, NubY, NubR, NubInk, body, ink, fill: true);

        var bodyAt = new Place(xf, Vector2.Zero, 0f, Vector2.Zero);
        Shaded(c, Body, bodyAt, BodyCell, BodyScreen, core, shadow, 5f, fill, new Vector2(12f, 11f));
        Streak(c, BodyRim, bodyAt, light with { W = light.W * 0.75f }, 4f * S);
        Streak(c, BodyGloss, bodyAt, light, 11f * S);
        Pieces(c, MarkCore, bodyAt, accCore, grow);
        Pieces(c, MarkShade, bodyAt, accShade, grow);
        Pieces(c, MarkLit, bodyAt, accFill, grow);
        Streak(c, MarkGlint, bodyAt, accLight, 3f * S);
        c.Ellipse(bodyAt.Of(CrownHi), 9f * S * q.Sx, 5f * S * q.Sy, high);
        c.Ellipse(bodyAt.Of(FlankHi), 4f * S * q.Sx, 4f * S * q.Sy, high);
        Ink(c, BodyCell, ink, InkWidth);

        Layer(c, Ruff, bodyAt, BodyScreen, accShade);
        Layer(c, Ruff, bodyAt.Shifted(-5f, -5f), BodyScreen, accLight);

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

        Crackle(c, Sparks[2], bodyAt, ink, accLight, crackle);
        Crackle(c, Sparks[3], bodyAt, ink, accLight, crackle);
    }

    private static void Crackle(LineCanvas c, Seg[] spark, Place at, Vector4 ink, Vector4 glow, float amount)
    {
        if (amount <= 0.02f)
        {
            return;
        }

        Streak(c, spark, at, ink with { W = ink.W * amount }, SparkInk);
        Streak(c, spark, at, glow with { W = glow.W * amount }, SparkInk * 0.4f);
    }

    /// <summary>Right ear positive, left mirrored: a positive spread flicks both tips outward.</summary>
    private static float EarAngle(Channels c, float side) =>
        (side * c[(int)Ch.Fin]) + (side > 0f ? c[(int)Ch.Rock] : 0f);

    private static float TailAngle(Channels c) =>
        (TailWave(c[(int)Ch.Phase]) * TailReach * MathF.Max(0f, c[(int)Ch.Amp])) + c[(int)Ch.Sway];

    /// <summary>The base kit's SMIL sway: 0, -5, 0, 3, 0 degrees at 0, 0.3, 0.55, 0.8, 1, eased.</summary>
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

    /// <summary>Fills convex pieces, each nudged out from its own centre by <paramref name="grow"/>
    /// sketch units.</summary>
    private static void Pieces(LineCanvas c, Vector2[][] region, Place at, Vector4 tone, float grow)
    {
        foreach (var piece in region)
        {
            var mid = Vector2.Zero;
            foreach (var p in piece)
            {
                mid += p;
            }

            mid /= piece.Length;
            for (var i = 0; i < piece.Length; i++)
            {
                var d = piece[i] - mid;
                var len = d.Length();
                var p = len > 1e-4f ? piece[i] + (d * (grow / len)) : piece[i];
                if (i == 0)
                {
                    c.MoveTo(at.Of(p));
                }
                else
                {
                    c.LineTo(at.Of(p));
                }
            }

            c.Fill(tone);
        }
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
            n += s.Op is Op.C or Op.Q ? Steps : 1;
        }

        return n;
    }

    /// <summary>Samples a parsed path into cell points; returns how many it wrote.</summary>
    private static int Sample(Seg[] path, Place at, Vector2[] into)
    {
        var n = Walk(path, into);
        for (var i = 0; i < n; i++)
        {
            into[i] = at.Of(into[i]);
        }

        return n;
    }

    /// <summary>Samples a parsed path in sketch space; returns how many points it wrote.</summary>
    private static int Walk(Seg[] path, Vector2[] into)
    {
        var k = 0;
        var from = Vector2.Zero;
        foreach (var s in path)
        {
            switch (s.Op)
            {
                case Op.M:
                case Op.L:
                    into[k] = s.A;
                    k++;
                    from = s.A;
                    break;
                case Op.C:
                    for (var i = 1; i <= Steps; i++)
                    {
                        var t = (float)i / Steps;
                        var u = 1f - t;
                        into[k] = (from * (u * u * u)) + (s.A * (3f * u * u * t)) + (s.B * (3f * u * t * t)) + (s.C * (t * t * t));
                        k++;
                    }

                    from = s.C;
                    break;
                default:
                    for (var i = 1; i <= Steps; i++)
                    {
                        var t = (float)i / Steps;
                        var u = 1f - t;
                        into[k] = (from * (u * u)) + (s.A * (2f * u * t)) + (s.B * (t * t));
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
                    segs.Add(new Seg(Op.M, Pt(), default, default));
                    break;
                case "L":
                    segs.Add(new Seg(Op.L, Pt(), default, default));
                    break;
                case "C":
                    {
                        var a = Pt();
                        var b = Pt();
                        segs.Add(new Seg(Op.C, a, b, Pt()));
                        break;
                    }

                case "Q":
                    {
                        var a = Pt();
                        segs.Add(new Seg(Op.Q, a, Pt(), default));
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

    private static Tones EarTones(bool mirror)
    {
        var ear = Solid(Parse(EarD, mirror));
        var inner = Solid(Parse(EarInD, mirror));
        return new Tones(
            ear,
            And(ear, Moved(ear, -4f, -4f)),
            And(ear, Moved(ear, -9f, -8f)),
            And(inner, ear),
            And(Moved(inner, -4f, -4f), ear),
            And(Solid(Parse(EarTuftD, mirror)), ear));
    }

    /// <summary>A closed path (one or more subpaths) cut into convex pieces in sketch space: ear
    /// clipping, then neighbouring triangles joined while the union stays convex.</summary>
    private static Vector2[][] Solid(Seg[] path)
    {
        var pieces = new List<Vector2[]>();
        var start = 0;
        for (var i = 1; i <= path.Length; i++)
        {
            if (i < path.Length && path[i].Op != Op.M)
            {
                continue;
            }

            var run = path[start..i];
            start = i;
            var raw = new Vector2[CountOf(run)];
            var n = Walk(run, raw);
            var v = new List<Vector2>(n);
            for (var k = 0; k < n; k++)
            {
                if (v.Count == 0 || Vector2.DistanceSquared(v[^1], raw[k]) > 1e-4f)
                {
                    v.Add(raw[k]);
                }
            }

            if (v.Count > 1 && Vector2.DistanceSquared(v[0], v[^1]) <= 1e-4f)
            {
                v.RemoveAt(v.Count - 1);
            }

            if (Area(v) < 0f)
            {
                v.Reverse();
            }

            var parts = Triangulate(v);
            Join(parts, v);
            foreach (var part in parts)
            {
                var poly = new Vector2[part.Count];
                for (var k = 0; k < part.Count; k++)
                {
                    poly[k] = v[part[k]];
                }

                pieces.Add(poly);
            }
        }

        return pieces.ToArray();
    }

    private static List<List<int>> Triangulate(List<Vector2> v)
    {
        var idx = new List<int>(v.Count);
        for (var i = 0; i < v.Count; i++)
        {
            idx.Add(i);
        }

        var tris = new List<List<int>>();
        while (idx.Count > 3)
        {
            var n = idx.Count;
            var cut = -1;
            for (var k = 0; k < n && cut < 0; k++)
            {
                var ia = idx[(k + n - 1) % n];
                var ib = idx[k];
                var ic = idx[(k + 1) % n];
                if (Cross(v[ib] - v[ia], v[ic] - v[ib]) <= 1e-6f)
                {
                    continue;
                }

                var empty = true;
                for (var m = 0; m < n && empty; m++)
                {
                    var im = idx[m];
                    if (im != ia && im != ib && im != ic && InTri(v[im], v[ia], v[ib], v[ic]))
                    {
                        empty = false;
                    }
                }

                if (empty)
                {
                    cut = k;
                }
            }

            if (cut < 0)
            {
                cut = 0;
            }

            var tri = new List<int> { idx[(cut + n - 1) % n], idx[cut], idx[(cut + 1) % n] };
            if (Cross(v[tri[1]] - v[tri[0]], v[tri[2]] - v[tri[1]]) > 1e-6f)
            {
                tris.Add(tri);
            }

            idx.RemoveAt(cut);
        }

        if (idx.Count == 3 && Cross(v[idx[1]] - v[idx[0]], v[idx[2]] - v[idx[1]]) > 1e-6f)
        {
            tris.Add(idx);
        }

        return tris;
    }

    /// <summary>Hertel-Mehlhorn: joins two pieces across a shared edge whenever the result is still
    /// convex, so a shape draws as a handful of fans rather than a triangle per sample.</summary>
    private static void Join(List<List<int>> parts, List<Vector2> v)
    {
        for (var i = 0; i < parts.Count; i++)
        {
            for (var j = i + 1; j < parts.Count; j++)
            {
                if (TryJoin(parts[i], parts[j], v, out var joined))
                {
                    parts[i] = joined;
                    parts.RemoveAt(j);
                    j = i;
                }
            }
        }
    }

    private static bool TryJoin(List<int> p, List<int> q, List<Vector2> v, out List<int> joined)
    {
        joined = p;
        for (var a = 0; a < p.Count; a++)
        {
            var u = p[a];
            var w = p[(a + 1) % p.Count];
            for (var b = 0; b < q.Count; b++)
            {
                if (q[b] != w || q[(b + 1) % q.Count] != u)
                {
                    continue;
                }

                var merged = new List<int>(p.Count + q.Count - 2);
                for (var t = 0; t < p.Count; t++)
                {
                    merged.Add(p[(a + 1 + t) % p.Count]);
                }

                for (var t = 2; t < q.Count; t++)
                {
                    merged.Add(q[(b + t) % q.Count]);
                }

                for (var t = 0; t < merged.Count; t++)
                {
                    var p0 = v[merged[t]];
                    var p1 = v[merged[(t + 1) % merged.Count]];
                    var p2 = v[merged[(t + 2) % merged.Count]];
                    if (Cross(p1 - p0, p2 - p1) < -1e-4f)
                    {
                        return false;
                    }
                }

                joined = merged;
                return true;
            }
        }

        return false;
    }

    /// <summary>Every overlap of a piece of <paramref name="a"/> with a piece of <paramref name="b"/>:
    /// convex against convex, so Sutherland-Hodgman is exact.</summary>
    private static Vector2[][] And(Vector2[][] a, Vector2[][] b)
    {
        var outp = new List<Vector2[]>();
        foreach (var pa in a)
        {
            var (aMin, aMax) = Box(pa);
            foreach (var pb in b)
            {
                var (bMin, bMax) = Box(pb);
                if (aMax.X < bMin.X || bMax.X < aMin.X || aMax.Y < bMin.Y || bMax.Y < aMin.Y)
                {
                    continue;
                }

                var cut = Clip(pa, pb);
                if (cut.Count >= 3 && Area(cut) > 0.05f)
                {
                    outp.Add(cut.ToArray());
                }
            }
        }

        return outp.ToArray();
    }

    private static List<Vector2> Clip(Vector2[] subject, Vector2[] window)
    {
        var list = new List<Vector2>(subject);
        for (var e = 0; e < window.Length && list.Count > 0; e++)
        {
            var a = window[e];
            var edge = window[(e + 1) % window.Length] - a;
            var input = list.ToArray();
            list.Clear();
            for (var i = 0; i < input.Length; i++)
            {
                var p = input[i];
                var r = input[(i + 1) % input.Length];
                var fp = Cross(edge, p - a);
                var fr = Cross(edge, r - a);
                if (fp >= 0f)
                {
                    list.Add(p);
                }

                if ((fp >= 0f) != (fr >= 0f))
                {
                    list.Add(p + ((r - p) * (fp / (fp - fr))));
                }
            }
        }

        return list;
    }

    private static Vector2[][] Moved(Vector2[][] region, float dx, float dy)
    {
        var d = new Vector2(dx, dy);
        var outp = new Vector2[region.Length][];
        for (var i = 0; i < region.Length; i++)
        {
            outp[i] = new Vector2[region[i].Length];
            for (var k = 0; k < region[i].Length; k++)
            {
                outp[i][k] = region[i][k] + d;
            }
        }

        return outp;
    }

    private static (Vector2 Min, Vector2 Max) Box(Vector2[] poly)
    {
        var min = poly[0];
        var max = poly[0];
        foreach (var p in poly)
        {
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }

        return (min, max);
    }

    private static float Area(IReadOnlyList<Vector2> poly)
    {
        var sum = 0f;
        for (var i = 0; i < poly.Count; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % poly.Count];
            sum += (a.X * b.Y) - (b.X * a.Y);
        }

        return sum * 0.5f;
    }

    private static float Cross(Vector2 a, Vector2 b) => (a.X * b.Y) - (a.Y * b.X);

    private static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c) =>
        Cross(b - a, p - a) >= 0f && Cross(c - b, p - b) >= 0f && Cross(a - c, p - c) >= 0f;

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
