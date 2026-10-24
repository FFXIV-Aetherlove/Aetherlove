namespace AetherOS.PetKit.Rendering.LineArt;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

using Dalamud.Bindings.ImGui;

using static AetherOS.PetKit.Rendering.LineArt.LineShell;

/// <summary>
/// The Lilt, drawn: the wind kit. The base kit's sitting fox-cat body, face, paws and nubs, with
/// swept-back leaf-feather ears, a slim tail that fans into three leaf plumes, a two-leaf sprig at
/// the crown's edge and an accent swirl on each flank. Its idle is the concept's ear lift in the
/// breeze; the plumes and the sprig ripple on the creature's own beat through every clip.
///
/// <para>The geometry is the approved concept's (<c>kits/wind.svg</c>), path data verbatim in its
/// 512-unit sketch space and mapped into the cell by <see cref="U(Vector2)"/>. Every part is flat
/// tones: a base fill, then the concept's shifted-and-clipped shadow and core, built once at load
/// as the outline swept up-left and clamped inside the shape. Fills are triangulated once at load,
/// because the leaf ears and plumes are not star-shaped about any point.</para>
///
/// <para>Channels: Sx/Sy/Dy the body; <see cref="Ch.Fin"/> the ear lift in degrees;
/// <see cref="Ch.Sway"/> the tail; <see cref="Ch.Phase"/> the breeze ripple, <see cref="Ch.Amp"/>
/// its size and <see cref="Ch.Spin"/> its rate; <see cref="Ch.Retreat"/> folds the ears. Ears and
/// tail take their angles from the trim pose, so they trail the body.</para>
/// </summary>
public static class LiltLineArt
{
    public const float Cell = 384f;

    public const float CX = 192f;

    private const float Sole = 309f;

    /// <summary>Sketch units to cell units.</summary>
    private const float S = 0.75f;

    private const float SketchCx = 256f;

    private const float SketchGround = 440f;

    private const int CurveSteps = 12;

    /// <summary>The concept's body line is 13 units; every ink width is scaled by the same ratio.</summary>
    private const float ConceptInk = 13f;

    private const float CoreV = 118f / 255f;

    private const float RestBlush = 0.45f;

    private const float FlutterRate = 1f / 1.6f;

    private const float PlumeFlutter = 5f;

    private const float SprigFlutter = 4f;

    private const float EarFlutter = 1.2f;

    /// <summary>Degrees of ear and tail drag per unit the trim pose trails the body's lift.</summary>
    private const float EarDrag = 0.35f;

    private const float MaxDrag = 12f;

    private const float FoldDegrees = 12f;

    private const string BodyPath =
        "M 256 190 C 198 190 152 222 141 276 Q 133 291 117 301 Q 129 309 135 313 Q 126 327 120 336 " +
        "Q 131 339 137 343 C 132 380 141 410 168 426 C 192 440 224 442 256 442 C 288 442 320 440 344 426 " +
        "C 371 410 380 380 375 343 Q 381 339 392 336 Q 386 327 377 313 Q 383 309 395 301 Q 379 291 371 276 " +
        "C 360 222 314 190 256 190 Z";

    private const string EarPath =
        "M 222 212 C 196 176 150 146 104 136 C 84 132 66 124 52 108 Q 62 134 86 150 L 74 156 " +
        "Q 88 174 110 178 L 98 186 Q 122 200 152 198 Q 172 198 186 216 Z";

    private const string EarInnerPath =
        "M 212 218 C 188 186 148 158 106 148 Q 86 144 70 128 Q 100 158 130 172 Q 158 186 176 214 Z";

    private const string EarVeinPath = "M 196 226 C 166 196 120 162 68 124";

    private const string EarRibsPath = "M 86 150 L 100 150 M 110 178 L 126 170";

    private const string StalkPath =
        "M 318 400 C 346 390 378 388 400 390 Q 414 394 414 406 Q 410 418 398 422 C 372 434 342 444 312 440 Z";

    private const string StalkShinePath = "M 346 394 C 366 390 384 389 400 392";

    private static readonly string[] PlumePaths =
    [
        "M 404 406 C 428 377.8 459.1 337.6 434 298 C 427.6 319.5 414.9 368.3 404 406 Z",
        "M 404 406 C 432 399.6 469.8 389.1 466 350 C 452.6 360.1 425.5 386.2 404 406 Z",
        "M 404 406 C 421.7 416.2 446.4 430 464 408 C 452.1 403.8 425.1 404.9 404 406 Z",
    ];

    private static readonly string[] PlumeVeinPaths =
    [
        "M 419.1 375.3 Q 434.8 344.8 437.7 310.7",
        "M 426.2 393.2 Q 448.8 380.9 463.8 360.1",
        "M 421.9 409.7 Q 439.8 413.8 457.9 411.3",
    ];

    /// <summary>Each plume's accent tip: a disc on the tip, clipped to the plume.</summary>
    private static readonly (Vector2 At, float R)[] PlumeTips =
    [
        (new Vector2(434f, 298f), 47.1f),
        (new Vector2(466f, 350f), 35.1f),
        (new Vector2(464f, 408f), 25.2f),
    ];

