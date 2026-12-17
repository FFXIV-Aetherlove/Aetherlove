using System;
using System.Numerics;
using AetherLove.Services;
using AetherLove.UI;
using AetherOS.Apps.VenueGames.Localization;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace AetherOS.Apps.VenueGames.Ui;

/// <summary>The few controls every Venue Games screen shares: buttons, a segmented choice, a number field,
/// section labels and the card background.</summary>
internal static class VgUi
{
    internal const float PadX = 16f;

    internal static readonly Vector4 TileTop = VgArt.Accent;
    internal static readonly Vector4 TileBottom = VgArt.Background;
    internal static readonly Vector4 CardFill = VgArt.PanelFill;
    internal static readonly Vector4 CardBorder = VgArt.MutedAccent with { W = 0.45f };

    internal static float ButtonHeight(OsAppContext ctx) => ctx.Px(44f);

    internal static float ButtonWidth(OsAppContext ctx, string label, float minimum)
    {
        using var font = VgFonts.Button?.Push();
        return MathF.Max(ctx.Px(minimum), ImGui.CalcTextSize(UiText.T(ctx, label)).X + ctx.Px(28f));
    }

    /// <summary>Frame padding and rounding that make an input field the same height as <see cref="Button"/>.</summary>
    internal static IDisposable TallFrame(OsAppContext ctx)
    {
        var padY = MathF.Max(0f, (ButtonHeight(ctx) - ImGui.GetFontSize()) * 0.5f);
        return ImRaii.PushStyle(ImGuiStyleVar.FramePadding, new Vector2(ctx.Px(10f), padY))
            .Push(ImGuiStyleVar.FrameRounding, ctx.Px(10f));
    }

