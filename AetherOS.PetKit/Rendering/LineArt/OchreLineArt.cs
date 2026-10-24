namespace AetherOS.PetKit.Rendering.LineArt;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

using Dalamud.Bindings.ImGui;

using static AetherOS.PetKit.Rendering.LineArt.LineShell;

/// <summary>
/// The Ochre, drawn: the earth evolution of the kit family. The base kit's sitting body and face,
/// big fennec ears whose tips have grown out into faceted crystal points above a jagged break and
/// level strata, a cluster of three crystal prisms off the upper left of the back, and a thick tail
/// along the ground ending in a stone knob with an open geode face. Its idle is the concept's right
/// ear flick over a slow breath and tail sway, with a glint travelling from crystal to crystal.
///
/// <para>Geometry is the concept's (<c>kits/earth.svg</c>, 512 canvas, ground at y 440), kept as
/// its own path strings and mapped into the cell by <see cref="U(Vector2)"/>, so the two diff
/// directly. Parts painted ON a convex part are clipped once at load; the tone ramp on the body and
/// the tail is clipped live, because neither outline is convex.</para>
///
/// <para>Channels: Sx/Sy/Dy the body; <see cref="Ch.Neck"/> and <see cref="Ch.Fin"/> turn the left
/// and right ear outward in degrees; <see cref="Ch.Sway"/> lifts the tail tip in degrees and is
/// read from the trim pose so the tail trails; <see cref="Ch.Phase"/> is the travelling glint and
/// <see cref="Ch.Amp"/> its strength.</para>
/// </summary>
public static class OchreLineArt
{
    public const float Cell = 384f;

    public const float CX = 192f;

    private const float Sole = 309f;

    /// <summary>Sketch units to cell units.</summary>
    private const float S = 0.75f;

    private const float SketchCx = 256f;

    private const float SketchGround = 440f;

    /// <summary>The concept's body stroke; every other stroke keeps its ratio to it.</summary>
    private const float BodyInk = 13f;

    /// <summary>One glint round the crystals per 4 s, as a beat rate carried by every key.</summary>
    private const float GlintRate = 1f / 4f;

    public static float InkWidth { get; set; } = 11f;

    /// <summary>Soft fur on a sitting kit: a little give, and a heavy tail that trails.</summary>
    public static readonly Material Stuff = new(Springiness: 0.22f, TrimLag: 0.6f);

    private static readonly Vector2 EarPivotR = new(300f, 232f);

    private static readonly Vector2 EarPivotL = new(212f, 232f);

    private static readonly Vector2 TailPivot = new(330f, 424f);

    private static readonly Vector2 NubC = new(139f, 356f);

    private const float NubR = 20f;

    private const float EyeY = 204f;

    private const float MouthY = 250f;

    private const float FaceLift = 42f;

    private const float BlushDx = 66f;

    private const float BlushY = 234f;

    private static readonly EyeRig Rig = new(
        Dx: 29f, Y: EyeY, Rx: 25.3f, Ry: 31.7f,
        PupilRx: 17.5f, PupilRy: 23f, RingW: 8.5f, PupilOut: 3.7f,
        BigDx: 7.9f, BigDy: 12.9f, BigR: 6.8f,
        SmallDx: 6.4f, SmallDy: 10.6f, SmallR: 3.4f,
        ShutBow: 15.6f, LashW: 9.5f);

    private const string BodyD =
        "M 256 190 C 198 190 152 222 141 276 Q 133 291 117 301 Q 129 309 135 313 Q 126 327 120 336 Q 131 339 137 343 " +
        "C 132 380 141 410 168 426 C 192 440 224 442 256 442 C 288 442 320 440 344 426 C 371 410 380 380 375 343 " +
        "Q 381 339 392 336 Q 386 327 377 313 Q 383 309 395 301 Q 379 291 371 276 C 360 222 314 190 256 190 Z";

    private const string EarD = "M 156 276 C 126 246 94 198 87 152 L 76 94 L 124 121 C 168 136 204 164 226 212 Z";

    private const string EarInD = "M 170 254 C 144 226 120 192 112 164 Q 109 150 124 154 C 158 164 190 186 206 216 Z";

    /// <summary>Everything tip-side of the jagged break, along the ear's own outline.</summary>
    private const string EarCapD = "M 90 170 L 99 158 L 108 159 L 116 146 L 125 145 L 133 132 L 142 127 L 124 121 L 76 94 L 87 152 Z";

    private const string EarBreakD = "M 90 170 L 99 158 L 108 159 L 116 146 L 125 145 L 133 132 L 142 127";

    private const string EarFacetLitD = "M 76 94 L 88 180 L 99 158 L 108 159 L 112 138 Z";

    private const string EarFacetMidD = "M 76 94 L 112 138 L 116 146 L 125 145 L 122 122 Z";

    private const string EarGlintD = "M 85 118 L 91 150";

    private const string TailD =
        "M 326 398 C 352 388 378 390 398 402 Q 405 395 412 404 Q 420 396 428 406 Q 436 397 444 406 Q 452 400 458 412 " +
        "C 462 432 446 446 414 448 C 380 452 346 448 316 442 Z";

    private const string TailLightD = "M 348 396 C 364 390 382 390 394 396";

    private const string TailFurD1 = "M 356 424 C 376 418 394 418 408 422";

