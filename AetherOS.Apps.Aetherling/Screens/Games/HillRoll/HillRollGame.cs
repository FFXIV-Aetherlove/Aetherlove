using System;
using System.Collections.Generic;
using System.Numerics;
using AetherLove.Shared.Arcade;
using AetherOS.PetKit.Rendering;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.Aetherling.Screens.Games.HillRoll;

/// <summary>Hill Roll: a mine cart runner. The cart drives itself over generated hills, faster
/// downhill and slower uphill, and faster the longer it rides. The player has two verbs: Space, W or
/// Up jumps, S or Down held ducks. Rocks and gaps are jumped, beams and stalactites are ducked, thorn puffs
/// float where a jump goes. Any hit costs one of three hearts and the cart respawns on the spot
/// after the screen's 3-2-1. A Fork floats an upper rail over the track, reached only by jumping off
/// its Ramp, and carries the richest crystal line. The pasture's first stretch is a scripted
/// tutorial. Score is metres, crystals and hazards cleared; the run ends on the last heart.</summary>
internal sealed partial class HillRollGame : IPetGame
{
    private const float Gravity = 22f;
    private const float FeatherGravity = 12f;

    /// <summary>Metres per second squared gained per unit of downhill slope, lost per unit uphill.</summary>
    private const float SlopeAccel = 8f;

    /// <summary>Metres per second gained per metre the cart comes down between taking off and landing,
    /// so a drop off a ledge or into a lower landing is felt as speed.</summary>
    private const float DropBoost = 0.45f;

    /// <summary>Per second, the share of the speed above base that bleeds away on level rails.</summary>
    private const float Friction = 0.35f;
    private const float JumpVy = 14f;
    private const float AutoAimRate = 2.2f;

    /// <summary>How much harder than gravity the road has to pull away before the wheels let go.</summary>
    private const float GroundStick = 1.1f;

    /// <summary>How far below a gap's lips the cart may sink before it is falling. Small: at 1.5 m a fast
    /// cart crossed a whole gap before it had sunk that far, and no gap could be fallen into (owner,
    /// 2026-09-21).</summary>
    private const float FallDepth = 0.5f;

    /// <summary>How far under a step's top the cart may meet its riser and still roll up onto it.</summary>
    private const float WallClear = 0.6f;
    private const int TotalLives = 3;
    private const float TumbleSeconds = 0.9f;
    private const float EndingSeconds = 1.4f;
    private const float InvulnSeconds = 2f;
    private const float ShieldGraceSeconds = 1.2f;
    private const float SlowMoSeconds = 1.4f;
    private const float SlowMoScale = 0.4f;
    private const float SweepMetres = 30f;
    private const float RingSeconds = 3f;

    /// <summary>What a ring does to the speed: 15 percent on top, never past the ceiling, and the base
    /// times this as a floor while it lasts. It threw the cart to the ceiling at first, far too much
    /// once the speed had no top (owner, 2026-09-21).</summary>
    private const float RingBoost = 1.15f;
    private const float PowerSeconds = 8f;
    private const float MagnetReach = 14f;
    private const float MagnetPull = 40f;
    private const float CatchX = 2.5f;
    private const float CatchY = 2.2f;
    private const float GroundCrystalLift = 1.2f;

    /// <summary>Height over the road of everything in the sky: out of a rolling cart's reach, inside a
    /// jump's (a jump from level peaks at 4.45 m, and the catch box adds 2.2).</summary>
    private const float SkyLift = 4.5f;
    private const float SpikeLift = 3.2f;
    private const float RockHeight = 1.6f;

    /// <summary>The beam's top bar in road metres: a jump never clears it, so a beam is always ducked.</summary>
    private const float BeamTop = 6.8f;
    private const float EmberBurnSeconds = 4f;
    private const float ToastSeconds = 2.2f;
    private const float GenerateAhead = 140f;
    private const float DropBehind = 80f;

    /// <summary>Road metres across the stage. Fixed: a zoom that followed the cart's height slid the
    /// whole parallax hundreds of pixels whenever it changed, which is what shook the screen on a hit
    /// and made a feather's high jumps nauseating (owner, 2026-09-21). 32 m, not the first 42: the owner
    /// asked for the creature, the cart and the track bigger to fill the screen (28 was too close).</summary>
    private const float View = 32f;
    private const float CameraDeadBand = 2.5f;
    private const float CameraFollow = 2.5f;

    /// <summary>Where the cart sits across the stage at the start of a run; it drifts 8 points left as
    /// the speed rises, so a faster cart sees further ahead.</summary>
    private const float AnchorStart = 0.26f;

    /// <summary>Screen pixels per metre of height, over pixels per metre along the road. Heights are
    /// drawn taller than lengths so a jump, a rock and the upper rail read at the creature's size.</summary>
    private const float VerticalScale = 1.6f;

    /// <summary>How far down the stage the road's line sits when the camera is level with it.</summary>
    private const float RoadLine = 0.68f;
    private const float LookAheadStep = 2f;
    private const float LookAheadMax = 120f;

    private enum CrystalKind
    {
        Plain,
        Lantern,
        Ember,
        Aether,
    }

    private enum HillPower
    {
        None,
        Magnet,
        Feather,
    }

    private enum PickupKind
    {
        Shield,
        Magnet,
        Feather,
    }

    private enum HazardKind
    {
        Rock,
        Beam,
        Stalactite,
        Spike,
    }

    private enum CapKey
    {
        Jump,
        Duck,
    }

    private sealed class CrystalItem(float x, float y, CrystalKind kind)
    {
        public float X = x;
        public float Y = y;
        public CrystalKind Kind = kind;
        public float Seen = -1f;
    }

    private sealed class Hazard(float x, float y, HazardKind kind, int variant)
    {
        public float X = x;
        public float Y = y;
        public HazardKind Kind = kind;
        public int Variant = variant;
        public bool Passed;
    }

    private readonly record struct Pickup(PickupKind Kind, float X, float Y);

    private readonly record struct TutorialCap(float X, CapKey Key);

    private readonly record struct FloatText(Vector2 At, string Text, Vector4 Colour)
    {
        public float Age { get; init; }
    }

    private readonly HillRollTrack _track = new();
    private readonly List<CrystalItem> _crystals = [];
    private readonly List<Vector2> _rings = [];
    private readonly List<Pickup> _pickups = [];
    private readonly List<Hazard> _hazards = [];
    private readonly List<TutorialCap> _caps = [];
    private readonly List<FloatText> _texts = [];
    private readonly ParticleFx _fx = new();

    private Random _rng = new();
    private int _script;
    private float _lastHazardX;
    private float _lastGroundX;
    private float _airClearX;
    private float _tutorialEnd;
    private float _x;
    private float _v;
    private float _base;
    private bool _air;
    private bool _onUpper;
    private bool _ducked;
    private float _airY;
    private float _airVy;
    private float _pitch;
    private float _squash;
    private float _elapsed;
    private float _flightT;
    private float _takeoffY;
    private float _movingTime;
    private float _runCyclePhase;
    private float _ringLeft;
    private HillPower _power;
    private float _powerLeft;
    private bool _shield;
    private int _lives;
    private float _tumble;
    private bool _tumbleFromGap;
    private float _respawnX;
    private bool _respawning;
    private bool _sawCountdown;
    private float _invuln;
    private float _slowMo;
    private float _camY;
    private float _anchor = AnchorStart;
    private float _shakeT;
    private int _dodged;
    private float _upperMetres;
    private float _longestFlight;
    private int _crystalCount;
    private int _crystalPoints;
    private int _bonus;
    private int _shownWorld;
    private int _shownDay;
    private int _furthestWorld;
    private int _treatsDay;
    private int _treatsThisDay;
    private float _treatCursor;
    private float _ringCursor;
    private float _shieldCursor;
    private float _magnetCursor;
    private float _featherCursor;
    private int _nextMilestone;
    private string? _toast;
    private float _toastAge;
    private Vector4 _toastColour;