    private static readonly Vector2 TipLift = new(-4f, -5f);

    private const string SprigAPath = "M 256 206 C 262 182 280 166 304 160 Q 316 158 314 166 C 300 176 290 192 282 212 Z";

    private const string SprigBPath = "M 260 210 C 260 190 268 174 282 164 Q 290 159 290 167 C 284 180 282 196 282 212 Z";

    private const string SprigVeinPath = "M 268 204 Q 284 180 306 166";

    private const string RuffPath =
        "M 206 386 Q 256 364 306 386 Q 316 398 306 406 Q 296 418 280 410 Q 268 420 252 414 " +
        "Q 238 420 226 410 Q 210 414 204 402 Q 198 394 206 386 Z";

    private const string SwirlPath = "M 138 398 C 150 384 174 382 186 394 C 196 405 188 416 177 414 C 168 412 167 402 175 400";

    private const string PawPath =
        "M 170 444 C 163 426 175 411 199 411 C 223 411 235 426 228 444 Q 218 449 208 445 Q 199 450 190 445 Q 180 449 170 444 Z";

    private const string ToesPath = "M 190 432 L 189 441 M 208 432 L 209 441";

    private const string ShineRightPath = "M 366 300 C 372 344 364 388 330 418";

    private const string ShineLeftPath = "M 166 252 C 176 226 202 204 234 198";

    private static readonly Vector2 EarPivot = new(196f, 236f);

    private static readonly Vector2 TailPivot = new(330f, 420f);

    private static readonly Vector2 Hub = new(404f, 406f);

    private static readonly Vector2 SprigPivot = new(282f, 212f);

    private static readonly Vector2 NubC = new(139f, 356f);

    private const float NubR = 15f;

    /// <summary>Where a worn ear sits: on the drawn ear, a third of the way out from its root.</summary>
    private static readonly Vector2 EarSeat = new(170f, 196f);

    /// <summary>A worn tail is a second tail, seated inside the left hip, away from the drawn one.</summary>
    private static readonly Vector2 TailSeat = new(186f, 404f);

    private static readonly float NubX = U(NubC).X;

    private static readonly float NubY = U(NubC).Y;

    private const float EyeY = 204f;

    private const float MouthY = 252f;

    private const float FaceLift = 42f;

    private const float CrownY = 121.5f;

    private const float BodyY = 272f;

    private const float BlushDx = 66f;

    private const float BlushY = 234f;

    private const float BlushRx = 12.8f;

    private const float BlushRy = 8.1f;

    private static readonly EyeRig Rig = new(
        Dx: 29f, Y: EyeY, Rx: 25.8f, Ry: 32.4f,
        PupilRx: 17.9f, PupilRy: 23.5f, RingW: 8.5f, PupilOut: 3.8f,
        BigDx: 8.1f, BigDy: 13.2f, BigR: 7f,
        SmallDx: 6.6f, SmallDy: 10.8f, SmallR: 3.5f,
        ShutBow: 16f, LashW: 9.4f);

    public static float InkWidth { get; set; } = 12f;

    /// <summary>A light furred kit: a little give, and leaves that arrive late.</summary>
    public static readonly Material Stuff = new(Springiness: 0.25f, TrimLag: 0.55f);

    private static readonly Shape BodyShape = new(Outline(BodyPath), new Vector2(5f, 5f), new Vector2(12f, 11f));

    private static readonly Shape EarL = new(Outline(EarPath), new Vector2(4f, 4f), new Vector2(8f, 7f));

    private static readonly Shape EarR = new(Mirror(Outline(EarPath)), new Vector2(4f, 4f), new Vector2(8f, 7f));

    private static readonly Shape EarInL = new(Outline(EarInnerPath));

    private static readonly Shape EarInR = new(Mirror(Outline(EarInnerPath)));

    private static readonly Vector2[][] EarVeinL = ToCell(Lines(EarVeinPath));

    private static readonly Vector2[][] EarVeinR = ToCell(MirrorRuns(Lines(EarVeinPath)));

    private static readonly Vector2[][] EarRibsL = ToCell(Lines(EarRibsPath));

    private static readonly Vector2[][] EarRibsR = ToCell(MirrorRuns(Lines(EarRibsPath)));

    private static readonly Shape Stalk = new(Outline(StalkPath), new Vector2(4f, 4f), new Vector2(7f, 6f));

    private static readonly Vector2[][] StalkShine = ToCell(Lines(StalkShinePath));

    private static readonly Shape[] Plumes = Array.ConvertAll(
        PlumePaths, d => new Shape(Outline(d), new Vector2(4f, 4f), new Vector2(7f, 6f)));

    private static readonly Shape[] PlumeTipShade = Tips(Vector2.Zero);

    private static readonly Shape[] PlumeTipLit = Tips(TipLift);

    private static readonly Vector2[][][] PlumeVeins = Array.ConvertAll(PlumeVeinPaths, d => ToCell(Lines(d)));

