using System;
using System.Collections.Generic;
using System.Numerics;
using AetherLove.Services.Localization;
using AetherLove.Shared.Aetherling;
using AetherLove.Shared.Arcade;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.PetKit.Engine;
using AetherOS.PetKit.Rendering;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.Aetherling.Screens.Games.Plummet;

/// <summary>Plummet: the companion falls down one endless shaft and the player steers it left and
/// right. A parachute opens the run at a walking pace while the crystals teach the steering, a fat
/// bird tears the chute, and the real fall begins. Hazards rise from the bottom of the screen, every
/// one telegraphed by its shadow; the ones that hurt cost one of three hearts that never come back,
/// the rest only shove, slow, hide or hold. The skill score is the whoosh, a pass within a whisker of
/// something that could have hurt, paid per chain step. Five palettes cross-fade with depth, and the
/// creature's attuned element is the one power, fired from a meter the points fill.
/// <para>The world is measured in metres down and lane fractions across (0 at the left wall's rim, 1
/// at the right's). The creature sits at a fixed height on screen and the camera follows its depth, so
/// a hazard's screen position is its depth minus the camera's, times the pixels a metre gets.</para></summary>
internal sealed partial class PlummetGame : IPetGame
{
    private const float ViewMetres = 36f;
    private const float PetScreenFraction = 0.34f;
    private const float LaneInset = 0.105f;
    private const float PetDesignPx = 46f;
    private const float PetHitFraction = 0.68f;
    private const float SteerSpeed = 1.15f;
    private const float SteerAccel = 9f;
    private const float FrostAccel = 2.2f;
    private const float ShoveDecay = 3.2f;
    private const float WhooshMarginDesignPx = 14f;
    private const float EndingSeconds = 1.8f;
    private const float HaystackLandAt = 0.9f;
    private const float BirdApproachSeconds = 2.4f;
    private const float BirdPeckSeconds = 1.6f;
    private const int BirdPecks = 3;

    /// <summary>After the last peck the torn chute holds for this long before it lets go, and then it
    /// drifts up and away over <see cref="ChuteDriftSeconds"/> while the fall gathers speed.</summary>
    private const float TearHoldSeconds = 0.9f;

    private const float ChuteDriftSeconds = 1.4f;
    private const float FloatTextSeconds = 0.9f;

    private enum Phase
    {
        Chute,
        Tear,
        Fall,
        Ending,
    }

    private sealed class FloatText(Vector2 at, string text, Vector4 colour, float scale)
    {
        public Vector2 At = at;
        public string Text = text;
        public Vector4 Colour = colour;
        public float Scale = scale;
        public float Age;
    }

    private sealed class Scrap
    {
        public Vector2 Offset;
        public Vector2 Vel;
        public float Spin;
        public float Angle;
        public int Variant;
        public float Age;
    }

    private readonly List<Hazard> _hazards = [];
    private readonly List<FloatText> _texts = [];
    private readonly List<Scrap> _scraps = [];
    private readonly ParticleFx _fx = new();

    private Random _rng = new();
    private AetherlingDto? _core;
    private Phase _phase = Phase.Chute;
    private float _t;
    private float _fallT;
    private float _depth;
    private float _speed;
    private float _x = 0.5f;
    private float _vx;
    private float _shove;
    private bool _facingLeft;
    private bool _diving;
    private int _lastDir;
    private int _wiggles;
    private int _hearts;
    private float _invuln;
    private float _flail;
    private float _endT;
    private float _shake;
    private float _depthPoints;
    private int _bonus;
    private int _chain;
    private int _longestChain;
    private float _cleanFrom;
    private float _whooshT;
    private int _whooshSide;
    private int _meter;
    private float _meterGlide;
    private AetherlingElement _element = AetherlingElement.Wind;
    private float _powerT;
    private AetherlingElement? _powerActive;
    private bool _bubble;
    private float _bubblePopT;
    private float _feather;
    private float _magnet;
    private float _frost;
    private float _bees;
    private float _kite;
    private float _shirt;
    private float _blush;
    private float _bunch;
    private float _slowT;
    private float _slowMul = 1f;
    private float _rain;
    private float _fog;
    private bool _inGeyser;
    private bool _inWaterfall;
    private bool _inSnow;
    private float _gustPush;
    private float _beeDrift;
    private float _beeDriftT;
    private float _birdT;
    private float _birdSide = 1f;
    private bool _chuteTorn;
    private bool _chuteGone;
    private float _nextHazardY;
    private float _nextCrystalY;
    private float _nextRareY;
    private int _rareIndex;
    private float _chuteCrystalY;
    private float _chuteBalloonY;
    private float _prevPetY;

    public ArcadeGame Id => ArcadeGame.Plummet;

    public bool Over { get; private set; }

    public int Score => (int)_depthPoints + _bonus;

    public int Metric1 => (int)_depth;

    public int Metric2 => _longestChain;

    public void SetCreature(AetherlingDto? core) => _core = core;

    public void Reset(Random rng)
    {
        _rng = rng;
        _hazards.Clear();
        _texts.Clear();
        _scraps.Clear();
        _fx.Clear();
        _phase = Phase.Chute;
        _t = 0f;
        _fallT = 0f;
        _depth = 0f;
        _speed = GameScoring.PlummetChuteSpeed;
        _x = 0.5f;
        _vx = 0f;
        _shove = 0f;
        _facingLeft = false;
        _diving = false;
        _lastDir = 0;
        _wiggles = 0;
        _hearts = GameScoring.PlummetHearts;
        _invuln = 0f;
        _flail = 0f;
        _endT = 0f;
        _shake = 0f;
        _depthPoints = 0f;
        _bonus = 0;
        _chain = 0;
        _longestChain = 0;
        _cleanFrom = 0f;
        _whooshT = 0f;
        _meter = 0;
        _meterGlide = 0f;
        var attuned = (AetherlingElement)PetState.AttunedElement(_core);
        _element = attuned == AetherlingElement.None ? AetherlingElement.Wind : attuned;
        _powerT = 0f;
        _powerActive = null;
        _bubble = false;
        _bubblePopT = 0f;
        _feather = 0f;
        _magnet = 0f;
        _frost = 0f;
        _bees = 0f;
        _kite = 0f;
        _shirt = 0f;
        _blush = 0f;
        _bunch = 0f;
        _slowT = 0f;
        _slowMul = 1f;
        _rain = 0f;
        _fog = 0f;
        _inGeyser = false;
        _inWaterfall = false;
        _inSnow = false;
        _gustPush = 0f;
        _beeDrift = 0f;
        _beeDriftT = 0f;
        _birdT = 0f;
        _birdSide = _rng.NextDouble() < 0.5 ? -1f : 1f;
        _chuteTorn = false;
        _chuteGone = false;
        _nextHazardY = 0f;
        _nextCrystalY = 0f;
        _nextRareY = 260f;
        _rareIndex = 0;
        _chuteCrystalY = 8f;
        _chuteBalloonY = 14f;
        _prevPetY = 0f;
        Over = false;
    }

