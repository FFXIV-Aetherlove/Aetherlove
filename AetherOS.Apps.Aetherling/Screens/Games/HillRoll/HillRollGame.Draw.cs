using System;
using System.Numerics;
using AetherLove.UI;
using AetherOS.PetKit.Engine;
using AetherOS.PetKit.Rendering;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace AetherOS.Apps.Aetherling.Screens.Games.HillRoll;

/// <summary>Every draw call of Hill Roll: the parallax of the world under the wheels and the one it
/// fades into, the rails and their fill with the gaps cut out and the pits drawn in, the upper rails,
/// gates, pickups, hazards, the tutorial's key caps, the cart and the creature, the hearts and the
/// HUD. Sizes follow the camera's metres, so a zoom scales the creature with the world. Every file
/// is fetched by name each frame and every draw keeps a primitive stand-in.</summary>
internal sealed partial class HillRollGame
{
    private const float FarFactor = 0.10f;
    private const float MidFactor = 0.30f;
    private const float NearFactor = 0.60f;
    private const float ColumnMetres = 0.75f;
    private const int ColumnsPerTile = 8;
    private const float TileMetres = ColumnMetres * ColumnsPerTile;

    /// <summary>The creature's drawn height in road metres: the one number every sprite is sized from.</summary>
    private const float PetMetres = 5.5f;

    private void Draw(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float dt)
    {
        var pxPerM = PxPerM(stage);
        var petPx = pxPerM * PetMetres;
        var (baseIdx, overIdx, over) = WorldFade(stage);
        var baseDef = HillRollPieces.Def(baseIdx);
        var overDef = HillRollPieces.Def(overIdx);

        DrawWorldLayers(ctx, dl, stage, baseDef, 1f, pxPerM);
        if (over > 0.005f)
        {
            DrawWorldLayers(ctx, dl, stage, overDef, over, pxPerM);
        }
        DrawRoad(ctx, dl, stage, baseDef, 1f, pxPerM);
        if (over > 0.005f)
        {
            DrawRoad(ctx, dl, stage, overDef, over, pxPerM);
        }
        DrawPits(ctx, dl, stage, petPx);
        DrawSkyUnder(ctx, dl, stage, petPx);
        DrawSpeed(dl, stage);
        DrawGates(ctx, dl, stage, pxPerM);
        DrawUpperRails(ctx, dl, stage, pxPerM);
        DrawPickups(ctx, dl, stage, pxPerM);
        DrawHazards(ctx, dl, stage, pxPerM, petPx);
        DrawCaps(dl, stage);
        DrawSkyOver(ctx, dl, stage, petPx);
        DrawCart(ctx, dl, stage, dt, petPx);
        DrawSwoop(ctx, dl, stage, petPx);
        DrawFx(dl, stage, dt);
        DrawTexts(dl, dt);
        DrawChevrons(dl, stage);
        DrawHud(ctx, dl, stage);
        DrawToast(dl, stage, dt);
        DrawSkyHint(ctx, dl, stage);
    }

    /// <summary>Which world's layers are on screen and how far the next one has faded in. Under reduced
    /// motion the hand-off is a cut at the boundary.</summary>
    private (int Base, int Over, float Alpha) WorldFade(GameStage stage)
    {
        var index = HillRollPieces.WorldIndex(_x);
        var local = HillRollPieces.Local(_x);
        var span = HillRollPieces.FadeBefore + HillRollPieces.FadeAfter;
        if (local >= HillRollPieces.WorldMetres - HillRollPieces.FadeBefore)
        {
            var f = (local - (HillRollPieces.WorldMetres - HillRollPieces.FadeBefore)) / span;
            return (index, index + 1, stage.ReduceMotion ? 0f : f);
        }
        if (local < HillRollPieces.FadeAfter && _x >= HillRollPieces.WorldMetres - HillRollPieces.FadeBefore)
        {
            var f = (HillRollPieces.FadeBefore + local) / span;
            return (index - 1, index, stage.ReduceMotion ? 1f : f);
        }
        return (index, index, 0f);
    }

