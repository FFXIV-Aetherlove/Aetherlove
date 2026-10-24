using System;
using System.Collections.Generic;
using System.Numerics;
using AetherLove.UI;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.PetKit.Rendering;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace AetherOS.Apps.Aetherling.Screens.Games.HillRoll;

/// <summary>Hill Roll's sky events, three near misses that never touch the cart (owner, 2026-09-21:
/// they only have to feel dangerous). A flock (bats underground) flies at the cart and scatters just
/// before it; a meteor, in the forge only (a rockfall in the mine and cavern), marks the rails ahead
/// and lands just behind the cart; a wyvern (a giant moth underground) dives in from behind over the
/// creature's head. They start after the tutorial, one at a time, 12 to 20 s apart, only over road
/// with no hazard or gap for them to hide; under reduced motion they come without their dust, smoke
/// and puffs. The meteor's fall is driven by the cart's distance, not the clock, so it lands behind
/// the cart at any speed.</summary>
internal sealed partial class HillRollGame
{
    private const float SkyFirstSeconds = 4f;
    private const float FlockSpeed = 7f;

    /// <summary>The flock leader's height over the rails, in metres: level with the creature's head as it
    /// sits in the cart, so the scatter is close. At 6.5 the birds passed far overhead.</summary>
    private const float FlockHeight = 5.2f;
    private const float MeteorLead = 0.85f;
    private const float MeteorBehind = 6f;
    private const float MeteorHeight = 40f;
    private const float MeteorDrift = 4f;
    private const float SwoopSeconds = 2.4f;
    private const float SwoopLow = 8f;
    private const float SmokeSeconds = 2f;

    private enum SkyKind
    {
        Flock,
        Meteor,
        Swoop,
    }

    private sealed class Bird(float x, float alt, float phase, float scatterIn)
    {
        public float X = x;
        public float Alt = alt;
        public float Vx = -FlockSpeed;
        public float Vy;
        public float Phase = phase;
        public float ScatterIn = scatterIn;
        public bool Scattered;
    }

    private sealed class Meteor(float targetX, float targetY, float startX, bool rockfall)
    {
        public float TargetX = targetX;
        public float TargetY = targetY;
        public float StartX = startX;
        public bool Rockfall = rockfall;
        public float Progress;
    }

    private sealed class Swoop(bool cave)
    {
        public bool Cave = cave;
        public float Age;
        public bool Whooshed;
    }

    private readonly record struct Crater(float X, float Y, bool Rubble, float Born);

    private readonly List<Bird> _birds = [];
    private readonly List<Crater> _craters = [];
    private Meteor? _meteor;
    private Swoop? _swoop;
    private bool _flockBats;
    private float _skyIn;
    private SkyKind _lastSky;

    private void ResetSky()
    {
        _birds.Clear();
        _craters.Clear();
        _meteor = null;
        _swoop = null;
        _skyIn = SkyFirstSeconds;
        _lastSky = SkyKind.Swoop;
    }

    /// <summary>Empties the sky for a respawn, so the 3-2-1 opens on a clear screen.</summary>
    private void ClearSky()
    {
        _birds.Clear();
        _meteor = null;
        _swoop = null;
        _skyIn = MathF.Max(_skyIn, SkyFirstSeconds);
    }

    private static bool Underground(float x) =>
        HillRollPieces.WorldIndex(x) is (int)HillWorld.Mine or (int)HillWorld.Cavern;

    private float ViewAhead => View * (1f - _anchor);

    private void SpawnSky(GameStage stage, float dt)
    {
        if (_x < _tutorialEnd || _birds.Count > 0 || _meteor is not null || _swoop is not null)
        {
            return;
        }
        _skyIn -= dt;
        if (_skyIn > 0f)
        {
            return;
        }
        var kind = PickSky();
        var started = kind switch
        {
            SkyKind.Flock => StartFlock(stage),
            SkyKind.Meteor => StartMeteor(),
            _ => StartSwoop(),
        };
        if (!started)
        {
            _skyIn = 0.5f;
            return;
        }
        _lastSky = kind;
        _skyIn = Rand(12f, 20f);
    }