    public void UpdateAndDraw(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float dt)
    {
        var geo = new Geometry(stage);
        if (!Over)
        {
            if (_phase != Phase.Ending)
            {
                Steer(ctx, stage, geo, dt);
            }
            Simulate(stage, geo, dt);
            if (_phase != Phase.Ending)
            {
                SpawnAhead(geo);
                UpdateHazards(stage, geo, dt);
                Collide(stage, geo);
            }
            TickTimers(dt);
        }

        DrawBackdrop(ctx, dl, stage, geo);
        DrawWalls(ctx, dl, stage, geo);
        DrawBridges(ctx, dl, stage, geo);
        DrawHazards(ctx, dl, stage, geo, behind: true);
        DrawShadows(dl, stage, geo);
        DrawPet(ctx, dl, stage, geo);
        DrawHazards(ctx, dl, stage, geo, behind: false);
        DrawScraps(ctx, dl, stage, geo, dt);
        DrawFx(dl, stage, dt);
        DrawWeather(ctx, dl, stage, geo);
        DrawTexts(dl, dt);
        DrawHud(ctx, dl, stage, geo);
        if (_phase == Phase.Fall)
        {
            GameScene.KeyGuide(dl, stage, _fallT);
        }
    }

    /// <summary>The frame's measurements: where the lane is, how big a metre and the creature are.</summary>
    private readonly struct Geometry
    {
        public readonly Vector2 Origin;
        public readonly Vector2 Size;
        public readonly float LaneLeft;
        public readonly float LaneWidth;
        public readonly float PxPerMetre;
        public readonly float PetPx;
        public readonly float PetHalfX;
        public readonly float PetHalfM;
        public readonly float PetScreenY;

        public Geometry(GameStage stage)
        {
            Origin = stage.Origin;
            Size = stage.Size;
            LaneLeft = stage.Origin.X + (stage.Size.X * LaneInset);
            LaneWidth = stage.Size.X * (1f - (2f * LaneInset));
            PxPerMetre = stage.Size.Y / ViewMetres;
            PetPx = Px(PetDesignPx);
            PetHalfX = PetPx * 0.5f * PetHitFraction / LaneWidth;
            PetHalfM = PetPx * 0.5f * PetHitFraction / PxPerMetre;
            PetScreenY = stage.Origin.Y + (stage.Size.Y * PetScreenFraction);
        }

        public float CameraTop(float depth) => depth - (ViewMetres * PetScreenFraction);

        public float ScreenX(float lane) => LaneLeft + (lane * LaneWidth);

        public float ScreenY(float depth, float metres) => PetScreenY + ((metres - depth) * PxPerMetre);
    }

    private static int PaletteIndex(float depth)
    {
        var index = 0;
        for (var i = 1; i < PlummetPieces.PaletteStartMetres.Length; i++)
        {
            if (depth >= PlummetPieces.PaletteStartMetres[i])
            {
                index = i;
            }
        }
        return index;
    }

    private float TerminalSpeed => MathF.Min(GameScoring.PlummetMaxSpeed,
        GameScoring.PlummetBaseSpeed + (_depth * GameScoring.PlummetSpeedPerMetre));

    private bool Phasing => _powerActive == AetherlingElement.Lightning && _powerT > 0f;

    private bool Steady => _powerActive == AetherlingElement.Earth && _powerT > 0f;

    private bool Frozen => _powerActive == AetherlingElement.Ice && _powerT > 0f;

    private void Steer(OsAppContext ctx, GameStage stage, Geometry geo, float dt)
    {
        var dir = 0;
        var dive = false;
        var fire = false;
        if (stage.InputActive)
        {
            var keys = ctx.Capabilities.Keyboard;
            var left = keys.IsDown(AppKey.A) || keys.IsDown(AppKey.Left);
            var right = keys.IsDown(AppKey.D) || keys.IsDown(AppKey.Right);
            if (left != right)
            {
                dir = right ? 1 : -1;
            }
            dive = keys.IsDown(AppKey.S) || keys.IsDown(AppKey.Down);
            fire = keys.WasPressed(AppKey.Space) || keys.WasPressed(AppKey.W) || keys.WasPressed(AppKey.Up)
                || keys.WasPressed(AppKey.E);

            // The mouse steers only while its button is held: a drag, never a hover, so the cursor
            // resting on the stage cannot pull the creature about.
            if (dir == 0 && ImGui.IsMouseDown(ImGuiMouseButton.Left))
            {
                var mouse = ImGui.GetIO().MousePos;
                var inside = mouse.X >= stage.Origin.X && mouse.X <= stage.Origin.X + stage.Size.X
                    && mouse.Y >= stage.Origin.Y && mouse.Y <= stage.Origin.Y + stage.Size.Y;
                if (inside)
                {
                    var aim = Math.Clamp((mouse.X - geo.LaneLeft) / geo.LaneWidth, 0f, 1f);
                    var diff = aim - _x;
                    if (MathF.Abs(diff) > geo.PetHalfX * 0.4f)
                    {
                        dir = diff > 0f ? 1 : -1;
                    }
                }
            }
        }

        if (dir != 0 && dir != _lastDir)
        {
            if (_lastDir != 0)
            {
                _wiggles++;
            }
            _lastDir = dir;
        }
        if (dir != 0)
        {
            _facingLeft = dir < 0;
        }

        var mul = 1f;
        if (_phase == Phase.Chute)
        {
            mul = 0.6f;
        }
        if (_frost > 0f && !Steady)
        {
            mul *= 0.7f;
        }
        if (_inSnow && !Steady)
        {
            mul *= 0.85f;
        }
        if (_powerActive == AetherlingElement.Wind && _powerT > 0f)
        {
            mul *= 1.5f;
        }
        var accel = _frost > 0f && !Steady ? FrostAccel : SteerAccel;
        var target = dir * SteerSpeed * mul;
        _vx += (target - _vx) * MathF.Min(1f, accel * dt);
        _diving = dive && _phase == Phase.Fall;

        if (fire && _meter >= GameScoring.PlummetPowerMeterPoints && _powerActive is null && _phase == Phase.Fall)
        {
            FirePower(stage, geo);
        }
    }