    private static readonly int[] MilestoneMetres = [1_000, 2_500, 5_000];

    /// <summary>Piece weights per world, in <see cref="PieceKind"/> order: Flat, Roll, Descent, Climb,
    /// Gap, Ramp (never picked, it only precedes a wide Gap or a Fork), Fork.</summary>
    /// <summary>A stretch of road the generator lays in one go. Everything from Gap on is a big feature
    /// and never follows another.</summary>
    private enum Feature
    {
        Flat,
        Roll,
        Plunge,
        Climb,
        Gap,
        WideGap,
        DoubleGap,
        DropGap,
        StairsUp,
        StairsDown,
        Fork,
        Combo,
    }

    /// <summary>Feature weights per world, in <see cref="Feature"/> order. Plunges (two or three descents
    /// in a row) lead everywhere, so a run mostly goes down and speeds up; forks are rare, so the double
    /// track does not repeat (owner, 2026-09-21).</summary>
    private static readonly float[][] FeatureWeights =
    [
        [2.5f, 3f, 2f, 0.6f, 1.5f, 0f, 0.3f, 0.5f, 0.8f, 1f, 0.4f, 0.5f],
        [2f, 2.5f, 2.5f, 0.8f, 1.5f, 0.8f, 0.7f, 0.8f, 1f, 1f, 0.6f, 0.8f],
        [2f, 2.5f, 2.5f, 0.8f, 1.5f, 0.8f, 0.7f, 0.8f, 1f, 1f, 0.6f, 0.8f],
        [1.5f, 2f, 3f, 0.8f, 1.2f, 1.2f, 1f, 1f, 1.2f, 1.2f, 0.7f, 1f],
        [1f, 2f, 3f, 0.6f, 1f, 1.5f, 1.2f, 1.2f, 1f, 1.5f, 0.8f, 1f],
        [1f, 2f, 3.5f, 0.6f, 1f, 1.8f, 1.5f, 1.5f, 1.2f, 1.5f, 0.8f, 1f],
    ];

    private bool _lastBig;
    private Feature _lastFeature;

    /// <summary>Chance a Flat carries a hazard, per world.</summary>
    private static readonly float[] FlatHazardChance = [0.5f, 0.65f, 0.7f, 0.75f, 0.8f, 0.85f];

    public ArcadeGame Id => ArcadeGame.HillRoll;

    public bool Over { get; private set; }

    public int Score => (int)(_x * GameScoring.HillRollPointsPerMetre) + _crystalPoints + _bonus;

    public int Metric1 => (int)_x;

    public int Metric2 => _crystalCount;

    public bool RespawnPending => _respawning;

    /// <summary>True while a ring's boost holds the speed up: the music runs faster with it.</summary>
    public bool Boosting => _ringLeft > 0f && _tumble <= 0f;

    public IReadOnlyList<(string Label, string Value)> ResultLines(OsAppContext ctx) =>
    [
        (ctx.Localize("os.aetherling_hillroll_result_metres"), ((int)_x).ToString("N0")),
        (ctx.Localize("os.aetherling_hillroll_result_crystals"), _crystalCount.ToString("N0")),
        (ctx.Localize("os.aetherling_hillroll_result_dodged"), _dodged.ToString("N0")),
        (ctx.Localize("os.aetherling_hillroll_result_upper"), $"{(int)_upperMetres:N0} m"),
        (ctx.Localize("os.aetherling_hillroll_result_flight"), $"{_longestFlight:0.0} s"),
        (ctx.Localize("os.aetherling_hillroll_result_world"),
            string.Format(ctx.Localize("os.aetherling_hillroll_result_world_day"),
                ctx.Localize($"os.aetherling_hillroll_world_{HillRollPieces.Def(_furthestWorld).Key}"),
                HillRollPieces.Day(_x))),
    ];

    public void Reset(Random rng)
    {
        _rng = rng;
        _track.Clear();
        _crystals.Clear();
        _rings.Clear();
        _pickups.Clear();
        _hazards.Clear();
        _caps.Clear();
        _texts.Clear();
        _fx.Clear();
        _script = 0;
        _lastHazardX = -100f;
        _lastGroundX = -100f;
        _airClearX = 0f;
        _tutorialEnd = float.MaxValue;
        _lastBig = false;
        _lastFeature = Feature.Flat;
        _takeoffY = 0f;
        _x = 0f;
        _base = BaseAt(0f);
        _v = _base;
        _air = false;
        _onUpper = false;
        _ducked = false;
        _airY = 0f;
        _airVy = 0f;
        _pitch = 0f;
        _squash = 0f;
        _elapsed = 0f;
        _flightT = 0f;
        _movingTime = 0f;
        _runCyclePhase = 0f;
        _ringLeft = 0f;
        _power = HillPower.None;
        _powerLeft = 0f;
        _shield = false;
        _lives = TotalLives;
        _tumble = 0f;
        _tumbleFromGap = false;
        _respawning = false;
        _sawCountdown = false;
        _invuln = 0f;
        _slowMo = 0f;
        _camY = 0f;
        _anchor = AnchorStart;
        _shakeT = 0f;
        _dodged = 0;
        _upperMetres = 0f;
        _longestFlight = 0f;
        _crystalCount = 0;
        _crystalPoints = 0;
        _bonus = 0;
        Over = false;
        _shownWorld = 0;
        _shownDay = 1;
        _furthestWorld = 0;
        _treatsDay = 1;
        _treatsThisDay = 0;
        _treatCursor = HillRollPieces.WorldMetres;
        _ringCursor = 900f;
        _shieldCursor = HillRollPieces.WorldMetres + 150f;
        _magnetCursor = (HillRollPieces.WorldMetres * 2f) + 150f;
        _featherCursor = (HillRollPieces.WorldMetres * 3f) + 150f;
        _nextMilestone = 0;
        _toast = null;
        _toastAge = 0f;
        _toastColour = Look.Crystal;
        ResetSky();
        Generate();
    }

    private float Height(float x) => _track.Height(x);

    private float GroundAt(float x) => _onUpper && _track.Upper(x) is { } u ? u : _track.Height(x);

    private float SlopeAt(float x) => _onUpper ? 0f : _track.Slope(x);

    /// <summary>The height of the rails the camera should follow at x: the lips over a gap, not its pit.</summary>
    private float RailAt(float x) => _track.At(x) is { Kind: PieceKind.Gap } gap ? gap.H0 : GroundAt(x);

    private static float PitchFor(float slope) => MathF.Atan(-slope * VerticalScale);

    private float CurrentGravity => _power == HillPower.Feather ? FeatherGravity : Gravity;

