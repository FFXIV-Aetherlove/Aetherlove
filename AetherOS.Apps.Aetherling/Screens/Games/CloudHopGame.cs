using System;
using System.Collections.Generic;
using System.Numerics;
using System.Globalization;
using AetherLove.Shared.Arcade;
using AetherOS.PetKit.Rendering;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.Aetherling.Screens.Games;

/// <summary>Cloud Hop: the companion bounces from cloud to cloud, ever upward, steered by the keys.
/// Every bounce gains exactly one row (the arc cannot reach two, which is what keeps the score bound
/// honest), the sky climbs from night through dawn and day into the aether, and a missed cloud ends the
/// run with a gentle drift down rather than a fall. Every hazard is placed so it can be read and beaten:
/// a grump never sweeps over the cloud the player has to reach, and a crow announces itself first.</summary>
internal sealed class CloudHopGame : IPetGame
{
    private const float ViewHeightU = 340f;
    private const float PetU = 54f;
    private const float KeySteerSpeed = 1.2f;
    private const float StartHalf01 = 0.2f;
    private const float HazardPad = 0.04f;
    private const float MinGrumpAmp = 0.10f;
    private const float CrowSpeed = 0.45f;
    private const float CrowWarnSeconds = 2f;
    private const float CrowArmRows = 2.5f;
    private const float CrowTrackRows = 0.6f;
    private const float CrowHitScale = 0.75f;
    private const int FirstCrowRow = 20;
    private const int FirstBrambleRow = 15;
    private const int StairRowsBefore = 4;
    private const int StairStepsAfter = 8;
    private const int Lives = 3;
    private const float InvulnerableSeconds = 3f;
    private const float SlowMoSeconds = 1.4f;
    private const float SlowMoScale = 0.4f;
    private const float LaneInner = 0.15f;
    private const float LaneOuter = 0.40f;
    private const float LaneStep = 0.12f;

    /// <summary>Clouds sit on half rows: a full bounce clears two steps, so from any cloud the next step
    /// on the other side and the one after on the same side are both in reach. Score rows stay whole.</summary>
    private const float StepU = GameScoring.CloudHopRowSpacing * 0.5f;
    private const float DizzySeconds = 1.2f;
    private const float LapCelebrationSeconds = 3f;

    private enum CloudKind
    {
        Puffy,
        Drifty,
        Wisp,
        Super,
        Bramble,
    }

    private struct CloudPad
    {
        public float X01;
        public float BaseX01;
        public float YU;
        public float Half01;
        public CloudKind Kind;
        public float Fade;
        public float DriftPhase;
        public float DriftSpeed;
        public int Row;
        public bool Respawn;
    }

    /// <summary>A grumpy little storm puff sweeping back and forth in the gap between two rows. Its
    /// band is chosen on the free side of both rows' safe clouds, so it is a wall to steer around and
    /// never a guard over the target, and it starts at the far end of that band so it always arrives
    /// rather than appears.</summary>
    private struct Grump
    {
        public float YU;
        public float Centre;
        public float Phase;
        public float Speed;
        public float Amp;
    }

    /// <summary>A crow crossing one row gap in a straight line. It waits at the edge behind a warning
    /// chevron before it enters, and only a crow that has entered can end the run.</summary>
    private struct Crow
    {
        public float YU;
        public float X01;
        public float Dir;
        public float WarnLeft;
        public bool Armed;
    }

    /// <summary>Scenery riding the mid layer: a floating island or a sky lantern, in mid-layer space.</summary>
    private struct Prop
    {
        public string Name;
        public float X01;
        public float YMid;
        public bool Lantern;
    }

    /// <summary>Where a grump is right now. One place, because the collision check and the draw disagreeing
    /// about this is an enemy that kills from somewhere it is not.</summary>
    private static float GrumpX(Grump grump, float elapsed) =>
        grump.Centre + (MathF.Sin((elapsed * grump.Speed) + grump.Phase) * grump.Amp);

    private readonly List<CloudPad> _clouds = [];
    private readonly List<Grump> _grumps = [];
    private readonly List<Crow> _crows = [];
    private readonly List<Prop> _props = [];
    private readonly ParticleFx _fx = new();

    private Random _rng = new();
    private float _petX;
    private float _petY;
    private float _vy;
    private float _cameraY;
    private float _squash;
    private float _elapsed;
    private float _endT;
    private bool _ending;
    private bool _bonked;
    private bool _facingLeft;
    private int _highestRow;
    private int _perfects;
    private int _topStep;
    private int _bonus;
    private bool _superFlight;
    private int _superLaunchRow;
    private readonly CloudPad[] _lastOnSide = new CloudPad[2];
    private CloudPad _lastPad;
    private int _nextHazardRow;
    private bool _nextHazardCrow;
    private int _stairUntilStep;
    private bool _grumpPending;
    private float _nextPropY;
    private float _petHalf01 = 0.06f;
    private int _lives;
    private Vector4 _padTint = Vector4.One;
    private bool _respawning;
    private bool _sawCountdown;
    private float _respawnT;
    private float _invuln;
    private float _slowMo;
    private int _lastLandedStep;
    private int _lapSeen;
    private float _lapCelebration;

    public ArcadeGame Id => ArcadeGame.CloudHop;

    public bool Over { get; private set; }

    public bool RespawnPending => _respawning;

    public int Score => (GameScoring.CloudHopRowPoints * _highestRow)
        + (GameScoring.CloudHopPerfectBonus * _perfects) + _bonus;

    public int Metric1 => _highestRow;

    public int Metric2 => _perfects;

    public void Reset(Random rng)
    {
        _rng = rng;
        _clouds.Clear();
        _grumps.Clear();
        _crows.Clear();
        _props.Clear();
        _fx.Clear();
        _nextHazardRow = 10 + _rng.Next(5);
        _nextHazardCrow = false;
        _stairUntilStep = -1;
        _grumpPending = false;
        _petX = 0.5f;
        _petY = 0f;
        _vy = GameScoring.CloudHopBounceVy;
        _cameraY = -ViewHeightU * 0.28f;
        _squash = 0f;
        _elapsed = 0f;
        _endT = 0f;
        _ending = false;
        _bonked = false;
        Over = false;
        _facingLeft = false;
        _highestRow = 0;
        _perfects = 0;
        _topStep = 0;
        _bonus = 0;
        _superFlight = false;
        _superLaunchRow = 0;
        _lastOnSide[0] = new CloudPad { X01 = 0.5f, Half01 = StartHalf01, Kind = CloudKind.Puffy };
        _lastOnSide[1] = _lastOnSide[0];
        _lastPad = _lastOnSide[0];
        _nextPropY = ViewHeightU * 0.6f;
        _lives = Lives;
        _respawning = false;
        _sawCountdown = false;
        _respawnT = 0f;
        _invuln = 0f;
        _slowMo = 0f;
        _lastLandedStep = -1;
        _lapSeen = 0;
        _lapCelebration = 0f;

        // The launch pad: a generous cloud right underfoot, so the first second teaches the rules for free.
        _clouds.Add(new CloudPad { X01 = 0.5f, BaseX01 = 0.5f, YU = 0f, Half01 = StartHalf01, Kind = CloudKind.Puffy, Fade = 1f, Row = 0 });
    }

