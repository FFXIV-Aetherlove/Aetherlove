namespace AetherOS.PetKit.Rendering.LineArt;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

using Dalamud.Bindings.ImGui;

using static AetherOS.PetKit.Rendering.LineArt.LineShell;

/// <summary>
/// The Riffle, drawn: the water evolution of the kit family, a round fox-cat kit sitting face-on
/// with finned ear-fans, wave crests on its brow and flanks, a scalloped chest frill and a tail
/// that ends in a broad two-lobed fin. Its idle is the concept's slow tail sway (3.4 s), with the
/// fin following a beat behind.
///
/// <para>The geometry is the approved concept's (<c>kits/water.svg</c>), kept in its own 512-unit
/// sketch space so the two can be diffed, and mapped into the cell by <see cref="U(Vector2)"/>.
/// The body path, face seat, paws, nubs and ruff are the base kit's numbers, shared with every
/// kit evolution. Each material is the concept's three flat tones: the deepest fill, then the
/// same outline shifted toward the light twice and clipped to itself.</para>
///
/// <para>Channels: Sx/Sy/Dy the body; <see cref="Ch.Phase"/> the tail sway and
/// <see cref="Ch.Amp"/> its size; <see cref="Ch.Fin"/> droops both ears in degrees (negative
/// perks them); <see cref="Ch.Neck"/> flicks the left ear alone.</para>
/// </summary>
public static class RiffleLineArt
{
    public const float Cell = 384f;

    public const float CX = 192f;

    private const float Sole = 309f;

    /// <summary>Sketch units to cell units.</summary>
    private const float S = 0.75f;

    private const float SketchCx = 256f;

    private const float SketchGround = 440f;

    /// <summary>One tail sway per 3.4 s, the concept's SMIL duration, as a beat rate.</summary>
    private const float WaveRate = 1f / 3.4f;

    /// <summary>The concept sways the tail from -5 to 3 degrees; a little more reads at pet size.</summary>
    private const float SwayGain = 1.3f;

    private const float FinLag = 0.08f;

    private const float FinFollow = 0.6f;

    private const float CoreV = 0.49f;

    private const float EarInk = 0.77f;

    private const float FinInk = 0.7f;

    private const float PawInk = 0.62f;

    private const float NubInk = 0.92f;

    private static readonly Vector2 TailPivot = new(330f, 420f);

    private static readonly Vector2 FinPivot = new(404f, 414f);

    private static readonly Vector2 EarPivot = new(190f, 240f);

    private static readonly Vector2 Deep = new(-4f, -4f);

    private static readonly Vector2 Lift = new(-8f, -7f);

    /// <summary>The sway's keys as (loop fraction, degrees), eased between, from the concept's SMIL.</summary>
    private static readonly Vector2[] SwayKeys = [new(0f, 0f), new(0.3f, -5f), new(0.55f, 0f), new(0.8f, 3f), new(1f, 0f)];

    private static readonly Shape Body = new("M 256 190 C 198 190 152 222 141 276 Q 133 291 117 301 Q 129 309 135 313 Q 126 327 120 336 Q 131 339 137 343 C 132 380 141 410 168 426 C 192 440 224 442 256 442 C 288 442 320 440 344 426 C 371 410 380 380 375 343 Q 381 339 392 336 Q 386 327 377 313 Q 383 309 395 301 Q 379 291 371 276 C 360 222 314 190 256 190 Z");

    private static readonly Shape Tail = new("M 330 394 C 356 380 386 382 406 396 C 414 402 416 414 410 424 C 398 440 370 448 346 447 C 334 446 324 444 318 440 Z");

    private static readonly Shape TailGloss = new("M 350 394 C 368 388 386 388 400 394");

    private static readonly Shape Fin = new("M 398 402 C 402 378 412 356 428 344 C 438 337 448 334 456 333 Q 459 334 457 338 C 451 356 442 376 434 392 C 444 402 453 414 458 430 Q 459 436 453 437 C 442 442 430 445 420 442 C 408 438 400 430 398 420 Z");