    public void UpdateAndDraw(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float dt)
    {
        if (_tumble > 0f)
        {
            _tumble -= dt;
            if (!stage.ReduceMotion)
            {
                _pitch -= 7f * dt;
            }
            if (_tumbleFromGap)
            {
                _airVy -= Gravity * dt;
                _airY += _airVy * dt;
            }
            if (_tumble <= 0f)
            {
                if (_lives <= 0)
                {
                    Over = true;
                }
                else
                {
                    BeginRespawn();
                }
            }
        }
        else if (_respawning)
        {
            if (stage.Countdown)
            {
                _sawCountdown = true;
            }
            else if (_sawCountdown)
            {
                _respawning = false;
                _invuln = InvulnSeconds;
                _slowMo = SlowMoSeconds;
            }
        }
        else
        {
            // The ride after a lost heart starts in slow motion and eases back to full speed, as Cloud
            // Hop's first bounce does: time to read the road before it is dangerous again.
            var scale = 1f;
            if (_slowMo > 0f)
            {
                _slowMo = MathF.Max(0f, _slowMo - dt);
                scale = SlowMoScale + ((1f - SlowMoScale) * Look.EaseInOut(1f - (_slowMo / SlowMoSeconds)));
            }
            Simulate(ctx, stage, dt * scale);
        }
        MoveSky(stage, dt);
        UpdateCamera(stage, dt);
        Draw(ctx, dl, stage, dt);
    }

    private void Simulate(OsAppContext ctx, GameStage stage, float dt)
    {
        _elapsed += dt;
        _squash = MathF.Max(0f, _squash - dt);
        _invuln = MathF.Max(0f, _invuln - dt);
        _ringLeft = MathF.Max(0f, _ringLeft - dt);
        if (_powerLeft > 0f)
        {
            _powerLeft -= dt;
            if (_powerLeft <= 0f)
            {
                _power = HillPower.None;
            }
        }

        var jump = false;
        _ducked = false;
        if (stage.InputActive)
        {
            var keys = ctx.Capabilities.Keyboard;
            jump = keys.WasPressed(AppKey.Space) || keys.WasPressed(AppKey.Up) || keys.WasPressed(AppKey.W);
            _ducked = (keys.IsDown(AppKey.Down) || keys.IsDown(AppKey.S)) && !_air;
        }

        _base += Math.Clamp(BaseAt(_x) - _base, -3f * dt, 3f * dt);
        var ceiling = _base * HillRollPieces.CeilingFactor;
        if (!_air)
        {
            _v -= SlopeAt(_x) * SlopeAccel * dt;
            if (_v > _base)
            {
                _v -= (_v - _base) * Friction * dt;
            }
        }
        if (_ringLeft > 0f)
        {
            _v = MathF.Max(_v, _base * RingBoost);
        }
        _v = Math.Clamp(_v, _base, ceiling);
        _movingTime += dt;

        if (jump && !_air)
        {
            TakeOff(JumpVy + MathF.Max(0f, SlopeAt(_x) * _v * 0.5f));
            _ducked = false;
            stage.Sound(GameSound.Jump);
        }

        var prevX = _x;
        _x += _v * dt;
        if (_onUpper)
        {
            _upperMetres += _v * dt;
        }

        // A riser the cart meets below its top is a wall; a drop the cart rolls over leaves it in the air.
        if (!_onUpper && _track.StepIn(prevX, _x) is { } step)
        {
            if (step.Rise > 0f && _airY < step.H0 - WallClear)
            {
                _x = step.Start - 0.5f;
                LoseLife(ctx, stage, step.Start + 3f, fromGap: false);
                return;
            }
            if (step.Rise < 0f && !_air)
            {
                TakeOff(0f);
            }
        }

        if (!_air)
        {
            if (_onUpper)
            {
                if (_track.Upper(_x) is { } u)
                {
                    _airY = u;
                }
                else
                {
                    _onUpper = false;
                    TakeOff(0f);
                }
            }
            else if (_track.InGap(_x))
            {
                TakeOff(0f);
            }
            else
            {
                // A Ramp only helps a cart that jumps: rolling off its lip throws no free hop, so a gap
                // behind it is still a fall.
                var onRamp = _track.At(_x)?.Kind == PieceKind.Ramp || _track.At(_x - 1f)?.Kind == PieceKind.Ramp;
                var curve = _track.Curvature(_x);
                if (!onRamp && curve < 0f && -curve * _v * _v > Gravity * GroundStick)
                {
                    TakeOff(_track.Slope(_x) * _v);
                }
                else
                {
                    _airY = Height(_x);
                }
            }
        }
        if (_air)
        {
            var prevY = _airY;
            _flightT += dt;
            _airVy -= CurrentGravity * dt;
            _airY += _airVy * dt;
            if (_airVy <= 0f && _track.Upper(_x) is { } upper && prevY >= upper - 0.2f && _airY <= upper)
            {
                _onUpper = true;
                Land(stage, upper);
            }
            else if (_track.At(_x) is { Kind: PieceKind.Gap } gap)
            {
                if (_airY < gap.H0 - FallDepth)
                {
                    Fall(ctx, stage, gap);
                    return;
                }
            }
            else if (_airY <= Height(_x))
            {
                Land(stage, Height(_x));
            }
        }

        SteerNose(dt);
        Generate();
        Collect(ctx, stage, dt);
        Hazards(ctx, stage);
        SpawnSky(stage, dt);
        Ambient(stage);
        Milestones(ctx, stage);
    }

    private void TakeOff(float vy)
    {
        _air = true;
        _airVy = vy;
        _flightT = 0f;
        _takeoffY = _airY;
    }

    private void Land(GameStage stage, float ground)
    {
        _longestFlight = MathF.Max(_longestFlight, _flightT);
        var dropped = _takeoffY - ground;
        if (dropped > 0.5f)
        {
            _v = MathF.Min(_v + (dropped * DropBoost), _base * HillRollPieces.CeilingFactor);
        }
        _airY = ground;
        _air = false;
        _airVy = 0f;
        _squash = 0.1f;
        _pitch = PitchFor(SlopeAt(_x));
        if (_flightT > 0.6f)
        {
            stage.Sound(GameSound.Thud);
        }
    }

    /// <summary>The cart steers itself: on the rails the nose follows them, in the air it swings toward
    /// the slope it is going to land on.</summary>
    private void SteerNose(float dt)
    {
        var target = _air ? PitchFor(_track.Slope(PredictTouchdown())) : PitchFor(SlopeAt(_x));
        var span = target - _pitch;
        _pitch += MathF.Sign(span) * MathF.Min(MathF.Abs(span), AutoAimRate * dt);
    }

    private float PredictTouchdown()
    {
        var v = MathF.Max(4f, _v);
        var limit = MathF.Max(LookAheadMax, v * 3f);
        for (var dx = LookAheadStep; dx <= limit; dx += LookAheadStep)
        {
            var t = dx / v;
            var y = _airY + (_airVy * t) - (0.5f * CurrentGravity * t * t);
            if (y <= Height(_x + dx))
            {
                return _x + dx;
            }
        }
        return _x + limit;
    }

    /// <summary>Into the pit. A held shield, or the grace after a respawn, sets the cart on the far lip
    /// instead; otherwise it costs a heart.</summary>
    private void Fall(OsAppContext ctx, GameStage stage, Piece gap)
    {
        if (_shield || _invuln > 0f)
        {
            var saved = _shield;
            _shield = false;
            _x = gap.End + 1f;
            _air = false;
            _airY = Height(_x);
            _airVy = 0f;
            _invuln = MathF.Max(_invuln, ShieldGraceSeconds);
            if (saved)
            {
                ShieldPop(ctx, stage);
            }
            return;
        }
        LoseLife(ctx, stage, gap.End + 3f, fromGap: true);
    }