    private void Simulate(GameStage stage, Geometry geo, float dt)
    {
        _t += dt;
        if (_phase == Phase.Ending)
        {
            _endT += dt;
            _speed = MathF.Max(0f, _speed * (1f - MathF.Min(1f, dt * 4f)));
            if (_endT >= HaystackLandAt)
            {
                _speed = 0f;
            }
            _depth += _speed * dt;
            if (_endT >= EndingSeconds)
            {
                Over = true;
            }
            return;
        }

        var targetSpeed = _phase switch
        {
            Phase.Chute => GameScoring.PlummetChuteSpeed,
            Phase.Tear => float.Lerp(GameScoring.PlummetChuteSpeed, TerminalSpeed,
                Look.EaseInOut(Math.Clamp((_fallT - TearHoldSeconds) / (GameScoring.PlummetTearSeconds - TearHoldSeconds), 0f, 1f))),
            _ => TerminalSpeed,
        };
        if (_phase == Phase.Fall)
        {
            if (_diving)
            {
                targetSpeed *= GameScoring.PlummetDiveFactor;
            }
            if (_feather > 0f)
            {
                targetSpeed *= 0.5f;
            }
            if (_bunch > 0f)
            {
                targetSpeed *= 0.5f;
            }
            if (_kite > 0f)
            {
                targetSpeed *= 0.25f;
            }
            if (_slowT > 0f)
            {
                targetSpeed *= _slowMul;
            }
            if (_inGeyser)
            {
                targetSpeed *= 0.45f;
            }
            if (_inWaterfall)
            {
                targetSpeed *= 1.4f;
            }
            if (_powerActive == AetherlingElement.Wind && _powerT > 0f)
            {
                targetSpeed *= 0.6f;
            }
            if (_invuln > 0f)
            {
                targetSpeed *= 0.7f;
            }
        }
        var chase = targetSpeed < _speed ? 5f : 2.2f;
        _speed += (targetSpeed - _speed) * MathF.Min(1f, dt * chase);

        var fallen = _speed * dt;
        _prevPetY = _depth;
        _depth += fallen;
        if (_phase == Phase.Fall)
        {
            var perMetre = _diving ? GameScoring.PlummetDivePoints : 1f;
            var before = (int)_depthPoints;
            _depthPoints += fallen * perMetre;
            _meter += (int)_depthPoints - before;
            if (_depth - _cleanFrom >= GameScoring.PlummetCleanStretchMetres)
            {
                _cleanFrom += GameScoring.PlummetCleanStretchMetres;
                Award(GameScoring.PlummetCleanStretchPoints);
                var at = new Vector2(geo.ScreenX(_x), geo.PetScreenY - geo.PetPx - Px(8f));
                _texts.Add(new FloatText(at, Loc.T("os.aetherling_plummet_clean"), PlummetPieces.Gold, 0.95f));
            }
        }

        var shoveMul = Steady ? 0f : 1f;
        var beeMul = _bees > 0f && !Steady ? _beeDrift : 0f;
        _x += ((_vx + ((_shove + _gustPush + beeMul) * shoveMul)) * dt);
        var minX = geo.PetHalfX / PetHitFraction;
        _x = Math.Clamp(_x, minX, 1f - minX);
        _shove *= MathF.Max(0f, 1f - (dt * ShoveDecay));
        _gustPush = 0f;

        switch (_phase)
        {
            case Phase.Chute:
                SimulateChute(stage, geo, dt);
                break;
            case Phase.Tear:
                _fallT += dt;
                if (!_chuteGone && _fallT >= TearHoldSeconds)
                {
                    _chuteGone = true;
                    _flail = 0.7f;
                    stage.Sound(GameSound.Pop);
                    for (var i = 0; i < 6; i++)
                    {
                        _scraps.Add(new Scrap
                        {
                            Offset = new Vector2(((float)_rng.NextDouble() - 0.5f) * geo.PetPx * 1.6f, -geo.PetPx * 1.8f),
                            Vel = new Vector2(((float)_rng.NextDouble() - 0.5f) * Px(60f), -Px(30f) - ((float)_rng.NextDouble() * Px(40f))),
                            Spin = ((float)_rng.NextDouble() - 0.5f) * 5f,
                            Variant = i % 3,
                        });
                    }
                }
                if (_fallT >= GameScoring.PlummetTearSeconds)
                {
                    _phase = Phase.Fall;
                    _fallT = 0f;
                    _cleanFrom = _depth;
                }
                break;
            case Phase.Fall:
                _fallT += dt;
                break;
        }
    }

    /// <summary>The slow opening: crystals in a zigzag teach the steering, balloons drift past, and near
    /// the end the fat bird flies in, pecks the chute and tears it.</summary>
    private void SimulateChute(GameStage stage, Geometry geo, float dt)
    {
        while (_chuteCrystalY < geo.CameraTop(_depth) + ViewMetres + 6f)
        {
            var wave = MathF.Sin(_chuteCrystalY * 0.22f);
            AddPickup(Kind.Crystal, 0.5f + (wave * 0.28f), _chuteCrystalY);
            _chuteCrystalY += 4.5f;
        }
        while (_chuteBalloonY < geo.CameraTop(_depth) + ViewMetres + 6f)
        {
            var side = _rng.NextDouble() < 0.5 ? 0.14f : 0.86f;
            AddHazard(Kind.Balloon, side + (((float)_rng.NextDouble() - 0.5f) * 0.12f), _chuteBalloonY,
                variant: _rng.Next(3));
            _chuteBalloonY += 7f + ((float)_rng.NextDouble() * 4f);
        }

        var birdAt = GameScoring.PlummetChuteSeconds - BirdApproachSeconds - BirdPeckSeconds;
        if (_t < birdAt)
        {
            return;
        }
        _birdT += dt;
        if (!_chuteTorn && _birdT >= BirdApproachSeconds + BirdPeckSeconds)
        {
            _chuteTorn = true;
            _phase = Phase.Tear;
            _fallT = 0f;
            stage.Sound(GameSound.Tear);
            var cam = geo.CameraTop(_depth);
            _nextHazardY = cam + ViewMetres + 10f;
            _nextCrystalY = cam + ViewMetres + 22f;
        }
    }

