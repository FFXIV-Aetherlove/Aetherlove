using System;
using System.Numerics;
using AetherLove.Services.Media;
using AetherLove.Shared.VenueGames;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.VenueGames.Ui;

/// <summary>Draws one playing card from the card pack, turned and flipped. The faces are Byron Knoll's playing
/// cards (CC0), 250 by 363 pixels.</summary>
internal static class CardArt
{
    /// <summary>Height over width of every card in the pack.</summary>
    internal const float Aspect = 363f / 250f;

    private static string PathFor(string name) => MediaPaths.Downloaded("venuegames", "cards/" + name + ".png");

    /// <param name="center">Where the card's middle sits.</param>
    /// <param name="width">The card's width; the height follows <see cref="Aspect"/>.</param>
    /// <param name="angle">Turn in radians, clockwise.</param>
    /// <param name="faceUp">How far the card has turned over: 0 shows the back, 1 the face. In between the card
    /// narrows to its edge and widens again on the other side.</param>
    /// <param name="lift">0 to 1: how high the card is off the felt, drawn as a softer, wider shadow.</param>
    internal static void Draw(OsAppContext ctx, ImDrawListPtr dl, byte code, Vector2 center, float width, float angle,
                              float faceUp, float lift = 0f, uint tint = 0xFFFFFFFF)
    {
        var showFace = faceUp >= 0.5f && code != BlackjackCards.FaceDown;
        var squeeze = MathF.Abs(MathF.Cos(MathF.PI * Math.Clamp(faceUp, 0f, 1f)));
        if (code == BlackjackCards.FaceDown)
        {
            squeeze = 1f;
        }
        var half = new Vector2(width * 0.5f * MathF.Max(0.02f, squeeze), width * Aspect * 0.5f);

        var shadowOffset = new Vector2(ctx.Px(2f), ctx.Px(3f)) * (1f + lift * 3f);
        Quad(dl, center + shadowOffset, half * (1f + lift * 0.06f), angle, out var s1, out var s2, out var s3, out var s4);
        dl.AddQuadFilled(s1, s2, s3, s4, ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.35f - lift * 0.15f)));

        Quad(dl, center, half, angle, out var p1, out var p2, out var p3, out var p4);
        var texture = ctx.Capabilities.Textures.Get(PathFor(showFace ? BlackjackCards.ImageName(code) : "back"));
        if (texture is { } found)
        {
            dl.AddImageQuad(found, p1, p2, p3, p4, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f),
                new Vector2(0f, 1f), tint);
            return;
        }
        dl.AddQuadFilled(p1, p2, p3, p4, ImGui.GetColorU32(showFace ? new Vector4(0.98f, 0.96f, 0.93f, 1f) : VgArt.PanelHover));
        dl.AddQuad(p1, p2, p3, p4, ImGui.GetColorU32(VgArt.Accent), ctx.Px(1f));
    }

    private static void Quad(ImDrawListPtr dl, Vector2 center, Vector2 half, float angle,
                             out Vector2 p1, out Vector2 p2, out Vector2 p3, out Vector2 p4)
    {
        var cos = MathF.Cos(angle);
        var sin = MathF.Sin(angle);
        Vector2 Turn(float x, float y) => center + new Vector2(x * cos - y * sin, x * sin + y * cos);
        p1 = Turn(-half.X, -half.Y);
        p2 = Turn(half.X, -half.Y);
        p3 = Turn(half.X, half.Y);
        p4 = Turn(-half.X, half.Y);
    }
}
