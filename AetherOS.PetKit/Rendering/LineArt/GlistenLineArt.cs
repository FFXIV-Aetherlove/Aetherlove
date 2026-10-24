namespace AetherOS.PetKit.Rendering.LineArt;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

using Dalamud.Bindings.ImGui;

using static AetherOS.PetKit.Rendering.LineArt.LineShell;

/// <summary>
/// The Glisten, drawn: the kit family's ice evolution. The base kit's body, face, paws and nubs,
/// with big ears tipped in three-facet ice gems, frost tassels hanging behind the nubs, snow-facet
/// diamonds on the brow, and a slender tail along the ground that rises into an ice shard. Its
/// idle is the concept's tail sway, with the family's ear lift and flick.
///
/// <para>Every path is the approved concept's (<c>kits/ice.svg</c>), kept as SVG path text in that
/// file's 512-unit sketch space so the two can be diffed, and mapped into the cell by
/// <see cref="U(Vector2)"/>. The body, face, paws, nubs, transforms and helpers follow the base kit
/// (<see cref="NuzzleLineArt"/>) line for line, so a change to one lands on all seven.</para>
///
/// <para>Channels: Sx/Sy/Dy the body; <see cref="Ch.Lean"/> tilts the whole body about the sole;
/// <see cref="Ch.Sink"/> settles the face inside it; <see cref="Ch.Fin"/> spreads both ears and
/// splays the tassels (positive droops them outward) and <see cref="Ch.Rock"/> flicks the right
/// ear; <see cref="Ch.Phase"/> is the tail's sway, sized by <see cref="Ch.Amp"/> and offset by
/// <see cref="Ch.Sway"/>; <see cref="Ch.Glow"/> is the gems' glint. Ears, tassels and tail read
/// the trim pose, so they trail the body.</para>
/// </summary>
public static class GlistenLineArt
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

    private const string BodyGlossD = "M 154 284 C 155 268 159 256 166 246";

    private const string CrownGlossD = "M 218 204 C 230 199 242 197 252 197";

    private const string EarD = "M 152 272 C 128 238 108 200 105 162 Q 103 140 124 144 C 162 154 196 178 222 208 Z";

    private const string EarInD = "M 176 236 C 164 224 152 214 144 206 Q 156 199 170 197 C 180 205 188 214 194 226 Z";

    private const string TailD = "M 318 448 C 362 455 410 454 438 441 C 452 433 459 420 457 404 C 450 396 432 394 426 400 C 422 412 410 420 394 424 C 370 430 346 428 322 418 Z";

    /// <summary>The tail's two long edges, root to tip, paired sample for sample: the band is not
    /// star-shaped about any point, so it fills as a strip.</summary>
    private const string TailOuterD = "M 318 448 C 362 455 410 454 438 441 C 452 433 459 420 457 404";

    private const string TailInnerD = "M 322 418 C 346 428 370 430 394 424 C 410 420 422 412 426 400";

    private const string TailGlossD = "M 342 428 C 366 432 392 430 408 418";

    private const string TasselD = "M 150 336 L 122 336 C 108 340 101 350 100 364 C 99 372 99 378 100 384 L 98 414 L 121 392 C 130 386 140 382 150 380 Z";

    private const string TasselLitD = "M 100 384 L 98 414 L 108 392 Z";

    private const string TasselShadeD = "M 108 392 L 98 414 L 121 392 L 115 386 Z";

    private const string TasselCuffD = "M 101 384 L 108 392 L 115 386 L 121 390";

    private const string RuffD = "M 208 386 Q 256 366 304 386 Q 314 396 306 404 Q 300 416 284 410 Q 272 422 256 416 Q 240 422 228 410 Q 212 416 206 404 Q 198 396 208 386 Z";

    private const string PawD = "M 170 444 C 163 426 175 411 199 411 C 223 411 235 426 228 444 Q 218 449 208 445 Q 199 450 190 445 Q 180 449 170 444 Z";

    private const string ToeAD = "M 190 432 L 189 441";

    private const string ToeBD = "M 208 432 L 209 441";

    private static readonly Seg[] Body = Parse(BodyD);

    private static readonly Seg[] BodyRim = Parse(BodyRimD);

    private static readonly Seg[] BodyGloss = Parse(BodyGlossD);

    private static readonly Seg[] CrownGloss = Parse(CrownGlossD);

    private static readonly Seg[][] Ear = [Parse(EarD), Parse(EarD, mirror: true)];

    private static readonly Seg[][] EarIn = [Parse(EarInD), Parse(EarInD, mirror: true)];

    private static readonly Seg[] Tail = Parse(TailD);

    private static readonly Seg[] TailOuter = Parse(TailOuterD);

    private static readonly Seg[] TailInner = Parse(TailInnerD);

    private static readonly Seg[] TailGloss = Parse(TailGlossD);

    private static readonly Seg[][] Tassel = [Parse(TasselD), Parse(TasselD, mirror: true)];

    private static readonly Seg[][] TasselLit = [Parse(TasselLitD), Parse(TasselLitD, mirror: true)];

    private static readonly Seg[][] TasselShade = [Parse(TasselShadeD), Parse(TasselShadeD, mirror: true)];

    private static readonly Seg[][] TasselCuff = [Parse(TasselCuffD), Parse(TasselCuffD, mirror: true)];

    private static readonly Seg[] Ruff = Parse(RuffD);

    private static readonly Seg[][] Paw = [Parse(PawD), Parse(PawD, mirror: true)];

    private static readonly Seg[][] ToeA = [Parse(ToeAD), Parse(ToeAD, mirror: true)];

    private static readonly Seg[][] ToeB = [Parse(ToeBD), Parse(ToeBD, mirror: true)];

    /// <summary>An ice gem's corners: base, shoulder, tip, far shoulder, far base, the zigzag's
    /// lower, upper and lower teeth, and the inner point its three facets meet at.</summary>
    private static readonly Vector2[] GemEar =
    [
        new(110f, 198f), new(94f, 166f), new(90f, 106f), new(155f, 136f), new(179f, 166f),
        new(160f, 190f), new(141f, 183f), new(126f, 205f), new(123f, 158f),
    ];

    private static readonly Vector2[] GemTail =
    [
        new(426f, 400f), new(426f, 360f), new(443f, 308f), new(457f, 354f), new(458f, 402f),
        new(451f, 412f), new(446f, 400f), new(436f, 411f), new(446f, 356f),
    ];

    /// <summary>The snow-facet marks: centre, half width, half height and turn. The brow pair is
    /// the left side and mirrors; the tail's three run along its band.</summary>
    private static readonly (Vector2 At, float Rx, float Ry, float Deg)[] BrowMarks =
    [
        (new(198f, 226f), 8f, 13f, -20f),
        (new(181f, 245f), 5.5f, 9f, -30f),
    ];

    private static readonly (Vector2 At, float Rx, float Ry, float Deg)[] TailMarks =
    [
        (new(356f, 440f), 8f, 5.5f, 0f),
        (new(381f, 439f), 7f, 5f, -4f),
        (new(404f, 433f), 6f, 4.5f, -18f),
    ];

    /// <summary>Each ear turns about the middle of its root, which the body covers.</summary>
    private static readonly Vector2 EarPivot = new(187f, 240f);

    private static readonly Vector2 TailPivot = new(330f, 420f);

    /// <summary>Each tassel turns about its root under the cheek tuft.</summary>
    private static readonly Vector2 TasselPivot = new(140f, 350f);

    private static readonly Vector2 CrownHi = new(262f, 205f);

    private static readonly Vector2 FlankHi = new(158f, 284f);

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

    private const float GemInk = 6.75f;

    private const float TasselInk = 6f;

    private const float CuffInk = 3f;

    private const float PawInk = 6f;

    private const float NubInk = 9f;

    private const float CoreV = 0.46f;

    private const float AccShadeV = 0.86f;

    /// <summary>One sway per 3.6 s, the concept's SMIL period, as a beat rate.</summary>
    private const float TailRate = 1f / 3.6f;

    /// <summary>The concept sways only -3 to 1 degrees; more so it reads at pet size.</summary>
    private const float TailReach = 1.6f;

    /// <summary>How much of the ears' spread the tassels take.</summary>
    private const float TasselSplay = 0.35f;

    /// <summary>Soft fur: a little give, and ears and tail that arrive late.</summary>
    public static readonly Material Stuff = new(Springiness: 0.25f, TrimLag: 0.5f);

    private const int Steps = 10;

    private static readonly Vector2[] BodyCell = new Vector2[CountOf(Body)];

    private static readonly Vector2[] BodyScreen = new Vector2[BodyCell.Length];

    private static readonly Vector2[] EarCell = new Vector2[CountOf(Ear[0])];

    private static readonly Vector2[] EarScreen = new Vector2[EarCell.Length];

    private static readonly Vector2[] TasselCell = new Vector2[CountOf(Tassel[0])];

    private static readonly Vector2[] TasselScreen = new Vector2[TasselCell.Length];

    private static readonly Vector2[] TailCell = new Vector2[CountOf(Tail)];

    private static readonly Vector2[] TailScreen = new Vector2[TailCell.Length];

    private static readonly Vector2[] EdgeA = new Vector2[CountOf(TailOuter)];

    private static readonly Vector2[] EdgeB = new Vector2[CountOf(TailInner)];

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

    private static Key K(
        float sx, float sy, float dy, float sink, float lean, float fin, float rock, float sway, float amp, float glow,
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
        c[(int)Ch.Glow] = glow;
        c[(int)Ch.Spin] = TailRate;
        return new Key(c, eye, blush);
    }

    // sx, sy, dy, sink, lean, fin, rock, sway, amp, glow, eye, blush
    private static readonly Key[] Poses =
    [
        // idle 0-15, 5 fps, loop: one breath, the ears lifting on the in-breath, one flick of the right ear
        K(1.000f, 1.000f, 0.0f, 0f, 0f, 0.0f, 0f, 0f, 1f, 1f, Open),
        K(0.998f, 1.003f, -0.6f, 0f, 0f, -0.6f, 0f, 0f, 1f, 1f, Open),
        K(0.996f, 1.006f, -1.1f, 0f, 0f, -1.1f, 0f, 0f, 1f, 1f, Open),
        K(0.994f, 1.007f, -1.4f, 0f, 0f, -1.4f, 0f, 0f, 1f, 1f, Open),
        K(0.994f, 1.008f, -1.5f, 0f, 0f, -1.5f, 0f, 0f, 1f, 1f, Open),
        K(0.994f, 1.007f, -1.4f, 0f, 0f, -1.4f, 0f, 0f, 1f, 1f, Open),
        K(0.996f, 1.006f, -1.1f, 0f, 0f, -1.1f, 0f, 0f, 1f, 1f, Open),
        K(0.998f, 1.003f, -0.6f, 0f, 0f, -0.6f, 0f, 0f, 1f, 1f, Open),
        K(1.000f, 1.000f, 0.0f, 0f, 0f, 0.0f, 0f, 0f, 1f, 1f, Open),
        K(1.002f, 0.997f, 0.6f, 0f, 0f, 0.6f, 0f, 0f, 1f, 1f, Open),
        K(1.004f, 0.994f, 1.1f, 0f, 0f, 1.1f, 10f, 0f, 1f, 1f, Open),
        K(1.006f, 0.993f, 1.4f, 0f, 0f, 1.4f, -3f, 0f, 1f, 1f, Open),
        K(1.006f, 0.992f, 1.5f, 0f, 0f, 1.5f, 1f, 0f, 1f, 1f, Open),
        K(1.006f, 0.993f, 1.4f, 0f, 0f, 1.4f, 0f, 0f, 1f, 1f, Open),
        K(1.004f, 0.994f, 1.1f, 0f, 0f, 1.1f, 0f, 0f, 1f, 1f, Open),
        K(1.002f, 0.997f, 0.6f, 0f, 0f, 0.6f, 0f, 0f, 1f, 1f, Open),

        // blink 16-18
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 1f, Open),
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 1f, Shut),
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 1f, HalfShut),

        // boop 19-24, 12 fps: the ears pin back under the squash and spring up on the rebound, the gems glint
        K(0.970f, 1.030f, -1f, -1f, 0f, -4f, 0f, 0f, 1f, 1.3f, Wide),
        K(1.090f, 0.910f, 4f, 3f, -3f, 12f, 0f, 3f, 1f, 1.8f, Wide),
        K(1.110f, 0.890f, 5f, 4f, -4f, 16f, 0f, 4f, 1f, 2.0f, Squint),
        K(0.940f, 1.070f, -4f, -2f, 3f, -8f, 0f, -3f, 1f, 1.6f, Wide),
        K(1.030f, 0.980f, 1f, 1f, -1f, 3f, 0f, 1f, 1f, 1.2f, Open),
        K(1.000f, 1.000f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 1f, Happy, true),

        // nap 25-30, 6 fps, loop: curled low, ears drooped, the tail barely moving
        K(1.030f, 0.970f, 3.0f, 2.0f, 0.0f, 12f, 0f, 4f, 0.3f, 1f, Shut, true),
        K(1.036f, 0.964f, 3.5f, 2.4f, 0.3f, 13f, 0f, 4f, 0.3f, 1f, Shut, true),
        K(1.040f, 0.960f, 3.8f, 2.7f, 0.5f, 14f, 0f, 4f, 0.3f, 1f, Shut, true),
        K(1.036f, 0.964f, 3.6f, 2.5f, 0.3f, 13.5f, 0f, 4f, 0.3f, 1f, Shut, true),
        K(1.033f, 0.967f, 3.3f, 2.2f, 0.0f, 12.5f, 0f, 4f, 0.3f, 1f, Shut, true),
        K(1.030f, 0.970f, 3.1f, 2.0f, -0.2f, 12f, 0f, 4f, 0.3f, 1f, Shut, true),

        // hop 31-40, 12 fps: the ears and tail trail the body both ways
        K(1.060f, 0.940f, 3f, 1.5f, 0f, 3f, 0f, 0f, 1f, 1f, Open),
        K(1.120f, 0.880f, 6f, 3f, 0f, 6f, 0f, 2f, 1f, 1f, Open),
        K(0.940f, 1.090f, -8f, -2.5f, 0f, 12f, 0f, 8f, 1f, 1.2f, Wide),
        K(0.920f, 1.120f, -26f, -3.5f, 0f, 10f, 0f, 6f, 1f, 1.3f, Wide),
        K(0.940f, 1.080f, -34f, -3f, 0f, 2f, 0f, 0f, 1f, 1.2f, Open),
        K(0.960f, 1.050f, -26f, -2f, 0f, -8f, 0f, -6f, 1f, 1.1f, Open),
        K(0.980f, 1.020f, -10f, -1f, 0f, -10f, 0f, -8f, 1f, 1f, Wide),
        K(1.140f, 0.870f, 6f, 3.5f, 0f, 14f, 0f, 8f, 1f, 1.4f, Squint),
        K(0.970f, 1.050f, -4f, -1.5f, 0f, -3f, 0f, -2f, 1f, 1.1f, Open),
        K(1.000f, 1.000f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 1f, Open),

        // 41-45: the rest-registered eye rungs
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 1f, ThreeQ),
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 1f, HalfShut),
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 1f, Quarter),
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 1f, Drowsy),
        K(1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 1f, Heavy),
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

    /// <summary>Cell space back to sketch space.</summary>
    private static Vector2 Sketch(Vector2 cell) => new(SketchCx + ((cell.X - CX) / S), SketchGround + ((cell.Y - Sole) / S));

    private static Vector2 Mirror(Vector2 p) => new((2f * SketchCx) - p.X, p.Y);

    public static Vector2 Anchor0(string name) => name switch
    {
        "head" => new Vector2(CX, 130f),
        "face" => new Vector2(CX, EyeY - FaceLift),
        "body" => new Vector2(CX, U(SketchCx, 380f).Y),
        "handL" => new Vector2(NubX, NubY),
        "handR" => new Vector2((2f * CX) - NubX, NubY),
        "mouth" => new Vector2(CX, MouthY),
        "earL" => U(146f, 186f),
        "earR" => U(Mirror(new Vector2(146f, 186f))),
        "tail" => U(176f, 404f),
        _ => new Vector2(CX, U(SketchCx, 380f).Y),
    };

    /// <summary>A worn pin under a pose. Worn ears turn with the drawn ears they cover, at the
    /// body's own spread rather than the trailing one.</summary>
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

        if (name is "earL" or "earR")
        {
            var side = name == "earL" ? -1f : 1f;
            var pivot = side < 0f ? EarPivot : Mirror(EarPivot);
            return new Place(xf, pivot, EarAngle(c, side), Vector2.Zero).Of(Sketch(rest));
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
        var ice = new Ice(
            accLight,
            Mix(accFill, light, 0.25f),
            Mix(accShade, fill, 0.3f),
            Mix(accShade, core, 0.55f),
            Mix(Mix(accFill, light, 0.25f), Spark, Math.Clamp(ch[(int)Ch.Glow] - 1f, 0f, 1f)));

        var tailAt = new Place(xf, TailPivot, TailAngle(trimCh), Vector2.Zero);
        Outline(Tail, tailAt, TailCell, TailScreen, c);
        TailBand(c, tailAt);
        c.FillBand(core);
        TailBand(c, tailAt.Shifted(-4f, -4f));
        c.FillBandIn(TailScreen, shadow);
        TailBand(c, tailAt.Shifted(-8f, -8f));
        c.FillBandIn(TailScreen, fill);
        Streak(c, TailGloss, tailAt, light with { W = light.W * 0.9f }, 6f * S);
        foreach (var (at, rx, ry, deg) in TailMarks)
        {
            Diamond(c, tailAt, at, rx, ry, deg, ice);
        }

        Ink(c, TailCell, ink, TailInk);
        Gem(c, GemTail, tailAt, mirror: false, lit: true, ice, ink);

        for (var i = 0; i < 2; i++)
        {
            var side = i == 0 ? -1f : 1f;
            var pivot = i == 0 ? TasselPivot : Mirror(TasselPivot);
            var at = new Place(xf, pivot, -side * TasselSplay * trimCh[(int)Ch.Fin], Vector2.Zero);
            Shaded(c, Tassel[i], at, TasselCell, TasselScreen, core, shadow, 3f, fill, new Vector2(6f, 5f));
            Solid(c, TasselLit[i], at, i == 0 ? ice.Light : ice.Shade);
            Solid(c, TasselShade[i], at, i == 0 ? ice.Shade : ice.Light);
            Streak(c, TasselCuff[i], at, ink, CuffInk);
            Ink(c, TasselCell, ink, TasselInk);
        }

        for (var i = 0; i < 2; i++)
        {
            var side = i == 0 ? -1f : 1f;
            var pivot = i == 0 ? EarPivot : Mirror(EarPivot);
            var at = new Place(xf, pivot, EarAngle(trimCh, side), Vector2.Zero);
            Shaded(c, Ear[i], at, EarCell, EarScreen, core, shadow, 4f, fill, new Vector2(9f, 8f));
            Layer(c, EarIn[i], at, EarScreen, accShade);
            Layer(c, EarIn[i], at.Shifted(-4f, -4f), EarScreen, accFill);
            Ink(c, EarCell, ink, EarInk);
            Gem(c, GemEar, at, mirror: i == 1, lit: i == 0, ice, ink);
        }

        DrawNubs(c, q, CX, NubX, NubY, NubR, NubInk, body, ink, fill: true);

        var bodyAt = new Place(xf, Vector2.Zero, 0f, Vector2.Zero);
        Shaded(c, Body, bodyAt, BodyCell, BodyScreen, core, shadow, 5f, fill, new Vector2(12f, 11f));
        Streak(c, BodyRim, bodyAt, light with { W = light.W * 0.75f }, 4f * S);
        Streak(c, BodyGloss, bodyAt, light, 9f * S);
        Streak(c, CrownGloss, bodyAt, light, 8f * S);
        c.Ellipse(bodyAt.Of(CrownHi), 8f * S * q.Sx, 4.5f * S * q.Sy, high);
        c.Ellipse(bodyAt.Of(FlankHi), 3.5f * S * q.Sx, 3.5f * S * q.Sy, high);
        foreach (var (at, rx, ry, deg) in BrowMarks)
        {
            Diamond(c, bodyAt, at, rx, ry, deg, ice);
            Diamond(c, bodyAt, Mirror(at), rx, ry, -deg, ice);
        }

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
    }

    /// <summary>The ice tones, all from the accent: the lit face, the pale top face, the shaded
    /// face, the core under them and the glint on the lit face.</summary>
    private readonly record struct Ice(Vector4 Light, Vector4 Mid, Vector4 Shade, Vector4 Core, Vector4 Glint);

    /// <summary>Right ear positive, left mirrored: a positive spread droops both tips outward.</summary>
    private static float EarAngle(Channels c, float side) =>
        (side * c[(int)Ch.Fin]) + (side > 0f ? c[(int)Ch.Rock] : 0f);

    private static float TailAngle(Channels c) =>
        (TailWave(c[(int)Ch.Phase]) * TailReach * MathF.Max(0f, c[(int)Ch.Amp])) + c[(int)Ch.Sway];

    /// <summary>The concept's SMIL sway: 0, -3, 0, 1, 0 degrees at 0, 0.3, 0.55, 0.8, 1, eased.</summary>
    private static float TailWave(float u)
    {
        var t = u - MathF.Floor(u);
        if (t < 0.30f)
        {
            return Ease(0f, -3f, t / 0.30f);
        }

        if (t < 0.55f)
        {
            return Ease(-3f, 0f, (t - 0.30f) / 0.25f);
        }

        if (t < 0.80f)
        {
            return Ease(0f, 1f, (t - 0.55f) / 0.25f);
        }

        return Ease(1f, 0f, (t - 0.80f) / 0.20f);
    }

    private static float Ease(float a, float b, float t)
    {
        var u = Math.Clamp(t, 0f, 1f);
        return a + ((b - a) * u * u * (3f - (2f * u)));
    }

    /// <summary>Samples a part's outline into its cell and screen buffers, for the ink and as the
    /// clip its layers are cut to.</summary>
    private static void Outline(Seg[] path, Place at, Vector2[] cell, Vector2[] screen, LineCanvas c)
    {
        Sample(path, at, cell);
        for (var i = 0; i < cell.Length; i++)
        {
            screen[i] = c.To(cell[i]);
        }
    }

    /// <summary>Loads the tail's two edges into the canvas as a strip.</summary>
    private static void TailBand(LineCanvas c, Place at)
    {
        Sample(TailOuter, at, EdgeA);
        Sample(TailInner, at, EdgeB);
        c.BandEdges(EdgeA, EdgeB);
    }

    /// <summary>A three-facet ice gem with a zigzag lower edge: a lit outer face, a pale top face
    /// and a shaded inner face, their ridges, a glint on the lit face, then the outline.</summary>
    private static void Gem(LineCanvas c, Vector2[] g, Place at, bool mirror, bool lit, Ice ice, Vector4 ink)
    {
        Span<Vector2> p = stackalloc Vector2[9];
        for (var i = 0; i < 9; i++)
        {
            p[i] = at.Of(mirror ? Mirror(g[i]) : g[i]);
        }

        Poly(c, p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7]);
        c.Fill(ice.Core);
        Poly(c, p[0], p[1], p[2], p[8], p[6], p[7]);
        c.Fill(lit ? ice.Light : ice.Shade);
        Poly(c, p[2], p[3], p[8]);
        c.Fill(lit ? ice.Mid : ice.Light);
        Poly(c, p[8], p[3], p[4], p[5], p[6]);
        c.Fill(lit ? ice.Shade : ice.Mid);

        var ridge = ice.Core with { W = ice.Core.W * 0.7f };
        Segment(c, p[2], p[8], ridge, 3f * S);
        Segment(c, p[8], p[3], ridge, 3f * S);
        Segment(c, p[8], p[6], ridge, 3f * S);

        if (lit)
        {
            var a = Vector2.Lerp(Vector2.Lerp(p[1], p[2], 0.12f), p[8], 0.3f);
            var b = Vector2.Lerp(Vector2.Lerp(p[1], p[2], 0.55f), p[8], 0.3f);
            Segment(c, a, b, ice.Glint, 4f * S);
        }

        Poly(c, p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7]);
        c.Stroke(ink, GemInk);
    }

    /// <summary>A snow-facet diamond: the shaded half in ice, the lit left half in the accent, no outline.</summary>
    private static void Diamond(LineCanvas c, Place place, Vector2 at, float rx, float ry, float deg, Ice ice)
    {
        var top = place.Of(Swing(new Vector2(at.X, at.Y - ry), at, deg, 0f));
        var right = place.Of(Swing(new Vector2(at.X + rx, at.Y), at, deg, 0f));
        var bottom = place.Of(Swing(new Vector2(at.X, at.Y + ry), at, deg, 0f));
        var left = place.Of(Swing(new Vector2(at.X - rx, at.Y), at, deg, 0f));
        Poly(c, top, right, bottom, left);
        c.Fill(ice.Shade);
        Poly(c, top, bottom, left);
        c.Fill(ice.Light);
    }

    /// <summary>The concept's material: a core fill, a shadow copy shifted up-left, a base copy
    /// shifted further, both clipped to the shape. The outline is the caller's, after any extras.</summary>
    private static void Shaded(
        LineCanvas c, Seg[] path, Place at, Vector2[] cell, Vector2[] screen,
        Vector4 coreTone, Vector4 shadowTone, float shadowShift, Vector4 litTone, Vector2 litShift)
    {
        Outline(path, at, cell, screen, c);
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

    private static void Solid(LineCanvas c, Seg[] path, Place at, Vector4 tone)
    {
        var n = Sample(path, at, Scratch);
        Trace(c, Scratch, n);
        c.Fill(tone);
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

    private static void Poly(LineCanvas c, params ReadOnlySpan<Vector2> pts)
    {
        c.MoveTo(pts[0]);
        for (var i = 1; i < pts.Length; i++)
        {
            c.LineTo(pts[i]);
        }
    }

    private static void Segment(LineCanvas c, Vector2 a, Vector2 b, Vector4 colour, float width)
    {
        c.MoveTo(a);
        c.LineTo(b);
        c.Stroke(colour, width, closed: false);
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
                    for (var i = 1; i <= Steps; i++)
                    {
                        var t = (float)i / Steps;
                        var u = 1f - t;
                        into[k] = at.Of((from * (u * u * u)) + (s.A * (3f * u * u * t)) + (s.B * (3f * u * t * t)) + (s.C * (t * t * t)));
                        k++;
                    }

                    from = s.C;
                    break;
                default:
                    for (var i = 1; i <= Steps; i++)
                    {
                        var t = (float)i / Steps;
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