    private const string TailFurD2 = "M 370 438 C 386 434 400 435 412 438";

    private const string KnobD = "M 396 380 C 395 358 410 346 429 346 C 448 346 460 360 459 380 C 458 400 446 412 428 412 C 410 412 397 400 396 380 Z";

    private const string KnobBandD = "M 390 350 Q 432 340 474 352 L 474 356 Q 432 344 390 354 Z";

    private const string KnobLightD = "M 446 364 Q 454 372 455 384";

    private static readonly Vector2 GeodeC = new(427f, 377f);

    private const float GeodeRx = 24f;

    private const float GeodeRy = 21f;

    private const string RuffD = "M 204 388 Q 256 366 308 388 Q 318 400 306 408 Q 292 420 274 412 Q 256 424 238 412 Q 220 420 206 408 Q 194 400 204 388 Z";

    private static readonly string[] StripeD =
    [
        "M 120 214 Q 170 212 214 222 Q 172 226 124 240 Z",
        "M 120 250 Q 160 244 196 250 Q 160 256 124 266 Z",
    ];

    private const string BodyRimD = "M 366 300 C 372 344 364 388 330 418";

    private const string BodyLightD = "M 176 236 C 190 214 210 202 234 198";

    private const string PawD = "M 165 444 C 156 424 172 408 199 408 C 226 408 242 424 233 444 Q 221 449 210 445 Q 199 450 188 445 Q 177 449 165 444 Z";

    private static readonly Vector2[] Toes = [new(188f, 431f), new(187f, 442f), new(210f, 431f), new(211f, 442f)];

    private static readonly Vector2[] Body = Parse(BodyD);

    private static readonly Vector2[] BodyHull = Hull(Body);

    private static readonly Vector2[] BodyScreen = new Vector2[Body.Length];

    /// <summary>The knob moves out and grows from where the concept drew it, so the drawn arm's
    /// hand never covers the geode.</summary>
    private static readonly Vector2 KnobFrom = new(427.5f, 379f);

    private static readonly Vector2 KnobTo = new(450f, 380f);

    private const float KnobK = 1.12f;

    /// <summary>How far the tail's far end reaches past the concept's to meet the moved knob.</summary>
    private const float TailReach = 22f;

    private static readonly Vector2[] Tail = Stretch(Parse(TailD));

    private static readonly Vector2[] TailScreen = new Vector2[Tail.Length];

    private static readonly Vector2[] Knob = Knobbed(Parse(KnobD));

    private static readonly Vector2[][] KnobTones = Ramp(Knob, 4f, new Vector2(8f, 8f));

    private static readonly Vector2[] KnobBand = ClipConvex(Knobbed(Parse(KnobBandD)), Hull(Knob));

    /// <summary>The geode's crystal teeth round the hollow, each flagged lit when it faces the light.</summary>
    private static readonly (Vector2[] Pts, bool Lit)[] Teeth = BuildTeeth();

    private static readonly EarParts[] Ears = [BuildEar(mirror: false), BuildEar(mirror: true)];

    private static readonly Vector2[][] Stripes = BuildStripes(Vector2.Zero);

    private static readonly Vector2[][] StripeLifts = BuildStripes(new Vector2(1f, 8f));

    private static readonly Vector2[] Ruff = Parse(RuffD);

    private static readonly Vector2[][] Paws = [Parse(PawD), Mirror(Parse(PawD))];

    private static readonly Vector2[][][] PawTones = [Ramp(Paws[0], 3f, new Vector2(6f, 6f)), Ramp(Paws[1], 3f, new Vector2(6f, 6f))];

    private static readonly Prism[] Crystals =
    [
        MakePrism(166f, 240f, -138f, 130f, 33f),
        MakePrism(158f, 286f, -166f, 106f, 31f),
        MakePrism(160f, 262f, -153f, 127f, 44f),
    ];

    private static readonly Vector2[] BodyRim = Parse(BodyRimD);

    private static readonly Vector2[] BodyLight = Parse(BodyLightD);

    private static readonly Vector2[] TailLight = Stretch(Parse(TailLightD));

    private static readonly Vector2[] TailFur1 = Stretch(Parse(TailFurD1));

    private static readonly Vector2[] TailFur2 = Stretch(Parse(TailFurD2));

    private static readonly Vector2[] KnobLight = Knobbed(Parse(KnobLightD));

    private static readonly Vector2[] Star = new Vector2[8];

    /// <summary>A crystal prism seen side-on: outline, dark shaft half, the cap's two faces, and the glint line.</summary>
    private readonly record struct Prism(Vector2[] Outline, Vector2[] Shaft, Vector2[] CapDark, Vector2[] CapLit, Vector2[] Glint, Vector2 Tip);

    /// <summary>One ear, every piece already clipped to it in its own unturned sketch space.</summary>
    private sealed record EarParts(
        Vector2[] Outline, Vector2[][] Tones, Vector2[] Inner, Vector2[] InnerLit, Vector2[][] Bands,
        Vector2[] Cap, Vector2[] FacetMid, Vector2[] FacetLit, Vector2[] Break, Vector2[] Glint, Vector2 Tip);

