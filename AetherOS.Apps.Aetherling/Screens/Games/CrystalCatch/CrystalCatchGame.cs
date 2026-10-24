using System;
using System.Collections.Generic;
using System.Numerics;
using AetherLove.Services.Localization;
using AetherLove.Shared.Aetherling;
using AetherLove.Shared.Arcade;
using AetherOS.PetKit.Engine;
using AetherOS.PetKit.Rendering;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.Aetherling.Screens.Games.CrystalCatch;

/// <summary>Crystal Catch: the companion runs along the floor of a place and catches what falls from
/// its sky. A and D or the arrows steer, S ducks under what crosses at head height, Space jumps what
/// rolls along the ground. A miss costs the combo and only a hazard costs a heart. The run walks from
/// the shrine through six elemental realms, each with its own faller, crosser, roller, nuisance and
/// treat, and every point fills a meter whose star starts the Attunement: twelve seconds in the
/// creature's own element where nothing can hurt it and everything that falls is worth catching.</summary>
internal sealed partial class CrystalCatchGame : IPetGame
{
    private const int TotalHearts = 3;
    private const float SteerSpeed = 1.5f;
    private const float SteerAccel = 9f;
    private const float SlideAccel = 2.2f;
    private const float GraceSeconds = 3f;
    private const float JumpSeconds = 0.55f;
    private const float JumpHeightPets = 1.1f;
    private const float EndingSeconds = 1.4f;
    private const float EndingTimeScale = 0.3f;
    private const float ShowerSeconds = 4f;
    private const float ShowerEvery = 45f;
    private const float CueSeconds = 0.7f;
    private const float CrosserWarnSeconds = 0.8f;
    private const float FloatTextSeconds = 0.9f;
    private const float ToastSeconds = 2.2f;
    private const float HazardGapSeconds = 1.5f;
    private const float WaveEverySeconds = 1.6f;
    private const int WaveCrystals = 9;
    private const float EaseAfterBonusSeconds = 25f;

    /// <summary>The lane crystals and treats may fall in. The creature's mouth reaches from 0.036 to 0.964
    /// of the width at the smallest stage, and a crystal outside this band drifted where it could not
    /// be caught (owner, 2026-09-21).</summary>
    private const float LaneMin = 0.12f;
    private const float LaneMax = 0.88f;

    private enum FallKind
    {
        Crystal,
        Prism,
        Attune,
        Cluster,
        Shard,
        Bubble,
        Geode,
        Dandelion,
        Nugget,
        Frost,
        FrostShard,
        Charged,
        Ember,
        Puff,
        Bomb,
        Urchin,
        Branch,
        Drop,
        Rock,
        Icicle,
        Meteor,
    }

    private enum CrosserKind
    {
        Flyer,
        LeafSwarm,
        Fish,
        Hawk,
        Owl,
        Thundercloud,
        Phoenix,
    }

    private enum RollerKind
    {
        Tumbleweed,
        Wave,
        Boulder,
        Snowball,
        GroundSpark,
        LavaBubble,
    }

    private enum CueKind
    {
        Drip,
        Shimmer,
    }

    private enum Nuisance
    {
        None,
        Gust,
        Mist,
        Sandstorm,
        IcePatch,
        Static,
        EmberRain,
    }

    private sealed class Fall
    {
        public float X01;
        public float Y01;
        public float Vx01;
        public float Vy01;
        public float SwayAmp;
        public float SwayFreq;
        public float Sway;
        public float Angle;
        public float Spin;
        public float Age;
        public float Hold;
        public float LandX01;
        public int Element;
        public FallKind Kind;
    }

    private sealed class Crosser
    {
        public float X01;
        public float Dir;
        public float Speed;
        public float Delay;
        public float Age;
        public CrosserKind Kind;
    }

    private sealed class Roller
    {
        public float X01;
        public float Dir;
        public float Speed;
        public float Delay;
        public float Age;
        public float Angle;
        public RollerKind Kind;
    }

    private sealed class Strike
    {
        public float X01;
        public float Age;
    }

    private sealed class Cue
    {
        public float X01;
        public float Age;
        public CueKind Kind;
    }

    private sealed class IcePatch
    {
        public float X01;
        public float Half01;
        public float Age;
    }

    private sealed class Arc
    {
        public Vector2 From;
        public Vector2 To;
        public float Age;
    }

    private sealed class FloatText(Vector2 at, string text, Vector4 colour, float scale)
    {
        public Vector2 At = at;
        public string Text = text;
        public Vector4 Colour = colour;
        public float Scale = scale;
        public float Age;
    }

    private readonly List<Fall> _items = [];
    private readonly List<Crosser> _crossers = [];
    private readonly List<Roller> _rollers = [];
    private readonly List<Strike> _strikes = [];
    private readonly List<Cue> _cues = [];
    private readonly List<IcePatch> _patches = [];
    private readonly List<Arc> _arcs = [];
    private readonly List<FloatText> _texts = [];
    private readonly ParticleFx _fx = new();

    private Random _rng = new();
    private AetherlingDto? _core;
    private AetherlingElement _element = AetherlingElement.Wind;

    private float _petX;
    private float _vx;
    private bool _facingLeft;
    private bool _duck;
    private float _jumpT = -1f;
    private float _jumpY;
    private float _grace;
    private float _droop;
    private float _catchFlash;
    private float _runCycle;
    private float _shake;

    private float _elapsed;
    private float _spawnIn;
    private float _nextHazardAt;
    private float _nextNuisanceAt;
    private float _nextShowerAt;
    private float _showerLeft;
    private float _nextRowAt;
    private float _nextGeodeAt;
    private float _nextWaveAt;
    private float _shineAt;
    private float _easeUntil;

    private Realm _realm;
    private Realm _shown;
    private Realm _prevShown;
    private float _fadeT;
    private int _lap;
    private int _deepestRealm;
    private bool _realmHazardsArmed;

    private Nuisance _nuisance;
    private float _nuisanceLeft;
    private float _nuisanceWarn;
    private float _gustDir;
    private Vector2 _overlayDrift;

    private int _meter;
    private float _meterGlide;
    private float _bonusLeft;
    private int _bonusTally;
    private int _attunements;
    private float _bonusVeil;

    private bool _shrinePuffShown;
    private bool _ending;
    private float _endT;
    private int _hearts;
    private int _caught;
    private int _dropped;
    private int _combo;
    private int _bestCombo;
    private int _score;

    private string? _toast;
    private float _toastAge;
    private Vector4 _toastColour;

    public ArcadeGame Id => ArcadeGame.CrystalCatch;

    public bool Over { get; private set; }

    public int Score => _score;

    public int Metric1 => _caught;

    public int Metric2 => _attunements;

    public void SetCreature(AetherlingDto? core) => _core = core;

    public IReadOnlyList<(string Label, string Value)> ResultLines(OsAppContext ctx) =>
    [
        (ctx.Localize("os.aetherling_crystalcatch_result_caught"), _caught.ToString("N0")),
        (ctx.Localize("os.aetherling_crystalcatch_result_dropped"), _dropped.ToString("N0")),
        (ctx.Localize("os.aetherling_crystalcatch_result_combo"), _bestCombo.ToString("N0")),
        (ctx.Localize("os.aetherling_crystalcatch_result_realm"),
            ctx.Localize($"os.aetherling_crystalcatch_realm_{CrystalCatchPieces.Key(DeepestRealm())}")),
        (ctx.Localize("os.aetherling_crystalcatch_result_attune"), _attunements.ToString("N0")),
    ];

    private Realm DeepestRealm() => _deepestRealm <= 0 ? Realm.Shrine : CrystalCatchPieces.Cycle[(_deepestRealm - 1) % 6];