    private void LoseLife(OsAppContext ctx, GameStage stage, float respawnX, bool fromGap)
    {
        _lives--;
        _tumble = _lives > 0 ? TumbleSeconds : EndingSeconds;
        _tumbleFromGap = fromGap;
        _respawnX = respawnX;
        _ringLeft = 0f;
        _power = HillPower.None;
        _powerLeft = 0f;
        _shakeT = stage.ReduceMotion ? 0f : 0.25f;
        stage.Sound(GameSound.Bonk);
        Float(ctx, stage, ctx.Localize("os.aetherling_hillroll_ouch"), HillRollPieces.Danger);
        if (!stage.ReduceMotion)
        {
            var at = CartFxPoint(stage);
            _fx.Emit(ParticleKind.Ring, at, Look.CrystalPale with { W = 0.7f }, 44f);
            _fx.Burst(ParticleKind.Pebble, at, 6, new Vector4(0.8f, 0.72f, 0.6f, 0.9f), 30f, sizeScale: 0.6f);
        }
    }

    /// <summary>Back on the rails where the heart was lost (past the far lip after a fall), with the
    /// next stretch swept of hazards, and the screen's 3-2-1 raised.</summary>
    private void BeginRespawn()
    {
        _x = _respawnX;
        _air = false;
        _onUpper = false;
        _ducked = false;
        _airY = Height(_x);
        _airVy = 0f;
        _pitch = PitchFor(_track.Slope(_x));
        _v = _base;
        _hazards.RemoveAll(h => h.X > _x - 5f && h.X < _x + SweepMetres);
        ClearSky();
        _respawning = true;
        _sawCountdown = false;
    }

    private void UpdateCamera(GameStage stage, float dt)
    {
        // The frame follows the rails averaged from just behind the cart to well ahead of it, slowly and
        // never with a jump: following each hill and each jump bobbed the whole screen and made the owner
        // queasy (2026-09-21). The rails ahead still lead it into a long descent.
        var sum = 0f;
        for (var dx = -8f; dx <= 24f; dx += 8f)
        {
            sum += RailAt(_x + dx);
        }
        var diff = (sum / 5f) - _camY;
        if (MathF.Abs(diff) > CameraDeadBand)
        {
            _camY += (diff - (MathF.Sign(diff) * CameraDeadBand)) * MathF.Min(1f, dt * CameraFollow);
        }
        var anchorTarget = AnchorStart - (0.08f * Math.Clamp((_base - GameScoring.HillRollRunSpeed) / 30f, 0f, 1f));
        _anchor += (anchorTarget - _anchor) * MathF.Min(1f, dt * 0.5f);
        _shakeT = MathF.Max(0f, _shakeT - dt);
    }

    private void Generate()
    {
        while (_track.End < _x + GenerateAhead + (_v * 2f))
        {
            NextPiece();
        }
        _track.DropBefore(_x - DropBehind);
        var behind = _x - DropBehind;
        _crystals.RemoveAll(c => c.X < behind);
        _rings.RemoveAll(r => r.X < behind);
        _pickups.RemoveAll(p => p.X < behind);
        _hazards.RemoveAll(h => h.X < behind);
        _caps.RemoveAll(c => c.X < behind);
        var day = HillRollPieces.Day(_track.End);
        if (day != _treatsDay)
        {
            _treatsDay = day;
            _treatsThisDay = 0;
        }
    }

    private float Rand(float min, float max) => min + ((float)_rng.NextDouble() * (max - min));

    private void NextPiece()
    {
        if (_script >= 0 && Tutorial(_script))
        {
            _script++;
            return;
        }
        if (_script >= 0)
        {
            _tutorialEnd = _track.End;
        }
        _script = -1;
        var world = HillRollPieces.WorldIndex(_track.End);
        var def = HillRollPieces.Def(world);
        var feature = PickFeature(world);
        var stretch = Stretch();
        _lastBig = feature >= Feature.Gap;
        _lastFeature = feature;
        switch (feature)
        {
            case Feature.Flat:
                AddFlat(world, Rand(30f, 50f) * stretch);
                break;
            case Feature.Roll:
                AddRoll(world, Rand(50f, 80f) * stretch, def.RollAmp * Rand(0.8f, 1.2f));
                break;
            case Feature.Plunge:
                var count = _rng.Next(2, 4);
                for (var i = 0; i < count; i++)
                {
                    AddDescent(world, Rand(60f, 90f) * stretch, def.Drop * Rand(1f, 1.6f), rockChance: i == count - 1 ? 0.3 : 0.1);
                }
                break;
            case Feature.Climb:
                AddClimb(Rand(45f, 70f) * stretch, def.Drop * Rand(0.5f, 0.8f));
                break;
            case Feature.Gap:
                AddGap(small: true);
                break;
            case Feature.WideGap:
                AddGap(small: false);
                break;
            case Feature.DoubleGap:
                AddDoubleGap();
                break;
            case Feature.DropGap:
                AddDropGap();
                break;
            case Feature.StairsUp:
                AddStairsUp();
                break;
            case Feature.StairsDown:
                AddStairsDown();
                break;
            case Feature.Fork:
                AddFork(world, Rand(70f, 100f) * stretch);
                break;
            default:
                AddCombo();
                break;
        }
    }

    /// <summary>Picks the next stretch by the world's weights. A big feature (anything from a gap on)
    /// never follows another, so every one is set off by ordinary road; the road may fall as far as it
    /// likes and may not climb past 15 m, so a run mostly goes down.</summary>
    private Feature PickFeature(int world)
    {
        var weights = (float[])FeatureWeights[world].Clone();
        if (_lastBig)
        {
            for (var i = (int)Feature.Gap; i < weights.Length; i++)
            {
                weights[i] = 0f;
            }
        }
        if (_lastFeature == Feature.Plunge)
        {
            weights[(int)Feature.Plunge] = 0f;
        }
        if (_track.EndHeight > 15f)
        {
            weights[(int)Feature.Climb] = 0f;
            weights[(int)Feature.StairsUp] = 0f;
        }
        var total = 0f;
        foreach (var w in weights)
        {
            total += w;
        }
        var pick = (float)_rng.NextDouble() * total;
        for (var i = 0; i < weights.Length; i++)
        {
            pick -= weights[i];
            if (pick <= 0f && weights[i] > 0f)
            {
                return (Feature)i;
            }
        }
        return Feature.Flat;
    }

    private float BaseAt(float x) => HillRollPieces.BaseSpeed(x, _tutorialEnd);

    /// <summary>How far a jump from level carries at the base speed of wherever the road has got to.</summary>
    private float Reach() => BaseAt(_track.End) * 2f * JumpVy / Gravity;

    /// <summary>How far past its takeoff a cart at the ceiling speed of wherever the road has got to
    /// comes down, leaving at <paramref name="vy"/> for rails <paramref name="drop"/> metres lower.</summary>
    private float AirReach(float vy, float drop = 0f) =>
        BaseAt(_track.End) * HillRollPieces.CeilingFactor * (vy + MathF.Sqrt((vy * vy) + (2f * Gravity * drop))) / Gravity;

