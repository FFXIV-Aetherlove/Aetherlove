namespace AetherOS.PetKit.Rendering.LineArt;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using static AetherOS.PetKit.Rendering.LineArt.LineShell;

/// <summary>Forms drawn from data instead of a hand-written file: the Reindeer. Each form is a list of
/// filled and stroked shapes with its own part motions, poses and pins, read from the embedded
/// <c>CreatureForms.json</c>. Palette, recording, eyes and worn pins follow the ordinary PetKit path.</summary>
public static class CreatureLineArt
{
    private const string TranslateY = "translateY";
    private const string NoPaint = "none";

    private static readonly Dictionary<int, Form> Forms = Load();
    private static readonly Vector2[] TriA = new Vector2[2];
    private static readonly Vector2[] TriB = new Vector2[2];

    public static float InkWidth { get; set; } = 1f;

    /// <summary>Whether <paramref name="shell"/> is a form this class draws.</summary>
    public static bool Has(int shell) => Forms.ContainsKey(shell);

    public static Material StuffFor(int shell) => Forms[shell].Material;

    public static Channels PoseAt(int shell, int prev, int cell, int next, int after, float phase) =>
        LineShell.PoseAt(Forms[shell].Poses, prev, cell, next, after, phase);

    public static (EyeState Eye, float Blush) FaceAt(int shell, int cell, int next, float phase) =>
        (LineShell.EyeAt(Forms[shell].Poses, cell, next, phase), LineShell.BlushAt(Forms[shell].Poses, cell, next, phase));

    public static Channels WithAmbient(int shell, Channels target, int[] frames, float beat, out bool clipDrives, out float driven) =>
        LineShell.WithAmbient(target, Forms[shell].Poses, frames, beat, out clipDrives, out driven);

    public static Vector2 Anchor0(int shell, string name) => Forms[shell].Anchors.TryGetValue(name, out var anchor)
        ? anchor
        : new Vector2(Forms[shell].Cx, Forms[shell].Sole - 50f);

    public static Vector2 Pin(int shell, string name, PinKind kind, Vector2 rest, Channels ch)
    {
        var form = Forms[shell];
        var point = kind == PinKind.Hand ? Anchor0(shell, name) : rest;
        if (kind == PinKind.Face)
        {
            return FacePoint(form, point, ch);
        }

        var motions = form.AnchorMotions.TryGetValue(name, out var ids) ? ids : [];
        return Posed(form, ch).Pt2(U(form, MotionPoint(form, Sketch(form, point), motions, ch)));
    }

    public static void Draw(
        int shell, LineCanvas canvas, ImDrawListPtr dl, Vector2 bottomCentre, float displaySize,
        Channels ch, Channels trimCh, EyeState eye, float blush, Vector4 body, Vector4 accent,
        Vector4 eyeTint, Vector4 ink, Vector2 outer, bool flip = false)
    {
        var form = Forms[shell];
        var pose = Posed(form, ch);
        canvas.Begin(dl, bottomCentre, displaySize, form.Cell, outer, flip);
        foreach (var shape in form.Shapes)
        {
            for (var p = 0; p < shape.Points.Length; p++)
            {
                shape.Placed[p] = pose.Pt2(U(form, MotionPoint(form, shape.Points[p], shape.Motions, ch)));
            }

            if (shape.Fill != NoPaint)
            {
                var color = Color(shape.Fill, body, accent, ink);
                color.W *= shape.Opacity * shape.FillOpacity;
                // Authored triangles, because a centroid fan overlaps itself at the inward corners of antlers and tails.
                for (var t = 0; t < shape.Triangles.Length; t += 3)
                {
                    TriA[0] = shape.Placed[shape.Triangles[t]];
                    TriA[1] = shape.Placed[shape.Triangles[t + 1]];
                    TriB[0] = shape.Placed[shape.Triangles[t + 2]];
                    TriB[1] = TriB[0];
                    canvas.BandEdges(TriA, TriB);
                    canvas.FillBand(color);
                }
            }

            if (shape.Stroke != NoPaint && shape.Width > 0f && shape.Placed.Length > 1)
            {
                canvas.MoveTo(shape.Placed[0]);
                for (var p = 1; p < shape.Placed.Length; p++)
                {
                    canvas.LineTo(shape.Placed[p]);
                }

                var color = Color(shape.Stroke, body, accent, ink);
                color.W *= shape.Opacity * shape.StrokeOpacity;
                canvas.Stroke(color, shape.Width * form.Scale * InkWidth, shape.Closed);
            }
        }

        var centre = U(form, new Vector2(form.SketchCx, form.FaceY));
        var faceScale = form.FaceScale * form.Scale;
        for (var side = -1; side <= 1; side += 2)
        {
            var cheek = FacePoint(form, centre + new Vector2(side * 98f * faceScale, 44f * faceScale), ch);
            canvas.Ellipse(cheek, 19f * faceScale * pose.Ex, 12f * faceScale * pose.Ey,
                Vector4.Lerp(accent, Spark, 0.4f));
            if (blush > 0f)
            {
                canvas.Ellipse(cheek, 19f * faceScale * pose.Ex, 12f * faceScale * pose.Ey, BlushTint(blush));
            }
        }

        // No mouth here: the runtime draws it at Pin("mouth") after the body.
        DrawEyes(canvas, form.Rig, eye,
            side => FacePoint(form, new Vector2(form.Cx + (side * form.Rig.Dx), form.Rig.Y), ch),
            pose.Ex, pose.Ey, eyeTint, ink);
    }