    public void Reset(Random rng)
    {
        _rng = rng;
        _items.Clear();
        _crossers.Clear();
        _rollers.Clear();
        _strikes.Clear();
        _cues.Clear();
        _patches.Clear();
        _arcs.Clear();
        _texts.Clear();
        _fx.Clear();
        var attuned = (AetherlingElement)PetState.AttunedElement(_core);
        _element = attuned == AetherlingElement.None ? AetherlingElement.Wind : attuned;
        _petX = 0.5f;
        _vx = 0f;
        _facingLeft = false;
        _duck = false;
        _jumpT = -1f;
        _jumpY = 0f;
        _grace = 0f;
        _droop = 0f;
        _catchFlash = 0f;
        _runCycle = 0f;
        _shake = 0f;
        _elapsed = 0f;
        _spawnIn = 0.9f;
        _nextHazardAt = 0f;
        _nextNuisanceAt = 0f;
        _nextShowerAt = ShowerEvery;
        _showerLeft = 0f;
        _nextRowAt = 0f;
        _nextGeodeAt = 0f;
        _nextWaveAt = 0f;
        _shineAt = 0f;
        _easeUntil = 0f;
        _realm = Realm.Shrine;
        _shown = Realm.Shrine;
        _prevShown = Realm.Shrine;
        _fadeT = CrystalCatchPieces.FadeSeconds;
        _lap = 0;
        _deepestRealm = 0;
        _realmHazardsArmed = true;
        _nuisance = Nuisance.None;
        _nuisanceLeft = 0f;
        _nuisanceWarn = 0f;
        _gustDir = 1f;
        _overlayDrift = Vector2.Zero;
        _meter = 0;
        _meterGlide = 0f;
        _bonusLeft = 0f;
        _bonusTally = 0;
        _attunements = 0;
        _bonusVeil = 0f;
        _shrinePuffShown = false;
        _ending = false;
        _endT = 0f;
        Over = false;
        _hearts = TotalHearts;
        _caught = 0;
        _dropped = 0;
        _combo = 0;
        _bestCombo = 0;
        _score = 0;
        _toast = null;
        _toastAge = 0f;
        _toastColour = Look.Crystal;
    }

    private bool Bonus => _bonusLeft > 0f;

    /// <summary>True while the Attunement runs, for the screen to race the music.</summary>
    public bool InBonus => Bonus;

    private bool Shower => _showerLeft > 0f;

    private float LapMul => MathF.Pow(CrystalCatchPieces.LapSpeedStep, _lap);

    private bool Airborne => _jumpT >= 0f;

    public void UpdateAndDraw(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float dt)
    {
        var petPx = MathF.Min(stage.Size.X * 0.24f, stage.Size.Y * 0.24f);
        var worldDt = dt;
        if (_ending)
        {
            _endT += dt;
            worldDt = stage.ReduceMotion ? 0f : dt * EndingTimeScale;
            if (_endT >= (stage.ReduceMotion ? 0.6f : EndingSeconds))
            {
                Over = true;
            }
        }
        else
        {
            Steer(ctx, stage, petPx, dt);
            if (Bonus && _element == AetherlingElement.Ice)
            {
                worldDt = dt * 0.5f;
            }
            Simulate(stage, petPx, dt, worldDt);
        }

        Draw(ctx, dl, stage, petPx, dt);
    }

    private void Steer(OsAppContext ctx, GameStage stage, float petPx, float dt)
    {
        var dir = 0;
        var duck = false;
        var jump = false;
        if (stage.InputActive)
        {
            var keys = ctx.Capabilities.Keyboard;
            var left = keys.IsDown(AppKey.A) || keys.IsDown(AppKey.Left);
            var right = keys.IsDown(AppKey.D) || keys.IsDown(AppKey.Right);
            if (left != right)
            {
                dir = right ? 1 : -1;
            }
            duck = keys.IsDown(AppKey.S) || keys.IsDown(AppKey.Down);
            jump = keys.WasPressed(AppKey.Space) || keys.WasPressed(AppKey.W) || keys.WasPressed(AppKey.Up)
                || keys.WasPressed(AppKey.E);

            if (dir == 0 && ImGui.IsMouseDown(ImGuiMouseButton.Left))
            {
                var mouse = ImGui.GetIO().MousePos;
                var inside = mouse.X >= stage.Origin.X && mouse.X <= stage.Origin.X + stage.Size.X
                    && mouse.Y >= stage.Origin.Y && mouse.Y <= stage.Origin.Y + stage.Size.Y;
                if (inside)
                {
                    var aim = Math.Clamp((mouse.X - stage.Origin.X) / stage.Size.X, 0f, 1f);
                    var diff = aim - _petX;
                    if (MathF.Abs(diff) > petPx * 0.2f / stage.Size.X)
                    {
                        dir = diff > 0f ? 1 : -1;
                    }
                }
            }
        }

        _duck = duck && !Airborne;
        if (jump && !Airborne && !_duck)
        {
            _jumpT = 0f;
            stage.Sound(GameSound.Jump);
        }
        if (Airborne)
        {
            _jumpT += dt;
            var p = _jumpT / JumpSeconds;
            if (p >= 1f)
            {
                _jumpT = -1f;
                _jumpY = 0f;
            }
            else
            {
                _jumpY = MathF.Sin(p * MathF.PI) * petPx * JumpHeightPets;
            }
        }

        var mul = 1f;
        if (_nuisance == Nuisance.Mist && _nuisanceLeft > 0f)
        {
            mul *= 0.7f;
        }
        if (_duck)
        {
            mul *= 0.5f;
        }
        var accel = OnIce() ? SlideAccel : SteerAccel;
        var target = dir * SteerSpeed * mul;
        _vx += (target - _vx) * MathF.Min(1f, accel * dt);
        if (_nuisance == Nuisance.Gust && _nuisanceLeft > 0f)
        {
            _petX += _gustDir * 0.35f * dt;
        }
        var petHalf01 = petPx * 0.5f / stage.Size.X;
        _petX = Math.Clamp(_petX + (_vx * dt), petHalf01, 1f - petHalf01);
        if (dir != 0)
        {
            _facingLeft = dir < 0;
        }
    }

    private bool OnIce()
    {
        foreach (var patch in _patches)
        {
            if (MathF.Abs(patch.X01 - _petX) < patch.Half01)
            {
                return true;
            }
        }
        return false;
    }

    private void Simulate(GameStage stage, float petPx, float dt, float worldDt)
    {
        _elapsed += dt;
        _catchFlash = MathF.Max(0f, _catchFlash - dt);
        _droop = MathF.Max(0f, _droop - dt);
        _grace = MathF.Max(0f, _grace - dt);
        _shake = MathF.Max(0f, _shake - dt);
        _fadeT += dt;
        _meterGlide += (Math.Clamp(_meter / (float)GameScoring.CrystalCatchMeterPoints, 0f, 1f) - _meterGlide)
            * MathF.Min(1f, dt * 6f);
        _overlayDrift += new Vector2(-40f, 90f) * dt;

        AdvanceRealm(stage);
        AdvanceNuisance(stage, dt);
        AdvanceBonus(stage, petPx, dt);
        AdvanceShower(stage, dt);

        _spawnIn -= worldDt;
        if (_spawnIn <= 0f)
        {
            SpawnCatchable(stage, petPx);
            _spawnIn += SpawnInterval();
        }
        if (!Bonus && !Shower && _realmHazardsArmed && _elapsed >= _nextHazardAt)
        {
            SpawnHazard(stage);
        }

        var mouth = MouthBox(stage, petPx);
        var body = BodyBox(stage, petPx);
        StepCues(stage, worldDt);
        StepItems(stage, petPx, worldDt, mouth, body);
        StepCrossers(stage, petPx, worldDt, body);
        StepRollers(stage, petPx, worldDt, body);
        StepStrikes(stage, petPx, worldDt, body);
        for (var i = _patches.Count - 1; i >= 0; i--)
        {
            _patches[i].Age += dt;
            if (_patches[i].Age > 8f)
            {
                _patches.RemoveAt(i);
            }
        }
        for (var i = _arcs.Count - 1; i >= 0; i--)
        {
            _arcs[i].Age += dt;
            if (_arcs[i].Age > 0.3f)
            {
                _arcs.RemoveAt(i);
            }
        }
    }

