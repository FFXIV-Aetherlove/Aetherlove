using System;
using System.Numerics;
using AetherLove.Services.Localization;
using AetherLove.Shared.Aetherling;
using AetherOS.Apps.Aetherling.Screens.Games.LumiLink;
using AetherLove.UI;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.PetKit.Engine;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace AetherOS.Apps.Aetherling.Screens.Games.Plummet;

/// <summary>Plummet's explainer in the Booper guide's shell: backdrop, halo, pips and a soft pill.
/// Four pages that loop on their own: the creature steering between two pipes, a seagull passing a
/// whisker away and paying a whoosh beside three hearts, the ring filling to a power, and the six
/// elements with what each one does, the creature's own marked. It carries the action it interrupted,
/// so the last button both closes it and starts the run asked for.</summary>
internal sealed class PlummetGuide
{
    private const int Pages = 4;

    private int _page;
    private double _pageShown;
    private Action? _then;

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

    public void Draw(OsAppContext ctx, Vector2 origin, Vector2 size, string assetRoot, PetRuntime? runtime = null,
        AetherlingElement attuned = AetherlingElement.None)
    {
        if (!Active)
        {
            return;
        }
        ImGui.SetCursorScreenPos(origin);
        using var layer = ImRaii.Child("##plummetGuide", size, false,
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
        Look.Centred(dl, Loc.T($"os.aetherling_plummet_guide_title_{_page}"), centreX, titleY,
            Look.U32(Look.CrystalPale, 0.95f * fade), 1.35f);
        var bodyY = titleY + (ImGui.GetTextLineHeight() * 1.35f) + Px(10f);
        var bodyW = size.X - Px(56f);
        var rows = Look.CentredWrapped(dl, Loc.T($"os.aetherling_plummet_guide_body_{_page}"), centreX, bodyY, bodyW,
            Look.U32(Look.Body, 0.85f * fade), 0.9f);
        var contentTop = bodyY + (rows * Look.LineStep(0.9f)) + Px(14f);
        var buttonTop = origin.Y + size.Y - Px(38f) - Px(30f);
        var content = new Vector2(origin.X + Px(18f), contentTop);
        var contentSize = new Vector2(size.X - Px(36f), buttonTop - contentTop - Px(12f));

        switch (_page)
        {
            case 0:
                DrawSteer(ctx, dl, content, contentSize, assetRoot, runtime, now, fade);
                break;
            case 1:
                DrawHearts(ctx, dl, content, contentSize, assetRoot, runtime, now, fade);
                break;
            case 2:
                DrawPower(ctx, dl, content, contentSize, assetRoot, runtime, now, fade);
                break;
            default:
                DrawElements(ctx, dl, content, contentSize, assetRoot, attuned, now, fade);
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
        var pressed = ImGui.InvisibleButton("##plummetGuideBack", new Vector2(side, side));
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
            ? (_then is null ? "os.aetherling_plummet_guide_done" : "os.aetherling_game_start")
            : "os.party_intro_next");
        var height = Px(38f);
        var width = size.X - (Px(48f) * 2f);
        var tl = new Vector2(origin.X + ((size.X - width) * 0.5f), origin.Y + size.Y - height - Px(30f));

        ImGui.SetCursorScreenPos(tl);
        var pressed = ImGui.InvisibleButton("##plummetGuideNext", new Vector2(width, height));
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

    /// <summary>A little shaft with two pipes scrolling up on a loop, and the creature sliding across to
    /// the gap each time, with the A and D caps under it.</summary>
    private void DrawSteer(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot,
        PetRuntime? runtime, double now, float fade)
    {
        const float Loop = 3.2f;
        var beat = ctx.ReduceMotion ? 1.2f : (float)((now - _pageShown) % Loop);
        var laneW = MathF.Min(avail.X, Px(260f));
        var laneH = MathF.Min(avail.Y - Px(50f), Px(230f));
        var left = tl.X + ((avail.X - laneW) * 0.5f);
        var top = tl.Y;
        var frame = new Vector2(left, top);
        dl.AddRectFilled(frame, frame + new Vector2(laneW, laneH), Look.U32(new Vector4(0.1f, 0.14f, 0.24f, 0.6f * fade)), Px(12f));
        dl.AddRect(frame, frame + new Vector2(laneW, laneH), Look.U32(Look.Crystal, 0.3f * fade), Px(12f), ImDrawFlags.RoundCornersAll, Px(1.2f));

        dl.PushClipRect(frame, frame + new Vector2(laneW, laneH), true);
        var gapX = beat < Loop * 0.5f ? 0.28f : 0.72f;
        var pipeY = top + laneH - (((beat % (Loop * 0.5f)) / (Loop * 0.5f)) * laneH * 1.2f) + (laneH * 0.1f);
        var pipeH = Px(22f);
        var gapHalf = laneW * 0.13f;
        DrawGuidePipe(ctx, dl, assetRoot, left, left + (gapX * laneW) - gapHalf, pipeY, pipeH, fade, false);
        DrawGuidePipe(ctx, dl, assetRoot, left + (gapX * laneW) + gapHalf, left + laneW, pipeY, pipeH, fade, true);

        var petPx = Px(40f);
        var petX = left + (float.Lerp(0.5f, gapX, Look.EaseInOut(MathF.Min(1f, (beat % (Loop * 0.5f)) / 0.7f))) * laneW);
        var feet = new Vector2(petX, top + (laneH * 0.42f));
        if (runtime is { Ready: true })
        {
            var pose = runtime.Pose;
            pose.FlipX = gapX < 0.5f;
            pose.Scale = ctx.ReduceMotion ? Vector2.One : new Vector2(0.94f, 1.08f);
            runtime.Draw(dl, ctx.Capabilities.Textures, feet, petPx, pose, props: false, alpha: fade);
        }
        else
        {
            dl.AddCircleFilled(feet - new Vector2(0f, petPx * 0.5f), petPx * 0.4f, Look.U32(Look.Crystal, fade), 24);
        }
        dl.PopClipRect();

        var keyY = top + laneH + Px(26f);
        DrawKeyCap(dl, new Vector2(left + (laneW * 0.3f), keyY), "A", fade * (gapX < 0.5f ? 1f : 0.45f));
        DrawKeyCap(dl, new Vector2(left + (laneW * 0.7f), keyY), "D", fade * (gapX > 0.5f ? 1f : 0.45f));
    }

    private static void DrawGuidePipe(OsAppContext ctx, ImDrawListPtr dl, string assetRoot, float left, float right, float y,
        float height, float fade, bool capLeft)
    {
        if (right - left < 4f)
        {
            return;
        }
        var capW = height * 2f;
        var bodyTl = new Vector2(capLeft ? left + (capW * 0.5f) : left, y - (height * 0.43f));
        var bodyBr = new Vector2(capLeft ? right : right - (capW * 0.5f), y + (height * 0.43f));
        if (!PlummetPieces.Run(ctx, dl, assetRoot, "pipe_body", bodyTl, bodyBr, fade))
        {
            PlummetPieces.Block(dl, (bodyTl + bodyBr) * 0.5f, (bodyBr - bodyTl) * 0.5f, PlummetPieces.Pipe, fade, Px(4f));
        }
        var capAt = new Vector2(capLeft ? left + (capW * 0.5f) : right - (capW * 0.5f), y);
        if (!PlummetPieces.Sprite(ctx, dl, assetRoot, "pipe_cap", capAt, height, alpha: fade, flipX: capLeft))
        {
            PlummetPieces.Block(dl, capAt, new Vector2(capW * 0.2f, height * 0.5f), PlummetPieces.Pipe, fade, Px(4f));
        }
    }

    private static void DrawKeyCap(ImDrawListPtr dl, Vector2 centre, string letter, float alpha)
    {
        var side = Px(30f);
        var half = side * 0.5f;
        var tl = centre - new Vector2(half, half);
        var br = centre + new Vector2(half, half);
        dl.AddRectFilled(tl, br, Look.U32(new Vector4(1f, 1f, 1f, 0.1f * alpha)), Px(7f));
        dl.AddRect(tl, br, Look.U32(Look.CrystalPale, 0.6f * alpha), Px(7f), ImDrawFlags.None, Px(1.3f));
        Look.Centred(dl, letter, centre.X, centre.Y - (ImGui.GetTextLineHeight() * 0.5f), Look.U32(Look.CrystalPale, alpha));
    }

    /// <summary>Three hearts, one of them lost when a seagull clips the creature, then the same seagull
    /// passing a whisker away and paying a whoosh: the two things a hazard can do.</summary>
    private void DrawHearts(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot,
        PetRuntime? runtime, double now, float fade)
    {
        const float Loop = 4.4f;
        var beat = ctx.ReduceMotion ? 3.1f : (float)((now - _pageShown) % Loop);
        var centreX = tl.X + (avail.X * 0.5f);
        var heartSize = Px(18f);
        var heartY = tl.Y + Px(10f);
        var lost = beat >= 1.1f;
        for (var i = 0; i < 3; i++)
        {
            var at = new Vector2(centreX + ((i - 1) * (heartSize + Px(10f))), heartY);
            var full = !(i == 2 && lost);
            IconDraw.AddCentered(dl, FontAwesomeIcon.Heart, heartSize, at,
                Look.U32(PlummetPieces.Heart with { W = full ? 1f : 0.22f }, fade));
        }

        var petPx = Px(44f);
        var feet = new Vector2(centreX, heartY + Px(46f) + petPx);
        var bumped = beat >= 1.1f && beat < 1.6f;
        if (runtime is { Ready: true })
        {
            var pose = runtime.Pose;
            if (!ctx.ReduceMotion && bumped)
            {
                var wob = MathF.Sin((beat - 1.1f) * 40f) * 0.12f;
                pose.Scale = new Vector2(1f + wob, 1f - wob);
            }
            runtime.Draw(dl, ctx.Capabilities.Textures, feet, petPx, pose, props: false, alpha: fade);
        }
        var petCentre = feet - new Vector2(0f, petPx * 0.5f);

        // First pass clips the creature; second pass skims it.
        var passOne = beat < 2.2f;
        var passT = passOne ? beat / 1.1f : (beat - 2.2f) / 1.1f;
        var gullY = petCentre.Y + (passOne ? 0f : -(petPx * 0.78f));
        var gullX = centreX - (avail.X * 0.5f) + (Math.Clamp(passT, 0f, 1.2f) * avail.X * 0.85f);
        var gullPx = petPx * 0.9f;
        var gullAt = new Vector2(gullX, gullY);
        var frame = ctx.ReduceMotion ? 0 : (int)(now * 9) % 3;
        if (!PlummetPieces.Sprite(ctx, dl, assetRoot, $"seagull_{frame}", gullAt, gullPx, alpha: fade)
            && !PlummetPieces.Sprite(ctx, dl, assetRoot, "seagull_0", gullAt, gullPx, alpha: fade))
        {
            dl.AddCircleFilled(gullAt, gullPx * 0.35f, Look.U32(PlummetPieces.Cloud, fade), 20);
        }
        if (!passOne && passT > 0.45f && passT < 1.1f)
        {
            var p = (passT - 0.45f) / 0.65f;
            Look.Centred(dl, "+50", centreX + (petPx * 0.9f), petCentre.Y - (petPx * 0.3f) - (p * Px(18f)),
                Look.U32(PlummetPieces.Gold, (1f - p) * fade), 1.2f);
            PlummetPieces.Sprite(ctx, dl, assetRoot, "whoosh_streak", petCentre + new Vector2(petPx * 0.95f, -petPx * 0.1f),
                petPx * 0.36f, alpha: (1f - p) * fade);
        }
        Look.CentredWrapped(dl, Loc.T("os.aetherling_plummet_guide_hearts_tip"), centreX, feet.Y + Px(16f), avail.X - Px(20f),
            Look.U32(Look.Body, 0.9f * fade), 0.85f);
    }

    /// <summary>Crystals falling into the ring, the ring filling, and the aura lighting up around the
    /// creature, with the Space cap named beside it.</summary>
    private void DrawPower(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot,
        PetRuntime? runtime, double now, float fade)
    {
        const float Loop = 4f;
        var beat = ctx.ReduceMotion ? 3f : (float)((now - _pageShown) % Loop);
        var centreX = tl.X + (avail.X * 0.5f);
        var petPx = Px(48f);
        var feet = new Vector2(centreX, tl.Y + Px(24f) + petPx);
        var petCentre = feet - new Vector2(0f, petPx * 0.5f);
        var fill = MathF.Min(1f, beat / 2.6f);
        var fired = beat >= 2.8f;
        var colour = PlummetPieces.ElementColour(AetherlingElement.Wind);

        if (fired)
        {
            var pulse = ctx.ReduceMotion ? 0.5f : Look.Breathe(now, 0.9f);
            if (!PlummetPieces.Sprite(ctx, dl, assetRoot, "aura_wind", petCentre, petPx * (1.9f + (0.1f * pulse)), alpha: 0.85f * fade,
                angle: ctx.ReduceMotion ? 0f : (float)(now * 0.6)))
            {
                Look.Halo(dl, petCentre, petPx * 1.2f, colour, (0.35f + (0.15f * pulse)) * fade, 5);
            }
        }
        if (runtime is { Ready: true })
        {
            var pose = runtime.Pose;
            runtime.Draw(dl, ctx.Capabilities.Textures, feet, petPx, pose, props: false, alpha: fade);
        }

        for (var i = 0; i < 3; i++)
        {
            var t = Math.Clamp((beat - (i * 0.5f)) / 1.2f, 0f, 1f);
            if (t <= 0f || t >= 1f)
            {
                continue;
            }
            var from = new Vector2(centreX + ((i - 1) * petPx * 0.9f), tl.Y - Px(4f));
            var to = new Vector2(centreX - (petPx * 1.4f), feet.Y + Px(40f));
            var at = Vector2.Lerp(from, to, Look.EaseInOut(t));
            if (!PlummetPieces.Sprite(ctx, dl, assetRoot, "crystal", at, Px(24f), alpha: fade))
            {
                GameScene.Crystal(dl, at, Px(9f), Look.Crystal, fade);
            }
        }

        var ringCentre = new Vector2(centreX - (petPx * 1.4f), feet.Y + Px(40f));
        var side = Px(44f);
        dl.AddCircleFilled(ringCentre, side * 0.5f, Look.U32(new Vector4(0f, 0f, 0f, 0.35f * fade)), 32);
        if (!PlummetPieces.Sprite(ctx, dl, assetRoot, "meter_ring", ringCentre, side * 1.08f, alpha: 0.9f * fade))
        {
            dl.AddCircle(ringCentre, side * 0.5f, Look.U32(Look.CrystalPale, 0.35f * fade), 32, Px(2f));
        }
        var shown = fired ? 0f : fill;
        if (shown > 0.01f)
        {
            var from = -MathF.PI * 0.5f;
            dl.PathArcTo(ringCentre, side * 0.44f, from, from + (MathF.Tau * shown), 40);
            dl.PathStroke(Look.U32(colour, 0.95f * fade), ImDrawFlags.None, Px(3.6f));
        }
        var ready = fill >= 1f && !fired;
        if (ready)
        {
            Look.Halo(dl, ringCentre, side * 0.9f, colour, 0.4f * fade, 4);
        }
        dl.AddCircleFilled(ringCentre, side * 0.2f, Look.U32(colour, (ready ? 1f : 0.55f) * fade), 20);

        var keyAt = new Vector2(centreX + (petPx * 0.9f), ringCentre.Y);
        var keyW = Px(96f);
        var keyH = Px(30f);
        var keyTl = keyAt - new Vector2(keyW * 0.5f, keyH * 0.5f);
        var keyAlpha = fade * (ready || fired ? 1f : 0.45f);
        dl.AddRectFilled(keyTl, keyTl + new Vector2(keyW, keyH), Look.U32(new Vector4(1f, 1f, 1f, 0.1f * keyAlpha)), Px(7f));
        dl.AddRect(keyTl, keyTl + new Vector2(keyW, keyH), Look.U32(Look.CrystalPale, 0.6f * keyAlpha), Px(7f), ImDrawFlags.None, Px(1.3f));
        Look.Centred(dl, "Space", keyAt.X, keyAt.Y - (ImGui.GetTextLineHeight() * 0.5f), Look.U32(Look.CrystalPale, keyAlpha));

        Look.CentredWrapped(dl, Loc.T("os.aetherling_plummet_guide_power_tip"), centreX, ringCentre.Y + (side * 0.5f) + Px(16f),
            avail.X - Px(20f), Look.U32(Look.Body, 0.9f * fade), 0.85f);
    }

    /// <summary>The six elements as rows, each with its crystal, its name and the one line of what its
    /// power does in this game; the creature's attuned element carries a pill saying so and a halo,
    /// since that is the only one the run will fire.</summary>
    private static void DrawElements(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot,
        AetherlingElement attuned, double now, float fade)
    {
        var yours = attuned == AetherlingElement.None ? AetherlingElement.Wind : attuned;
        var elements = LumiLinkGame.ElementOrder;
        var rowH = MathF.Min(Px(46f), avail.Y / 6.4f);
        var discR = rowH * 0.36f;
        var left = tl.X + Px(6f);
        var y = tl.Y + Px(4f);
        const float TextScale = 0.88f;
        const float EffectScale = 0.8f;
        var lineH = ImGui.GetTextLineHeight();
        for (var i = 0; i < elements.Length; i++)
        {
            var element = elements[i];
            var mine = element == yours;
            var colour = PlummetPieces.ElementColour(element);
            var centre = new Vector2(left + discR, y + (rowH * 0.5f));
            if (mine)
            {
                var pulse = ctx.ReduceMotion ? 0.5f : Look.Breathe(now, 1.6f);
                dl.AddRectFilled(new Vector2(tl.X, y), new Vector2(tl.X + avail.X, y + rowH),
                    Look.U32(colour, (0.08f + (0.04f * pulse)) * fade), rowH * 0.3f);
                Look.Halo(dl, centre, discR * 1.8f, colour, (0.25f + (0.15f * pulse)) * fade, 4);
            }
            dl.AddCircleFilled(centre, discR, Look.U32(new Vector4(1f, 1f, 1f, (mine ? 0.16f : 0.08f) * fade)), 28);
            dl.AddCircle(centre, discR, Look.U32(colour, (mine ? 0.9f : 0.5f) * fade), 28, mine ? Px(1.8f) : Px(1.2f));
            var icon = ctx.Capabilities.Textures.Get(System.IO.Path.Combine(assetRoot, "crystals", LumiLinkPieces.Elements[i] + ".png"));
            if (icon is { } handle)
            {
                var half = discR * 0.78f;
                dl.AddImage(handle, centre - new Vector2(half), centre + new Vector2(half), Vector2.Zero, Vector2.One,
                    Look.U32(new Vector4(1f, 1f, 1f, (mine ? 1f : 0.75f) * fade)));
            }
            else
            {
                dl.AddCircleFilled(centre, discR * 0.5f, Look.U32(colour, fade), 20);
            }

            var textX = centre.X + discR + Px(12f);
            var name = Loc.T($"os.aetherling_element_{LumiLinkPieces.Elements[i]}");
            var nameY = y + (rowH * 0.5f) - (lineH * TextScale) - Px(1f);
            dl.AddText(ImGui.GetFont(), ImGui.GetFontSize() * TextScale, new Vector2(textX, nameY),
                Look.U32(mine ? Look.CrystalPale : Look.Body, fade), name);
            if (mine)
            {
                var nameW = ImGui.CalcTextSize(name).X * TextScale;
                var tag = Loc.T("os.aetherling_plummet_guide_yours");
                const float TagScale = 0.72f;
                var tagW = (ImGui.CalcTextSize(tag).X * TagScale) + Px(10f);
                var tagH = (lineH * TagScale) + Px(4f);
                var tagTl = new Vector2(textX + nameW + Px(8f), nameY + (((lineH * TextScale) - tagH) * 0.5f));
                dl.AddRectFilled(tagTl, tagTl + new Vector2(tagW, tagH), Look.U32(colour, 0.85f * fade), tagH * 0.5f);
                dl.AddText(ImGui.GetFont(), ImGui.GetFontSize() * TagScale, tagTl + new Vector2(Px(5f), Px(2f)),
                    Look.U32(Look.Void, fade), tag);
            }
            var effect = Loc.T($"os.aetherling_plummet_power_{PlummetPieces.ElementName(element)}");
            dl.AddText(ImGui.GetFont(), ImGui.GetFontSize() * EffectScale, new Vector2(textX, y + (rowH * 0.5f) + Px(1f)),
                Look.U32(Look.Whisper with { W = 0.9f }, fade), effect);
            y += rowH;
        }
    }
}