    /// <summary>The road a cart needs after a hazard it rode on the ground before it can jump again:
    /// 0.6 s at its ceiling speed.</summary>
    private float RunUp() => MathF.Max(12f, BaseAt(_track.End) * HillRollPieces.CeilingFactor * 0.6f);

    /// <summary>How much longer hills and flats are laid than at 24 m/s. The wheels leave a crest when
    /// its curvature times the speed squared beats gravity, so a length that grows with the speed keeps
    /// a hill riding the same however fast the cart has got.</summary>
    private float Stretch() => MathF.Max(1f, BaseAt(_track.End) / 24f);

    private void MarkAir(float x, float reach) => _airClearX = MathF.Max(_airClearX, x + reach + 8f);

    /// <summary>Adds a piece and keeps the road fair at any speed: a piece that needs a jump gets a
    /// run-up after the last hazard ridden on the ground, and a piece that throws the cart into the air
    /// keeps the next ground hazard past where that flight can come down.</summary>
    private Piece Track(PieceKind kind, float length, float amp = 0f, float drop = 0f)
    {
        if (kind is PieceKind.Gap or PieceKind.Ramp or PieceKind.StepUp)
        {
            var need = _lastGroundX + RunUp() - _track.End;
            if (need > 0f)
            {
                _track.Add(PieceKind.Flat, need);
            }
        }
        var piece = _track.Add(kind, length, amp, drop);
        switch (kind)
        {
            case PieceKind.Gap:
            case PieceKind.StepUp:
                MarkAir(piece.Start, AirReach(JumpVy));
                break;
            case PieceKind.StepDown:
                MarkAir(piece.Start, AirReach(JumpVy, MathF.Abs(piece.Rise)));
                break;
            case PieceKind.Ramp:
                var lipVy = JumpVy + (0.21f * BaseAt(piece.End) * HillRollPieces.CeilingFactor);
                MarkAir(piece.End, AirReach(lipVy));
                break;
            case PieceKind.Fork:
                MarkAir(piece.UpperEnd, AirReach(0f, Piece.UpperLift));
                break;
        }
        return piece;
    }

    /// <summary>The pasture's opening, one idea at a time: rails and crystals, a rock with a Space cap,
    /// a beam with a Down cap, a small gap under an arc, a ring in the air, and a short Fork. Returns
    /// false once the script has run out.</summary>
    private bool Tutorial(int step)
    {
        const int P = (int)HillWorld.Pasture;
        switch (step)
        {
            case 0:
                var runway = Track(PieceKind.Flat, 80f);
                Line(runway.Start + 35f, 5, 3f, GroundCrystalLift);
                return true;
            case 1:
                Track(PieceKind.Roll, 70f, amp: 3f);
                return true;
            case 2:
                var first = Track(PieceKind.Flat, 50f);
                PlaceHazard(HazardKind.Rock, first.Start + 30f, cap: CapKey.Jump, force: true);
                return true;
            case 3:
                Track(PieceKind.Roll, 60f, amp: 3f);
                return true;
            case 4:
                var second = Track(PieceKind.Flat, 45f);
                PlaceHazard(HazardKind.Rock, second.Start + 25f, force: true);
                return true;
            case 5:
                var beam = Track(PieceKind.Flat, 50f);
                PlaceHazard(HazardKind.Beam, beam.Start + 30f, cap: CapKey.Duck, force: true);
                return true;
            case 6:
                Track(PieceKind.Roll, 55f, amp: 3f);
                return true;
            case 7:
                var beam2 = Track(PieceKind.Flat, 40f);
                PlaceHazard(HazardKind.Beam, beam2.Start + 22f, force: true);
                return true;
            case 8:
                var down = Track(PieceKind.Descent, 60f, drop: 6f);
                Line(down.Start + 10f, 5, 7f, GroundCrystalLift);
                return true;
            case 9:
                Track(PieceKind.Flat, 22f);
                return true;
            case 10:
                var gap = Track(PieceKind.Gap, 11f);
                GapArc(gap);
                _caps.Add(new TutorialCap(gap.Start - 4f, CapKey.Jump));
                return true;
            case 11:
                Track(PieceKind.Flat, 30f);
                return true;
            case 12:
                var hill = Track(PieceKind.Roll, 70f, amp: 3.5f);
                var ringX = hill.Start + 41f;
                _rings.Add(new Vector2(ringX, Height(ringX) + SkyLift));
                _caps.Add(new TutorialCap(ringX - 6f, CapKey.Jump));
                return true;
            case 13:
                Track(PieceKind.Flat, 24f);
                return true;
            case 14:
                var ramp = Track(PieceKind.Ramp, 12f, amp: 2.5f);
                _caps.Add(new TutorialCap(ramp.End - 2f, CapKey.Jump));
                return true;
            case 15:
                var fork = Track(PieceKind.Fork, 70f);
                ForkContents(P, fork, lowerHazard: HazardKind.Rock);
                return true;
            case 16:
                Track(PieceKind.Flat, 30f);
                return true;
            default:
                return false;
        }
    }

    private void AddFlat(int world, float length)
    {
        var piece = Track(PieceKind.Flat, length);
        var at = piece.Start + Rand(18f, MathF.Max(19f, length - 10f));
        if (length >= 28f && _rng.NextDouble() < FlatHazardChance[world] && PlaceHazard(PickFlatHazard(world), at))
        {
            var h = _hazards[^1];
            if (h.Kind == HazardKind.Rock)
            {
                HopArc(h.X);
            }
            else if (h.Kind != HazardKind.Spike)
            {
                Line(h.X + 4f, 3, 3f, GroundCrystalLift);
            }
            return;
        }
        if (_rng.NextDouble() < 0.6)
        {
            Line(piece.Start + 8f, 5, 3.5f, GroundCrystalLift);
        }
    }

    private HazardKind PickFlatHazard(int world)
    {
        var r = _rng.NextDouble();
        return world switch
        {
            (int)HillWorld.Pasture => r < 0.55 ? HazardKind.Rock : HazardKind.Beam,
            (int)HillWorld.Mine or (int)HillWorld.Cavern =>
                r < 0.32 ? HazardKind.Rock : r < 0.52 ? HazardKind.Beam : r < 0.8 ? HazardKind.Stalactite : HazardKind.Spike,
            _ => r < 0.35 ? HazardKind.Rock : r < 0.65 ? HazardKind.Beam : HazardKind.Spike,
        };
    }

    private void AddRoll(int world, float length, float amp)
    {
        var piece = Track(PieceKind.Roll, length, amp: amp);
        var crest = piece.Start + (length * 0.5f);
        if (_rng.NextDouble() < 0.35)
        {
            PlaceHazard(HazardKind.Rock, piece.Start + (length * 0.75f));
        }
        if (!SkyPower(crest + 6f, Height(crest + 6f) + SkyLift) && _rng.NextDouble() < 0.5)
        {
            SkyArc(world, crest);
        }
    }

    private void AddDescent(int world, float length, float drop, double rockChance)
    {
        var piece = Track(PieceKind.Descent, length, drop: drop);
        if (_rng.NextDouble() < rockChance)
        {
            PlaceHazard(HazardKind.Rock, piece.Start + (length * 0.85f));
        }
        if (_rng.NextDouble() < 0.5)
        {
            var ember = world == (int)HillWorld.Forge && TreatDue(piece.Start);
            Line(piece.Start + (length * 0.2f), 5, length * 0.1f, GroundCrystalLift, ember ? CrystalKind.Ember : null);
        }
    }

