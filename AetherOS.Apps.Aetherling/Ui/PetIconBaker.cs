using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using AetherLove;
using AetherOS.PetKit.Engine;
using AetherOS.PetKit.Rendering;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace AetherOS.Apps.Aetherling.Ui;

/// <summary>Bakes the home-screen tile picture of this account's own creature.
/// <para>The creature is vector art drawn into a draw list, so there is no texture to hand the shell.
/// <see cref="PetFrameRecorder"/> records the geometry one real draw emits, <see cref="PetFrameCompositor"/>
/// replays it into a bitmap the way a selfie does, and the result uploads as an ordinary texture. The tile
/// then costs one image per frame like every other app's, and this re-runs only when the saved look moves.</para></summary>
internal sealed class PetIconBaker(IAetherlingHost host, Func<bool> assetsReady)
{
    /// <summary>Baked well above tile size so the shell's downscale does the smoothing: the compositor
    /// samples nearest-neighbour and has no anti-aliasing of its own.</summary>
    private const int Side = 256;

    /// <summary>How much of the square the painted creature fills on its longer side.</summary>
    private const float Fill = 0.92f;

    /// <summary>Frames the fresh runtime is drawn before the still is taken. The body is a spring that
    /// reaches its rest pose over real seconds, and a layer the texture cache has not decoded yet is
    /// skipped by the draw, so the recording is only complete once the same frame has been drawn a while.</summary>
    private const int SettleFrames = 45;

    private readonly PetRuntime _runtime = new() { SuppressNook = true };
    private string _baked = string.Empty;
    private int _settled;
    private volatile bool _baking;
    private volatile IDalamudTextureWrap? _fresh;
    private IDalamudTextureWrap? _wrap;

    /// <summary>The baked picture, or null until one exists. Callers fall back to the shipped icon.</summary>
    public ImTextureID? Icon => _wrap?.Handle;

    /// <summary>A pack landing brings accessories the last bake drew without, so the picture is taken again.</summary>
    public void ReloadCatalogue()
    {
        _runtime.ReloadCatalogue();
        _baked = string.Empty;
        _settled = 0;
    }

    /// <summary>Draw thread only, from the tile. Loads, settles and bakes across frames; a frame where
    /// nothing has moved costs one string compare.</summary>
    public void Refresh()
    {
        if (_fresh is { } arrived)
        {
            _fresh = null;
            _wrap?.Dispose();
            _wrap = arrived;
        }

        if (_baking || host.Snapshot is not { Adult: not null } core || !assetsReady())
        {
            return;
        }

        var look = core.Look;
        var key = $"{PetState.FormFolder(core)}|{look?.Palette}|{string.Join(',', look?.Accessories ?? [])}";
        if (key == _baked)
        {
            return;
        }

        _runtime.EnsureLoaded(host.AssetRoot, PetState.FormFolder(core));
        _runtime.ApplyLook(core);
        if (!_runtime.Ready)
        {
            return;
        }
        // Full motion, although only one frame of it is ever kept: reduce-motion rests the arms
        // at their pins, where the body hides them, and an icon missing its hands is not the
        // creature. Nothing animates here, so there is nothing for the setting to spare.
        _runtime.Tick(false);

        if (_settled < SettleFrames)
        {
            _settled++;
            DrawOffscreen(record: false);
            return;
        }

        // The recorder is one global buffer and a selfie in flight owns it.
        if (PetFrameRecorder.Recording)
        {
            return;
        }
        _settled = 0;
        // Set before the upload finishes: a failed bake keeps the shipped icon rather than retrying forever.
        _baked = key;
        Bake();
    }