    private static readonly Shape FinStem = new("M 398 400 C 412 398 426 402 438 410 C 426 418 412 422 400 424 Z");

    private static readonly Shape FinGloss = new("M 410 394 C 412 378 418 364 428 354");

    private static readonly Shape[] FinRays = Rays(FinPivot, [new(432f, 346f), new(449f, 340f), new(449f, 424f), new(438f, 440f)], 0.34f, 0.86f, false);

    private const string EarPath = "M 152 272 C 134 264 114 252 100 234 Q 103.8 218.8 90 200 Q 100.9 188.3 96 168 Q 112.4 159.3 116 138 C 160 140 200 168 222 208 Z";

    /// <summary>The body-toned band where the ear meets the head: the concept's root patch, as
    /// the part of it that lands on the ear.</summary>
    private const string EarRootPath = "M 150 276 C 160 246 184 222 224 206 L 222 208 L 152 272 Z";

    private const string EarGlossPath = "M 132 150 C 150 150 170 160 184 174";

    private static readonly Vector2[] EarTips = [new(100f, 234f), new(90f, 200f), new(96f, 168f), new(116f, 138f)];

    private static readonly Shape[] Ear = [new(EarPath), new(EarPath, mirror: true)];

    private static readonly Shape[] EarRoot = [new(EarRootPath), new(EarRootPath, mirror: true)];

    private static readonly Shape[] EarGloss = [new(EarGlossPath), new(EarGlossPath, mirror: true)];

    private static readonly Shape[][] EarRays = [Rays(EarPivot, EarTips, 0.4f, 0.84f, false), Rays(EarPivot, EarTips, 0.4f, 0.84f, true)];

    private static readonly Shape Ruff = new("M 206 386 Q 256 366 306 386 Q 316 392 312 400 C 308 412 296 416 288 410 C 282 420 268 422 262 414 C 254 422 240 422 234 412 C 226 418 212 416 208 406 Q 196 396 206 386 Z");

    private const string PawPath = "M 170 444 C 163 426 175 411 199 411 C 223 411 235 426 228 444 Q 218 449 208 445 Q 199 450 190 445 Q 180 449 170 444 Z";

    private static readonly Shape[] Paw = [new(PawPath), new(PawPath, mirror: true)];

    private static readonly Shape[] Toes =
    [
        new("M 190 432 L 189 441"),
        new("M 208 432 L 209 441"),
        new("M 190 432 L 189 441", mirror: true),
        new("M 208 432 L 209 441", mirror: true),
    ];

    private static readonly Shape RimLight = new("M 366 300 C 372 344 364 388 330 418");

    private static readonly Shape CrownGloss = new("M 184 214 C 198 204 214 199 232 198");

    private static readonly Shape FlankGloss = new("M 152 300 C 150 290 150 282 152 274");

    private static readonly Vector2 Speck = new(248f, 199f);

    /// <summary>The wave crests as centrelines, brow and lower flank on each side. They enter
    /// from the outline, curl back over themselves and are clipped to the body.</summary>
    private static readonly Shape[] Crests =
    [
        Crest(148f, 236f, 38f, -8f, 9f, 210f, false),
        Crest(148f, 236f, 38f, -8f, 9f, 210f, true),
        Crest(122f, 394f, 50f, 2f, 10f, 215f, false),
        Crest(122f, 394f, 50f, 2f, 10f, 215f, true),
    ];

    private static readonly float[] CrestWidth = [18f, 18f, 20f, 20f];

    private const float CrestTaper = 0.2f;

    private static readonly Vector2 CrestDrop = new(2f, 3f);

    private static readonly Vector2 NubC = new(139f, 356f);

    private const float NubR = 16f;

    private static readonly float NubX = U(NubC).X;

    private static readonly float NubY = U(NubC).Y;