    public void UpdateAndDraw(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float dt)
    {
        var pxPerU = stage.Size.Y / ViewHeightU;
        var petPx = PetU * pxPerU;
        _petHalf01 = petPx * 0.5f / stage.Size.X;

        if (_respawning)
        {
            _respawnT += dt;
            Steer(ctx, stage, _petHalf01, dt);
            if (stage.Countdown)
            {
                _sawCountdown = true;
            }
            else if (_sawCountdown)
            {
                Resume(stage);
            }
        }
        else if (!_ending)
        {
            // The first bounce after a lost life runs in slow motion, easing back to full speed, while
            // the steering stays at full speed: time to read the sky before it is dangerous again.
            var scale = 1f;
            if (_slowMo > 0f)
            {
                _slowMo = MathF.Max(0f, _slowMo - dt);
                scale = SlowMoScale + ((1f - SlowMoScale) * Look.EaseInOut(1f - (_slowMo / SlowMoSeconds)));
            }
            Steer(ctx, stage, _petHalf01, dt);
            Simulate(stage, _petHalf01, dt * scale);
        }
        else
        {
            _endT += dt;
            _petY -= 12f * dt;
            if (_endT >= 1.1f)
            {
                Over = true;
            }
        }

        DrawSky(ctx, dl, stage, pxPerU);
        DrawClouds(ctx, dl, stage, pxPerU);
        DrawGrumps(ctx, dl, stage, pxPerU);
        DrawCrows(ctx, dl, stage, pxPerU);
        DrawPet(ctx, dl, stage, pxPerU, petPx);
        DrawFx(dl, stage, dt);
        var lap = CloudHopPieces.Lap(_highestRow);
        var aside = lap > 0
            ? $"{_highestRow}  {string.Format(CultureInfo.InvariantCulture, ctx.Localize("os.aetherling_cloudhop_lap"), lap + 1)}"
            : $"{_highestRow}";
        GameScene.Hud(dl, stage, Score.ToString("N0"), aside, Look.Crystal);
        GameScene.Hearts(dl, stage, _lives, Lives);
        if (!_ending)
        {
            GameScene.KeyGuide(dl, stage, _elapsed);
        }
        DrawLapCelebration(ctx, dl, stage, dt);
    }

    /// <summary>The lap banner: a big glowing "Lap n" through the middle of the sky for a few seconds
    /// after a lap is completed, with the confetti the simulation threw.</summary>
    private void DrawLapCelebration(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float dt)
    {
        if (_lapCelebration <= 0f)
        {
            return;
        }
        _lapCelebration = MathF.Max(0f, _lapCelebration - dt);
        var left = _lapCelebration / LapCelebrationSeconds;
        var alpha = MathF.Min(1f, left * 4f);
        var pulse = stage.ReduceMotion ? 0f : 0.15f * MathF.Sin((1f - left) * 14f);
        var text = string.Format(CultureInfo.InvariantCulture, ctx.Localize("os.aetherling_cloudhop_lap"), _lapSeen + 1);
        var centreX = stage.Origin.X + (stage.Size.X * 0.5f);
        var y = stage.Origin.Y + (stage.Size.Y * 0.34f);
        Look.GlowText(dl, text, centreX, y, Look.U32(Look.CrystalPale, alpha), 2.6f + pulse, Look.Spark, 0.8f * alpha);
    }

    private void Steer(OsAppContext ctx, GameStage stage, float petHalf01, float dt)
    {
        if (!stage.InputActive)
        {
            return;
        }

        // Keyboard only: the cursor dies at the phone's edge, which made mouse steering a trap.
        var keys = ctx.Capabilities.Keyboard;
        var left = keys.IsDown(AppKey.A) || keys.IsDown(AppKey.Left);
        var right = keys.IsDown(AppKey.D) || keys.IsDown(AppKey.Right);
        if (left == right)
        {
            return;
        }
        var step = (right ? 1f : -1f) * KeySteerSpeed * dt;
        _facingLeft = step < 0f;
        _petX = Math.Clamp(_petX + step, petHalf01, 1f - petHalf01);
        if (!_respawning)
        {
            return;
        }
        // The rescue cloud goes where the companion goes, so the countdown is time to pick a launch spot.
        for (var i = 0; i < _clouds.Count; i++)
        {
            if (_clouds[i].Respawn)
            {
                var cloud = _clouds[i];
                cloud.X01 = _petX;
                cloud.BaseX01 = _petX;
                _clouds[i] = cloud;
            }
        }
    }

    /// <summary>A life lost: the companion is set on a rescue cloud at the middle of the view and the
    /// screen runs its 3-2-1 again. Every hazard in the sky is cleared, and the clouds sharing the rescue
    /// row go with them, so nothing can touch the companion where it reappears.</summary>
    private void LoseLife(GameStage stage)
    {
        _lives--;
        stage.Sound(GameSound.Bonk);
        if (_lives <= 0)
        {
            BeginEnding(stage);
            return;
        }
        _respawning = true;
        _sawCountdown = false;
        _respawnT = 0f;
        _superFlight = false;
        _squash = 0f;
        _vy = 0f;
        // Below the middle of the view, under the countdown panel, so the player can see where they stand.
        var step = (int)MathF.Round((_cameraY + (ViewHeightU * 0.4f)) / StepU);
        _petX = 0.5f;
        _petY = step * StepU;
        _clouds.RemoveAll(c => c.Row == step);
        _clouds.Add(new CloudPad
        {
            X01 = _petX,
            BaseX01 = _petX,
            YU = _petY,
            Half01 = StartHalf01,
            Kind = CloudKind.Puffy,
            Fade = 1f,
            Row = step,
            Respawn = true,
        });
        _grumps.Clear();
        _crows.Clear();
        _grumpPending = false;
        _nextHazardRow = Math.Max(_nextHazardRow, ScoreRow(_topStep) + 4);
    }

