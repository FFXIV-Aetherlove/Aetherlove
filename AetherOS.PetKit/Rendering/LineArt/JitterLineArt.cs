namespace AetherOS.PetKit.Rendering.LineArt;

using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;

using static AetherOS.PetKit.Rendering.LineArt.LineShell;

/// <summary>
/// The Jitter, drawn: a raiju sitting up on lookout, Lightning's third form. A pear body whose upper
/// half turns rigidly on <see cref="Ch.Neck"/> (plus the emote tip on <see cref="Ch.Lean"/>) while the
/// haunches stay planted, one stepped bolt tail that flicks on <see cref="Ch.Shake"/>, and a one-beat
/// ghost of the previous pose on <see cref="Ch.Blur"/>, drawn at the lean <see cref="Ch.Sway"/> names.
/// The idle holds still and snaps between held cells, Grumble's way, so the spline never smooths the
/// snap into a sway. Geometry is written in the approved concept's 512 coordinates
/// (<c>attachments/lumi-third-forms/jitter.svg</c>) and mapped into the cell by <see cref="S"/>.
/// </summary>
public static class JitterLineArt
{
    public const float Cell = 384f;

    public const float CX = 192f;

    private const float Sole = 309f;

    private const float Unit = 0.88f;

    private static Vector2 S(float x, float y) => new(CX + ((x - 256f) * Unit), Sole - ((440f - y) * Unit));

    /// <summary>The pear's right half as three cubics from the crown to the bottom centre; the left
    /// half is its mirror, walked back up.</summary>
    private static readonly Vector2[] Body = Mirrored(
    [
        S(256f, 136f),
        S(312f, 136f), S(350f, 180f), S(352f, 250f),
        S(354f, 318f), S(384f, 356f), S(378f, 400f),
        S(372f, 434f), S(318f, 440f), S(256f, 440f),
    ]);

    private const int CurveSteps = 12;

    private const int OutlinePoints = 6 * CurveSteps;

    /// <summary>The upper body's turn: points above <see cref="UpperTop"/> turn whole about the pivot,
    /// points below <see cref="UpperFoot"/> stay planted, which is exactly the concept's snap path.</summary>
    private static readonly Vector2 Pivot = S(256f, 300f);

    private static readonly float UpperTop = S(256f, 318f).Y;

    private static readonly float UpperFoot = S(256f, 356f).Y;

    private const float ShiftPerDegree = 0.5f * Unit;

    private const float MaxLean = 30f;

    /// <summary>The lit inset: the body scaled about its foot and lifted up-left, leaving a shadow
    /// crescent low and right.</summary>
    private const float InsetX = 0.95f, InsetY = 0.94f;

    private static readonly Vector2 InsetShift = new(-5.4f * Unit, -17.6f * Unit);

    private static readonly Vector2 BellyAt = S(256f, 374f);

    private const float BellyRx = 76f * Unit, BellyRy = 54f * Unit, BellyAlpha = 0.42f;

    private static readonly Vector2[] Gleam = [S(214f, 160f), S(202f, 165f), S(193f, 173f), S(187f, 184f)];

    private const float GleamW = 8f;

    private static readonly Vector2 EarLAt = S(172f, 196f);

    private static readonly Vector2 EarRAt = S(340f, 196f);

    private const float EarRx = 15f * Unit, EarRy = 18f * Unit, EarTilt = 25f, EarInk = 9f;

    private const float InnerOut = 5f * Unit, InnerRx = 5f * Unit, InnerRy = 9f * Unit;

    private static readonly Vector2 NubLAt = S(158f, 306f);

    private static readonly Vector2 NubRAt = S(354f, 306f);

    private const float NubR = 17f;

    /// <summary>The bolt, from the buried hip root round to the tip at shoulder height.</summary>
    private static readonly Vector2[] Bolt =
    [
        S(338f, 434f),
        S(424f, 432f),
        S(456f, 358f),
        S(436f, 358f),
        S(453f, 296f),
        S(396f, 374f),
        S(416f, 374f),
        S(392f, 410f),
        S(338f, 404f),
    ];

    /// <summary>Convex pieces that tile the bolt, so each can fan-fill.</summary>
    private static readonly int[][] BoltPieces =
    [
        [8, 0, 1, 7],
        [7, 1, 2, 6],
        [6, 2, 3, 5],
        [5, 3, 4],
    ];

    private static readonly Vector2 FlickPivot = S(362f, 418f);

    private const float MaxFlick = 25f;

