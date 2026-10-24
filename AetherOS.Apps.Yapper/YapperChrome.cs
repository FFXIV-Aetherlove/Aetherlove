using System;
using System.Collections.Generic;
using System.Numerics;
using AetherLove.UI;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace AetherOS.Apps.Yapper;

/// <summary>The v2 controls every Yapper screen shares: headers, underline tabs, accent buttons, icon buttons,
/// avatars and section titles. All sizes are design px through <c>Px</c>; all colours come from
/// <see cref="YapperTheme"/>.</summary>
internal static class YapperChrome
{
    public const float HeaderH = 58f;
    public const float TabsH = 45f;

    /// <summary>A screen header: back chevron, centred title, and a trailing menu button. Either action may be
    /// null, which leaves its slot empty. Draws at the cursor and advances past the header.</summary>
    public static void ScreenHeader(string id, string title, Action? onBack, Action? onMenu)
    {
        var tl = ImGui.GetCursorScreenPos();
        var w = ImGui.GetContentRegionAvail().X;
        var h = Px(HeaderH);
        var slot = Px(40f);
        var dl = ImGui.GetWindowDrawList();

        if (onBack is not null)
        {
            ImGui.SetCursorScreenPos(tl + new Vector2(Px(8f), (h - slot) * 0.5f));
            if (IconButton($"##{id}Back", FontAwesomeIcon.ChevronLeft, slot, Px(17f)))
            {
                onBack();
            }
        }
        if (onMenu is not null)
        {
            ImGui.SetCursorScreenPos(tl + new Vector2(w - Px(8f) - slot, (h - slot) * 0.5f));
            if (IconButton($"##{id}Menu", FontAwesomeIcon.EllipsisH, slot, Px(17f)))
            {
                onMenu();
            }
        }
        using (YapperFonts.Get(YapperText.Title)?.Push())
        {
            var text = TruncateToWidth(title, w - slot * 2f - Px(32f));
            var size = ImGui.CalcTextSize(text);
            dl.AddText(tl + new Vector2((w - size.X) * 0.5f, (h - size.Y) * 0.5f), YapperTheme.U32(YapperTheme.AuthorInk), text);
        }
        ImGui.SetCursorScreenPos(tl + new Vector2(0f, h));
        ImGui.Dummy(new Vector2(w, 0f));
    }

    /// <summary>Left-aligned underline tabs with a faint rule below. Returns the selected index, changed on click.</summary>
    public static int Tabs(string id, IReadOnlyList<string> labels, int selected, float insetX = 17f)
    {
        var tl = ImGui.GetCursorScreenPos();
        var w = ImGui.GetContentRegionAvail().X;
        var h = Px(TabsH);
        var dl = ImGui.GetWindowDrawList();
        var x = tl.X + Px(insetX);
        using (YapperFonts.Get(YapperText.Control)?.Push())
        {
            for (var i = 0; i < labels.Count; i++)
            {
                var size = ImGui.CalcTextSize(labels[i]);
                var hit = new Vector2(size.X + Px(12f), h);
                ImGui.SetCursorScreenPos(new Vector2(x - Px(6f), tl.Y));
                if (ImGui.InvisibleButton($"##{id}Tab{i}", hit))
                {
                    selected = i;
                }
                HandOnHover();
                var active = i == selected;
                var color = active ? YapperTheme.AuthorInk : ImGui.IsItemHovered() ? YapperTheme.Ink : YapperTheme.MutedInk;
                dl.AddText(new Vector2(x, tl.Y + (h - size.Y) * 0.5f - Px(1f)), YapperTheme.U32(color), labels[i]);
                if (active)
                {
                    dl.AddRectFilled(new Vector2(x, tl.Y + h - Px(3f)), new Vector2(x + size.X, tl.Y + h),
                        YapperTheme.U32(YapperTheme.Accent), Px(2f));
                }
                x += size.X + Px(22f);
            }
        }
        dl.AddLine(new Vector2(tl.X, tl.Y + h), new Vector2(tl.X + w, tl.Y + h), YapperTheme.U32(YapperTheme.Separator));
        ImGui.SetCursorScreenPos(tl + new Vector2(0f, h + Px(1f)));
        ImGui.Dummy(new Vector2(w, 0f));
        return selected;
    }