    private static LinePose Posed(Form form, Channels ch) =>
        new(ch[(int)Ch.Sx], ch[(int)Ch.Sy], ch[(int)Ch.Dy], form.Cx, form.Sole);

    /// <summary>A point of the 512 px drawing, in the form's cell.</summary>
    private static Vector2 U(Form form, Vector2 point) =>
        new(form.Cx + ((point.X - form.SketchCx) * form.Scale), form.Sole + ((point.Y - form.SketchGround) * form.Scale));

    /// <summary>A cell point, back in the 512 px drawing. The inverse of <see cref="U"/>.</summary>
    private static Vector2 Sketch(Form form, Vector2 point) =>
        new(form.SketchCx + ((point.X - form.Cx) / form.Scale), form.SketchGround + ((point.Y - form.Sole) / form.Scale));

    private static Vector2 FacePoint(Form form, Vector2 cell, Channels ch)
    {
        var q = Posed(form, ch);
        var centre = U(form, MotionPoint(form, new Vector2(form.SketchCx, form.FaceY), form.FaceMotions, ch));
        var point = U(form, MotionPoint(form, Sketch(form, cell), form.FaceMotions, ch));
        var at = q.Pt2(centre) + new Vector2(ch[(int)Ch.Lean], ch[(int)Ch.Sink]);
        return at + new Vector2((point.X - centre.X) * q.Ex, (point.Y - centre.Y) * q.Ey);
    }

    /// <summary>Applies a part's own motions (a tail wag, an ear bob) to one drawing point. Every part reads
    /// the body's continuous phase, so a part cannot snap at a cycle boundary.</summary>
    private static Vector2 MotionPoint(Form form, Vector2 point, int[] ids, Channels ch)
    {
        var phase = ch[(int)Ch.Phase] * MathF.Tau;
        var amp = MathF.Max(0f, ch[(int)Ch.Amp]);
        for (var i = ids.Length - 1; i >= 0; i--)
        {
            var motion = form.Motions[ids[i]];
            if (motion.Kind == TranslateY)
            {
                point.Y += motion.Amplitude * amp * (1f - MathF.Cos(phase)) * 0.5f;
            }
            else
            {
                var angle = motion.Amplitude * amp * MathF.Sin(phase) * (MathF.PI / 180f);
                var delta = point - motion.Pivot;
                var c = MathF.Cos(angle);
                var s = MathF.Sin(angle);
                point = motion.Pivot + new Vector2((delta.X * c) - (delta.Y * s), (delta.X * s) + (delta.Y * c));
            }
        }

        return point;
    }

    private static Vector4 Color(string role, Vector4 body, Vector4 accent, Vector4 ink) => role switch
    {
        "body" => body,
        "shade" => Tint(body, 0.72f),
        "light" => Vector4.Lerp(body, Spark, 0.5f),
        "accent" => accent,
        "accentShade" => Tint(accent, 0.72f),
        "accentLight" => Vector4.Lerp(accent, Spark, 0.4f),
        "ink" => ink,
        _ => throw new InvalidDataException($"Unknown creature paint role: {role}"),
    };

    private static float Number(JsonElement e, string name, float fallback = 0f) =>
        e.TryGetProperty(name, out var value) ? value.GetSingle() : fallback;