    private float SpawnInterval()
    {
        if (Bonus || Shower)
        {
            return GameScoring.CrystalCatchSpawnFloorSeconds;
        }
        var interval = MathF.Max(0.45f, 0.95f - (_elapsed * 0.0072f)) / LapMul;
        return MathF.Max(0.3f, interval);
    }

    private void AdvanceRealm(GameStage stage)
    {
        Realm timeline;
        var lap = 0;
        var index = 0;
        if (_elapsed < CrystalCatchPieces.ShrineSeconds)
        {
            timeline = Realm.Shrine;
        }
        else
        {
            var step = (int)((_elapsed - CrystalCatchPieces.ShrineSeconds) / CrystalCatchPieces.RealmSeconds);
            lap = step / CrystalCatchPieces.Cycle.Length;
            timeline = CrystalCatchPieces.Cycle[step % CrystalCatchPieces.Cycle.Length];
            index = step + 1;
        }

        if (timeline != _realm)
        {
            _realm = timeline;
            _realmHazardsArmed = false;
            _nextNuisanceAt = _elapsed + 14f + ((float)_rng.NextDouble() * 6f);
            _deepestRealm = Math.Max(_deepestRealm, index);
            if (lap != _lap)
            {
                _lap = lap;
                Toast(string.Format(Loc.T("os.aetherling_crystalcatch_lap"), lap + 1), CrystalCatchPieces.Gold);
            }
            else
            {
                Toast(Loc.T($"os.aetherling_crystalcatch_realm_{CrystalCatchPieces.Key(timeline)}"), CrystalCatchPieces.Hue(timeline));
            }
            if (!Bonus)
            {
                ShowRealm(stage, timeline);
            }
        }
        if (!_realmHazardsArmed && _fadeT >= CrystalCatchPieces.FadeSeconds)
        {
            _realmHazardsArmed = true;
            _nextHazardAt = _elapsed + 1f;
        }
    }

    private void ShowRealm(GameStage stage, Realm realm)
    {
        if (realm == _shown)
        {
            return;
        }
        _prevShown = _shown;
        _shown = realm;
        _fadeT = 0f;
        if (!stage.ReduceMotion)
        {
            var hue = CrystalCatchPieces.Hue(realm);
            var top = new Vector2(stage.Origin.X + (stage.Size.X * 0.5f), stage.Origin.Y + (stage.Size.Y * 0.1f));
            _fx.Cascade(ParticleKind.Sparkle, GameScene.FxPoint(top, FxBottom(stage), stage.Size.Y), 18, hue, 120f, 26f);
        }
    }

    private void AdvanceNuisance(GameStage stage, float dt)
    {
        if (_nuisanceWarn > 0f)
        {
            _nuisanceWarn -= dt;
            if (_nuisanceWarn <= 0f)
            {
                _nuisanceLeft = _nuisance switch
                {
                    Nuisance.Gust => 2f,
                    Nuisance.Mist => 2f,
                    Nuisance.Sandstorm => 4f,
                    Nuisance.Static => 2f,
                    Nuisance.EmberRain => 4f,
                    _ => 0f,
                };
            }
            return;
        }
        if (_nuisanceLeft > 0f)
        {
            _nuisanceLeft -= dt;
            if (_nuisanceLeft <= 0f)
            {
                _nuisance = Nuisance.None;
            }
            return;
        }
        if (_realm == Realm.Shrine || Bonus || !_realmHazardsArmed || _elapsed < _nextNuisanceAt)
        {
            return;
        }
        _nextNuisanceAt = _elapsed + 14f + ((float)_rng.NextDouble() * 6f);
        _nuisance = _realm switch
        {
            Realm.Wind => Nuisance.Gust,
            Realm.Water => Nuisance.Mist,
            Realm.Earth => Nuisance.Sandstorm,
            Realm.Ice => Nuisance.IcePatch,
            Realm.Lightning => Nuisance.Static,
            _ => Nuisance.EmberRain,
        };
        var at = PetBottom(stage) - new Vector2(0f, Px(70f));
        Float(at, Loc.T($"os.aetherling_crystalcatch_nuisance_{_nuisance.ToString().ToLowerInvariant()}"),
            CrystalCatchPieces.Hue(_realm), 0.9f);
        if (_nuisance == Nuisance.IcePatch)
        {
            _patches.Add(new IcePatch
            {
                X01 = 0.2f + ((float)_rng.NextDouble() * 0.6f),
                Half01 = 0.12f,
            });
            _nuisance = Nuisance.None;
            return;
        }
        _gustDir = _rng.NextDouble() < 0.5 ? -1f : 1f;
        _nuisanceWarn = 0.6f;
    }

    private void AdvanceShower(GameStage stage, float dt)
    {
        if (Shower)
        {
            _showerLeft -= dt;
            return;
        }
        if (Bonus || _realm == Realm.Shrine || _elapsed < _nextShowerAt)
        {
            return;
        }
        _nextShowerAt = _elapsed + ShowerEvery;
        _showerLeft = ShowerSeconds;
        Toast(Loc.T("os.aetherling_crystalcatch_shower"), Look.CrystalPale);
        stage.Sound(GameSound.BigCrystal);
    }

    private void AdvanceBonus(GameStage stage, float petPx, float dt)
    {
        if (Bonus)
        {
            _bonusLeft -= dt;
            _bonusVeil = MathF.Min(1f, _bonusVeil + (dt / 0.6f));
            if (_element == AetherlingElement.Ice && _elapsed >= _nextRowAt)
            {
                _nextRowAt = _elapsed + 2f;
                SpawnFrozenRow(stage, petPx);
            }
            if (_elapsed >= _nextWaveAt)
            {
                _nextWaveAt = _elapsed + WaveEverySeconds;
                SpawnWave();
            }
            if (!stage.ReduceMotion && _elapsed >= _shineAt)
            {
                _shineAt = _elapsed + 0.08f;
                var body = PetBottom(stage) - new Vector2((((float)_rng.NextDouble() * 2f) - 1f) * petPx * 0.4f, (float)_rng.NextDouble() * petPx * 0.9f);
                _fx.Emit(ParticleKind.Sparkle, GameScene.FxPoint(body, FxBottom(stage), stage.Size.Y),
                    CrystalCatchPieces.Rainbow(_elapsed * 1.5f), 12f);
            }
            if (_element == AetherlingElement.Earth && _elapsed >= _nextGeodeAt)
            {
                _nextGeodeAt = _elapsed + 1.2f;
                _items.Add(new Fall
                {
                    X01 = 0.12f + ((float)_rng.NextDouble() * 0.76f),
                    Kind = FallKind.Geode,
                    Element = ElementIndex(_element),
                });
            }
            if (_bonusLeft <= 0f)
            {
                EndBonus(stage);
            }
            return;
        }
        _bonusVeil = MathF.Max(0f, _bonusVeil - (dt / 0.6f));
        if (_meter >= GameScoring.CrystalCatchMeterPoints && !_ending)
        {
            StartBonus(stage, PetBottom(stage) - new Vector2(0f, petPx * 0.5f));
        }
    }