    private void Resume(GameStage stage)
    {
        _respawning = false;
        _bonked = false;
        _invuln = InvulnerableSeconds;
        _slowMo = SlowMoSeconds;
        _vy = GameScoring.CloudHopBounceVy;
        _squash = 0.1f;
        stage.Sound(GameSound.Jump);
    }

    private void Simulate(GameStage stage, float petHalf01, float dt)
    {
        _elapsed += dt;
        _squash = MathF.Max(0f, _squash - dt);
        _invuln = MathF.Max(0f, _invuln - dt);

        var prevY = _petY;
        _vy -= GameScoring.CloudHopGravity * dt;
        _petY += _vy * dt;

        for (var i = _clouds.Count - 1; i >= 0; i--)
        {
            var cloud = _clouds[i];
            var reach = Reach(cloud);
            if (reach > 0f)
            {
                cloud.X01 = Math.Clamp(
                    cloud.BaseX01 + (MathF.Sin((_elapsed * Speed(cloud)) + cloud.DriftPhase) * reach),
                    cloud.Half01 * 0.5f, 1f - (cloud.Half01 * 0.5f));
                _clouds[i] = cloud;
            }
            if (cloud.Fade < 1f)
            {
                cloud.Fade = MathF.Max(0f, cloud.Fade - (dt * 1.6f));
                _clouds[i] = cloud;
                if (cloud.Fade <= 0f)
                {
                    _clouds.RemoveAt(i);
                }
                continue;
            }

            if (_vy < 0f && prevY >= cloud.YU && _petY <= cloud.YU
                && MathF.Abs(_petX - cloud.X01) < cloud.Half01 + (petHalf01 * 0.5f))
            {
                if (cloud.Kind == CloudKind.Bramble)
                {
                    Bonk(stage);
                    return;
                }
                Land(stage, i, cloud);
                break;
            }
        }

        var petCentreY = _petY + (PetU * 0.5f);
        var shielded = _invuln > 0f;
        foreach (var grump in _grumps)
        {
            var gx = GrumpX(grump, _elapsed);
            if (!shielded && MathF.Abs(_petX - gx) < petHalf01 + HazardPad
                && MathF.Abs(petCentreY - grump.YU) < PetU * 0.5f)
            {
                Bonk(stage);
                return;
            }
        }
        _grumps.RemoveAll(g => g.YU < _cameraY - GameScoring.CloudHopRowSpacing);

        for (var i = _crows.Count - 1; i >= 0; i--)
        {
            var crow = _crows[i];
            if (!crow.Armed)
            {
                // A crow waits, unseen, until the companion is within reach of its gap; only then does
                // the warning start, so the warning is always for the player who is about to cross.
                if (crow.YU - _petY > GameScoring.CloudHopRowSpacing * CrowArmRows)
                {
                    continue;
                }
                crow.Armed = true;
                crow.WarnLeft = CrowWarnSeconds;
            }
            if (crow.WarnLeft > 0f)
            {
                // The warning tracks the companion a little above its head while it counts down, and
                // the crow flies at whatever height the warning ended on: never stale, never a surprise.
                var target = _petY + (PetU * 0.5f) + (GameScoring.CloudHopRowSpacing * CrowTrackRows);
                crow.YU += (target - crow.YU) * MathF.Min(1f, dt * 5f);
                crow.WarnLeft -= dt;
                _crows[i] = crow;
                continue;
            }
            crow.X01 += crow.Dir * CrowSpeed * dt;
            _crows[i] = crow;
            if (crow.X01 < -0.2f || crow.X01 > 1.2f || crow.YU < _cameraY - GameScoring.CloudHopRowSpacing)
            {
                _crows.RemoveAt(i);
                continue;
            }
            if (!shielded && MathF.Abs(_petX - crow.X01) < (petHalf01 + HazardPad) * CrowHitScale
                && MathF.Abs(petCentreY - crow.YU) < PetU * 0.5f * CrowHitScale)
            {
                Bonk(stage);
                return;
            }
        }

        var row = (int)MathF.Floor(_petY / GameScoring.CloudHopRowSpacing);
        if (row > _highestRow)
        {
            _highestRow = row;
            var lap = CloudHopPieces.Lap(_highestRow);
            if (lap > _lapSeen)
            {
                _lapSeen = lap;
                _lapCelebration = LapCelebrationSeconds;
                stage.Sound(GameSound.Jump);
                if (!stage.ReduceMotion)
                {
                    var top = GameScene.FxPoint(
                        new Vector2(stage.Origin.X + (stage.Size.X * 0.5f), stage.Origin.Y + (stage.Size.Y * 0.12f)),
                        FxBottom(stage), stage.Size.Y);
                    _fx.Cascade(ParticleKind.Flake, top, 14, Look.Spark, 120f, 70f);
                    _fx.Cascade(ParticleKind.Flake, top, 14, Look.Crystal, 120f, 60f);
                    _fx.Cascade(ParticleKind.Flake, top, 14, CloudHopPieces.Warn, 120f, 80f);
                    _fx.BurstRadial(ParticleKind.Sparkle, top, 18, Look.Spark, 20f, 140f);
                }
            }
        }

        // The companion rides low in the frame so most of the view is the sky still to come; what is
        // below is already history.
        var cameraTarget = _petY - (ViewHeightU * 0.3f);
        if (cameraTarget > _cameraY)
        {
            // A super launch outruns the easing, so the chase quickens with the climb and a hard clamp
            // keeps the companion from ever leaving the top of the view.
            var chase = _vy > 500f ? 11f : 6f;
            _cameraY += (cameraTarget - _cameraY) * MathF.Min(1f, dt * chase);
        }
        _cameraY = MathF.Max(_cameraY, _petY - (ViewHeightU * 0.9f));

        if (_superFlight && _vy > 100f && !stage.ReduceMotion && _rng.NextDouble() < 0.45)
        {
            var trail = GameScene.FxPoint(PetScreenPos(stage), FxBottom(stage), stage.Size.Y);
            _fx.Emit(ParticleKind.Sparkle, trail + new Vector2(0f, 6f), Look.Spark with { W = 0.85f }, 14f);
        }

        GenerateRows();
        GenerateProps();
        _clouds.RemoveAll(c => c.YU < _cameraY - GameScoring.CloudHopRowSpacing);

        if (_petY < _cameraY - (PetU * 0.8f))
        {
            LoseLife(stage);
            if (!stage.ReduceMotion)
            {
                var fxBottom = FxBottom(stage);
                _fx.Cascade(ParticleKind.Flake, GameScene.FxPoint(
                    new Vector2(stage.Origin.X + (stage.Size.X * 0.5f), stage.Origin.Y + (stage.Size.Y * 0.3f)),
                    fxBottom, stage.Size.Y), 14, Look.CrystalPale, 90f, 46f);
            }
        }
    }

