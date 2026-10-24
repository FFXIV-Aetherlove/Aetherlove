using System;
using System.Numerics;
using AetherLove.Services.Localization;
using AetherLove.Shared.Assets;
using AetherLove.UI;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace AetherOS.Apps.Aetherling.Screens.Games.LumiLink;

/// <summary>Lumi-Link's own settings page, opened from its title: which tile set the board deals. One row
/// per choice, Random first, each theme row dealing its six pieces so the pick is made by eye. Drawn in
/// the guide's dress and in its own layer, so it sits over the title the way the guide does.</summary>
internal sealed class LumiLinkTilesPanel
{
    public bool Active { get; private set; }

    private double _shown;

    public void Show()
    {
        Active = true;
        _shown = ImGui.GetTime();
    }

    /// <summary>Returns true on the frame <paramref name="tiles"/> changed.</summary>
    public bool Draw(OsAppContext ctx, Vector2 origin, Vector2 size, string assetRoot, ref int tiles)
    {
        if (!Active)
        {
            return false;
        }
        ImGui.SetCursorScreenPos(origin);
        using var layer = ImRaii.Child("##lumiLinkTiles", size, false,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoBackground);
        if (!layer)
        {
            return false;
        }
        var dl = ImGui.GetWindowDrawList();
        var now = ImGui.GetTime();
        var fade = ctx.ReduceMotion ? 1f : Look.EaseOut((float)(now - _shown) / 0.45f);

        Look.Backdrop(dl, ctx.Theme, origin, size);
        Look.Halo(dl, origin + new Vector2(size.X * 0.5f, size.Y * 0.38f), size.X * 0.7f, Look.Crystal, 0.08f * fade);
        DrawBack(dl, origin);

        var centreX = origin.X + (size.X * 0.5f);
        var titleY = origin.Y + Px(48f);
        Look.Centred(dl, Loc.T("os.aetherling_lumilink_tiles_section"), centreX, titleY,
            Look.U32(Look.CrystalPale, 0.95f * fade), 1.35f);
        var bodyY = titleY + (ImGui.GetTextLineHeight() * 1.35f) + Px(10f);
        var bodyW = size.X - Px(56f);
        var rows = Look.CentredWrapped(dl, Loc.T("os.aetherling_lumilink_tiles_body"), centreX, bodyY, bodyW,
            Look.U32(Look.Body, 0.85f * fade), 0.9f);
        var y = bodyY + (rows * Look.LineStep(0.9f)) + Px(14f);

        var artReady = ctx.Capabilities.Assets.IsReady(AssetPacks.AetherlingGames);
        var changed = false;
        if (Row(ctx, dl, origin, size, y, LumiLinkPieces.RandomTiles, tiles, assetRoot, artReady, fade))
        {
            tiles = LumiLinkPieces.RandomTiles;
            changed = true;
        }
        y += Px(48f);
        for (var theme = 0; theme < LumiLinkPieces.Themes; theme++)
        {
            if (Row(ctx, dl, origin, size, y, theme, tiles, assetRoot, artReady, fade))
            {
                tiles = theme;
                changed = true;
            }
            y += Px(48f);
        }

        DrawDone(dl, origin, size, fade);
        return changed;
    }

    private void DrawBack(ImDrawListPtr dl, Vector2 origin)
    {
        var side = Px(30f);
        var tl = origin + new Vector2(Px(10f), Px(8f));
        ImGui.SetCursorScreenPos(tl);
        var pressed = ImGui.InvisibleButton("##lumiLinkTilesBack", new Vector2(side, side));
        var hovered = ImGui.IsItemHovered();
        if (hovered)
        {
            HandOnHover();
        }
        dl.AddCircleFilled(tl + new Vector2(side * 0.5f), side * 0.5f,
            Look.U32(Look.Crystal, hovered ? 0.22f : 0.1f), 24);
        IconDraw.AddCentered(dl, FontAwesomeIcon.Times, side * 0.42f,
            tl + new Vector2(side * 0.5f), Look.U32(Look.CrystalPale, hovered ? 1f : 0.7f));
        if (pressed)
        {
            Active = false;
        }
    }