    private static readonly Shape SprigA = new(Outline(SprigAPath), new Vector2(4f, 4f), new Vector2(7f, 6f));

    private static readonly Shape SprigB = new(Outline(SprigBPath), new Vector2(4f, 4f), new Vector2(7f, 6f));

    private static readonly Vector2[][] SprigVein = ToCell(Lines(SprigVeinPath));

    private static readonly Shape Ruff = new(Outline(RuffPath));

    private static readonly Vector2[][] Swirls = ToCell([.. Lines(SwirlPath), .. MirrorRuns(Lines(SwirlPath))]);

    private static readonly Shape PawL = new(Outline(PawPath), new Vector2(3f, 3f), new Vector2(6f, 6f));

    private static readonly Shape PawR = new(Mirror(Outline(PawPath)), new Vector2(3f, 3f), new Vector2(6f, 6f));

    private static readonly Vector2[][] Toes = ToCell([.. Lines(ToesPath), .. MirrorRuns(Lines(ToesPath))]);

    private static readonly Vector2[][] ShineRight = ToCell(Lines(ShineRightPath));

    private static readonly Vector2[][] ShineLeft = ToCell(Lines(ShineLeftPath));

    private static Key K(float sx, float sy, float dy, float lift, float sway, float amp, float rate, EyeState eye, bool blush = false)
    {
        var c = Neutral();
        c[(int)Ch.Sx] = sx;
        c[(int)Ch.Sy] = sy;
        c[(int)Ch.Dy] = dy;
        c[(int)Ch.Fin] = lift;
        c[(int)Ch.Sway] = sway;
        c[(int)Ch.Amp] = amp;
        c[(int)Ch.Spin] = rate;
        return new Key(c, eye, blush);
    }

