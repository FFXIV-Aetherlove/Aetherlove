using System;
using System.Numerics;
using AetherLove.Services.Localization;
using AetherLove.Shared.Aetherling;
using AetherOS.PetKit.Engine;
using AetherOS.PetKit.Rendering;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.Aetherling.Screens.Games.CrystalCatch;

/// <summary>The drawing half: the still realm layers, every piece by name with its
/// stand-in, the creature with its aura and shield, then the HUD, the meter, the toasts and the tally.</summary>
internal sealed partial class CrystalCatchGame
{
    private void Draw(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float petPx, float dt)
    {
        var root = stage.AssetRoot;
        var fade = Math.Clamp(_fadeT / CrystalCatchPieces.FadeSeconds, 0f, 1f);
        var time = ImGui.GetTime();

        dl.PushClipRect(stage.Origin, stage.Origin + stage.Size, true);

        DrawSkyLayer(ctx, dl, stage, "far", fade, sky: true);
        DrawSkyLayer(ctx, dl, stage, "mid", fade, sky: false);
        if (_nuisance == Nuisance.Sandstorm && _nuisanceLeft > 0f)
        {
            var dim = 0.35f * MathF.Min(1f, _nuisanceLeft);
            dl.AddRectFilled(stage.Origin, stage.Origin + stage.Size, Look.U32(new Vector4(0.6f, 0.45f, 0.25f, dim)));
            CrystalCatchPieces.Overlay(ctx, dl, root, "sandstorm", stage, _overlayDrift * 1.5f, dim);
        }
        if (!stage.ReduceMotion)
        {
            DrawSkyLayer(ctx, dl, stage, "near", fade, sky: false);
        }
        if (_bonusVeil > 0f)
        {
            CrystalCatchPieces.Layer(ctx, dl, root, $"veil_{CrystalCatchPieces.ElementKey(_element)}", stage, _bonusVeil);
            Look.Halo(dl, new Vector2(stage.Origin.X + (stage.Size.X * 0.5f), stage.Origin.Y + (stage.Size.Y * 0.15f)),
                stage.Size.X * 0.9f, CrystalCatchPieces.ElementColour(_element), 0.12f * _bonusVeil, 6);
        }
        if (_nuisance == Nuisance.EmberRain && _nuisanceLeft > 0f)
        {
            var warm = 0.3f * MathF.Min(1f, _nuisanceLeft);
            dl.AddRectFilled(stage.Origin, stage.Origin + stage.Size, Look.U32(new Vector4(0.9f, 0.4f, 0.1f, warm * 0.3f)));
            CrystalCatchPieces.Overlay(ctx, dl, root, "ember_rain", stage, _overlayDrift, warm);
        }
        Look.Motes(dl, stage.Origin, stage.Size, 14, CrystalCatchPieces.Hue(_shown), 0.3f, time, stage.ReduceMotion);

        DrawGround(ctx, dl, stage, fade);
        DrawPatches(ctx, dl, stage, petPx);
        DrawMarks(ctx, dl, stage, petPx, time);
        DrawItems(ctx, dl, stage, petPx, time);
        DrawCrossers(ctx, dl, stage, petPx, time);
        DrawRollers(ctx, dl, stage, petPx, time);
        DrawStrikes(ctx, dl, stage, petPx, time);
        DrawNuisance(ctx, dl, stage, petPx, time);
        DrawPet(ctx, dl, stage, petPx, dt, time);
        DrawForeground(ctx, dl, stage, fade);
        DrawArcs(ctx, dl, stage, petPx);
        DrawFx(dl, stage, dt);
        if (_nuisance == Nuisance.Static && _nuisanceLeft > 0f)
        {
            CrystalCatchPieces.Overlay(ctx, dl, root, "static", stage, new Vector2((float)(time * 700.0), (float)(time * 900.0)), 0.5f);
        }
        DrawTexts(dl, dt);
        DrawHud(ctx, dl, stage, petPx, dt, time);

        dl.PopClipRect();
    }

    private void DrawSkyLayer(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, string layer, float fade, bool sky)
    {
        var root = stage.AssetRoot;
        if (fade < 1f)
        {
            if (!CrystalCatchPieces.Layer(ctx, dl, root, $"bg_{CrystalCatchPieces.Key(_prevShown)}_{layer}", stage, 1f) && sky)
            {
                DrawSkyStandIn(dl, stage, _prevShown, 1f);
            }
        }
        if (!CrystalCatchPieces.Layer(ctx, dl, root, $"bg_{CrystalCatchPieces.Key(_shown)}_{layer}", stage, fade) && sky)
        {
            DrawSkyStandIn(dl, stage, _shown, fade);
        }
    }

    private static void DrawSkyStandIn(ImDrawListPtr dl, GameStage stage, Realm realm, float alpha)
    {
        var t = Look.U32(CrystalCatchPieces.SkyTop(realm) with { W = alpha });
        var b = Look.U32(CrystalCatchPieces.SkyBottom(realm) with { W = alpha });
        dl.AddRectFilledMultiColor(stage.Origin, stage.Origin + stage.Size, t, t, b, b);
        Look.Halo(dl, new Vector2(stage.Origin.X + (stage.Size.X * 0.5f), stage.Origin.Y + (stage.Size.Y * 0.2f)),
            stage.Size.X * 0.8f, CrystalCatchPieces.Hue(realm), 0.06f * alpha, 6);
    }

    private void DrawGround(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float fade)
    {
        var root = stage.AssetRoot;
        var groundH = GroundHeight(stage);
        var top = stage.Origin.Y + stage.Size.Y - groundH;
        if (fade < 1f)
        {
            if (!CrystalCatchPieces.BottomStrip(ctx, dl, root, $"ground_{CrystalCatchPieces.Key(_prevShown)}", stage,
                    CrystalCatchPieces.GroundHeightFraction, 1f))
            {
                DrawGroundStandIn(dl, stage, _prevShown, top, 1f);
            }
        }
        if (!CrystalCatchPieces.BottomStrip(ctx, dl, root, $"ground_{CrystalCatchPieces.Key(_shown)}", stage,
                CrystalCatchPieces.GroundHeightFraction, fade))
        {
            DrawGroundStandIn(dl, stage, _shown, top, fade);
        }
    }