    /// <summary>The flock and the swoop can come anywhere; the meteor falls only in the forge, the fire
    /// world, and its rockfall only in the mine and the cavern (owner, 2026-09-21). Never the same kind
    /// twice in a row when there is a choice.</summary>
    private SkyKind PickSky()
    {
        var world = HillRollPieces.WorldIndex(_x);
        List<SkyKind> kinds = [SkyKind.Flock, SkyKind.Swoop];
        if (world is (int)HillWorld.Forge or (int)HillWorld.Mine or (int)HillWorld.Cavern)
        {
            kinds.Add(SkyKind.Meteor);
        }
        kinds.Remove(_lastSky);
        return kinds[_rng.Next(kinds.Count)];
    }

    /// <summary>True when no hazard stands and no gap or riser starts between from and to, so a sky
    /// event there hides nothing the cart has to answer for.</summary>
    private bool RoadClear(float from, float to)
    {
        foreach (var h in _hazards)
        {
            if (h.X >= from && h.X <= to)
            {
                return false;
            }
        }
        foreach (var p in _track.Pieces)
        {
            if ((p.Kind is PieceKind.Gap or PieceKind.StepUp) && p.End >= from && p.Start <= to)
            {
                return false;
            }
        }
        return true;
    }

    private bool StartFlock(GameStage stage)
    {
        var spawn = _x + ViewAhead + 3f;
        if (!RoadClear(_x, spawn + 8f))
        {
            return false;
        }
        _flockBats = Underground(spawn);
        var count = _rng.Next(3, 6);
        var mid = (count - 1) * 0.5f;
        for (var i = 0; i < count; i++)
        {
            var rank = MathF.Abs(i - mid);
            _birds.Add(new Bird(spawn + (rank * 2.6f), FlockHeight + (rank * 0.6f) + Rand(-0.3f, 0.3f),
                Rand(0f, MathF.Tau), Rand(0.18f, 0.3f)));
        }
        stage.Sound(GameSound.Chirp);
        return true;
    }

    private bool StartMeteor()
    {
        var target = _x + (ViewAhead * MeteorLead);
        if (_onUpper || _track.Upper(target) is not null || !RoadClear(target - 8f, target + 8f))
        {
            return false;
        }
        _meteor = new Meteor(target, Height(target), _x, Underground(target));
        return true;
    }

    private bool StartSwoop()
    {
        if (_onUpper || !RoadClear(_x, _x + ViewAhead + 10f))
        {
            return false;
        }
        _swoop = new Swoop(Underground(_x));
        return true;
    }

    /// <summary>Moves everything in the sky, every frame the game draws: birds on their own clock, the
    /// meteor by the cart's distance, the swoop by its age.</summary>
    private void MoveSky(GameStage stage, float dt)
    {
        _craters.RemoveAll(c => c.X < _x - DropBehind);
        MoveBirds(stage, dt);
        if (_meteor is { } m)
        {
            m.Progress = Math.Clamp((_x - m.StartX) / MathF.Max(1f, m.TargetX + MeteorBehind - m.StartX), 0f, 1f);
            if (m.Rockfall && m.Progress < 0.35f && !stage.ReduceMotion && _rng.NextDouble() < 0.25)
            {
                var top = new Vector2(ColumnX(stage, m.TargetX), stage.Origin.Y + Px(6f));
                _fx.Emit(ParticleKind.Pebble, GameScene.FxPoint(top, FxBottom(stage), stage.Size.Y),
                    new Vector4(0.7f, 0.64f, 0.56f, 0.8f), 12f, sizeScale: 0.35f);
            }
            if (m.Progress >= 1f)
            {
                LandMeteor(stage);
            }
        }
        if (_swoop is { } s)
        {
            s.Age += dt;
            if (!s.Whooshed && SwoopRelX(s) >= 0f)
            {
                s.Whooshed = true;
                stage.Sound(GameSound.Whoosh);
            }
            if (s.Age >= SwoopSeconds)
            {
                _swoop = null;
            }
        }
    }