    /// <summary>A climb carries crystals and never a beam: a beam's posts on a slope stood one in the
    /// air (owner, 2026-09-21).</summary>
    private void AddClimb(float length, float rise)
    {
        var piece = Track(PieceKind.Climb, length, drop: rise);
        if (_rng.NextDouble() < 0.5)
        {
            Line(piece.Start + 10f, 4, length * 0.15f, GroundCrystalLift);
        }
    }

    /// <summary>A gap no cart rolls across: at least the distance a cart at its world's top speed covers
    /// while sinking the half metre that makes a fall, plus a margin, and never more than a jump clears.
    /// A small one sits behind a short Flat; a wide one behind a Ramp, which only helps a cart that jumps
    /// off its lip. A landing Flat always follows.</summary>
    private void AddGap(bool small)
    {
        var reach = Reach();
        var rollAcross = BaseAt(_track.End) * HillRollPieces.CeilingFactor * MathF.Sqrt(2f * FallDepth / Gravity);
        if (small)
        {
            Track(PieceKind.Flat, 12f);
            var width = Math.Clamp(reach * Rand(0.5f, 0.7f), rollAcross + 4f, reach * 0.75f);
            GapArc(Track(PieceKind.Gap, width));
        }
        else
        {
            Track(PieceKind.Flat, 16f);
            Track(PieceKind.Ramp, 12f, amp: 2.5f);
            var v = BaseAt(_track.End);
            var rampReach = v * 2f * (JumpVy + (0.21f * v)) / Gravity;
            var width = MathF.Max(reach * 0.8f, MathF.Min(rampReach * Rand(0.6f, 0.72f), 26f * Stretch()));
            GapArc(Track(PieceKind.Gap, width));
        }
        Track(PieceKind.Flat, 22f);
    }

    /// <summary>Two gaps in a row with a platform between, sized so a jump taken early enough over the
    /// first always comes down on the platform at any speed the cart can have, and then asks for a
    /// second jump.</summary>
    private void AddDoubleGap()
    {
        var reach = Reach();
        Track(PieceKind.Flat, 14f);
        GapArc(Track(PieceKind.Gap, reach * 0.42f));
        var platform = Track(PieceKind.Flat, reach * 1.05f);
        Line(platform.Start + 3f, 3, 3f, GroundCrystalLift);
        GapArc(Track(PieceKind.Gap, reach * 0.42f));
        Track(PieceKind.Flat, 22f);
    }

    /// <summary>A gap whose far side is lower: the jump carries on down onto it, and the drop is speed.</summary>
    private void AddDropGap()
    {
        var reach = Reach();
        Track(PieceKind.Flat, 12f);
        var gap = Track(PieceKind.Gap, reach * Rand(0.45f, 0.6f));
        GapArc(gap);
        var landing = Track(PieceKind.StepDown, 24f, amp: Rand(3f, 5f));
        Line(landing.Start + 6f, 4, 3f, GroundCrystalLift);
    }

    /// <summary>Three raised steps, each a riser the cart has to jump or it hits the wall, with a crystal
    /// line along each top. A top is longer than a jump at the ceiling speed carries, so one jump always
    /// comes down on the next top with time to jump again: sized by the base speed, a fast cart flew
    /// over a whole step into the riser after it (owner, 2026-09-21).</summary>
    private void AddStairsUp()
    {
        Track(PieceKind.Flat, 14f);
        for (var i = 0; i < 3; i++)
        {
            var step = Track(PieceKind.StepUp, AirReach(JumpVy) + Rand(4f, 8f), amp: Rand(1.5f, 2f));
            Line(step.Start + 3f, 3, 3f, GroundCrystalLift);
        }
        Track(PieceKind.Flat, 16f);
    }

    /// <summary>Three or four ledges down, each a short drop that throws the cart into the air and lands
    /// it faster, with a crystal at each lip for the cart flying off it.</summary>
    private void AddStairsDown()
    {
        var reach = Reach();
        Track(PieceKind.Flat, 10f);
        var count = _rng.Next(3, 5);
        for (var i = 0; i < count; i++)
        {
            var ledge = Track(PieceKind.StepDown, reach * Rand(0.4f, 0.55f), amp: Rand(2f, 3.2f));
            _crystals.Add(new CrystalItem(ledge.Start + 2f, ledge.H0 + 2f, CrystalKind.Plain));
        }
        Track(PieceKind.Flat, 14f);
    }

    /// <summary>A rock and then a beam on one long Flat: jump, come down, duck. The beam stands far
    /// enough on that even a cart at its top speed has landed before it.</summary>
    private void AddCombo()
    {
        var reach = Reach();
        var gapToBeam = (reach * HillRollPieces.CeilingFactor) + 8f;
        var lead = MathF.Max(10f, _lastGroundX + RunUp() - _track.End);
        var flat = Track(PieceKind.Flat, lead + 2f + gapToBeam + 14f);
        PlaceHazard(HazardKind.Rock, flat.Start + lead, force: true);
        HopArc(flat.Start + lead);
        PlaceHazard(HazardKind.Beam, flat.Start + lead + gapToBeam, force: true);
    }

    private void AddFork(int world, float length)
    {
        Track(PieceKind.Flat, 16f);
        Track(PieceKind.Ramp, 12f, amp: 2.5f);
        var fork = Track(PieceKind.Fork, length);
        ForkContents(world, fork, HazardKind.Rock);
        Track(PieceKind.Flat, 20f);
    }

    /// <summary>The brave line and the safe one: a dense crystal line along the upper rail (and a
    /// power-up in its middle if one is due), a sparse line and a hazard on the low track.</summary>
    private void ForkContents(int world, Piece fork, HazardKind lowerHazard)
    {
        for (var x = fork.UpperStart + 4f; x <= fork.UpperEnd - 4f; x += 2.5f)
        {
            _crystals.Add(new CrystalItem(x, fork.UpperHeight + GroundCrystalLift, CrystalKind.Plain));
        }
        var mid = (fork.UpperStart + fork.UpperEnd) * 0.5f;
        SkyPower(mid, fork.UpperHeight + 2f);
        PlaceHazard(lowerHazard, fork.UpperStart + 22f, force: true);
        Line(fork.UpperStart + 34f, 3, 5f, GroundCrystalLift);
    }

    /// <summary>Adds a hazard if it keeps its distance from the last one and is fair at the speed the
    /// road has got to: a rock (the one hazard jumped) needs a run-up after a hazard ridden on the
    /// ground, and a beam, stalactite or puff (the ones met on the ground) stands past where the last
    /// flight comes down. A tutorial or set-piece hazard is forced.</summary>
    private bool PlaceHazard(HazardKind kind, float x, CapKey? cap = null, bool force = false)
    {
        var jumped = kind == HazardKind.Rock;
        if (!force)
        {
            if (x - _lastHazardX < GameScoring.HillRollMinHazardSpacing)
            {
                return false;
            }
            if (jumped ? x - _lastGroundX < RunUp() : x < _airClearX)
            {
                return false;
            }
        }
        var y = kind == HazardKind.Spike ? Height(x) + SpikeLift : Height(x);
        _hazards.Add(new Hazard(x, y, kind, _rng.Next(2)));
        _lastHazardX = x;
        if (jumped)
        {
            MarkAir(x, AirReach(JumpVy));
        }
        else
        {
            _lastGroundX = x;
        }
        if (cap is { } key)
        {
            _caps.Add(new TutorialCap(x - 3f, key));
        }
        return true;
    }