    private const float BoltInk = 9f;

    private const float GhostAlpha = 0.45f, GhostInk = 8f;

    private static readonly float EyeY = S(256f, 236f).Y;

    private static readonly float MouthY = EyeY + 42f;

    private const float FaceLift = 42f;

    private const float BlushDx = 60f, BlushDy = 27f, BlushRx = 13f, BlushRy = 8.5f;

    private static readonly EyeRig Rig = new(
        Dx: 30f, Y: EyeY, Rx: 27f, Ry: 33.5f,
        PupilRx: 18.5f, PupilRy: 24.5f, RingW: 9f, PupilOut: 4f,
        BigDx: 8.4f, BigDy: 13.6f, BigR: 7.2f,
        SmallDx: 6.8f, SmallDy: 11.2f, SmallR: 3.6f,
        ShutBow: 16.5f, LashW: 10f);

    public static float InkWidth { get; set; } = 12f;

    /// <summary>Rigid: any give would smear the one-frame snap into a sway.</summary>
    public static readonly Material Stuff = new(Springiness: 0f, TrimLag: 0.30f);

    private static readonly EyeState LookLeft = Open with { GazeX = -0.7f };

    private static readonly EyeState WideRight = Wide with { GazeX = 0.5f };

    /// <summary>One cell: squash, lift, the upper body's lean in degrees, the tail's flick in degrees
    /// (negative lifts it), the ghost's strength and the lean it is drawn at.</summary>
    private static Key P(float sx, float sy, float dy, float lean, float flick, float ghost, float ghostLean, EyeState eye, bool blush = false)
    {
        var c = Neutral();
        c[(int)Ch.Sx] = sx;
        c[(int)Ch.Sy] = sy;
        c[(int)Ch.Dy] = dy;
        c[(int)Ch.Neck] = lean;
        c[(int)Ch.Shake] = flick;
        c[(int)Ch.Blur] = ghost;
        c[(int)Ch.Sway] = ghostLean;
        return new Key(c, eye, blush);
    }

    private static readonly Key[] Poses =
    [
        // idle 0-5, 20 fps, held cells repeated in the frame list. The ghost's lean only changes on
        // cells where the ghost is not drawn.
        P(1.000f, 1.000f, 0f, 0f, 0f, 0f, 0f, Open),
        P(1.000f, 1.000f, 0f, -13.5f, -9f, 1f, 0f, LookLeft),
        P(1.000f, 1.000f, 0f, -12f, -4f, 0f, 0f, LookLeft),
        P(1.000f, 1.000f, 0f, -12f, -4f, 0f, -12f, LookLeft),
        P(1.000f, 1.000f, 0f, 1.2f, 3f, 1f, -12f, Open),
        P(1.000f, 1.000f, 0f, 0f, 0f, 0f, -12f, Open),

        // 6-7: open and shut
        P(1.000f, 1.000f, 0f, 0f, 0f, 0f, 0f, Open),
        P(1.000f, 1.000f, 0f, 0f, 0f, 0f, 0f, Shut),

        // boop 8-13: a startle snap away from the poke, held, then snapped back
        P(0.940f, 1.070f, -6f, 10f, -16f, 1f, 0f, Wide),
        P(0.950f, 1.060f, -5f, 9f, -12f, 0.2f, 0f, WideRight),
        P(0.950f, 1.060f, -5f, 9f, -12f, 0f, 9f, WideRight),
        P(1.070f, 0.940f, 3f, -2f, 5f, 1f, 9f, Squint),
        P(1.010f, 0.990f, 0.5f, 0f, 0f, 0f, 9f, Happy, true),
        P(1.000f, 1.000f, 0f, 0f, 0f, 0f, 0f, Happy, true),

        // nap 14-19: slumped, upright, tail lowered
        P(1.040f, 0.956f, 3.0f, 0f, 5.0f, 0f, 0f, Shut, true),
        P(1.046f, 0.950f, 3.6f, -0.6f, 5.4f, 0f, 0f, Shut, true),
        P(1.052f, 0.944f, 4.2f, -1.0f, 5.8f, 0f, 0f, Shut, true),
        P(1.048f, 0.948f, 3.9f, -0.8f, 5.6f, 0f, 0f, Shut, true),
        P(1.044f, 0.952f, 3.5f, -0.4f, 5.3f, 0f, 0f, Shut, true),
        P(1.040f, 0.956f, 3.1f, 0f, 5.1f, 0f, 0f, Shut, true),

        // hop 20-28: crouch, hold, spring
        P(1.060f, 0.930f, 3f, 0f, 3f, 0f, 0f, Open),
        P(1.100f, 0.890f, 6f, 0f, 5f, 0f, 0f, Squint),
        P(0.920f, 1.100f, -24f, 0f, -12f, 0f, 0f, Wide),
        P(0.940f, 1.070f, -36f, 0f, -8f, 0f, 0f, Wide),
        P(0.960f, 1.040f, -30f, 0f, -4f, 0f, 0f, Open),
        P(0.990f, 1.010f, -12f, 0f, 0f, 0f, 0f, Open),
        P(1.120f, 0.880f, 5f, 0f, 6f, 0f, 0f, Squint),
        P(0.980f, 1.030f, -2f, 0f, -2f, 0f, 0f, Open),
        P(1.000f, 1.000f, 0f, 0f, 0f, 0f, 0f, Open),

        // 29-33: the eye rungs
        P(1.000f, 1.000f, 0f, 0f, 0f, 0f, 0f, ThreeQ),
        P(1.000f, 1.000f, 0f, 0f, 0f, 0f, 0f, HalfShut),
        P(1.000f, 1.000f, 0f, 0f, 0f, 0f, 0f, Quarter),
        P(1.000f, 1.000f, 0f, 0f, 0f, 0f, 0f, Drowsy),
        P(1.000f, 1.000f, 0f, 0f, 0f, 0f, 0f, Heavy),
    ];