    /// <summary>How far a cloud swings from where it was placed. A drifty always swings; from the second
    /// lap every cloud does, the rescue cloud excepted, and each lap adds to the swing.</summary>
    private static float Reach(CloudPad cloud)
    {
        if (cloud.Respawn)
        {
            return 0f;
        }
        var row = ScoreRow(cloud.Row);
        var ramp = CloudHopPieces.Ramp(row);
        if (cloud.Kind == CloudKind.Drifty)
        {
            return MathF.Min(0.12f + (LateDifficulty(row) * 0.08f) + (ramp * 0.03f), (cloud.Half01 * 1.1f) + (ramp * 0.05f));
        }
        return MathF.Min(ramp * 0.08f, 0.2f);
    }

    /// <summary>A cloud's swing rate, a third faster with every lap of the ramp.</summary>
    private static float Speed(CloudPad cloud) =>
        cloud.DriftSpeed * (1f + (0.3f * CloudHopPieces.Ramp(ScoreRow(cloud.Row))));

    private static int ScoreRow(int step) => step / 2;

    /// <summary>The scale of the late-game meanness, arriving after the plain difficulty has finished
    /// climbing so the sky never stops getting busier.</summary>
    private static float LateDifficulty(int row) => Math.Clamp((row - 80) / 150f, 0f, 1f);

    /// <summary>Brushed a bramble, a grump or a crow: a dazed little bounce into the farewell drift.</summary>
    private void Bonk(GameStage stage)
    {
        LoseLife(stage);
        _bonked = true;
        if (!stage.ReduceMotion)
        {
            var at = GameScene.FxPoint(PetScreenPos(stage), FxBottom(stage), stage.Size.Y);
            _fx.Burst(ParticleKind.Mote, at, 8, new Vector4(0.55f, 0.55f, 0.62f, 0.8f), 40f);
            _fx.BurstRadial(ParticleKind.Sparkle, at + new Vector2(0f, -30f), 6, Look.Spark, 12f, 60f);
        }
    }

    private void BeginEnding(GameStage stage)
    {
        _ending = true;
        _superFlight = false;
        // The farewell has to happen where the player can see it: the little rescue cloud carries the
        // companion back into the view and drifts there, rather than sinking below the camera.
        _petY = _cameraY + (ViewHeightU * 0.3f);
    }

    private void Land(GameStage stage, int index, CloudPad cloud)
    {
        // A landing settles the super flight it ends: the bonus pays per row the launch actually gained,
        // never flat, which is what keeps the server's per-row score bound true whatever caught it.
        if (_superFlight)
        {
            _superFlight = false;
            _bonus += GameScoring.CloudHopSuperBonusPerRow * Math.Max(0, ScoreRow(cloud.Row) - _superLaunchRow);
        }

        var super = cloud.Kind == CloudKind.Super;
        _vy = GameScoring.CloudHopBounceVy * (super ? GameScoring.CloudHopSuperBounceFactor : 1f);
        stage.Sound(GameSound.Jump);
        _petY = cloud.YU;
        _squash = super ? 0.16f : 0.1f;
        if (super)
        {
            _superFlight = true;
            _superLaunchRow = ScoreRow(cloud.Row);
        }

        // A perfect pays only on a cloud higher than any landed before: bouncing in place earns nothing.
        var perfect = cloud.Row > _lastLandedStep && MathF.Abs(_petX - cloud.X01) < cloud.Half01 * 0.36f;
        _lastLandedStep = Math.Max(_lastLandedStep, cloud.Row);
        if (perfect)
        {
            _perfects++;
        }
        if (cloud.Kind == CloudKind.Wisp)
        {
            cloud.Fade = 0.999f;
            _clouds[index] = cloud;
        }

        if (stage.ReduceMotion)
        {
            return;
        }
        var fxBottom = FxBottom(stage);
        var at = GameScene.FxPoint(CloudScreen(stage, stage.Size.Y / ViewHeightU, cloud), fxBottom, stage.Size.Y);
        if (super)
        {
            _fx.BurstRadial(ParticleKind.Sparkle, at, 14, Look.Spark, 16f, 110f);
            _fx.Emit(ParticleKind.Ring, at, Look.Spark with { W = 0.9f }, 60f);
        }
        else
        {
            _fx.Emit(ParticleKind.Ring, at, Look.CrystalPale with { W = 0.8f }, 40f);
        }
        if (perfect)
        {
            _fx.BurstRadial(ParticleKind.Sparkle, at, 8, Look.Spark, 10f, 60f);
        }
    }