    private void Line(float x0, int count, float spacing, float lift, CrystalKind? firstKind = null)
    {
        for (var i = 0; i < count; i++)
        {
            var x = x0 + (i * spacing);
            var kind = i == count / 2 && firstKind is { } k ? k : CrystalKind.Plain;
            _crystals.Add(new CrystalItem(x, Height(x) + lift, kind));
            if (kind != CrystalKind.Plain)
            {
                TakeTreat(x);
            }
        }
    }

    /// <summary>Five crystals on the path a jump over a rock takes, so clearing it pays.</summary>
    private void HopArc(float rockX)
    {
        for (var i = 0; i < 5; i++)
        {
            var u = (i + 1) / 6f;
            var x = rockX - 6f + (12f * u);
            _crystals.Add(new CrystalItem(x, Height(x) + 1.4f + (2.6f * 4f * u * (1f - u)), CrystalKind.Plain));
        }
    }

    private void GapArc(Piece gap)
    {
        var span = gap.Length + 6f;
        var count = gap.Length > 11f ? 7 : 5;
        for (var i = 0; i < count; i++)
        {
            var u = (i + 1) / (float)(count + 1);
            var x = gap.Start - 3f + (span * u);
            _crystals.Add(new CrystalItem(x, gap.H0 + 1.2f + (3f * 4f * u * (1f - u)), CrystalKind.Plain));
        }
    }

    private void SkyArc(int world, float crest)
    {
        var treatKind = world switch
        {
            (int)HillWorld.Mine => CrystalKind.Lantern,
            (int)HillWorld.Aether => CrystalKind.Aether,
            _ => CrystalKind.Plain,
        };
        var treat = treatKind != CrystalKind.Plain && TreatDue(crest);
        for (var i = 0; i < 5; i++)
        {
            var u = (i + 1) / 6f;
            var x = crest - 3f + (14f * u);
            var kind = treat && i == 2 ? treatKind : CrystalKind.Plain;
            _crystals.Add(new CrystalItem(x, Height(x) + SkyLift - 0.5f + (1.5f * 4f * u * (1f - u)), kind));
            if (kind != CrystalKind.Plain)
            {
                TakeTreat(x);
            }
        }
    }

    private bool TreatDue(float x) => _treatsThisDay < GameScoring.HillRollMaxTreatsPerDay && x >= _treatCursor;

    private void TakeTreat(float x)
    {
        _treatsThisDay++;
        _treatCursor = x + 250f;
    }

    /// <summary>Hangs the rarest power-up that is due at this spot in the sky. Rings from the pasture's
    /// end, the Shield from the mine, the Magnet from the cavern, the Feather from the forge.</summary>
    private bool SkyPower(float x, float y)
    {
        if (x >= _featherCursor)
        {
            _pickups.Add(new Pickup(PickupKind.Feather, x, y));
            _featherCursor = x + Rand(700f, 1_000f);
            return true;
        }
        if (x >= _magnetCursor)
        {
            _pickups.Add(new Pickup(PickupKind.Magnet, x, y));
            _magnetCursor = x + Rand(400f, 600f);
            return true;
        }
        if (x >= _shieldCursor)
        {
            _pickups.Add(new Pickup(PickupKind.Shield, x, y));
            _shieldCursor = x + Rand(500f, 700f);
            return true;
        }
        if (x >= _ringCursor)
        {
            _rings.Add(new Vector2(x, y));
            _ringCursor = x + Rand(300f, 400f);
            return true;
        }
        return false;
    }

    private void Collect(OsAppContext ctx, GameStage stage, float dt)
    {
        var screenRight = _x + (View * (1f - _anchor));
        for (var i = _crystals.Count - 1; i >= 0; i--)
        {
            var c = _crystals[i];
            if (c.Kind == CrystalKind.Ember)
            {
                if (c.Seen < 0f && c.X < screenRight)
                {
                    c.Seen = _elapsed;
                }
                if (c.Seen >= 0f && _elapsed - c.Seen > EmberBurnSeconds)
                {
                    _crystals.RemoveAt(i);
                    continue;
                }
            }
            if (_power == HillPower.Magnet)
            {
                var dx = _x - c.X;
                var dy = _airY + 1f - c.Y;
                var dist = MathF.Sqrt((dx * dx) + (dy * dy));
                if (dist < MagnetReach && dist > 0.01f)
                {
                    c.X += dx / dist * MagnetPull * dt;
                    c.Y += dy / dist * MagnetPull * dt;
                }
            }
            if (MathF.Abs(c.X - _x) < CatchX && MathF.Abs(_airY + 1f - c.Y) < CatchY)
            {
                _crystals.RemoveAt(i);
                TakeCrystal(ctx, stage, c.Kind);
            }
        }
        for (var i = _rings.Count - 1; i >= 0; i--)
        {
            var ring = _rings[i];
            if (MathF.Abs(ring.X - _x) < 3f && MathF.Abs(_airY + 1f - ring.Y) < 2.5f)
            {
                _rings.RemoveAt(i);
                _ringLeft = RingSeconds;
                _v = MathF.Min(MathF.Max(_v, _base) * RingBoost, _base * HillRollPieces.CeilingFactor);
                stage.Sound(GameSound.Whoosh);
                PowerToast(ctx, stage, "ring", Look.Spark);
                if (!stage.ReduceMotion)
                {
                    _fx.Emit(ParticleKind.Ring, CartFxPoint(stage), Look.Spark with { W = 0.95f }, 70f);
                }
            }
        }
        for (var i = _pickups.Count - 1; i >= 0; i--)
        {
            var p = _pickups[i];
            if (MathF.Abs(p.X - _x) < 3f && MathF.Abs(_airY + 1f - p.Y) < 2.5f)
            {
                _pickups.RemoveAt(i);
                stage.Sound(GameSound.Power);
                switch (p.Kind)
                {
                    case PickupKind.Shield:
                        _shield = true;
                        PowerToast(ctx, stage, "shield", HillRollPieces.Shield);
                        break;
                    case PickupKind.Magnet:
                        _power = HillPower.Magnet;
                        _powerLeft = PowerSeconds;
                        PowerToast(ctx, stage, "magnet", HillRollPieces.Magnet);
                        break;
                    default:
                        _power = HillPower.Feather;
                        _powerLeft = PowerSeconds;
                        PowerToast(ctx, stage, "feather", HillRollPieces.Feather);
                        break;
                }
            }
        }
    }