    /// <summary>The species face sits at (256, 300) in the concept, at scale 0.9.</summary>
    private static readonly float EyeY = U(SketchCx, 300f).Y;

    private static readonly float MouthY = EyeY + 42f;

    private const float FaceLift = 42f;

    private const float CheekDx = 66.2f;

    private static readonly float CheekY = U(SketchCx, 339.6f).Y;

    private const float CheekRx = 12.8f;

    private const float CheekRy = 8.1f;

    private static readonly EyeRig Rig = new(
        Dx: 29f, Y: 0f, Rx: 25.3f, Ry: 31.7f,
        PupilRx: 17.5f, PupilRy: 23f, RingW: 8.5f, PupilOut: 3.7f,
        BigDx: 7.9f, BigDy: 12.9f, BigR: 6.8f,
        SmallDx: 6.4f, SmallDy: 10.6f, SmallR: 3.4f,
        ShutBow: 15.6f, LashW: 9.5f);

    public static float InkWidth { get; set; } = 10f;

    /// <summary>Soft fur on a round kit: a little give, and ears that arrive late.</summary>
    public static readonly Material Stuff = new(Springiness: 0.25f, TrimLag: 0.55f);

    private static Key K(
        float sx, float sy, float dy, float fin, float flick, float amp, float phase,
        EyeState eye, bool blush = false, float rate = 1f)
    {
        var c = Neutral();
        c[(int)Ch.Sx] = sx;
        c[(int)Ch.Sy] = sy;
        c[(int)Ch.Dy] = dy;
        c[(int)Ch.Fin] = fin;
        c[(int)Ch.Neck] = flick;
        c[(int)Ch.Amp] = amp;
        c[(int)Ch.Phase] = phase;
        c[(int)Ch.Spin] = WaveRate * rate;
        return new Key(c, eye, blush);
    }

