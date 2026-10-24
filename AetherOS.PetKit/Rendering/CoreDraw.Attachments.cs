using System;
using System.Numerics;
using AetherOS.PetKit.Engine;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.PetKit.Rendering;

public sealed partial class CoreDraw
{
    /// <summary>Draws the atlas attachments belonging to one body layer. Every local corner rotates
    /// before pose squash and mirroring, keeping the textured artwork and its native pin together.</summary>
    public void DrawAccessoryPieces(ImDrawListPtr drawList, ITextureCache textures, string imagePath,
        AccessoryDef def, Vector2 bottomCentre, float displaySize, PetPose pose, bool behind,
        float alpha = 1f, PartsRig? parts = null, HandFx? hands = null)
    {
        if (!def.HasPieces || textures.Get(imagePath) is not { } handle)
        {
            return;
        }

        var manifest = _assets.Manifest;
        var drawPose = pose;
        if (def.StaysStill)
        {
            drawPose.Scale = Vector2.One;
            drawPose.Offset = Vector2.Zero;
            drawPose.CellIndex = manifest.RestCell ?? pose.CellIndex;
            drawPose.NextCellIndex = drawPose.CellIndex;
            drawPose.FramePhase = 0f;
            drawPose.SmoothAnchors = false;
            drawPose.DrawnAnchor = null;
            parts = PartsRig.Rest;
            hands = null;
        }

        parts ??= PartsRig.Rest;
        var ds = displaySize / manifest.Cell;
        var toCell = manifest.Cell / 256f;
        var local = drawPose.FlipX ? drawPose.Offset with { X = -drawPose.Offset.X } : drawPose.Offset;
        var anchorBase = bottomCentre + (local * (displaySize / 256f));
        var (fitScale, fitOffset, fitRotation) = manifest.FitFor(def.Slot, def.Name);
        var itemScale = toCell * manifest.SlotScaleFor(def.Slot) * fitScale;
        var colour = ImGui.ColorConvertFloat4ToU32(new Vector4(1f, 1f, 1f, alpha));

        foreach (var piece in def.Pieces)
        {
            if (!piece.IsValid(def.AtlasSize) || !manifest.Anchors.ContainsKey(piece.Anchor)
                || piece.DrawsBehind(def, manifest) != behind)
            {
                continue;
            }

            var anchor = piece.Motion == "tail"
                ? parts.TailSeat ?? manifest.AnchorFor(piece.Anchor, drawPose)
                : manifest.AnchorFor(piece.Anchor, drawPose);
            var correction = fitOffset;
            var motionScale = 1f;
            var mirrorSide = def.Mirror ? -1f : 1f;
            var angle = ((piece.Rotation * mirrorSide) + fitRotation) * (MathF.PI / 180f);
            if (piece.Motion == "ear")
            {
                var ear = piece.Anchor == "earL" ? 0 : 1;
                var side = ear == 0 ? -1f : 1f;
                parts.Ears.Sample(ear, out var degrees, out motionScale, out _);
                angle += degrees * side * (MathF.PI / 180f);
                correction.X *= side;
            }
            else if (piece.Motion == "tail")
            {
                angle += parts.Tail.Deltas(2, piece.Response)[1];
            }
            else if (hands is { Enabled: true }
                && hands.TryGet(piece.Anchor, out var handOffset, out var handTilt))
            {
                anchor += handOffset * toCell;
                angle += handTilt;
            }
            anchor += (correction + (new Vector2(piece.OffsetPoint.X * mirrorSide, piece.OffsetPoint.Y) * fitScale)) * toCell;

            var sin = MathF.Sin(angle);
            var cos = MathF.Cos(angle);
            var origin = piece.LogicalOrigin;
            Vector2 Place(float x, float y)
            {
                var delta = (new Vector2(x, y) - origin) * (itemScale * motionScale);
                if (def.Mirror)
                {
                    delta.X = -delta.X;
                }
                var cell = anchor + new Vector2((delta.X * cos) - (delta.Y * sin),
                    (delta.X * sin) + (delta.Y * cos));
                if (drawPose.FlipX)
                {
                    cell.X = manifest.Cell - cell.X;
                }
                return LocalToScreen(manifest, cell, drawPose.Scale, anchorBase, ds);
            }

            var p0 = Place(0f, 0f);
            var p1 = Place(piece.Width, 0f);
            var p2 = Place(piece.Width, piece.Height);
            var p3 = Place(0f, piece.Height);
            var region = piece.Region;
            var uv0 = new Vector2((region[0] + 0.5f) / def.AtlasSize[0],
                (region[1] + 0.5f) / def.AtlasSize[1]);
            var uv1 = new Vector2((region[0] + region[2] - 0.5f) / def.AtlasSize[0],
                (region[1] + region[3] - 0.5f) / def.AtlasSize[1]);
            drawList.AddImageQuad(handle, p0, p1, p2, p3,
                uv0, new Vector2(uv1.X, uv0.Y), uv1, new Vector2(uv0.X, uv1.Y), colour);
            PetFrameRecorder.AddQuad(imagePath, p0, p1, p2, p3, uv0, uv1, colour);
        }
    }
}
