using System;
using System.Numerics;
using AetherLove.Services.Localization;
using AetherLove.UI;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace AetherOS.Apps.Yapper;

/// <summary>The "Make it yours" controls: the accent presets, a custom colour, and the background tint slider.
/// Shared by the appearance sheet, the onboarding step and the settings page, so all three look and behave the
/// same. Every change applies at once; there is no separate save.</summary>
internal sealed class YapperAppearanceUi
{
    private bool _customOpen;
    private Vector3 _customRgb = new(0.71f, 0.60f, 0.85f);

    /// <summary>The display name of a look: the preset's name, or "Custom".</summary>
    public static string NameOf(YapperAppearance look)
    {
        foreach (var preset in YapperTheme.Presets)
        {
            if (string.Equals(preset.Hex, look.Accent, StringComparison.OrdinalIgnoreCase))
            {
                return Loc.T(preset.NameKey);
            }
        }
        return Loc.T("os.yapper_accent_custom");
    }

    /// <summary>Draws the controls at <paramref name="width"/> and returns the look after any change.</summary>
    public YapperAppearance Draw(string id, float width, YapperAppearance look, OsTheme phone, bool withSummary = true)
    {
        if (withSummary)
        {
            DrawSummary(look, width);
        }
        look = DrawSwatches(id, width, look, phone);
        look = DrawCustom(id, width, look);
        Divider(width);
        look = DrawTint(id, width, look);
        return look;
    }

    private static void DrawSummary(YapperAppearance look, float width)
    {
        var dl = ImGui.GetWindowDrawList();
        var tl = ImGui.GetCursorScreenPos();
        var orb = Px(44f);
        OsDrawShared.RoundedGradient(dl, tl, tl + new Vector2(orb, orb), Px(12f), YapperTheme.Accent, YapperTheme.Wash);
        dl.AddRect(tl, tl + new Vector2(orb, orb), YapperTheme.U32(YapperTheme.CardLine), Px(12f), ImDrawFlags.None, Px(2f));
        var textX = tl.X + orb + Px(12f);
        var textW = width - orb - Px(12f);
        float nameH;
        using (YapperFonts.Get(YapperText.Section)?.Push())
        {
            nameH = ImGui.GetTextLineHeight();
            dl.AddText(new Vector2(textX, tl.Y), YapperTheme.U32(YapperTheme.AuthorInk), TruncateToWidth(NameOf(look), textW));
        }
        using (YapperFonts.Get(YapperText.Support)?.Push())
        {
            dl.AddText(new Vector2(textX, tl.Y + nameH + Px(2f)), YapperTheme.U32(YapperTheme.MutedInk),
                TruncateToWidth(Loc.T("os.yapper_appearance_tagline"), textW));
        }
        ImGui.Dummy(new Vector2(width, orb + Px(14f)));
    }

