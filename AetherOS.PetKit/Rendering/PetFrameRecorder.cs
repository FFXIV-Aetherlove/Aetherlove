using System;
using System.Collections.Generic;
using System.Numerics;

namespace AetherOS.PetKit.Rendering;

/// <summary>One textured quad the creature drew this frame, in screen pixels, with the atlas it came from
/// named by PATH rather than by texture handle: whoever replays this is painting into a bitmap, not into
/// ImGui, and cannot do anything with a GPU handle.</summary>
public readonly record struct PetQuad(
    string TexturePath, Vector2 Min, Vector2 Max, Vector2 Uv0, Vector2 Uv1, uint Colour,
    Vector2[]? Corners = null, int DrawOrder = -1);

/// <summary>One path the creature drew (the dynamic mouth): a convex fill when
/// <see cref="Thickness"/> is zero, a stroked polyline otherwise.</summary>
public readonly record struct PetStroke(Vector2[] Points, bool Closed, float Thickness, uint Colour,
    int DrawOrder = -1);

/// <summary>What the creature drew, recorded as geometry so a still can be composited out of it.
/// <para>The floating creature is an ImGui overlay, and ImGui renders AFTER the backbuffer read a selfie
/// takes, so a photographed creature is never in the shot: it has to be painted back in afterwards. Rather
/// than a second renderer that would drift from this one, the real draw path records what it just drew and
/// the compositor replays exactly that.</para>
/// <para>Draw-thread only, and off unless somebody is about to take a picture.</para></summary>
public static class PetFrameRecorder
{
    private static readonly List<PetQuad> Quads = [];
    private static readonly List<PetStroke> Strokes = [];
    private static int _drawOrder;

    /// <summary>Set while a capture is pending. Off, every method here is a branch and nothing else.</summary>
    public static bool Recording { get; set; }

    public static IReadOnlyList<PetQuad> FrameQuads => Quads;

    public static IReadOnlyList<PetStroke> FrameStrokes => Strokes;

    /// <summary>Starts a fresh frame. Called by the creature's own draw, so the recording is always the last
    /// COMPLETE frame rather than half of two.</summary>
    public static void Begin()
    {
        if (!Recording)
        {
            return;
        }
        Quads.Clear();
        Strokes.Clear();
        _drawOrder = 0;
    }

    public static void Add(string texturePath, Vector2 min, Vector2 max, Vector2 uv0, Vector2 uv1, uint colour)
    {
        if (Recording && texturePath.Length > 0)
        {
            Quads.Add(new PetQuad(texturePath, min, max, uv0, uv1, colour, DrawOrder: _drawOrder++));
        }
    }

    public static void AddQuad(string texturePath, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3,
        Vector2 uv0, Vector2 uv1, uint colour)
    {
        if (Recording && texturePath.Length > 0)
        {
            Quads.Add(new PetQuad(texturePath,
                Vector2.Min(Vector2.Min(p0, p1), Vector2.Min(p2, p3)),
                Vector2.Max(Vector2.Max(p0, p1), Vector2.Max(p2, p3)),
                uv0, uv1, colour, [p0, p1, p2, p3], _drawOrder++));
        }
    }

    public static void Add(IReadOnlyList<Vector2> points, bool closed, float thickness, uint colour)
    {
        if (!Recording || points.Count < 2)
        {
            return;
        }
        var copy = new Vector2[points.Count];
        for (var i = 0; i < points.Count; i++)
        {
            copy[i] = points[i];
        }
        Strokes.Add(new PetStroke(copy, closed, thickness, colour, _drawOrder++));
    }

    /// <summary>A filled disc, as the polygon the replay speaks: it has no circle of its own.</summary>
    public static void AddDisc(Vector2 centre, float radius, uint colour)
    {
        if (!Recording || radius <= 0.3f)
        {
            return;
        }
        var poly = new Vector2[12];
        for (var i = 0; i < poly.Length; i++)
        {
            var angle = MathF.Tau * i / poly.Length;
            poly[i] = centre + new Vector2(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius);
        }
        Strokes.Add(new PetStroke(poly, true, 0f, colour, _drawOrder++));
    }

    /// <summary>Drops whatever was held, so a cancelled capture leaves nothing behind.</summary>
    public static void Clear()
    {
        Quads.Clear();
        Strokes.Clear();
        _drawOrder = 0;
    }
}