    private void GenerateRows()
    {
        var neededTopY = _cameraY + ViewHeightU + GameScoring.CloudHopRowSpacing;
        while ((_topStep + 1) * StepU < neededTopY)
        {
            _topStep++;
            var row = ScoreRow(_topStep);
            var difficulty = Math.Clamp(row / 70f, 0f, 1f);
            var late = LateDifficulty(row);
            var yu = _topStep * StepU;

            // Whole rows with one wandering cloud are the ordinary climb. Around a hazard the sky turns
            // into a staircase of half rows alternating sides, so the player always has two paths to
            // choose between where it matters: from two rows before the hazard to a step after it.
            // A crow gets the staircase, two paths to dodge by; a grump keeps the plain rows, where the
            // single wandering cloud leaves the sky it needs for a band clear of the way up.
            var stair = (_nextHazardCrow && row >= _nextHazardRow - StairRowsBefore) || _topStep <= _stairUntilStep;
            if (!stair && _topStep % 2 == 1)
            {
                continue;
            }
            var half = (0.17f - (difficulty * 0.08f)) * (0.9f + ((float)_rng.NextDouble() * 0.2f));
            float x;
            var side = _topStep % 2;
            if (stair)
            {
                var prev = _lastOnSide[side].X01;
                var prevInner = _topStep <= 2 ? 0.28f : (side == 0 ? prev : 1f - prev);
                var inner = Math.Clamp(prevInner + ((((float)_rng.NextDouble() * 2f) - 1f) * LaneStep), LaneInner, LaneOuter);
                x = side == 0 ? inner : 1f - inner;
            }
            else
            {
                var last = _lastPad.X01;
                x = Math.Clamp(last + ((((float)_rng.NextDouble() * 2f) - 1f) * 0.45f), half + 0.02f, 1f - half - 0.02f);
                side = x < 0.5f ? 0 : 1;
            }

            var kind = CloudKind.Puffy;
            if (row >= 6 && _rng.NextDouble() < 0.08)
            {
                kind = CloudKind.Super;
                half = MathF.Max(half, 0.1f);
            }
            else if (row >= 25 && _lastPad.Kind != CloudKind.Wisp
                && _rng.NextDouble() < 0.12 + (difficulty * 0.14) + (late * 0.08))
            {
                // Never two wisps in a row, so there is always a cloud to come back to.
                kind = CloudKind.Wisp;
            }
            else if (row >= 8 && _rng.NextDouble() < 0.18 + (difficulty * 0.18) + (late * 0.1))
            {
                kind = CloudKind.Drifty;
            }
            var pad = new CloudPad
            {
                X01 = x,
                BaseX01 = x,
                YU = yu,
                Half01 = half,
                Kind = kind,
                Fade = 1f,
                DriftPhase = (float)_rng.NextDouble() * MathF.Tau,
                DriftSpeed = 0.9f + (late * 1.3f) + ((float)_rng.NextDouble() * 0.3f),
                Row = _topStep,
            };
            _clouds.Add(pad);

            // From row 40 a bramble sits on the empty side of a staircase step now and then: a trap
            // beside the path, never across it.
            if (stair && row >= FirstBrambleRow
                && _rng.NextDouble() < 0.15 + (late * 0.25) + (CloudHopPieces.Ramp(row) * 0.1))
            {
                var bx = 1f - x;
                _clouds.Add(new CloudPad
                {
                    X01 = bx,
                    BaseX01 = bx,
                    YU = yu,
                    Half01 = half * 0.85f,
                    Kind = CloudKind.Bramble,
                    Fade = 1f,
                    Row = _topStep,
                });
            }

            // A grump due on the step below is placed only now, when the steps it sits between are known,
            // so its band can be kept clear of every safe cloud a bounce through it can be aiming at.
            if (_grumpPending)
            {
                _grumpPending = false;
                TryPlaceGrump(_topStep - 1, [_lastPad, pad], late);
            }
            if (row >= _nextHazardRow && _topStep % 2 == 0)
            {
                if (_nextHazardCrow)
                {
                    var dir = _rng.NextDouble() < 0.5 ? 1f : -1f;
                    _crows.Add(new Crow
                    {
                        YU = yu + (StepU * 0.5f),
                        X01 = dir > 0f ? -0.12f : 1.12f,
                        Dir = dir,
                        WarnLeft = CrowWarnSeconds,
                    });
                }
                else
                {
                    _grumpPending = true;
                }
                if (_nextHazardCrow)
                {
                    _stairUntilStep = _topStep + StairStepsAfter;
                }
                // Every lap round the sky packs the hazards tighter, down to a floor of four rows apart.
                var ramp = CloudHopPieces.Ramp(row);
                _nextHazardRow = row + Math.Max(3, 5 + _rng.Next(4) - (int)(late * 2f) - (int)(ramp * 2f));
                _nextHazardCrow = _nextHazardRow >= FirstCrowRow && _rng.NextDouble() < 0.5;
            }
            _lastOnSide[side] = pad;
            _lastPad = pad;
        }
    }

    /// <summary>Places a grump in the gap above <paramref name="step"/> on the widest stretch of sky that
    /// none of the safe clouds around it reaches, widened by the pet. No stretch wide enough means no
    /// grump.</summary>
    private bool TryPlaceGrump(int step, ReadOnlySpan<CloudPad> safe, float late)
    {
        var pad = _petHalf01 + HazardPad;
        Span<(float Lo, float Hi)> blocked = stackalloc (float, float)[safe.Length];
        for (var i = 0; i < safe.Length; i++)
        {
            blocked[i] = Forbidden(safe[i], pad);
        }
        blocked.Sort((a, b) => a.Lo.CompareTo(b.Lo));

        const float edge = 0.04f;
        var cursor = edge;
        var bestLo = 0f;
        var bestHi = 0f;
        foreach (var (lo, hi) in blocked)
        {
            if (lo - cursor > bestHi - bestLo)
            {
                (bestLo, bestHi) = (cursor, lo);
            }
            cursor = MathF.Max(cursor, hi);
        }
        if ((1f - edge) - cursor > bestHi - bestLo)
        {
            (bestLo, bestHi) = (cursor, 1f - edge);
        }
        var amp = MathF.Min(0.24f + (late * 0.16f), (bestHi - bestLo) * 0.5f);
        if (amp < MinGrumpAmp)
        {
            return false;
        }
        var centre = (bestLo + bestHi) * 0.5f;
        var speed = 0.5f + (late * 0.6f) + ((float)_rng.NextDouble() * 0.3f);

        // The phase is solved against the CURRENT clock: the sweep reads sin(elapsed * speed + phase),
        // and elapsed is minutes into a run by now, so a fixed phase would drop the grump at an arbitrary
        // point of its arc. Sent off from the end nearer the stage edge, which buys the longest approach.
        var quarter = centre <= 0.5f ? MathF.PI * 0.5f : MathF.PI * 1.5f;
        _grumps.Add(new Grump
        {
            YU = (step * StepU) + (StepU * 0.5f),
            Centre = centre,
            Phase = quarter - (_elapsed * speed),
            Speed = speed,
            Amp = amp,
        });
        return true;
    }

    private static (float Lo, float Hi) Forbidden(CloudPad cloud, float pad)
    {
        var reach = Reach(cloud);
        var half = cloud.Half01 + reach + pad;
        return (cloud.X01 - half, cloud.X01 + half);
    }

