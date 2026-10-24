using System;
using System.Numerics;
using AetherLove.Services.Localization;
using AetherLove.UI;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.PetKit.Engine;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace AetherOS.Apps.Aetherling.Screens.Games.Booper;

/// <summary>Booper's explainer in the Lumi-Link guide's shell: backdrop, halo, pips and a soft pill,
/// with the game's own Lumis doing the teaching. Four pages, none of which waits for the player: a
/// group popping on a loop, the bar draining and a pop filling it back, a colour joining and the
/// board growing, and the creature's sneeze. It carries the action it interrupted, so the last button
/// both closes it and starts the run asked for.</summary>
internal sealed class BooperGuide
{
    private const int Pages = 4;

    private int _page;
    private double _pageShown;
    private Action? _then;

    private static readonly Vector4[] KindColours = BooperPieces.KindColours;

    public bool Active { get; private set; }

    public void Show(Action? then)
    {
        Active = true;
        _page = 0;
        _then = then;
        _pageShown = ImGui.GetTime();
    }

    public void Dismiss()
    {
        Active = false;
        _then = null;
    }

    public void Draw(OsAppContext ctx, Vector2 origin, Vector2 size, string assetRoot, PetRuntime? runtime = null)
    {
        if (!Active)
        {
            return;
        }
        ImGui.SetCursorScreenPos(origin);
        using var layer = ImRaii.Child("##booperGuide", size, false,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoBackground);
        if (!layer)
        {
            return;
        }
        var dl = ImGui.GetWindowDrawList();
        var now = ImGui.GetTime();
        var fade = ctx.ReduceMotion ? 1f : Look.EaseOut((float)(now - _pageShown) / 0.45f);

        Look.Backdrop(dl, ctx.Theme, origin, size);
        Look.Halo(dl, origin + new Vector2(size.X * 0.5f, size.Y * 0.38f), size.X * 0.7f, Look.Crystal, 0.08f * fade);

        DrawPips(dl, origin, size, now);
        DrawBack(dl, origin);

        var centreX = origin.X + (size.X * 0.5f);
        var titleY = origin.Y + Px(48f);
        Look.Centred(dl, Loc.T($"os.aetherling_booper_guide_title_{_page}"), centreX, titleY,
            Look.U32(Look.CrystalPale, 0.95f * fade), 1.35f);
        var bodyY = titleY + (ImGui.GetTextLineHeight() * 1.35f) + Px(10f);
        var bodyW = size.X - Px(56f);
        var rows = Look.CentredWrapped(dl, Loc.T($"os.aetherling_booper_guide_body_{_page}"), centreX, bodyY, bodyW,
            Look.U32(Look.Body, 0.85f * fade), 0.9f);
        var contentTop = bodyY + (rows * Look.LineStep(0.9f)) + Px(14f);
        var buttonTop = origin.Y + size.Y - Px(38f) - Px(30f);
        var content = new Vector2(origin.X + Px(18f), contentTop);
        var contentSize = new Vector2(size.X - Px(36f), buttonTop - contentTop - Px(12f));

        switch (_page)
        {
            case 0:
                DrawPop(ctx, dl, content, contentSize, assetRoot, now, fade);
                break;
            case 1:
                DrawBar(ctx, dl, content, contentSize, assetRoot, now, fade);
                break;
            case 2:
                DrawLadder(ctx, dl, content, contentSize, assetRoot, now, fade);
                break;
            default:
                DrawSneeze(ctx, dl, content, contentSize, assetRoot, runtime, now, fade);
                break;
        }

        DrawButton(dl, origin, size, fade);
    }