    public static Channels WithAmbient(Channels target, int[] frames, float beat, out bool clipDrives, out float driven)
        => LineShell.WithAmbient(target, Poses, frames, beat, out clipDrives, out driven);

    public static Channels PoseAt(int prev, int cell, int next, int after, float phase)
        => LineShell.PoseAt(Poses, prev, cell, next, after, phase);

    public static (EyeState Eye, float Blush) FaceAt(int cell, int next, float phase)
        => (LineShell.EyeAt(Poses, cell, next, phase), LineShell.BlushAt(Poses, cell, next, phase));

    public static LinePose PoseOf(Channels c) =>
        new(c[(int)Ch.Sx], c[(int)Ch.Sy], c[(int)Ch.Dy], CX, Sole);

    private static float LeanOf(Channels c) =>
        Math.Clamp(c[(int)Ch.Neck] + c[(int)Ch.Lean], -MaxLean, MaxLean);

    public static Vector2 Anchor0(string name) => name switch
    {
        "head" => S(256f, 154f),
        "face" => new Vector2(CX, EyeY - FaceLift),
        "body" => S(256f, 340f),
        "handL" => NubLAt,
        "handR" => NubRAt,
        "mouth" => new Vector2(CX, MouthY),
        "earL" => EarLAt,
        "earR" => EarRAt,
        "tail" => S(152f, 380f),
        _ => S(256f, 340f),
    };