    private void GenerateProps()
    {
        var midCamera = _cameraY * CloudHopPieces.MidFactor;
        while (midCamera + (ViewHeightU * 1.2f) > _nextPropY)
        {
            var palette = CloudHopPieces.PaletteIndex(ScoreRow(_topStep));
            var lantern = palette < 2;
            var side = _rng.NextDouble() < 0.5;
            if (palette == 3)
            {
                // Nothing rides the aether: an island drifting through it, or across the wrap into the
                // night, reads as a mistake.
                _nextPropY += (10 + _rng.Next(7)) * GameScoring.CloudHopRowSpacing * CloudHopPieces.MidFactor;
                continue;
            }
            _props.Add(new Prop
            {
                Name = lantern ? "lantern" : $"island_{_rng.Next(2)}",
                X01 = side ? 0.06f + ((float)_rng.NextDouble() * 0.22f) : 0.72f + ((float)_rng.NextDouble() * 0.22f),
                YMid = _nextPropY,
                Lantern = lantern,
            });
            _nextPropY += (10 + _rng.Next(7)) * GameScoring.CloudHopRowSpacing * CloudHopPieces.MidFactor;
        }
        _props.RemoveAll(p => p.YMid < midCamera - (ViewHeightU * 0.5f));
    }

    private float AltitudeRow => (_cameraY + (ViewHeightU * 0.3f)) / GameScoring.CloudHopRowSpacing;

    private void DrawSky(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float pxPerU)
    {
        var altitude = AltitudeRow;
        var (index, next, blend) = CloudHopPieces.PaletteBlend(altitude);
        _padTint = Vector4.Lerp(CloudHopPieces.PadTint[index], CloudHopPieces.PadTint[next], blend);
        var reduce = stage.ReduceMotion;
        var scroll = -_cameraY * pxPerU;

        DrawPaletteBed(ctx, dl, stage, index, 1f, reduce, scroll);
        if (blend > 0f)
        {
            DrawPaletteBed(ctx, dl, stage, next, blend, reduce, scroll);
        }
        if (!reduce)
        {
            DrawProps(ctx, dl, stage, pxPerU);
            DrawLayer(ctx, dl, stage, index, "near", CloudHopPieces.NearFactor, 1f, scroll);
            if (blend > 0f)
            {
                DrawLayer(ctx, dl, stage, next, "near", CloudHopPieces.NearFactor, blend, scroll);
            }
        }
        DrawBridges(ctx, dl, stage, pxPerU);

        var dawn = Math.Clamp(CloudHopPieces.LapRow(altitude) / 80f, 0f, 1f);
        Look.Motes(dl, stage.Origin, stage.Size, 26, Look.CrystalPale, 0.5f * (1f - (dawn * 0.7f)),
            ImGui.GetTime(), reduce);
    }

    /// <summary>One palette's far and mid layers; the far layer's stand-in is the palette's gradient.</summary>
    private static void DrawPaletteBed(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, int index, float alpha,
        bool reduce, float scroll)
    {
        if (!DrawLayer(ctx, dl, stage, index, "far", reduce ? 0f : CloudHopPieces.FarFactor, alpha, scroll))
        {
            var top = CloudHopPieces.PaletteTop[index] with { W = alpha };
            var bottom = CloudHopPieces.PaletteBottom[index] with { W = alpha };
            var t = Look.U32(top);
            var b = Look.U32(bottom);
            dl.AddRectFilledMultiColor(stage.Origin, stage.Origin + stage.Size, t, t, b, b);
            Look.Halo(dl, new Vector2(stage.Origin.X + (stage.Size.X * 0.5f), stage.Origin.Y + (stage.Size.Y * 0.2f)),
                stage.Size.X * 0.8f, Look.Crystal, 0.06f * alpha, 6);
        }
        DrawLayer(ctx, dl, stage, index, "mid", reduce ? 0f : CloudHopPieces.MidFactor, alpha, scroll);
    }

    private static bool DrawLayer(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, int index, string layer,
        float factor, float alpha, float scroll)
    {
        var path = CloudHopPieces.Path(stage.AssetRoot, $"bg_{CloudHopPieces.Palettes[index]}_{layer}");
        return GameArt.Layer(ctx, dl, path, stage.Origin.X, stage.Size.X, stage.Origin.Y, stage.Size.Y,
            scroll * factor, alpha);
    }

    private void DrawProps(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float pxPerU)
    {
        var midCamera = _cameraY * CloudHopPieces.MidFactor;
        var petPx = PetU * pxPerU;
        foreach (var prop in _props)
        {
            var at = new Vector2(
                stage.Origin.X + (prop.X01 * stage.Size.X),
                stage.Origin.Y + stage.Size.Y - ((prop.YMid - midCamera) * pxPerU));
            if (at.Y < stage.Origin.Y - Px(120f) || at.Y > stage.Origin.Y + stage.Size.Y + Px(120f))
            {
                continue;
            }
            var name = prop.Name;
            var height = petPx * 1.6f;
            if (prop.Lantern)
            {
                var frame = (int)(ImGui.GetTime() * 3.0) % 2;
                name = $"lantern_{frame}";
                height = petPx * 0.7f;
            }
            GameArt.Sprite(ctx, dl, CloudHopPieces.Path(stage.AssetRoot, name), at, height, alpha: 0.9f);
        }
    }

    private void DrawBridges(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float pxPerU)
    {
        var tileH = stage.Size.X * 2f;
        var lap = CloudHopPieces.Lap(Math.Max(0, (int)AltitudeRow));
        for (var l = Math.Max(0, lap - 1); l <= lap + 1; l++)
        {
            // The wrap from aether back to night has no strip of its own: the cross-fade carries it.
            for (var i = 1; i < CloudHopPieces.Palettes.Length; i++)
            {
                var yu = ((l * CloudHopPieces.LapRows) + CloudHopPieces.PaletteStartRow[i]) * GameScoring.CloudHopRowSpacing;
                var centreY = stage.Origin.Y + stage.Size.Y - ((yu - _cameraY) * pxPerU);
                if (centreY < stage.Origin.Y - tileH || centreY > stage.Origin.Y + stage.Size.Y + tileH)
                {
                    continue;
                }
                var name = $"bridge_{CloudHopPieces.Palettes[i - 1]}_{CloudHopPieces.Palettes[i]}";
                GameArt.Strip(ctx, dl, CloudHopPieces.Path(stage.AssetRoot, name), stage.Origin.X, stage.Size.X, centreY, 1f);
            }
        }
    }