    private void TickTimers(float dt)
    {
        _invuln = MathF.Max(0f, _invuln - dt);
        _flail = MathF.Max(0f, _flail - dt);
        _shake = MathF.Max(0f, _shake - dt);
        _whooshT = MathF.Max(0f, _whooshT - dt);
        _feather = MathF.Max(0f, _feather - dt);
        _magnet = MathF.Max(0f, _magnet - dt);
        _frost = MathF.Max(0f, _frost - dt);
        _shirt = MathF.Max(0f, _shirt - dt);
        _blush = MathF.Max(0f, _blush - dt);
        _bunch = MathF.Max(0f, _bunch - dt);
        _slowT = MathF.Max(0f, _slowT - dt);
        _rain = MathF.Max(0f, _rain - dt);
        _fog = MathF.Max(0f, _fog - dt);
        _bubblePopT = MathF.Max(0f, _bubblePopT - dt);
        _meterGlide += (Math.Clamp(_meter / (float)GameScoring.PlummetPowerMeterPoints, 0f, 1f) - _meterGlide)
            * MathF.Min(1f, dt * 6f);
        if (_bees > 0f)
        {
            _bees = MathF.Max(0f, _bees - dt);
            _beeDriftT -= dt;
            if (_beeDriftT <= 0f)
            {
                _beeDriftT = 0.3f;
                _beeDrift = ((float)_rng.NextDouble() - 0.5f) * 1.4f;
            }
        }
        if (_kite > 0f)
        {
            _kite = MathF.Max(0f, _kite - dt);
            if (_wiggles >= 4)
            {
                _kite = 0f;
            }
        }
        if (_powerActive is not null)
        {
            _powerT = MathF.Max(0f, _powerT - dt);
            if (_powerT <= 0f && _powerActive != AetherlingElement.Water)
            {
                _powerActive = null;
            }
            else if (_powerActive == AetherlingElement.Water && !_bubble)
            {
                _powerActive = null;
            }
        }
    }

    private void Award(int points)
    {
        _bonus += points;
        _meter += points;
    }

    private void FirePower(GameStage stage, Geometry geo)
    {
        _meter -= GameScoring.PlummetPowerMeterPoints;
        _powerActive = _element;
        _powerT = _element switch
        {
            AetherlingElement.Fire => 6f,
            AetherlingElement.Earth => 8f,
            AetherlingElement.Lightning => 2f,
            AetherlingElement.Wind => 6f,
            AetherlingElement.Ice => 8f,
            _ => 1f,
        };
        if (_element == AetherlingElement.Water)
        {
            _bubble = true;
        }
        stage.Sound(GameSound.Power);
        var at = new Vector2(geo.ScreenX(_x), geo.PetScreenY - geo.PetPx - Px(10f));
        _texts.Add(new FloatText(at, Loc.T($"os.aetherling_plummet_power_{PlummetPieces.ElementName(_element)}"),
            PlummetPieces.ElementColour(_element), 1.05f));
        if (!stage.ReduceMotion)
        {
            var fx = GameScene.FxPoint(PetCentre(geo), FxBottom(stage), stage.Size.Y);
            _fx.BurstRadial(ParticleKind.Sparkle, fx, 14, PlummetPieces.ElementColour(_element), 18f, 90f, sizeScale: 0.4f);
            _fx.Emit(ParticleKind.Ring, fx, PlummetPieces.ElementColour(_element) with { W = 0.9f }, 60f, sizeScale: 0.5f);
        }
    }

    /// <summary>Something that hurts touched the creature: a heart gone, a breath of safety, the chain
    /// lost, and on the last heart the fall winds down into the haystack.</summary>
    private void Bonk(GameStage stage, Geometry geo)
    {
        if (_invuln > 0f || Phasing)
        {
            return;
        }
        BreakChain();
        _cleanFrom = _depth;
        if (_bubble)
        {
            _bubble = false;
            _bubblePopT = 0.4f;
            _invuln = GameScoring.PlummetInvulnerableSeconds;
            stage.Sound(GameSound.Pop);
            return;
        }
        _hearts--;
        _invuln = GameScoring.PlummetInvulnerableSeconds;
        _flail = 0.6f;
        _shake = stage.ReduceMotion ? 0f : 0.35f;
        _speed = MathF.Max(6f, _speed * 0.5f);
        stage.Sound(GameSound.Bonk);
        if (!stage.ReduceMotion)
        {
            var fx = GameScene.FxPoint(PetCentre(geo), FxBottom(stage), stage.Size.Y);
            _fx.Burst(ParticleKind.Mote, fx, 8, new Vector4(0.7f, 0.7f, 0.76f, 0.8f), 40f, sizeScale: 0.5f);
        }
        if (_hearts <= 0)
        {
            _phase = Phase.Ending;
            _endT = 0f;
            _powerActive = null;
            _powerT = 0f;
        }
    }

    /// <summary>A bother touched the creature: no heart, but the chain and the clean stretch are gone.</summary>
    private void Bother()
    {
        BreakChain();
        _cleanFrom = _depth;
    }

    private void BreakChain()
    {
        _chain = 0;
    }

    private void Whoosh(GameStage stage, Geometry geo, int side)
    {
        if (Phasing)
        {
            return;
        }
        _chain++;
        _longestChain = Math.Max(_longestChain, _chain);
        var step = Math.Min(_chain, GameScoring.PlummetWhooshChainCap);
        var points = GameScoring.PlummetWhooshPoints * step;
        Award(points);
        _whooshT = 0.35f;
        _whooshSide = side;
        stage.Sound(GameSound.Whoosh);
        if (_chain == 5)
        {
            stage.Sound(GameSound.Chirp);
        }
        var at = new Vector2(geo.ScreenX(_x) + (side * geo.PetPx * 0.9f), geo.PetScreenY - (geo.PetPx * 0.6f));
        var label = _chain > 1
            ? string.Format(Loc.T("os.aetherling_plummet_whoosh_chain"), points, _chain)
            : $"+{points}";
        _texts.Add(new FloatText(at, label, PlummetPieces.Gold, _chain >= 5 ? 1.15f : 0.95f));
        if (!stage.ReduceMotion)
        {
            var fx = GameScene.FxPoint(at, FxBottom(stage), stage.Size.Y);
            _fx.Burst(ParticleKind.Sparkle, fx, 4, Look.Spark, 20f, sizeScale: 0.35f);
        }
    }

