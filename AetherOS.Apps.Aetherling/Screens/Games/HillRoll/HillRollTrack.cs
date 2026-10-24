using System;
using System.Collections.Generic;

namespace AetherOS.Apps.Aetherling.Screens.Games.HillRoll;

/// <summary>What a stretch of rail is.</summary>
internal enum PieceKind
{
    Flat,
    Roll,
    Descent,
    Climb,
    Gap,
    Ramp,
    Fork,
    StepUp,
    StepDown,
}

/// <summary>One stretch of the generated road. Pieces join level, except where a Ramp's kicked lip
/// meets a Gap or a Fork, and where a step starts: a StepUp stands a riser in front of the cart that
/// only a jump clears, a StepDown drops the rails away under it.</summary>
internal sealed class Piece(PieceKind kind, float start, float length, float h0, float h1, float amp, float rise)
{
    public PieceKind Kind { get; } = kind;

    public float Start { get; } = start;

    public float Length { get; } = length;

    public float End => Start + Length;

    /// <summary>Height at the start and at the end of the piece.</summary>
    public float H0 { get; } = h0;

    public float H1 { get; } = h1;

    /// <summary>A Roll's crest height over H0, a Ramp's kick; unused elsewhere.</summary>
    public float Amp { get; } = amp;

    /// <summary>How far the rails jump at the piece's start: up for a StepUp, down (negative) for a
    /// StepDown, zero for every other piece.</summary>
    public float Rise { get; } = rise;

    /// <summary>A Fork's upper rail: its own start and end inside the piece, and its height.</summary>
    public float UpperStart { get; init; }

    public float UpperEnd { get; init; }

    public float UpperHeight { get; init; }

    public bool HasUpper => Kind == PieceKind.Fork;

    /// <summary>How far below the lips a Gap's pit floor lies.</summary>
    public const float PitDepth = 8f;

    /// <summary>How high a Fork's upper rail runs over its floor: over a standing creature's head on
    /// the low track and over the apex of a jump from level (4.45 m), under the apex of a jump off the
    /// Ramp's lip, so the Ramp is the one way up.</summary>
    public const float UpperLift = 4.8f;

    public float Height(float x)
    {
        var t = Math.Clamp((x - Start) / Length, 0f, 1f);
        switch (Kind)
        {
            case PieceKind.Roll:
                var s = MathF.Sin(MathF.PI * t);
                return H0 + (Amp * s * s);
            case PieceKind.Descent:
            case PieceKind.Climb:
                return H0 + ((H1 - H0) * t * t * (3f - (2f * t)));
            case PieceKind.Gap:
                return H0 - PitDepth;
            case PieceKind.Ramp:
                return H0 + (Amp * t * t);
            default:
                return H0;
        }
    }

    public float Slope(float x)
    {
        var t = Math.Clamp((x - Start) / Length, 0f, 1f);
        switch (Kind)
        {
            case PieceKind.Roll:
                return Amp * MathF.PI * MathF.Sin(2f * MathF.PI * t) / Length;
            case PieceKind.Descent:
            case PieceKind.Climb:
                return (H1 - H0) * 6f * t * (1f - t) / Length;
            case PieceKind.Ramp:
                return 2f * Amp * t / Length;
            default:
                return 0f;
        }
    }
}

/// <summary>The generated road: a list of pieces ahead of the cart, dropped behind it. Height, slope
/// and curvature are lookups on the piece under x, so the road can carry gaps, ramps, steps and a
/// floating second rail, which a closed formula could not.</summary>
internal sealed class HillRollTrack
{
    private readonly List<Piece> _pieces = [];

    public IReadOnlyList<Piece> Pieces => _pieces;

    public float End => _pieces.Count == 0 ? 0f : _pieces[^1].End;

    public float EndHeight => _pieces.Count == 0 ? 0f : _pieces[^1].H1;

    public void Clear() => _pieces.Clear();

    /// <summary>Appends a piece. <paramref name="drop"/> is how far a Descent falls or a Climb rises;
    /// <paramref name="amp"/> is a Roll's crest, a Ramp's kick, or a step's height.</summary>
    public Piece Add(PieceKind kind, float length, float amp = 0f, float drop = 0f)
    {
        var start = End;
        var prev = EndHeight;
        var rise = kind switch
        {
            PieceKind.StepUp => amp,
            PieceKind.StepDown => -amp,
            _ => 0f,
        };
        var h0 = prev + rise;
        var h1 = kind switch
        {
            PieceKind.Descent => h0 - drop,
            PieceKind.Climb => h0 + drop,
            PieceKind.Ramp => h0 + amp,
            _ => h0,
        };
        var pieceAmp = kind is PieceKind.StepUp or PieceKind.StepDown ? 0f : amp;
        var piece = kind == PieceKind.Fork
            ? new Piece(kind, start, length, h0, h1, pieceAmp, rise)
            {
                UpperStart = start + 6f,
                UpperEnd = start + length - 12f,
                UpperHeight = h0 + Piece.UpperLift,
            }
            : new Piece(kind, start, length, h0, h1, pieceAmp, rise);
        _pieces.Add(piece);
        return piece;
    }

    public void DropBefore(float x) => _pieces.RemoveAll(p => p.End < x);

    public Piece? At(float x)
    {
        foreach (var piece in _pieces)
        {
            if (x >= piece.Start && x < piece.End)
            {
                return piece;
            }
        }
        return _pieces.Count > 0 && x >= _pieces[^1].End ? _pieces[^1] : null;
    }

    public float Height(float x) => At(x)?.Height(x) ?? 0f;

    public float Slope(float x) => At(x)?.Slope(x) ?? 0f;

    /// <summary>How fast the slope turns, per metre. Gap lips and steps show here as nothing: they are
    /// found with <see cref="InGap"/> and <see cref="StepIn"/>, never with this.</summary>
    public float Curvature(float x) => Slope(x + 0.5f) - Slope(x - 0.5f);

    /// <summary>The height of the upper rail at x when a Fork's rail spans it, else null.</summary>
    public float? Upper(float x)
    {
        var piece = At(x);
        return piece is { HasUpper: true } && x >= piece.UpperStart && x <= piece.UpperEnd ? piece.UpperHeight : null;
    }

    public bool InGap(float x) => At(x)?.Kind == PieceKind.Gap;

    /// <summary>The step whose riser or drop the cart crossed moving from <paramref name="x0"/> to
    /// <paramref name="x1"/>, if any.</summary>
    public Piece? StepIn(float x0, float x1)
    {
        foreach (var piece in _pieces)
        {
            if (piece.Rise != 0f && piece.Start > x0 && piece.Start <= x1)
            {
                return piece;
            }
        }
        return null;
    }
}