    private void MoveBirds(GameStage stage, float dt)
    {
        for (var i = _birds.Count - 1; i >= 0; i--)
        {
            var b = _birds[i];
            if (!b.Scattered)
            {
                var close = b.X - _x < (_v + FlockSpeed) * b.ScatterIn;
                var bumped = _air && MathF.Abs(b.X - _x) < 8f && MathF.Abs(BirdY(b) - (_airY + 3f)) < 4f;
                if (close || bumped)
                {
                    b.Scattered = true;
                    b.Vy = Rand(9f, 14f);
                    b.Vx = -Rand(2f, 9f);
                    if (!stage.ReduceMotion)
                    {
                        var at = new Vector2(ColumnX(stage, b.X), WorldY(stage, BirdY(b)));
                        _fx.Burst(ParticleKind.Mote, GameScene.FxPoint(at, FxBottom(stage), stage.Size.Y), 3,
                            _flockBats ? HillRollPieces.Plum with { W = 0.8f } : new Vector4(0.45f, 0.48f, 0.62f, 0.8f),
                            14f, sizeScale: 0.5f);
                    }
                }
            }
            b.X += b.Vx * dt;
            b.Alt += b.Vy * dt;
            if (b.X < _x - (View * _anchor) - 6f || b.Alt > 45f)
            {
                _birds.RemoveAt(i);
            }
        }
    }

    private void LandMeteor(GameStage stage)
    {
        if (_meteor is not { } m)
        {
            return;
        }
        _meteor = null;
        _craters.Add(new Crater(m.TargetX, m.TargetY, m.Rockfall, _elapsed));
        stage.Sound(GameSound.Thud);
        if (stage.ReduceMotion)
        {
            return;
        }
        var at = GameScene.FxPoint(new Vector2(ColumnX(stage, m.TargetX), WorldY(stage, m.TargetY)), FxBottom(stage), stage.Size.Y);
        _fx.Burst(ParticleKind.Pebble, at, 8, new Vector4(0.72f, 0.64f, 0.56f, 0.9f), 34f, sizeScale: 0.7f);
        if (!m.Rockfall)
        {
            _fx.Burst(ParticleKind.Ember, at, 6, HillRollPieces.Ember with { W = 0.9f }, 26f, sizeScale: 0.6f);
        }
    }

    /// <summary>The swoop's distance from the cart: from off the left edge to off the right, at a
    /// steady rate, so its lowest point passes over the creature's head.</summary>
    private float SwoopRelX(Swoop s)
    {
        var from = -((View * _anchor) + 14f);
        var to = ViewAhead + 16f;
        return from + ((to - from) * Math.Clamp(s.Age / SwoopSeconds, 0f, 1f));
    }

    private static float SwoopHeight(float relX) => SwoopLow + (0.012f * relX * relX);

    /// <summary>The ground a flyer keeps its height over: the rails averaged a little either side, so it
    /// glides over a step instead of jumping with it.</summary>
    private float SkyGround(float x) => (RailAt(x - 6f) + RailAt(x) + RailAt(x + 6f)) / 3f;

    private float BirdY(Bird b) => SkyGround(b.X) + b.Alt;

    private (Vector2 Pos, Vector2 Dir) MeteorScreen(GameStage stage, Meteor m)
    {
        var fall = m.Progress * m.Progress;
        var drift = m.Rockfall ? 0f : MeteorDrift;
        var x = m.TargetX + (drift * (1f - fall));
        var y = m.TargetY + (MeteorHeight * (1f - fall));
        var pxPerM = PxPerM(stage);
        var dir = Vector2.Normalize(new Vector2(-drift * pxPerM, MeteorHeight * pxPerM * VerticalScale));
        return (new Vector2(ColumnX(stage, x), WorldY(stage, y)), dir);
    }