    internal static bool Button(OsAppContext ctx, string label, float width, bool primary = false, bool enabled = true)
    {
        using var font = VgFonts.Button?.Push();
        var separator = label.IndexOf("##", StringComparison.Ordinal);
        var caption = UiText.T(ctx, separator >= 0 ? label[..separator] : label);
        var textSize = ImGui.CalcTextSize(caption, false, width - ctx.Px(24f));
        var height = MathF.Max(ButtonHeight(ctx), textSize.Y + ctx.Px(20f));
        var at = ImGui.GetCursorScreenPos();
        using var disabledAlpha = ImRaii.PushStyle(ImGuiStyleVar.DisabledAlpha, 1f);
        using var disabled = ImRaii.Disabled(!enabled);
        var clicked = ImGui.InvisibleButton(label, new Vector2(width, height));
        var hovered = enabled && ImGui.IsItemHovered();
        var pressed = enabled && ImGui.IsItemActive();
        var draw = ImGui.GetWindowDrawList();
        var fill = !enabled ? VgArt.DisabledFill : primary
            ? pressed ? VgArt.AccentPressed : hovered ? VgArt.AccentHover : VgArt.Accent
            : pressed ? VgArt.InputFill : hovered ? VgArt.PanelHover : VgArt.PanelFill;
        var ink = !enabled ? VgArt.DisabledInk : primary ? VgArt.OnGold : VgArt.Body;
        draw.AddRectFilled(at, at + new Vector2(width, height), ImGui.GetColorU32(fill), ctx.Px(8f));
        draw.AddRect(at, at + new Vector2(width, height),
            ImGui.GetColorU32(!enabled ? VgArt.DisabledInk with { W = 0.5f } : hovered ? VgArt.AccentHover : VgArt.Accent),
            ctx.Px(8f), ImDrawFlags.None, ctx.Px(1f));
        var textAt = at + new Vector2(MathF.Max(ctx.Px(12f), (width - textSize.X) * 0.5f), (height - textSize.Y) * 0.5f);
        draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(), textAt, ImGui.GetColorU32(ink),
            caption, width - ctx.Px(24f));
        if (enabled)
        {
            HandOnHover();
        }
        return clicked && enabled;
    }

    internal static bool CallButton(OsAppContext ctx, string id, string call, float width)
    {
        return Button(ctx, call + id, width, primary: true);
    }

    /// <summary>Choices that wrap long labels and return whether the pick changed.</summary>
    internal static bool Choice(OsAppContext ctx, string id, string[] labels, ref int index, float width)
    {
        using var font = VgFonts.Button?.Push();
        var dl = ImGui.GetWindowDrawList();
        var gap = ctx.Px(6f);
        var captions = new string[labels.Length];
        var columns = labels.Length;
        var oneRowWidth = (width - gap * (columns - 1)) / columns;
        for (var i = 0; i < labels.Length; i++)
        {
            captions[i] = UiText.T(ctx, labels[i]);
            if (columns > 2 && ImGui.CalcTextSize(captions[i]).X > oneRowWidth - ctx.Px(20f))
            {
                columns = 2;
            }
        }
        var w = (width - gap * (columns - 1)) / columns;
        var textWidth = MathF.Max(ctx.Px(16f), w - ctx.Px(20f));
        var h = ButtonHeight(ctx);
        foreach (var caption in captions)
        {
            h = MathF.Max(h, ImGui.CalcTextSize(caption, false, textWidth).Y + ctx.Px(20f));
        }
        var start = ImGui.GetCursorScreenPos();
        var changed = false;
        for (var i = 0; i < labels.Length; i++)
        {
            var tl = start + new Vector2(i % columns * (w + gap), i / columns * (h + gap));
            var lastAlone = labels.Length % columns == 1 && i == labels.Length - 1 && i > 0;
            var itemW = lastAlone ? width : w;
            ImGui.SetCursorScreenPos(tl);
            if (ImGui.InvisibleButton($"##{id}{i}", new Vector2(itemW, h)) && index != i)
            {
                index = i;
                changed = true;
            }
            var hovered = ImGui.IsItemHovered();
            if (hovered)
            {
                HandOnHover();
            }
            var on = index == i;
            var fill = on ? hovered ? VgArt.AccentHover : VgArt.Accent : hovered ? VgArt.PanelHover : VgArt.InputFill;
            dl.AddRectFilled(tl, tl + new Vector2(itemW, h), ImGui.GetColorU32(fill), ctx.Px(8f));
            dl.AddRect(tl, tl + new Vector2(itemW, h), ImGui.GetColorU32(hovered ? VgArt.AccentHover : VgArt.Accent),
                ctx.Px(8f), ImDrawFlags.None, ctx.Px(1f));
            var sz = ImGui.CalcTextSize(captions[i], false, textWidth);
            dl.AddText(ImGui.GetFont(), ImGui.GetFontSize(),
                tl + new Vector2(MathF.Max(ctx.Px(10f), (itemW - sz.X) * 0.5f), (h - sz.Y) * 0.5f),
                ImGui.GetColorU32(on ? VgArt.OnGold : VgArt.Body), captions[i], textWidth);
        }
        var rows = (labels.Length + columns - 1) / columns;
        ImGui.SetCursorScreenPos(new Vector2(start.X, start.Y + rows * h + (rows - 1) * gap));
        ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
        return changed;
    }

    /// <summary>Design height of the strip under a scrolling page that holds <see cref="ScrollCue"/>.</summary>
    internal const float ScrollCueStrip = 40f;

    /// <summary>A circled down chevron that says more of the page sits below. Drawn in its own strip under the
    /// scrolling page, never over it, so it cannot hide the page's last lines.</summary>
    internal static void ScrollCue(OsAppContext ctx, Vector2 center)
    {
        var dl = ImGui.GetWindowDrawList();
        var radius = ctx.Px(15f);
        dl.AddCircleFilled(center, radius, ImGui.GetColorU32(VgArt.PanelFill));
        dl.AddCircle(center, radius, ImGui.GetColorU32(VgArt.Accent), 0, ctx.Px(1.5f));
        IconDraw.AddCentered(dl, FontAwesomeIcon.ChevronDown, radius * 0.9f, center + new Vector2(0f, ctx.Px(1f)),
            ImGui.GetColorU32(VgArt.Accent));
    }

    /// <summary>A labelled whole-number field clamped to a range.</summary>
    internal static void Number(OsAppContext ctx, string label, string id, ref int value, int min, int max, float width)
    {
        Text(ctx, VgArt.Body, label);
        ImGui.SetNextItemWidth(width);
        using var frame = TallFrame(ctx);
        if (ImGui.InputInt($"##{id}", ref value, 0))
        {
            value = Math.Clamp(value, min, max);
        }
    }

    internal static void Label(OsAppContext ctx, string text)
    {
        ImGui.Dummy(new Vector2(0f, ctx.Px(10f)));
        Text(ctx, VgArt.Body, text);
    }

    internal static void Section(OsAppContext ctx, string title)
    {
        ImGui.Dummy(new Vector2(0f, ctx.Px(10f)));
        ImGui.SetCursorPosX(ctx.Px(PadX));
        using (VgFonts.Button?.Push())
        {
            Text(ctx, VgArt.Accent, title);
        }
        ImGui.Dummy(new Vector2(0f, ctx.Px(2f)));
    }

    internal static void Text(OsAppContext ctx, Vector4 color, string text)
    {
        Wrapped(ctx, text, color, ImGui.GetContentRegionAvail().X);
    }

    internal static void Wrapped(OsAppContext ctx, string text, Vector4 color, float width)
    {
        var x = ImGui.GetCursorPosX();
        ImGui.PushTextWrapPos(x + width);
        ImGui.TextColored(color, UiText.T(ctx, text));
        ImGui.PopTextWrapPos();
    }

    /// <summary>Draws <paramref name="body"/> on a rounded card at the page padding. Not nestable: it splits the
    /// draw list into two channels to put the fill under content of unknown height.</summary>
    internal static void Card(OsAppContext ctx, float width, Action<float> body, Vector4? accent = null)
    {
        var dl = ImGui.GetWindowDrawList();
        var inner = ctx.Px(14f);
        ImGui.SetCursorPosX(ctx.Px(PadX));
        var tl = ImGui.GetCursorScreenPos();
        dl.ChannelsSplit(2);
        dl.ChannelsSetCurrent(1);
        ImGui.SetCursorScreenPos(tl + new Vector2(inner, inner));
        ImGui.BeginGroup();
        body(width - inner * 2f);
        ImGui.EndGroup();
        var bottom = ImGui.GetItemRectMax().Y + inner;
        dl.ChannelsSetCurrent(0);
        var br = new Vector2(tl.X + width, bottom);
        VgArt.Panel(ctx, tl, br - tl);
        if (accent is { } edge)
        {
            dl.AddRect(tl, br, ImGui.GetColorU32(edge), ctx.Px(8f), ImDrawFlags.RoundCornersAll, ctx.Px(1f));
        }
        dl.ChannelsMerge();
        ImGui.SetCursorScreenPos(new Vector2(tl.X - ctx.Px(PadX), bottom));
        ImGui.Dummy(new Vector2(0f, ctx.Px(8f)));
    }

    /// <summary>A small round icon button with a tooltip.</summary>
    internal static bool IconButton(OsAppContext ctx, string id, FontAwesomeIcon icon, string tooltip, Vector2 center,
                                    float size)
    {
        var dl = ImGui.GetWindowDrawList();
        ImGui.SetCursorScreenPos(center - new Vector2(size, size) * 0.5f);
        var clicked = ImGui.InvisibleButton(id, new Vector2(size, size));
        var hovered = ImGui.IsItemHovered();
        if (hovered)
        {
            HandOnHover();
            ImGui.SetTooltip(UiText.T(ctx, tooltip));
        }
        dl.AddCircleFilled(center, size * 0.5f, ImGui.GetColorU32(hovered ? VgArt.AccentHover : VgArt.InputFill), 24);
        dl.AddCircle(center, size * 0.5f, ImGui.GetColorU32(VgArt.MutedAccent), 24, ctx.Px(1f));
        IconDraw.AddCentered(dl, icon, size * 0.45f, center,
            ImGui.GetColorU32(hovered ? VgArt.OnGold : VgArt.Body));
        return clicked;
    }
}