    private static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var value) && value.GetBoolean();

    private static Vector2 Point(JsonElement e) => new(e[0].GetSingle(), e[1].GetSingle());

    private static int[] Integers(JsonElement e) => e.EnumerateArray().Select(v => v.GetInt32()).ToArray();

    private static int[] OptionalIntegers(JsonElement e, string name) => e.TryGetProperty(name, out var value) ? Integers(value) : [];

    private static EyeState Eye(string? name) => name switch
    {
        "Open" => Open,
        "Wide" => Wide,
        "Shut" => Shut,
        "HalfShut" => HalfShut,
        "Squint" => Squint,
        "Happy" => Happy,
        "ThreeQ" => ThreeQ,
        "Quarter" => Quarter,
        "Drowsy" => Drowsy,
        "Heavy" => Heavy,
        _ => throw new InvalidDataException($"Unknown creature eye state: {name}"),
    };

    private static Key Pose(JsonElement e)
    {
        var ch = Neutral();
        foreach (var channel in e.GetProperty("channels").EnumerateObject())
        {
            if (!Enum.TryParse<Ch>(channel.Name, out var index) || index == Ch.Count)
            {
                throw new InvalidDataException($"Unknown creature channel: {channel.Name}");
            }

            ch[(int)index] = channel.Value.GetSingle();
        }

        return new Key(ch, Eye(e.GetProperty("eye").GetString()), Flag(e, "blush"));
    }

    private static Dictionary<int, Form> Load()
    {
        using var stream = typeof(CreatureLineArt).Assembly.GetManifestResourceStream("AetherOS.CreatureForms.json")
            ?? throw new InvalidDataException("Embedded creature form geometry is missing.");
        using var document = JsonDocument.Parse(stream);
        var forms = new Dictionary<int, Form>();
        foreach (var e in document.RootElement.EnumerateArray())
        {
            var m = e.GetProperty("material");
            var rig = e.GetProperty("rig");
            var form = new Form
            {
                Cell = Number(e, "cell", 384f),
                Cx = Number(e, "cx", 192f),
                Sole = Number(e, "sole", 309f),
                Scale = Number(e, "s", 0.75f),
                SketchCx = Number(e, "sketchCx", 256f),
                SketchGround = Number(e, "sketchGround", 440f),
                FaceY = Number(e, "faceY"),
                FaceScale = Number(e, "faceScale", 1f),
                Material = new Material(Number(m, "springiness"), Number(m, "trimLag")),
                Poses = e.GetProperty("poses").EnumerateArray().Select(Pose).ToArray(),
                Rig = new EyeRig(Number(rig, "dx"), Number(rig, "y"), Number(rig, "rx"), Number(rig, "ry"),
                    Number(rig, "pupilRx"), Number(rig, "pupilRy"), Number(rig, "ringW"), Number(rig, "pupilOut"),
                    Number(rig, "bigDx"), Number(rig, "bigDy"), Number(rig, "bigR"), Number(rig, "smallDx"),
                    Number(rig, "smallDy"), Number(rig, "smallR"), Number(rig, "shutBow"), Number(rig, "lashW"),
                    Flag(rig, "concentricRim"), Number(rig, "pupilDown", 0.09f)),
                Anchors = e.GetProperty("anchors").EnumerateObject().ToDictionary(p => p.Name, p => Point(p.Value)),
                FaceMotions = OptionalIntegers(e, "faceMotions"),
                AnchorMotions = e.GetProperty("anchorMotions").EnumerateObject().ToDictionary(p => p.Name, p => Integers(p.Value)),
                Motions = e.GetProperty("motions").EnumerateArray().Select(p => new Motion(
                    p.GetProperty("kind").GetString()!,
                    p.TryGetProperty("pivot", out var pivot) ? Point(pivot) : Vector2.Zero,
                    Number(p, "amplitude"))).ToArray(),
                Shapes = e.GetProperty("shapes").EnumerateArray().Select(p => new Shape(p)).ToArray(),
            };
            forms.Add(e.GetProperty("id").GetInt32(), form);
        }

        return forms;
    }

    private sealed record Motion(string Kind, Vector2 Pivot, float Amplitude);

    private sealed class Form
    {
        public float Cell { get; init; }

        public float Cx { get; init; }

        public float Sole { get; init; }

        public float Scale { get; init; }

        public float SketchCx { get; init; }

        public float SketchGround { get; init; }

        public float FaceY { get; init; }

        public float FaceScale { get; init; }

        public Material Material { get; init; }

        public EyeRig Rig { get; init; }

        public Key[] Poses { get; init; } = [];

        public Shape[] Shapes { get; init; } = [];

        public Motion[] Motions { get; init; } = [];

        public int[] FaceMotions { get; init; } = [];

        public Dictionary<string, Vector2> Anchors { get; init; } = [];

        public Dictionary<string, int[]> AnchorMotions { get; init; } = [];
    }

    private sealed class Shape
    {
        public Shape(JsonElement e)
        {
            Points = e.GetProperty("points").EnumerateArray().Select(Point).ToArray();
            Placed = new Vector2[Points.Length];
            Triangles = Integers(e.GetProperty("triangles"));
            Fill = e.GetProperty("fill").GetString()!;
            Stroke = e.GetProperty("stroke").GetString()!;
            Width = Number(e, "width");
            Closed = Flag(e, "closed");
            Motions = OptionalIntegers(e, "motions");
            Opacity = Number(e, "opacity", 1f);
            FillOpacity = Number(e, "fillOpacity", 1f);
            StrokeOpacity = Number(e, "strokeOpacity", 1f);
            if (Triangles.Length % 3 != 0 || Triangles.Any(i => i < 0 || i >= Points.Length))
            {
                throw new InvalidDataException("Invalid creature shape triangulation.");
            }
        }

        public Vector2[] Points { get; }

        public Vector2[] Placed { get; }

        public int[] Triangles { get; }

        public string Fill { get; }

        public string Stroke { get; }

        public float Width { get; }

        public bool Closed { get; }

        public int[] Motions { get; }

        public float Opacity { get; }

        public float FillOpacity { get; }

        public float StrokeOpacity { get; }
    }
}