    /// <summary>What lies on the rails: craters and rubble with their smoke, the impact mark of a
    /// meteor on its way, and the swoop's shadow.</summary>
    private void DrawSkyUnder(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float petPx)
    {
        foreach (var c in _craters)
        {
            if (ScreenX(stage, c.X) is not { } sx)
            {
                continue;
            }
            var ground = new Vector2(sx, WorldY(stage, c.Y));
            var height = petPx * 0.9f;
            var name = c.Rubble ? "rubble" : "crater";
            if (!HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, name, ground - new Vector2(0f, height * 0.05f), height, width: height * 2f))
            {
                var half = new Vector2(petPx * 0.5f, petPx * 0.09f);
                dl.AddRectFilled(ground - half, ground + half, Look.U32(new Vector4(0.12f, 0.09f, 0.1f, 0.85f)), half.Y);
                if (!c.Rubble)
                {
                    dl.AddCircleFilled(ground - new Vector2(petPx * 0.12f, 0f), petPx * 0.05f, Look.U32(HillRollPieces.Ember, 0.8f), 10);
                    dl.AddCircleFilled(ground + new Vector2(petPx * 0.18f, 0f), petPx * 0.04f, Look.U32(HillRollPieces.Gold, 0.7f), 10);
                }
            }
            var age = _elapsed - c.Born;
            if (!stage.ReduceMotion && age < SmokeSeconds)
            {
                var f = age / SmokeSeconds;
                for (var i = 0; i < 3; i++)
                {
                    var rise = (f + (i * 0.2f)) * petPx * 0.9f;
                    var puff = ground + new Vector2((i - 1) * petPx * 0.18f, -rise);
                    dl.AddCircleFilled(puff, petPx * (0.12f + (0.1f * f)), Look.U32(new Vector4(0.55f, 0.5f, 0.52f, 0.35f * (1f - f))), 16);
                }
            }
        }
        if (_meteor is { } m && ScreenX(stage, m.TargetX) is { } tx)
        {
            DrawImpactMark(ctx, dl, stage, new Vector2(tx, WorldY(stage, m.TargetY)), petPx, m.Progress);
        }
        if (_swoop is { } s)
        {
            var relX = SwoopRelX(s);
            var h = SwoopHeight(relX);
            var shadowX = _x + relX + (h * 0.4f);
            if (ScreenX(stage, shadowX) is { } sx)
            {
                var ground = new Vector2(sx, WorldY(stage, RailAt(shadowX)));
                var spread = 1f + (h / 30f);
                var alpha = 0.4f * Math.Clamp(1f - (h / 40f), 0.2f, 1f);
                var half = new Vector2(petPx * 0.8f * spread, petPx * 0.07f * spread);
                dl.AddRectFilled(ground - half, ground + half, Look.U32(new Vector4(0.05f, 0.03f, 0.08f, alpha)), half.Y);
            }
        }
    }

    /// <summary>The ring on the rails where a meteor will land, pulsing faster as it falls, with a faint
    /// column of light from the sky down onto it.</summary>
    private void DrawImpactMark(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Vector2 ground, float petPx, float progress)
    {
        var pulse = 0.85f + (0.15f * MathF.Sin((float)ImGui.GetTime() * (6f + (progress * 14f))));
        var width = petPx * 1.1f * pulse;
        var colTop = new Vector2(ground.X - (petPx * 0.12f), stage.Origin.Y);
        var colBottom = new Vector2(ground.X + (petPx * 0.12f), ground.Y);
        var clear = Look.U32(HillRollPieces.Rust, 0f);
        var lit = Look.U32(HillRollPieces.Rust, 0.22f);
        dl.AddRectFilledMultiColor(colTop, colBottom, clear, clear, lit, lit);
        if (HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, "impact_target", ground, width * 0.375f, width: width))
        {
            return;
        }
        var half = new Vector2(width * 0.5f, width * 0.16f);
        dl.AddRect(ground - half, ground + half, Look.U32(HillRollPieces.Rust, 0.95f), half.Y, ImDrawFlags.None, Px(2.5f));
        dl.AddRect(ground - (half * 0.6f), ground + (half * 0.6f), Look.U32(HillRollPieces.Cream, 0.85f), half.Y * 0.6f,
            ImDrawFlags.None, Px(1.6f));
        IconDraw.AddCentered(dl, FontAwesomeIcon.Crosshairs, Px(14f), ground - new Vector2(0f, half.Y + Px(12f)),
            Look.U32(HillRollPieces.Rust, 0.95f));
    }

    /// <summary>The flock and the falling meteor, drawn over the hazards and under the cart.</summary>
    private void DrawSkyOver(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float petPx)
    {
        var time = (float)ImGui.GetTime();
        foreach (var b in _birds)
        {
            if (ScreenX(stage, b.X) is not { } sx)
            {
                continue;
            }
            var at = new Vector2(sx, WorldY(stage, BirdY(b)));
            var frame = ((int)((time * 8f) + b.Phase)) % 2;
            var size = petPx * 0.45f;
            var tilt = b.Scattered ? 0.45f : 0f;
            var name = _flockBats ? $"bat_{frame}" : $"bird_{frame}";
            if (!HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, name, at, size, angle: tilt))
            {
                DrawBirdStandIn(dl, at, size, frame, _flockBats);
            }
        }
        if (_meteor is { } m)
        {
            var (pos, dir) = MeteorScreen(stage, m);
            var size = petPx * 0.55f;
            if (!m.Rockfall)
            {
                var length = petPx * 2.2f;
                var back = -dir;
                if (!HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, "meteor_trail", pos + (back * length * 0.5f), petPx * 0.55f,
                    width: length, angle: MathF.Atan2(back.Y, back.X)))
                {
                    var side = new Vector2(-dir.Y, dir.X) * size * 0.4f;
                    dl.AddTriangleFilled(pos + side, pos - side, pos + (back * length), Look.U32(HillRollPieces.Ember, 0.5f));
                    dl.AddTriangleFilled(pos + (side * 0.5f), pos - (side * 0.5f), pos + (back * length * 0.6f), Look.U32(HillRollPieces.Gold, 0.6f));
                }
            }
            if (!HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, m.Rockfall ? "rockfall" : "meteor", pos, size))
            {
                DrawMeteorStandIn(dl, pos, size * 0.4f, m.Rockfall);
            }
        }
    }

    /// <summary>The swoop, drawn after the cart so it passes in front of the creature's head.</summary>
    private void DrawSwoop(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float petPx)
    {
        if (_swoop is not { } s)
        {
            return;
        }
        var relX = SwoopRelX(s);
        var x = _x + relX;
        if (ScreenX(stage, x) is not { } sx)
        {
            return;
        }
        var at = new Vector2(sx, WorldY(stage, SkyGround(x) + SwoopHeight(relX)));
        var tilt = Math.Clamp(-MathF.Atan(0.024f * relX * VerticalScale), -0.5f, 0.5f);
        var frame = ((int)((float)ImGui.GetTime() * 5f)) % 2;
        var width = petPx * 2.6f;
        var name = s.Cave ? $"swoop_cave_{frame}" : $"swoop_sky_{frame}";
        if (!HillRollPieces.Sprite(ctx, dl, stage.AssetRoot, name, at, width * 0.5f, width: width, angle: tilt))
        {
            DrawSwoopStandIn(dl, at, width, frame, s.Cave);
        }
    }

    private static void DrawBirdStandIn(ImDrawListPtr dl, Vector2 at, float size, int frame, bool bat)
    {
        var colour = Look.U32(bat ? HillRollPieces.Thorn : new Vector4(0.24f, 0.27f, 0.38f, 1f));
        var lift = frame == 0 ? -size * 0.35f : size * 0.1f;
        var thick = MathF.Max(1.5f, size * 0.12f);
        dl.AddLine(at, at + new Vector2(-size * 0.5f, lift), colour, thick);
        dl.AddLine(at, at + new Vector2(size * 0.5f, lift), colour, thick);
        dl.AddCircleFilled(at, size * 0.13f, colour, 10);
        dl.AddCircleFilled(at - new Vector2(size * 0.07f, size * 0.02f), size * 0.04f,
            Look.U32(bat ? Look.Crystal : HillRollPieces.Lantern), 6);
    }

    private static void DrawMeteorStandIn(ImDrawListPtr dl, Vector2 at, float radius, bool rockfall)
    {
        if (rockfall)
        {
            var stone = Look.U32(new Vector4(0.36f, 0.31f, 0.29f, 1f));
            dl.AddCircleFilled(at, radius, stone, 7);
            dl.AddCircleFilled(at + new Vector2(radius * 0.6f, radius * 0.3f), radius * 0.55f, stone, 6);
            dl.AddCircleFilled(at - new Vector2(radius * 0.3f, radius * 0.4f), radius * 0.3f, Look.U32(HillRollPieces.Cream, 0.35f), 8);
            return;
        }
        Look.Halo(dl, at, radius * 2.4f, HillRollPieces.Ember, 0.35f, 3);
        dl.AddCircleFilled(at, radius, Look.U32(new Vector4(0.23f, 0.22f, 0.28f, 1f)), 18);
        dl.AddCircleFilled(at + new Vector2(radius * 0.25f, radius * 0.2f), radius * 0.45f, Look.U32(HillRollPieces.Ember), 12);
        dl.AddCircleFilled(at + new Vector2(radius * 0.25f, radius * 0.2f), radius * 0.22f, Look.U32(HillRollPieces.Gold), 10);
    }

    private static void DrawSwoopStandIn(ImDrawListPtr dl, Vector2 at, float width, int frame, bool cave)
    {
        var body = Look.U32(cave ? new Vector4(0.24f, 0.2f, 0.26f, 1f) : new Vector4(0.29f, 0.2f, 0.38f, 1f));
        var wing = Look.U32(cave ? new Vector4(0.54f, 0.48f, 0.66f, 0.95f) : new Vector4(0.29f, 0.2f, 0.38f, 0.95f));
        var tipY = frame == 0 ? -width * 0.22f : width * 0.12f;
        dl.AddTriangleFilled(at + new Vector2(-width * 0.12f, 0f), at + new Vector2(width * 0.1f, 0f),
            at + new Vector2(-width * 0.3f, tipY), wing);
        dl.AddTriangleFilled(at + new Vector2(-width * 0.05f, 0f), at + new Vector2(width * 0.15f, 0f),
            at + new Vector2(width * 0.05f, tipY * 0.8f), wing);
        var half = new Vector2(width * 0.2f, width * 0.05f);
        dl.AddRectFilled(at - half, at + half, body, half.Y);
        dl.AddLine(at - new Vector2(half.X, 0f), at - new Vector2(width * 0.45f, -width * 0.03f), body, MathF.Max(1.5f, width * 0.02f));
        var eye = cave ? Look.Crystal : new Vector4(1f, 0.72f, 0.35f, 1f);
        dl.AddCircleFilled(at + new Vector2(half.X * 0.8f, -half.Y * 0.3f), MathF.Max(1.5f, width * 0.012f), Look.U32(eye), 8);
        if (cave)
        {
            dl.AddCircleFilled(at + new Vector2(-width * 0.18f, tipY * 0.5f), width * 0.03f, Look.U32(Look.Crystal, 0.9f), 10);
        }
    }
}
