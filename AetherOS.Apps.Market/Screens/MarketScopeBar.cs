using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AetherLove;
using AetherLove.Services;
using AetherLove.Services.Localization;
using AetherLove.Services.Market;
using AetherLove.UI;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace AetherOS.Apps.Market;

/// <summary>The World / data centre / All switch, shared by the item page and the lists through
/// <see cref="MarketViewPrefs"/>, so a pick made on one stays on the other. Tapping a pill picks that tier; tapping it
/// again opens its menu: the worlds of the chosen data centre, the data centres "All" includes (any left out are
/// greyed), or the data centres "All" includes with a green tick or red cross each.</summary>
internal static class MarketScopeBar
{
    /// <summary>Draws the switch at the cursor, <paramref name="width"/> wide. Returns true on the frame the view
    /// changes; the caller saves <paramref name="prefs"/> and refetches.</summary>
    internal static bool Draw(string id, float width, (MarketScope World, MarketScope DataCenter, MarketScope Region) scopes,
                              MarketViewPrefs prefs)
    {
        var t = ThemeService.Current;
        var dl = ImGui.GetWindowDrawList();
        var barH = Px(28f);
        var barTl = ImGui.GetCursorScreenPos();
        dl.AddRectFilled(barTl, barTl + new Vector2(width, barH), ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.06f)), barH * 0.5f);

        var view = prefs.Resolve(scopes);
        string[] labels = [view.World, view.DataCenter, Loc.T("os.market_scope_all")];
        string[] tips = ["os.market_pick_world", "os.market_pick_dc", "os.market_pick_region_dcs"];
        var segW = width / 3f;
        var changed = false;
        var menuIds = new[] { $"##{id}WorldMenu", $"##{id}DcMenu", $"##{id}AllMenu" };
        for (var i = 0; i < 3; i++)
        {
            ImGui.SetCursorScreenPos(new Vector2(barTl.X + segW * i, barTl.Y));
            var clicked = ImGui.InvisibleButton($"##{id}{i}", new Vector2(segW, barH));
            var hovered = ImGui.IsItemHovered();
            HandOnHover();
            var selected = (int)prefs.Kind == i;
            if (hovered && selected)
            {
                ImGui.SetTooltip(Loc.T(tips[i]));
            }
            var segTl = ImGui.GetItemRectMin();
            var segBr = ImGui.GetItemRectMax();
            if (selected)
            {
                dl.AddRectFilled(segTl + new Vector2(Px(2f), Px(2f)), segBr - new Vector2(Px(2f), Px(2f)),
                    ImGui.GetColorU32(t.Accent with { W = 0.55f }), (barH - Px(4f)) * 0.5f);
            }
            FontAwesomeIcon? glyph = !selected ? null
                : i == 2 && view.Filtered ? FontAwesomeIcon.Filter
                : FontAwesomeIcon.ChevronDown;
            var glyphW = glyph is null ? 0f : Px(14f);
            var label = TruncateToWidth(labels[i], segW - Px(10f) - glyphW);
            var labelSz = ImGui.CalcTextSize(label);
            var labelTl = segTl + new Vector2((segW - labelSz.X - glyphW) * 0.5f, (barH - labelSz.Y) * 0.5f);
            var ink = ImGui.GetColorU32(selected ? new Vector4(1f, 1f, 1f, 0.98f) : UiColors.Hint);
            dl.AddText(labelTl, ink, label);
            if (glyph is { } g)
            {
                IconDraw.AddCentered(dl, g, Px(8f), new Vector2(labelTl.X + labelSz.X + Px(8f), segTl.Y + barH * 0.5f), ink);
            }

            if (!clicked)
            {
                continue;
            }
            if (!selected)
            {
                prefs.Kind = (MarketScopeKind)i;
                changed = true;
            }
            else
            {
                ImGui.OpenPopup(menuIds[i]);
            }
        }
        ImGui.SetCursorScreenPos(barTl + new Vector2(0f, barH + Px(2f)));

        // Each menu hangs under its own pill and inside the bar's width, so it never pokes past the phone's edge.
        var below = barTl.Y + barH + Px(4f);
        changed |= DrawWorldMenu(menuIds[0], scopes, prefs, view, new Vector2(barTl.X, below), Vector2.Zero);
        changed |= DrawDcMenu(menuIds[1], scopes, prefs, view, new Vector2(barTl.X + segW * 1.5f, below), new Vector2(0.5f, 0f));
        changed |= DrawAllMenu(menuIds[2], scopes, prefs, new Vector2(barTl.X + width, below), new Vector2(1f, 0f));
        ImGui.NewLine();
        return changed;
    }

    /// <summary>The worlds of the data centre the middle pill shows; the one shown is ticked.</summary>
    private static bool DrawWorldMenu(string id, (MarketScope World, MarketScope DataCenter, MarketScope Region) scopes,
                                      MarketViewPrefs prefs, MarketView view, Vector2 anchor, Vector2 pivot)
    {
        if (!BeginMenu(id, anchor, pivot))
        {
            return false;
        }
        var changed = false;
        var worlds = MarketDataCenters.Worlds(view.DataCenter, scopes.DataCenter.ApiName, scopes.World.ApiName);
        var w = AppHeader.MenuWidth([.. worlds, view.DataCenter]);
        var rowH = AppHeader.MenuRowHeight();
        Heading(view.DataCenter);
        foreach (var world in worlds)
        {
            var ticked = string.Equals(world, view.World, StringComparison.OrdinalIgnoreCase);
            if (PickRow(world, ticked, w, rowH) && !ticked)
            {
                prefs.World = world;
                changed = true;
                ImGui.CloseCurrentPopup();
            }
        }
        EndMenu();
        return changed;
    }

    /// <summary>The data centres the player can travel to, grouped by region; the one shown is ticked, and any "All"
    /// leaves out are greyed and cannot be picked.</summary>
    private static bool DrawDcMenu(string id, (MarketScope World, MarketScope DataCenter, MarketScope Region) scopes,
                                   MarketViewPrefs prefs, MarketView view, Vector2 anchor, Vector2 pivot)
    {
        if (!BeginMenu(id, anchor, pivot))
        {
            return false;
        }
        var changed = false;
        var groups = MarketDataCenters.All(scopes.DataCenter.ApiName);
        var included = prefs.Included(scopes.DataCenter.ApiName);
        var w = AppHeader.MenuWidth([.. groups.SelectMany(g => g.Dcs).Concat(groups.Select(g => g.Region))]);
        var rowH = AppHeader.MenuRowHeight();
        foreach (var group in groups)
        {
            Heading(group.Region);
            foreach (var dc in group.Dcs)
            {
                if (!included.Contains(dc, StringComparer.OrdinalIgnoreCase))
                {
                    GreyedRow(dc, w, rowH);
                    continue;
                }
                var ticked = string.Equals(dc, view.DataCenter, StringComparison.OrdinalIgnoreCase);
                if (PickRow(dc, ticked, w, rowH) && !ticked)
                {
                    prefs.DataCenter = string.Equals(dc, scopes.DataCenter.ApiName, StringComparison.OrdinalIgnoreCase) ? null : dc;
                    prefs.World = null;
                    changed = true;
                    ImGui.CloseCurrentPopup();
                }
            }
        }
        EndMenu();
        return changed;
    }

    /// <summary>Every data centre, grouped by region with the player's reachable regions first, each with a green
    /// tick (included) or red cross (left out). By default only the reachable ones are ticked. The last included one
    /// cannot be left out.</summary>
    private static bool DrawAllMenu(string id, (MarketScope World, MarketScope DataCenter, MarketScope Region) scopes,
                                    MarketViewPrefs prefs, Vector2 anchor, Vector2 pivot)
    {
        if (!BeginMenu(id, anchor, pivot))
        {
            return false;
        }
        var changed = false;
        var ownDc = scopes.DataCenter.ApiName;
        var groups = MarketDataCenters.All(ownDc);
        var all = groups.SelectMany(g => g.Dcs).ToArray();
        var showAll = Loc.T("os.market_region_all");
        var reachableOnly = Loc.T("os.market_region_reachable");
        var include = Loc.T("os.market_region_include");
        var w = AppHeader.MenuWidth([.. all, showAll, reachableOnly, include, .. groups.Select(g => g.Region)]);
        var rowH = AppHeader.MenuRowHeight();
        Heading(include);
        var includedCount = all.Count(dc => prefs.Includes(dc, ownDc));
        foreach (var group in groups)
        {
            Heading(group.Region);
            foreach (var dc in group.Dcs)
            {
                var ticked = prefs.Includes(dc, ownDc);
                if (AppHeader.MenuRow(ticked ? FontAwesomeIcon.CheckCircle : FontAwesomeIcon.TimesCircle, dc, w, rowH,
                        ImGui.GetColorU32(ticked ? UiColors.Success : UiColors.Danger))
                    && !(ticked && includedCount == 1))
                {
                    prefs.SetIncluded(dc, ownDc, !ticked);
                    changed = true;
                }
            }
        }
        var isDefault = prefs.Skipped.Count == 0 && prefs.Added.Count == 0;
        if (includedCount < all.Length || !isDefault)
        {
            ImGui.Separator();
        }
        if (includedCount < all.Length && AppHeader.MenuRow(FontAwesomeIcon.Globe, showAll, w, rowH))
        {
            foreach (var dc in all)
            {
                prefs.SetIncluded(dc, ownDc, true);
            }
            changed = true;
            ImGui.CloseCurrentPopup();
        }
        if (!isDefault && AppHeader.MenuRow(FontAwesomeIcon.Undo, reachableOnly, w, rowH))
        {
            prefs.ResetIncluded();
            changed = true;
            ImGui.CloseCurrentPopup();
        }
        EndMenu();
        return changed;
    }

    /// <summary>A row of a pick-one menu: the picked one carries a green tick, the rest a quiet dot.</summary>
    private static bool PickRow(string label, bool ticked, float w, float rowH) =>
        AppHeader.MenuRow(ticked ? FontAwesomeIcon.CheckCircle : FontAwesomeIcon.Circle, label, w, rowH,
            ImGui.GetColorU32(ticked ? UiColors.Success : UiColors.Hint));

    /// <summary>A data centre that cannot be picked here: drawn faint, with no icon and no hover.</summary>
    private static void GreyedRow(string label, float w, float rowH)
    {
        var tl = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(w, rowH));
        var iconGutter = IconDraw.Measure(FontAwesomeIcon.Circle, ImGui.GetFontSize() * 0.9f).X;
        ImGui.GetWindowDrawList().AddText(
            new Vector2(tl.X + Px(10f) + iconGutter + Px(10f), tl.Y + (rowH - ImGui.GetTextLineHeight()) * 0.5f),
            ImGui.GetColorU32(UiColors.Hint with { W = 0.35f }), label);
    }

    private static void Heading(string text)
    {
        ImGui.Dummy(new Vector2(0f, Px(2f)));
        ImGui.SetCursorPosX(Px(10f));
        ImGui.TextColored(UiColors.Hint, text);
    }

    /// <summary>Opens a styled menu at <paramref name="anchor"/>, no taller than most of the phone so a long world
    /// list scrolls. A closed popup clears the position again, so setting it every frame is harmless.</summary>
    private static bool BeginMenu(string id, Vector2 anchor, Vector2 pivot)
    {
        ImGui.SetNextWindowPos(anchor, ImGuiCond.Always, pivot);
        ImGui.SetNextWindowSizeConstraints(Vector2.Zero, new Vector2(float.MaxValue, Px(560f)));
        ImGui.PushStyleColor(ImGuiCol.PopupBg, new Vector4(0.13f, 0.12f, 0.15f, 1f));
        ImGui.PushStyleColor(ImGuiCol.Border, ThemeService.Current.Accent with { W = 0.5f });
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, Px(10f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(Px(4f), Px(4f)));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(0f, Px(2f)));
        var open = ImGui.BeginPopup(id);
        if (!open)
        {
            ImGui.PopStyleVar(3);
            ImGui.PopStyleColor(2);
        }
        return open;
    }

    private static void EndMenu()
    {
        ImGui.EndPopup();
        ImGui.PopStyleVar(3);
        ImGui.PopStyleColor(2);
    }
}