    // sx, sy, dy, fin, flick, amp, phase, eye, blush, rate
    private static readonly Key[] Poses =
    [
        // idle 0-16, 5 fps, loop: one slow breath while the tail sways once, as the concept does
        K(1.000f, 1.000f, 0.0f, 0.0f, 0f, 1f, 0f / 17f, Open),
        K(0.998f, 1.003f, -0.5f, -0.4f, 0f, 1f, 1f / 17f, Open),
        K(0.997f, 1.005f, -1.0f, -0.8f, 0f, 1f, 2f / 17f, Open),
        K(0.996f, 1.007f, -1.3f, -1.1f, 0f, 1f, 3f / 17f, Open),
        K(0.995f, 1.008f, -1.5f, -1.2f, 0f, 1f, 4f / 17f, Open),
        K(0.995f, 1.008f, -1.4f, -1.2f, 0f, 1f, 5f / 17f, Open),
        K(0.996f, 1.006f, -1.2f, -1.0f, 0f, 1f, 6f / 17f, Open),
        K(0.997f, 1.004f, -0.8f, -0.6f, 0f, 1f, 7f / 17f, Open),
        K(0.999f, 1.001f, -0.3f, -0.2f, 0f, 1f, 8f / 17f, Open),
        K(1.001f, 0.999f, 0.3f, 0.2f, 0f, 1f, 9f / 17f, Open),
        K(1.003f, 0.996f, 0.8f, 0.6f, 0f, 1f, 10f / 17f, Open),
        K(1.004f, 0.994f, 1.2f, 1.0f, 0f, 1f, 11f / 17f, Open),
        K(1.005f, 0.992f, 1.4f, 1.2f, 0f, 1f, 12f / 17f, Open),
        K(1.005f, 0.992f, 1.5f, 1.2f, 0f, 1f, 13f / 17f, Open),
        K(1.004f, 0.993f, 1.3f, 1.1f, 0f, 1f, 14f / 17f, Open),
        K(1.003f, 0.995f, 1.0f, 0.8f, 0f, 1f, 15f / 17f, Open),
        K(1.002f, 0.997f, 0.5f, 0.4f, 0f, 1f, 16f / 17f, Open),

        // blink 17-19
        K(1f, 1f, 0f, 0f, 0f, 1f, 0f, Open),
        K(1f, 1f, 0f, 0f, 0f, 1f, 0f, Shut),
        K(1f, 1f, 0f, 0f, 0f, 1f, 0f, HalfShut),

        // boop 20-25, 12 fps: the ears flatten and spring back, the left one flicks, the tail thrashes
        K(0.970f, 1.030f, -1.0f, -3f, 0f, 1.2f, 0f, Wide),
        K(1.090f, 0.910f, 4.0f, 9f, 4f, 1.6f, 0f, Wide),
        K(1.110f, 0.890f, 5.0f, 12f, 8f, 1.8f, 0f, Squint),
        K(0.940f, 1.070f, -4.0f, -8f, -6f, 1.6f, 0f, Wide),
        K(1.030f, 0.980f, 1.0f, -2f, 2f, 1.3f, 0f, Open),
        K(1.000f, 1.000f, 0.0f, 0f, 0f, 1f, 0f, Happy, true),

        // nap 26-31, 6 fps, loop: the ears droop and the tail barely stirs, slower
        K(1.030f, 0.970f, 3.0f, 14f, 0f, 0.35f, 0f, Shut, true, 0.6f),
        K(1.038f, 0.962f, 3.5f, 15f, 0f, 0.35f, 0f, Shut, true, 0.6f),
        K(1.045f, 0.955f, 4.0f, 16f, 0f, 0.35f, 0f, Shut, true, 0.6f),
        K(1.040f, 0.960f, 3.8f, 15.5f, 0f, 0.35f, 0f, Shut, true, 0.6f),
        K(1.035f, 0.965f, 3.4f, 14.8f, 0f, 0.35f, 0f, Shut, true, 0.6f),
        K(1.031f, 0.969f, 3.1f, 14.2f, 0f, 0.35f, 0f, Shut, true, 0.6f),

        // hop 32-41, 12 fps: the ears trail on the way up, float at the top and flop on landing
        K(1.060f, 0.940f, 3f, 3f, 0f, 1.3f, 0f, Open),
        K(1.120f, 0.880f, 6f, 6f, 0f, 1.3f, 0f, Open),
        K(0.940f, 1.090f, -8f, 10f, 0f, 1.3f, 0f, Wide),
        K(0.920f, 1.120f, -26f, 12f, 0f, 1.3f, 0f, Wide),
        K(0.940f, 1.080f, -34f, 2f, 0f, 1.3f, 0f, Open),
        K(0.960f, 1.050f, -26f, -6f, 0f, 1.3f, 0f, Open),
        K(0.980f, 1.020f, -10f, -8f, 0f, 1.3f, 0f, Wide),
        K(1.140f, 0.870f, 6f, 14f, 0f, 1.3f, 0f, Squint),
        K(0.970f, 1.050f, -4f, -3f, 0f, 1.1f, 0f, Open),
        K(1.000f, 1.000f, 0f, 0f, 0f, 1f, 0f, Open),

        // 42-46: the rest-registered eye rungs
        K(1f, 1f, 0f, 0f, 0f, 1f, 0f, ThreeQ),
        K(1f, 1f, 0f, 0f, 0f, 1f, 0f, HalfShut),
        K(1f, 1f, 0f, 0f, 0f, 1f, 0f, Quarter),
        K(1f, 1f, 0f, 0f, 0f, 1f, 0f, Drowsy),
        K(1f, 1f, 0f, 0f, 0f, 1f, 0f, Heavy),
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

    /// <summary>Sketch space to cell space.</summary>
    private static Vector2 U(Vector2 p) => new(CX + ((p.X - SketchCx) * S), Sole + ((p.Y - SketchGround) * S));

    private static Vector2 U(float x, float y) => U(new Vector2(x, y));

    public static Vector2 Anchor0(string name) => name switch
    {
        "head" => U(SketchCx, 190f),
        "face" => new Vector2(CX, EyeY - FaceLift),
        "body" => new Vector2(CX, 262f),
        "handL" => new Vector2(NubX, NubY),
        "handR" => new Vector2((2f * CX) - NubX, NubY),
        "mouth" => new Vector2(CX, MouthY),
        "earL" => U(178f, 214f),
        "earR" => U((2f * SketchCx) - 178f, 214f),
        "tail" => U(170f, 418f),
        _ => new Vector2(CX, 262f),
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
            return FaceXf(q).Apply(rest);
        }

        if (name == "earL")
        {
            return BodyXf(q).After(EarTurn(c, 0)).Apply(rest);
        }

        if (name == "earR")
        {
            return BodyXf(q).After(EarTurn(c, 1)).Apply(rest);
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
        var bx = BodyXf(q);
        c.Begin(dl, bottomCentre, displaySize, Cell, outer, flip);

        var core = Tint(body, CoreV);
        var shade = Tint(body, Shadow);
        var fill = Tint(body, Base);
        var light = Tint(body, Rim);
        var high = Mix(light, Spark, 0.6f);
        var accShade = Tint(accent, AccShadow);
        var accFill = Tint(accent, AccBase);
        var accLight = Tint(accent, AccRim);
        var accCore = Mix(accShade, fill, 0.5f);

        var amp = MathF.Max(0f, trimCh[(int)Ch.Amp]);
        var phase = ch[(int)Ch.Phase];
        var tail = bx.After(Turn(TailPivot, Sway(phase) * SwayGain * amp));
        var fin = tail.After(Turn(FinPivot, Sway(phase - FinLag) * FinFollow * amp));

        Paint(c, Tail, tail, core, shade, fill, new Vector2(-5f, -5f), new Vector2(-9f, -9f));
        Line(c, TailGloss, tail, light, 6f * S);
        Outline(c, Tail, tail, ink, InkWidth * EarInk);

        var finClip = Paint(c, Fin, fin, accCore, accShade, accFill, Deep, new Vector2(-7f, -7f));
        Trace(c, FinStem, fin, Vector2.Zero);
        c.FillInPoly(finClip, fill with { W = fill.W * 0.35f });
        foreach (var ray in FinRays)
        {
            Line(c, ray, fin, shade with { W = shade.W * 0.5f }, 5f * S);
        }

        Line(c, FinGloss, fin, accLight, 5f * S);
        Outline(c, Fin, fin, ink, InkWidth * FinInk);

        for (var i = 0; i < 2; i++)
        {
            var ex = bx.After(EarTurn(ch, i));
            var earClip = Paint(c, Ear[i], ex, accCore, accShade, accFill, Deep, Lift);
            foreach (var ray in EarRays[i])
            {
                Line(c, ray, ex, shade with { W = shade.W * 0.55f }, 6f * S);
            }

            Trace(c, EarRoot[i], ex, new Vector2(-5f, -5f));
            c.FillInPoly(earClip, fill);
            Line(c, EarGloss[i], ex, accLight, 6f * S);
            Outline(c, Ear[i], ex, ink, InkWidth * EarInk);
        }

        DrawNubs(c, q, CX, NubX, NubY, NubR, InkWidth * NubInk, body, ink, fill: true);

        var bodyClip = Paint(c, Body, bx, core, shade, fill, new Vector2(-5f, -5f), new Vector2(-12f, -11f));
        for (var i = 0; i < Crests.Length; i++)
        {
            Band(c, Crests[i], bx, CrestDrop, CrestWidth[i]);
            c.FillBandIn(bodyClip, core);
        }

        for (var i = 0; i < Crests.Length; i++)
        {
            Band(c, Crests[i], bx, Vector2.Zero, CrestWidth[i]);
            c.FillBandIn(bodyClip, accFill);
        }

        Line(c, RimLight, bx, light with { W = light.W * 0.8f }, 4f * S);
        Line(c, CrownGloss, bx, high, 10f * S);
        c.Ellipse(bx.Of(Speck), 5.5f * S * q.Sx, 5.5f * S * q.Sy, high);
        Line(c, FlankGloss, bx, high with { W = high.W * 0.9f }, 7f * S);
        Outline(c, Body, bx, ink, InkWidth);
        var bodyCell = (Vector2[])Body.Pts.Clone();

        Trace(c, Ruff, bx, Vector2.Zero);
        c.Fill(accShade);
        Trace(c, Ruff, bx, new Vector2(-5f, -5f));
        c.Fill(accLight);

        for (var i = 0; i < 2; i++)
        {
            Paint(c, Paw[i], bx, shade, fill, light, new Vector2(-3f, -3f), new Vector2(-6f, -6f));
            Outline(c, Paw[i], bx, ink, InkWidth * PawInk);
        }

        foreach (var toe in Toes)
        {
            Line(c, toe, bx, ink with { W = ink.W * 0.4f }, 4f * S);
        }

        var face = FaceXf(q);
        var cheek = Mix(accLight, Spark, 0.3f);
        for (var side = -1; side <= 1; side += 2)
        {
            var at = face.Apply(new Vector2(CX + (side * CheekDx), CheekY));
            c.Ellipse(at, CheekRx * q.Ex, CheekRy * q.Ey, cheek);
            if (blush > 0f)
            {
                c.Ellipse(at, CheekRx * q.Ex, CheekRy * q.Ey, LineShell.BlushTint(blush));
            }
        }

        DrawEyes(
            c, Rig, eye,
            side => face.Apply(new Vector2(CX + (side * Rig.Dx), EyeY)),
            q.Ex, q.Ey, eyeTint, ink);

        DrawNubs(c, q, CX, NubX, NubY, NubR, InkWidth * NubInk, body, ink, fill: false, insideBody: p => LineCanvas.InPoly(p, bodyCell));
    }

    /// <summary>An ear's turn about its root. Positive <see cref="Ch.Fin"/> droops both ears
    /// outward, which turns the left one anticlockwise on screen and the right one clockwise.</summary>
    private static Xf EarTurn(Channels c, int side)
    {
        var droop = c[(int)Ch.Fin];
        return side == 0
            ? Turn(EarPivot, -(droop + c[(int)Ch.Neck]))
            : Turn(Mirror(EarPivot), droop);
    }

    /// <summary>The tail's sway at a point in its loop, in degrees; negative lifts the tip.</summary>
    private static float Sway(float phase)
    {
        var u = phase - MathF.Floor(phase);
        for (var i = 1; i < SwayKeys.Length; i++)
        {
            if (u <= SwayKeys[i].X)
            {
                var a = SwayKeys[i - 1];
                var b = SwayKeys[i];
                var t = (u - a.X) / (b.X - a.X);
                var e = t * t * (3f - (2f * t));
                return a.Y + ((b.Y - a.Y) * e);
            }
        }

        return 0f;
    }

    private static Vector2 Mirror(Vector2 p) => new((2f * SketchCx) - p.X, p.Y);

    /// <summary>An affine map on cell points: a rotation about a pivot, a pose, or both.</summary>
    private readonly record struct Xf(float A, float B, float C, float D, float Tx, float Ty)
    {
        public Vector2 Apply(Vector2 p) => new((this.A * p.X) + (this.B * p.Y) + this.Tx, (this.C * p.X) + (this.D * p.Y) + this.Ty);

        public Vector2 Of(Vector2 sketch) => this.Apply(U(sketch));

        /// <summary>This map applied after <paramref name="inner"/>.</summary>
        public Xf After(Xf inner) => new(
            (this.A * inner.A) + (this.B * inner.C),
            (this.A * inner.B) + (this.B * inner.D),
            (this.C * inner.A) + (this.D * inner.C),
            (this.C * inner.B) + (this.D * inner.D),
            (this.A * inner.Tx) + (this.B * inner.Ty) + this.Tx,
            (this.C * inner.Tx) + (this.D * inner.Ty) + this.Ty);
    }

    private static Xf BodyXf(LinePose q) =>
        new(q.Sx, 0f, 0f, q.Sy, CX - (CX * q.Sx), Sole - (Sole * q.Sy) + q.Dy);

    /// <summary>The face plate: carried by the body at eye level, taking half the squash so the
    /// face stays readable.</summary>
    private static Xf FaceXf(LinePose q)
    {
        var at = q.Pt(CX, EyeY);
        return new Xf(q.Ex, 0f, 0f, q.Ey, at.X - (CX * q.Ex), at.Y - (EyeY * q.Ey));
    }

    /// <summary>A rotation about a sketch-space pivot, in cell space; positive turns clockwise on screen.</summary>
    private static Xf Turn(Vector2 pivotSketch, float degrees)
    {
        var p = U(pivotSketch);
        var a = degrees * MathF.PI / 180f;
        var cos = MathF.Cos(a);
        var sin = MathF.Sin(a);
        return new Xf(cos, -sin, sin, cos, p.X - ((cos * p.X) - (sin * p.Y)), p.Y - ((sin * p.X) + (cos * p.Y)));
    }

    /// <summary>A concept path sampled once into rest cell space, with a buffer it is posed into each frame.</summary>
    private sealed class Shape
    {
        public Shape(string d, bool mirror = false)
        {
            this.Rest = Sample(d, mirror);
            this.Pts = new Vector2[this.Rest.Length];
        }

        public Shape(Vector2[] sketch)
        {
            this.Rest = new Vector2[sketch.Length];
            for (var i = 0; i < sketch.Length; i++)
            {
                this.Rest[i] = U(sketch[i]);
            }

            this.Pts = new Vector2[this.Rest.Length];
        }

        public Vector2[] Rest { get; }

        public Vector2[] Pts { get; }
    }

    /// <summary>Poses a shape into its buffer, shifted first by a sketch-space offset.</summary>
    private static void Pose(Shape s, in Xf xf, Vector2 shift)
    {
        var d = shift * S;
        for (var i = 0; i < s.Rest.Length; i++)
        {
            s.Pts[i] = xf.Apply(s.Rest[i] + d);
        }
    }

    /// <summary>Poses a shape and lays it on the canvas as the current path.</summary>
    private static void Trace(LineCanvas c, Shape s, in Xf xf, Vector2 shift)
    {
        Pose(s, xf, shift);
        c.MoveTo(s.Pts[0]);
        for (var i = 1; i < s.Pts.Length; i++)
        {
            c.LineTo(s.Pts[i]);
        }
    }

    /// <summary>The concept's three-tone material: the deepest fill, then the outline shifted
    /// twice toward the light and clipped to itself. Returns the clip for marks painted on it.</summary>
    private static Vector2[] Paint(LineCanvas c, Shape s, in Xf xf, Vector4 deep, Vector4 mid, Vector4 top, Vector2 midShift, Vector2 topShift)
    {
        Trace(c, s, xf, Vector2.Zero);
        var clip = c.Capture();
        c.Fill(deep);
        Trace(c, s, xf, midShift);
        c.FillInPoly(clip, mid);
        Trace(c, s, xf, topShift);
        c.FillInPoly(clip, top);
        return clip;
    }

    private static void Outline(LineCanvas c, Shape s, in Xf xf, Vector4 colour, float width)
    {
        Trace(c, s, xf, Vector2.Zero);
        c.Stroke(colour, width);
    }

    private static void Line(LineCanvas c, Shape s, in Xf xf, Vector4 colour, float width)
    {
        Trace(c, s, xf, Vector2.Zero);
        c.Stroke(colour, width, closed: false);
    }

    private static void Band(LineCanvas c, Shape s, in Xf xf, Vector2 shift, float width)
    {
        Pose(s, xf, shift);
        c.BandPath(s.Pts, width * S, width * S * CrestTaper);
    }

    /// <summary>A wave crest's centreline, as the concept's generator builds it: a straight run in
    /// from the outline, then an arc that turns back over itself.</summary>
    private static Shape Crest(float bx, float by, float len, float deg, float r, float turn, bool mirror)
    {
        const int Run = 4;
        const int Curl = 12;
        var pts = new Vector2[Run + Curl + 1];
        var a0 = deg * MathF.PI / 180f;
        var sgn = MathF.Sign(turn);
        for (var i = 0; i <= Run; i++)
        {
            var k = len * i / Run;
            pts[i] = new Vector2(bx + (MathF.Cos(a0) * k), by + (MathF.Sin(a0) * k));
        }

        var s = pts[Run];
        var n = new Vector2(-MathF.Sin(a0) * sgn, MathF.Cos(a0) * sgn);
        var centre = s - (n * r);
        var start = MathF.Atan2(s.Y - centre.Y, s.X - centre.X);
        var sweep = MathF.Abs(turn) * MathF.PI / 180f;
        for (var i = 1; i <= Curl; i++)
        {
            var a = start - (sgn * sweep * i / Curl);
            pts[Run + i] = centre + new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r);
        }

        if (mirror)
        {
            for (var i = 0; i < pts.Length; i++)
            {
                pts[i] = Mirror(pts[i]);
            }
        }

        return new Shape(pts);
    }