    /// <summary>Every hazard costs a heart, a held shield takes the hit instead, and a respawn's grace
    /// ignores them. A rock or a duck hazard passed on the low track is a clear worth points.</summary>
    private void Hazards(OsAppContext ctx, GameStage stage)
    {
        var aboveRoad = _airY - Height(_x);
        for (var i = _hazards.Count - 1; i >= 0; i--)
        {
            var h = _hazards[i];
            var dx = h.X - _x;
            var hit = _invuln <= 0f && h.Kind switch
            {
                HazardKind.Rock => !_onUpper && aboveRoad < RockHeight && MathF.Abs(dx) < 1.8f,
                HazardKind.Beam => !_onUpper && !_ducked && aboveRoad < BeamTop && MathF.Abs(dx) < 1.6f,
                HazardKind.Stalactite => !_onUpper && !_ducked && MathF.Abs(dx) < 1.3f,
                _ => _air && MathF.Abs(dx) < 2.2f && MathF.Abs(_airY + 1f - h.Y) < 1.8f,
            };
            if (hit)
            {
                _hazards.RemoveAt(i);
                if (_shield)
                {
                    _shield = false;
                    _invuln = ShieldGraceSeconds;
                    ShieldPop(ctx, stage);
                    continue;
                }
                LoseLife(ctx, stage, _x, fromGap: false);
                return;
            }
            if (!h.Passed && dx < -2.5f)
            {
                h.Passed = true;
                if (!_onUpper && h.Kind != HazardKind.Spike && _invuln <= 0f)
                {
                    _dodged++;
                    _bonus += GameScoring.HillRollDodgePoints;
                    Float(ctx, stage, ctx.Localize("os.aetherling_hillroll_dodge"), Look.CrystalPale);
                }
            }
        }
    }

    private void ShieldPop(OsAppContext ctx, GameStage stage)
    {
        stage.Sound(GameSound.Pop);
        Float(ctx, stage, ctx.Localize("os.aetherling_hillroll_shield_saved"), HillRollPieces.Shield);
        if (!stage.ReduceMotion)
        {
            _fx.Emit(ParticleKind.Ring, CartFxPoint(stage), HillRollPieces.Shield with { W = 0.9f }, 60f);
        }
    }

    private void TakeCrystal(OsAppContext ctx, GameStage stage, CrystalKind kind)
    {
        _crystalCount++;
        _crystalPoints += GameScoring.HillRollCrystalPoints;
        var colour = Look.Spark;
        var points = GameScoring.HillRollCrystalPoints;
        switch (kind)
        {
            case CrystalKind.Lantern:
            case CrystalKind.Ember:
                _bonus += GameScoring.HillRollTreatPoints;
                points += GameScoring.HillRollTreatPoints;
                colour = kind == CrystalKind.Ember ? HillRollPieces.Ember : HillRollPieces.Lantern;
                stage.Sound(GameSound.BigCrystal);
                break;
            case CrystalKind.Aether:
                _bonus += GameScoring.HillRollAetherTreatPoints;
                points += GameScoring.HillRollAetherTreatPoints;
                colour = HillRollPieces.AetherGem;
                stage.Sound(GameSound.BigCrystal);
                break;
            default:
                stage.Sound(GameSound.Crystal);
                break;
        }
        if (kind != CrystalKind.Plain)
        {
            Float(ctx, stage, $"+{points}", colour);
        }
        if (!stage.ReduceMotion)
        {
            _fx.BurstRadial(ParticleKind.Sparkle, CartFxPoint(stage), 5, colour, 8f, 50f, sizeScale: 0.4f);
        }
    }

    /// <summary>Everything the cart trails is emitted behind it and small, so the creature is never fogged.</summary>
    private void Ambient(GameStage stage)
    {
        if (stage.ReduceMotion)
        {
            return;
        }
        if (_ringLeft > 0f && _rng.NextDouble() < 0.4)
        {
            _fx.Emit(ParticleKind.Ember, CartFxPoint(stage) + new Vector2(-30f, -4f), Look.Spark with { W = 0.55f },
                10f, behind: true, sizeScale: 0.4f);
        }
        if (_v > _base * 1.15f && _rng.NextDouble() < (_v / _base) - 1.1f)
        {
            _fx.Emit(ParticleKind.Mote, CartFxPoint(stage) + new Vector2(-34f, -4f + ((float)_rng.NextDouble() * 10f)),
                Look.CrystalPale with { W = 0.4f }, 26f, behind: true, sizeScale: 0.35f);
        }
    }

    private void Milestones(OsAppContext ctx, GameStage stage)
    {
        var world = HillRollPieces.WorldIndex(_x);
        var day = HillRollPieces.Day(_x);
        if (world != _shownWorld || day != _shownDay)
        {
            _shownWorld = world;
            _shownDay = day;
            _furthestWorld = Math.Max(_furthestWorld, world + ((day - 1) * HillRollPieces.WorldCount));
            var def = HillRollPieces.Def(world);
            var name = ctx.Localize($"os.aetherling_hillroll_world_{def.Key}");
            if (world == 0 && day > 1)
            {
                name = string.Format(ctx.Localize("os.aetherling_hillroll_day"), day);
            }
            Toast(ctx, name, def.Mote, raw: true);
            stage.Sound(GameSound.LevelUp);
            return;
        }
        if (_nextMilestone < MilestoneMetres.Length && _x >= MilestoneMetres[_nextMilestone])
        {
            Toast(ctx, string.Format(ctx.Localize("os.aetherling_hillroll_milestone"),
                MilestoneMetres[_nextMilestone].ToString("N0")), Look.Crystal, raw: true);
            _nextMilestone++;
        }
    }

    /// <summary>A pickup names itself and says what it does, in the run, so nothing has to be guessed.</summary>
    private void PowerToast(OsAppContext ctx, GameStage stage, string key, Vector4 colour) =>
        Toast(ctx, $"{ctx.Localize($"os.aetherling_hillroll_power_{key}")}: {ctx.Localize($"os.aetherling_hillroll_power_{key}_tip")}",
            colour, raw: true);

    private void Toast(OsAppContext ctx, string key, Vector4 colour, bool raw = false)
    {
        _toast = raw ? key : ctx.Localize(key);
        _toastAge = 0f;
        _toastColour = colour;
    }

    private void Float(OsAppContext ctx, GameStage stage, string text, Vector4 colour)
    {
        if (stage.ReduceMotion)
        {
            return;
        }
        _texts.Add(new FloatText(CartScreen(stage) - new Vector2(0f, Px(56f)), text, colour));
    }

    private static float PxPerM(GameStage stage) => stage.Size.X / View;

    private Vector2 Shake(GameStage stage) => _shakeT <= 0f
        ? Vector2.Zero
        : new Vector2(MathF.Sin(_shakeT * 90f), MathF.Cos(_shakeT * 70f)) * Px(3f) * (_shakeT / 0.25f);

    private Vector2 CartScreen(GameStage stage) => new(CartX(stage), WorldY(stage, _airY));

    private float CartX(GameStage stage) => stage.Origin.X + (_anchor * stage.Size.X) + Shake(stage).X;

    private Vector2 CartFxPoint(GameStage stage) => GameScene.FxPoint(CartScreen(stage), FxBottom(stage), stage.Size.Y);

    private static Vector2 FxBottom(GameStage stage) =>
        new(stage.Origin.X + (stage.Size.X * 0.5f), stage.Origin.Y + stage.Size.Y);

    private float SurfaceY(GameStage stage, float worldX) => WorldY(stage, Height(worldX));

    private float WorldY(GameStage stage, float worldHeight) =>
        stage.Origin.Y + (stage.Size.Y * RoadLine) - ((worldHeight - _camY) * PxPerM(stage) * VerticalScale) + Shake(stage).Y;

    private float ColumnX(GameStage stage, float worldX) =>
        stage.Origin.X + ((((worldX - _x) / View) + _anchor) * stage.Size.X) + Shake(stage).X;

    private float? ScreenX(GameStage stage, float worldX)
    {
        var sx = ColumnX(stage, worldX);
        return sx < stage.Origin.X - Px(60f) || sx > stage.Origin.X + stage.Size.X + Px(60f) ? null : sx;
    }
}