    // sx, sy, dy, ear lift, tail sway, breeze size, breeze rate, eye, blush
    private static readonly Key[] Poses =
    [
        // idle 0-15, 5 fps, loop: one breath while the ears lift in the breeze and settle
        K(1.000f, 1.000f, 0.0f, 0.0f, -1.39f, 1f, FlutterRate, Open),
        K(0.998f, 1.003f, -0.6f, 0.6f, -1.06f, 1f, FlutterRate, Open),
        K(0.996f, 1.006f, -1.1f, 2.0f, -0.57f, 1f, FlutterRate, Open),
        K(0.994f, 1.007f, -1.4f, 3.9f, 0.00f, 1f, FlutterRate, Open),
        K(0.994f, 1.008f, -1.5f, 5.6f, 0.57f, 1f, FlutterRate, Open),
        K(0.994f, 1.007f, -1.4f, 6.8f, 1.06f, 1f, FlutterRate, Open),
        K(0.996f, 1.006f, -1.1f, 6.7f, 1.39f, 1f, FlutterRate, Open),
        K(0.998f, 1.003f, -0.6f, 4.4f, 1.50f, 1f, FlutterRate, Open),
        K(1.000f, 1.000f, 0.0f, 1.1f, 1.39f, 1f, FlutterRate, Open),
        K(1.002f, 0.997f, 0.6f, -1.5f, 1.06f, 1f, FlutterRate, Open),
        K(1.004f, 0.994f, 1.1f, -2.1f, 0.57f, 1f, FlutterRate, Open),
        K(1.006f, 0.993f, 1.4f, -1.8f, 0.00f, 1f, FlutterRate, Open),
        K(1.006f, 0.992f, 1.5f, -1.4f, -0.57f, 1f, FlutterRate, Open),
        K(1.006f, 0.993f, 1.4f, -1.0f, -1.06f, 1f, FlutterRate, Open),
        K(1.004f, 0.994f, 1.1f, -0.5f, -1.39f, 1f, FlutterRate, Open),
        K(1.002f, 0.997f, 0.6f, -0.1f, -1.50f, 1f, FlutterRate, Open),

        // blink 16-18
        K(1f, 1f, 0f, 0f, 0f, 1f, FlutterRate, Open),
        K(1f, 1f, 0f, 0f, 0f, 1f, FlutterRate, Shut),
        K(1f, 1f, 0f, 0f, 0f, 1f, FlutterRate, HalfShut),

        // boop 19-24, 12 fps: the ears snap flat under a squash and spring back up
        K(0.970f, 1.030f, -1.0f, 2f, -2f, 1.2f, FlutterRate, Wide),
        K(1.090f, 0.910f, 4.0f, -10f, 4f, 1.6f, FlutterRate, Wide),
        K(1.110f, 0.890f, 5.0f, -12f, 5f, 1.8f, FlutterRate, Squint),
        K(0.940f, 1.070f, -4.0f, 9f, -6f, 1.6f, FlutterRate, Wide),
        K(1.030f, 0.980f, 1.0f, 2f, -1f, 1.2f, FlutterRate, Open),
        K(1.000f, 1.000f, 0.0f, 0f, 0f, 1f, FlutterRate, Happy, true),

        // nap 25-30, 6 fps, loop: ears folded down, tail laid low, the breeze barely stirring
        K(1.030f, 0.970f, 3.0f, -14.0f, 8.0f, 0.35f, 0.3f, Shut, true),
        K(1.040f, 0.960f, 3.6f, -14.8f, 8.6f, 0.35f, 0.3f, Shut, true),
        K(1.045f, 0.955f, 4.0f, -15.4f, 9.0f, 0.35f, 0.3f, Shut, true),
        K(1.040f, 0.960f, 3.8f, -15.0f, 8.7f, 0.35f, 0.3f, Shut, true),
        K(1.035f, 0.965f, 3.4f, -14.4f, 8.3f, 0.35f, 0.3f, Shut, true),
        K(1.030f, 0.970f, 3.1f, -14.1f, 8.0f, 0.35f, 0.3f, Shut, true),

        // hop 31-40, 12 fps: the ears and tail trail the body up and flick on the landing
        K(1.060f, 0.940f, 3f, -2f, 1f, 1f, FlutterRate, Open),
        K(1.120f, 0.880f, 6f, -4f, 2f, 1f, FlutterRate, Open),
        K(0.940f, 1.090f, -8f, 4f, -2f, 1.4f, FlutterRate, Wide),
        K(0.920f, 1.120f, -26f, 2f, 2f, 1.6f, FlutterRate, Wide),
        K(0.940f, 1.080f, -34f, 6f, 1f, 1.6f, FlutterRate, Open),
        K(0.960f, 1.050f, -26f, 9f, -3f, 1.4f, FlutterRate, Open),
        K(0.980f, 1.020f, -10f, 8f, -4f, 1.2f, FlutterRate, Wide),
        K(1.140f, 0.870f, 6f, -8f, 5f, 1.4f, FlutterRate, Squint),
        K(0.970f, 1.050f, -4f, 3f, -2f, 1.1f, FlutterRate, Open),
        K(1.000f, 1.000f, 0f, 0f, 0f, 1f, FlutterRate, Open),

        // 41-45: the rest-registered eye rungs
        K(1f, 1f, 0f, 0f, 0f, 1f, FlutterRate, ThreeQ),
        K(1f, 1f, 0f, 0f, 0f, 1f, FlutterRate, HalfShut),
        K(1f, 1f, 0f, 0f, 0f, 1f, FlutterRate, Quarter),
        K(1f, 1f, 0f, 0f, 0f, 1f, FlutterRate, Drowsy),
        K(1f, 1f, 0f, 0f, 0f, 1f, FlutterRate, Heavy),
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

    public static Vector2 Anchor0(string name) => name switch
    {
        "head" => new Vector2(CX, CrownY),
        "face" => new Vector2(CX, EyeY - FaceLift),
        "body" => new Vector2(CX, BodyY),
        "handL" => new Vector2(NubX, NubY),
        "handR" => new Vector2((2f * CX) - NubX, NubY),
        "mouth" => new Vector2(CX, MouthY),
        "earL" => U(EarSeat),
        "earR" => U((2f * SketchCx) - EarSeat.X, EarSeat.Y),
        "tail" => U(TailSeat),
        _ => new Vector2(CX, BodyY),
    };

    /// <summary>Hats and ears ride the body itself, since the crown is the body's own outline;
    /// only the face plate takes the half deform the eyes do.</summary>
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
            return Face(q).P(rest);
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
        var bx = Xf.Of(q);
        var face = Face(q);
        c.Begin(dl, bottomCentre, displaySize, Cell, outer, flip);

        var tone = new Tones(
            Tint(body, CoreV), Tint(body, Shadow), Tint(body, Base), Tint(body, Rim),
            Tint(accent, AccShadow), Tint(accent, AccBase), Tint(accent, AccRim), Mix(accent, Spark, 0.5f),
            ink, InkWidth / ConceptInk);
        var hi = Mix(tone.Light, Spark, 0.6f);

        var phase = ch[(int)Ch.Phase];
        var amp = MathF.Max(0f, ch[(int)Ch.Amp]);
        var drag = Math.Clamp((trimCh[(int)Ch.Dy] - ch[(int)Ch.Dy]) * EarDrag, -MaxDrag, MaxDrag);
        var lift = trimCh[(int)Ch.Fin] - drag - (FoldDegrees * MathF.Max(0f, trimCh[(int)Ch.Retreat]))
            + (EarFlutter * amp * Wave(phase, 0f));
        var sway = trimCh[(int)Ch.Sway] + (drag * 0.6f);

        var tail = Xf.Rotate(U(TailPivot), sway).Then(bx);
        Span<Xf> plumeX = stackalloc Xf[3];
        for (var i = 0; i < Plumes.Length; i++)
        {
            plumeX[i] = Xf.Rotate(U(Hub), PlumeFlutter * amp * Wave(phase, i / 3f)).Then(tail);
        }

        Halo(c, Stalk, tail, ink, 16f * tone.K);
        for (var i = 0; i < Plumes.Length; i++)
        {
            Halo(c, Plumes[i], plumeX[i], ink, 16f * tone.K);
        }

        Toned(c, Stalk, tail, tone.Light, tone.Fill, tone.Shade);
        Lines(c, StalkShine, tail, hi, 6f * S);
        for (var i = 0; i < Plumes.Length; i++)
        {
            Toned(c, Plumes[i], plumeX[i], tone.Light, tone.Fill, tone.Shade);
            Fill(c, PlumeTipShade[i], plumeX[i], tone.AccShade);
            Fill(c, PlumeTipLit[i], plumeX[i], tone.Acc);
            Lines(c, PlumeVeins[i], plumeX[i], ink with { W = 0.45f }, 4f * tone.K);
        }

        var sprig = Xf.Rotate(U(SprigPivot), SprigFlutter * amp * Wave(phase, -0.25f)).Then(bx);
        Halo(c, SprigB, sprig, ink, 16f * tone.K);
        Halo(c, SprigA, sprig, ink, 16f * tone.K);
        Toned(c, SprigB, sprig, tone.Fill, tone.Shade, tone.Core);
        Toned(c, SprigA, sprig, tone.Fill, tone.Shade, tone.Core);
        Lines(c, SprigVein, sprig, ink with { W = 0.45f }, 3f * tone.K);

        DrawEar(c, EarL, EarInL, EarVeinL, EarRibsL, Xf.Rotate(U(EarPivot), lift).Then(bx), tone);
        var pivotR = U((2f * SketchCx) - EarPivot.X, EarPivot.Y);
        DrawEar(c, EarR, EarInR, EarVeinR, EarRibsR, Xf.Rotate(pivotR, -lift).Then(bx), tone);

        DrawNubs(c, q, CX, NubX, NubY, NubR, InkWidth, body, ink, fill: true);

        Toned(c, BodyShape, bx, tone.Fill, tone.Shade, tone.Core);
        Lines(c, ShineRight, bx, tone.Light with { W = 0.75f }, 4f * S);
        Lines(c, ShineLeft, bx, tone.Light, 11f * S);
        c.Ellipse(bx.P(U(250f, 206f)), 9f * S * q.Sx, 5f * S * q.Sy, hi);
        c.Ellipse(bx.P(U(160f, 276f)), 4f * S * q.Sx, 4f * S * q.Sy, hi);
        Lines(c, Swirls, Xf.Move(2f * S, 2f * S).Then(bx), tone.AccCore with { W = 0.55f }, 8f * S);
        Lines(c, Swirls, bx, tone.Acc, 7f * S);
        Outline(c, BodyShape, bx, ink, 13f * tone.K);

        Fill(c, Ruff, bx, tone.AccShade);
        Fill(c, Ruff, Xf.Move(-5f * S, -5f * S).Then(bx), tone.AccLight);

        Toned(c, PawL, bx, tone.Light, tone.Fill, tone.Shade);
        Outline(c, PawL, bx, ink, 8f * tone.K);
        Toned(c, PawR, bx, tone.Light, tone.Fill, tone.Shade);
        Outline(c, PawR, bx, ink, 8f * tone.K);
        Lines(c, Toes, bx, ink with { W = 0.4f }, 4f * tone.K);

        var cheek = LineShell.BlushTint(RestBlush + ((1f - RestBlush) * Math.Clamp(blush, 0f, 1f)));
        for (var side = -1; side <= 1; side += 2)
        {
            c.Ellipse(face.P(new Vector2(CX + (side * BlushDx), BlushY)), BlushRx * face.A, BlushRy * face.D, cheek);
        }

        DrawEyes(
            c, Rig, eye,
            side => face.P(new Vector2(CX + (side * Rig.Dx), EyeY)),
            face.A, face.D, eyeTint, ink);

        DrawNubs(c, q, CX, NubX, NubY, NubR, InkWidth, body, ink, fill: false, insideBody: p => LineCanvas.InPoly(p, BodyShape.Buf));
    }