    /// <summary>A filled accent button with dark text. A disabled one is dimmed and ignores clicks.</summary>
    public static bool PrimaryButton(string id, string label, Vector2 size, bool enabled = true, float rounding = -1f)
    {
        var tl = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(id, size) && enabled;
        if (enabled)
        {
            HandOnHover();
        }
        var hovered = enabled && ImGui.IsItemHovered();
        var fill = !enabled ? YapperTheme.Wash : hovered ? Vector4.Lerp(YapperTheme.Accent, Vector4.One, 0.12f) : YapperTheme.Accent;
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(tl, tl + size, YapperTheme.U32(fill), rounding < 0f ? size.Y * 0.5f : rounding);
        using (YapperFonts.Get(YapperText.Control)?.Push())
        {
            var text = TruncateToWidth(label, size.X - Px(16f));
            var ts = ImGui.CalcTextSize(text);
            dl.AddText(tl + (size - ts) * 0.5f, YapperTheme.U32(enabled ? YapperTheme.OnAccent : YapperTheme.MutedInk), text);
        }
        return clicked;
    }

    /// <summary>A quiet button on a soft accent wash, for secondary actions beside a primary one.</summary>
    public static bool SoftButton(string id, string label, Vector2 size, bool enabled = true, FontAwesomeIcon icon = 0)
    {
        var tl = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(id, size) && enabled;
        if (enabled)
        {
            HandOnHover();
        }
        var dl = ImGui.GetWindowDrawList();
        var fill = enabled && ImGui.IsItemHovered() ? Vector4.Lerp(YapperTheme.Wash, Vector4.One, 0.06f) : YapperTheme.Wash;
        dl.AddRectFilled(tl, tl + size, YapperTheme.U32(fill), size.Y * 0.5f);
        dl.AddRect(tl, tl + size, YapperTheme.U32(YapperTheme.CardLine), size.Y * 0.5f);
        var ink = YapperTheme.U32(enabled ? YapperTheme.Ink : YapperTheme.FaintInk);
        if (label.Length == 0 && icon != 0)
        {
            IconDraw.AddCentered(dl, icon, Px(15f), tl + size * 0.5f, ink);
            return clicked;
        }
        using (YapperFonts.Get(YapperText.Control)?.Push())
        {
            var iconW = icon != 0 ? Px(22f) : 0f;
            var text = TruncateToWidth(label, size.X - Px(16f) - iconW);
            var ts = ImGui.CalcTextSize(text);
            var start = tl.X + (size.X - ts.X - iconW) * 0.5f;
            if (icon != 0)
            {
                IconDraw.AddCentered(dl, icon, Px(14f), new Vector2(start + Px(8f), tl.Y + size.Y * 0.5f), ink);
            }
            dl.AddText(new Vector2(start + iconW, tl.Y + (size.Y - ts.Y) * 0.5f), ink, text);
        }
        return clicked;
    }

    /// <summary>Accent-coloured text that acts as a button.</summary>
    public static bool TextButton(string id, string label, YapperText role = YapperText.Control, Vector4? color = null)
    {
        using (YapperFonts.Get(role)?.Push())
        {
            var tl = ImGui.GetCursorScreenPos();
            var size = ImGui.CalcTextSize(label);
            var clicked = ImGui.InvisibleButton(id, size + Px(0f, 4f));
            HandOnHover();
            var ink = color ?? YapperTheme.Accent;
            if (ImGui.IsItemHovered())
            {
                ink = Vector4.Lerp(ink, Vector4.One, 0.25f);
            }
            ImGui.GetWindowDrawList().AddText(tl + new Vector2(0f, Px(2f)), YapperTheme.U32(ink), label);
            return clicked;
        }
    }

    /// <summary>A round icon button that shows a soft circle on hover.</summary>
    public static bool IconButton(string id, FontAwesomeIcon icon, float size, float iconPx, Vector4? color = null)
    {
        var tl = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(id, new Vector2(size, size));
        HandOnHover();
        var dl = ImGui.GetWindowDrawList();
        var center = tl + new Vector2(size, size) * 0.5f;
        if (ImGui.IsItemHovered())
        {
            dl.AddCircleFilled(center, size * 0.5f, YapperTheme.U32(YapperTheme.Hover));
        }
        IconDraw.AddCentered(dl, icon, iconPx, center, YapperTheme.U32(color ?? YapperTheme.Ink));
        return clicked;
    }

    /// <summary>A round avatar: the picture when it has loaded, else an accent disc with the initial, then the
    /// equipped ring.</summary>
    public static void Avatar(ImDrawListPtr dl, YapperMediaCache cache, Guid profileId, byte[]? bytes, string? name,
        string? frameRef, Vector2 center, float radius)
    {
        var tex = bytes is { Length: > 0 } ? cache.GetAvatar(profileId, bytes) : null;
        if (tex?.GetWrapOrDefault() is { } wrap)
        {
            dl.AddImageRounded(wrap.Handle, center - new Vector2(radius, radius), center + new Vector2(radius, radius),
                Vector2.Zero, Vector2.One, 0xFFFFFFFFu, radius);
        }
        else
        {
            dl.AddCircleFilled(center, radius, YapperTheme.U32(YapperTheme.Wash));
            var initial = (name is { Length: > 0 } ? name[..1] : "?").ToUpperInvariant();
            var sz = ImGui.CalcTextSize(initial);
            dl.AddText(center - sz * 0.5f, YapperTheme.U32(YapperTheme.Accent), initial);
        }
        AvatarRings.Draw(dl, center, radius, frameRef);
    }