    private void Bake()
    {
        var quads = new List<PetQuad>();
        var strokes = new List<PetStroke>();
        PetFrameRecorder.Recording = true;
        try
        {
            DrawOffscreen(record: true);
            quads.AddRange(PetFrameRecorder.FrameQuads);
            strokes.AddRange(PetFrameRecorder.FrameStrokes);
        }
        finally
        {
            PetFrameRecorder.Recording = false;
            PetFrameRecorder.Clear();
        }

        if (!FitToSquare(quads, strokes))
        {
            return;
        }

        _baking = true;
        Task.Run(async () =>
        {
            try
            {
                using var picture = new Image<Rgba32>(Side, Side);
                PaintBackplate(picture);
                PetFrameCompositor.Compose(picture, quads, strokes, Vector2.One);
                PetFrameCompositor.Forget();
                var pixels = new byte[Side * Side * 4];
                picture.CopyPixelDataTo(pixels);
                _fresh = await UiHost.TextureProvider
                    .CreateFromRawAsync(RawImageSpecification.Rgba32(Side, Side), pixels, "aetherling-tile")
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                UiHost.Log.Warning(ex, "[Aetherling] The tile picture could not be baked.");
            }
            finally
            {
                _baking = false;
            }
        });
    }

    /// <summary>Squares the recorded geometry up against what the creature ACTUALLY painted, which is a
    /// good deal smaller than its nominal box and different again for every form and worn piece. False when
    /// nothing was painted, which is the frame to try again on.</summary>
    private static bool FitToSquare(List<PetQuad> quads, List<PetStroke> strokes)
    {
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var quad in quads)
        {
            min = Vector2.Min(min, Vector2.Min(quad.Min, quad.Max));
            max = Vector2.Max(max, Vector2.Max(quad.Min, quad.Max));
        }
        foreach (var point in strokes.SelectMany(stroke => stroke.Points))
        {
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }

        var span = max - min;
        if (span.X <= 0f || span.Y <= 0f)
        {
            return false;
        }

        var scale = Side * Fill / MathF.Max(span.X, span.Y);
        var offset = (new Vector2(Side) - (span * scale)) * 0.5f;
        Vector2 Place(Vector2 point) => ((point - min) * scale) + offset;

        for (var i = 0; i < quads.Count; i++)
        {
            var quad = quads[i];
            quads[i] = quad with
            {
                Min = Place(quad.Min), Max = Place(quad.Max),
                Corners = quad.Corners?.Select(Place).ToArray(),
            };
        }
        for (var i = 0; i < strokes.Count; i++)
        {
            var stroke = strokes[i];
            var points = new Vector2[stroke.Points.Length];
            for (var p = 0; p < points.Length; p++)
            {
                points[p] = Place(stroke.Points[p]);
            }
            strokes[i] = stroke with { Points = points, Thickness = stroke.Thickness * scale };
        }
        return true;
    }

    /// <summary>One real draw of the creature, under a clip rect with no area: the recorder takes the
    /// geometry it emits and the screen takes nothing. The framing is settled afterwards by
    /// <see cref="FitToSquare"/>, so the size here is only a working resolution.</summary>
    private void DrawOffscreen(bool record)
    {
        var size = (float)Side;
        var bottomCentre = new Vector2(Side * 0.5f, Side);

        var dl = ImGui.GetBackgroundDrawList();
        dl.PushClipRect(Vector2.Zero, Vector2.Zero, true);
        try
        {
            if (record)
            {
                PetFrameRecorder.Begin();
            }
            _runtime.Draw(dl, host.Textures, bottomCentre, size, _runtime.Pose);
        }
        finally
        {
            dl.PopClipRect();
        }
    }

    /// <summary>The app's own tile gradient, painted first: a tile picture has to be opaque, and the
    /// compositor composites onto an opaque destination.</summary>
    private static void PaintBackplate(Image<Rgba32> picture)
    {
        for (var y = 0; y < Side; y++)
        {
            var colour = Vector4.Lerp(
                AetherlingApp.TileTopColor, AetherlingApp.TileBottomColor, (y + 0.5f) / Side);
            var pixel = new Rgba32(
                (byte)Math.Clamp(colour.X * 255f, 0f, 255f),
                (byte)Math.Clamp(colour.Y * 255f, 0f, 255f),
                (byte)Math.Clamp(colour.Z * 255f, 0f, 255f),
                byte.MaxValue);
            picture.Frames.RootFrame.PixelBuffer.DangerousGetRowSpan(y).Fill(pixel);
        }
    }
}