    private static void DrawEar(LineCanvas c, Shape ear, Shape inner, Vector2[][] vein, Vector2[][] ribs, Xf x, in Tones tone)
    {
        Toned(c, ear, x, tone.Fill, tone.Shade, tone.Core);
        Fill(c, inner, x, tone.AccShade);
        Fill(c, inner, Xf.Move(-3f * S, -4f * S).Then(x), tone.Acc);
        Lines(c, vein, x, tone.Ink with { W = 0.5f }, 4.5f * tone.K);
        Lines(c, ribs, x, tone.Ink with { W = 0.35f }, 3f * tone.K);
        Outline(c, ear, x, tone.Ink, 10f * tone.K);
    }

    /// <summary>The face plate: carried by the body at the eyes' height, taking half the squash.</summary>
    private static Xf Face(LinePose q) =>
        new(q.Ex, 0f, 0f, q.Ey, q.X(CX) - (CX * q.Ex), q.Y(EyeY) - (EyeY * q.Ey));

    /// <summary>A travelling breeze, -1 to 1, a given fraction of a cycle behind the beat.</summary>
    private static float Wave(float phase, float behind) => MathF.Sin(MathF.Tau * (phase - behind));

    /// <summary>Sketch space to cell space.</summary>
    private static Vector2 U(Vector2 p) => new(CX + ((p.X - SketchCx) * S), Sole + ((p.Y - SketchGround) * S));