    private static Key K(float sx, float sy, float dy, float earL, float earR, float tail, float amp, EyeState eye, bool blush = false)
    {
        var c = Neutral();
        c[(int)Ch.Sx] = sx;
        c[(int)Ch.Sy] = sy;
        c[(int)Ch.Dy] = dy;
        c[(int)Ch.Neck] = earL;
        c[(int)Ch.Fin] = earR;
        c[(int)Ch.Sway] = tail;
        c[(int)Ch.Amp] = amp;
        c[(int)Ch.Spin] = GlintRate;
        return new Key(c, eye, blush);
    }

    // sx, sy, dy, earL, earR, tail, amp, eye, blush
    private static readonly Key[] Poses =
    [
        // idle 0-15, 5 fps, loop: one breath and one tail sway per 3.2 s, the right ear flicks out at 0.4
        K(1.000f, 1.000f, 0f, 0f, 0.0f, 0.00f, 1f, Open),
        K(0.998f, 1.003f, 0f, 0f, 0.0f, 1.15f, 1f, Open),
        K(0.996f, 1.006f, 0f, 0f, 0.0f, 2.12f, 1f, Open),
        K(0.995f, 1.007f, 0f, 0f, 0.0f, 2.77f, 1f, Open),
        K(0.995f, 1.008f, 0f, 0f, 0.0f, 3.00f, 1f, Open),
        K(0.995f, 1.007f, 0f, 0f, 0.0f, 2.77f, 1f, Open),
        K(0.996f, 1.006f, 0f, 0f, 1.0f, 2.12f, 1f, Open),
        K(0.998f, 1.003f, 0f, 0f, 7.0f, 1.15f, 1f, Open),
        K(1.000f, 1.000f, 0f, 0f, 2.0f, 0.00f, 1f, Open),
        K(1.002f, 0.997f, 0f, 0f, -2.0f, -1.15f, 1f, Open),
        K(1.004f, 0.994f, 0f, 0f, -0.5f, -2.12f, 1f, Open),
        K(1.005f, 0.993f, 0f, 0f, 0.0f, -2.77f, 1f, Open),
        K(1.005f, 0.992f, 0f, 0f, 0.0f, -3.00f, 1f, Open),
        K(1.005f, 0.993f, 0f, 0f, 0.0f, -2.77f, 1f, Open),
        K(1.004f, 0.994f, 0f, 0f, 0.0f, -2.12f, 1f, Open),
        K(1.002f, 0.997f, 0f, 0f, 0.0f, -1.15f, 1f, Open),

        // blink 16-18
        K(1f, 1f, 0f, 0f, 0f, 0f, 1f, Open),
        K(1f, 1f, 0f, 0f, 0f, 0f, 1f, Shut),
        K(1f, 1f, 0f, 0f, 0f, 0f, 1f, HalfShut),

        // boop 19-24, 12 fps: the ears splay flat, the tail flicks up, both spring back
        K(0.970f, 1.030f, -1f, 4f, 4f, 2f, 1.3f, Wide),
        K(1.090f, 0.910f, 3f, 14f, 14f, 6f, 1.6f, Wide),
        K(1.110f, 0.890f, 4f, 16f, 16f, 8f, 1.8f, Squint),
        K(0.950f, 1.060f, -3f, -6f, -6f, -2f, 1.4f, Wide),
        K(1.030f, 0.980f, 1f, 2f, 2f, 1f, 1.1f, Open),
        K(1.000f, 1.000f, 0f, 0f, 0f, 0f, 1f, Happy, true),

        // nap 25-30, 3 fps, loop: settled low, ears drooped outward, the crystals dim
        K(1.035f, 0.960f, 0f, 12.0f, 12.0f, 1.0f, 0.3f, Shut, true),
        K(1.040f, 0.955f, 0f, 12.5f, 12.5f, 1.2f, 0.3f, Shut, true),
        K(1.045f, 0.950f, 0f, 13.0f, 13.0f, 1.4f, 0.3f, Shut, true),
        K(1.042f, 0.953f, 0f, 12.8f, 12.8f, 1.3f, 0.3f, Shut, true),
        K(1.038f, 0.957f, 0f, 12.4f, 12.4f, 1.1f, 0.3f, Shut, true),
        K(1.034f, 0.961f, 0f, 12.0f, 12.0f, 1.0f, 0.3f, Shut, true),

        // hop 31-40, 12 fps: the ears trail the body and the heavy tail lands late
        K(1.060f, 0.940f, 3f, 4f, 4f, 0f, 1f, Open),
        K(1.120f, 0.880f, 6f, 8f, 8f, -2f, 1f, Squint),
        K(0.940f, 1.090f, -8f, -6f, -6f, 4f, 1.2f, Wide),
        K(0.920f, 1.120f, -26f, -8f, -8f, 8f, 1.3f, Wide),
        K(0.940f, 1.080f, -34f, -4f, -4f, 6f, 1.3f, Open),
        K(0.960f, 1.050f, -26f, 2f, 2f, 2f, 1.2f, Open),
        K(0.980f, 1.020f, -10f, 6f, 6f, -2f, 1.1f, Wide),
        K(1.140f, 0.870f, 6f, 12f, 12f, -4f, 1.4f, Squint),
        K(0.970f, 1.050f, -4f, -2f, -2f, 2f, 1.1f, Open),
        K(1.000f, 1.000f, 0f, 0f, 0f, 0f, 1f, Open),

        // 41-45: the rest-registered eye rungs
        K(1f, 1f, 0f, 0f, 0f, 0f, 1f, ThreeQ),
        K(1f, 1f, 0f, 0f, 0f, 0f, 1f, HalfShut),
        K(1f, 1f, 0f, 0f, 0f, 0f, 1f, Quarter),
        K(1f, 1f, 0f, 0f, 0f, 0f, 1f, Drowsy),
        K(1f, 1f, 0f, 0f, 0f, 0f, 1f, Heavy),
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

    /// <summary>A part's transform: a turn about its own pivot in sketch space, then the cell, then
    /// the body pose.</summary>
    private readonly struct Xf
    {
        private readonly LinePose q;
        private readonly Vector2 pivot;
        private readonly float cos;
        private readonly float sin;

        public Xf(LinePose q, Vector2 pivot, float degrees)
        {
            this.q = q;
            this.pivot = pivot;
            var a = degrees * MathF.PI / 180f;
            this.cos = MathF.Cos(a);
            this.sin = MathF.Sin(a);
        }

        public Vector2 P(Vector2 sketch)
        {
            var d = sketch - this.pivot;
            var r = this.pivot + new Vector2((d.X * this.cos) - (d.Y * this.sin), (d.X * this.sin) + (d.Y * this.cos));
            return this.q.Pt2(U(r));
        }

        /// <summary>How many cell units one sketch unit spans here, for radii.</summary>
        public float Scale => S * (this.q.Sx + this.q.Sy) * 0.5f;
    }

    public static Vector2 Anchor0(string name) => name switch
    {
        "head" => new Vector2(CX, 128f),
        "face" => new Vector2(CX, EyeY - FaceLift),
        "body" => U(256f, 380f),
        "handL" => U(NubC),
        "handR" => U((2f * SketchCx) - NubC.X, NubC.Y),
        "mouth" => new Vector2(CX, MouthY),
        "earL" => U(168f, 200f),
        "earR" => U(344f, 200f),
        "tail" => U(150f, 415f),
        _ => U(256f, 380f),
    };

    /// <summary>A worn pin under a pose. Every pin rides the body; a worn ear also turns with the
    /// drawn ear it covers, so the drawn one never peeks out from under it.</summary>
    public static Vector2 Pin(string name, PinKind kind, Vector2 rest, Channels c)
    {
        var q = Posed(c);
        if (kind == PinKind.Hand)
        {
            var a = Anchor0(name);
            return q.Pt(a.X, a.Y);
        }

        if (name == "earL" || name == "earR")
        {
            var right = name == "earR";
            var pivot = U(right ? EarPivotR : EarPivotL);
            var deg = right ? c[(int)Ch.Fin] : -c[(int)Ch.Neck];
            return q.Pt2(Swing(rest, pivot, deg, 0f));
        }

        return q.Pt2(rest);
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
        c.Begin(dl, bottomCentre, displaySize, Cell, outer, flip);

        var core = Tint(body, Shadow);
        var shadow = Tint(body, 172f / 255f);
        var fill = Tint(body, Base);
        var light = Mix(fill, Spark, 0.30f);
        var hi = Mix(fill, Spark, 0.75f);
        var acc = Tint(accent, AccBase);
        var accLight = Mix(Tint(accent, AccRim), Spark, 0.35f);
        var accShadow = Tint(accent, AccShadow);
        var stone = Saturate(Mix(body, accent, 0.15f), 2f);
        var rust = Tint(stone, 0.62f);
        var rustLight = Tint(stone, 0.74f);
        var rustShadow = Tint(stone, 0.50f);
        var amber = Tint(Saturate(Mix(accent, body, 0.2f), 2.3f), 0.97f);
        var amberLight = Mix(amber, Spark, 0.35f);
        var amberHi = Mix(amber, Spark, 0.8f);
        var amberShadow = Tint(amber, 0.78f);
        var amberCore = Tint(amber, 0.55f);

        var amp = MathF.Max(0f, ch[(int)Ch.Amp]);
        var phase = ch[(int)Ch.Phase];
        var still = new Xf(q, Vector2.Zero, 0f);
        var tail = new Xf(q, TailPivot, -trimCh[(int)Ch.Sway]);

        Tones(c, tail, KnobTones, rustShadow, rust, rustLight);
        Trace(c, tail, KnobBand, Vector2.Zero);
        c.Fill(rustLight);
        Line(c, tail, KnobLight, rustLight, W(5f));
        Trace(c, tail, Knob, Vector2.Zero);
        c.Stroke(ink, W(10f));
        DrawGeode(c, tail, ink, accLight, accShadow, amberCore, amberShadow, amberLight, amp * Glint(phase, 5));

        Trace(c, tail, Tail, Vector2.Zero);
        var tailClip = Screen(c, tail, Tail, TailScreen);
        c.Fill(core);
        Trace(c, tail, Tail, new Vector2(-5f, -5f));
        c.FillInPoly(tailClip, shadow);
        Trace(c, tail, Tail, new Vector2(-10f, -9f));
        c.FillInPoly(tailClip, fill);
        Line(c, tail, TailLight, light with { W = light.W * 0.9f }, W(7f));
        Trace(c, tail, Tail, Vector2.Zero);
        c.Stroke(ink, W(11f));
        var fur = ink with { W = ink.W * 0.28f };
        Line(c, tail, TailFur1, fur, W(4f));
        Line(c, tail, TailFur2, fur, W(4f));

        foreach (var p in Crystals)
        {
            Trace(c, still, p.Outline, Vector2.Zero);
            c.Stroke(ink, W(11f));
        }

        for (var i = 0; i < Crystals.Length; i++)
        {
            var p = Crystals[i];
            Trace(c, still, p.Outline, Vector2.Zero);
            c.Fill(amberShadow);
            Trace(c, still, p.Shaft, Vector2.Zero);
            c.Fill(amber);
            Trace(c, still, p.CapDark, Vector2.Zero);
            c.Fill(amber);
            Trace(c, still, p.CapLit, Vector2.Zero);
            c.Fill(amberLight);
            var g = amp * Glint(phase, i);
            Line(c, still, p.Glint, Mix(amberHi, Spark, g), W(4f + (2f * g)));
            Sparkle(c, still.P(p.Tip), g);
        }

        for (var side = 0; side < 2; side++)
        {
            var ear = side == 0
                ? new Xf(q, EarPivotL, -ch[(int)Ch.Neck])
                : new Xf(q, EarPivotR, ch[(int)Ch.Fin]);
            var e = Ears[side];
            var lit = side == 0;
            Tones(c, ear, e.Tones, core, shadow, fill);
            Trace(c, ear, e.Inner, Vector2.Zero);
            c.Fill(accShadow);
            Trace(c, ear, e.InnerLit, Vector2.Zero);
            c.Fill(acc);
            Trace(c, ear, e.Bands[0], Vector2.Zero);
            c.Fill(rust);
            Trace(c, ear, e.Bands[1], Vector2.Zero);
            c.Fill(accLight);
            Trace(c, ear, e.Bands[2], Vector2.Zero);
            c.Fill(rustLight);
            Trace(c, ear, e.Cap, Vector2.Zero);
            c.Fill(amberShadow);
            Trace(c, ear, e.FacetMid, Vector2.Zero);
            c.Fill(lit ? amber : amberLight);
            Trace(c, ear, e.FacetLit, Vector2.Zero);
            c.Fill(lit ? amberLight : amber);
            var g = amp * Glint(phase, 3 + side);
            Line(c, ear, e.Glint, Mix(amberHi, Spark, g), W(4f + (2f * g)));
            Line(c, ear, e.Break, ink, W(5f));
            Trace(c, ear, e.Outline, Vector2.Zero);
            c.Stroke(ink, W(10f));
            Sparkle(c, ear.P(e.Tip), g);
        }

        var nubX = U(NubC).X;
        var nubY = U(NubC).Y;
        var nubR = NubR * S;
        DrawNubs(c, q, CX, nubX, nubY, nubR, InkWidth, body, ink, fill: true);

        Trace(c, still, Body, Vector2.Zero);
        var bodyClip = Screen(c, still, Body, BodyScreen);
        c.Fill(core);
        Trace(c, still, Body, new Vector2(-5f, -5f));
        c.FillInPoly(bodyClip, shadow);
        Trace(c, still, Body, new Vector2(-12f, -11f));
        c.FillInPoly(bodyClip, fill);
        for (var i = 0; i < Stripes.Length; i++)
        {
            Trace(c, still, StripeLifts[i], Vector2.Zero);
            c.Fill(accLight with { W = accLight.W * 0.85f });
            Trace(c, still, Stripes[i], Vector2.Zero);
            c.Fill(rust);
        }

        Line(c, still, BodyRim, light with { W = light.W * 0.75f }, W(4f));
        Line(c, still, BodyLight, light, W(10f));
        c.Ellipse(still.P(new Vector2(250f, 206f)), 9f * S * q.Sx, 5f * S * q.Sy, hi);
        c.Ellipse(still.P(new Vector2(164f, 278f)), 4f * S * q.Sx, 4f * S * q.Sy, hi);
        Trace(c, still, Body, Vector2.Zero);
        c.Stroke(ink, InkWidth);

        Trace(c, still, Ruff, Vector2.Zero);
        c.Fill(accShadow);
        Trace(c, still, Ruff, new Vector2(-5f, -5f));
        c.Fill(accLight);

        var toe = ink with { W = ink.W * 0.45f };
        for (var side = 0; side < 2; side++)
        {
            Tones(c, still, PawTones[side], shadow, fill, light);
            Trace(c, still, Paws[side], Vector2.Zero);
            c.Stroke(ink, W(8f));
            for (var t = 0; t < Toes.Length; t += 2)
            {
                var a = side == 0 ? Toes[t] : Flip(Toes[t]);
                var b = side == 0 ? Toes[t + 1] : Flip(Toes[t + 1]);
                c.MoveTo(still.P(a));
                c.LineTo(still.P(b));
                c.Stroke(toe, W(4.5f), closed: false);
            }
        }

        if (blush > 0f)
        {
            for (var side = -1; side <= 1; side += 2)
            {
                c.Ellipse(q.Pt(CX + (side * BlushDx), BlushY), 14f * q.Ex, 9f * q.Ey, LineShell.BlushTint(blush));
            }
        }

        DrawEyes(
            c, Rig, eye,
            side => q.Pt(CX + (side * Rig.Dx), EyeY),
            q.Ex, q.Ey, eyeTint, ink);

        DrawNubs(c, q, CX, nubX, nubY, nubR, InkWidth, body, ink, fill: false, insideBody: p => LineCanvas.InPoly(p, BodyScreen));
    }

    /// <summary>A stroke width from the concept's own, keeping its ratio to the body outline.</summary>
    private static float W(float sketch) => sketch * InkWidth / BodyInk;

    /// <summary>How lit crystal <paramref name="i"/> of six is: a short eased bump as the glint passes.</summary>
    private static float Glint(float phase, int i)
    {
        var u = phase - (i / 6f);
        u -= MathF.Floor(u);
        var t = Math.Clamp(1f - (MathF.Abs(u - 0.08f) / 0.08f), 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    /// <summary>A four-point star on a crystal tip, sized by the glint.</summary>
    private static void Sparkle(LineCanvas c, Vector2 at, float g)
    {
        if (g < 0.05f)
        {
            return;
        }

        var r = 11f * MathF.Min(g, 1.5f);
        var w = r * 0.2f;
        Star[0] = at + new Vector2(0f, -r);
        Star[1] = at + new Vector2(w, -w);
        Star[2] = at + new Vector2(r, 0f);
        Star[3] = at + new Vector2(w, w);
        Star[4] = at + new Vector2(0f, r);
        Star[5] = at + new Vector2(-w, w);
        Star[6] = at + new Vector2(-r, 0f);
        Star[7] = at + new Vector2(-w, -w);
        c.MoveTo(Star[0]);
        for (var i = 1; i < Star.Length; i++)
        {
            c.LineTo(Star[i]);
        }

        c.Fill(at, Spark with { W = MathF.Min(1f, g * 1.4f) });
    }

    private static void DrawGeode(
        LineCanvas c, in Xf xf, Vector4 ink, Vector4 crust, Vector4 crustShadow, Vector4 hollow, Vector4 toothEdge,
        Vector4 tooth, float g)
    {
        var k = xf.Scale * KnobK;
        var at = xf.P(KnobPt(GeodeC));
        var inner = xf.P(KnobPt(GeodeC + new Vector2(1.5f, 1.5f)));
        c.Ellipse(at, GeodeRx * k, GeodeRy * k, crust, 32);
        c.EllipseStroke(at, GeodeRx * k, GeodeRy * k, ink, W(5f), 32);
        c.Ellipse(inner, (GeodeRx - 5f) * k, (GeodeRy - 5f) * k, crustShadow, 28);
        c.Ellipse(inner, (GeodeRx - 7f) * k, (GeodeRy - 7f) * k, hollow, 28);
        foreach (var (pts, lit) in Teeth)
        {
            Trace(c, xf, pts, Vector2.Zero);
            c.Fill(lit ? Mix(tooth, Spark, 0.5f) : tooth);
            Trace(c, xf, pts, Vector2.Zero);
            c.Stroke(toothEdge, W(1.5f));
        }

        var speck = (2.5f + (2f * g)) * k;
        c.Ellipse(xf.P(KnobPt(GeodeC + new Vector2(6.5f, 5.5f))), speck, speck, Mix(tooth, Spark, 0.6f + (0.4f * g)));
        Sparkle(c, xf.P(KnobPt(GeodeC + new Vector2(-8f, -6f))), g);
    }

    /// <summary>A material's three flat tones: the outline in the first, then its two copies
    /// shifted up-left (clipped at load), which leave the darker tones as a crescent low right.</summary>
    private static void Tones(LineCanvas c, in Xf xf, Vector2[][] tones, Vector4 dark, Vector4 mid, Vector4 lit)
    {
        Trace(c, xf, tones[0], Vector2.Zero);
        c.Fill(dark);
        Trace(c, xf, tones[1], Vector2.Zero);
        c.Fill(mid);
        Trace(c, xf, tones[2], Vector2.Zero);
        c.Fill(lit);
    }

    /// <summary>Starts a path along the part. An empty piece (clipped away entirely) leaves a
    /// single point, which fills and strokes as nothing rather than as the previous path.</summary>
    private static void Trace(LineCanvas c, in Xf xf, Vector2[] pts, Vector2 offset)
    {
        if (pts.Length == 0)
        {
            c.MoveTo(Vector2.Zero);
            return;
        }

        c.MoveTo(xf.P(pts[0] + offset));
        for (var i = 1; i < pts.Length; i++)
        {
            c.LineTo(xf.P(pts[i] + offset));
        }
    }

    private static void Line(LineCanvas c, in Xf xf, Vector2[] pts, Vector4 colour, float width)
    {
        Trace(c, xf, pts, Vector2.Zero);
        c.Stroke(colour, width, closed: false);
    }

    /// <summary>The part's outline in screen space, for a live clip.</summary>
    private static Vector2[] Screen(LineCanvas c, in Xf xf, Vector2[] pts, Vector2[] into)
    {
        for (var i = 0; i < pts.Length; i++)
        {
            into[i] = c.To(xf.P(pts[i]));
        }

        return into;
    }

    /// <summary>Sketch space to cell space.</summary>
    private static Vector2 U(Vector2 p) => new(CX + ((p.X - SketchCx) * S), Sole + ((p.Y - SketchGround) * S));

    private static Vector2 U(float x, float y) => U(new Vector2(x, y));

    private static Vector2 Flip(Vector2 p) => new((2f * SketchCx) - p.X, p.Y);

    private static Vector2[] Mirror(Vector2[] pts)
    {
        var outp = new Vector2[pts.Length];
        for (var i = 0; i < pts.Length; i++)
        {
            outp[i] = Flip(pts[i]);
        }

        return outp;
    }

    private static Vector2 KnobPt(Vector2 p) => KnobTo + ((p - KnobFrom) * KnobK);

    private static Vector2[] Knobbed(Vector2[] pts)
    {
        var outp = new Vector2[pts.Length];
        for (var i = 0; i < pts.Length; i++)
        {
            outp[i] = KnobPt(pts[i]);
        }

        return outp;
    }

    /// <summary>Carries the tail's far end out by <see cref="TailReach"/>, easing in from its root.</summary>
    private static Vector2[] Stretch(Vector2[] pts)
    {
        var outp = new Vector2[pts.Length];
        for (var i = 0; i < pts.Length; i++)
        {
            var t = Math.Clamp((pts[i].X - 360f) / 40f, 0f, 1f);
            outp[i] = pts[i] + new Vector2(TailReach * t, 0f);
        }

        return outp;
    }

    private static Vector2[] Shift(Vector2[] pts, Vector2 by)
    {
        var outp = new Vector2[pts.Length];
        for (var i = 0; i < pts.Length; i++)
        {
            outp[i] = pts[i] + by;
        }

        return outp;
    }

    /// <summary>The outline plus its two tone copies shifted up-left and clipped to the part.</summary>
    private static Vector2[][] Ramp(Vector2[] shape, float shadowShift, Vector2 baseShift)
    {
        var hull = Hull(shape);
        return
        [
            shape,
            ClipConvex(Shift(shape, new Vector2(-shadowShift, -shadowShift)), hull),
            ClipConvex(Shift(shape, -baseShift), hull),
        ];
    }

    private static EarParts BuildEar(bool mirror)
    {
        Vector2[] M(Vector2[] p) => mirror ? Mirror(p) : p;
        var ear = Parse(EarD);
        var hull = Hull(ear);
        var inner = Parse(EarInD);
        var rows = new[] { (166f, 179f), (179f, 186f), (186f, 195f) };
        var bands = new Vector2[rows.Length][];
        for (var i = 0; i < rows.Length; i++)
        {
            var (y1, y2) = rows[i];
            var d = string.Create(CultureInfo.InvariantCulture, $"M 40 {y1 - 4f} Q 110 {y1 + 8f} 240 {y1 - 14f} L 240 {y2 - 14f} Q 110 {y2 + 8f} 40 {y2 - 4f} Z");
            bands[i] = M(ClipConvex(Parse(d), hull));
        }

        var tones = Ramp(ear, 4f, new Vector2(9f, 8f));
        var tip = ear[0];
        foreach (var p in ear)
        {
            if (p.Y < tip.Y)
            {
                tip = p;
            }
        }

        return new EarParts(
            M(ear),
            [M(tones[0]), M(tones[1]), M(tones[2])],
            M(ClipConvex(inner, hull)),
            M(ClipConvex(Shift(inner, new Vector2(-4f, -4f)), hull)),
            bands,
            M(ClipConvex(Parse(EarCapD), hull)),
            M(ClipConvex(Parse(EarFacetMidD), hull)),
            M(ClipConvex(Parse(EarFacetLitD), hull)),
            M(Parse(EarBreakD)),
            M(Parse(EarGlintD)),
            mirror ? Flip(tip) : tip);
    }

    private static Vector2[][] BuildStripes(Vector2 by)
    {
        var list = new List<Vector2[]>();
        foreach (var d in StripeD)
        {
            var left = ClipConvex(Shift(Parse(d), by), BodyHull);
            list.Add(left);
            list.Add(Mirror(left));
        }

        return list.ToArray();
    }

    private static (Vector2[] Pts, bool Lit)[] BuildTeeth()
    {
        var cx = GeodeC.X + 1.5f;
        var cy = GeodeC.Y + 1.5f;
        var irx = GeodeRx - 7f;
        var iry = GeodeRy - 7f;
        Vector2 Rim(float t, float r) => new(cx + (MathF.Cos(t) * irx * r), cy + (MathF.Sin(t) * iry * r));
        var teeth = new (Vector2[], bool)[10];
        for (var k = 0; k < teeth.Length; k++)
        {
            var a = (k / 10f * MathF.PI * 2f) + 0.15f;
            var reach = k % 2 == 1 ? 0.42f : 0.52f;
            teeth[k] = (Knobbed([Rim(a - 0.34f, 1.05f), Rim(a, 1f - reach), Rim(a + 0.34f, 1.05f)]), MathF.Cos(a) + MathF.Sin(a) > 0f);
        }

        return teeth;
    }

    /// <summary>The concept's hexagonal prism: base at (x, y), pointing along <paramref name="deg"/>,
    /// the lit half on the upper side.</summary>
    private static Prism MakePrism(float x, float y, float deg, float len, float w)
    {
        var a = deg * MathF.PI / 180f;
        var u = new Vector2(MathF.Cos(a), MathF.Sin(a));
        var p = new Vector2(-u.Y, u.X);
        Vector2 Pt(float d, float s) => new(x + (u.X * d) + (p.X * s), y + (u.Y * d) + (p.Y * s));
        var sh = len - (w * 0.8f);
        var up = p.Y < 0f ? 1f : -1f;
        var ridge = up * w * 0.06f;
        return new Prism(
            [Pt(-6f, -w / 2f), Pt(sh, -w / 2f), Pt(len, 0f), Pt(sh, w / 2f), Pt(-6f, w / 2f)],
            [Pt(-6f, ridge), Pt(sh, ridge), Pt(sh, up * w / 2f), Pt(-6f, up * w / 2f)],
            [Pt(sh, -up * w / 2f), Pt(len, 0f), Pt(sh, ridge)],
            [Pt(sh, ridge), Pt(len, 0f), Pt(sh, up * w / 2f)],
            [Pt(sh * 0.2f, up * w * 0.3f), Pt(sh * 0.8f, up * w * 0.3f)],
            Pt(len, 0f));
    }

    /// <summary>Flattens an absolute M/L/C/Q/Z path, written with single spaces, into points.</summary>
    private static Vector2[] Parse(string d)
    {
        var t = d.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var outp = new List<Vector2>();
        var k = 0;
        var cmd = 'M';
        Vector2 Next()
        {
            var v = new Vector2(
                float.Parse(t[k], CultureInfo.InvariantCulture),
                float.Parse(t[k + 1], CultureInfo.InvariantCulture));
            k += 2;
            return v;
        }

        while (k < t.Length)
        {
            if (char.IsLetter(t[k][0]))
            {
                cmd = t[k][0];
                k++;
                continue;
            }

            var from = outp.Count > 0 ? outp[^1] : Vector2.Zero;
            switch (cmd)
            {
                case 'C':
                {
                    var c1 = Next();
                    var c2 = Next();
                    var to = Next();
                    for (var i = 1; i <= 10; i++)
                    {
                        var s = i / 10f;
                        var r = 1f - s;
                        Add(outp, (from * (r * r * r)) + (c1 * (3f * r * r * s)) + (c2 * (3f * r * s * s)) + (to * (s * s * s)));
                    }

                    break;
                }

                case 'Q':
                {
                    var c1 = Next();
                    var to = Next();
                    for (var i = 1; i <= 6; i++)
                    {
                        var s = i / 6f;
                        var r = 1f - s;
                        Add(outp, (from * (r * r)) + (c1 * (2f * r * s)) + (to * (s * s)));
                    }

                    break;
                }

                default:
                    Add(outp, Next());
                    break;
            }
        }

        if (outp.Count > 2 && Vector2.DistanceSquared(outp[0], outp[^1]) < 0.01f)
        {
            outp.RemoveAt(outp.Count - 1);
        }

        return outp.ToArray();
    }

    private static void Add(List<Vector2> pts, Vector2 p)
    {
        if (pts.Count == 0 || Vector2.DistanceSquared(pts[^1], p) > 0.01f)
        {
            pts.Add(p);
        }
    }

    private static float Cross(Vector2 a, Vector2 b, Vector2 p) => ((b.X - a.X) * (p.Y - a.Y)) - ((b.Y - a.Y) * (p.X - a.X));

    /// <summary>Monotone-chain convex hull, wound so the inside is where <see cref="Cross"/> is positive.</summary>
    private static Vector2[] Hull(Vector2[] pts)
    {
        var sorted = (Vector2[])pts.Clone();
        Array.Sort(sorted, (a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        var h = new Vector2[sorted.Length * 2];
        var n = 0;
        foreach (var p in sorted)
        {
            while (n >= 2 && Cross(h[n - 2], h[n - 1], p) <= 0f)
            {
                n--;
            }

            h[n++] = p;
        }

        var lower = n + 1;
        for (var i = sorted.Length - 2; i >= 0; i--)
        {
            while (n >= lower && Cross(h[n - 2], h[n - 1], sorted[i]) <= 0f)
            {
                n--;
            }

            h[n++] = sorted[i];
        }

        return h[..(n - 1)];
    }

    /// <summary>Sutherland-Hodgman: <paramref name="subject"/> clipped to a convex polygon wound as
    /// <see cref="Hull"/> returns it.</summary>
    private static Vector2[] ClipConvex(Vector2[] subject, Vector2[] clip)
    {
        var outp = new List<Vector2>(subject);
        for (var i = 0; i < clip.Length && outp.Count > 0; i++)
        {
            var a = clip[i];
            var b = clip[(i + 1) % clip.Length];
            var input = outp;
            outp = new List<Vector2>(input.Count + 4);
            for (var j = 0; j < input.Count; j++)
            {
                var p = input[j];
                var prev = input[(j + input.Count - 1) % input.Count];
                var dc = Cross(a, b, p);
                var dp = Cross(a, b, prev);
                if ((dc >= 0f) != (dp >= 0f))
                {
                    outp.Add(prev + ((p - prev) * (dp / (dp - dc))));
                }

                if (dc >= 0f)
                {
                    outp.Add(p);
                }
            }
        }

        return outp.ToArray();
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

    /// <summary>Pushes a colour away from its own grey, so a pale palette still yields a stone and a crystal.</summary>
    private static Vector4 Saturate(Vector4 v, float k)
    {
        var lum = (0.299f * v.X) + (0.587f * v.Y) + (0.114f * v.Z);
        return new Vector4(
            Math.Clamp(lum + ((v.X - lum) * k), 0f, 1f),
            Math.Clamp(lum + ((v.Y - lum) * k), 0f, 1f),
            Math.Clamp(lum + ((v.Z - lum) * k), 0f, 1f),
            v.W);
    }
}