    private void StartBonus(GameStage stage, Vector2 at)
    {
        _meter = 0;
        _bonusLeft = GameScoring.CrystalCatchBonusSeconds;
        _bonusTally = 0;
        _attunements++;
        _nextRowAt = _elapsed + 0.8f;
        _nextGeodeAt = _elapsed + 0.6f;
        _nextWaveAt = _elapsed + 0.4f;
        _grace = 0f;
        ShowRealm(stage, CrystalCatchPieces.ForElement(_element));
        Toast(Loc.T("os.aetherling_crystalcatch_attune"), CrystalCatchPieces.ElementColour(_element));
        Float(at - new Vector2(0f, Px(30f)),
            Loc.T($"os.aetherling_crystalcatch_bonus_{CrystalCatchPieces.ElementKey(_element)}"),
            CrystalCatchPieces.ElementColour(_element), 1f);
        stage.Sound(GameSound.BigCrystal);

        var element = ElementIndex(_element);
        foreach (var item in _items)
        {
            if (!Catchable(item.Kind))
            {
                item.Kind = FallKind.Crystal;
                item.Element = element;
                item.Vy01 = 0.5f;
                item.Vx01 = 0f;
                item.Spin = 0f;
                Sparkle(stage, ItemScreen(stage, petPx: 0f, item), CrystalCatchPieces.ElementColour(_element));
            }
        }
        foreach (var crosser in _crossers)
        {
            var at01 = crosser.X01;
            _items.Add(new Fall
            {
                X01 = Math.Clamp(at01, LaneMin, LaneMax),
                Y01 = 0.6f,
                Vy01 = 0.5f,
                Kind = FallKind.Crystal,
                Element = element,
            });
        }
        _crossers.Clear();
        _rollers.Clear();
        _strikes.Clear();
        _cues.Clear();
        _nuisance = Nuisance.None;
        _nuisanceLeft = 0f;
        _nuisanceWarn = 0f;
        _showerLeft = 0f;
        if (!stage.ReduceMotion)
        {
            _fx.BurstRadial(ParticleKind.Sparkle, GameScene.FxPoint(at, FxBottom(stage), stage.Size.Y), 24,
                CrystalCatchPieces.ElementColour(_element), 20f, 120f);
        }
    }

    private void EndBonus(GameStage stage)
    {
        _bonusLeft = 0f;
        _score += _bonusTally;
        Float(PetBottom(stage) - new Vector2(0f, Px(80f)),
            string.Format(Loc.T("os.aetherling_crystalcatch_bonus_total"), _bonusTally.ToString("N0")),
            CrystalCatchPieces.Gold, 1.2f);
        _bonusTally = 0;
        ShowRealm(stage, _realm);
        _nextHazardAt = _elapsed + 3f;
        _nextShowerAt = MathF.Max(_nextShowerAt, _elapsed + 10f);
        _easeUntil = _elapsed + EaseAfterBonusSeconds;
        foreach (var item in _items)
        {
            if (item.Kind == FallKind.Geode)
            {
                item.Age = 10f;
            }
        }
    }

    private static int ElementIndex(AetherlingElement element)
    {
        for (var i = 0; i < Elements.All.Count; i++)
        {
            if (Elements.All[i].Value == element)
            {
                return i;
            }
        }
        return 0;
    }

    private static bool Catchable(FallKind kind) => kind < FallKind.Puff;

    private static bool BreaksCombo(FallKind kind) => kind is FallKind.Crystal or FallKind.Prism;

    private int Mult() => _combo >= 50 ? 4 : _combo >= 25 ? 3 : _combo >= 10 ? 2 : 1;

    private static int BasePoints(FallKind kind) => kind switch
    {
        FallKind.Prism => GameScoring.CrystalCatchPrismPoints,
        FallKind.Nugget => GameScoring.CrystalCatchPrismPoints,
        FallKind.Frost => GameScoring.CrystalCatchPoints * 2,
        FallKind.Ember => GameScoring.CrystalCatchEmberPoints,
        FallKind.Attune => 0,
        _ => GameScoring.CrystalCatchPoints,
    };

    private void SpawnCatchable(GameStage stage, float petPx)
    {
        var ramp = Math.Clamp(_elapsed / 100f, 0f, 1f);
        var item = new Fall
        {
            X01 = SpawnX(),
            Y01 = -0.06f,
            Vy01 = (0.35f + (ramp * 0.45f)) * (0.9f + ((float)_rng.NextDouble() * 0.2f)) * LapMul,
            Kind = FallKind.Crystal,
            Element = Bonus ? ElementIndex(_element) : _rng.Next(Elements.All.Count),
            Sway = (float)_rng.NextDouble() * MathF.Tau,
        };
        if (_realm == Realm.Shrine && !Bonus)
        {
            item.Vy01 = 0.32f;
        }

        if (Bonus)
        {
            switch (_element)
            {
                case AetherlingElement.Fire:
                    if (_rng.NextDouble() < 0.3)
                    {
                        item.Kind = FallKind.Cluster;
                    }
                    break;
                case AetherlingElement.Water:
                    item.Kind = FallKind.Bubble;
                    item.Vy01 *= 0.55f;
                    item.SwayAmp = 0.05f;
                    item.SwayFreq = 1.6f;
                    break;
                case AetherlingElement.Wind:
                    item.SwayAmp = 0.08f;
                    item.SwayFreq = 2.4f;
                    break;
            }
            _items.Add(item);
            return;
        }

        var roll = _rng.NextDouble();
        if (!Shower && _realm != Realm.Shrine && roll < 0.08)
        {
            item.Kind = _realm switch
            {
                Realm.Wind => FallKind.Dandelion,
                Realm.Water => FallKind.Bubble,
                Realm.Earth => FallKind.Nugget,
                Realm.Ice => FallKind.Frost,
                Realm.Lightning => FallKind.Charged,
                _ => FallKind.Ember,
            };
            item.Element = ElementIndex(CrystalCatchPieces.Element(_realm));
            if (item.Kind == FallKind.Dandelion)
            {
                item.Vy01 *= 0.4f;
                item.SwayAmp = 0.1f;
                item.SwayFreq = 1.4f;
            }
            else if (item.Kind == FallKind.Bubble)
            {
                item.Vy01 *= 0.55f;
                item.SwayAmp = 0.05f;
                item.SwayFreq = 1.6f;
            }
        }
        else if (!Shower && _elapsed > 15f && roll < 0.13)
        {
            item.Kind = FallKind.Prism;
        }

        if (item.Kind == FallKind.Crystal && _realm != Realm.Shrine)
        {
            // Straight falls until the first Attunement; diagonals and curves are for later (owner, 2026-09-21).
            var style = _attunements > 0 ? _rng.NextDouble() : 1.0;
            if (_elapsed > 70f && style < 0.35)
            {
                item.SwayAmp = 0.06f + (ramp * 0.08f);
                item.SwayFreq = 1.8f + ((float)_rng.NextDouble() * 1.4f);
            }
            else if (style < 0.7)
            {
                var direction = _rng.NextDouble() < 0.5 ? -1f : 1f;
                item.Vx01 = direction * (0.05f + (ramp * 0.1f)) * (0.8f + ((float)_rng.NextDouble() * 0.4f));
            }
        }
        _items.Add(item);
    }