    private static Vector2 U(float x, float y) => U(new Vector2(x, y));

    private static void Fill(LineCanvas c, Shape s, Xf x, Vector4 colour)
    {
        s.Place(x);
        var t = s.Tris;
        for (var i = 0; i < t.Length; i += 3)
        {
            c.MoveTo(s.Buf[t[i]]);
            c.LineTo(s.Buf[t[i + 1]]);
            c.LineTo(s.Buf[t[i + 2]]);
            c.Fill(colour);
        }
    }

    /// <summary>The concept's material: the base, then the shadow and core crescents on the lower right.</summary>
    private static void Toned(LineCanvas c, Shape s, Xf x, Vector4 baseTone, Vector4 midTone, Vector4 deepTone)
    {
        Fill(c, s, x, baseTone);
        Quads(c, s.Mid, x, midTone);
        Quads(c, s.Deep, x, deepTone);
    }

    private static void Quads(LineCanvas c, Vector2[] quads, Xf x, Vector4 colour)
    {
        for (var i = 0; i < quads.Length; i += 4)
        {
            c.MoveTo(x.P(quads[i]));
            c.LineTo(x.P(quads[i + 1]));
            c.LineTo(x.P(quads[i + 2]));
            c.LineTo(x.P(quads[i + 3]));
            c.Fill(colour);
        }
    }

    private static void Outline(LineCanvas c, Shape s, Xf x, Vector4 ink, float width)
    {
        s.Place(x);
        c.MoveTo(s.Buf[0]);
        for (var i = 1; i < s.Buf.Length; i++)
        {
            c.LineTo(s.Buf[i]);
        }

        c.Stroke(ink, width);
    }

    /// <summary>One part of a union's ink: filled and stroked twice as wide, so the fills laid on
    /// afterwards bury every inner half and only the union's own edge stays inked.</summary>
    private static void Halo(LineCanvas c, Shape s, Xf x, Vector4 ink, float width)
    {
        Fill(c, s, x, ink);
        Outline(c, s, x, ink, width);
    }