    private YapperAppearance DrawSwatches(string id, float width, YapperAppearance look, OsTheme phone)
    {
        var gap = Px(9f);
        var cellW = (width - gap) * 0.5f;
        var cellH = Px(40f);
        var origin = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();
        var presets = YapperTheme.Presets;
        using (YapperFonts.Get(YapperText.Control)?.Push())
        {
            for (var i = 0; i < presets.Length; i++)
            {
                var preset = presets[i];
                var tl = origin + new Vector2((i % 2) * (cellW + gap), (i / 2) * (cellH + gap));
                ImGui.SetCursorScreenPos(tl);
                if (ImGui.InvisibleButton($"##{id}Swatch{i}", new Vector2(cellW, cellH)))
                {
                    look = look with { Accent = preset.Hex };
                    _customOpen = false;
                }
                HandOnHover();
                var selected = string.Equals(preset.Hex, look.Accent, StringComparison.OrdinalIgnoreCase);
                var hovered = ImGui.IsItemHovered();
                var br = tl + new Vector2(cellW, cellH);
                dl.AddRectFilled(tl, br, YapperTheme.U32(selected ? YapperTheme.Wash : hovered ? YapperTheme.Hover : YapperTheme.CardFill), Px(12f));
                dl.AddRect(tl, br, YapperTheme.U32(selected ? YapperTheme.Accent : YapperTheme.CardLine), Px(12f),
                    ImDrawFlags.None, selected ? Px(1.5f) : Px(1f));
                var dot = new Vector2(tl.X + Px(22f), tl.Y + cellH * 0.5f);
                dl.AddCircleFilled(dot, Px(9f), YapperTheme.U32(YapperTheme.SwatchColor(preset, phone)));
                if (preset.Hex is null)
                {
                    IconDraw.AddCentered(dl, FontAwesomeIcon.MobileAlt, Px(9f), dot, YapperTheme.U32(YapperTheme.OnAccent));
                }
                else if (selected)
                {
                    dl.AddCircleFilled(dot, Px(3.5f), YapperTheme.U32(YapperTheme.OnAccent));
                }
                if (selected && preset.Hex is null)
                {
                    dl.AddCircle(dot, Px(11f), YapperTheme.U32(YapperTheme.Ink), 0, Px(1.5f));
                }
                var label = TruncateToWidth(Loc.T(preset.NameKey), cellW - Px(44f));
                var ls = ImGui.CalcTextSize(label);
                dl.AddText(new Vector2(tl.X + Px(38f), tl.Y + (cellH - ls.Y) * 0.5f),
                    YapperTheme.U32(selected ? YapperTheme.AuthorInk : YapperTheme.Ink), label);
            }
        }
        var rows = (presets.Length + 1) / 2;
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2(width, rows * cellH + (rows - 1) * gap + Px(12f)));
        return look;
    }

    private YapperAppearance DrawCustom(string id, float width, YapperAppearance look)
    {
        var dl = ImGui.GetWindowDrawList();
        var tl = ImGui.GetCursorScreenPos();
        var rowH = Px(40f);
        var isCustom = look.Accent is { } hex && Array.TrueForAll(YapperTheme.Presets,
            p => !string.Equals(p.Hex, hex, StringComparison.OrdinalIgnoreCase));
        if (ImGui.InvisibleButton($"##{id}CustomRow", new Vector2(width, rowH)))
        {
            _customOpen = !_customOpen;
            if (_customOpen && look.Accent is { } current && YapperTheme.TryParseHex(current, out var rgb))
            {
                _customRgb = rgb / 255f;
            }
        }
        HandOnHover();
        using (YapperFonts.Get(YapperText.Control)?.Push())
        {
            var label = Loc.T("os.yapper_accent_custom_row");
            dl.AddText(new Vector2(tl.X, tl.Y + (rowH - ImGui.GetTextLineHeight()) * 0.5f),
                YapperTheme.U32(isCustom ? YapperTheme.AuthorInk : YapperTheme.Ink), label);
        }
        var chipSize = new Vector2(Px(38f), Px(26f));
        var chipTl = new Vector2(tl.X + width - chipSize.X, tl.Y + (rowH - chipSize.Y) * 0.5f);
        dl.AddRectFilled(chipTl, chipTl + chipSize, YapperTheme.U32(YapperTheme.Wash), Px(8f));
        dl.AddRectFilled(chipTl + Px(4f, 4f), chipTl + chipSize - Px(4f, 4f),
            YapperTheme.U32(new Vector4(_customRgb, 1f)), Px(5f));
        dl.AddRect(chipTl, chipTl + chipSize, YapperTheme.U32(isCustom ? YapperTheme.Accent : YapperTheme.CardLine), Px(8f),
            ImDrawFlags.None, isCustom ? Px(1.5f) : Px(1f));
        ImGui.SetCursorScreenPos(tl + new Vector2(0f, rowH));

        if (_customOpen)
        {
            ImGui.Dummy(new Vector2(0f, Px(6f)));
            ImGui.SetNextItemWidth(MathF.Min(width, Px(260f)));
            var rgbUnit = _customRgb;
            ImGui.PushStyleColor(ImGuiCol.FrameBg, YapperTheme.Wash);
            ImGui.PushStyleColor(ImGuiCol.Text, YapperTheme.Ink);
            var changed = ImGui.ColorPicker3($"##{id}Picker", ref rgbUnit,
                ImGuiColorEditFlags.NoSidePreview | ImGuiColorEditFlags.NoSmallPreview | ImGuiColorEditFlags.NoAlpha
                | ImGuiColorEditFlags.PickerHueBar | ImGuiColorEditFlags.DisplayHex | ImGuiColorEditFlags.InputRgb);
            ImGui.PopStyleColor(2);
            if (changed)
            {
                _customRgb = rgbUnit;
                look = look with { Accent = YapperTheme.ToHex(rgbUnit) };
            }
            ImGui.Dummy(new Vector2(0f, Px(6f)));
        }
        return look;
    }

    private static YapperAppearance DrawTint(string id, float width, YapperAppearance look)
    {
        var dl = ImGui.GetWindowDrawList();
        var tl = ImGui.GetCursorScreenPos();
        float lineH;
        using (YapperFonts.Get(YapperText.Control)?.Push())
        {
            lineH = ImGui.GetTextLineHeight();
            dl.AddText(tl, YapperTheme.U32(YapperTheme.Ink), Loc.T("os.yapper_tint_title"));
            var value = $"{look.Tint}%";
            dl.AddText(new Vector2(tl.X + width - ImGui.CalcTextSize(value).X, tl.Y), YapperTheme.U32(YapperTheme.MutedInk), value);
        }
        var trackY = tl.Y + lineH + Px(22f);
        var hitTl = new Vector2(tl.X, trackY - Px(14f));
        var hitSize = new Vector2(width, Px(28f));
        ImGui.SetCursorScreenPos(hitTl);
        ImGui.InvisibleButton($"##{id}Tint", hitSize);
        HandOnHover();
        var knobR = Px(9f);
        var left = tl.X + knobR;
        var right = tl.X + width - knobR;
        if (ImGui.IsItemActive())
        {
            var t = Math.Clamp((ImGui.GetMousePos().X - left) / MathF.Max(1f, right - left), 0f, 1f);
            look = look with { Tint = (int)MathF.Round(t * YapperAppearance.MaxTint) };
        }
        var frac = look.Tint / (float)YapperAppearance.MaxTint;
        var knobX = left + (right - left) * frac;
        dl.AddRectFilled(new Vector2(left, trackY - Px(3f)), new Vector2(right, trackY + Px(3f)),
            YapperTheme.U32(YapperTheme.Wash), Px(3f));
        dl.AddRectFilled(new Vector2(left, trackY - Px(3f)), new Vector2(knobX, trackY + Px(3f)),
            YapperTheme.U32(YapperTheme.Accent), Px(3f));
        dl.AddCircleFilled(new Vector2(knobX, trackY), knobR, YapperTheme.U32(YapperTheme.Accent));
        dl.AddCircle(new Vector2(knobX, trackY), knobR, YapperTheme.U32(YapperTheme.GradientTop), 0, Px(2f));

        using (YapperFonts.Get(YapperText.Meta)?.Push())
        {
            var labelsY = trackY + Px(14f);
            var neutral = Loc.T("os.yapper_tint_neutral");
            var more = Loc.T("os.yapper_tint_more");
            dl.AddText(new Vector2(tl.X, labelsY), YapperTheme.U32(YapperTheme.MutedInk), TruncateToWidth(neutral, width * 0.48f));
            var moreText = TruncateToWidth(more, width * 0.48f);
            dl.AddText(new Vector2(tl.X + width - ImGui.CalcTextSize(moreText).X, labelsY), YapperTheme.U32(YapperTheme.MutedInk), moreText);
            ImGui.SetCursorScreenPos(new Vector2(tl.X, labelsY + ImGui.GetTextLineHeight() + Px(12f)));
        }
        ImGui.Dummy(new Vector2(width, 0f));
        return look;
    }

    private static void Divider(float width)
    {
        var tl = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddLine(tl + new Vector2(0f, Px(6f)), tl + new Vector2(width, Px(6f)),
            YapperTheme.U32(YapperTheme.Separator));
        ImGui.Dummy(new Vector2(width, Px(16f)));
    }
}