    /// <summary>A sway of crystals across the whole lane, each a step lower than the last so the band
    /// arrives as one sweeping curve, the Attunement's big drop.</summary>
    private void SpawnWave()
    {
        var element = ElementIndex(_element);
        var leftToRight = _rng.NextDouble() < 0.5;
        var phase = (float)_rng.NextDouble() * MathF.Tau;
        for (var i = 0; i < WaveCrystals; i++)
        {
            var slot = leftToRight ? i : WaveCrystals - 1 - i;
            var item = new Fall
            {
                X01 = LaneMin + ((LaneMax - LaneMin) * slot / (WaveCrystals - 1)),
                Y01 = -0.06f - (i * 0.045f),
                Vy01 = 0.5f * LapMul,
                SwayAmp = 0.05f,
                SwayFreq = 1.8f,
                Sway = phase + (i * 0.6f),
                Kind = _element == AetherlingElement.Water ? FallKind.Bubble : FallKind.Crystal,
                Element = element,
            };
            if (item.Kind == FallKind.Bubble)
            {
                item.Vy01 *= 0.55f;
            }
            _items.Add(item);
        }
    }

    private void SpawnFrozenRow(GameStage stage, float petPx)
    {
        var mouthY01 = (PetBottom(stage).Y - (petPx * 0.6f) - stage.Origin.Y) / stage.Size.Y;
        var element = ElementIndex(_element);
        for (var i = 0; i < 5; i++)
        {
            _items.Add(new Fall
            {
                X01 = 0.12f + (i * 0.19f),
                Y01 = mouthY01,
                Vy01 = 0.5f,
                Hold = 3f,
                Kind = FallKind.Crystal,
                Element = element,
            });
        }
        Sparkle(stage, new Vector2(stage.Origin.X + (stage.Size.X * 0.5f), stage.Origin.Y + (mouthY01 * stage.Size.Y)),
            CrystalCatchPieces.ElementColour(_element));
    }