    private void DrawWorldLayers(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, HillWorldDef def, float alpha, float pxPerM)
    {
        var left = stage.Origin.X;
        var top = stage.Origin.Y;
        var w = stage.Size.X;
        var scroll = _x * pxPerM;
        if (!GameArt.LayerH(ctx, dl, HillRollPieces.Path(stage.AssetRoot, $"bg_{def.Key}_far"), left, w, top, stage.Size.Y,
            scroll * FarFactor, alpha))
        {
            var t = Look.U32(def.SkyTop with { W = alpha });
            var b = Look.U32(def.SkyBottom with { W = alpha });
            dl.AddRectFilledMultiColor(stage.Origin, stage.Origin + stage.Size, t, t, b, b);
            Look.Halo(dl, new Vector2(left + (w * 0.5f), top + (stage.Size.Y * 0.2f)), w * 0.8f, def.Bloom, 0.06f * alpha, 6);
        }
        // Mid and near scale to the stage's width and are pinned by their painted ground lines (56 and
        // 47 percent down their tiles) to a baseline below the road's own, so a dip never opens sky
        // under them; the mid tile's top quarter fades so its edge never shows.
        var baseline = stage.Origin.Y + (stage.Size.Y * 0.80f);
        var midH = MathF.Min(stage.Size.X * 1.5f, (baseline - stage.Origin.Y) / 0.56f);
        GameArt.LayerH(ctx, dl, HillRollPieces.Path(stage.AssetRoot, $"bg_{def.Key}_mid"), left, w, baseline - (midH * 0.56f), midH,
            scroll * MidFactor, alpha, fadeTop: 0.25f);
        if (stage.ReduceMotion)
        {
            return;
        }
        var nearH = stage.Size.X * 0.9f;
        GameArt.LayerH(ctx, dl, HillRollPieces.Path(stage.AssetRoot, $"bg_{def.Key}_near"), left, w, baseline - (nearH * 0.47f), nearH,
            scroll * NearFactor, alpha);
    }

