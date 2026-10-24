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

namespace AetherOS.Apps.Aetherling.Screens.Games.HillRoll;

/// <summary>Hill Roll's explainer in the Crystal Catch guide's shell: six looping pages. The cart
/// drives itself and the hills change its speed; Space jumps rocks and gaps; Down ducks beams and
/// stalactites; thorn puffs and the high road; three hearts; the four power-ups. It carries the action
/// it interrupted, so the last button both closes it and starts the run.</summary>
internal sealed class HillRollGuide
{
    private static readonly string[] PageKeys = ["ride", "jump", "duck", "sky", "hearts", "powers"];

    private int _page;
    private double _pageShown;
    private Action? _then;

    private static int Pages => PageKeys.Length;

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

    public void Draw(OsAppContext ctx, Vector2 origin, Vector2 size, string assetRoot, PetRuntime? runtime)
    {
        if (!Active)
        {
            return;
        }
        ImGui.SetCursorScreenPos(origin);
        using var layer = ImRaii.Child("##hillRollGuide", size, false,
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
        var key = PageKeys[_page];
        Look.Centred(dl, Loc.T($"os.aetherling_hillroll_guide_title_{key}"), centreX, titleY,
            Look.U32(Look.CrystalPale, 0.95f * fade), 1.35f);
        var bodyY = titleY + (ImGui.GetTextLineHeight() * 1.35f) + Px(10f);
        var rows = Look.CentredWrapped(dl, Loc.T($"os.aetherling_hillroll_guide_body_{key}"), centreX, bodyY, size.X - Px(56f),
            Look.U32(Look.Body, 0.85f * fade), 0.9f);
        var contentTop = bodyY + (rows * Look.LineStep(0.9f)) + Px(14f);
        var buttonTop = origin.Y + size.Y - Px(38f) - Px(30f);
        var content = new Vector2(origin.X + Px(18f), contentTop);
        var contentSize = new Vector2(size.X - Px(36f), buttonTop - contentTop - Px(12f));
        var beat = (float)(now - _pageShown);

        switch (_page)
        {
            case 0:
                DrawRide(ctx, dl, content, contentSize, assetRoot, runtime, beat, fade);
                break;
            case 1:
                DrawJump(ctx, dl, content, contentSize, assetRoot, runtime, beat, fade);
                break;
            case 2:
                DrawDuck(ctx, dl, content, contentSize, assetRoot, runtime, beat, fade);
                break;
            case 3:
                DrawSky(ctx, dl, content, contentSize, assetRoot, runtime, beat, fade);
                break;
            case 4:
                DrawHearts(ctx, dl, content, contentSize, assetRoot, beat, fade);
                break;
            default:
                DrawPowers(ctx, dl, content, contentSize, assetRoot, beat, fade);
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
        var pressed = ImGui.InvisibleButton("##hillRollGuideBack", new Vector2(side, side));
        var hovered = ImGui.IsItemHovered();
        if (hovered)
        {
            HandOnHover();
        }
        dl.AddCircleFilled(tl + new Vector2(side * 0.5f), side * 0.5f, Look.U32(Look.Crystal, hovered ? 0.22f : 0.1f), 24);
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
            ? (_then is null ? "os.aetherling_hillroll_guide_done" : "os.aetherling_game_start")
            : "os.party_intro_next");
        var height = Px(38f);
        var width = size.X - (Px(48f) * 2f);
        var tl = new Vector2(origin.X + ((size.X - width) * 0.5f), origin.Y + size.Y - height - Px(30f));

        ImGui.SetCursorScreenPos(tl);
        var pressed = ImGui.InvisibleButton("##hillRollGuideNext", new Vector2(width, height));
        var hovered = ImGui.IsItemHovered();
        if (hovered)
        {
            HandOnHover();
        }
        var radius = height * 0.5f;
        dl.AddRectFilled(tl, tl + new Vector2(width, height), Look.U32(Look.Crystal with { W = hovered ? 0.20f : 0.11f }, fade), radius);
        dl.AddRect(tl, tl + new Vector2(width, height), Look.U32(Look.Crystal, (hovered ? 0.75f : 0.40f) * fade), radius,
            ImDrawFlags.RoundCornersAll, Px(1.2f));
        Look.Centred(dl, label, tl.X + (width * 0.5f), tl.Y + ((height - ImGui.GetTextLineHeight()) * 0.5f), Look.U32(Look.CrystalPale, fade));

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

    private static (Vector2 TL, float W, float H) Frame(ImDrawListPtr dl, Vector2 tl, Vector2 avail, float fade, float maxH)
    {
        var w = MathF.Min(avail.X, Px(280f));
        var h = MathF.Min(avail.Y, maxH);
        var frame = new Vector2(tl.X + ((avail.X - w) * 0.5f), tl.Y);
        dl.AddRectFilled(frame, frame + new Vector2(w, h), Look.U32(new Vector4(0.1f, 0.12f, 0.22f, 0.6f * fade)), Px(12f));
        dl.AddRect(frame, frame + new Vector2(w, h), Look.U32(Look.Crystal, 0.3f * fade), Px(12f), ImDrawFlags.RoundCornersAll, Px(1.2f));
        return (frame, w, h);
    }

    /// <summary>A strip of rails across the frame, flat or on a gentle wave, with the pasture's colours.</summary>
    private static float GroundY(Vector2 frame, float h, float x01, float wave) =>
        frame.Y + (h * (0.74f - (wave * MathF.Sin(x01 * MathF.Tau * 0.9f))));

    private static void DrawGround(ImDrawListPtr dl, Vector2 frame, float w, float h, float wave, float fade, float gapFrom = -1f, float gapTo = -1f)
    {
        var def = HillRollPieces.Def(HillWorld.Pasture);
        var top = Look.U32(def.HillTop with { W = 0.9f * fade });
        var bottom = Look.U32(def.HillBottom with { W = 0.9f * fade });
        const int Steps = 40;
        for (var i = 0; i < Steps; i++)
        {
            var a = (float)i / Steps;
            var b = (float)(i + 1) / Steps;
            if (a >= gapFrom && b <= gapTo)
            {
                continue;
            }
            var x0 = frame.X + (w * a);
            var x1 = frame.X + (w * b);
            var y0 = GroundY(frame, h, a, wave);
            var y1 = GroundY(frame, h, b, wave);
            dl.AddRectFilledMultiColor(new Vector2(x0, MathF.Min(y0, y1)), new Vector2(x1, frame.Y + h), top, top, bottom, bottom);
            dl.AddLine(new Vector2(x0, y0), new Vector2(x1, y1), Look.U32(Look.CrystalPale, 0.4f * fade), 1.6f);
        }
    }

    private static void DrawCartAt(OsAppContext ctx, ImDrawListPtr dl, string assetRoot, PetRuntime? runtime, Vector2 ground,
        float pitch, float petPx, float fade, string cell = "idle", float cellFraction = 0f, bool ducked = false)
    {
        HillRollPieces.DrawMinecart(ctx, dl, assetRoot, ground, pitch, petPx, 0f, fade, feet =>
        {
            if (runtime is { Ready: true } && runtime.Manifest is { } manifest)
            {
                var pose = runtime.Pose;
                pose.Scale = ducked ? new Vector2(1.2f, 0.55f) : Vector2.One;
                pose.CellIndex = GameScene.Cell(manifest, cell, cellFraction);
                runtime.Draw(dl, ctx.Capabilities.Textures, feet, petPx, pose, props: false, alpha: fade);
            }
            else
            {
                dl.AddCircleFilled(feet - new Vector2(0f, petPx * (ducked ? 0.25f : 0.5f)), petPx * 0.4f, Look.U32(Look.Crystal, fade), 24);
            }
        });
    }

    private static void Caption(ImDrawListPtr dl, Vector2 frame, float w, float y, float avail, string key, float fade) =>
        Look.CentredWrapped(dl, Loc.T(key), frame.X + (w * 0.5f), y, avail - Px(20f), Look.U32(Look.Body, 0.9f * fade), 0.85f);

    /// <summary>The cart rolling a wave by itself: speed lines on the way down, none on the way up.</summary>
    private static void DrawRide(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot,
        PetRuntime? runtime, float beat, float fade)
    {
        const float Loop = 4f;
        var t = ctx.ReduceMotion ? 0.55f : (beat % Loop) / Loop;
        var (frame, w, h) = Frame(dl, tl, avail, fade, Px(200f));
        dl.PushClipRect(frame, frame + new Vector2(w, h), true);
        DrawGround(dl, frame, w, h, 0.14f, fade);
        var x01 = 0.08f + (0.84f * t);
        var ground = new Vector2(frame.X + (w * x01), GroundY(frame, h, x01, 0.14f));
        var slope = -0.14f * 0.9f * MathF.Tau * MathF.Cos(x01 * MathF.Tau * 0.9f);
        if (slope > 0.2f)
        {
            for (var i = 1; i <= 3; i++)
            {
                var y = ground.Y - Px(14f) - (i * Px(5f));
                dl.AddLine(new Vector2(ground.X - Px(34f) - (i * Px(6f)), y), new Vector2(ground.X - Px(22f) - (i * Px(6f)), y),
                    Look.U32(Look.CrystalPale, 0.5f * fade), Px(2f));
            }
        }
        DrawCartAt(ctx, dl, assetRoot, runtime, ground, MathF.Atan(slope * 0.4f), Px(46f), fade, "idle", (beat * 2f) % 1f);
        dl.PopClipRect();
        Caption(dl, frame, w, frame.Y + h + Px(14f), avail.X, "os.aetherling_hillroll_guide_ride_tip", fade);
    }

    /// <summary>A rock on the rails and the cart hopping it, then a gap and the cart clearing it, with the
    /// Space and Up caps lighting as it jumps.</summary>
    private static void DrawJump(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot,
        PetRuntime? runtime, float beat, float fade)
    {
        const float Loop = 4.2f;
        var t = ctx.ReduceMotion ? 0.3f : (beat % Loop) / Loop;
        var (frame, w, h) = Frame(dl, tl, avail, fade, Px(200f));
        dl.PushClipRect(frame, frame + new Vector2(w, h), true);
        DrawGround(dl, frame, w, h, 0f, fade, 0.66f, 0.8f);
        var floor = GroundY(frame, h, 0f, 0f);
        var pit = Look.U32(new Vector4(0.10f, 0.05f, 0.09f, fade));
        dl.AddRectFilled(new Vector2(frame.X + (w * 0.66f), floor), new Vector2(frame.X + (w * 0.8f), frame.Y + h), pit);
        HillRollPieces.DrawRock(ctx, dl, assetRoot, new Vector2(frame.X + (w * 0.3f), floor), Px(13f), 0, fade);
        var x01 = 0.04f + (0.92f * t);
        var lift = Hop(x01, 0.22f, 0.4f, h * 0.3f) + Hop(x01, 0.6f, 0.86f, h * 0.36f);
        var jumping = lift > 0f;
        DrawCartAt(ctx, dl, assetRoot, runtime, new Vector2(frame.X + (w * x01), floor - lift), jumping ? -0.15f : 0f, Px(46f), fade,
            jumping ? "hop" : "idle", jumping ? 0.55f : (beat * 2f) % 1f);
        dl.PopClipRect();
        var keyY = frame.Y + h + Px(24f);
        var lit = jumping ? 1f : 0.45f;
        HillRollPieces.JumpKeys(dl, new Vector2(frame.X + (w * 0.5f), keyY), fade * lit);
        Caption(dl, frame, w, keyY + Px(26f), avail.X, "os.aetherling_hillroll_guide_jump_tip", fade);
    }

    private static float Hop(float x01, float from, float to, float height) =>
        x01 <= from || x01 >= to ? 0f : height * MathF.Sin((x01 - from) / (to - from) * MathF.PI);

    /// <summary>A beam across the rails and a stalactite, and the creature squashing down to pass under
    /// both, the Down cap lighting while it ducks.</summary>
    private static void DrawDuck(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot,
        PetRuntime? runtime, float beat, float fade)
    {
        const float Loop = 4f;
        var t = ctx.ReduceMotion ? 0.36f : (beat % Loop) / Loop;
        var (frame, w, h) = Frame(dl, tl, avail, fade, Px(200f));
        dl.PushClipRect(frame, frame + new Vector2(w, h), true);
        DrawGround(dl, frame, w, h, 0f, fade);
        var floor = GroundY(frame, h, 0f, 0f);
        var petPx = Px(46f);
        HillRollPieces.DrawBeam(ctx, dl, assetRoot, new Vector2(frame.X + (w * 0.36f), floor), petPx * HillRollPieces.BeamUnderside / 0.55f, 0, fade);
        HillRollPieces.DrawStalactite(ctx, dl, assetRoot, new Vector2(frame.X + (w * 0.72f), floor - (petPx * HillRollPieces.StalactiteTipHeight)), petPx * 1.4f, 0,
            frame.Y, HillRollPieces.Def(HillWorld.Cavern), fade);
        var x01 = 0.04f + (0.92f * t);
        var ducking = MathF.Abs(x01 - 0.36f) < 0.1f || MathF.Abs(x01 - 0.72f) < 0.1f;
        DrawCartAt(ctx, dl, assetRoot, runtime, new Vector2(frame.X + (w * x01), floor), 0f, petPx, fade, "idle", (beat * 2f) % 1f, ducking);
        dl.PopClipRect();
        var keyY = frame.Y + h + Px(24f);
        HillRollPieces.DuckKeys(dl, new Vector2(frame.X + (w * 0.5f), keyY), fade * (ducking ? 1f : 0.45f));
        Caption(dl, frame, w, keyY + Px(26f), avail.X, "os.aetherling_hillroll_guide_duck_tip", fade);
    }

    /// <summary>A thorn puff where a jump would go, and a ramp throwing the cart up onto the high rail
    /// with its line of crystals.</summary>
    private static void DrawSky(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot,
        PetRuntime? runtime, float beat, float fade)
    {
        const float Loop = 4.4f;
        var t = ctx.ReduceMotion ? 0.7f : (beat % Loop) / Loop;
        var (frame, w, h) = Frame(dl, tl, avail, fade, Px(210f));
        dl.PushClipRect(frame, frame + new Vector2(w, h), true);
        DrawGround(dl, frame, w, h, 0f, fade);
        var floor = GroundY(frame, h, 0f, 0f);
        var railY = floor - (h * 0.4f);
        HillRollPieces.DrawSpike(ctx, dl, assetRoot, new Vector2(frame.X + (w * 0.2f), floor - (h * 0.34f)), Px(12f), 0, fade);
        var rampL = frame.X + (w * 0.36f);
        var rampR = frame.X + (w * 0.46f);
        dl.AddTriangleFilled(new Vector2(rampL, floor), new Vector2(rampR, floor), new Vector2(rampR, floor - (h * 0.1f)),
            Look.U32(HillRollPieces.Timber, fade));
        var railL = frame.X + (w * 0.52f);
        var railR = frame.X + (w * 0.98f);
        dl.AddRectFilled(new Vector2(railL, railY - Px(3f)), new Vector2(railR, railY + Px(4f)), Look.U32(HillRollPieces.Timber, fade), Px(2f));
        dl.AddLine(new Vector2(railL, railY - Px(3f)), new Vector2(railR, railY - Px(3f)), Look.U32(HillRollPieces.Cream, 0.9f * fade), Px(2f));
        for (var x = railL + Px(12f); x < railR; x += Px(16f))
        {
            var at = new Vector2(x, railY - Px(16f));
            if (!HillRollPieces.Sprite(ctx, dl, assetRoot, "crystal", at, Px(16f), alpha: fade))
            {
                GameScene.Crystal(dl, at, Px(6f), Look.Crystal, fade);
            }
        }
        var x01 = 0.3f + (0.68f * t);
        float y;
        if (x01 < 0.46f)
        {
            y = floor - (MathF.Max(0f, x01 - 0.36f) / 0.1f * h * 0.1f);
        }
        else if (x01 < 0.56f)
        {
            var u = (x01 - 0.46f) / 0.1f;
            y = float.Lerp(floor - (h * 0.1f), railY, u) - (h * 0.12f * MathF.Sin(u * MathF.PI));
        }
        else
        {
            y = railY - Px(4f);
        }
        DrawCartAt(ctx, dl, assetRoot, runtime, new Vector2(frame.X + (w * x01), y), 0f, Px(40f), fade, x01 is > 0.46f and < 0.56f ? "hop" : "idle", 0.55f);
        dl.PopClipRect();
        Caption(dl, frame, w, frame.Y + h + Px(14f), avail.X, "os.aetherling_hillroll_guide_sky_tip", fade);
    }

    /// <summary>Three hearts, one emptying on a loop.</summary>
    private static void DrawHearts(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot, float beat, float fade)
    {
        var centreX = tl.X + (avail.X * 0.5f);
        var size = Px(34f);
        var y = tl.Y + Px(30f);
        var lost = !ctx.ReduceMotion && (beat % 3f) > 1.5f;
        for (var i = 0; i < 3; i++)
        {
            var centre = new Vector2(centreX + ((i - 1) * (size + Px(12f))), y);
            var full = i < (lost ? 2 : 3);
            if (!HillRollPieces.Sprite(ctx, dl, assetRoot, full ? "heart_full" : "heart_empty", centre, size, alpha: fade))
            {
                IconDraw.AddCentered(dl, FontAwesomeIcon.Heart, size * 0.85f, centre, Look.U32(HillRollPieces.Heart with { W = full ? 1f : 0.25f }, fade));
            }
        }
        Look.CentredWrapped(dl, Loc.T("os.aetherling_hillroll_guide_hearts_tip"), centreX, y + size + Px(18f), avail.X - Px(20f),
            Look.U32(Look.Body, 0.9f * fade), 0.9f);
    }

    /// <summary>Every power-up in a row, named, with one line on what it does.</summary>
    private static void DrawPowers(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot, float beat, float fade)
    {
        string[] keys = ["ring", "shield", "magnet", "feather"];
        Vector4[] colours = [Look.Spark, HillRollPieces.Shield, HillRollPieces.Magnet, HillRollPieces.Feather];
        var rowH = MathF.Min(Px(52f), avail.Y / 4.4f);
        var lit = ctx.ReduceMotion ? 0 : (int)(beat / 1.2f) % keys.Length;
        var y = tl.Y + Px(4f);
        var left = tl.X + Px(8f);
        var icon = rowH * 0.7f;
        var lineH = ImGui.GetTextLineHeight();
        for (var i = 0; i < keys.Length; i++)
        {
            var mine = i == lit;
            if (mine)
            {
                dl.AddRectFilled(new Vector2(tl.X, y), new Vector2(tl.X + avail.X, y + rowH), Look.U32(colours[i], 0.1f * fade), rowH * 0.3f);
            }
            var centre = new Vector2(left + (icon * 0.5f) + Px(4f), y + (rowH * 0.5f));
            if (!HillRollPieces.Sprite(ctx, dl, assetRoot, keys[i], centre, icon, alpha: fade))
            {
                dl.AddCircleFilled(centre, icon * 0.4f, Look.U32(colours[i], 0.6f * fade), 16);
            }
            var textX = left + icon + Px(16f);
            dl.AddText(ImGui.GetFont(), ImGui.GetFontSize() * 0.9f, new Vector2(textX, y + Px(4f)),
                Look.U32(mine ? Look.CrystalPale : Look.Body, fade), Loc.T($"os.aetherling_hillroll_power_{keys[i]}"));
            dl.AddText(ImGui.GetFont(), ImGui.GetFontSize() * 0.78f, new Vector2(textX, y + Px(4f) + (lineH * 0.9f)),
                Look.U32(Look.Whisper, fade), Loc.T($"os.aetherling_hillroll_power_{keys[i]}_tip"));
            y += rowH;
        }
    }
}