    /// <summary>A worn pin, moved with the part of the body it sits on: anything on the upper body
    /// (hats, ears, glasses, the nubs) turns with the lean, anything on the haunches stays planted.</summary>
    public static Vector2 Pin(string name, PinKind kind, Vector2 rest, Channels c)
    {
        var at = kind == PinKind.Hand ? Anchor0(name) : rest;
        return At(PoseOf(c), at, at.Y, LeanOf(c));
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
        var q = PoseOf(ch);
        var lean = LeanOf(ch);
        var blur = Math.Clamp(ch[(int)Ch.Blur], 0f, 1f);
        c.Begin(dl, bottomCentre, displaySize, Cell, outer, flip);

        Span<Vector2> outline = stackalloc Vector2[OutlinePoints];

        if (blur > 0.01f)
        {
            var ghostLean = Math.Clamp(ch[(int)Ch.Sway], -MaxLean, MaxLean);
            var fade = GhostAlpha * blur;
            var ghostFill = Tint(body, Rim) with { W = body.W * fade };
            var ghostInk = ink with { W = ink.W * fade };
            for (var side = -1; side <= 1; side += 2)
            {
                OvalPath(c, q, ghostLean, side < 0 ? EarLAt : EarRAt, EarRx, EarRy, side * EarTilt);
                c.Fill(ghostFill);
                c.Stroke(ghostInk, GhostInk);
            }

            Outline(q, ghostLean, false, outline);
            Trace(c, outline);
            c.Fill(ghostFill);
            c.Stroke(ghostInk, GhostInk);
        }

        DrawBolt(c, q, ch, accent, ink, blur);

        for (var side = -1; side <= 1; side += 2)
        {
            var ear = side < 0 ? EarLAt : EarRAt;
            OvalPath(c, q, lean, ear, EarRx, EarRy, side * EarTilt);
            c.Fill(Tint(body, Base));
            c.Stroke(ink, EarInk);
            OvalPath(c, q, lean, ear + new Vector2(side * InnerOut, 0f), InnerRx, InnerRy, side * EarTilt);
            c.Fill(Tint(body, Shadow));
        }

        var nubR = NubR * (q.Sx + q.Sy) * 0.5f;
        var nubL = At(q, NubLAt, NubLAt.Y, lean);
        var nubRt = At(q, NubRAt, NubRAt.Y, lean);
        c.Ellipse(nubL, nubR, nubR, Tint(body, NubFill));
        c.Ellipse(nubRt, nubR, nubR, Tint(body, NubFill));

        Outline(q, lean, false, outline);
        Trace(c, outline);
        c.Fill(Tint(body, Shadow));
        var clip = c.Capture();

        Span<Vector2> inset = stackalloc Vector2[OutlinePoints];
        Outline(q, lean, true, inset);
        Trace(c, inset);
        c.FillInPoly(clip, Tint(body, Base));

        c.EllipsePath(q.Pt2(BellyAt), BellyRx * q.Sx, BellyRy * q.Sy);
        c.FillInPoly(clip, Tint(body, Rim) with { W = body.W * BellyAlpha });

        c.MoveTo(At(q, Gleam[0], Gleam[0].Y, lean));
        c.CubicTo(At(q, Gleam[1], Gleam[1].Y, lean), At(q, Gleam[2], Gleam[2].Y, lean), At(q, Gleam[3], Gleam[3].Y, lean));
        c.Stroke(Tint(body, Rim), GleamW, closed: false);

        Trace(c, outline);
        c.Stroke(ink, InkWidth);

        NubInk(c, nubL, nubR, -1, outline, ink);
        NubInk(c, nubRt, nubR, 1, outline, ink);

        if (blush > 0f)
        {
            for (var side = -1; side <= 1; side += 2)
            {
                var at = new Vector2(CX + (side * BlushDx), EyeY + BlushDy);
                c.Ellipse(At(q, at, at.Y, lean), BlushRx * q.Ex, BlushRy * q.Ey, LineShell.BlushTint(blush));
            }
        }

        DrawEyes(
            c, Rig, eye,
            side =>
            {
                var at = new Vector2(CX + (side * Rig.Dx), EyeY);
                return At(q, at, at.Y, lean);
            },
            q.Ex, q.Ey, eyeTint, ink);
    }

    /// <summary>A point of the rest drawing under a pose: turned with the upper body by as much of the
    /// lean as latitude <paramref name="wy"/> takes, then squashed and lifted.</summary>
    private static Vector2 At(LinePose q, Vector2 p, float wy, float lean)
    {
        var w = Upper(wy);
        if (w <= 0f || MathF.Abs(lean) < 1e-4f)
        {
            return q.Pt2(p);
        }

        var turned = Swing(p, Pivot, lean, 0f) + new Vector2(lean * ShiftPerDegree, 0f);
        return q.Pt2(Vector2.Lerp(p, turned, w));
    }

    private static float Upper(float y)
    {
        if (y <= UpperTop)
        {
            return 1f;
        }

        if (y >= UpperFoot)
        {
            return 0f;
        }

        var t = (UpperFoot - y) / (UpperFoot - UpperTop);
        return t * t * (3f - (2f * t));
    }

    /// <summary>The body outline under a pose, sampled into <paramref name="into"/> in authoring
    /// space: the shape to fill, stroke and hit-test the nubs against. The inset is the same shape
    /// scaled toward its foot and lifted, each control point turning with its own source point.</summary>
    private static void Outline(LinePose q, float lean, bool inset, Span<Vector2> into)
    {
        Span<Vector2> k = stackalloc Vector2[Body.Length];
        for (var i = 0; i < Body.Length; i++)
        {
            var p = Body[i];
            var src = inset
                ? new Vector2(CX + ((p.X - CX) * InsetX), Sole + ((p.Y - Sole) * InsetY)) + InsetShift
                : p;
            k[i] = At(q, src, p.Y, lean);
        }

        var n = 0;
        for (var s = 0; s < 6; s++)
        {
            var p0 = k[3 * s];
            var p1 = k[(3 * s) + 1];
            var p2 = k[(3 * s) + 2];
            var p3 = k[(3 * s) + 3];
            for (var i = 1; i <= CurveSteps; i++)
            {
                var t = (float)i / CurveSteps;
                var u = 1f - t;
                into[n++] = (p0 * (u * u * u)) + (p1 * (3f * u * u * t)) + (p2 * (3f * u * t * t)) + (p3 * (t * t * t));
            }
        }
    }