    private static void DrawGroundStandIn(ImDrawListPtr dl, GameStage stage, Realm realm, float top, float alpha)
    {
        var colour = CrystalCatchPieces.Ground(realm);
        var floor = FloorY(stage);
        dl.AddRectFilled(new Vector2(stage.Origin.X, top), stage.Origin + stage.Size, Look.U32(colour, alpha));
        dl.AddRectFilled(new Vector2(stage.Origin.X, top), new Vector2(stage.Origin.X + stage.Size.X, floor),
            Look.U32(Vector4.Lerp(colour, new Vector4(1f, 1f, 1f, 1f), 0.25f), alpha));
    }

    private void DrawForeground(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float fade)
    {
        var root = stage.AssetRoot;
        if (fade < 1f)
        {
            CrystalCatchPieces.BottomStrip(ctx, dl, root, $"fg_{CrystalCatchPieces.Key(_prevShown)}", stage,
                CrystalCatchPieces.ForegroundHeightFraction, 1f);
        }
        CrystalCatchPieces.BottomStrip(ctx, dl, root, $"fg_{CrystalCatchPieces.Key(_shown)}", stage,
            CrystalCatchPieces.ForegroundHeightFraction, fade);
    }

    private void DrawPatches(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float petPx)
    {
        var floor = FloorY(stage);
        foreach (var patch in _patches)
        {
            var alpha = patch.Age > 7f ? 8f - patch.Age : 1f;
            var centre = new Vector2(stage.Origin.X + (patch.X01 * stage.Size.X), floor - (petPx * 0.04f));
            var width = patch.Half01 * 2f * stage.Size.X;
            if (!CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot, "ice_patch", centre, width * 0.25f, width, alpha: alpha))
            {
                var half = new Vector2(width * 0.5f, petPx * 0.05f);
                dl.AddRectFilled(centre - half, centre + half, Look.U32(new Vector4(0.75f, 0.92f, 1f, 0.7f * alpha)), half.Y);
            }
        }
    }

    /// <summary>Ground telegraphs: the shadow under a rock or meteor and the ring under a coming strike.</summary>
    private void DrawMarks(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float petPx, double time)
    {
        var floor = FloorY(stage);
        var pulse = stage.ReduceMotion ? 0.5f : Look.Breathe(time, 0.5f);
        foreach (var item in _items)
        {
            if (item.Kind is not (FallKind.Rock or FallKind.Meteor) || item.LandX01 < 0f)
            {
                continue;
            }
            var at = new Vector2(stage.Origin.X + (item.LandX01 * stage.Size.X), floor - (petPx * 0.04f));
            var w = petPx * (0.5f + (0.3f * Math.Clamp(item.Y01, 0f, 1f)));
            if (!CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot, "shadow_mark", at, w * 0.33f, w, alpha: 0.6f + (0.3f * pulse)))
            {
                CrystalCatchPieces.Ellipse(dl, at, new Vector2(w * 0.5f, w * 0.16f), Look.U32(new Vector4(0f, 0f, 0f, 0.35f + (0.2f * pulse))), filled: true);
            }
        }
        foreach (var strike in _strikes)
        {
            if (strike.Age >= 0.8f)
            {
                continue;
            }
            var at = new Vector2(stage.Origin.X + (strike.X01 * stage.Size.X), floor - (petPx * 0.04f));
            var w = petPx * (0.5f + (0.5f * (strike.Age / 0.8f)));
            var colour = CrystalCatchPieces.ElementColour(AetherlingElement.Lightning);
            if (!CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot, "strike_mark", at, w * 0.33f, w, alpha: 0.5f + (0.5f * pulse)))
            {
                CrystalCatchPieces.Ellipse(dl, at, new Vector2(w * 0.5f, w * 0.16f), Look.U32(colour, 0.6f + (0.4f * pulse)), filled: false, thickness: Px(2f));
            }
        }
        foreach (var cue in _cues)
        {
            var at = new Vector2(stage.Origin.X + (cue.X01 * stage.Size.X), stage.Origin.Y + (petPx * 0.15f));
            var p = Math.Clamp(cue.Age / CueSeconds, 0f, 1f);
            if (cue.Kind == CueKind.Drip)
            {
                var h = petPx * (0.12f + (0.2f * p));
                if (!CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot, "drip", at + new Vector2(0f, h * 0.5f), h))
                {
                    dl.AddCircleFilled(at + new Vector2(0f, h * 0.5f), h * 0.4f, Look.U32(CrystalCatchPieces.Hue(Realm.Water), 0.9f), 16);
                }
            }
            else
            {
                var s = petPx * (0.25f + (0.2f * pulse));
                if (!CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot, "shimmer", at, s, alpha: 0.5f + (0.5f * pulse)))
                {
                    Look.Halo(dl, at, s, Look.CrystalPale, 0.5f + (0.4f * pulse), 3);
                }
            }
        }
    }

    private void DrawItems(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float petPx, double time)
    {
        var root = stage.AssetRoot;
        foreach (var item in _items)
        {
            var at = ItemScreen(stage, petPx, item);
            var accent = Elements.All[Math.Clamp(item.Element, 0, Elements.All.Count - 1)].Accent;
            var key = Elements.All[Math.Clamp(item.Element, 0, Elements.All.Count - 1)].Key;
            if (!Catchable(item.Kind))
            {
                var half = ItemHalf(petPx, item.Kind);
                CrystalCatchPieces.DangerGlow(dl, at, MathF.Max(half.X, half.Y) * 2.2f, time, stage.ReduceMotion);
            }
            switch (item.Kind)
            {
                case FallKind.Crystal:
                case FallKind.Shard:
                    var size = item.Kind == FallKind.Shard ? petPx * 0.22f : petPx * 0.36f;
                    if (item.Vy01 > 0.2f && item.Hold <= 0f && !stage.ReduceMotion)
                    {
                        CrystalCatchPieces.Sprite(ctx, dl, root, "crystal_trail", at - new Vector2(0f, size * 0.8f), size * 1.4f,
                            alpha: 0.45f, tint: accent);
                    }
                    if (item.Hold > 0f)
                    {
                        Look.Halo(dl, at, size * 1.4f, Look.CrystalPale, 0.3f, 3);
                    }
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, $"crystal_{key}", at, size))
                    {
                        GameScene.Crystal(dl, at, size * 0.5f, accent);
                    }
                    break;
                case FallKind.Prism:
                    Look.Halo(dl, at, petPx * 0.7f, Look.Spark, 0.2f, 3);
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, "prism", at, petPx * 0.5f))
                    {
                        GameScene.Crystal(dl, at, petPx * 0.3f, Look.Spark);
                    }
                    break;
                case FallKind.Attune:
                    var starColour = CrystalCatchPieces.ElementColour(_element);
                    var pulse = stage.ReduceMotion ? 0.5f : Look.Breathe(time, 0.9f);
                    Look.Halo(dl, at, petPx * (1.1f + (0.2f * pulse)), starColour, 0.35f, 5);
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, $"attune_{CrystalCatchPieces.ElementKey(_element)}", at, petPx * 0.9f,
                            angle: stage.ReduceMotion ? 0f : (float)(time * 0.6)))
                    {
                        GameScene.Crystal(dl, at, petPx * 0.45f, starColour);
                    }
                    break;
                case FallKind.Cluster:
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, "cluster", at, petPx * 0.45f, tint: accent))
                    {
                        GameScene.Crystal(dl, at, petPx * 0.28f, accent);
                    }
                    break;
                case FallKind.Bubble:
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, $"crystal_{key}", at, petPx * 0.28f))
                    {
                        GameScene.Crystal(dl, at, petPx * 0.14f, accent);
                    }
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, "bubble", at, petPx * 0.5f))
                    {
                        dl.AddCircle(at, petPx * 0.25f, Look.U32(Look.CrystalPale, 0.7f), 24, Px(1.5f));
                    }
                    break;
                case FallKind.Geode:
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, "geode", at, petPx * 0.45f))
                    {
                        dl.AddCircleFilled(at, petPx * 0.22f, Look.U32(CrystalCatchPieces.Grey), 20);
                    }
                    break;
                case FallKind.Dandelion:
                    var frame = ((int)(item.Age * 3f)) % 2;
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, $"dandelion_{frame}", at, petPx * 0.3f))
                    {
                        dl.AddCircleFilled(at, petPx * 0.12f, Look.U32(Look.CrystalPale, 0.8f), 16);
                    }
                    break;
                case FallKind.Nugget:
                    Look.Halo(dl, at, petPx * 0.45f, CrystalCatchPieces.Gold, 0.2f, 3);
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, "nugget", at, petPx * 0.3f))
                    {
                        dl.AddCircleFilled(at, petPx * 0.14f, Look.U32(CrystalCatchPieces.Gold), 12);
                    }
                    break;
                case FallKind.Frost:
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, "frost_crystal", at, petPx * 0.38f))
                    {
                        GameScene.Crystal(dl, at, petPx * 0.2f, Look.CrystalPale);
                    }
                    break;
                case FallKind.FrostShard:
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, "frost_shard", at, petPx * 0.18f))
                    {
                        GameScene.Crystal(dl, at, petPx * 0.09f, Look.CrystalPale);
                    }
                    break;
                case FallKind.Charged:
                    var flicker = stage.ReduceMotion ? 0.5f : (float)_rng.NextDouble();
                    Look.Halo(dl, at, petPx * 0.5f, CrystalCatchPieces.ElementColour(AetherlingElement.Lightning), 0.2f + (0.2f * flicker), 3);
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, "charged_crystal", at, petPx * 0.38f))
                    {
                        GameScene.Crystal(dl, at, petPx * 0.2f, CrystalCatchPieces.ElementColour(AetherlingElement.Lightning));
                    }
                    break;
                case FallKind.Ember:
                    var life = Math.Clamp((3f - item.Age) / 0.8f, 0f, 1f);
                    Look.Halo(dl, at, petPx * 0.55f, CrystalCatchPieces.Hue(Realm.Fire), 0.3f * life, 3);
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, "ember_crystal", at, petPx * 0.38f, alpha: life))
                    {
                        GameScene.Crystal(dl, at, petPx * 0.2f, CrystalCatchPieces.Hue(Realm.Fire), life);
                    }
                    break;
                case FallKind.Puff:
                    var blink = ((int)(item.Age * 2f)) % 4 == 3 ? 1 : 0;
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, $"puff_{blink}", at, petPx * 0.5f))
                    {
                        GameScene.Puff(dl, at, petPx * 0.22f);
                    }
                    break;
                case FallKind.Bomb:
                    var spark = ((int)(item.Age * 6f)) % 2;
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, $"bomb_{spark}", at, petPx * 0.45f))
                    {
                        DrawBombStandIn(dl, at, petPx * 0.2f, time);
                    }
                    break;
                case FallKind.Urchin:
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, "urchin", at, petPx * 0.42f, angle: item.Age * 2f))
                    {
                        DrawUrchinStandIn(dl, at, petPx * 0.18f);
                    }
                    break;
                case FallKind.Branch:
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, "branch", at, petPx * 0.3f, angle: item.Angle))
                    {
                        CrystalCatchPieces.Block(dl, at, new Vector2(petPx * 0.6f, petPx * 0.08f), CrystalCatchPieces.Dark(Realm.Wind));
                    }
                    break;
                case FallKind.Drop:
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, "drop", at, petPx * 0.45f))
                    {
                        CrystalCatchPieces.Ellipse(dl, at, new Vector2(petPx * 0.12f, petPx * 0.2f), Look.U32(CrystalCatchPieces.Dark(Realm.Water)), filled: true);
                    }
                    break;
                case FallKind.Rock:
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, "rock", at, petPx * 0.45f, angle: item.Angle))
                    {
                        CrystalCatchPieces.Block(dl, at, new Vector2(petPx * 0.2f), CrystalCatchPieces.Dark(Realm.Earth));
                    }
                    break;
                case FallKind.Icicle:
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, "icicle", at, petPx * 0.7f))
                    {
                        CrystalCatchPieces.Block(dl, at, new Vector2(petPx * 0.08f, petPx * 0.32f), CrystalCatchPieces.Dark(Realm.Ice));
                    }
                    break;
                case FallKind.Meteor:
                    var dir = MathF.Atan2(item.Vy01, item.Vx01);
                    if (!stage.ReduceMotion)
                    {
                        CrystalCatchPieces.Sprite(ctx, dl, root, "meteor_trail",
                            at - new Vector2(MathF.Cos(dir), MathF.Sin(dir)) * petPx * 0.4f, petPx * 0.45f, angle: dir, alpha: 0.85f);
                    }
                    if (!CrystalCatchPieces.Sprite(ctx, dl, root, "meteor", at, petPx * 0.45f, angle: item.Angle))
                    {
                        Look.Halo(dl, at, petPx * 0.5f, CrystalCatchPieces.Hue(Realm.Fire), 0.3f, 3);
                        dl.AddCircleFilled(at, petPx * 0.2f, Look.U32(CrystalCatchPieces.Dark(Realm.Fire)), 18);
                    }
                    break;
            }
        }
    }

    private static void DrawBombStandIn(ImDrawListPtr dl, Vector2 at, float size, double time)
    {
        var r = size * 1.05f;
        dl.AddCircleFilled(at, r, Look.U32(CrystalCatchPieces.Soot), 20);
        dl.AddCircle(at, r, Look.U32(new Vector4(0.5f, 0.5f, 0.58f, 0.8f)), 20, MathF.Max(1f, size * 0.12f));
        var fuseTop = at + new Vector2(r * 0.3f, -r * 1.2f);
        dl.AddLine(at + new Vector2(0f, -r), fuseTop, Look.U32(new Vector4(0.6f, 0.5f, 0.4f, 1f)), MathF.Max(1f, size * 0.12f));
        var twinkle = 0.6f + (0.4f * Look.Breathe(time, 0.5f, at.X));
        dl.AddCircleFilled(fuseTop, r * 0.16f * twinkle, Look.U32(Look.Spark, twinkle), 8);
    }

    private static void DrawUrchinStandIn(ImDrawListPtr dl, Vector2 at, float size)
    {
        var outer = size * 1.35f;
        var inner = size * 0.6f;
        const int Points = 8;
        for (var i = 0; i < Points * 2; i++)
        {
            var angle = MathF.PI * i / Points;
            var radius = i % 2 == 0 ? outer : inner;
            dl.PathLineTo(at + new Vector2(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius));
        }
        dl.PathFillConvex(Look.U32(new Vector4(0.42f, 0.46f, 0.60f, 0.95f)));
        dl.AddCircleFilled(at, inner * 0.7f, Look.U32(new Vector4(0.28f, 0.30f, 0.42f, 1f)), 14);
    }

    private static string CrosserName(CrosserKind kind) => kind switch
    {
        CrosserKind.Flyer => "flyer",
        CrosserKind.LeafSwarm => "leafswarm",
        CrosserKind.Fish => "fish",
        CrosserKind.Hawk => "hawk",
        CrosserKind.Owl => "owl",
        CrosserKind.Thundercloud => "thundercloud",
        _ => "phoenix",
    };

    private static Realm CrosserRealm(CrosserKind kind) => kind switch
    {
        CrosserKind.LeafSwarm => Realm.Wind,
        CrosserKind.Fish => Realm.Water,
        CrosserKind.Hawk => Realm.Earth,
        CrosserKind.Owl => Realm.Ice,
        CrosserKind.Thundercloud => Realm.Lightning,
        CrosserKind.Phoenix => Realm.Fire,
        _ => Realm.Shrine,
    };

    private void DrawCrossers(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float petPx, double time)
    {
        foreach (var crosser in _crossers)
        {
            var at = CrosserScreen(stage, petPx, crosser);
            if (crosser.Delay > 0f)
            {
                DrawEdgeWarning(ctx, dl, stage, petPx, at.Y, crosser.Dir, time);
                continue;
            }
            var frame = stage.ReduceMotion ? 1 : ((int)(crosser.Age * 8f)) % 3;
            var height = crosser.Kind == CrosserKind.LeafSwarm ? petPx * 0.45f : petPx * 0.55f;
            CrystalCatchPieces.DangerGlow(dl, at, height * 0.9f, time, stage.ReduceMotion);
            if (!CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot, $"{CrosserName(crosser.Kind)}_{frame}", at, height,
                    flipX: crosser.Dir < 0f))
            {
                if (crosser.Kind == CrosserKind.Flyer)
                {
                    GameScene.Puff(dl, at, petPx * 0.25f);
                }
                else
                {
                    CrystalCatchPieces.Block(dl, at, new Vector2(petPx * 0.3f, petPx * 0.18f), CrystalCatchPieces.Dark(CrosserRealm(crosser.Kind)));
                }
            }
        }
    }

    /// <summary>Cloud Hop's red "something is coming" chevron at the entry edge, pulsing through the
    /// warning before a crosser or a roller enters; the code chevron stands in for the file.</summary>
    private static void DrawEdgeWarning(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float petPx, float y, float dir, double time)
    {
        var edgeX = dir > 0f ? stage.Origin.X + Px(18f) : stage.Origin.X + stage.Size.X - Px(18f);
        var pulse = stage.ReduceMotion ? 1f : 0.6f + (0.4f * MathF.Abs(MathF.Sin((float)time * 12f)));
        var at = new Vector2(edgeX, y);
        if (!GameArt.Sprite(ctx, dl, System.IO.Path.Combine(stage.AssetRoot, "games", "cloudhop", "crow_warn.png"), at, petPx * 0.36f,
                alpha: pulse, flipX: dir < 0f))
        {
            CrystalCatchPieces.Chevron(dl, at, Px(12f), dir > 0f, pulse);
        }
    }

    private void DrawRollers(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float petPx, double time)
    {
        foreach (var roller in _rollers)
        {
            var size = RollerSize(petPx, roller);
            var at = RollerScreen(stage, petPx, roller);
            var centre = at - new Vector2(0f, size * 0.45f);
            if (roller.Delay > 0f)
            {
                DrawEdgeWarning(ctx, dl, stage, petPx, centre.Y, roller.Dir, time);
                continue;
            }
            if (roller.Kind != RollerKind.LavaBubble || roller.Age >= 1f)
            {
                CrystalCatchPieces.DangerGlow(dl, centre, size * 0.8f, time, stage.ReduceMotion);
            }
            var drawn = roller.Kind switch
            {
                RollerKind.Tumbleweed => CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot, "tumbleweed", centre, size, angle: roller.Angle),
                RollerKind.Wave => CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot, "wave", centre, size * 0.7f, flipX: roller.Dir < 0f),
                RollerKind.Boulder => CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot, "boulder", centre, size, angle: roller.Angle),
                RollerKind.Snowball => CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot,
                    $"snowball_{Math.Clamp((int)(roller.Age / 1.2f), 0, 2)}", centre, size, angle: roller.Angle),
                RollerKind.GroundSpark => CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot,
                    $"groundspark_{(stage.ReduceMotion ? 0 : ((int)(roller.Age * 10f)) % 2)}", centre, size * 0.6f, flipX: roller.Dir < 0f),
                _ => CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot,
                    $"lavabubble_{(roller.Age < 0.5f ? 0 : roller.Age < 1f ? 1 : 2)}", centre, size * (roller.Age < 1f ? 0.5f + (0.5f * roller.Age) : 1f)),
            };
            if (!drawn)
            {
                var realm = roller.Kind switch
                {
                    RollerKind.Tumbleweed => Realm.Wind,
                    RollerKind.Wave => Realm.Water,
                    RollerKind.Boulder => Realm.Earth,
                    RollerKind.Snowball => Realm.Ice,
                    RollerKind.GroundSpark => Realm.Lightning,
                    _ => Realm.Fire,
                };
                var alpha = roller.Kind == RollerKind.LavaBubble && roller.Age < 1f ? 0.4f + (0.6f * roller.Age) : 1f;
                dl.AddCircleFilled(centre, size * 0.45f, Look.U32(CrystalCatchPieces.Dark(realm), alpha), 20);
            }
        }
    }

    private void DrawStrikes(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float petPx, double time)
    {
        foreach (var strike in _strikes)
        {
            if (strike.Age < 0.8f || strike.Age > 1.3f)
            {
                continue;
            }
            var x = stage.Origin.X + (strike.X01 * stage.Size.X);
            var floor = FloorY(stage);
            var alpha = strike.Age > 1.15f ? (1.3f - strike.Age) / 0.15f : 1f;
            var frame = stage.ReduceMotion ? 0 : ((int)(time * 20.0)) % 2;
            var path = CrystalCatchPieces.Path(stage.AssetRoot, $"bolt_column_{frame}");
            var width = petPx * 0.5f;
            if (ctx.Capabilities.Textures.Get(path) is { } handle)
            {
                dl.AddImage(handle, new Vector2(x - (width * 0.5f), stage.Origin.Y), new Vector2(x + (width * 0.5f), floor),
                    Vector2.Zero, Vector2.One, Look.U32(new Vector4(1f, 1f, 1f, alpha)));
            }
            else
            {
                var colour = CrystalCatchPieces.ElementColour(AetherlingElement.Lightning);
                dl.AddRectFilled(new Vector2(x - (width * 0.4f), stage.Origin.Y), new Vector2(x + (width * 0.4f), floor), Look.U32(colour, 0.35f * alpha));
                dl.AddRectFilled(new Vector2(x - (width * 0.12f), stage.Origin.Y), new Vector2(x + (width * 0.12f), floor), Look.U32(Look.CrystalPale, 0.95f * alpha));
            }
            dl.AddRectFilled(stage.Origin, stage.Origin + stage.Size, Look.U32(new Vector4(1f, 1f, 1f, 0.08f * alpha)));
        }
    }

    private void DrawNuisance(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float petPx, double time)
    {
        var active = _nuisanceLeft > 0f || _nuisanceWarn > 0f;
        if (!active)
        {
            return;
        }
        var floor = FloorY(stage);
        switch (_nuisance)
        {
            case Nuisance.Gust:
                var strength = _nuisanceWarn > 0f ? 0.35f : 0.8f;
                for (var i = 0; i < 4; i++)
                {
                    var phase = (float)((time * 0.9) + (i * 0.27)) % 1f;
                    var x = stage.Origin.X + ((_gustDir > 0f ? phase : 1f - phase) * stage.Size.X);
                    var y = floor - (petPx * (0.4f + (i * 0.5f)));
                    if (!CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot, "gust_streak", new Vector2(x, y), petPx * 0.3f,
                            alpha: strength, flipX: _gustDir < 0f))
                    {
                        dl.AddLine(new Vector2(x - (petPx * 0.5f), y), new Vector2(x + (petPx * 0.5f), y), Look.U32(Look.CrystalPale, strength * 0.6f), Px(2f));
                    }
                }
                break;
            case Nuisance.Mist:
                var mistAt = PetBottom(stage) - new Vector2(0f, petPx * 0.5f);
                if (!CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot, "mist", mistAt, petPx * 1.2f, alpha: 0.8f))
                {
                    Look.Halo(dl, mistAt, petPx * 0.9f, Look.CrystalPale, 0.3f, 4);
                }
                break;
        }
    }

    private void DrawPet(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float petPx, float dt, double time)
    {
        var shake = _shake > 0f && !stage.ReduceMotion
            ? new Vector2((((float)_rng.NextDouble() * 2f) - 1f) * Px(4f) * _shake, (((float)_rng.NextDouble() * 2f) - 1f) * Px(3f) * _shake)
            : Vector2.Zero;
        var floor = PetBottom(stage) + shake;
        var bottom = floor - new Vector2(0f, _jumpY);
        var glowColour = Bonus ? CrystalCatchPieces.ElementColour(_element) : CrystalCatchPieces.Hue(_shown);
        Look.GroundGlow(dl, floor + new Vector2(0f, Px(4f)), petPx * 0.7f, petPx * 0.16f, glowColour, Bonus ? 0.55f : 0.4f);
        Look.GroundRipples(dl, floor + new Vector2(0f, Px(4f)), petPx * 0.8f, petPx * 0.18f,
            Look.CrystalPale, stage.ReduceMotion ? 0f : 0.16f, time);

        if (_bonusVeil > 0f)
        {
            var auraAt = bottom - new Vector2(0f, petPx * 0.5f);
            var shine = stage.ReduceMotion ? CrystalCatchPieces.ElementColour(_element) : CrystalCatchPieces.Rainbow((float)(time * 1.5));
            Look.Halo(dl, auraAt, petPx * (1.1f + (stage.ReduceMotion ? 0f : 0.15f * Look.Breathe(time, 0.25f))), shine, 0.55f * _bonusVeil, 6);
            if (!GameArt.Sprite(ctx, dl, CrystalCatchPieces.PlummetPath(stage.AssetRoot, $"aura_{CrystalCatchPieces.ElementKey(_element)}"),
                    auraAt, petPx * 1.6f, alpha: 0.85f * _bonusVeil,
                    angle: stage.ReduceMotion ? 0f : (float)(time * 0.8)))
            {
                Look.Halo(dl, auraAt, petPx * 0.9f, CrystalCatchPieces.ElementColour(_element), 0.4f * _bonusVeil, 5);
            }
        }

        var blink = _grace > 0f && !stage.ReduceMotion && (int)(_grace * 10f) % 2 == 0;
        if (!blink)
        {
            var speed01 = Math.Clamp(MathF.Abs(_vx) / SteerSpeed, 0f, 1f);
            _runCycle += dt * (8f + (6f * speed01)) / 8f;
            var pose = new PetPose { Scale = Vector2.One, FlipX = _facingLeft };
            if (_ending || _droop > 0f)
            {
                pose.CellIndex = GameScene.Cell(stage.Manifest, "nap", 0f);
            }
            else if (Airborne)
            {
                pose.CellIndex = GameScene.Cell(stage.Manifest, "hop", Math.Clamp(_jumpT / JumpSeconds, 0f, 0.99f));
            }
            else if (_catchFlash > 0f)
            {
                pose.CellIndex = GameScene.Cell(stage.Manifest, "boop", 0.35f);
                pose.Scale = stage.ReduceMotion ? Vector2.One : new Vector2(1.12f, 0.9f);
            }
            else
            {
                pose.CellIndex = GameScene.Cell(stage.Manifest, "idle", _runCycle % 1f);
            }
            if (_duck)
            {
                pose.Scale = new Vector2(1.25f, 0.6f);
            }
            stage.Runtime.Draw(dl, ctx.Capabilities.Textures, bottom, petPx, pose, props: false);
            if (_bonusVeil > 0f && !stage.ReduceMotion)
            {
                var glint = CrystalCatchPieces.Rainbow((float)(time * 1.5) + 0.3f);
                Look.Halo(dl, bottom - new Vector2(0f, petPx * 0.5f), petPx * 0.55f, glint, 0.5f * _bonusVeil * (0.6f + (0.4f * Look.Breathe(time, 0.2f))), 4);
            }
        }

        if (_ending)
        {
            var shieldAt = bottom - new Vector2(0f, petPx * 0.5f);
            if (!CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot, "shield", shieldAt, petPx * 1.3f, alpha: 0.85f))
            {
                dl.AddCircle(shieldAt, petPx * 0.65f, Look.U32(Look.CrystalPale, 0.7f), 32, Px(2f));
            }
        }
        if (_droop > 0f || _ending)
        {
            var dizzyAt = bottom - new Vector2(0f, petPx * 1.05f);
            if (!CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot, "dizzy", dizzyAt, petPx * 0.22f))
            {
                for (var i = 0; i < 3; i++)
                {
                    var a = (float)(time * 3.0) + (i * MathF.Tau / 3f);
                    dl.AddCircleFilled(dizzyAt + new Vector2(MathF.Cos(a) * petPx * 0.25f, MathF.Sin(a) * petPx * 0.08f), Px(3f),
                        Look.U32(Look.Spark), 8);
                }
            }
        }
    }

    private void DrawArcs(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float petPx)
    {
        var colour = CrystalCatchPieces.ElementColour(AetherlingElement.Lightning);
        foreach (var arc in _arcs)
        {
            var alpha = 1f - (arc.Age / 0.3f);
            var mid = (arc.From + arc.To) * 0.5f;
            var delta = arc.To - arc.From;
            var length = MathF.Max(1f, delta.Length());
            if (!CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot, "chain_arc", mid, petPx * 0.22f, length, alpha, angle: MathF.Atan2(delta.Y, delta.X)))
            {
                dl.AddLine(arc.From, arc.To, Look.U32(colour, alpha), Px(2.5f));
                dl.AddLine(arc.From, arc.To, Look.U32(Look.CrystalPale, alpha * 0.8f), Px(1f));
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
        for (var i = _texts.Count - 1; i >= 0; i--)
        {
            var t = _texts[i];
            t.Age += dt;
            if (t.Age >= FloatTextSeconds)
            {
                _texts.RemoveAt(i);
                continue;
            }
            var p = t.Age / FloatTextSeconds;
            var alpha = p < 0.7f ? 1f : 1f - ((p - 0.7f) / 0.3f);
            var y = t.At.Y - (Look.EaseOut(p) * Px(26f));
            Look.Centred(dl, t.Text, t.At.X + 1f, y + 1f, Look.U32(Look.Void, 0.6f * alpha), t.Scale);
            Look.Centred(dl, t.Text, t.At.X, y, Look.U32(t.Colour, alpha), t.Scale);
        }
    }

    private void DrawHud(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float petPx, float dt, double time)
    {
        var mult = Mult();
        var scoreText = _score.ToString("N0");
        var stageCentreX = stage.Origin.X + (stage.Size.X * 0.5f);
        var lineH = ImGui.GetTextLineHeight();
        var plateW = (ImGui.CalcTextSize(scoreText).X * 1.05f) + Px(44f);
        var plateH = (lineH * 1.05f) + Px(20f) + (mult > 1 ? lineH * 0.85f + Px(4f) : 0f);
        var plateTL = new Vector2(stageCentreX - (plateW * 0.5f), stage.Origin.Y + Px(6f));
        dl.AddRectFilled(plateTL, plateTL + new Vector2(plateW, plateH), Look.U32(new Vector4(0.01f, 0.015f, 0.03f, 0.45f)), plateH * 0.35f);
        GameScene.Hud(dl, stage, scoreText, mult > 1 ? $"x{mult}" : null,
            Vector4.Lerp(Look.Crystal, Look.Spark, Math.Clamp((mult - 1) / 3f, 0f, 1f)));
        DrawHearts(ctx, dl, stage);
        DrawMeter(ctx, dl, stage, time);

        if (_toast is { } toast)
        {
            _toastAge += dt;
            if (_toastAge >= ToastSeconds)
            {
                _toast = null;
            }
            else
            {
                var alpha = _toastAge < 0.2f ? _toastAge / 0.2f : _toastAge > ToastSeconds - 0.4f ? (ToastSeconds - _toastAge) / 0.4f : 1f;
                var toastY = stage.Origin.Y + Px(64f);
                var toastH = (lineH * 1.05f) + (lineH * 1.05f * 0.56f);
                var toastW = (ImGui.CalcTextSize(toast).X * 1.05f) + (lineH * 1.05f * 1.44f);
                dl.AddRectFilled(new Vector2(stageCentreX - (toastW * 0.5f), toastY), new Vector2(stageCentreX + (toastW * 0.5f), toastY + toastH),
                    Look.U32(new Vector4(0.01f, 0.015f, 0.03f, 0.5f * alpha)), toastH * 0.5f);
                Look.Pill(dl, toast, stageCentreX, toastY, _toastColour, alpha, 1.05f);
            }
        }

        if (Bonus)
        {
            var centreX = stage.Origin.X + (stage.Size.X * 0.5f);
            var y = stage.Origin.Y + (stage.Size.Y * 0.16f);
            var colour = CrystalCatchPieces.ElementColour(_element);
            DrawBonusBanner(ctx, dl, stage, centreX, time);
            Look.GlowText(dl, _bonusTally.ToString("N0"), centreX, y, Look.U32(Look.CrystalPale), 1.8f, colour, 0.7f);
            var barW = stage.Size.X * 0.4f;
            var barY = y + (ImGui.GetTextLineHeight() * 1.8f) + Px(6f);
            var left = Math.Clamp(_bonusLeft / GameScoring.CrystalCatchBonusSeconds, 0f, 1f);
            dl.AddRectFilled(new Vector2(centreX - (barW * 0.5f), barY), new Vector2(centreX + (barW * 0.5f), barY + Px(4f)),
                Look.U32(Look.CrystalPale, 0.2f), Px(2f));
            dl.AddRectFilled(new Vector2(centreX - (barW * 0.5f), barY), new Vector2(centreX - (barW * 0.5f) + (barW * left), barY + Px(4f)),
                Look.U32(colour, 0.9f), Px(2f));
        }

        if (_realm == Realm.Shrine && !Bonus && !_ending)
        {
            GameScene.KeyGuide(dl, stage, _elapsed);
            var centreX = stage.Origin.X + (stage.Size.X * 0.5f);
            var tipY = stage.Origin.Y + (stage.Size.Y * 0.36f);
            var wrap = stage.Size.X - Px(60f);
            string? tip = null;
            var tipAlpha = 0f;
            if (_elapsed is > 0.5f and < 8f)
            {
                tipAlpha = _elapsed > 6.5f ? (8f - _elapsed) / 1.5f : MathF.Min(1f, (_elapsed - 0.5f) / 0.5f);
                tip = Loc.T("os.aetherling_crystalcatch_tip");
            }
            else if (_elapsed is >= 12f and < 16f)
            {
                tipAlpha = _elapsed > 14.5f ? (16f - _elapsed) / 1.5f : MathF.Min(1f, (_elapsed - 12f) / 0.5f);
                tip = Loc.T("os.aetherling_crystalcatch_tip_hazard");
            }
            if (tip is not null)
            {
                var tipH = Look.BlockHeight(tip, wrap, 0.95f) + Px(16f);
                dl.AddRectFilled(new Vector2(centreX - (wrap * 0.5f) - Px(6f), tipY - Px(8f)),
                    new Vector2(centreX + (wrap * 0.5f) + Px(6f), tipY - Px(8f) + tipH),
                    Look.U32(new Vector4(0.01f, 0.015f, 0.03f, 0.45f * tipAlpha)), Px(10f));
                Look.CentredWrapped(dl, tip, centreX, tipY, wrap, Look.U32(Look.CrystalPale, 0.95f * tipAlpha), 0.95f);
            }
        }
    }

    /// <summary>The party sign: `bonus_banner` bobbing above the meter for the whole Attunement, a glowing
    /// pill with the Attunement toast's text while the file is on its way.</summary>
    private void DrawBonusBanner(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float centreX, double time)
    {
        var bob = stage.ReduceMotion ? 0f : MathF.Sin((float)time * 4f) * Px(3f);
        var pulse = stage.ReduceMotion ? 1f : 1f + (0.04f * Look.Breathe(time, 0.5f));
        var at = new Vector2(centreX, stage.Origin.Y + stage.Size.Y - Px(76f) + bob);
        var height = MathF.Min(Px(72f), stage.Size.X * 0.2f) * pulse * _bonusVeil;
        if (height <= 1f)
        {
            return;
        }
        if (!CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot, "bonus_banner", at, height, alpha: _bonusVeil))
        {
            var label = Loc.T("os.aetherling_crystalcatch_attune");
            var colour = CrystalCatchPieces.Rainbow((float)(time * 1.5));
            Look.Halo(dl, at, height * 1.2f, colour, 0.35f * _bonusVeil, 5);
            Look.Pill(dl, label, centreX, at.Y - (ImGui.GetTextLineHeight() * 0.7f), colour, _bonusVeil, 1.4f);
        }
    }

    private void DrawHearts(OsAppContext ctx, ImDrawListPtr dl, GameStage stage)
    {
        var size = Px(16f);
        var gap = Px(5f);
        var y = stage.Origin.Y + Px(13f);
        var right = stage.Origin.X + stage.Size.X - GamesScreen.CornerReserve;
        var full = ctx.Capabilities.Textures.Get(CrystalCatchPieces.Path(stage.AssetRoot, "heart_full"));
        var empty = ctx.Capabilities.Textures.Get(CrystalCatchPieces.Path(stage.AssetRoot, "heart_empty"));
        if (full is null || empty is null)
        {
            GameScene.Hearts(dl, stage, _hearts, TotalHearts);
            return;
        }
        for (var i = 0; i < TotalHearts; i++)
        {
            var centre = new Vector2(right - (size * 0.5f) - ((TotalHearts - 1 - i) * (size + gap)), y + (size * 0.5f));
            var half = new Vector2(size * 0.5f);
            dl.AddImage(i < _hearts ? full.Value : empty.Value, centre - half, centre + half, Vector2.Zero, Vector2.One,
                Look.U32(new Vector4(1f, 1f, 1f, i < _hearts ? 1f : 0.6f)));
        }
    }

    /// <summary>The attunement meter, a crystal-shaped bar at the foot of the stage in the element's
    /// colour, pulsing once it is full and the star is on its way.</summary>
    private void DrawMeter(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, double time)
    {
        var w = Px(120f);
        var h = Px(22f);
        var centre = new Vector2(stage.Origin.X + (stage.Size.X * 0.5f), stage.Origin.Y + stage.Size.Y - Px(22f));
        var tl = centre - new Vector2(w * 0.5f, h * 0.5f);
        var colour = CrystalCatchPieces.ElementColour(_element);
        var full = _meter >= GameScoring.CrystalCatchMeterPoints && !Bonus;
        var pulse = full && !stage.ReduceMotion ? Look.Breathe(time, 0.8f) : 0f;
        var fill = Bonus ? 0f : _meterGlide;

        dl.AddRectFilled(tl - new Vector2(Px(3f)), tl + new Vector2(w, h) + new Vector2(Px(3f)), Look.U32(new Vector4(0f, 0f, 0f, 0.3f)), h * 0.5f);
        var framePath = CrystalCatchPieces.Path(stage.AssetRoot, "meter_frame");
        var fillPath = CrystalCatchPieces.Path(stage.AssetRoot, "meter_fill");
        var textures = ctx.Capabilities.Textures;
        if (textures.Get(framePath) is { } frame && textures.Get(fillPath) is { } fillHandle)
        {
            if (fill > 0.01f)
            {
                dl.PushClipRect(tl, new Vector2(tl.X + (w * fill), tl.Y + h), true);
                dl.AddImage(fillHandle, tl, tl + new Vector2(w, h), Vector2.Zero, Vector2.One, Look.U32(colour, 0.95f));
                dl.PopClipRect();
            }
            dl.AddImage(frame, tl, tl + new Vector2(w, h), Vector2.Zero, Vector2.One, Look.U32(new Vector4(1f, 1f, 1f, 0.95f)));
            if (full)
            {
                CrystalCatchPieces.Sprite(ctx, dl, stage.AssetRoot, "meter_full", centre, h, w, alpha: 0.5f + (0.5f * pulse));
            }
        }
        else
        {
            dl.AddRectFilled(tl, tl + new Vector2(w, h), Look.U32(new Vector4(1f, 1f, 1f, 0.1f)), h * 0.5f);
            if (fill > 0.01f)
            {
                dl.AddRectFilled(tl, tl + new Vector2(w * fill, h), Look.U32(colour, 0.9f), h * 0.5f);
            }
            dl.AddRect(tl, tl + new Vector2(w, h), Look.U32(full ? colour : Look.CrystalPale, 0.6f + (0.4f * pulse)), h * 0.5f, ImDrawFlags.None, Px(1.4f));
        }
        if (full)
        {
            Look.Halo(dl, centre, w * 0.5f, colour, 0.2f + (0.2f * pulse), 4);
        }
    }
}