    private void DrawPips(ImDrawListPtr dl, Vector2 origin, Vector2 size, double now)
    {
        var gap = Px(14f);
        var startX = origin.X + (size.X * 0.5f) - (gap * (Pages - 1) * 0.5f);
        var y = origin.Y + Px(22f);
        for (var i = 0; i < Pages; i++)
        {
            var centre = new Vector2(startX + (i * gap), y);
            var hovered = ImGui.IsMouseHoveringRect(centre - new Vector2(Px(7f)), centre + new Vector2(Px(7f)));
            dl.AddCircleFilled(centre, Px(i == _page ? 4f : 3.2f),
                Look.U32(Look.Crystal, i <= _page ? 0.85f : hovered ? 0.5f : 0.22f), 16);
            if (hovered)
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                {
                    GoTo(i, now);
                }
            }
        }
    }

    private void DrawBack(ImDrawListPtr dl, Vector2 origin)
    {
        var side = Px(30f);
        var tl = origin + new Vector2(Px(10f), Px(8f));
        ImGui.SetCursorScreenPos(tl);
        var pressed = ImGui.InvisibleButton("##booperGuideBack", new Vector2(side, side));
        var hovered = ImGui.IsItemHovered();
        if (hovered)
        {
            HandOnHover();
        }
        dl.AddCircleFilled(tl + new Vector2(side * 0.5f), side * 0.5f,
            Look.U32(Look.Crystal, hovered ? 0.22f : 0.1f), 24);
        IconDraw.AddCentered(dl, _page == 0 ? FontAwesomeIcon.Times : FontAwesomeIcon.ChevronLeft, side * 0.42f,
            tl + new Vector2(side * 0.5f), Look.U32(Look.CrystalPale, hovered ? 1f : 0.7f));
        if (!pressed)
        {
            return;
        }
        if (_page == 0)
        {
            Dismiss();
            return;
        }
        GoTo(_page - 1, ImGui.GetTime());
    }

    private void GoTo(int page, double now)
    {
        if (page == _page)
        {
            return;
        }
        _page = page;
        _pageShown = now;
    }

    private void DrawButton(ImDrawListPtr dl, Vector2 origin, Vector2 size, float fade)
    {
        var last = _page == Pages - 1;
        var label = Loc.T(last
            ? (_then is null ? "os.aetherling_booper_guide_done" : "os.aetherling_game_start")
            : "os.party_intro_next");
        var height = Px(38f);
        var width = size.X - (Px(48f) * 2f);
        var tl = new Vector2(origin.X + ((size.X - width) * 0.5f), origin.Y + size.Y - height - Px(30f));

        ImGui.SetCursorScreenPos(tl);
        var pressed = ImGui.InvisibleButton("##booperGuideNext", new Vector2(width, height));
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
        Look.Centred(dl, label, tl.X + (width * 0.5f),
            tl.Y + ((height - ImGui.GetTextLineHeight()) * 0.5f), Look.U32(Look.CrystalPale, fade));

        if (!pressed)
        {
            return;
        }
        if (!last)
        {
            GoTo(_page + 1, ImGui.GetTime());
            return;
        }
        Active = false;
        var then = _then;
        _then = null;
        then?.Invoke();
    }

    /// <summary>A small board with one group of four greens: they light up, pop into their halo, and
    /// the four above drop into the gap, on a loop. The first thing to learn is the only rule.</summary>
    private void DrawPop(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot, double now, float fade)
    {
        const float Loop = 3.2f;
        const float PopAt = 1.4f;
        const float PopFor = 0.4f;
        int[][] rows =
        [
            [0, 1, 4, 1, 0],
            [1, 3, 3, 4, 1],
            [4, 3, 3, 0, 4],
            [0, 1, 4, 1, 0],
        ];
        var d = MathF.Min(Px(44f), MathF.Min(avail.X / 5.5f, avail.Y / 4.6f));
        var left = tl.X + ((avail.X - (d * 5f)) * 0.5f);
        var top = tl.Y + Px(6f);
        var beat = ctx.ReduceMotion ? PopAt - 0.1f : (float)((now - _pageShown) % Loop);
        var popping = beat >= PopAt && beat < PopAt + PopFor;
        var gone = beat >= PopAt + PopFor;
        var fall = gone ? MathF.Min(1f, (beat - PopAt - PopFor) / 0.5f) : 0f;
        var drop = Look.EaseOut(fall) * d * 2f;

        for (var r = 0; r < rows.Length; r++)
        {
            for (var c = 0; c < rows[r].Length; c++)
            {
                var kind = rows[r][c];
                var at = new Vector2(left + ((c + 0.5f) * d), top + ((r + 0.5f) * d));
                var isGroup = kind == 3;
                if (isGroup)
                {
                    if (popping)
                    {
                        var p = (beat - PopAt) / PopFor;
                        Look.Halo(dl, at, d * (0.7f + (0.6f * p)), KindColours[3], (1f - p) * 0.6f * fade, 4);
                        var scale = 1f + (0.25f * MathF.Sin(p * MathF.PI)) - (p * p);
                        if (scale > 0.02f)
                        {
                            BooperPieces.Lumi(ctx, dl, assetRoot, at, d * 0.9f * scale, 3, (1f - p) * fade, p, Vector2.One);
                        }
                        continue;
                    }
                    if (gone)
                    {
                        continue;
                    }
                    var lit = beat >= PopAt - 0.6f && !ctx.ReduceMotion ? 0.5f + (0.5f * MathF.Sin((float)(now * 8.0))) : 0f;
                    if (beat >= PopAt - 0.6f)
                    {
                        Look.Halo(dl, at, d * 0.7f, KindColours[3], (0.15f + (0.25f * lit)) * fade, 4);
                    }
                    BooperPieces.Lumi(ctx, dl, assetRoot, at, d * 0.9f * (1f + (0.06f * lit)), 3, fade, 0f, Vector2.One);
                    continue;
                }
                // Row 0 sits over the group's two columns and drops into the gap once it is gone.
                var over = r == 0 && (c == 1 || c == 2);
                var over2 = r == 0 && c == 3;
                var y = at.Y + (over ? drop : over2 ? drop * 0.5f : 0f);
                BooperPieces.Lumi(ctx, dl, assetRoot, new Vector2(at.X, y), d * 0.9f, kind, fade, 0f, Vector2.One);
            }
        }
        if (popping || (gone && fall < 0.6f))
        {
            var textAt = new Vector2(left + (d * 2f), top + (d * 1.5f));
            Look.Centred(dl, "+20", textAt.X, textAt.Y - (fall * Px(20f)), Look.U32(BooperPieces.Gold, fade), 1.3f);
        }
    }

    /// <summary>The bar draining on a loop and jumping back up when a pop lands: time is the whole budget.</summary>
    private void DrawBar(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot, double now, float fade)
    {
        const float Loop = 4f;
        var beat = ctx.ReduceMotion ? 1.2f : (float)((now - _pageShown) % Loop);
        var level = beat < 2.6f ? 0.9f - (beat / 2.6f * 0.75f) : MathF.Min(1f, 0.15f + ((beat - 2.6f) * 1.4f));
        var popped = beat >= 2.6f && beat < 3.2f;

        var barW = avail.X - Px(40f);
        var barH = Px(22f);
        var left = tl.X + Px(20f);
        var top = tl.Y + Px(10f);
        var radius = barH * 0.5f;
        var low = level < 0.25f;
        BooperPieces.Plate(dl, new Vector2(left, top), new Vector2(left + barW, top + barH), radius, 0.6f * fade, 0.8f * fade, Px(1.6f));
        var fill = low ? BooperPieces.Danger : BooperPieces.Bright;
        var inset = Px(3f);
        var fillW = MathF.Max(radius, barW * level);
        dl.AddRectFilledMultiColor(new Vector2(left + inset, top + inset), new Vector2(left + fillW - inset, top + barH - inset),
            Look.U32(fill, fade), Look.U32(fill, fade), Look.U32(low ? BooperPieces.Danger : BooperPieces.Action, fade),
            Look.U32(low ? BooperPieces.Danger : BooperPieces.Action, fade));
        Look.Centred(dl, Loc.T("os.aetherling_booper_time"), left + (barW * 0.5f), top + barH + Px(6f),
            Look.U32(Look.Whisper, fade), 0.9f);

        var d = MathF.Min(Px(40f), avail.X / 6f);
        var groupTop = top + barH + Px(40f);
        var centreX = tl.X + (avail.X * 0.5f);
        for (var i = 0; i < 3; i++)
        {
            var at = new Vector2(centreX + ((i - 1) * d), groupTop + (d * 0.5f));
            if (popped)
            {
                var p = (beat - 2.6f) / 0.6f;
                Look.Halo(dl, at, d * (0.7f + (0.6f * p)), KindColours[1], (1f - p) * 0.6f * fade, 4);
                var scale = 1f + (0.25f * MathF.Sin(p * MathF.PI)) - (p * p);
                if (scale > 0.02f)
                {
                    BooperPieces.Lumi(ctx, dl, assetRoot, at, d * 0.9f * scale, 1, (1f - p) * fade, p, Vector2.One);
                }
            }
            else if (beat < 2.6f)
            {
                BooperPieces.Lumi(ctx, dl, assetRoot, at, d * 0.9f, 1, fade, 0f, Vector2.One);
            }
        }
        if (popped || beat >= 3.2f)
        {
            var p = MathF.Min(1f, (beat - 2.6f) / 0.9f);
            IconDraw.AddCentered(dl, FontAwesomeIcon.ArrowUp, Px(18f), new Vector2(centreX, top + barH + Px(30f) - (p * Px(10f))),
                Look.U32(BooperPieces.Bright, (1f - p) * fade));
        }
        Look.CentredWrapped(dl, Loc.T("os.aetherling_booper_guide_bar_tip"), centreX, groupTop + d + Px(14f), avail.X - Px(20f),
            Look.U32(Look.Body, 0.9f * fade), 0.85f);
    }

    /// <summary>Three faces with a fourth joining, then a small board stepping up a size: the ladder.</summary>
    private void DrawLadder(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot, double now, float fade)
    {
        const float Loop = 4f;
        var beat = ctx.ReduceMotion ? 2.5f : (float)((now - _pageShown) % Loop);
        var d = MathF.Min(Px(40f), avail.X / 7f);
        var centreX = tl.X + (avail.X * 0.5f);
        var rowY = tl.Y + Px(6f) + (d * 0.5f);

        var joined = beat >= 1f;
        var join = joined ? Look.EaseOut(MathF.Min(1f, (beat - 1f) / 0.4f)) : 0f;
        var count = 3 + (joined ? 1 : 0);
        var startX = centreX - ((count - 1) * d * 0.5f);
        for (var i = 0; i < 3; i++)
        {
            var x = startX + (i * d);
            BooperPieces.Lumi(ctx, dl, assetRoot, new Vector2(x, rowY), d * 0.9f, i, fade, 0f, Vector2.One);
        }
        if (joined)
        {
            var at = new Vector2(startX + (3 * d), rowY - ((1f - join) * Px(10f)));
            Look.Halo(dl, at, d * 0.8f, KindColours[3], 0.3f * (1f - join) * fade, 4);
            BooperPieces.Lumi(ctx, dl, assetRoot, at, d * 0.9f * (0.4f + (0.6f * join)), 3, join * fade, 0f, Vector2.One);
        }
        Look.Centred(dl, Loc.T("os.aetherling_booper_new_colour"), centreX, rowY + (d * 0.5f) + Px(6f),
            Look.U32(BooperPieces.Gold, (joined ? join : 0f) * fade), 0.95f);

        // A 3x3 board that zooms out into a 4x4 on the second half of the loop.
        var grown = beat >= 2.5f;
        var grow = grown ? Look.EaseInOut(MathF.Min(1f, (beat - 2.5f) / 0.6f)) : 0f;
        var boardTop = rowY + (d * 0.5f) + Px(40f);
        var boardSide = MathF.Min(avail.X * 0.5f, avail.Y - (boardTop - tl.Y) - Px(30f));
        var cells = 3 + grow;
        var cell = boardSide / cells;
        var boardLeft = centreX - (boardSide * 0.5f);
        BooperPieces.Plate(dl, new Vector2(boardLeft - Px(4f), boardTop - Px(4f)),
            new Vector2(boardLeft + boardSide + Px(4f), boardTop + boardSide + Px(4f)), Px(8f), 0.5f * fade, 0.5f * fade, Px(1.2f));
        int[] kinds = [0, 1, 2, 4, 5, 0, 1, 2, 4, 3, 3, 3, 3, 5, 0, 1];
        var shown = grown ? 4 : 3;
        for (var r = 0; r < shown; r++)
        {
            for (var c = 0; c < shown; c++)
            {
                var isNew = r == 3 || c == 3;
                var alpha = isNew ? grow : 1f;
                var at = new Vector2(boardLeft + ((c + 0.5f) * cell), boardTop + ((r + 0.5f) * cell));
                BooperPieces.Lumi(ctx, dl, assetRoot, at, cell * 0.9f * (isNew ? 0.4f + (0.6f * grow) : 1f), kinds[(r * 4) + c],
                    alpha * fade, 0f, Vector2.One);
            }
        }
        Look.Centred(dl, Loc.T("os.aetherling_booper_bigger"), centreX, boardTop + boardSide + Px(10f),
            Look.U32(BooperPieces.Gold, grow * fade), 0.95f);
    }

    /// <summary>The creature with the button under it, sneezing a scattered board into clusters on a loop.</summary>
    private void DrawSneeze(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot,
        PetRuntime? runtime, double now, float fade)
    {
        const float Loop = 3.6f;
        var beat = ctx.ReduceMotion ? 2.2f : (float)((now - _pageShown) % Loop);
        var centreX = tl.X + (avail.X * 0.5f);
        var petPx = MathF.Min(Px(72f), avail.Y * 0.3f);
        var feet = new Vector2(centreX, tl.Y + Px(34f) + petPx);
        var sneezing = beat >= 1.2f && beat < 1.6f;
        var landed = beat >= 1.6f;
        if (runtime is { Ready: true })
        {
            var pose = runtime.Pose;
            if (!ctx.ReduceMotion)
            {
                pose.Scale = beat < 1.2f && beat > 0.8f
                    ? new Vector2(1f + (0.18f * ((beat - 0.8f) / 0.4f)), 1f - (0.22f * ((beat - 0.8f) / 0.4f)))
                    : sneezing ? new Vector2(0.86f, 1.22f) : Vector2.One;
            }
            Look.GroundGlow(dl, feet + new Vector2(0f, Px(2f)), petPx * 0.5f, petPx * 0.1f, BooperPieces.Bright, 0.3f * fade);
            runtime.Draw(dl, ctx.Capabilities.Textures, feet, petPx, pose, props: false);
        }
        if (sneezing || (landed && beat < 2.2f))
        {
            var p = MathF.Min(1f, (beat - 1.2f) / 0.8f);
            dl.AddCircle(new Vector2(feet.X, feet.Y - (petPx * 0.5f)), petPx * 1.6f * Look.EaseOut(p),
                Look.U32(BooperPieces.Bright, 0.8f * (1f - p) * fade), 48, Px(4f) * (1f - (0.5f * p)));
            Look.Centred(dl, Loc.T("os.aetherling_booper_achoo"), feet.X, feet.Y - petPx - Px(28f) - (p * Px(8f)),
                Look.U32(BooperPieces.Gold, (1f - p) * fade), 1.3f);
        }

        var d = MathF.Min(Px(30f), avail.X / 9f);
        var boardTop = feet.Y + Px(16f);
        var cols = 6;
        var rows = 3;
        var boardLeft = centreX - (cols * d * 0.5f);
        int[][] scattered =
        [
            [0, 3, 1, 4, 0, 1],
            [4, 1, 0, 3, 1, 3],
            [1, 0, 4, 1, 3, 0],
        ];
        int[][] clustered =
        [
            [0, 0, 1, 1, 4, 4],
            [0, 3, 3, 1, 1, 4],
            [3, 3, 3, 0, 0, 1],
        ];
        var source = landed ? clustered : scattered;
        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < cols; c++)
            {
                var at = new Vector2(boardLeft + ((c + 0.5f) * d), boardTop + ((r + 0.5f) * d));
                var scale = 1f;
                if (landed && !ctx.ReduceMotion)
                {
                    var local = MathF.Min(1f, MathF.Max(0f, (beat - 1.6f - (r * 0.08f)) / 0.3f));
                    scale = Look.EaseOut(local) * (1f + (0.25f * MathF.Sin(local * MathF.PI)));
                }
                if (scale > 0.02f)
                {
                    BooperPieces.Lumi(ctx, dl, assetRoot, at, d * 0.9f * scale, source[r][c], fade, 0f, Vector2.One);
                }
            }
        }
        Look.CentredWrapped(dl, Loc.T("os.aetherling_booper_guide_sneeze_tip"), centreX, boardTop + (rows * d) + Px(12f),
            avail.X - Px(20f), Look.U32(Look.Body, 0.9f * fade), 0.85f);
    }
}