    private static void Trace(LineCanvas c, ReadOnlySpan<Vector2> pts)
    {
        c.MoveTo(pts[0]);
        for (var i = 1; i < pts.Length; i++)
        {
            c.LineTo(pts[i]);
        }
    }

    /// <summary>A tilted ellipse as a path, turned with the upper body as one rigid piece.</summary>
    private static void OvalPath(LineCanvas c, LinePose q, float lean, Vector2 centre, float rx, float ry, float degrees)
    {
        const int Segments = 28;
        var a = degrees * MathF.PI / 180f;
        var cos = MathF.Cos(a);
        var sin = MathF.Sin(a);
        for (var i = 0; i < Segments; i++)
        {
            var t = MathF.Tau * i / Segments;
            var lx = rx * MathF.Cos(t);
            var ly = ry * MathF.Sin(t);
            var p = At(q, centre + new Vector2((lx * cos) - (ly * sin), (lx * sin) + (ly * cos)), centre.Y, lean);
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

    /// <summary>The bolt, flicked about its hip root and never leaned. Its ink goes on edge by edge so
    /// every corner gets a round cap: a closed stroke would miter the needle tip into a long spike.</summary>
    private static void DrawBolt(LineCanvas c, LinePose q, Channels ch, Vector4 accent, Vector4 ink, float blur)
    {
        var flick = Math.Clamp(ch[(int)Ch.Shake], -MaxFlick, MaxFlick);
        Span<Vector2> bolt = stackalloc Vector2[Bolt.Length];
        for (var i = 0; i < Bolt.Length; i++)
        {
            bolt[i] = q.Pt2(Swing(Bolt[i], FlickPivot, flick, 0f));
        }

        var fill = Mix(Tint(accent, AccBase), Spark, 0.55f * blur);
        foreach (var piece in BoltPieces)
        {
            c.MoveTo(bolt[piece[0]]);
            for (var i = 1; i < piece.Length; i++)
            {
                c.LineTo(bolt[piece[i]]);
            }

            c.Fill(fill);
        }

        for (var i = 0; i < bolt.Length; i++)
        {
            c.MoveTo(bolt[i]);
            c.LineTo(bolt[(i + 1) % bolt.Length]);
            c.Stroke(ink, BoltInk, closed: false);
        }
    }

    /// <summary>A nub's ink on the arc that is not the body, solved against the posed outline so it
    /// lands on the silhouette at both ends whatever the lean.</summary>
    private static void NubInk(LineCanvas c, Vector2 at, float r, int side, ReadOnlySpan<Vector2> body, Vector4 ink)
    {
        const int Steps = 48;
        var outward = side < 0 ? MathF.PI : 0f;
        var from = outward;
        var to = outward;
        var growFrom = true;
        var growTo = true;
        for (var k = 1; k <= Steps; k++)
        {
            var d = MathF.PI * k / Steps;
            if (growFrom && !Inside(body, at + new Vector2(MathF.Cos(outward - d) * r, MathF.Sin(outward - d) * r)))
            {
                from = outward - d;
            }
            else
            {
                growFrom = false;
            }

            if (growTo && !Inside(body, at + new Vector2(MathF.Cos(outward + d) * r, MathF.Sin(outward + d) * r)))
            {
                to = outward + d;
            }
            else
            {
                growTo = false;
            }
        }

        c.Arc(at, r, from, to, ink, InkWidth);
    }

    private static bool Inside(ReadOnlySpan<Vector2> poly, Vector2 p)
    {
        var inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            if ((poly[i].Y > p.Y) != (poly[j].Y > p.Y)
                && p.X < (((poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y)) + poly[i].X))
            {
                inside = !inside;
            }
        }

        return inside;
    }

    private static Vector2[] Mirrored(Vector2[] right)
    {
        var all = new Vector2[(2 * right.Length) - 1];
        right.CopyTo(all, 0);
        for (var i = 1; i < right.Length; i++)
        {
            var p = right[right.Length - 1 - i];
            all[right.Length - 1 + i] = new Vector2((2f * CX) - p.X, p.Y);
        }

        return all;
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