    private static void Lines(LineCanvas c, Vector2[][] runs, Xf x, Vector4 colour, float width)
    {
        foreach (var run in runs)
        {
            c.MoveTo(x.P(run[0]));
            for (var i = 1; i < run.Length; i++)
            {
                c.LineTo(x.P(run[i]));
            }

            c.Stroke(colour, width, closed: false);
        }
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

    /// <summary>The plumes' accent tips: each tip disc, moved by <paramref name="lift"/>, cut to its plume.</summary>
    private static Shape[] Tips(Vector2 lift)
    {
        var tips = new Shape[PlumePaths.Length];
        for (var i = 0; i < tips.Length; i++)
        {
            var disc = new Vector2[40];
            for (var j = 0; j < disc.Length; j++)
            {
                var a = MathF.Tau * j / disc.Length;
                disc[j] = PlumeTips[i].At + lift + new Vector2(MathF.Cos(a) * PlumeTips[i].R, MathF.Sin(a) * PlumeTips[i].R);
            }

            tips[i] = new Shape(ClipConvex(Outline(PlumePaths[i]), disc));
        }

        return tips;
    }

    /// <summary>A closed path's outline in sketch space, without its repeated start point.</summary>
    private static Vector2[] Outline(string d)
    {
        var run = Lines(d)[0];
        if (run.Length > 2 && Vector2.DistanceSquared(run[0], run[^1]) < 1e-4f)
        {
            return run[..^1];
        }

        return run;
    }

    /// <summary>Samples absolute M/L/C/Q/Z path data into polylines in sketch space.</summary>
    private static Vector2[][] Lines(string d)
    {
        var tok = d.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var runs = new List<Vector2[]>();
        var run = new List<Vector2>();
        var cmd = 'M';
        var at = Vector2.Zero;
        var i = 0;
        Vector2 Next()
        {
            var p = new Vector2(
                float.Parse(tok[i], CultureInfo.InvariantCulture),
                float.Parse(tok[i + 1], CultureInfo.InvariantCulture));
            i += 2;
            return p;
        }

        while (i < tok.Length)
        {
            if (char.IsLetter(tok[i][0]))
            {
                cmd = tok[i][0];
                i++;
                if (cmd == 'Z')
                {
                    continue;
                }
            }

            switch (cmd)
            {
                case 'M':
                    if (run.Count > 1)
                    {
                        runs.Add([.. run]);
                    }

                    run.Clear();
                    at = Next();
                    run.Add(at);
                    cmd = 'L';
                    break;
                case 'L':
                    at = Next();
                    run.Add(at);
                    break;
                case 'C':
                {
                    var a = Next();
                    var b = Next();
                    var e = Next();
                    for (var s = 1; s <= CurveSteps; s++)
                    {
                        var t = (float)s / CurveSteps;
                        var u = 1f - t;
                        run.Add((at * (u * u * u)) + (a * (3f * u * u * t)) + (b * (3f * u * t * t)) + (e * (t * t * t)));
                    }

                    at = e;
                    break;
                }

                case 'Q':
                {
                    var a = Next();
                    var e = Next();
                    for (var s = 1; s <= CurveSteps; s++)
                    {
                        var t = (float)s / CurveSteps;
                        var u = 1f - t;
                        run.Add((at * (u * u)) + (a * (2f * u * t)) + (e * (t * t)));
                    }

                    at = e;
                    break;
                }

                default:
                    throw new FormatException($"Unsupported path command {cmd}");
            }
        }

        if (run.Count > 1)
        {
            runs.Add([.. run]);
        }

        return [.. runs];
    }

    private static Vector2[] Mirror(Vector2[] pts) =>
        Array.ConvertAll(pts, p => new Vector2((2f * SketchCx) - p.X, p.Y));

    private static Vector2[][] MirrorRuns(Vector2[][] runs) => Array.ConvertAll(runs, r => Mirror(r));

    private static Vector2[][] ToCell(Vector2[][] runs) => Array.ConvertAll(runs, r => Array.ConvertAll(r, p => U(p)));

    private static float Cross(Vector2 a, Vector2 b) => (a.X * b.Y) - (a.Y * b.X);

    private static float Area(Vector2[] p)
    {
        var sum = 0f;
        for (var i = 0; i < p.Length; i++)
        {
            sum += Cross(p[i], p[(i + 1) % p.Length]);
        }

        return sum * 0.5f;
    }

    /// <summary>Sutherland-Hodgman: <paramref name="subject"/> cut to a convex <paramref name="clip"/>.</summary>
    private static Vector2[] ClipConvex(Vector2[] subject, Vector2[] clip)
    {
        var sign = MathF.Sign(Area(clip));
        var output = new List<Vector2>(subject);
        for (var e = 0; e < clip.Length && output.Count > 0; e++)
        {
            var a = clip[e];
            var b = clip[(e + 1) % clip.Length];
            var input = output.ToArray();
            output.Clear();
            for (var i = 0; i < input.Length; i++)
            {
                var p = input[i];
                var n = input[(i + 1) % input.Length];
                var dp = Cross(b - a, p - a) * sign;
                var dn = Cross(b - a, n - a) * sign;
                if (dp >= 0f)
                {
                    output.Add(p);
                }

                if ((dp >= 0f) != (dn >= 0f))
                {
                    output.Add(p + ((n - p) * (dp / (dp - dn))));
                }
            }
        }

        return [.. output];
    }

    /// <summary>Ear-clipping triangulation of a simple polygon, as index triples.</summary>
    private static int[] Triangulate(Vector2[] p)
    {
        var sign = MathF.Sign(Area(p));
        var idx = new List<int>(p.Length);
        for (var i = 0; i < p.Length; i++)
        {
            idx.Add(i);
        }

        var tris = new List<int>(Math.Max(0, p.Length - 2) * 3);
        var at = 0;
        var misses = 0;
        while (idx.Count > 3)
        {
            var m = idx.Count;
            var ia = idx[(at + m - 1) % m];
            var ib = idx[at % m];
            var ic = idx[(at + 1) % m];
            var turn = Cross(p[ib] - p[ia], p[ic] - p[ib]) * sign;
            var flat = MathF.Abs(turn) < 1e-5f;

            // After a full lap with no clean ear the polygon is degenerate somewhere; clipping
            // anyway ends the loop at the cost of one stray triangle.
            if (flat || misses > m || (turn > 0f && !AnyInside(p, idx, ia, ib, ic)))
            {
                if (!flat)
                {
                    tris.Add(ia);
                    tris.Add(ib);
                    tris.Add(ic);
                }

                idx.RemoveAt(at % m);
                at %= idx.Count;
                misses = 0;
                continue;
            }

            at = (at + 1) % m;
            misses++;
        }

        if (idx.Count == 3)
        {
            tris.AddRange(idx);
        }

        return [.. tris];
    }

    private static bool AnyInside(Vector2[] p, List<int> idx, int ia, int ib, int ic)
    {
        var a = p[ia];
        var b = p[ib];
        var c = p[ic];
        foreach (var j in idx)
        {
            if (j == ia || j == ib || j == ic)
            {
                continue;
            }

            var v = p[j];
            if (Vector2.DistanceSquared(v, a) < 1e-6f || Vector2.DistanceSquared(v, b) < 1e-6f
                || Vector2.DistanceSquared(v, c) < 1e-6f)
            {
                continue;
            }

            var d1 = Cross(b - a, v - a);
            var d2 = Cross(c - b, v - b);
            var d3 = Cross(a - c, v - c);
            var neg = d1 < 0f || d2 < 0f || d3 < 0f;
            var pos = d1 > 0f || d2 > 0f || d3 > 0f;
            if (!(neg && pos))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Pulls <paramref name="to"/> back to where the segment from <paramref name="from"/> leaves the polygon.</summary>
    private static Vector2 Clamp(Vector2 from, Vector2 to, Vector2[] poly)
    {
        if (!LineCanvas.InPoly(from, poly))
        {
            return from;
        }

        var best = 1f;
        var d = to - from;
        for (var i = 0; i < poly.Length; i++)
        {
            var a = poly[i];
            var e = poly[(i + 1) % poly.Length] - a;
            var den = Cross(d, e);
            if (MathF.Abs(den) < 1e-6f)
            {
                continue;
            }

            var w = a - from;
            var t = Cross(w, e) / den;
            var u = Cross(w, d) / den;
            if (t > 1e-4f && t < best && u >= 0f && u <= 1f)
            {
                best = t;
            }
        }

        return from + (d * best);
    }

    /// <summary>The region a copy shifted up-left by <paramref name="shift"/> leaves uncovered:
    /// each lower-right edge swept by the shift, as quads clamped inside the shape.</summary>
    private static Vector2[] Sweep(Vector2[] p, Vector2 shift)
    {
        if (shift == Vector2.Zero)
        {
            return [];
        }

        var quads = new List<Vector2>();
        var sign = MathF.Sign(Area(p));
        for (var i = 0; i < p.Length; i++)
        {
            var a = p[i];
            var b = p[(i + 1) % p.Length];
            var e = b - a;
            var outward = sign > 0f ? new Vector2(e.Y, -e.X) : new Vector2(-e.Y, e.X);
            if (Vector2.Dot(outward, shift) <= 0f)
            {
                continue;
            }

            var mid = (a + b - shift) * 0.5f;
            quads.Add(Clamp(mid, a, p));
            quads.Add(Clamp(mid, b, p));
            quads.Add(Clamp(mid, b - shift, p));
            quads.Add(Clamp(mid, a - shift, p));
        }

        return [.. quads];
    }

    /// <summary>The palette's tones for one frame, derived from body and accent.</summary>
    private readonly record struct Tones(
        Vector4 Core, Vector4 Shade, Vector4 Fill, Vector4 Light,
        Vector4 AccCore, Vector4 AccShade, Vector4 Acc, Vector4 AccLight,
        Vector4 Ink, float K);

    /// <summary>An affine map in cell space: the whole of every part's pose.</summary>
    private readonly record struct Xf(float A, float B, float C, float D, float Tx, float Ty)
    {
        public Vector2 P(Vector2 p) => new((this.A * p.X) + (this.B * p.Y) + this.Tx, (this.C * p.X) + (this.D * p.Y) + this.Ty);

        public static Xf Of(LinePose q) =>
            new(q.Sx, 0f, 0f, q.Sy, q.Cx - (q.Cx * q.Sx), q.Hem - (q.Hem * q.Sy) + q.Dy);

        public static Xf Move(float dx, float dy) => new(1f, 0f, 0f, 1f, dx, dy);

        public static Xf Rotate(Vector2 pivot, float degrees)
        {
            var r = degrees * MathF.PI / 180f;
            var cos = MathF.Cos(r);
            var sin = MathF.Sin(r);
            return new Xf(
                cos, -sin, sin, cos,
                pivot.X - (cos * pivot.X) + (sin * pivot.Y),
                pivot.Y - (sin * pivot.X) - (cos * pivot.Y));
        }

        /// <summary>This map followed by <paramref name="o"/>.</summary>
        public Xf Then(Xf o) => new(
            (o.A * this.A) + (o.B * this.C),
            (o.A * this.B) + (o.B * this.D),
            (o.C * this.A) + (o.D * this.C),
            (o.C * this.B) + (o.D * this.D),
            (o.A * this.Tx) + (o.B * this.Ty) + o.Tx,
            (o.C * this.Tx) + (o.D * this.Ty) + o.Ty);
    }

    /// <summary>One flat-toned part, prepared once: its outline in cell space, the triangles that
    /// fill it, and the shadow and core crescents as quads.</summary>
    private sealed class Shape
    {
        public Shape(Vector2[] sketch, Vector2 deep = default, Vector2 mid = default)
        {
            this.Tris = Triangulate(sketch);
            this.Pts = Array.ConvertAll(sketch, p => U(p));
            this.Buf = new Vector2[sketch.Length];
            this.Mid = Array.ConvertAll(Sweep(sketch, mid), p => U(p));
            this.Deep = Array.ConvertAll(Sweep(sketch, deep), p => U(p));
        }

        public Vector2[] Pts { get; }

        public int[] Tris { get; }

        public Vector2[] Mid { get; }

        public Vector2[] Deep { get; }

        /// <summary>The outline as last placed; the body's is the nubs' inside test.</summary>
        public Vector2[] Buf { get; }

        public void Place(Xf x)
        {
            for (var i = 0; i < this.Pts.Length; i++)
            {
                this.Buf[i] = x.P(this.Pts[i]);
            }
        }
    }
}