    private void Collect(GameStage stage, Geometry geo, Hazard pickup)
    {
        var doubled = _powerActive == AetherlingElement.Fire && _powerT > 0f ? 2 : 1;
        switch (pickup.Kind)
        {
            case Kind.Crystal:
                Award(GameScoring.PlummetCrystalPoints * doubled);
                stage.Sound(GameSound.Crystal);
                break;
            case Kind.Prism:
                Award(GameScoring.PlummetPrismPoints * doubled);
                stage.Sound(GameSound.BigCrystal);
                _texts.Add(new FloatText(HazardScreen(geo, pickup), $"+{GameScoring.PlummetPrismPoints * doubled}",
                    Look.Crystal, 0.9f));
                break;
            case Kind.Feather:
                _feather = 5f;
                Bother();
                stage.Sound(GameSound.Jump);
                _texts.Add(new FloatText(HazardScreen(geo, pickup), Loc.T("os.aetherling_plummet_feather"),
                    Look.CrystalPale, 0.9f));
                break;
            case Kind.Magnet:
                _magnet = 6f;
                stage.Sound(GameSound.LevelUp);
                _texts.Add(new FloatText(HazardScreen(geo, pickup), Loc.T("os.aetherling_plummet_magnet"),
                    Look.CrystalPale, 0.9f));
                break;
        }
        if (!stage.ReduceMotion)
        {
            var fx = GameScene.FxPoint(HazardScreen(geo, pickup), FxBottom(stage), stage.Size.Y);
            _fx.Burst(ParticleKind.Sparkle, fx, pickup.Kind == Kind.Prism ? 8 : 4, Look.Crystal, 16f, sizeScale: 0.3f);
        }
    }

    private Vector2 PetCentre(Geometry geo) => new(geo.ScreenX(_x), geo.PetScreenY - (geo.PetPx * 0.5f));

    private Vector2 HazardScreen(Geometry geo, Hazard h) => new(geo.ScreenX(h.X), geo.ScreenY(_depth, h.Y));

    private static Vector2 FxBottom(GameStage stage) =>
        new(stage.Origin.X + (stage.Size.X * 0.5f), stage.Origin.Y + stage.Size.Y);

    private Vector2 Shake(GameStage stage)
    {
        if (_shake <= 0f || stage.ReduceMotion)
        {
            return Vector2.Zero;
        }
        var t = (float)ImGui.GetTime();
        var amp = Px(4f) * _shake;
        return new Vector2(MathF.Sin(t * 71f) * amp, MathF.Cos(t * 53f) * amp);
    }