    /// <summary>A spawn column clear of everything still near the top, so a crystal never rides down glued
    /// to a hazard it is impossible to take without, and never into a strike or a marked landing.</summary>
    private float SpawnX()
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var x = LaneMin + ((float)_rng.NextDouble() * (LaneMax - LaneMin));
            if (ColumnClear(x))
            {
                return x;
            }
        }
        return LaneMin + ((float)_rng.NextDouble() * (LaneMax - LaneMin));
    }

    private bool ColumnClear(float x)
    {
        foreach (var other in _items)
        {
            if (other.Y01 < 0.22f && MathF.Abs(other.X01 - x) < 0.14f)
            {
                return false;
            }
            if (!Catchable(other.Kind) && MathF.Abs(other.LandX01 - x) < 0.1f && other.Kind is FallKind.Rock or FallKind.Meteor)
            {
                return false;
            }
        }
        foreach (var strike in _strikes)
        {
            if (MathF.Abs(strike.X01 - x) < 0.12f)
            {
                return false;
            }
        }
        foreach (var cue in _cues)
        {
            if (MathF.Abs(cue.X01 - x) < 0.12f)
            {
                return false;
            }
        }
        return true;
    }

    private int LiveHeartHazards()
    {
        var count = _crossers.Count + _rollers.Count + _strikes.Count + _cues.Count;
        foreach (var item in _items)
        {
            if (!Catchable(item.Kind))
            {
                count++;
            }
        }
        return count;
    }

    private void SpawnHazard(GameStage stage)
    {
        _nextHazardAt = _elapsed + MathF.Max(HazardGapSeconds, 3.2f - (_elapsed * 0.006f));
        if (_realm == Realm.Shrine)
        {
            if (_elapsed >= 12f && LiveHeartHazards() == 0 && _deepestRealm == 0 && !_shrinePuffShown)
            {
                _shrinePuffShown = true;
                AddFaller(FallKind.Puff, SpawnX(), 0.28f);
            }
            return;
        }
        // The stretch after an Attunement builds back up instead of snapping to full pressure: one
        // hazard at a time, a longer gap, and the duck and jump kinds weighted in over the ease.
        var ease = Math.Clamp((_easeUntil - _elapsed) / EaseAfterBonusSeconds, 0f, 1f);
        if (ease > 0f)
        {
            _nextHazardAt += HazardGapSeconds * 1.5f * ease;
        }
        if (LiveHeartHazards() >= (ease > 0f ? 1 : _lap >= 1 ? 3 : 2))
        {
            return;
        }

        var regular = _rng.NextDouble() < 0.25;
        if (regular)
        {
            var pick = _rng.NextDouble();
            if (_elapsed > 50f && _attunements > 0 && pick < 0.25)
            {
                AddCrosser(CrosserKind.Flyer);
            }
            else if (_elapsed > 45f && pick < 0.5)
            {
                AddFaller(FallKind.Urchin, SpawnX(), 0.65f * LapMul, vx: (_rng.NextDouble() < 0.5 ? -1f : 1f) * 0.12f);
            }
            else if (_elapsed > 30f && pick < 0.75)
            {
                AddFaller(FallKind.Bomb, SpawnX(), 0.4f * LapMul);
            }
            else
            {
                AddFaller(FallKind.Puff, SpawnX(), 0.32f * LapMul);
            }
            return;
        }

        // Nothing to duck or jump before the first Attunement (owner, 2026-09-21).
        var lane = _attunements > 0 && _rng.NextDouble() >= ease ? _rng.Next(3) : 0;
        switch (_realm)
        {
            case Realm.Wind:
                if (lane == 0)
                {
                    AddFaller(FallKind.Branch, SpawnX(), 0.42f * LapMul, spin: 1.6f);
                }
                else if (lane == 1)
                {
                    AddCrosser(CrosserKind.LeafSwarm);
                }
                else
                {
                    AddRoller(RollerKind.Tumbleweed);
                }
                break;
            case Realm.Water:
                if (lane == 0)
                {
                    _cues.Add(new Cue { X01 = SpawnX(), Kind = CueKind.Drip });
                }
                else if (lane == 1)
                {
                    AddCrosser(CrosserKind.Fish);
                }
                else
                {
                    AddRoller(RollerKind.Wave);
                }
                break;
            case Realm.Earth:
                if (lane == 0)
                {
                    var x = SpawnX();
                    AddFaller(FallKind.Rock, x, 0.55f * LapMul, spin: 0.9f, landX: x);
                }
                else if (lane == 1)
                {
                    AddCrosser(CrosserKind.Hawk);
                }
                else
                {
                    AddRoller(RollerKind.Boulder);
                }
                break;
            case Realm.Ice:
                if (lane == 0)
                {
                    _cues.Add(new Cue { X01 = SpawnX(), Kind = CueKind.Shimmer });
                }
                else if (lane == 1)
                {
                    AddCrosser(CrosserKind.Owl);
                }
                else
                {
                    AddRoller(RollerKind.Snowball);
                }
                break;
            case Realm.Lightning:
                if (lane == 0)
                {
                    _strikes.Add(new Strike { X01 = 0.1f + ((float)_rng.NextDouble() * 0.8f) });
                }
                else if (lane == 1)
                {
                    AddCrosser(CrosserKind.Thundercloud);
                }
                else
                {
                    AddRoller(RollerKind.GroundSpark);
                }
                break;
            default:
                if (lane == 0)
                {
                    var land = 0.15f + ((float)_rng.NextDouble() * 0.7f);
                    var dir = land < 0.5f ? 1f : -1f;
                    var vy = 0.6f * LapMul;
                    var start = land - (dir * 0.35f);
                    AddFaller(FallKind.Meteor, start, vy, vx: dir * 0.35f * vy / 1.06f, landX: land);
                }
                else if (lane == 1)
                {
                    AddCrosser(CrosserKind.Phoenix);
                }
                else
                {
                    AddRoller(RollerKind.LavaBubble);
                }
                break;
        }
    }


    private void AddFaller(FallKind kind, float x, float vy, float vx = 0f, float spin = 0f, float landX = -1f)
    {
        _items.Add(new Fall
        {
            X01 = x,
            Y01 = -0.08f,
            Vy01 = vy,
            Vx01 = vx,
            Spin = spin,
            LandX01 = landX,
            Kind = kind,
        });
    }

    /// <summary>Anything that enters from a side enters from the side away from the creature's nearest
    /// wall, so a creature standing at the edge is never hit before it can see what is coming (owner,
    /// 2026-09-21).</summary>
    private float FarSideDir() => _petX < 0.5f ? -1f : 1f;

    private void AddCrosser(CrosserKind kind)
    {
        var dir = FarSideDir();
        var speed = kind switch
        {
            CrosserKind.Fish => 0.4f,
            CrosserKind.LeafSwarm => 0.45f,
            CrosserKind.Phoenix => 0.42f,
            CrosserKind.Thundercloud => 0.26f,
            _ => 0.32f,
        };
        _crossers.Add(new Crosser
        {
            X01 = dir > 0f ? -0.12f : 1.12f,
            Dir = dir,
            Speed = speed * LapMul,
            Delay = CrosserWarnSeconds,
            Kind = kind,
        });
    }

    private void AddRoller(RollerKind kind)
    {
        var dir = FarSideDir();
        if (kind == RollerKind.LavaBubble)
        {
            var x = _petX < 0.5f ? 0.62f + ((float)_rng.NextDouble() * 0.26f) : 0.12f + ((float)_rng.NextDouble() * 0.26f);
            _rollers.Add(new Roller { X01 = x, Dir = 0f, Speed = 0f, Kind = kind });
            return;
        }
        var speed = kind switch
        {
            RollerKind.Wave => 0.38f,
            RollerKind.GroundSpark => 0.5f,
            RollerKind.Tumbleweed => 0.34f,
            _ => 0.3f,
        };
        _rollers.Add(new Roller
        {
            X01 = dir > 0f ? -0.1f : 1.1f,
            Dir = dir,
            Speed = speed * LapMul,
            Delay = CrosserWarnSeconds,
            Kind = kind,
        });
    }

    private void StepCues(GameStage stage, float dt)
    {
        for (var i = _cues.Count - 1; i >= 0; i--)
        {
            var cue = _cues[i];
            cue.Age += dt;
            if (cue.Age < CueSeconds)
            {
                continue;
            }
            _cues.RemoveAt(i);
            if (cue.Kind == CueKind.Drip)
            {
                AddFaller(FallKind.Drop, cue.X01, 1.3f * LapMul);
            }
            else
            {
                AddFaller(FallKind.Icicle, cue.X01, 1.5f * LapMul);
            }
        }
    }

    private void StepItems(GameStage stage, float petPx, float dt, RectF mouth, RectF body)
    {
        var magnet = Bonus && _element == AetherlingElement.Wind;
        var jitter = _nuisance == Nuisance.Static && _nuisanceLeft > 0f;
        var gust = _nuisance == Nuisance.Gust && _nuisanceLeft > 0f;
        var floorY = PetBottom(stage).Y;
        for (var i = _items.Count - 1; i >= 0; i--)
        {
            var item = _items[i];
            item.Age += dt;
            if (item.Kind == FallKind.Geode)
            {
                if (item.Age > 4f)
                {
                    _items.RemoveAt(i);
                    continue;
                }
            }
            else if (item.Hold > 0f)
            {
                item.Hold -= dt;
            }
            else if (item.Kind == FallKind.FrostShard)
            {
                item.X01 += item.Vx01 * dt;
                item.Vx01 *= MathF.Max(0f, 1f - (dt * 4f));
                if (item.Age > 4f)
                {
                    _items.RemoveAt(i);
                    continue;
                }
            }
            else
            {
                item.Y01 += item.Vy01 * dt;
                item.X01 += item.Vx01 * dt;
                item.Angle += item.Spin * dt;
                if (item.Kind == FallKind.Shard)
                {
                    item.Vy01 += 1.6f * dt;
                }
                if (item.Kind != FallKind.Meteor && (item.X01 < LaneMin || item.X01 > LaneMax))
                {
                    item.X01 = Math.Clamp(item.X01, LaneMin, LaneMax);
                    item.Vx01 = -item.Vx01;
                }
                if (Catchable(item.Kind) && item.Kind != FallKind.Attune)
                {
                    if (magnet)
                    {
                        item.X01 += (_petX - item.X01) * MathF.Min(1f, dt * 3.2f);
                    }
                    if (jitter)
                    {
                        item.X01 += (((float)_rng.NextDouble() * 2f) - 1f) * 0.012f;
                    }
                }
                if (gust && item.Kind != FallKind.Attune)
                {
                    item.X01 += _gustDir * 0.25f * dt;
                }
                if (item.Kind == FallKind.Ember && item.Age > 3f)
                {
                    _items.RemoveAt(i);
                    Sparkle(stage, ItemScreen(stage, petPx, item), CrystalCatchPieces.Hue(Realm.Fire));
                    continue;
                }
            }

            var at = ItemScreen(stage, petPx, item);
            var half = ItemHalf(petPx, item.Kind);
            var rect = new RectF(at.X - half.X, at.Y - half.Y, at.X + half.X, at.Y + half.Y);

            if (Catchable(item.Kind))
            {
                if (!_duck && mouth.Contains(at))
                {
                    _items.RemoveAt(i);
                    Catch(stage, petPx, item, at);
                    continue;
                }
            }
            else if (!Bonus && _grace <= 0f && rect.Overlaps(body))
            {
                _items.RemoveAt(i);
                if (item.Kind == FallKind.Bomb && !stage.ReduceMotion)
                {
                    var fxAt = GameScene.FxPoint(at, FxBottom(stage), stage.Size.Y);
                    _fx.BurstRadial(ParticleKind.Spark, fxAt, 14, Look.Spark, 12f, 120f);
                }
                LoseHeart(stage, at);
                continue;
            }

            if (item.Kind != FallKind.Geode && item.Kind != FallKind.FrostShard && at.Y + half.Y >= floorY)
            {
                _items.RemoveAt(i);
                var floor = at with { Y = floorY - Px(4f) };
                Land(stage, petPx, item, floor, body);
            }
        }
    }

    private void Land(GameStage stage, float petPx, Fall item, Vector2 floor, RectF body)
    {
        var fxAt = GameScene.FxPoint(floor, FxBottom(stage), stage.Size.Y);
        switch (item.Kind)
        {
            case FallKind.Frost:
                for (var s = 0; s < 3; s++)
                {
                    _items.Add(new Fall
                    {
                        X01 = Math.Clamp(item.X01, 0.06f, 0.94f),
                        Y01 = (floor.Y - (petPx * 0.15f) - stage.Origin.Y) / stage.Size.Y,
                        Vx01 = (s - 1) * 0.12f,
                        Kind = FallKind.FrostShard,
                        Element = item.Element,
                    });
                }
                if (!stage.ReduceMotion)
                {
                    _fx.Burst(ParticleKind.Shard, fxAt, 6, CrystalCatchPieces.ElementColour(AetherlingElement.Ice), 30f);
                }
                break;
            case FallKind.Bomb:
                if (!stage.ReduceMotion)
                {
                    _fx.BurstRadial(ParticleKind.Spark, fxAt, 8, Look.Spark, 10f, 80f);
                }
                if (!Bonus)
                {
                    var gap = MathF.Abs(floor.X - (body.Left + body.Right) * 0.5f) - ((body.Right - body.Left) * 0.5f) - (petPx * 0.3f);
                    if (gap >= 0f && gap < Px(14f))
                    {
                        Award(stage, GameScoring.CrystalCatchClosePoints, floor - new Vector2(0f, Px(20f)),
                            Loc.T("os.aetherling_crystalcatch_close"), CrystalCatchPieces.Gold);
                    }
                }
                break;
            case FallKind.Rock:
            case FallKind.Meteor:
                _shake = stage.ReduceMotion ? 0f : 0.25f;
                if (!stage.ReduceMotion)
                {
                    _fx.Burst(ParticleKind.Mote, fxAt, 8, item.Kind == FallKind.Meteor
                        ? new Vector4(0.3f, 0.2f, 0.2f, 0.9f)
                        : new Vector4(0.7f, 0.55f, 0.4f, 0.8f), 40f);
                }
                break;
            case FallKind.Drop:
            case FallKind.Icicle:
            case FallKind.Puff:
            case FallKind.Urchin:
            case FallKind.Branch:
                if (!stage.ReduceMotion)
                {
                    _fx.Burst(ParticleKind.Mote, fxAt, 5, CrystalCatchPieces.Dark(_shown) with { W = 0.7f }, 30f);
                }
                break;
            default:
                if (!Bonus && BreaksCombo(item.Kind))
                {
                    _dropped++;
                    _combo = 0;
                    if (!stage.ReduceMotion)
                    {
                        _fx.Emit(ParticleKind.Ring, fxAt, Look.Whisper with { W = 0.6f }, 40f);
                    }
                }
                break;
        }
    }

    private void Catch(GameStage stage, float petPx, Fall item, Vector2 at)
    {
        var fxAt = GameScene.FxPoint(at, FxBottom(stage), stage.Size.Y);
        if (item.Kind == FallKind.Attune)
        {
            StartBonus(stage, at);
            return;
        }

        var accent = Elements.All[Math.Clamp(item.Element, 0, Elements.All.Count - 1)].Accent;
        var big = item.Kind is FallKind.Prism or FallKind.Nugget or FallKind.Ember or FallKind.Cluster or FallKind.Charged;
        _combo++;
        _bestCombo = Math.Max(_bestCombo, _combo);
        _caught++;
        _catchFlash = 0.15f;
        if (_combo is 10 or 25 or 50)
        {
            Toast(string.Format(Loc.T("os.aetherling_crystalcatch_combo"), Mult()), CrystalCatchPieces.Gold);
        }

        var points = BasePoints(item.Kind) * Mult();
        var floor = PetBottom(stage).Y;
        var label = (string?)null;
        if (MathF.Abs(at.X - PetBottom(stage).X) < petPx * 0.12f)
        {
            points += GameScoring.CrystalCatchPerfectBonus;
            label = Loc.T("os.aetherling_crystalcatch_perfect");
        }
        else if (at.Y < floor - _jumpY - (petPx * 0.5f) && Airborne && _jumpY > petPx * 0.5f)
        {
            points += GameScoring.CrystalCatchPerfectBonus;
            label = Loc.T("os.aetherling_crystalcatch_high");
        }
        Award(stage, points, at - new Vector2(0f, Px(14f)), label ?? $"+{points}", big ? CrystalCatchPieces.Gold : accent);
        if (item.Kind == FallKind.Dandelion)
        {
            _meter += points;
        }
        stage.Sound(big ? GameSound.BigCrystal : GameSound.Crystal);

        if (!stage.ReduceMotion)
        {
            _fx.Burst(ParticleKind.Shard, fxAt, big ? 10 : 6, accent, 30f);
            _fx.Burst(ParticleKind.Mote, fxAt, 4, Look.CrystalPale with { W = 0.7f }, 40f);
            if (big || (_combo > 0 && _combo % 5 == 0))
            {
                _fx.BurstRadial(ParticleKind.Sparkle, fxAt, 10, Look.Spark, 14f, 70f);
            }
        }

        switch (item.Kind)
        {
            case FallKind.Cluster:
                SplitInto(item, 5, 0.55f);
                break;
            case FallKind.Bubble:
                SplitInto(item, 3, 0.35f);
                if (!stage.ReduceMotion)
                {
                    _fx.Emit(ParticleKind.Ring, fxAt, CrystalCatchPieces.ElementColour(AetherlingElement.Water) with { W = 0.8f }, 40f);
                }
                break;
            case FallKind.Geode:
                SplitInto(item, 3, 0.45f);
                break;
            case FallKind.Charged:
                Zap(stage, petPx, at, 0.25f);
                break;
        }
        if (Bonus && _element == AetherlingElement.Lightning && item.Kind != FallKind.Charged)
        {
            Zap(stage, petPx, at, 0.33f);
        }
    }

    /// <summary>Every crystal within <paramref name="reach01"/> of the catch is pulled in as caught too,
    /// with an arc drawn to each.</summary>
    private void Zap(GameStage stage, float petPx, Vector2 from, float reach01)
    {
        var reach = reach01 * stage.Size.X;
        for (var i = _items.Count - 1; i >= 0; i--)
        {
            var other = _items[i];
            if (other.Kind is not (FallKind.Crystal or FallKind.Shard or FallKind.Prism) || other.Hold > 0f)
            {
                continue;
            }
            var at = ItemScreen(stage, petPx, other);
            if (MathF.Abs(at.X - from.X) > reach || at.Y < stage.Origin.Y)
            {
                continue;
            }
            _items.RemoveAt(i);
            _arcs.Add(new Arc { From = from, To = at });
            _combo++;
            _bestCombo = Math.Max(_bestCombo, _combo);
            _caught++;
            var points = BasePoints(other.Kind) * Mult();
            Award(stage, points, at - new Vector2(0f, Px(14f)), $"+{points}", CrystalCatchPieces.ElementColour(AetherlingElement.Lightning));
            Sparkle(stage, at, CrystalCatchPieces.ElementColour(AetherlingElement.Lightning));
        }
    }

    private void SplitInto(Fall item, int count, float speed)
    {
        for (var s = 0; s < count; s++)
        {
            var angle = -MathF.PI * 0.5f + (((s + 0.5f) / count) - 0.5f) * MathF.PI * 0.9f;
            _items.Add(new Fall
            {
                X01 = item.X01,
                Y01 = item.Y01 - 0.02f,
                Vx01 = MathF.Cos(angle) * speed * 0.5f,
                Vy01 = MathF.Sin(angle) * speed,
                Kind = FallKind.Shard,
                Element = item.Element,
            });
        }
    }

    private void Award(GameStage stage, int points, Vector2 at, string label, Vector4 colour)
    {
        if (Bonus)
        {
            _bonusTally = Math.Min(GameScoring.CrystalCatchBonusStageCap, _bonusTally + points);
        }
        else
        {
            _score += points;
            _meter += points;
        }
        Float(at, label, colour, points >= 100 ? 1.1f : 0.9f);
    }

    private void StepCrossers(GameStage stage, float petPx, float dt, RectF body)
    {
        for (var i = _crossers.Count - 1; i >= 0; i--)
        {
            var crosser = _crossers[i];
            if (crosser.Delay > 0f)
            {
                crosser.Delay -= dt;
                continue;
            }
            crosser.Age += dt;
            crosser.X01 += crosser.Dir * crosser.Speed * dt;
            if (_nuisance == Nuisance.Gust && _nuisanceLeft > 0f)
            {
                crosser.X01 += _gustDir * 0.25f * dt;
            }
            if (crosser.X01 < -0.15f || crosser.X01 > 1.15f)
            {
                _crossers.RemoveAt(i);
                continue;
            }
            var at = CrosserScreen(stage, petPx, crosser);
            var half = new Vector2(petPx * 0.3f, petPx * 0.2f);
            var rect = new RectF(at.X - half.X, at.Y - half.Y, at.X + half.X, at.Y + half.Y);
            if (!Bonus && _grace <= 0f && rect.Overlaps(body))
            {
                _crossers.RemoveAt(i);
                LoseHeart(stage, at);
            }
        }
    }

    private void StepRollers(GameStage stage, float petPx, float dt, RectF body)
    {
        for (var i = _rollers.Count - 1; i >= 0; i--)
        {
            var roller = _rollers[i];
            if (roller.Delay > 0f)
            {
                roller.Delay -= dt;
                continue;
            }
            roller.Age += dt;
            roller.X01 += roller.Dir * roller.Speed * dt;
            roller.Angle += roller.Dir * roller.Speed * dt * 9f;
            if (roller.Kind == RollerKind.LavaBubble)
            {
                if (roller.Age > 1.7f)
                {
                    _rollers.RemoveAt(i);
                    continue;
                }
                if (roller.Age < 1f)
                {
                    continue;
                }
            }
            else if (roller.X01 < -0.15f || roller.X01 > 1.15f)
            {
                _rollers.RemoveAt(i);
                continue;
            }
            var size = RollerSize(petPx, roller);
            var at = RollerScreen(stage, petPx, roller);
            var rect = new RectF(at.X - (size * 0.45f), at.Y - (size * 0.9f), at.X + (size * 0.45f), at.Y);
            if (!Bonus && _grace <= 0f && rect.Overlaps(body))
            {
                _rollers.RemoveAt(i);
                LoseHeart(stage, at);
            }
        }
    }

    private void StepStrikes(GameStage stage, float petPx, float dt, RectF body)
    {
        for (var i = _strikes.Count - 1; i >= 0; i--)
        {
            var strike = _strikes[i];
            strike.Age += dt;
            if (strike.Age > 1.6f)
            {
                _strikes.RemoveAt(i);
                continue;
            }
            if (strike.Age < 0.8f || strike.Age > 1.25f)
            {
                continue;
            }
            var x = stage.Origin.X + (strike.X01 * stage.Size.X);
            var half = petPx * 0.22f;
            var rect = new RectF(x - half, stage.Origin.Y, x + half, PetBottom(stage).Y);
            if (!Bonus && _grace <= 0f && rect.Overlaps(body))
            {
                _strikes.RemoveAt(i);
                LoseHeart(stage, new Vector2(x, body.Top));
            }
        }
    }

    private void LoseHeart(GameStage stage, Vector2 at)
    {
        _hearts--;
        _combo = 0;
        _droop = 0.4f;
        _grace = GraceSeconds;
        _shake = stage.ReduceMotion ? 0f : 0.3f;
        stage.Sound(GameSound.Thud);
        if (!stage.ReduceMotion)
        {
            var fxAt = GameScene.FxPoint(at, FxBottom(stage), stage.Size.Y);
            _fx.Burst(ParticleKind.Mote, fxAt, 8, new Vector4(0.55f, 0.55f, 0.62f, 0.8f), 40f);
        }
        if (_hearts <= 0)
        {
            _ending = true;
            _endT = 0f;
        }
    }

    private void Sparkle(GameStage stage, Vector2 at, Vector4 colour)
    {
        if (stage.ReduceMotion)
        {
            return;
        }
        _fx.BurstRadial(ParticleKind.Sparkle, GameScene.FxPoint(at, FxBottom(stage), stage.Size.Y), 6, colour, 8f, 50f);
    }

    private void Float(Vector2 at, string text, Vector4 colour, float scale) =>
        _texts.Add(new FloatText(at, text, colour, scale));

    private void Toast(string text, Vector4 colour)
    {
        _toast = text;
        _toastAge = 0f;
        _toastColour = colour;
    }

    private readonly record struct RectF(float Left, float Top, float Right, float Bottom)
    {
        public bool Contains(Vector2 p) => p.X >= Left && p.X <= Right && p.Y >= Top && p.Y <= Bottom;

        public bool Overlaps(RectF o) => Left <= o.Right && Right >= o.Left && Top <= o.Bottom && Bottom >= o.Top;
    }

    private static float GroundHeight(GameStage stage) =>
        CrystalCatchPieces.LayerWidth(stage) * CrystalCatchPieces.GroundHeightFraction;

    private static float FloorY(GameStage stage) =>
        stage.Origin.Y + stage.Size.Y - GroundHeight(stage) + (GroundHeight(stage) * CrystalCatchPieces.FloorFraction);

    private Vector2 PetBottom(GameStage stage) => new(stage.Origin.X + (_petX * stage.Size.X), FloorY(stage));

    private RectF MouthBox(GameStage stage, float petPx)
    {
        var bottom = PetBottom(stage);
        var halfW = petPx * 0.35f;
        var top = bottom.Y - _jumpY - (petPx * 1.15f);
        return new RectF(bottom.X - halfW, top, bottom.X + halfW, bottom.Y - _jumpY - (petPx * 0.1f));
    }

    private RectF BodyBox(GameStage stage, float petPx)
    {
        var bottom = PetBottom(stage);
        var halfW = petPx * 0.4f;
        var height = petPx * (_duck ? 0.45f : 0.95f);
        return new RectF(bottom.X - halfW, bottom.Y - _jumpY - height, bottom.X + halfW, bottom.Y - _jumpY);
    }

    private Vector2 ItemScreen(GameStage stage, float petPx, Fall item)
    {
        if (item.Kind == FallKind.Geode)
        {
            var rise = Look.EaseOut(MathF.Min(1f, item.Age));
            return new Vector2(stage.Origin.X + (item.X01 * stage.Size.X), FloorY(stage) - (petPx * 1.3f * rise));
        }
        var sway = item.SwayAmp > 0f
            ? MathF.Sin((_elapsed * item.SwayFreq) + item.Sway) * item.SwayAmp
            : 0f;
        return new Vector2(
            stage.Origin.X + (Math.Clamp(item.X01 + sway, Catchable(item.Kind) ? LaneMin : 0.03f, Catchable(item.Kind) ? LaneMax : 0.97f) * stage.Size.X),
            stage.Origin.Y + (item.Y01 * stage.Size.Y));
    }

    private static Vector2 ItemHalf(float petPx, FallKind kind) => kind switch
    {
        FallKind.Branch => new Vector2(petPx * 0.38f, petPx * 0.1f),
        FallKind.Icicle => new Vector2(petPx * 0.1f, petPx * 0.35f),
        FallKind.Drop => new Vector2(petPx * 0.12f, petPx * 0.22f),
        FallKind.Rock or FallKind.Meteor or FallKind.Bomb => new Vector2(petPx * 0.22f, petPx * 0.22f),
        FallKind.Puff => new Vector2(petPx * 0.26f, petPx * 0.2f),
        FallKind.Urchin => new Vector2(petPx * 0.2f, petPx * 0.2f),
        _ => new Vector2(petPx * 0.14f, petPx * 0.14f),
    };

    private Vector2 CrosserScreen(GameStage stage, float petPx, Crosser crosser)
    {
        var bob = crosser.Kind == CrosserKind.Fish ? MathF.Sin(crosser.Age * 6f) * petPx * 0.08f : 0f;
        return new Vector2(stage.Origin.X + (crosser.X01 * stage.Size.X), FloorY(stage) - (petPx * 0.78f) + bob);
    }

    private static float RollerSize(float petPx, Roller roller) => roller.Kind switch
    {
        RollerKind.Snowball => petPx * (0.4f + (0.4f * Math.Clamp(roller.Age / 3f, 0f, 1f))),
        RollerKind.Boulder => petPx * 0.7f,
        RollerKind.Wave => petPx * 0.45f,
        RollerKind.GroundSpark => petPx * 0.4f,
        RollerKind.LavaBubble => petPx * 0.7f,
        _ => petPx * 0.55f,
    };

    private Vector2 RollerScreen(GameStage stage, float petPx, Roller roller) =>
        new(stage.Origin.X + (roller.X01 * stage.Size.X), FloorY(stage));

    private static Vector2 FxBottom(GameStage stage) =>
        new(stage.Origin.X + (stage.Size.X * 0.5f), stage.Origin.Y + stage.Size.Y);
}