    /// <summary>The rails as a textured strip laid along the surface, the fill tiled beneath in world
    /// space, one column per three quarters of a metre. Columns over a gap are skipped: the pit is drawn
    /// there instead. Stand-in is a gradient strip with a pale rim.</summary>
    private void DrawRoad(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, HillWorldDef def, float alpha, float pxPerM)
    {
        var textures = ctx.Capabilities.Textures;
        var road = textures.Get(HillRollPieces.Path(stage.AssetRoot, $"road_{def.Key}"));
        var fill = textures.Get(HillRollPieces.Path(stage.AssetRoot, $"fill_{def.Key}"));
        var bottomY = stage.Origin.Y + stage.Size.Y + Px(8f);
        var leftWorld = _x - (_anchor * View) - (ColumnMetres * 2f);
        var rightWorld = leftWorld + View + (ColumnMetres * 4f);
        var first = (int)MathF.Floor(leftWorld / ColumnMetres);
        var last = (int)MathF.Ceiling(rightWorld / ColumnMetres);
        var tilePx = TileMetres * pxPerM;
        var thick = pxPerM * 2.2f;
        for (var i = first; i < last; i++)
        {
            var wx0 = i * ColumnMetres;
            var wx1 = wx0 + ColumnMetres;
            if (_track.InGap(wx0 + (ColumnMetres * 0.5f)))
            {
                continue;
            }
            var sx0 = ColumnX(stage, wx0);
            var sx1 = ColumnX(stage, wx1);
            var sy0 = SurfaceY(stage, wx0);
            var sy1 = SurfaceY(stage, wx1);
            if (road is null || fill is null)
            {
                var top = Look.U32(def.HillTop with { W = alpha });
                var bottomC = Look.U32(def.HillBottom with { W = alpha });
                dl.AddRectFilledMultiColor(new Vector2(sx0, MathF.Min(sy0, sy1)), new Vector2(sx1, bottomY), top, top, bottomC, bottomC);
                dl.AddLine(new Vector2(sx0, sy0), new Vector2(sx1, sy1), Look.U32(Look.CrystalPale, 0.4f * alpha), Px(2f));
                continue;
            }
            var column = ((i % ColumnsPerTile) + ColumnsPerTile) % ColumnsPerTile;
            var u0 = column / (float)ColumnsPerTile;
            var u1 = u0 + (1f / ColumnsPerTile);
            // A step's riser falls inside one column: drawn as a straight wall of fill with a pale edge,
            // not as a road strip stretched up the face.
            var riser = MathF.Abs(sy1 - sy0) > thick;
            var fillTop = riser ? MathF.Min(sy0, sy1) : MathF.Max(sy0, sy1) + (thick * 0.4f);
            var fillCol = Look.U32(new Vector4(0.8f, 0.8f, 0.8f, alpha));
            // Rows sit on world heights, not on the screen's bottom edge, so the ground moves with the rails
            // when the camera rises or falls; pinned to the screen, the rails slid over a still texture.
            var drift = (((bottomY - WorldY(stage, 0f)) % tilePx) + tilePx) % tilePx;
            for (var rowBottom = bottomY - drift + tilePx; rowBottom > fillTop; rowBottom -= tilePx)
            {
                var rowTop = rowBottom - tilePx;
                var clippedTop = MathF.Max(rowTop, fillTop);
                var v0 = (clippedTop - rowTop) / tilePx;
                dl.AddImageQuad(fill.Value,
                    new Vector2(sx0, clippedTop), new Vector2(sx1, clippedTop), new Vector2(sx1, rowBottom), new Vector2(sx0, rowBottom),
                    new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, 1f), new Vector2(u0, 1f), fillCol);
            }
            if (riser)
            {
                var edgeX = sy1 < sy0 ? sx1 : sx0;
                dl.AddLine(new Vector2(edgeX, MathF.Min(sy0, sy1)), new Vector2(edgeX, MathF.Max(sy0, sy1)),
                    Look.U32(HillRollPieces.Cream, 0.55f * alpha), Px(2f));
                continue;
            }
            var top0 = sy0 - (thick * 0.1f);
            var top1 = sy1 - (thick * 0.1f);
            dl.AddImageQuad(road.Value,
                new Vector2(sx0, top0), new Vector2(sx1, top1), new Vector2(sx1, top1 + thick), new Vector2(sx0, top0 + thick),
                new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, 1f), new Vector2(u0, 1f), Look.U32(new Vector4(1f, 1f, 1f, alpha)));
        }
    }

    /// <summary>Every gap on screen: the pit stretched from lip to lip down past the stage, and the
    /// broken rails with their warning posts at both lips.</summary>
    private void DrawPits(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float petPx)
    {
        var textures = ctx.Capabilities.Textures;
        var bottomY = stage.Origin.Y + stage.Size.Y + Px(8f);
        foreach (var piece in _track.Pieces)
        {
            if (piece.Kind != PieceKind.Gap)
            {
                continue;
            }
            var left = ColumnX(stage, piece.Start);
            var right = ColumnX(stage, piece.End);
            if (right < stage.Origin.X - petPx || left > stage.Origin.X + stage.Size.X + petPx)
            {
                continue;
            }
            var lipY = WorldY(stage, piece.H0);
            if (textures.Get(HillRollPieces.Path(stage.AssetRoot, "pit")) is { } pit)
            {
                dl.AddImage(pit, new Vector2(left, lipY), new Vector2(right, bottomY), Vector2.Zero, Vector2.One);
            }
            else
            {
                var topC = Look.U32(new Vector4(0.10f, 0.05f, 0.09f, 1f));
                var bottomC = Look.U32(new Vector4(0.45f, 0.18f, 0.12f, 1f));
                dl.AddRectFilledMultiColor(new Vector2(left, lipY), new Vector2(right, bottomY), topC, topC, bottomC, bottomC);
            }
            var lipH = petPx * 0.75f;
            var lipW = lipH * (256f / 192f);
            var lipCentreY = lipY - (lipH * 0.2f);
            if (!HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, "gap_lip_left", new Vector2(left - (lipW * 0.4f), lipCentreY), lipH, width: lipW))
            {
                WarningPost(dl, new Vector2(left, lipY), lipH);
            }
            if (!HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, "gap_lip_right", new Vector2(right + (lipW * 0.4f), lipCentreY), lipH, width: lipW))
            {
                WarningPost(dl, new Vector2(right, lipY), lipH);
            }
        }
    }

    private static void WarningPost(ImDrawListPtr dl, Vector2 foot, float height)
    {
        var w = height * 0.1f;
        var top = foot.Y - (height * 0.7f);
        dl.AddRectFilled(new Vector2(foot.X - (w * 0.5f), top), new Vector2(foot.X + (w * 0.5f), foot.Y), Look.U32(HillRollPieces.Rust));
        for (var y = top; y < foot.Y; y += w * 2f)
        {
            dl.AddRectFilled(new Vector2(foot.X - (w * 0.5f), y), new Vector2(foot.X + (w * 0.5f), MathF.Min(foot.Y, y + w)),
                Look.U32(HillRollPieces.Cream));
        }
    }

    /// <summary>The speed in km/h, large in the earth under the road, pale at base and gold at the
    /// top of a descent. Drawn before the pickups and the cart, so it stays under them.</summary>
    private void DrawSpeed(ImDrawListPtr dl, GameStage stage)
    {
        var kmh = _v * GameScoring.HillRollKmhPerSpeed;
        var over = Math.Clamp((_v - _base) / MathF.Max(1f, _base * (HillRollPieces.CeilingFactor - 1f)), 0f, 1f);
        var colour = Vector4.Lerp(Look.CrystalPale with { W = 0.3f }, Look.Spark with { W = 0.8f }, over);
        var scale = 1.5f + (0.6f * over);
        Look.Centred(dl, $"{kmh:0} km/h", stage.Origin.X + (stage.Size.X * 0.5f),
            stage.Origin.Y + stage.Size.Y - Px(30f) - (ImGui.GetTextLineHeight() * scale), Look.U32(colour), scale);
    }

    private void DrawGates(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float pxPerM)
    {
        var height = pxPerM * 9f;
        var legMetres = height * 0.3f / pxPerM;
        var boundary = MathF.Floor(_x / HillRollPieces.WorldMetres) * HillRollPieces.WorldMetres;
        for (var b = boundary; b <= boundary + HillRollPieces.WorldMetres; b += HillRollPieces.WorldMetres)
        {
            if (b <= 0f || ScreenX(stage, b) is not { } sx)
            {
                continue;
            }
            var def = HillRollPieces.Def(HillRollPieces.WorldIndex(b));
            var ground = MathF.Max(SurfaceY(stage, b - legMetres), SurfaceY(stage, b + legMetres));
            HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, $"gate_{def.Key}", new Vector2(sx, ground - (height * 0.42f)), height);
        }
    }

    /// <summary>Each Fork's upper rail along its span, with its start and end pieces. The stand-in is a
    /// pale timber rail on posts down to the low track.</summary>
    private void DrawUpperRails(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float pxPerM)
    {
        var textures = ctx.Capabilities.Textures;
        var stripH = pxPerM * 3f;
        foreach (var piece in _track.Pieces)
        {
            if (!piece.HasUpper)
            {
                continue;
            }
            var x0 = ColumnX(stage, piece.UpperStart);
            var x1 = ColumnX(stage, piece.UpperEnd);
            if (x1 < stage.Origin.X - stripH || x0 > stage.Origin.X + stage.Size.X + stripH)
            {
                continue;
            }
            var railY = WorldY(stage, piece.UpperHeight);
            var top = railY - (stripH * 0.25f);
            if (textures.Get(HillRollPieces.Path(stage.AssetRoot, "rail_float")) is { } rail)
            {
                var tileW = stripH * 4f;
                for (var x = x0; x < x1; x += tileW)
                {
                    var end = MathF.Min(x1, x + tileW);
                    var u1 = (end - x) / tileW;
                    dl.AddImage(rail, new Vector2(x, top), new Vector2(end, top + stripH), Vector2.Zero, new Vector2(u1, 1f));
                }
                HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, "rail_float_start", new Vector2(x0 - stripH, top + (stripH * 0.5f)), stripH, width: stripH * 2f);
                HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, "rail_float_end", new Vector2(x1 + stripH, top + (stripH * 0.5f)), stripH, width: stripH * 2f);
                continue;
            }
            var wood = Look.U32(HillRollPieces.Timber);
            for (var wx = piece.UpperStart + 2f; wx < piece.UpperEnd; wx += 6f)
            {
                var px = ColumnX(stage, wx);
                dl.AddLine(new Vector2(px, railY), new Vector2(px, SurfaceY(stage, wx)), Look.U32(HillRollPieces.Timber, 0.7f), Px(3f));
            }
            dl.AddRectFilled(new Vector2(x0, railY - Px(3f)), new Vector2(x1, railY + Px(5f)), wood, Px(2f));
            dl.AddLine(new Vector2(x0, railY - Px(3f)), new Vector2(x1, railY - Px(3f)), Look.U32(HillRollPieces.Cream, 0.9f), Px(2f));
        }
    }

    private void DrawPickups(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float pxPerM)
    {
        var size = pxPerM * 0.9f;
        var time = ImGui.GetTime();
        foreach (var c in _crystals)
        {
            if (ScreenX(stage, c.X) is not { } sx)
            {
                continue;
            }
            var at = new Vector2(sx, WorldY(stage, c.Y));
            var alpha = 1f;
            if (c.Kind == CrystalKind.Ember && c.Seen >= 0f)
            {
                alpha = Math.Clamp(EmberBurnSeconds - (_elapsed - c.Seen), 0f, 1f);
            }
            var (name, colour, scale) = c.Kind switch
            {
                CrystalKind.Lantern => ("crystal_lantern", HillRollPieces.Lantern, 1.3f),
                CrystalKind.Ember => ("crystal_ember", HillRollPieces.Ember, 1.3f),
                CrystalKind.Aether => ("crystal_aether", HillRollPieces.AetherGem, 1.5f),
                _ => ("crystal", Look.Crystal, 1f),
            };
            if (!HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, name, at, size * 2.6f * scale, alpha: alpha))
            {
                GameScene.Crystal(dl, at, size * scale, colour, alpha);
            }
        }
        foreach (var ring in _rings)
        {
            if (ScreenX(stage, ring.X) is not { } sx)
            {
                continue;
            }
            var centre = new Vector2(sx, WorldY(stage, ring.Y));
            var pulse = stage.ReduceMotion ? 0.5f : Look.Breathe(time, 1f, ring.X);
            var radius = size * (2.1f + (0.25f * pulse));
            Look.Halo(dl, centre, radius * 2f, Look.Spark, 0.22f + (0.12f * pulse), 4);
            if (!HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, "ring", centre, radius * 2.2f))
            {
                dl.AddCircle(centre, radius, Look.U32(Look.Spark, 0.95f), 26, MathF.Max(1.6f, size * 0.22f));
                IconDraw.AddCentered(dl, FontAwesomeIcon.AngleDoubleRight, size * 1.8f, centre, Look.U32(Look.CrystalPale));
            }
        }
        foreach (var p in _pickups)
        {
            if (ScreenX(stage, p.X) is not { } sx)
            {
                continue;
            }
            var centre = new Vector2(sx, WorldY(stage, p.Y));
            var (file, colour, letter) = p.Kind switch
            {
                PickupKind.Shield => ("shield", HillRollPieces.Shield, "S"),
                PickupKind.Magnet => ("magnet", HillRollPieces.Magnet, "M"),
                _ => ("feather", HillRollPieces.Feather, "F"),
            };
            var pulse = stage.ReduceMotion ? 0.5f : Look.Breathe(time, 1.4f, p.X);
            Look.Halo(dl, centre, size * 3f, colour, 0.22f + (0.1f * pulse), 3);
            if (!HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, file, centre, size * 3.2f))
            {
                dl.AddCircleFilled(centre, size * 1.5f, Look.U32(colour, 0.35f), 18);
                dl.AddCircle(centre, size * 1.5f, Look.U32(colour, 0.9f), 18, MathF.Max(1.2f, size * 0.14f));
                Look.Centred(dl, letter, centre.X, centre.Y - (ImGui.GetTextLineHeight() * 0.45f), Look.U32(Look.CrystalPale), 0.9f);
            }
        }
    }

    private void DrawHazards(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float pxPerM, float petPx)
    {
        var time = ImGui.GetTime();
        foreach (var h in _hazards)
        {
            if (ScreenX(stage, h.X) is not { } sx)
            {
                continue;
            }
            var ground = new Vector2(sx, SurfaceY(stage, h.X));
            switch (h.Kind)
            {
                case HazardKind.Rock:
                    HillRollPieces.DrawRock(ctx, dl, stage.AssetRoot, ground, pxPerM * 1.3f, h.Variant);
                    break;
                case HazardKind.Beam:
                    // The beam's underside sits between a ducked head and a standing one.
                    HillRollPieces.DrawBeam(ctx, dl, stage.AssetRoot, ground, petPx * HillRollPieces.BeamUnderside / 0.55f, h.Variant);
                    break;
                case HazardKind.Stalactite:
                    HillRollPieces.DrawStalactite(ctx, dl, stage.AssetRoot, ground - new Vector2(0f, petPx * HillRollPieces.StalactiteTipHeight), petPx * 1.4f, h.Variant,
                        stage.Origin.Y - Px(4f), HillRollPieces.Def(HillRollPieces.WorldIndex(h.X)));
                    break;
                default:
                    var bob = stage.ReduceMotion ? 0f : MathF.Sin((float)(time * 2.0) + h.X) * Px(3f);
                    HillRollPieces.DrawSpike(ctx, dl, stage.AssetRoot, new Vector2(sx, WorldY(stage, h.Y) + bob), pxPerM * 1.2f, h.Variant);
                    break;
            }
        }
    }

    /// <summary>The tutorial's key caps, floating over the thing they teach until the cart has passed it.</summary>
    private void DrawCaps(ImDrawListPtr dl, GameStage stage)
    {
        var time = ImGui.GetTime();
        foreach (var cap in _caps)
        {
            if (cap.X < _x - 2f || ScreenX(stage, cap.X) is not { } sx)
            {
                continue;
            }
            var bob = stage.ReduceMotion ? 0f : MathF.Sin((float)(time * 3.0)) * Px(3f);
            var at = new Vector2(sx, WorldY(stage, RailAtCap(cap.X) + 8f) + bob);
            if (cap.Key == CapKey.Jump)
            {
                HillRollPieces.JumpKeys(dl, at, 1f);
            }
            else
            {
                HillRollPieces.DuckKeys(dl, at, 1f);
            }
        }
    }

    private float RailAtCap(float x) => _track.At(x) is { Kind: PieceKind.Gap } gap ? gap.H0 : Height(x);

    private void DrawCart(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float dt, float petPx)
    {
        var cartX = CartX(stage);
        var rideY = WorldY(stage, _airY);
        var cartW = petPx * HillRollPieces.CartWidth;
        var time = ImGui.GetTime();
        var alpha = 1f;
        if (_invuln > 0f || _respawning)
        {
            alpha = stage.ReduceMotion ? 0.78f : 0.55f + (0.45f * Look.Breathe(time, 0.7f));
        }

        var ground = WorldY(stage, GroundAt(_x));
        var height = MathF.Max(0f, _airY - GroundAt(_x));
        var shadowScale = 1f / (1f + (height * 0.12f));
        var shadowAt = new Vector2(cartX, ground + Px(2f));
        if (!_track.InGap(_x) && !HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, "cart_shadow", shadowAt, cartW * 0.14f * shadowScale,
            width: cartW * shadowScale, alpha: 0.7f * shadowScale))
        {
            dl.AddCircleFilled(shadowAt, cartW * 0.08f * shadowScale, Look.U32(new Vector4(0f, 0f, 0f, 0.3f * shadowScale)), 20);
        }

        if (Boosting)
        {
            var breathe = stage.ReduceMotion ? 0.5f : Look.Breathe(time, 1.4f);
            var (sin, cos) = MathF.SinCos(_pitch);
            var lift = cartW * 0.22f;
            var glowAt = new Vector2(cartX + (lift * sin), rideY - (lift * cos));
            if (!HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, "cart_glow", glowAt, cartW * 0.9f, alpha: 0.4f + (0.3f * breathe), angle: _pitch))
            {
                Look.Halo(dl, glowAt, cartW * 0.9f, Look.Spark, 0.25f + (0.15f * breathe), 4);
            }
        }

        var pose = new PetPose { Scale = Vector2.One };
        if (_tumble > 0f)
        {
            pose.CellIndex = GameScene.Cell(stage.Manifest, "nap", 0f);
        }
        else if (_ducked)
        {
            pose.CellIndex = GameScene.Cell(stage.Manifest, "idle", 0f);
            pose.Scale = new Vector2(1.2f, 0.55f);
        }
        else if (_air)
        {
            pose.CellIndex = GameScene.Cell(stage.Manifest, "hop", 0.55f);
        }
        else if (_squash > 0f && !stage.ReduceMotion)
        {
            pose.CellIndex = GameScene.Cell(stage.Manifest, "idle", 0f);
            pose.Scale = new Vector2(1.15f, 0.85f);
        }
        else
        {
            _runCyclePhase += dt * MathF.Max(0.4f, _v / MathF.Max(1f, _base));
            pose.CellIndex = GameScene.Cell(stage.Manifest, "idle", _runCyclePhase % 1f);
        }

        // Wheels turn under reduced motion too: they are the speed readout, not decoration.
        var wheelSpin = (_x * PxPerM(stage) / HillRollPieces.WheelRadius(petPx)) % MathF.Tau;
        var petBottom = HillRollPieces.DrawMinecart(ctx, dl, stage.AssetRoot, new Vector2(cartX, rideY), _pitch, petPx, wheelSpin, alpha,
            feet => stage.Runtime.Draw(dl, ctx.Capabilities.Textures, feet, petPx, pose, props: false, alpha: alpha));

        if (_shield)
        {
            var bubbleAt = petBottom - new Vector2(0f, petPx * 0.3f);
            var breathe = stage.ReduceMotion ? 0.5f : Look.Breathe(time, 1.2f);
            if (!HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, "shield_bubble", bubbleAt, petPx * 1.6f, alpha: 0.55f + (0.2f * breathe)))
            {
                dl.AddCircle(bubbleAt, petPx * 0.8f, Look.U32(HillRollPieces.Shield, 0.7f), 32, Px(2f));
            }
        }
        if (_tumble > 0f)
        {
            var dizzyAt = petBottom - new Vector2(0f, petPx * 1.05f);
            if (!HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, "dizzy", dizzyAt, petPx * 0.22f))
            {
                for (var i = 0; i < 3; i++)
                {
                    var a = (float)(time * 3.0) + (i * MathF.Tau / 3f);
                    dl.AddCircleFilled(dizzyAt + new Vector2(MathF.Cos(a) * petPx * 0.25f, MathF.Sin(a) * petPx * 0.08f),
                        Px(3f), Look.U32(Look.Spark), 8);
                }
            }
        }
    }

    private void DrawFx(ImDrawListPtr dl, GameStage stage, float dt)
    {
        _fx.Update(dt);
        if (!_fx.Any)
        {
            return;
        }
        var fxBottom = FxBottom(stage);
        _fx.Draw(dl, fxBottom, stage.Size.Y, behind: true);
        _fx.Draw(dl, fxBottom, stage.Size.Y, behind: false);
    }

    private void DrawTexts(ImDrawListPtr dl, float dt)
    {
        const float Life = 1.2f;
        for (var i = _texts.Count - 1; i >= 0; i--)
        {
            var t = _texts[i] with { Age = _texts[i].Age + dt };
            if (t.Age >= Life)
            {
                _texts.RemoveAt(i);
                continue;
            }
            _texts[i] = t;
            var alpha = t.Age < 0.15f ? t.Age / 0.15f : 1f - ((t.Age - 0.15f) / (Life - 0.15f));
            Look.Centred(dl, t.Text, t.At.X, t.At.Y - (t.Age * Px(30f)), Look.U32(t.Colour, alpha), 0.95f);
        }
    }

    /// <summary>A warning at the right edge for anything about to come on screen, saying what to do
    /// about it (owner, 2026-09-21): an arrow up and forward for a rock, a gap or a riser (jump), an
    /// arrow down for a beam or a stalactite (duck), and a triangle for a thorn puff (do not jump).</summary>
    private void DrawChevrons(ImDrawListPtr dl, GameStage stage)
    {
        var right = stage.Origin.X + stage.Size.X;
        var edgeX = right - Px(18f);
        var lead = _v * 0.9f;
        bool Coming(float x) => ColumnX(stage, x) > right && x - _x <= (View * (1f - _anchor)) + lead;
        foreach (var h in _hazards)
        {
            if (!Coming(h.X))
            {
                continue;
            }
            switch (h.Kind)
            {
                case HazardKind.Rock:
                    WarnArrow(dl, new Vector2(edgeX, SurfaceY(stage, h.X) - Px(28f)), -MathF.PI * 0.25f);
                    break;
                case HazardKind.Beam:
                case HazardKind.Stalactite:
                    WarnArrow(dl, new Vector2(edgeX, SurfaceY(stage, h.X) - Px(28f)), MathF.PI * 0.5f);
                    break;
                default:
                    IconDraw.AddCentered(dl, FontAwesomeIcon.ExclamationTriangle, Px(16f), new Vector2(edgeX, WorldY(stage, h.Y)),
                        Look.U32(HillRollPieces.Danger, 0.95f));
                    break;
            }
        }
        foreach (var piece in _track.Pieces)
        {
            if ((piece.Kind is PieceKind.Gap or PieceKind.StepUp) && Coming(piece.Start))
            {
                WarnArrow(dl, new Vector2(edgeX, WorldY(stage, piece.H0) - Px(28f)), -MathF.PI * 0.25f);
            }
        }
    }

    /// <summary>A round danger badge with a cream arrow pointing along <paramref name="angle"/>
    /// (screen radians, so a negative angle points up).</summary>
    private static void WarnArrow(ImDrawListPtr dl, Vector2 centre, float angle)
    {
        var r = Px(13f);
        dl.AddCircleFilled(centre + new Vector2(0f, Px(2f)), r, Look.U32(new Vector4(0f, 0f, 0f, 0.35f)), 20);
        dl.AddCircleFilled(centre, r, Look.U32(HillRollPieces.Danger, 0.95f), 20);
        dl.AddCircle(centre, r, Look.U32(HillRollPieces.Cream, 0.9f), 20, Px(1.5f));
        var dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        var side = new Vector2(-dir.Y, dir.X);
        var cream = Look.U32(HillRollPieces.Cream);
        dl.AddLine(centre - (dir * r * 0.55f), centre + (dir * r * 0.1f), cream, Px(2.6f));
        dl.AddTriangleFilled(centre + (dir * r * 0.62f), centre + (dir * r * 0.05f) + (side * r * 0.42f),
            centre + (dir * r * 0.05f) - (side * r * 0.42f), cream);
    }

    /// <summary>Score top centre with metres and crystals under it; hearts top right, clear of the mute
    /// chip, with a shield badge beside them while one is held and the timed power's pip beneath.</summary>
    private void DrawHud(OsAppContext ctx, ImDrawListPtr dl, GameStage stage)
    {
        var centreX = stage.Origin.X + (stage.Size.X * 0.5f);
        var top = stage.Origin.Y + Px(10f);
        var h = Look.Pill(dl, Score.ToString("N0"), centreX, top, Boosting ? Look.Spark : Look.Crystal, 0.95f, 1.05f);
        Look.Centred(dl, $"{(int)_x} m  ·  {_crystalCount}", centreX, top + h + Px(2f), Look.U32(Look.Whisper), 0.85f);

        var size = Px(18f);
        var gap = Px(5f);
        var right = stage.Origin.X + stage.Size.X - GamesScreen.CornerReserve;
        var y = stage.Origin.Y + Px(14f) + (size * 0.5f);
        for (var i = 0; i < TotalLives; i++)
        {
            var centre = new Vector2(right - (size * 0.5f) - ((TotalLives - 1 - i) * (size + gap)), y);
            var full = i < _lives;
            if (!HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, full ? "heart_full" : "heart_empty", centre, size))
            {
                IconDraw.AddCentered(dl, FontAwesomeIcon.Heart, size * 0.85f, centre, Look.U32(HillRollPieces.Heart with { W = full ? 1f : 0.25f }));
            }
        }
        var belowY = y + size;
        var pipX = right - Px(11f);
        if (_shield)
        {
            var at = new Vector2(pipX, belowY);
            if (!HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, "shield", at, Px(22f)))
            {
                dl.AddCircle(at, Px(10f), Look.U32(HillRollPieces.Shield), 20, Px(2f));
            }
            pipX -= Px(28f);
        }
        if (_power != HillPower.None)
        {
            var centre = new Vector2(pipX, belowY);
            var radius = Px(11f);
            var colour = _power == HillPower.Feather ? HillRollPieces.Feather : HillRollPieces.Magnet;
            dl.AddCircleFilled(centre, radius, Look.U32(new Vector4(0.01f, 0.015f, 0.03f, 0.55f)), 24);
            dl.PathClear();
            dl.PathArcTo(centre, radius - Px(1.5f), -MathF.PI * 0.5f, (-MathF.PI * 0.5f) + (MathF.Tau * Math.Clamp(_powerLeft / PowerSeconds, 0f, 1f)), 32);
            dl.PathStroke(Look.U32(colour, 0.95f), ImDrawFlags.None, Px(2f));
            var file = _power == HillPower.Feather ? "feather" : "magnet";
            if (!HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, file, centre, radius * 1.2f))
            {
                Look.Centred(dl, _power == HillPower.Feather ? "F" : "M", centre.X, centre.Y - (ImGui.GetTextLineHeight() * 0.4f), Look.U32(colour), 0.8f);
            }
        }
    }

    private void DrawToast(ImDrawListPtr dl, GameStage stage, float dt)
    {
        if (_toast is not { } toast)
        {
            return;
        }
        _toastAge += dt;
        if (_toastAge >= ToastSeconds)
        {
            _toast = null;
            return;
        }
        var alpha = _toastAge < 0.2f ? _toastAge / 0.2f : _toastAge > ToastSeconds - 0.4f ? (ToastSeconds - _toastAge) / 0.4f : 1f;
        var centreX = stage.Origin.X + (stage.Size.X * 0.5f);
        var lineH = ImGui.GetTextLineHeight();
        var toastY = stage.Origin.Y + (stage.Size.Y * 0.22f);
        var toastH = (lineH * 1.05f) + (lineH * 1.05f * 0.56f);
        var toastW = (ImGui.CalcTextSize(toast).X * 1.05f) + (lineH * 1.05f * 1.44f);
        dl.AddRectFilled(new Vector2(centreX - (toastW * 0.5f), toastY), new Vector2(centreX + (toastW * 0.5f), toastY + toastH),
            Look.U32(new Vector4(0.01f, 0.015f, 0.03f, 0.5f * alpha)), toastH * 0.5f);
        Look.Pill(dl, toast, centreX, toastY, _toastColour, alpha, 1.05f);
    }

    /// <summary>The one instruction, written in the sky for the first seconds of the run, then gone.</summary>
    private void DrawSkyHint(OsAppContext ctx, ImDrawListPtr dl, GameStage stage)
    {
        var alpha = _movingTime < 4f ? 1f : 1f - ((_movingTime - 4f) / 1.5f);
        if (alpha <= 0f || stage.Countdown || _respawning)
        {
            return;
        }
        Look.CentredWrapped(dl, ctx.Localize("os.aetherling_game_hillroll_hint"),
            stage.Origin.X + (stage.Size.X * 0.5f), stage.Origin.Y + (stage.Size.Y * 0.14f),
            stage.Size.X - Px(56f), Look.U32(Look.CrystalPale, alpha), 1.02f);
    }
}
