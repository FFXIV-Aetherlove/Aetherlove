using System;
using System.Numerics;
using AetherLove.Services;
using AetherLove.UI;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace AetherOS.Apps.Yapper;

/// <summary>Yapper's bottom sheet: a scrim over the app's own rectangle and an opaque tinted panel rising from the
/// bottom edge, with a grip, a title and a close button. It holds one body at a time; opening another replaces it.
/// The panel is capped at 94% of the app's height and scrolls past that.</summary>
internal sealed class YapperSheet
{
    private const float MaxHeightShare = 0.94f;
    private const double SlideSeconds = 0.18;

    private string? _title;
    private Action<float>? _body;
    private Action? _onClosed;
    private float _bodyH;
    private double _openedAt;
    private int _version;

    public bool IsOpen => _body is not null;

    /// <summary>Shows <paramref name="body"/>, which draws at the width it is handed. <paramref name="onClosed"/> runs
    /// once however the sheet goes away.</summary>
    public void Open(string title, Action<float> body, Action? onClosed = null)
    {
        var replacing = _body is not null;
        _onClosed?.Invoke();
        _title = title;
        _body = body;
        _onClosed = onClosed;
        _bodyH = 0f;
        _version++;
        if (!replacing)
        {
            _openedAt = ImGui.GetTime();
        }
    }

    public void Close()
    {
        var closed = _onClosed;
        _version++;
        _title = null;
        _body = null;
        _onClosed = null;
        closed?.Invoke();
    }

    /// <summary>Draws over the whole current window. Call after the screen body so the layer sits above it.</summary>
    public void Draw()
    {
        if (_body is not { } body)
        {
            return;
        }
        var winPos = ImGui.GetWindowPos();
        var winSize = ImGui.GetWindowSize();
        var raw = (float)Math.Clamp((ImGui.GetTime() - _openedAt) / SlideSeconds, 0.0, 1.0);
        var ease = AccessibilityService.ReduceMotion ? 1f : 1f - MathF.Pow(1f - raw, 3f);

        ImGui.SetCursorScreenPos(winPos);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Vector4.Zero);
        using var layer = ImRaii.Child("##yapSheetLayer", winSize, false,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        ImGui.PopStyleColor();
        ImGui.PopStyleVar();
        if (!layer.Success)
        {
            return;
        }

        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(winPos, winPos + winSize, YapperTheme.U32(YapperTheme.Scrim with { W = YapperTheme.Scrim.W * ease }));

        var pad = Px(16f);
        var headerH = Px(58f);
        var maxBodyH = winSize.Y * MaxHeightShare - headerH - pad;
        var bodyH = _bodyH > 0f ? MathF.Min(_bodyH, maxBodyH) : maxBodyH;
        var sheetH = headerH + bodyH + pad;
        var tl = new Vector2(winPos.X, winPos.Y + winSize.Y - sheetH + (1f - ease) * sheetH * 0.35f);
        var br = new Vector2(winPos.X + winSize.X, winPos.Y + winSize.Y + Px(24f));

        dl.AddRectFilled(tl, br, YapperTheme.U32(YapperTheme.Sheet), Px(22f), ImDrawFlags.RoundCornersTop);
        dl.AddLine(tl + new Vector2(Px(22f), 0f), tl + new Vector2(winSize.X - Px(22f), 0f),
            YapperTheme.U32(YapperTheme.Separator));
        var gripC = new Vector2(tl.X + winSize.X * 0.5f, tl.Y + Px(9f));
        dl.AddRectFilled(gripC - new Vector2(Px(18f), Px(2f)), gripC + new Vector2(Px(18f), Px(2f)),
            YapperTheme.U32(YapperTheme.FaintInk), Px(2f));

        var closeSize = Px(32f);
        var closeTl = new Vector2(tl.X + winSize.X - pad - closeSize, tl.Y + (headerH - closeSize) * 0.5f + Px(4f));
        ImGui.SetCursorScreenPos(closeTl);
        if (ImGui.InvisibleButton("##yapSheetClose", new Vector2(closeSize, closeSize)))
        {
            Close();
            return;
        }
        HandOnHover();
        if (ImGui.IsItemHovered())
        {
            dl.AddCircleFilled(closeTl + new Vector2(closeSize, closeSize) * 0.5f, closeSize * 0.5f, YapperTheme.U32(YapperTheme.Hover));
        }
        IconDraw.AddCentered(dl, FontAwesomeIcon.Times, Px(15f), closeTl + new Vector2(closeSize, closeSize) * 0.5f,
            YapperTheme.U32(YapperTheme.MutedInk));

        using (YapperFonts.Get(YapperText.Title)?.Push())
        {
            var titleY = tl.Y + (headerH - ImGui.GetTextLineHeight()) * 0.5f + Px(4f);
            dl.AddText(new Vector2(tl.X + pad, titleY), YapperTheme.U32(YapperTheme.AuthorInk),
                TruncateToWidth(_title ?? string.Empty, winSize.X - pad * 3f - closeSize));
        }

        ImGui.SetCursorScreenPos(new Vector2(tl.X + pad, tl.Y + headerH));
        PushScrollbarStyle();
        using (var panel = ImRaii.Child("##yapSheetBody", new Vector2(winSize.X - pad * 2f, bodyH), false,
                   _bodyH > maxBodyH ? ImGuiWindowFlags.None : ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            if (panel.Success)
            {
                var version = _version;
                body(ImGui.GetContentRegionAvail().X);
                if (_version == version)
                {
                    _bodyH = ImGui.GetCursorPosY();
                }
            }
        }
        PopScrollbarStyle();
        if (_body is null)
        {
            return;
        }

        // Submitted last so the close button above wins its clicks; only a click above the panel dismisses.
        ImGui.SetCursorScreenPos(winPos);
        if (ImGui.InvisibleButton("##yapSheetScrim", winSize) && ImGui.GetMousePos().Y < tl.Y)
        {
            Close();
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Escape))
        {
            Close();
        }
    }
}