    /// <summary>One row of a sheet menu: icon, label and an optional chevron, with a soft wash when active or
    /// hovered. Long labels are cut to fit so they never run under the icon or the chevron.</summary>
    public static bool SheetRow(string id, FontAwesomeIcon icon, string label, float width, bool active = false,
        bool danger = false, bool chevron = true, Vector4? iconColor = null)
    {
        var tl = ImGui.GetCursorScreenPos();
        var h = Px(44f);
        var clicked = ImGui.InvisibleButton(id, new Vector2(width, h));
        HandOnHover();
        var dl = ImGui.GetWindowDrawList();
        if (active || ImGui.IsItemHovered())
        {
            dl.AddRectFilled(tl, tl + new Vector2(width, h), YapperTheme.U32(active ? YapperTheme.Wash : YapperTheme.Hover), Px(12f));
        }
        var ink = danger ? AetherLove.UI.UiColors.Danger : YapperTheme.Ink;
        IconDraw.AddCentered(dl, icon, Px(16f), tl + new Vector2(Px(20f), h * 0.5f),
            YapperTheme.U32(iconColor ?? (danger ? ink : active ? YapperTheme.Accent : YapperTheme.Ink)));
        var labelX = Px(44f);
        var chevronW = chevron ? Px(28f) : Px(8f);
        using (YapperFonts.Get(YapperText.Control)?.Push())
        {
            var text = TruncateToWidth(label, width - labelX - chevronW);
            dl.AddText(tl + new Vector2(labelX, (h - ImGui.GetTextLineHeight()) * 0.5f),
                YapperTheme.U32(active ? YapperTheme.AuthorInk : ink), text);
        }
        if (chevron)
        {
            IconDraw.AddCentered(dl, FontAwesomeIcon.ChevronRight, Px(11f), tl + new Vector2(width - Px(16f), h * 0.5f),
                YapperTheme.U32(YapperTheme.MutedInk));
        }
        ImGui.SetCursorScreenPos(tl + new Vector2(0f, h + Px(2f)));
        ImGui.Dummy(new Vector2(width, 0f));
        return clicked;
    }

    /// <summary>A section heading in 18px with an optional quieter trailing note (a count, a result total).</summary>
    public static void SectionTitle(string title, string? note = null, float insetX = 16f)
    {
        var tl = ImGui.GetCursorScreenPos();
        var w = ImGui.GetContentRegionAvail().X;
        var dl = ImGui.GetWindowDrawList();
        float h;
        float titleW;
        using (YapperFonts.Get(YapperText.Section)?.Push())
        {
            h = ImGui.GetTextLineHeight();
            titleW = ImGui.CalcTextSize(title).X;
            dl.AddText(tl + new Vector2(Px(insetX), 0f), YapperTheme.U32(YapperTheme.AuthorInk), title);
        }
        if (note is { Length: > 0 })
        {
            using (YapperFonts.Get(YapperText.Meta)?.Push())
            {
                var ns = ImGui.CalcTextSize(note);
                dl.AddText(new Vector2(tl.X + Px(insetX) + titleW + Px(8f), tl.Y + (h - ns.Y) * 0.5f + Px(1f)),
                    YapperTheme.U32(YapperTheme.MutedInk), note);
            }
        }
        ImGui.SetCursorScreenPos(tl + new Vector2(0f, h));
        ImGui.Dummy(new Vector2(w, 0f));
    }

    /// <summary>Muted centred copy for empty, loading and error states.</summary>
    public static void CenteredNote(string text, float topShare = 0.3f)
    {
        var w = ImGui.GetContentRegionAvail().X;
        var left = ImGui.GetCursorPosX();
        ImGui.Dummy(new Vector2(0f, ImGui.GetWindowSize().Y * topShare));
        using (YapperFonts.Get(YapperText.Support)?.Push())
        {
            var pad = Px(24f);
            var size = ImGui.CalcTextSize(text, false, w - pad * 2f);
            ImGui.SetCursorPosX(left + MathF.Max(pad, (w - size.X) * 0.5f));
            ImGui.PushTextWrapPos(left + w - pad);
            ImGui.TextColored(YapperTheme.MutedInk, text);
            ImGui.PopTextWrapPos();
        }
    }
}