    /// <summary>One choice as a row: its six pieces (or the shuffle glyph for Random), its name, and a tick on
    /// the one in use. Returns true on the frame it is picked.</summary>
    private static bool Row(OsAppContext ctx, ImDrawListPtr dl, Vector2 origin, Vector2 size, float y, int theme,
        int current, string assetRoot, bool artReady, float fade)
    {
        var pad = Px(18f);
        var height = Px(42f);
        var tl = new Vector2(origin.X + pad, y);
        var width = size.X - (pad * 2f);
        var selected = theme == current;

        ImGui.SetCursorScreenPos(tl);
        var pressed = ImGui.InvisibleButton($"##lumiLinkTiles{theme}", new Vector2(width, height));
        var hovered = ImGui.IsItemHovered();
        if (hovered)
        {
            HandOnHover();
        }

        dl.AddRectFilled(tl, tl + new Vector2(width, height),
            Look.U32(Look.Crystal with { W = selected ? 0.18f : hovered ? 0.12f : 0.05f }, fade), Px(10f));
        if (selected)
        {
            dl.AddRect(tl, tl + new Vector2(width, height), Look.U32(Look.CrystalPale, 0.7f * fade), Px(10f),
                ImDrawFlags.RoundCornersAll, Px(1.2f));
        }

        var tile = Px(24f);
        var step = tile + Px(3f);
        var artLeft = tl.X + Px(12f);
        var centreY = y + (height * 0.5f);
        if (theme == LumiLinkPieces.RandomTiles)
        {
            IconDraw.AddCentered(dl, FontAwesomeIcon.Random, Px(13f), new Vector2(artLeft + (step * 3f), centreY),
                Look.U32(Look.Crystal, 0.8f * fade));
        }
        else if (artReady)
        {
            for (var kind = 0; kind < 6; kind++)
            {
                var centre = new Vector2(artLeft + (step * (kind + 0.5f)), centreY);
                LumiLinkPieces.Draw(ctx, dl, assetRoot, theme, centre, tile, kind, Special.None, fade, 0f,
                    Vector2.One, ImGui.GetTime(), ctx.ReduceMotion);
            }
        }

        var label = Loc.T(theme == LumiLinkPieces.RandomTiles
            ? "os.aetherling_lumilink_tiles_random"
            : $"os.aetherling_lumilink_tiles_{theme}");
        dl.AddText(new Vector2(artLeft + (step * 6f) + Px(10f), centreY - (ImGui.GetTextLineHeight() * 0.5f)),
            Look.U32(Look.CrystalPale, 0.92f * fade), label);

        if (selected)
        {
            IconDraw.AddCentered(dl, FontAwesomeIcon.Check, Px(12f),
                new Vector2(tl.X + width - Px(18f), centreY), Look.U32(Look.Crystal, fade));
        }

        return pressed && !selected;
    }

    private void DrawDone(ImDrawListPtr dl, Vector2 origin, Vector2 size, float fade)
    {
        var height = Px(38f);
        var width = size.X - (Px(48f) * 2f);
        var tl = new Vector2(origin.X + ((size.X - width) * 0.5f), origin.Y + size.Y - height - Px(30f));

        ImGui.SetCursorScreenPos(tl);
        var pressed = ImGui.InvisibleButton("##lumiLinkTilesDone", new Vector2(width, height));
        var hovered = ImGui.IsItemHovered();
        if (hovered)
        {
            HandOnHover();
        }
        var radius = height * 0.5f;
        dl.AddRectFilled(tl, tl + new Vector2(width, height),
            Look.U32(Look.Crystal with { W = hovered ? 0.20f : 0.11f }, fade), radius);
        dl.AddRect(tl, tl + new Vector2(width, height),
            Look.U32(Look.Crystal, (hovered ? 0.75f : 0.40f) * fade), radius, ImDrawFlags.RoundCornersAll, Px(1.2f));
        Look.Centred(dl, Loc.T("os.aetherling_lumilink_guide_done"), tl.X + (width * 0.5f),
            tl.Y + ((height - ImGui.GetTextLineHeight()) * 0.5f), Look.U32(Look.CrystalPale, fade));
        if (pressed)
        {
            Active = false;
        }
    }
}
