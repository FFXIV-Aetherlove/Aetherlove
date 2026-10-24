using System;
using System.Numerics;
using AetherLove.Services.Localization;
using AetherLove.Shared.Aetherling;
using AetherLove.UI;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.PetKit.Engine;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace AetherOS.Apps.Aetherling.Screens.Games.CrystalCatch;

/// <summary>Crystal Catch's explainer in the Plummet guide's shell: five looping pages. Steer and catch
/// (a miss only breaks the combo), duck and jump with the key caps lighting, hearts and the four
/// regular hazards, the six realm ground strips in a row, and the meter filling to the star and its
/// veil. It carries the action it interrupted, so the last button both closes it and starts the run.</summary>
internal sealed class CrystalCatchGuide
{
    private const int Pages = 5;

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

    public void Draw(OsAppContext ctx, Vector2 origin, Vector2 size, string assetRoot, PetRuntime? runtime,
        AetherlingElement attuned)
    {
        if (!Active)
        {
            return;
        }
        ImGui.SetCursorScreenPos(origin);
        using var layer = ImRaii.Child("##crystalCatchGuide", size, false,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoBackground);
        if (!layer)
        {
            return;
        }
        var dl = ImGui.GetWindowDrawList();
        var now = ImGui.GetTime();
        var fade = ctx.ReduceMotion ? 1f : Look.EaseOut((float)(now - _pageShown) / 0.45f);
        var element = attuned == AetherlingElement.None ? AetherlingElement.Wind : attuned;

        Look.Backdrop(dl, ctx.Theme, origin, size);
        Look.Halo(dl, origin + new Vector2(size.X * 0.5f, size.Y * 0.38f), size.X * 0.7f, Look.Crystal, 0.08f * fade);

        DrawPips(dl, origin, size, now);
        DrawBack(dl, origin);

        var centreX = origin.X + (size.X * 0.5f);
        var titleY = origin.Y + Px(48f);
        Look.Centred(dl, Loc.T($"os.aetherling_crystalcatch_guide_title_{_page}"), centreX, titleY,
            Look.U32(Look.CrystalPale, 0.95f * fade), 1.35f);
        var bodyY = titleY + (ImGui.GetTextLineHeight() * 1.35f) + Px(10f);
        var bodyW = size.X - Px(56f);
        var rows = Look.CentredWrapped(dl, Loc.T($"os.aetherling_crystalcatch_guide_body_{_page}"), centreX, bodyY, bodyW,
            Look.U32(Look.Body, 0.85f * fade), 0.9f);
        var contentTop = bodyY + (rows * Look.LineStep(0.9f)) + Px(14f);
        var buttonTop = origin.Y + size.Y - Px(38f) - Px(30f);
        var content = new Vector2(origin.X + Px(18f), contentTop);
        var contentSize = new Vector2(size.X - Px(36f), buttonTop - contentTop - Px(12f));

        switch (_page)
        {
            case 0:
                DrawCatch(ctx, dl, content, contentSize, assetRoot, runtime, now, fade);
                break;
            case 1:
                DrawVerbs(ctx, dl, content, contentSize, assetRoot, runtime, now, fade);
                break;
            case 2:
                DrawHazards(ctx, dl, content, contentSize, assetRoot, now, fade);
                break;
            case 3:
                DrawRealms(ctx, dl, content, contentSize, assetRoot, now, fade);
                break;
            default:
                DrawStar(ctx, dl, content, contentSize, assetRoot, runtime, element, now, fade);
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
        var pressed = ImGui.InvisibleButton("##crystalCatchGuideBack", new Vector2(side, side));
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
            ? (_then is null ? "os.aetherling_crystalcatch_guide_done" : "os.aetherling_game_start")
            : "os.party_intro_next");
        var height = Px(38f);
        var width = size.X - (Px(48f) * 2f);
        var tl = new Vector2(origin.X + ((size.X - width) * 0.5f), origin.Y + size.Y - height - Px(30f));

        ImGui.SetCursorScreenPos(tl);
        var pressed = ImGui.InvisibleButton("##crystalCatchGuideNext", new Vector2(width, height));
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

    private static (Vector2 TL, float W, float H) Frame(ImDrawListPtr dl, Vector2 tl, Vector2 avail, float fade, float maxH)
    {
        var w = MathF.Min(avail.X, Px(280f));
        var h = MathF.Min(avail.Y, maxH);
        var frame = new Vector2(tl.X + ((avail.X - w) * 0.5f), tl.Y);
        dl.AddRectFilled(frame, frame + new Vector2(w, h), Look.U32(new Vector4(0.1f, 0.12f, 0.22f, 0.6f * fade)), Px(12f));
        dl.AddRect(frame, frame + new Vector2(w, h), Look.U32(Look.Crystal, 0.3f * fade), Px(12f), ImDrawFlags.RoundCornersAll, Px(1.2f));
        return (frame, w, h);
    }

    private static void DrawPetAt(OsAppContext ctx, ImDrawListPtr dl, PetRuntime? runtime, Vector2 feet, float petPx, float fade,
        bool flip, Vector2? scale = null, string? cell = null, float cellFraction = 0f)
    {
        if (runtime is { Ready: true })
        {
            var pose = runtime.Pose;
            pose.FlipX = flip;
            pose.Scale = scale ?? Vector2.One;
            if (cell is not null && runtime.Manifest is { } manifest)
            {
                pose.CellIndex = GameScene.Cell(manifest, cell, cellFraction);
            }
            runtime.Draw(dl, ctx.Capabilities.Textures, feet, petPx, pose, props: false, alpha: fade);
        }
        else
        {
            dl.AddCircleFilled(feet - new Vector2(0f, petPx * 0.5f), petPx * 0.4f, Look.U32(Look.Crystal, fade), 24);
        }
    }

    private static void DrawKeyCap(ImDrawListPtr dl, Vector2 centre, string letter, float alpha, float width = 30f)
    {
        var side = Px(30f);
        var w = Px(width);
        var tl = centre - new Vector2(w * 0.5f, side * 0.5f);
        var br = centre + new Vector2(w * 0.5f, side * 0.5f);
        dl.AddRectFilled(tl, br, Look.U32(new Vector4(1f, 1f, 1f, 0.1f * alpha)), Px(7f));
        dl.AddRect(tl, br, Look.U32(Look.CrystalPale, 0.6f * alpha), Px(7f), ImDrawFlags.None, Px(1.3f));
        Look.Centred(dl, letter, centre.X, centre.Y - (ImGui.GetTextLineHeight() * 0.5f), Look.U32(Look.CrystalPale, alpha));
    }

    private static void DrawCrystal(OsAppContext ctx, ImDrawListPtr dl, string assetRoot, Vector2 at, float size, int element, float alpha)
    {
        var def = Elements.All[Math.Clamp(element, 0, Elements.All.Count - 1)];
        if (!CrystalCatchPieces.Sprite(ctx, dl, assetRoot, $"crystal_{def.Key}", at, size, alpha: alpha))
        {
            GameScene.Crystal(dl, at, size * 0.5f, def.Accent, alpha);
        }
    }

    /// <summary>Crystals falling into the creature's mouth, and one drifting past it: the combo count
    /// climbs on a catch and drops to nothing on the miss, while the hearts stay whole.</summary>
    private void DrawCatch(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot,
        PetRuntime? runtime, double now, float fade)
    {
        const float Loop = 4f;
        var beat = ctx.ReduceMotion ? 1.2f : (float)((now - _pageShown) % Loop);
        var (frame, w, h) = Frame(dl, tl, avail, fade, Px(230f));
        dl.PushClipRect(frame, frame + new Vector2(w, h), true);
        var floor = frame.Y + (h * 0.82f);
        dl.AddRectFilled(new Vector2(frame.X, floor), frame + new Vector2(w, h), Look.U32(CrystalCatchPieces.Ground(Realm.Shrine), 0.8f * fade), Px(12f), ImDrawFlags.RoundCornersBottom);
        var petPx = Px(52f);
        var petX = frame.X + (w * 0.4f);
        for (var i = 0; i < 3; i++)
        {
            var t = ((beat / Loop) + (i * 0.33f)) % 1f;
            var x = i == 2 ? frame.X + (w * 0.78f) : petX;
            var y = frame.Y + (t * h * 0.85f);
            if (i != 2 && y > floor - (petPx * 0.9f))
            {
                continue;
            }
            DrawCrystal(ctx, dl, assetRoot, new Vector2(x, y), Px(22f), i * 2, fade);
        }
        DrawPetAt(ctx, dl, runtime, new Vector2(petX, floor), petPx, fade, false);
        var caught = beat > 1f && beat < 2.3f;
        var missed = beat >= 2.3f && beat < 3.4f;
        var label = caught ? "+10" : missed ? Loc.T("os.aetherling_crystalcatch_guide_miss") : null;
        if (label is not null)
        {
            Look.Centred(dl, label, petX + (caught ? 0f : w * 0.38f), floor - (petPx * 1.3f),
                Look.U32(caught ? CrystalCatchPieces.Gold : Look.Whisper, fade), 0.95f);
        }
        dl.PopClipRect();

        var keyY = frame.Y + h + Px(24f);
        DrawKeyCap(dl, new Vector2(frame.X + (w * 0.35f), keyY), "A", fade * 0.7f);
        DrawKeyCap(dl, new Vector2(frame.X + (w * 0.65f), keyY), "D", fade * 0.7f);
    }

    /// <summary>A bird crossing at head height while the creature ducks, then a boulder rolling under it
    /// while it jumps, the S and Space caps lighting with each.</summary>
    private void DrawVerbs(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot,
        PetRuntime? runtime, double now, float fade)
    {
        const float Loop = 4.4f;
        var beat = ctx.ReduceMotion ? 1.1f : (float)((now - _pageShown) % Loop);
        var (frame, w, h) = Frame(dl, tl, avail, fade, Px(230f));
        dl.PushClipRect(frame, frame + new Vector2(w, h), true);
        var floor = frame.Y + (h * 0.82f);
        dl.AddRectFilled(new Vector2(frame.X, floor), frame + new Vector2(w, h), Look.U32(CrystalCatchPieces.Ground(Realm.Earth), 0.8f * fade), Px(12f), ImDrawFlags.RoundCornersBottom);
        var petPx = Px(52f);
        var petX = frame.X + (w * 0.5f);
        var half = beat < Loop * 0.5f;
        var p = (beat % (Loop * 0.5f)) / (Loop * 0.5f);
        var x = frame.X + (w * (1.1f - (p * 1.2f)));
        if (half)
        {
            var ducking = p is > 0.25f and < 0.75f;
            var at = new Vector2(x, floor - (petPx * 0.78f));
            if (!CrystalCatchPieces.Sprite(ctx, dl, assetRoot, $"flyer_{((int)(now * 8.0)) % 3}", at, petPx * 0.55f, alpha: fade, flipX: true))
            {
                GameScene.Puff(dl, at, petPx * 0.25f, fade);
            }
            DrawPetAt(ctx, dl, runtime, new Vector2(petX, floor), petPx, fade, false,
                ducking ? new Vector2(1.25f, 0.6f) : Vector2.One);
        }
        else
        {
            var jumping = p is > 0.3f and < 0.7f;
            var jumpY = jumping ? MathF.Sin((p - 0.3f) / 0.4f * MathF.PI) * petPx * 1.1f : 0f;
            var at = new Vector2(x, floor - (petPx * 0.32f));
            if (!CrystalCatchPieces.Sprite(ctx, dl, assetRoot, "boulder", at, petPx * 0.7f, alpha: fade, angle: -p * 12f))
            {
                dl.AddCircleFilled(at, petPx * 0.32f, Look.U32(CrystalCatchPieces.Dark(Realm.Earth), fade), 20);
            }
            DrawPetAt(ctx, dl, runtime, new Vector2(petX, floor - jumpY), petPx, fade, false, null, jumping ? "hop" : null,
                jumping ? (p - 0.3f) / 0.4f : 0f);
        }
        dl.PopClipRect();

        var keyY = frame.Y + h + Px(24f);
        DrawKeyCap(dl, new Vector2(frame.X + (w * 0.3f), keyY), "S", fade * (half ? 1f : 0.45f));
        DrawKeyCap(dl, new Vector2(frame.X + (w * 0.68f), keyY), "Space", fade * (half ? 0.45f : 1f), 70f);
    }

    /// <summary>Three hearts over the four regular hazards in a row, each named, and the line that a
    /// missed crystal costs nothing but the combo.</summary>
    private void DrawHazards(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot,
        double now, float fade)
    {
        var centreX = tl.X + (avail.X * 0.5f);
        var heartSize = Px(22f);
        var y = tl.Y + Px(6f);
        var lost = !ctx.ReduceMotion && ((now - _pageShown) % 3.0) > 1.6;
        for (var i = 0; i < 3; i++)
        {
            var centre = new Vector2(centreX + ((i - 1) * (heartSize + Px(10f))), y + (heartSize * 0.5f));
            var full = i < (lost ? 2 : 3);
            var name = full ? "heart_full" : "heart_empty";
            if (!CrystalCatchPieces.Sprite(ctx, dl, assetRoot, name, centre, heartSize, alpha: fade * (full ? 1f : 0.6f)))
            {
                IconDraw.AddCentered(dl, FontAwesomeIcon.Heart, heartSize, centre,
                    Look.U32(CrystalCatchPieces.Heart with { W = full ? 1f : 0.22f }, fade));
            }
        }
        y += heartSize + Px(22f);

        string[] names = ["puff", "bomb", "urchin", "flyer"];
        var cell = MathF.Min(Px(64f), avail.X / 4.4f);
        var startX = centreX - (cell * 1.5f);
        for (var i = 0; i < names.Length; i++)
        {
            var at = new Vector2(startX + (i * cell), y + (cell * 0.45f));
            var file = names[i] == "flyer" ? "flyer_1" : names[i] == "puff" ? "puff_0" : names[i] == "bomb" ? "bomb_0" : "urchin";
            if (!CrystalCatchPieces.Sprite(ctx, dl, assetRoot, file, at, cell * 0.7f, alpha: fade))
            {
                switch (names[i])
                {
                    case "puff":
                    case "flyer":
                        GameScene.Puff(dl, at, cell * 0.3f, fade);
                        break;
                    default:
                        dl.AddCircleFilled(at, cell * 0.3f, Look.U32(CrystalCatchPieces.Soot, fade), 18);
                        break;
                }
            }
            Look.Centred(dl, Loc.T($"os.aetherling_crystalcatch_guide_hazard_{names[i]}"), at.X, y + (cell * 0.95f),
                Look.U32(Look.Whisper, fade), 0.78f);
        }
        y += cell * 1.3f + Px(16f);
        Look.CentredWrapped(dl, Loc.T("os.aetherling_crystalcatch_guide_hearts_tip"), centreX, y, avail.X - Px(20f),
            Look.U32(Look.Body, 0.9f * fade), 0.85f);
    }

    /// <summary>The six realms as a row of ground swatches in run order, each named, the current one
    /// glowing in turn.</summary>
    private void DrawRealms(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot,
        double now, float fade)
    {
        var realms = CrystalCatchPieces.Cycle;
        var rowH = MathF.Min(Px(40f), avail.Y / 6.6f);
        var lit = ctx.ReduceMotion ? 0 : (int)((now - _pageShown) / 1.2) % realms.Length;
        var y = tl.Y + Px(4f);
        var left = tl.X + Px(8f);
        var swatchW = Px(64f);
        var lineH = ImGui.GetTextLineHeight();
        for (var i = 0; i < realms.Length; i++)
        {
            var realm = realms[i];
            var hue = CrystalCatchPieces.Hue(realm);
            var mine = i == lit;
            if (mine)
            {
                dl.AddRectFilled(new Vector2(tl.X, y), new Vector2(tl.X + avail.X, y + rowH), Look.U32(hue, 0.1f * fade), rowH * 0.3f);
            }
            var swTl = new Vector2(left, y + Px(5f));
            var swBr = new Vector2(left + swatchW, y + rowH - Px(5f));
            var path = CrystalCatchPieces.Path(assetRoot, $"bg_{CrystalCatchPieces.Key(realm)}_far");
            if (ctx.Capabilities.Textures.Get(path) is { } handle)
            {
                dl.AddImage(handle, swTl, swBr, new Vector2(0.2f, 0.3f), new Vector2(0.8f, 0.7f), Look.U32(new Vector4(1f, 1f, 1f, fade)));
            }
            else
            {
                var t = Look.U32(CrystalCatchPieces.SkyTop(realm) with { W = fade });
                var b = Look.U32(CrystalCatchPieces.SkyBottom(realm) with { W = fade });
                dl.AddRectFilledMultiColor(swTl, swBr, t, t, b, b);
            }
            dl.AddRect(swTl, swBr, Look.U32(hue, (mine ? 0.9f : 0.4f) * fade), Px(4f), ImDrawFlags.RoundCornersAll, Px(1.2f));
            var textX = left + swatchW + Px(12f);
            dl.AddText(ImGui.GetFont(), ImGui.GetFontSize() * 0.9f, new Vector2(textX, y + ((rowH - (lineH * 0.9f)) * 0.5f)),
                Look.U32(mine ? Look.CrystalPale : Look.Body, fade),
                Loc.T($"os.aetherling_crystalcatch_realm_{CrystalCatchPieces.Key(realm)}"));
            y += rowH;
        }
        Look.CentredWrapped(dl, Loc.T("os.aetherling_crystalcatch_guide_realms_tip"), tl.X + (avail.X * 0.5f), y + Px(8f),
            avail.X - Px(20f), Look.U32(Look.Body, 0.9f * fade), 0.85f);
    }

    /// <summary>The meter filling, the star descending onto the creature, and the veil lighting the
    /// frame in the creature's own element.</summary>
    private void DrawStar(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, Vector2 avail, string assetRoot,
        PetRuntime? runtime, AetherlingElement element, double now, float fade)
    {
        const float Loop = 5f;
        var beat = ctx.ReduceMotion ? 3.4f : (float)((now - _pageShown) % Loop);
        var colour = CrystalCatchPieces.ElementColour(element);
        var (frame, w, h) = Frame(dl, tl, avail, fade, Px(230f));
        dl.PushClipRect(frame, frame + new Vector2(w, h), true);
        var veil = Math.Clamp((beat - 3f) / 0.6f, 0f, 1f);
        if (veil > 0f)
        {
            dl.AddRectFilled(frame, frame + new Vector2(w, h), Look.U32(colour, 0.25f * veil * fade), Px(12f));
            Look.Halo(dl, frame + new Vector2(w * 0.5f, h * 0.2f), w * 0.6f, colour, 0.3f * veil * fade, 5);
        }
        var floor = frame.Y + (h * 0.82f);
        dl.AddRectFilled(new Vector2(frame.X, floor), frame + new Vector2(w, h),
            Look.U32(CrystalCatchPieces.Ground(CrystalCatchPieces.ForElement(element)), 0.8f * fade), Px(12f), ImDrawFlags.RoundCornersBottom);
        var petPx = Px(52f);
        var petX = frame.X + (w * 0.5f);
        var fill = Math.Clamp(beat / 2.4f, 0f, 1f);
        if (beat >= 2.4f && beat < 3.1f)
        {
            var p = (beat - 2.4f) / 0.7f;
            var at = new Vector2(petX, frame.Y + (p * (floor - petPx * 0.7f - frame.Y)));
            Look.Halo(dl, at, petPx * 0.7f, colour, 0.35f * fade, 4);
            if (!CrystalCatchPieces.Sprite(ctx, dl, assetRoot, $"attune_{CrystalCatchPieces.ElementKey(element)}", at, petPx * 0.7f, alpha: fade))
            {
                GameScene.Crystal(dl, at, petPx * 0.35f, colour, fade);
            }
        }
        if (veil > 0f)
        {
            GameArt.Sprite(ctx, dl, CrystalCatchPieces.PlummetPath(assetRoot, $"aura_{CrystalCatchPieces.ElementKey(element)}"),
                new Vector2(petX, floor - (petPx * 0.5f)), petPx * 1.6f, alpha: 0.85f * veil * fade, angle: (float)(now * 0.8));
        }
        DrawPetAt(ctx, dl, runtime, new Vector2(petX, floor), petPx, fade, false);
        dl.PopClipRect();

        var meterW = Px(120f);
        var meterH = Px(22f);
        var centre = new Vector2(frame.X + (w * 0.5f), frame.Y + h + Px(24f));
        var mtl = centre - new Vector2(meterW * 0.5f, meterH * 0.5f);
        dl.AddRectFilled(mtl, mtl + new Vector2(meterW, meterH), Look.U32(new Vector4(1f, 1f, 1f, 0.1f * fade)), meterH * 0.5f);
        if (fill > 0.01f)
        {
            dl.AddRectFilled(mtl, mtl + new Vector2(meterW * fill, meterH), Look.U32(colour, 0.9f * fade), meterH * 0.5f);
        }
        dl.AddRect(mtl, mtl + new Vector2(meterW, meterH), Look.U32(fill >= 1f ? colour : Look.CrystalPale, 0.7f * fade), meterH * 0.5f,
            ImDrawFlags.None, Px(1.4f));
        Look.CentredWrapped(dl, Loc.T("os.aetherling_crystalcatch_guide_star_tip"), centre.X, centre.Y + meterH + Px(8f),
            avail.X - Px(20f), Look.U32(Look.Body, 0.9f * fade), 0.85f);
    }
}