    private void DrawClouds(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float pxPerU)
    {
        foreach (var cloud in _clouds)
        {
            var at = CloudScreen(stage, pxPerU, cloud);
            if (at.Y < stage.Origin.Y - Px(40f) || at.Y > stage.Origin.Y + stage.Size.Y + Px(40f))
            {
                continue;
            }
            var half = cloud.Half01 * stage.Size.X;
            if (cloud.Kind == CloudKind.Super)
            {
                var pulse = stage.ReduceMotion ? 0.5f : Look.Breathe(ImGui.GetTime(), 1.6f, cloud.DriftPhase);
                Look.Halo(dl, at, half * 1.9f, Look.Spark, (0.14f + (0.12f * pulse)) * cloud.Fade, 4);
            }
            if (DrawCloudArt(ctx, dl, stage, cloud, at, half))
            {
                continue;
            }
            switch (cloud.Kind)
            {
                case CloudKind.Super:
                    GameScene.Cloud(dl, at, half, CloudHopPieces.Gold, 0.6f * cloud.Fade);
                    break;
                case CloudKind.Bramble:
                    DrawBramble(dl, at, half, cloud.Fade);
                    break;
                case CloudKind.Wisp:
                    GameScene.Cloud(dl, at, half, Look.CrystalPale, 0.3f * cloud.Fade);
                    break;
                default:
                    GameScene.Cloud(dl, at, half, Look.CrystalPale, 0.5f * cloud.Fade);
                    break;
            }
        }
    }

    /// <summary>The pad's art, a 2:1 sprite twice the pad's half width wide, hung so its lobes rise above
    /// the landing line and its body hangs below it. False when the file has not landed.</summary>
    private bool DrawCloudArt(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, CloudPad cloud, Vector2 at, float half)
    {
        var name = cloud.Kind switch
        {
            CloudKind.Puffy => $"cloud_puffy_{cloud.Row % 3}",
            CloudKind.Drifty => "cloud_drifty",
            CloudKind.Wisp => cloud.Fade < 1f ? "cloud_wisp_1" : "cloud_wisp_0",
            CloudKind.Super => "cloud_super",
            _ => "cloud_bramble",
        };
        var width = half * 2f;
        var height = width * 0.5f;
        var flip = cloud.Kind == CloudKind.Drifty
            && MathF.Cos((_elapsed * Speed(cloud)) + cloud.DriftPhase) > 0f;
        var tint = cloud.Kind is CloudKind.Super or CloudKind.Bramble ? null : (Vector4?)_padTint;
        // A soft dusky halo hugging the lower half of the body lifts a pad off a sky of nearly its own
        // colour; it sits behind the art, so only its edge shows.
        dl.AddRectFilled(at + new Vector2(-half * 0.92f, height * 0.0f), at + new Vector2(half * 0.92f, height * 0.5f),
            Look.U32(CloudHopPieces.Shadow, 0.34f * cloud.Fade), height * 0.25f);
        return GameArt.Sprite(ctx, dl, CloudHopPieces.Path(stage.AssetRoot, name),
            at + new Vector2(0f, height * 0.12f), height, width, cloud.Fade, flip, tint: tint);
    }

    /// <summary>A bramble: a dusk-plum cloud wearing a row of thorns, unmistakably not a place to land.</summary>
    private static void DrawBramble(ImDrawListPtr dl, Vector2 at, float half, float fade)
    {
        GameScene.Cloud(dl, at, half, CloudHopPieces.Plum, 0.55f * fade);
        var thorn = Look.U32(CloudHopPieces.Thorn, fade);
        var baseY = at.Y - (half * 0.5f);
        var height = half * 0.42f;
        for (var i = -2; i <= 2; i++)
        {
            var cx = at.X + (i * half * 0.34f);
            dl.PathLineTo(new Vector2(cx - (half * 0.12f), baseY));
            dl.PathLineTo(new Vector2(cx, baseY - height));
            dl.PathLineTo(new Vector2(cx + (half * 0.12f), baseY));
            dl.PathFillConvex(thorn);
        }
    }

    private void DrawGrumps(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float pxPerU)
    {
        var size = PetU * pxPerU * 0.34f;
        foreach (var grump in _grumps)
        {
            var gx = GrumpX(grump, _elapsed);
            var at = new Vector2(
                stage.Origin.X + (gx * stage.Size.X),
                stage.Origin.Y + stage.Size.Y - ((grump.YU - _cameraY) * pxPerU));
            if (at.Y < stage.Origin.Y - Px(30f) || at.Y > stage.Origin.Y + stage.Size.Y + Px(30f))
            {
                continue;
            }
            var shouting = ((_elapsed + grump.Phase) % 3f + 3f) % 3f < 0.4f;
            var turning = MathF.Abs(MathF.Cos((_elapsed * grump.Speed) + grump.Phase)) < 0.3f;
            var frame = shouting ? 2 : turning ? 1 : 0;
            if (shouting && !stage.ReduceMotion)
            {
                if (!GameArt.Sprite(ctx, dl, CloudHopPieces.Path(stage.AssetRoot, "grump_bolt"),
                    at + new Vector2(0f, size * 1.6f), size * 2f))
                {
                    dl.AddLine(at + new Vector2(0f, size * 0.7f), at + new Vector2(size * 0.25f, size * 1.5f),
                        Look.U32(CloudHopPieces.Bolt), MathF.Max(1.5f, size * 0.1f));
                    dl.AddLine(at + new Vector2(size * 0.25f, size * 1.5f), at + new Vector2(0f, size * 2.4f),
                        Look.U32(CloudHopPieces.Bolt), MathF.Max(1.5f, size * 0.1f));
                }
            }
            if (GameArt.Sprite(ctx, dl, CloudHopPieces.Path(stage.AssetRoot, $"grump_{frame}"), at, size * 2.4f))
            {
                continue;
            }
            GameScene.Puff(dl, at, size);
            // Angled brows over the puff's dot eyes are the whole difference between sleepy and cross.
            var ink = Look.U32(CloudHopPieces.Ink);
            dl.AddLine(at + new Vector2(-size * 0.4f, -size * 0.34f), at + new Vector2(-size * 0.1f, -size * 0.2f),
                ink, MathF.Max(1.2f, size * 0.08f));
            dl.AddLine(at + new Vector2(size * 0.4f, -size * 0.34f), at + new Vector2(size * 0.1f, -size * 0.2f),
                ink, MathF.Max(1.2f, size * 0.08f));
        }
    }