    /// <summary>Fin rays: straight strokes from a pivot toward each tip, between two fractions of the way.</summary>
    private static Shape[] Rays(Vector2 pivot, Vector2[] tips, float from, float to, bool mirror)
    {
        var outp = new Shape[tips.Length];
        for (var i = 0; i < tips.Length; i++)
        {
            var a = pivot + ((tips[i] - pivot) * from);
            var b = pivot + ((tips[i] - pivot) * to);
            if (mirror)
            {
                a = Mirror(a);
                b = Mirror(b);
            }

            outp[i] = new Shape([a, b]);
        }

        return outp;
    }

    /// <summary>An absolute SVG path (M, L, Q, C, Z) sampled into rest cell space.</summary>
    private static Vector2[] Sample(string d, bool mirror)
    {
        const int Steps = 10;
        var tok = d.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var pts = new List<Vector2>();
        var i = 0;
        var cmd = 'M';
        Vector2 Pt()
        {
            var x = float.Parse(tok[i], CultureInfo.InvariantCulture);
            var y = float.Parse(tok[i + 1], CultureInfo.InvariantCulture);
            i += 2;
            return U(mirror ? (2f * SketchCx) - x : x, y);
        }

        while (i < tok.Length)
        {
            if (char.IsLetter(tok[i][0]))
            {
                cmd = tok[i][0];
                i++;
                continue;
            }

            switch (cmd)
            {
                case 'Q':
                {
                    var a = pts[^1];
                    var b = Pt();
                    var e = Pt();
                    for (var k = 1; k <= Steps; k++)
                    {
                        var t = k / (float)Steps;
                        var u = 1f - t;
                        pts.Add((a * (u * u)) + (b * (2f * u * t)) + (e * (t * t)));
                    }

                    break;
                }

                case 'C':
                {
                    var a = pts[^1];
                    var b = Pt();
                    var e = Pt();
                    var f = Pt();
                    for (var k = 1; k <= Steps; k++)
                    {
                        var t = k / (float)Steps;
                        var u = 1f - t;
                        pts.Add((a * (u * u * u)) + (b * (3f * u * u * t)) + (e * (3f * u * t * t)) + (f * (t * t * t)));
                    }

                    break;
                }

                default:
                {
                    pts.Add(Pt());
                    break;
                }
            }
        }

        if (pts.Count > 2 && Vector2.DistanceSquared(pts[0], pts[^1]) < 0.01f)
        {
            pts.RemoveAt(pts.Count - 1);
        }

        return pts.ToArray();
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