    private void DrawPet(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Geometry geo)
    {
        var shake = Shake(stage);
        var bottom = new Vector2(geo.ScreenX(_x), geo.PetScreenY) + shake;
        var petPx = geo.PetPx;
        var time = ImGui.GetTime();

        if (_phase == Phase.Ending)
        {
            DrawHaystack(ctx, dl, stage, geo, bottom);
        }

        if (_phase == Phase.Chute || (_phase == Phase.Tear && _fallT < TearHoldSeconds + ChuteDriftSeconds))
        {
            DrawChute(ctx, dl, stage, geo, bottom, time);
        }

        if (_powerActive is { } element && _powerT > 0f && element != AetherlingElement.Water)
        {
            var pulse = stage.ReduceMotion ? 0.5f : Look.Breathe(time, 0.9f);
            var colour = PlummetPieces.ElementColour(element);
            var centre = bottom - new Vector2(0f, petPx * 0.5f);
            if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, $"aura_{PlummetPieces.ElementName(element)}", centre,
                petPx * (1.9f + (0.1f * pulse)), alpha: 0.85f, angle: stage.ReduceMotion ? 0f : (float)(time * 0.6)))
            {
                Look.Halo(dl, centre, petPx * 1.2f, colour, 0.35f + (0.15f * pulse), 5);
            }
        }

        var blink = _invuln > 0f && !stage.ReduceMotion && ((int)(time * 14) % 2 == 0);
        var alpha = blink ? 0.45f : 1f;
        var pose = new PetPose { Scale = Vector2.One, FlipX = _facingLeft };
        var fraction = MathF.Abs(_vx) / SteerSpeed;
        if (_phase == Phase.Ending)
        {
            pose.CellIndex = GameScene.Cell(stage.Manifest, "nap", 0f);
        }
        else if (_flail > 0f)
        {
            pose.CellIndex = GameScene.Cell(stage.Manifest, "boop", 0.5f);
            if (!stage.ReduceMotion)
            {
                var wob = MathF.Sin(_flail * 40f) * 0.12f;
                pose.Scale = new Vector2(1f + wob, 1f - wob);
            }
        }
        else if (_phase == Phase.Chute)
        {
            pose.CellIndex = GameScene.Cell(stage.Manifest, "idle", stage.ReduceMotion ? 0f : (float)(time * 0.5 % 1.0));
            if (!stage.ReduceMotion)
            {
                pose.Offset = new Vector2(0f, MathF.Sin((float)time * 2.1f) * 3f);
            }
        }
        else if (_diving)
        {
            pose.CellIndex = GameScene.Cell(stage.Manifest, "hop", 0.75f);
            pose.Scale = stage.ReduceMotion ? Vector2.One : new Vector2(0.84f, 1.2f);
        }
        else
        {
            pose.CellIndex = GameScene.Cell(stage.Manifest, "hop", 0.3f + (0.25f * fraction));
            pose.Scale = stage.ReduceMotion ? Vector2.One : new Vector2(0.94f + (0.04f * fraction), 1.08f);
        }
        if (_kite > 0f && !stage.ReduceMotion)
        {
            pose.Offset += new Vector2(MathF.Sin((float)time * 18f) * 4f, 0f);
        }

        stage.Runtime.Draw(dl, ctx.Capabilities.Textures, bottom, petPx, pose, props: false, alpha: alpha);

        var centreP = bottom - new Vector2(0f, petPx * 0.5f);
        if (_shirt > 0f)
        {
            if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "shirt_on_face", centreP - new Vector2(0f, petPx * 0.1f),
                petPx * 0.9f, alpha: MathF.Min(1f, _shirt * 3f)))
            {
                PlummetPieces.Block(dl, centreP, new Vector2(petPx * 0.4f, petPx * 0.32f), PlummetPieces.Cloud, MathF.Min(1f, _shirt * 3f));
            }
        }
        if (_chain >= 5 && _phase == Phase.Fall)
        {
            PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "wideeyes", centreP - new Vector2(0f, petPx * 0.12f),
                petPx * 0.32f, flipX: _facingLeft);
        }
        if (_bunch > 0f)
        {
            var at = centreP - new Vector2(petPx * 0.1f, petPx * 1.25f);
            if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "balloon_bunch", at, petPx * 1.5f))
            {
                for (var i = 0; i < 3; i++)
                {
                    dl.AddCircleFilled(at + new Vector2((i - 1) * petPx * 0.3f, 0f), petPx * 0.22f,
                        Look.U32(new Vector4(1f, 0.5f + (i * 0.2f), 0.55f, 0.9f)), 18);
                }
            }
        }
        if (_kite > 0f)
        {
            var at = centreP - new Vector2(0f, petPx * 1.1f);
            if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "kite", at, petPx * 1.4f))
            {
                PlummetPieces.Block(dl, at, new Vector2(petPx * 0.4f, petPx * 0.5f), Look.Spark);
            }
        }
        if (_bubble)
        {
            var pulse = stage.ReduceMotion ? 0.5f : Look.Breathe(time, 1.4f);
            if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "bubble", centreP, petPx * (1.7f + (0.06f * pulse)), alpha: 0.9f))
            {
                dl.AddCircle(centreP, petPx * 0.85f, Look.U32(PlummetPieces.ElementColour(AetherlingElement.Water), 0.8f), 40, Px(2f));
            }
        }
        else if (_bubblePopT > 0f)
        {
            var p = 1f - (_bubblePopT / 0.4f);
            var frame = p < 0.5f ? 0 : 1;
            if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, $"bubble_pop_{frame}", centreP, petPx * (1.7f + (0.5f * p)), alpha: 1f - p))
            {
                dl.AddCircle(centreP, petPx * (0.85f + (0.5f * p)), Look.U32(Look.CrystalPale, 1f - p), 40, Px(2f));
            }
        }
        if (_feather > 0f)
        {
            var sway = stage.ReduceMotion ? 0f : MathF.Sin((float)time * 3f) * 0.2f;
            PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "feather", centreP - new Vector2(petPx * 0.7f, petPx * 0.9f),
                petPx * 0.55f, alpha: MathF.Min(1f, _feather), angle: sway);
        }
        if (_magnet > 0f)
        {
            Look.Halo(dl, centreP, petPx * 1.6f, Look.Crystal, 0.12f * MathF.Min(1f, _magnet), 3);
        }
        if (_whooshT > 0f)
        {
            var p = _whooshT / 0.35f;
            var at = centreP + new Vector2(_whooshSide * petPx * 0.95f, petPx * (0.2f - (0.5f * (1f - p))));
            if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "whoosh_streak", at, petPx * 0.36f, alpha: p, flipX: _whooshSide < 0))
            {
                dl.AddLine(at - new Vector2(0f, petPx * 0.4f), at + new Vector2(0f, petPx * 0.4f), Look.U32(Look.CrystalPale, p), Px(2f));
            }
        }
        if (_blush > 0f)
        {
            Look.Halo(dl, centreP, petPx * 0.7f, PlummetPieces.Heart, 0.2f * MathF.Min(1f, _blush * 2f), 3);
        }
        if (_bees > 0f)
        {
            DrawBeeSwarm(ctx, dl, stage, centreP - new Vector2(0f, petPx * 0.9f), petPx * 0.9f, time, MathF.Min(1f, _bees * 2f));
        }
    }

    private void DrawChute(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Geometry geo, Vector2 bottom, double time)
    {
        var petPx = geo.PetPx;
        var chuteH = petPx * 2.3f;
        var sway = stage.ReduceMotion ? 0f : MathF.Sin((float)time * 1.3f) * 0.06f;
        var centre = bottom - new Vector2(0f, petPx + (chuteH * 0.5f) - (petPx * 0.05f));
        var tearing = _phase == Phase.Tear;
        var pecking = _birdT > BirdApproachSeconds && !tearing;

        // Three pecks, each a jolt of the canopy; the tear shows on the last one. Once torn the chute
        // shivers for a moment, then lets go and drifts up out of the frame while the fall gathers.
        var peckPhase = pecking ? Math.Clamp((_birdT - BirdApproachSeconds) / BirdPeckSeconds, 0f, 1f) : 0f;
        var peckWave = pecking && !stage.ReduceMotion ? MathF.Max(0f, MathF.Sin(peckPhase * BirdPecks * MathF.Tau)) : 0f;
        var name = tearing ? "chute_tear_1" : pecking && peckPhase > 0.62f ? "chute_tear_0" : "chute_open";
        var alpha = 1f;
        if (tearing)
        {
            if (_fallT < TearHoldSeconds)
            {
                sway += stage.ReduceMotion ? 0f : MathF.Sin(_fallT * 34f) * 0.05f;
            }
            else
            {
                var drift = (_fallT - TearHoldSeconds) / ChuteDriftSeconds;
                alpha = MathF.Max(0f, 1f - drift);
                centre += new Vector2(_birdSide * drift * petPx * 0.8f, -Look.EaseOut(drift) * petPx * 4.5f);
                sway += drift * 0.5f * _birdSide;
            }
        }
        else if (pecking)
        {
            centre += new Vector2(_birdSide * peckWave * petPx * 0.12f, peckWave * petPx * 0.08f);
        }
        if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, name, centre, chuteH, alpha: alpha, angle: sway)
            && !PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "chute_open", centre, chuteH, alpha: alpha, angle: sway))
        {
            var top = centre - new Vector2(0f, chuteH * 0.5f);
            dl.AddCircleFilled(top + new Vector2(0f, chuteH * 0.3f), chuteH * 0.42f, Look.U32(Look.Crystal, 0.8f * alpha), 32);
            for (var i = -1; i <= 1; i++)
            {
                dl.AddLine(top + new Vector2(i * chuteH * 0.36f, chuteH * 0.36f), bottom - new Vector2(0f, petPx * 0.9f),
                    Look.U32(Look.CrystalPale, 0.8f * alpha), Px(1.2f));
            }
        }

        var birdAt = GameScoring.PlummetChuteSeconds - BirdApproachSeconds - BirdPeckSeconds;
        if (_t < birdAt && !tearing)
        {
            return;
        }
        var chuteTop = centre - new Vector2(0f, chuteH * 0.45f);
        var start = new Vector2(stage.Origin.X + (_birdSide > 0f ? stage.Size.X + petPx : -petPx), chuteTop.Y - (petPx * 0.6f));
        var peckSpot = chuteTop + new Vector2(_birdSide * petPx * 0.7f, petPx * 0.1f);
        Vector2 at;
        var frame = stage.ReduceMotion ? 0 : (int)(time * 9) % 3;
        var name2 = $"fatbird_{frame}";
        if (_birdT < BirdApproachSeconds)
        {
            at = Vector2.Lerp(start, peckSpot, Look.EaseOut(_birdT / BirdApproachSeconds));
        }
        else if (!tearing)
        {
            at = peckSpot + new Vector2(-_birdSide * petPx * 0.16f * peckWave, peckWave * petPx * 0.06f);
            name2 = peckWave > 0.3f ? "fatbird_peck" : $"fatbird_{frame}";
        }
        else
        {
            var leave = _fallT / GameScoring.PlummetTearSeconds;
            at = peckSpot + new Vector2(_birdSide * leave * stage.Size.X * 0.9f, -leave * petPx * 3f + (MathF.Sin(leave * 20f) * petPx * 0.2f));
        }
        if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, name2, at, petPx * 1.05f, flipX: _birdSide < 0f)
            && !PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "fatbird_0", at, petPx * 1.05f, flipX: _birdSide < 0f))
        {
            dl.AddCircleFilled(at, petPx * 0.42f, Look.U32(Look.Spark), 24);
            dl.AddCircleFilled(at + new Vector2(-_birdSide * petPx * 0.12f, -petPx * 0.08f), petPx * 0.06f, Look.U32(Look.Void), 8);
        }
    }

    private void DrawHaystack(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Geometry geo, Vector2 bottom)
    {
        var p = Look.EaseOut(MathF.Min(1f, _endT / HaystackLandAt));
        var h = geo.PetPx * 1.6f;
        var y = float.Lerp(stage.Origin.Y + stage.Size.Y + h, bottom.Y + (h * 0.3f), p);
        var centre = new Vector2(bottom.X, y);
        if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "haystack", centre, h))
        {
            var hay = new Vector4(0.85f, 0.7f, 0.35f, 1f);
            dl.AddCircleFilled(centre + new Vector2(0f, h * 0.1f), h * 0.55f, Look.U32(hay), 36);
            dl.AddCircleFilled(centre + new Vector2(-h * 0.4f, h * 0.25f), h * 0.35f, Look.U32(hay), 24);
            dl.AddCircleFilled(centre + new Vector2(h * 0.4f, h * 0.25f), h * 0.35f, Look.U32(hay), 24);
        }
    }

    private void DrawScraps(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Geometry geo, float dt)
    {
        if (_scraps.Count == 0)
        {
            return;
        }
        var petCentre = PetCentre(geo);
        for (var i = _scraps.Count - 1; i >= 0; i--)
        {
            var s = _scraps[i];
            s.Age += dt;
            s.Offset += s.Vel * dt;
            s.Vel += new Vector2(MathF.Sin(s.Age * 6f + i) * Px(30f), -Px(10f)) * dt;
            s.Angle += s.Spin * dt;
            if (s.Age > 2.4f)
            {
                _scraps.RemoveAt(i);
                continue;
            }
            var alpha = MathF.Min(1f, (2.4f - s.Age) / 0.6f);
            var at = petCentre + s.Offset;
            if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, $"chute_scrap_{s.Variant}", at, geo.PetPx * 0.45f, alpha: alpha, angle: s.Angle))
            {
                dl.AddCircleFilled(at, geo.PetPx * 0.12f, Look.U32(Look.Crystal, alpha), 10);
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

    private void DrawHud(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Geometry geo)
    {
        // The sky palette is bright, so the readout sits on its own dim plate rather than on bare art.
        var depthText = string.Format(Loc.T("os.aetherling_plummet_metres"), ((int)_depth).ToString("N0"));
        var centreX = stage.Origin.X + (stage.Size.X * 0.5f);
        var scoreText = Score.ToString("N0");
        var lineH = ImGui.GetTextLineHeight();
        var plateW = MathF.Max(ImGui.CalcTextSize(scoreText).X * 1.05f, ImGui.CalcTextSize(depthText).X * 0.85f) + Px(36f);
        var plateH = (lineH * 1.05f) + (lineH * 0.85f) + Px(16f);
        var plateTL = new Vector2(centreX - (plateW * 0.5f), stage.Origin.Y + Px(8f));
        dl.AddRectFilled(plateTL, plateTL + new Vector2(plateW, plateH), Look.U32(new Vector4(0.01f, 0.015f, 0.03f, 0.5f)), plateH * 0.35f);
        dl.AddRect(plateTL, plateTL + new Vector2(plateW, plateH), Look.U32(Look.Crystal, 0.35f), plateH * 0.35f, ImDrawFlags.RoundCornersAll, Px(1f));
        Look.Centred(dl, scoreText, centreX, plateTL.Y + Px(6f), Look.U32(Look.CrystalPale), 1.05f);
        Look.Centred(dl, depthText, centreX, plateTL.Y + Px(8f) + (lineH * 1.05f), Look.U32(Look.Body, 0.85f), 0.85f);
        GameScene.Hearts(dl, stage, _hearts, GameScoring.PlummetHearts);

        if (_chain >= 2)
        {
            var y = plateTL.Y + plateH + Px(6f);
            Look.Pill(dl, string.Format(Loc.T("os.aetherling_plummet_chain"), _chain), centreX, y, PlummetPieces.Gold, 1f, 0.85f);
        }

        DrawMeter(ctx, dl, stage, geo);

        if (_phase == Phase.Chute && _t > 1.5f)
        {
            var alpha = MathF.Min(1f, (_t - 1.5f) / 0.6f);
            var tip = Loc.T("os.aetherling_plummet_chute_tip");
            var wrap = stage.Size.X - Px(96f);
            var tipH = Look.WrappedHeight(tip, wrap, 0.95f);
            var y = stage.Origin.Y + (stage.Size.Y * 0.62f);
            var tl = new Vector2(stage.Origin.X + Px(30f), y - Px(10f));
            var br = new Vector2(stage.Origin.X + stage.Size.X - Px(30f), y + tipH + Px(10f));
            dl.AddRectFilled(tl, br, Look.U32(new Vector4(0.01f, 0.015f, 0.03f, 0.6f * alpha)), Px(12f));
            dl.AddRect(tl, br, Look.U32(new Vector4(1f, 1f, 1f, 0.1f * alpha)), Px(12f), ImDrawFlags.RoundCornersAll, Px(1f));
            Look.CentredWrapped(dl, tip, centreX, y, wrap, Look.U32(Look.CrystalPale, 0.95f * alpha), 0.95f);
        }
    }

    /// <summary>The power meter at the foot of the stage: a ring in the element's colour that fills with
    /// points, and once full pulses and names the key that fires it.</summary>
    private void DrawMeter(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Geometry geo)
    {
        var side = Px(40f);
        var centre = new Vector2(stage.Origin.X + Px(34f), stage.Origin.Y + stage.Size.Y - Px(36f));
        var colour = PlummetPieces.ElementColour(_element);
        var ready = _meter >= GameScoring.PlummetPowerMeterPoints && _powerActive is null;
        var time = ImGui.GetTime();
        var pulse = ready && !stage.ReduceMotion ? Look.Breathe(time, 0.8f) : 0f;

        dl.AddCircleFilled(centre, side * 0.5f, Look.U32(new Vector4(0f, 0f, 0f, 0.35f)), 32);
        if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "meter_ring", centre, side * 1.08f, alpha: 0.9f))
        {
            dl.AddCircle(centre, side * 0.5f, Look.U32(Look.CrystalPale, 0.35f), 32, Px(2f));
        }
        var fill = _powerActive is not null ? 0f : _meterGlide;
        if (fill > 0.01f)
        {
            var radius = side * 0.44f;
            var from = -MathF.PI * 0.5f;
            dl.PathArcTo(centre, radius, from, from + (MathF.Tau * fill), 40);
            dl.PathStroke(Look.U32(colour, 0.95f), ImDrawFlags.None, Px(3.4f + (1.5f * pulse)));
        }
        if (_powerActive is not null && _powerT > 0f)
        {
            var left = _powerT / _element switch
            {
                AetherlingElement.Fire => 6f,
                AetherlingElement.Earth => 8f,
                AetherlingElement.Lightning => 2f,
                AetherlingElement.Wind => 6f,
                AetherlingElement.Ice => 8f,
                _ => 1f,
            };
            var radius = side * 0.44f;
            var from = -MathF.PI * 0.5f;
            dl.PathArcTo(centre, radius, from, from + (MathF.Tau * Math.Clamp(left, 0f, 1f)), 40);
            dl.PathStroke(Look.U32(Look.CrystalPale, 0.9f), ImDrawFlags.None, Px(2.4f));
        }
        if (ready)
        {
            Look.Halo(dl, centre, side * 0.9f, colour, 0.25f + (0.2f * pulse), 4);
        }
        dl.AddCircleFilled(centre, side * 0.2f + (side * 0.03f * pulse), Look.U32(colour, ready ? 1f : 0.55f), 20);

        if (ready)
        {
            var label = Loc.T("os.aetherling_plummet_power_ready");
            var x = centre.X + side * 0.7f;
            dl.AddText(ImGui.GetFont(), ImGui.GetFontSize() * 0.88f, new Vector2(x + 1f, centre.Y - (ImGui.GetTextLineHeight() * 0.44f) + 1f),
                Look.U32(Look.Void, 0.6f), label);
            dl.AddText(ImGui.GetFont(), ImGui.GetFontSize() * 0.88f, new Vector2(x, centre.Y - (ImGui.GetTextLineHeight() * 0.44f)),
                Look.U32(colour), label);
        }
    }

    /// <summary>The rain sheet and the fog bank the bothers put over the view, and the frost's tint.</summary>
    private void DrawWeather(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Geometry geo)
    {
        var time = ImGui.GetTime();
        if (_rain > 0f)
        {
            var alpha = MathF.Min(1f, MathF.Min(_rain, 3f - _rain) * 2f) * 0.85f;
            var scroll = stage.ReduceMotion ? 0f : (float)(time * Px(700f));
            if (!PlummetPieces.Layer(ctx, dl, stage.AssetRoot, "rain_strip", stage.Origin.X, stage.Size.X, stage.Origin.Y,
                stage.Size.Y, -scroll * 0.5f, alpha))
            {
                dl.AddRectFilled(stage.Origin, stage.Origin + stage.Size, Look.U32(new Vector4(0.5f, 0.6f, 0.8f, 0.35f * alpha)));
            }
        }
        if (_fog > 0f)
        {
            var alpha = MathF.Min(1f, MathF.Min(_fog, 3f - _fog) * 2f) * 0.92f;
            var drift = stage.ReduceMotion ? 0f : MathF.Sin((float)time * 0.4f) * stage.Size.X * 0.06f;
            var fogH = stage.Size.X * (640f / 928f);
            var drawn = false;
            for (var y = stage.Origin.Y - (fogH * 0.3f); y < stage.Origin.Y + stage.Size.Y; y += fogH * 0.8f)
            {
                drawn |= PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "fog",
                    new Vector2(stage.Origin.X + (stage.Size.X * 0.5f) + drift, y + (fogH * 0.5f)), fogH, stage.Size.X * 1.2f, alpha);
            }
            if (!drawn)
            {
                dl.AddRectFilled(stage.Origin, stage.Origin + stage.Size, Look.U32(new Vector4(0.8f, 0.82f, 0.88f, 0.6f * alpha)));
            }
        }
        if (_frost > 0f && !Steady)
        {
            var alpha = MathF.Min(1f, _frost) * 0.22f;
            dl.AddRectFilled(stage.Origin, stage.Origin + stage.Size, Look.U32(new Vector4(0.7f, 0.9f, 1f, alpha)));
        }
    }
}