    private void DrawCrows(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float pxPerU)
    {
        var size = PetU * pxPerU * 0.8f;
        foreach (var crow in _crows)
        {
            if (!crow.Armed)
            {
                continue;
            }
            var y = stage.Origin.Y + stage.Size.Y - ((crow.YU - _cameraY) * pxPerU);
            if (y < stage.Origin.Y - Px(30f) || y > stage.Origin.Y + stage.Size.Y + Px(30f))
            {
                continue;
            }
            if (crow.WarnLeft > 0f)
            {
                var edge = crow.Dir > 0f ? stage.Origin.X + Px(16f) : stage.Origin.X + stage.Size.X - Px(16f);
                var pulse = stage.ReduceMotion ? 1f : 0.6f + (0.4f * MathF.Abs(MathF.Sin(_elapsed * 12f)));
                var warnAt = new Vector2(edge, y);
                if (!GameArt.Sprite(ctx, dl, CloudHopPieces.Path(stage.AssetRoot, "crow_warn"), warnAt, size * 0.5f,
                    alpha: pulse, flipX: crow.Dir < 0f))
                {
                    var tip = warnAt + new Vector2(crow.Dir * size * 0.25f, 0f);
                    dl.PathLineTo(tip);
                    dl.PathLineTo(warnAt + new Vector2(-crow.Dir * size * 0.15f, -size * 0.22f));
                    dl.PathLineTo(warnAt + new Vector2(-crow.Dir * size * 0.15f, size * 0.22f));
                    dl.PathFillConvex(Look.U32(CloudHopPieces.Warn, pulse));
                }
                continue;
            }
            var at = new Vector2(stage.Origin.X + (crow.X01 * stage.Size.X), y);
            var frame = stage.ReduceMotion ? 1 : (int)(_elapsed * 8f) % 3;
            if (GameArt.Sprite(ctx, dl, CloudHopPieces.Path(stage.AssetRoot, $"crow_{frame}"), at, size,
                flipX: crow.Dir < 0f))
            {
                continue;
            }
            var body = Look.U32(CloudHopPieces.CrowBody);
            dl.AddCircleFilled(at, size * 0.3f, body, 18);
            var flap = stage.ReduceMotion ? 0f : MathF.Sin(_elapsed * 16f) * size * 0.25f;
            dl.AddTriangleFilled(at, at + new Vector2(-size * 0.45f, -size * 0.1f + flap), at + new Vector2(-size * 0.1f, size * 0.1f), body);
            dl.AddTriangleFilled(at, at + new Vector2(size * 0.45f, -size * 0.1f + flap), at + new Vector2(size * 0.1f, size * 0.1f), body);
            dl.AddCircleFilled(at + new Vector2(crow.Dir * size * 0.12f, -size * 0.08f), size * 0.05f, Look.U32(Look.CrystalPale), 8);
        }
    }

    private Vector2 CloudScreen(GameStage stage, float pxPerU, CloudPad cloud) => new(
        stage.Origin.X + (cloud.X01 * stage.Size.X),
        stage.Origin.Y + stage.Size.Y - ((cloud.YU - _cameraY) * pxPerU));

    private Vector2 PetScreenPos(GameStage stage) => new(
        stage.Origin.X + (_petX * stage.Size.X),
        stage.Origin.Y + stage.Size.Y - ((_petY - _cameraY) * (stage.Size.Y / ViewHeightU)));

    private void DrawPet(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float pxPerU, float petPx)
    {
        var bottom = new Vector2(
            stage.Origin.X + (_petX * stage.Size.X),
            stage.Origin.Y + stage.Size.Y - ((_petY - _cameraY) * pxPerU));

        if (_ending)
        {
            var rescueAt = bottom + new Vector2(0f, petPx * 0.14f);
            if (!GameArt.Sprite(ctx, dl, CloudHopPieces.Path(stage.AssetRoot, "cloud_rescue"), rescueAt, petPx * 0.5f,
                petPx * 1f, 0.9f))
            {
                GameScene.Cloud(dl, bottom + new Vector2(0f, petPx * 0.08f), petPx * 0.7f, Look.CrystalPale, 0.3f);
            }
        }

        var shielded = _respawning || _invuln > 0f;
        var alpha = 1f;
        if (shielded)
        {
            // A slow breathing fade with a pale ring, the sibling games' shield look, instead of a hard
            // strobe; the last second of the shield fades the ring out so its end can be read.
            var pulse = stage.ReduceMotion ? 0.5f : 0.5f + (0.5f * MathF.Sin((float)(ImGui.GetTime() * 9.0)));
            alpha = 0.55f + (0.45f * pulse);
            var left = _respawning ? 1f : MathF.Min(1f, _invuln);
            Look.Halo(dl, bottom - new Vector2(0f, petPx * 0.5f), petPx * 0.95f, Look.CrystalPale,
                (0.12f + (0.14f * pulse)) * left, 4);
        }
        var pose = new Engine.PetPose { Scale = Vector2.One, FlipX = _facingLeft };
        if (_ending)
        {
            pose.CellIndex = GameScene.Cell(stage.Manifest, "nap", 0f);
        }
        else if (_respawning)
        {
            pose.CellIndex = GameScene.Cell(stage.Manifest, "hop", 0f);
        }
        else if (_squash > 0f && !stage.ReduceMotion)
        {
            pose.CellIndex = GameScene.Cell(stage.Manifest, "hop", 0f);
            pose.Scale = new Vector2(1.18f, 0.8f);
        }
        else if (_vy > 60f)
        {
            pose.CellIndex = GameScene.Cell(stage.Manifest, "hop", 0.3f);
            pose.Scale = stage.ReduceMotion ? Vector2.One : new Vector2(0.92f, 1.1f);
        }
        else if (_vy > -60f)
        {
            pose.CellIndex = GameScene.Cell(stage.Manifest, "hop", 0.55f);
        }
        else
        {
            pose.CellIndex = GameScene.Cell(stage.Manifest, "hop", 0.75f);
        }
        stage.Runtime.Draw(dl, ctx.Capabilities.Textures, bottom, petPx, pose, props: false, alpha: alpha);

        var dizzy = _bonked && (_ending || (_respawning && _respawnT < DizzySeconds));
        if (dizzy)
        {
            var bob = stage.ReduceMotion ? 0f : MathF.Sin((_ending ? _endT : _respawnT) * 6f) * petPx * 0.03f;
            GameArt.Sprite(ctx, dl, CloudHopPieces.Path(stage.AssetRoot, "dizzy"),
                bottom + new Vector2(0f, -petPx * 1.12f + bob), petPx * 0.3f);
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

    private static Vector2 FxBottom(GameStage stage) =>
        new(stage.Origin.X + (stage.Size.X * 0.5f), stage.Origin.Y + stage.Size.Y);
}
