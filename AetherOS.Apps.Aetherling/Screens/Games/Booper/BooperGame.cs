using System;
using System.Collections.Generic;
using System.Numerics;
using AetherLove.Services.Localization;
using AetherLove.Shared.Arcade;
using AetherOS.Apps.Aetherling.Screens.Games.LumiLink;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.PetKit.Rendering;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.Aetherling.Screens.Games.Booper;

/// <summary>Booper, the tap-to-pop game. The board (<see cref="BooperBoard"/>) decides what happens; this
/// class decides how it looks, sounds and feels: a tap on three or more touching Lumis of one colour
/// pops them into shards, a boop that sinks deeper the bigger the group, a bar that drains ever faster
/// and refills per pop, a ladder that adds colours and then zooms the board out a row and a column at a
/// time, and a sneeze from the creature that lands the board as clusters. One run, no levels: it ends
/// when the bar does, and the bar always does.
/// <para>Everything visual is gated on ReduceMotion, which collapses the animations to instant settles
/// and keeps the sounds.</para></summary>
internal sealed class BooperGame : IPetGame
{
    private const float TitleHeight = 40f;
    private const float TimerHeight = 30f;
    private const float PanelHeight = 74f;
    private const float BottomHeight = 34f;
    private const float PadX = 12f;
    private const float PopSeconds = 0.22f;
    private const float ShuffleSeconds = 0.6f;
    private const float StageUpSeconds = 0.9f;
    private const float ZoomSeconds = 0.8f;
    private const float SneezeSeconds = 1.1f;
    private const float SneezeLandAt = 0.72f;
    private const float OverSeconds = 1.3f;
    private const float FallAccel = 46f;
    private const float FallMax = 22f;
    private const float LowTime = 0.25f;

    private enum Phase
    {
        Idle,
        Popping,
        Falling,
        Shuffling,
        StageUp,
        Zooming,
        Sneezing,
        Over,
    }

    private sealed class Vis
    {
        public int Kind;
        public int Col;
        public float Y;
        public float TargetRow;
        public float Vy;
        public float Scale = 1f;
        public bool Settled = true;
        public float Land;
        public float Delay;
        public float Born = 1f;
    }

    private sealed class Pop
    {
        public int Col;
        public int Row;
        public int Kind;
        public float Age;
    }

    private sealed class FloatText(Vector2 at, string text, Vector4 colour, float scale)
    {
        public Vector2 At = at;
        public string Text = text;
        public Vector4 Colour = colour;
        public float Age;
        public float Scale = scale;
    }

    private sealed class Ring
    {
        public Vector2 Centre;
        public float Age;
        public float Life;
        public float Radius;
        public Vector4 Colour;
        public float Thickness;
    }

    private readonly BooperBoard _board = new();
    private readonly Dictionary<int, Vis> _vis = [];
    private readonly List<Pop> _pops = [];
    private readonly List<FloatText> _texts = [];
    private readonly List<Ring> _rings = [];
    private readonly ParticleFx _fx = new();
    private static readonly Vector4[] KindColours = BooperPieces.KindColours;

    private Phase _phase = Phase.Idle;
    private float _phaseT;
    private Random _rng = new();
    private BooperStep? _current;
    private int _score;
    private int _stage;
    private int _biggest;
    private int _streak;
    private float _sinceLastPop = 99f;
    private int _meterPoints;
    private float _meterGlide;
    private float _time = 1f;
    private float _timeGlide = 1f;
    private float _runSeconds;
    private float _idleSeconds;
    private float _lastTick;
    private float _shake;
    private Vector2 _shakeOffset;
    private float _lumiHop;
    private float _lumiHopVy;
    private int _prevColumns;
    private int _prevRows;
    private int _showcaseKind = -1;
    private float _showcaseT;
    private float _bannerT;
    private string? _banner;
    private Vector2 _sneezeFrom;
    private bool _sneezeLanded;
    private bool _sneezeCalled;
    private bool _ready;
    private float _readyT;
    private float _readyRingT;
    private float _readySparkT;
    private Vector2 _powerTl;
    private Vector2 _powerBr;
    private bool _over;
    private List<(int Col, int Row)>? _hint;
    private (int Points, int Size, int Streak, Vector2 Centre)? _pendingText;

    public ArcadeGame Id => ArcadeGame.Booper;

    public bool Over => _over;

    public int Score => _score;

    public int Metric1 => _stage;

    public int Metric2 => _biggest;

    public void Reset(Random rng)
    {
        _rng = rng;
        _board.Reset(rng);
        _vis.Clear();
        _pops.Clear();
        _texts.Clear();
        _rings.Clear();
        _fx.Clear();
        SyncVisualsToBoard();
        _phase = Phase.Idle;
        _phaseT = 0f;
        _current = null;
        _score = 0;
        _stage = 0;
        _biggest = 0;
        _streak = 0;
        _sinceLastPop = 99f;
        _meterPoints = 0;
        _meterGlide = 0f;
        _time = 1f;
        _timeGlide = 1f;
        _runSeconds = 0f;
        _idleSeconds = 0f;
        _lastTick = 0f;
        _shake = 0f;
        _lumiHop = 0f;
        _lumiHopVy = 0f;
        _prevColumns = _board.Columns;
        _prevRows = _board.Rows;
        _showcaseKind = -1;
        _showcaseT = 0f;
        _bannerT = 0f;
        _banner = null;
        _sneezeLanded = false;
        _sneezeCalled = false;
        _ready = false;
        _readyT = 0f;
        _readyRingT = 0f;
        _readySparkT = 0f;
        _over = false;
        _hint = null;
        _pendingText = null;
    }

    /// <summary>The meter costs the same for most of the run and only climbs on the last three boards,
    /// where a sneeze leaves so much to pop that a flat meter came back in two or three taps.</summary>
    private int MeterCap =>
        _stage < GameScoring.BooperMeterLateStage
            ? GameScoring.BooperSneezePoints
            : GameScoring.BooperLateMeterPoints[Math.Min(_stage - GameScoring.BooperMeterLateStage, GameScoring.BooperLateMeterPoints.Length - 1)];

    private bool MeterFull => _meterPoints >= MeterCap;

    private static int NextStageScore(int stage) =>
        stage < GameScoring.BooperStageScores.Length ? GameScoring.BooperStageScores[stage] : int.MaxValue;

    /// <summary>The tile side that fits a board of this size into the play area.</summary>
    private static float TileFor(int cols, int rows, Vector2 area) =>
        MathF.Floor(MathF.Min(area.X / cols, area.Y / rows));

    public void UpdateAndDraw(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float dt)
    {
        var reduce = stage.ReduceMotion;
        var origin = stage.Origin;
        var size = stage.Size;

        var boardTop = origin.Y + Px(TitleHeight + TimerHeight + PanelHeight + 10f);
        var boardBottom = origin.Y + size.Y - Px(BottomHeight + 8f);
        var area = new Vector2(size.X - (Px(PadX) * 2f), boardBottom - boardTop);
        var tileNow = TileFor(_board.Columns, _board.Rows, area);
        var colsNow = (float)_board.Columns;
        var rowsNow = (float)_board.Rows;
        if (_phase == Phase.Zooming && !reduce)
        {
            var t = Look.EaseInOut(Math.Clamp(_phaseT / ZoomSeconds, 0f, 1f));
            var tileWas = TileFor(_prevColumns, _prevRows, area);
            tileNow = tileWas + ((tileNow - tileWas) * t);
            colsNow = _prevColumns + ((_board.Columns - _prevColumns) * t);
            rowsNow = _prevRows + ((_board.Rows - _prevRows) * t);
        }
        var tile = tileNow;
        var gridW = tile * colsNow;
        var gridH = tile * rowsNow;
        var gridTl = new Vector2(origin.X + ((size.X - gridW) * 0.5f), boardTop + ((area.Y - gridH) * 0.5f));

        Advance(stage, dt, gridTl, tile);
        if (!reduce)
        {
            _shakeOffset = _shake > 0.01f
                ? new Vector2((float)(_rng.NextDouble() * 2 - 1), (float)(_rng.NextDouble() * 2 - 1)) * _shake
                : Vector2.Zero;
        }
        else
        {
            _shakeOffset = Vector2.Zero;
        }
        var gtl = gridTl + _shakeOffset;

        DrawBackdrop(dl, origin, size);
        DrawTitle(ctx, dl, stage, origin, size);
        DrawTimer(ctx, dl, origin, size);
        DrawPanel(ctx, dl, stage, origin, size);
        DrawBoardBack(dl, gtl, gridW, gridH);
        if (stage.InputActive && !_over && _phase == Phase.Idle)
        {
            HandleInput(stage, gtl, tile);
        }

        dl.PushClipRect(gtl - new Vector2(Px(4f)), gtl + new Vector2(gridW + Px(4f), gridH + Px(4f)), true);
        DrawPieces(ctx, dl, stage, gtl, tile, dt);
        DrawPops(ctx, dl, stage, gtl, tile);
        if (_phase == Phase.Over)
        {
            var p = reduce ? 1f : Math.Clamp(_phaseT / 0.4f, 0f, 1f);
            dl.AddRectFilled(gtl, gtl + new Vector2(gridW, gridH), Look.U32(BooperPieces.BackgroundDeep, 0.55f * p), Px(8f));
        }
        dl.PopClipRect();
        DrawRings(dl);
        DrawBottomBar(ctx, dl, origin, size);
        DrawTexts(dl);
        var fxBottom = new Vector2(origin.X + (size.X * 0.5f), origin.Y + size.Y);
        _fx.Update(dt);
        _fx.Draw(dl, fxBottom, size.Y, behind: false);
    }

    /// <summary>The bar, the streak clock, the animation phases and the queue, all of which run whether
    /// or not the player is touching anything.</summary>
    private void Advance(GameStage stage, float dt, Vector2 gtl, float tile)
    {
        var reduce = stage.ReduceMotion;
        _shake = MathF.Max(0f, _shake - (dt * 26f));
        _lumiHopVy += dt * 900f;
        _lumiHop = MathF.Min(0f, _lumiHop + (_lumiHopVy * dt));
        if (_lumiHop >= 0f)
        {
            _lumiHopVy = 0f;
        }
        for (var i = _texts.Count - 1; i >= 0; i--)
        {
            _texts[i].Age += dt;
            if (_texts[i].Age > 0.9f)
            {
                _texts.RemoveAt(i);
            }
        }
        for (var i = _rings.Count - 1; i >= 0; i--)
        {
            _rings[i].Age += dt;
            if (_rings[i].Age > _rings[i].Life)
            {
                _rings.RemoveAt(i);
            }
        }
        if (_showcaseKind >= 0)
        {
            _showcaseT += dt;
            if (_showcaseT > 1.2f)
            {
                _showcaseKind = -1;
            }
        }
        if (_banner is not null)
        {
            _bannerT += dt;
            if (_bannerT > 1.6f)
            {
                _banner = null;
            }
        }
        _sinceLastPop += dt;

        var timeRuns = !_over && _phase is Phase.Idle or Phase.Popping or Phase.Falling;
        if (timeRuns)
        {
            _runSeconds += dt;
            var drain = GameScoring.BooperDrainBase
                * (1f + (GameScoring.BooperDrainPerStage * _stage))
                * (1f + (_runSeconds / GameScoring.BooperDrainDoublingSeconds));
            _time = MathF.Max(0f, _time - (drain * dt));
            if (_time < LowTime && _time > 0f)
            {
                _lastTick += dt;
                if (_lastTick >= 0.5f)
                {
                    _lastTick = 0f;
                    stage.Sound(GameSound.Tick);
                }
            }
            if (_time <= 0f && _phase == Phase.Idle)
            {
                BeginOver(stage);
            }
        }
        _timeGlide = reduce ? _time : _timeGlide + ((_time - _timeGlide) * (1f - MathF.Exp(-dt * 8f)));
        var meterTarget = Math.Clamp(_meterPoints / (float)MeterCap, 0f, 1f);
        _meterGlide = reduce ? meterTarget : _meterGlide + ((meterTarget - _meterGlide) * (1f - MathF.Exp(-dt * 4f)));
        AdvanceReady(stage, dt);

        _phaseT += dt;
        switch (_phase)
        {
            case Phase.Idle:
                _idleSeconds += dt;
                if (_idleSeconds >= GameScoring.BooperHintSeconds && _hint is null)
                {
                    _hint = _board.FindLargestGroup();
                }
                break;

            case Phase.Popping:
                for (var i = 0; i < _pops.Count; i++)
                {
                    _pops[i].Age += dt;
                }
                if (reduce || _phaseT >= PopSeconds)
                {
                    _pops.Clear();
                    BeginFalls();
                }
                break;

            case Phase.Falling:
                if (StepFalls(dt, reduce))
                {
                    AfterSettle(stage);
                }
                break;

            case Phase.Shuffling:
                if (reduce || _phaseT >= ShuffleSeconds)
                {
                    SyncVisualsToBoard();
                    _phase = Phase.Idle;
                    _phaseT = 0f;
                    Settle(stage);
                }
                break;

            case Phase.StageUp:
                if (reduce || _phaseT >= StageUpSeconds)
                {
                    _phase = Phase.Idle;
                    _phaseT = 0f;
                    Settle(stage);
                }
                break;

            case Phase.Zooming:
                if (reduce || _phaseT >= ZoomSeconds + 0.35f)
                {
                    foreach (var v in _vis.Values)
                    {
                        v.Delay = 0f;
                        v.Born = 1f;
                    }
                    _phase = Phase.Idle;
                    _phaseT = 0f;
                    Settle(stage);
                }
                break;

            case Phase.Sneezing:
                if (!_sneezeCalled && (reduce || _phaseT >= 0.35f))
                {
                    _sneezeCalled = true;
                    stage.Sound(GameSound.Sneeze);
                    _shake = MathF.Max(_shake, 6f);
                    _lumiHopVy = -160f;
                    _texts.Add(new FloatText(gtl + new Vector2(_board.Columns * tile * 0.5f, _board.Rows * tile * 0.3f),
                        Loc.T("os.aetherling_booper_achoo"), BooperPieces.Gold, 1.5f));
                    _rings.Add(new Ring
                    {
                        Centre = _sneezeFrom,
                        Life = 0.6f,
                        Radius = stage.Size.Y * 1.1f,
                        Colour = BooperPieces.Bright,
                        Thickness = Px(6f),
                    });
                }
                if (!_sneezeLanded && (reduce || _phaseT >= SneezeLandAt))
                {
                    _sneezeLanded = true;
                    _board.Sneeze();
                    SyncVisualsToBoard();
                    var rows = _board.Rows;
                    foreach (var v in _vis.Values)
                    {
                        v.Born = 0f;
                        v.Delay = reduce ? 0f : (v.TargetRow / (float)rows) * 0.2f;
                    }
                    _time = 1f;
                    _rings.Add(new Ring
                    {
                        Centre = gtl + new Vector2(_board.Columns * tile * 0.5f, _board.Rows * tile * 0.5f),
                        Life = 0.45f,
                        Radius = tile * MathF.Max(_board.Columns, _board.Rows) * 0.75f,
                        Colour = BooperPieces.Gold,
                        Thickness = Px(4f),
                    });
                }
                if (reduce || _phaseT >= SneezeSeconds)
                {
                    foreach (var v in _vis.Values)
                    {
                        v.Delay = 0f;
                        v.Born = 1f;
                    }
                    _phase = Phase.Idle;
                    _phaseT = 0f;
                    _idleSeconds = 0f;
                    _hint = null;
                    Settle(stage);
                }
                break;

            case Phase.Over:
                if (reduce || _phaseT >= OverSeconds)
                {
                    _over = true;
                }
                break;
        }
    }

    private void HandleInput(GameStage stage, Vector2 gtl, float tile)
    {
        var mouse = ImGui.GetIO().MousePos;
        var col = (int)MathF.Floor((mouse.X - gtl.X) / tile);
        var row = (int)MathF.Floor((mouse.Y - gtl.Y) / tile);
        var onBoard = _board.InBounds(col, row) && mouse.X >= gtl.X && mouse.Y >= gtl.Y;
        if (!onBoard)
        {
            return;
        }
        ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (!ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            return;
        }
        _idleSeconds = 0f;
        _hint = null;
        var group = _board.GroupAt(col, row);
        if (group.Count < 3)
        {
            // A lone Lumi wiggles rather than scolds: the rule is on the bar below.
            if (FindVisAt(col, row) is { } lone)
            {
                lone.Scale = 1.18f;
            }
            return;
        }
        BeginPop(stage, group, gtl, tile);
    }

    private void BeginPop(GameStage stage, List<(int Col, int Row)> group, Vector2 gtl, float tile)
    {
        var step = _board.Pop(group);
        _current = step;
        var n = step.Cleared.Count;
        _biggest = Math.Max(_biggest, n);

        _streak = _sinceLastPop <= GameScoring.BooperStreakSeconds ? _streak + 1 : 1;
        _sinceLastPop = 0f;
        var streakBonus = 1f + (GameScoring.BooperStreakBonus * Math.Min(_streak - 1, GameScoring.BooperStreakCap));
        var stageBonus = 1f + (GameScoring.BooperStageBonus * _stage);
        var points = (int)MathF.Round(GameScoring.BooperPerCell * (n - 2) * (n - 2) * stageBonus * streakBonus);
        _score += points;
        _meterPoints = Math.Min(MeterCap, _meterPoints + points);

        var refill = MathF.Min(GameScoring.BooperRefillCap,
            GameScoring.BooperRefillBase + (GameScoring.BooperRefillPerCell * (n - 3)))
            / (1f + (GameScoring.BooperRefillDecayPerStage * _stage));
        _time = MathF.Min(1f, _time + refill);

        var bucket = n switch
        {
            <= 3 => 0,
            <= 5 => 1,
            <= 8 => 2,
            <= 13 => 3,
            _ => 4,
        };
        stage.Sound((GameSound)((int)GameSound.Boop0 + bucket));
        if (_streak >= 3)
        {
            stage.Sound((GameSound)((int)GameSound.Ladder0 + Math.Min(_streak - 3, 7)));
        }
        if (n >= 14)
        {
            stage.Sound(GameSound.Chirp);
        }

        var sum = Vector2.Zero;
        foreach (var (c, r, kind) in step.Cleared)
        {
            if (FindVisAt(c, r) is { } piece)
            {
                _vis.Remove(IdOf(piece));
            }
            _pops.Add(new Pop { Col = c, Row = r, Kind = kind });
            sum += new Vector2(c, r);
        }
        var centreCell = sum / n;
        var centre = gtl + new Vector2((centreCell.X + 0.5f) * tile, (centreCell.Y + 0.5f) * tile);
        _shake = MathF.Max(_shake, 0.6f + (0.15f * Math.Min(n, 20)));
        if (n >= 9)
        {
            _lumiHopVy = -(120f + (4f * Math.Min(n, 20)));
            _rings.Add(new Ring
            {
                Centre = centre,
                Life = 0.35f,
                Radius = tile * 2.5f,
                Colour = KindColours[step.Cleared[0].Kind],
                Thickness = Px(3f),
            });
        }
        _pendingText = (points, n, _streak, centre);

        _phase = Phase.Popping;
        _phaseT = 0f;
    }

    private void BeginFalls()
    {
        _phase = Phase.Falling;
        _phaseT = 0f;
        if (_current is null)
        {
            return;
        }
        foreach (var fall in _current.Falls)
        {
            if (!_vis.TryGetValue(fall.Piece.Id, out var v))
            {
                v = new Vis { Kind = fall.Piece.Kind, Col = fall.Col, Y = fall.FromRow };
                _vis[fall.Piece.Id] = v;
            }
            v.Col = fall.Col;
            v.TargetRow = fall.ToRow;
            v.Settled = false;
            v.Vy = 0f;
        }
        _current = null;
    }

    /// <summary>Gravity with a landing bounce; true once nothing is moving.</summary>
    private bool StepFalls(float dt, bool reduce)
    {
        var allSettled = true;
        foreach (var v in _vis.Values)
        {
            if (v.Settled)
            {
                v.Land = MathF.Max(0f, v.Land - (dt * 6f));
                continue;
            }
            if (reduce)
            {
                v.Y = v.TargetRow;
                v.Settled = true;
                continue;
            }
            v.Vy = MathF.Min(FallMax, v.Vy + (FallAccel * dt));
            v.Y += v.Vy * dt;
            if (v.Y >= v.TargetRow)
            {
                v.Y = v.TargetRow;
                if (v.Vy > 5f)
                {
                    v.Vy = -v.Vy * 0.22f;
                    v.Land = 1f;
                }
                else
                {
                    v.Vy = 0f;
                    v.Settled = true;
                    continue;
                }
            }
            allSettled = false;
        }
        return allSettled;
    }

    private void AfterSettle(GameStage stage)
    {
        foreach (var v in _vis.Values)
        {
            v.Scale = MathF.Max(1f, v.Scale);
        }
        _phase = Phase.Idle;
        _phaseT = 0f;
        Settle(stage);
    }

    /// <summary>What a quiet board owes, in order: the bar's verdict, the next stage, a reshuffle, or nothing.</summary>
    private void Settle(GameStage stage)
    {
        if (_over || _phase != Phase.Idle)
        {
            return;
        }
        if (_time <= 0f)
        {
            BeginOver(stage);
            return;
        }
        if (_stage < GameScoring.BooperMaxStage && _score >= NextStageScore(_stage))
        {
            BeginStageUp(stage);
            return;
        }
        if (!_board.HasGroup())
        {
            _phase = Phase.Shuffling;
            _phaseT = 0f;
            _board.Shuffle();
            _hint = null;
            stage.Sound(GameSound.Swap);
            _banner = Loc.T("os.aetherling_booper_reshuffle");
            _bannerT = 0f;
        }
    }

    private void BeginStageUp(GameStage stage)
    {
        _stage++;
        _time = 1f;
        _idleSeconds = 0f;
        _hint = null;
        _lumiHopVy = -170f;
        stage.Sound(GameSound.LevelUp);
        if (_board.Kinds < GameScoring.BooperMaxKinds)
        {
            _board.AddKind();
            _showcaseKind = _board.Kinds - 1;
            _showcaseT = 0f;
            _banner = Loc.T("os.aetherling_booper_new_colour");
            _bannerT = 0f;
            _texts.Add(new FloatText(Vector2.Zero, Loc.T("os.aetherling_booper_new_colour"), BooperPieces.Gold, 1.5f));
            _phase = Phase.StageUp;
            _phaseT = 0f;
            return;
        }
        _prevColumns = _board.Columns;
        _prevRows = _board.Rows;
        var added = _board.Grow();
        stage.Sound(GameSound.Bolt);
        _banner = Loc.T("os.aetherling_booper_bigger");
        _bannerT = 0f;
        _texts.Add(new FloatText(Vector2.Zero, Loc.T("os.aetherling_booper_bigger"), BooperPieces.Gold, 1.5f));
        var i = 0;
        foreach (var (c, r, piece) in added)
        {
            _vis[piece.Id] = new Vis
            {
                Kind = piece.Kind,
                Col = c,
                Y = r,
                TargetRow = r,
                Born = 0f,
                Delay = stage.ReduceMotion ? 0f : ZoomSeconds * 0.6f + (i * 0.012f),
            };
            i++;
        }
        _phase = Phase.Zooming;
        _phaseT = 0f;
    }

    /// <summary>The moment the meter fills is the one thing on screen that matters, so it gets a shout:
    /// a chirp, a ring and a shower of sparkles from the button, then a ring every beat and a trickle
    /// of sparkles for as long as it waits. The button itself breathes gold in DrawPanel.</summary>
    private void AdvanceReady(GameStage stage, float dt)
    {
        var full = MeterFull && !_over;
        var centre = (_powerTl + _powerBr) * 0.5f;
        var halfW = (_powerBr.X - _powerTl.X) * 0.5f;
        var fxBottom = new Vector2(stage.Origin.X + (stage.Size.X * 0.5f), stage.Origin.Y + stage.Size.Y);
        if (full && !_ready)
        {
            _ready = true;
            _readyT = 0f;
            _readyRingT = 0f;
            _readySparkT = 0f;
            stage.Sound(GameSound.Chirp);
            _texts.Add(new FloatText(centre + new Vector2(0f, -Px(26f)), Loc.T("os.aetherling_booper_power_ready"),
                BooperPieces.Gold, 1.3f));
            if (!stage.ReduceMotion)
            {
                _rings.Add(new Ring { Centre = centre, Life = 0.6f, Radius = halfW * 2.2f, Colour = BooperPieces.Gold, Thickness = Px(4f) });
                _fx.BurstRadial(ParticleKind.Sparkle, GameScene.FxPoint(centre, fxBottom, stage.Size.Y), 14, BooperPieces.Gold,
                    halfW * 256f / stage.Size.Y, 90f, sizeScale: 1f);
            }
            return;
        }
        if (!full)
        {
            _ready = false;
            return;
        }
        if (stage.ReduceMotion)
        {
            return;
        }
        _readyT += dt;
        _readyRingT += dt;
        _readySparkT += dt;
        if (_readyRingT >= 2f)
        {
            _readyRingT = 0f;
            _rings.Add(new Ring { Centre = centre, Life = 0.8f, Radius = halfW * 1.6f, Colour = BooperPieces.Gold, Thickness = Px(2f) });
        }
        if (_readySparkT >= 0.35f)
        {
            _readySparkT = 0f;
            // Off the rim itself, in the rim's own colour at that spot, so the sparkle reads as coming off it.
            var t = (float)_rng.NextDouble();
            var at = BooperPieces.PillPoint(_powerTl, _powerBr, (_powerBr.Y - _powerTl.Y) * 0.5f, t);
            var hue = t + (float)(ImGui.GetTime() * 0.08 % 1.0);
            var colour = BooperPieces.Hue(hue - MathF.Floor(hue));
            _fx.Emit(ParticleKind.Sparkle, GameScene.FxPoint(at, fxBottom, stage.Size.Y), colour, 4f,
                colorEnd: colour with { W = 0f }, sizeScale: 0.7f);
        }
    }

    private void BeginSneeze(GameStage stage, Vector2 from)
    {
        _meterPoints = 0;
        _ready = false;
        _sneezeFrom = from;
        _sneezeCalled = false;
        _sneezeLanded = false;
        _hint = null;
        _phase = Phase.Sneezing;
        _phaseT = 0f;
    }

    private void BeginOver(GameStage stage)
    {
        _time = 0f;
        _hint = null;
        _phase = Phase.Over;
        _phaseT = 0f;
        stage.Sound(GameSound.Thud);
        _texts.Add(new FloatText(Vector2.Zero, Loc.T("os.aetherling_booper_timeout"), BooperPieces.Danger, 1.7f));
    }

    private void DrawBackdrop(ImDrawListPtr dl, Vector2 origin, Vector2 size)
    {
        var top = Look.U32(BooperPieces.Background);
        var bottom = Look.U32(BooperPieces.BackgroundDeep);
        dl.AddRectFilledMultiColor(origin, origin + size, top, top, bottom, bottom);
        Look.Halo(dl, new Vector2(origin.X + (size.X * 0.5f), origin.Y + (size.Y * 0.35f)), size.X * 0.7f,
            BooperPieces.Outline, 0.06f, 6);
    }

    /// <summary>The name up in lights between the two corner chips, with the package's mark beside it.</summary>
    private void DrawTitle(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Vector2 origin, Vector2 size)
    {
        var centreX = origin.X + (size.X * 0.5f);
        var y = origin.Y + Px(8f);
        var title = Loc.T("os.aetherling_game_booper");
        Look.GlowText(dl, title, centreX, y, Look.U32(BooperPieces.Text), 1.45f, BooperPieces.Bright, 0.6f);
        var markSide = Px(26f);
        var titleW = ImGui.CalcTextSize(title).X * 1.45f;
        if (ctx.Capabilities.Textures.Get(BooperPieces.MarkPath(stage.AssetRoot)) is { } mark)
        {
            var tl = new Vector2(centreX + (titleW * 0.5f) + Px(4f), y - Px(4f));
            dl.AddImage(mark, tl, tl + new Vector2(markSide), Vector2.Zero, Vector2.One, Look.U32(new Vector4(1f, 1f, 1f, 0.95f)));
        }
    }

    /// <summary>The bar that is the whole budget, with its label. It pulses red under a quarter.</summary>
    private void DrawTimer(OsAppContext ctx, ImDrawListPtr dl, Vector2 origin, Vector2 size)
    {
        var label = Loc.T("os.aetherling_booper_time");
        var labelW = ImGui.CalcTextSize(label).X;
        var left = origin.X + Px(PadX);
        var y = origin.Y + Px(TitleHeight + 6f);
        var barH = Px(18f);
        var barW = size.X - (Px(PadX) * 2f) - labelW - Px(12f);
        var radius = barH * 0.5f;
        var low = _time < LowTime && !_over;
        var now = ImGui.GetTime();
        var pulse = low && !ctx.ReduceMotion ? 0.5f + (0.5f * MathF.Sin((float)(now * 9.0))) : 0f;

        BooperPieces.Plate(dl, new Vector2(left, y), new Vector2(left + barW, y + barH), radius, 0.6f, low ? 0.6f + (0.4f * pulse) : 0.8f, Px(1.6f));
        var fillW = barW * _timeGlide;
        if (fillW > radius)
        {
            var fill = low ? Vector4.Lerp(BooperPieces.Danger, BooperPieces.Bright, 0.25f * (1f - pulse)) : BooperPieces.Bright;
            var fillDeep = low ? BooperPieces.Danger : BooperPieces.Action;
            var inset = Px(3f);
            dl.AddRectFilledMultiColor(new Vector2(left + inset, y + inset), new Vector2(left + fillW - inset, y + barH - inset),
                Look.U32(fill), Look.U32(fill), Look.U32(fillDeep), Look.U32(fillDeep));
            dl.AddRectFilled(new Vector2(left + inset + radius * 0.4f, y + inset + Px(1.5f)),
                new Vector2(left + fillW - inset - (radius * 0.4f), y + (barH * 0.42f)),
                Look.U32(new Vector4(1f, 1f, 1f, 0.22f)), barH * 0.15f);
            if (!ctx.ReduceMotion)
            {
                Look.Halo(dl, new Vector2(left + fillW - radius, y + radius), radius * 1.8f, fill, 0.25f, 3);
            }
        }
        dl.AddText(new Vector2(left + barW + Px(12f), y + ((barH - ImGui.GetTextLineHeight()) * 0.5f)),
            Look.U32(low ? BooperPieces.Danger : BooperPieces.Text), label);
    }

    /// <summary>The creature, the sneeze button and the score, in one plate. The creature hops on big
    /// pops, shivers when the bar is low, and winds up for the sneeze.</summary>
    private void DrawPanel(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Vector2 origin, Vector2 size)
    {
        var left = origin.X + Px(PadX);
        var top = origin.Y + Px(TitleHeight + TimerHeight + 4f);
        var h = Px(PanelHeight - 8f);
        var right = origin.X + size.X - Px(PadX);
        BooperPieces.Plate(dl, new Vector2(left, top), new Vector2(right, top + h), Px(14f), 0.75f, 0.8f, Px(1.6f));

        var petPx = h * 0.95f;
        var feet = new Vector2(left + Px(14f) + (petPx * 0.5f), top + h - Px(4f) + _lumiHop);
        var pose = stage.Runtime.Pose;
        var reduce = stage.ReduceMotion;
        var now = ImGui.GetTime();
        if (_lumiHop < -2f)
        {
            pose.CellIndex = GameScene.Cell(stage.Manifest, "hop", 0.4f);
            pose.Scale = reduce ? Vector2.One : new Vector2(0.94f, 1.08f);
        }
        if (_phase == Phase.Sneezing && !reduce)
        {
            var p = _phaseT;
            pose.Scale = p < 0.35f
                ? new Vector2(1f + (0.18f * (p / 0.35f)), 1f - (0.22f * (p / 0.35f)))
                : p < 0.55f
                    ? new Vector2(0.86f, 1.22f)
                    : Vector2.One;
        }
        else if (_time < LowTime && !_over && !reduce)
        {
            pose.Offset += new Vector2(MathF.Sin((float)(now * 28.0)) * Px(1.2f), 0f);
        }
        Look.GroundGlow(dl, new Vector2(feet.X, top + h - Px(2f)), petPx * 0.5f, petPx * 0.1f, BooperPieces.Bright, 0.3f);
        if (stage.Runtime.Ready)
        {
            stage.Runtime.Draw(dl, ctx.Capabilities.Textures, feet, petPx, pose, props: false);
        }
        if (_showcaseKind >= 0)
        {
            var p = Math.Clamp(_showcaseT / 1.2f, 0f, 1f);
            var alpha = p < 0.15f ? p / 0.15f : p > 0.8f ? (1f - p) / 0.2f : 1f;
            var lift = reduce ? 0f : MathF.Sin(p * MathF.PI) * Px(6f);
            BooperPieces.Lumi(ctx, dl, stage.AssetRoot, new Vector2(feet.X + (petPx * 0.55f), top + (h * 0.45f) - lift),
                h * 0.6f, _showcaseKind, alpha, 0f, Vector2.One);
        }

        // The score, right-aligned, its label above it.
        var scoreLabel = Loc.T("os.aetherling_booper_score");
        var scoreText = _score.ToString("N0", ctx.Culture);
        var labelSz = ImGui.CalcTextSize(scoreLabel) * 0.85f;
        dl.AddText(ImGui.GetFont(), ImGui.GetFontSize() * 0.85f, new Vector2(right - Px(14f) - labelSz.X, top + Px(8f)),
            Look.U32(BooperPieces.Muted), scoreLabel);
        var scoreSz = ImGui.CalcTextSize(scoreText) * 1.45f;
        dl.AddText(ImGui.GetFont(), ImGui.GetFontSize() * 1.45f, new Vector2(right - Px(14f) - scoreSz.X, top + Px(8f) + labelSz.Y + Px(2f)),
            Look.U32(BooperPieces.Text), scoreText);
        var divX = right - Px(14f) - MathF.Max(scoreSz.X, labelSz.X) - Px(12f);
        dl.AddLine(new Vector2(divX, top + Px(12f)), new Vector2(divX, top + h - Px(12f)), Look.U32(BooperPieces.Outline, 0.5f), Px(1.2f));

        // The sneeze button between them, charged by the meter and lit when full.
        var btnLeft = feet.X + (petPx * 0.5f) + Px(10f);
        var btnRight = divX - Px(12f);
        var btnH = Px(34f);
        var btnTop = top + ((h - btnH) * 0.5f);
        var meterFull = MeterFull;
        var tappable = meterFull && _phase == Phase.Idle && !_over && stage.InputActive;
        // Raw mouse maths like the board's own hit test, so the hand and the click never depend on which
        // ImGui window or clip rect happens to be current when the panel draws.
        var mouse = ImGui.GetIO().MousePos;
        var hovered = mouse.X >= btnLeft && mouse.X <= btnRight && mouse.Y >= btnTop && mouse.Y <= btnTop + btnH;
        var pulse = meterFull && !reduce ? 0.5f + (0.5f * MathF.Sin((float)(now * 6.0))) : 0f;
        var radius = btnH * 0.5f;
        var btnCentre = new Vector2((btnLeft + btnRight) * 0.5f, btnTop + radius);
        var grow = meterFull && !reduce ? 1f + (0.05f * pulse) : 1f;
        var tl = btnCentre - new Vector2((btnRight - btnLeft) * 0.5f * grow, radius * grow);
        var br = btnCentre + new Vector2((btnRight - btnLeft) * 0.5f * grow, radius * grow);
        _powerTl = tl;
        _powerBr = br;
        if (meterFull)
        {
            Look.Halo(dl, btnCentre, (btnRight - btnLeft) * (0.6f + (0.12f * pulse)), BooperPieces.Gold, 0.3f + (0.2f * pulse), 5);
            var warm = Vector4.Lerp(new Vector4(0.98f, 0.62f, 0.2f, 1f), BooperPieces.Gold, reduce ? 0.5f : pulse);
            dl.AddRectFilled(tl, br, Look.U32(warm), radius);
            dl.AddRectFilled(new Vector2(tl.X + (radius * 0.6f), tl.Y + Px(2f)), new Vector2(br.X - (radius * 0.6f), tl.Y + (radius * 0.7f)),
                Look.U32(new Vector4(1f, 1f, 1f, 0.3f)), radius * 0.5f);
            if (reduce)
            {
                dl.AddRect(tl, br, Look.U32(new Vector4(1f, 1f, 1f, 0.9f)), radius, ImDrawFlags.RoundCornersAll, Px(3f));
            }
            else
            {
                BooperPieces.RainbowRim(dl, tl - new Vector2(Px(1f)), br + new Vector2(Px(1f)), Px(5f), now);
            }
        }
        else
        {
            dl.AddRectFilled(tl, br, Look.U32(BooperPieces.Action, 0.18f), radius);
            var fillW = (btnRight - btnLeft) * _meterGlide;
            if (fillW > radius)
            {
                dl.AddRectFilled(tl, new Vector2(btnLeft + fillW, br.Y), Look.U32(BooperPieces.Action, 0.45f), radius);
            }
            dl.AddRect(tl, br, Look.U32(BooperPieces.Bright, 0.45f), radius, ImDrawFlags.RoundCornersAll, Px(1.4f));
        }
        var label = Loc.T("os.aetherling_booper_power");
        var labelW = ImGui.CalcTextSize(label).X;
        var boltSide = btnH * 0.62f * grow;
        var contentW = boltSide + Px(6f) + labelW;
        var contentX = btnCentre.X - (contentW * 0.5f);
        var boltTint = Look.U32(new Vector4(1f, 1f, 1f, meterFull ? 1f : 0.55f));
        if (ctx.Capabilities.Textures.Get(BooperPieces.BoltPath(stage.AssetRoot)) is { } bolt)
        {
            var boltCentre = new Vector2(contentX + (boltSide * 0.5f), btnCentre.Y);
            var wobble = meterFull && !reduce ? 0.25f * MathF.Sin((float)(now * 9.0)) : 0f;
            LumiLinkPieces.AddImageRotated(dl, bolt, boltCentre, new Vector2(boltSide * 0.5f), wobble, boltTint);
        }
        var labelX = contentX + boltSide + Px(6f);
        var labelY = btnCentre.Y - (ImGui.GetTextLineHeight() * 0.5f);
        if (meterFull && !reduce)
        {
            Look.Shine(dl, label, labelX + (labelW * 0.5f), labelY, 1f, Look.U32(BooperPieces.Text),
                Look.U32(new Vector4(1f, 1f, 1f, 1f)), now, 1.6f);
        }
        else
        {
            dl.AddText(new Vector2(labelX, labelY), Look.U32(meterFull ? BooperPieces.Text : BooperPieces.Muted), label);
        }
        // The hand follows the meter, not the phase: a full button stays a button while a pop settles,
        // and the click itself waits for Idle.
        if (hovered && meterFull && !_over)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        }
        if (hovered && tappable && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            BeginSneeze(stage, new Vector2(feet.X, feet.Y - (petPx * 0.5f)));
        }
    }

    private void DrawBoardBack(ImDrawListPtr dl, Vector2 gtl, float gridW, float gridH)
    {
        var pad = Px(6f);
        BooperPieces.Plate(dl, gtl - new Vector2(pad), gtl + new Vector2(gridW + pad, gridH + pad), Px(12f), 0.5f, 0.5f, Px(1.2f));
    }

    private void DrawPieces(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Vector2 gtl, float tile, float dt)
    {
        var now = ImGui.GetTime();
        var reduce = stage.ReduceMotion;
        var shuffleP = _phase == Phase.Shuffling ? Math.Clamp(_phaseT / ShuffleSeconds, 0f, 1f) : -1f;
        var stageP = _phase == Phase.StageUp ? Math.Clamp(_phaseT / StageUpSeconds, 0f, 1f) : -1f;
        var sneezeRing = _phase == Phase.Sneezing && _sneezeCalled && !_sneezeLanded && !reduce
            ? Math.Clamp((_phaseT - 0.35f) / (SneezeLandAt - 0.35f), 0f, 1f)
            : -1f;
        var hint = _hint;
        var pulse = 0.5f + (0.5f * MathF.Sin((float)(now * 5.0)));
        foreach (var v in _vis.Values)
        {
            if (v.Delay > 0f)
            {
                v.Delay -= dt;
                continue;
            }
            if (v.Born < 1f)
            {
                v.Born = reduce ? 1f : MathF.Min(1f, v.Born + (dt / 0.28f));
            }
            var centre = gtl + new Vector2((v.Col + 0.5f) * tile, (v.Y + 0.5f) * tile);
            var scale = v.Scale;
            var alpha = 1f;
            var tilt = 0f;
            if (v.Born < 1f)
            {
                var b = Look.EaseOut(v.Born);
                scale *= b * (1f + (0.25f * MathF.Sin(b * MathF.PI)));
                alpha = b;
            }
            if (shuffleP >= 0f && !reduce)
            {
                var t = MathF.Sin(shuffleP * MathF.PI);
                tilt = t * MathF.Tau * 0.5f;
                scale *= 1f - (0.4f * t);
            }
            if (stageP >= 0f && !reduce)
            {
                var delay = (v.Col + v.TargetRow) * 0.02f;
                var local = Math.Clamp((stageP - delay) / 0.5f, 0f, 1f);
                scale *= 1f + (0.16f * MathF.Sin(local * MathF.PI));
            }
            if (sneezeRing >= 0f)
            {
                var dist = Vector2.Distance(centre, _sneezeFrom);
                var wave = (stage.Size.Y * 1.1f * sneezeRing) - dist;
                if (wave > -tile && wave < tile * 2.5f)
                {
                    var w = 1f - MathF.Abs((wave - (tile * 0.75f)) / (tile * 1.75f));
                    w = MathF.Max(0f, w);
                    var away = Vector2.Normalize(centre - _sneezeFrom + new Vector2(0.001f, 0f));
                    centre += away * (tile * 0.22f * w);
                    tilt = w * 0.5f;
                    scale *= 1f + (0.12f * w);
                }
            }
            if (hint is not null && _phase == Phase.Idle)
            {
                var col = v.Col;
                var row = (int)MathF.Round(v.TargetRow);
                foreach (var (hc, hr) in hint)
                {
                    if (hc == col && hr == row)
                    {
                        if (reduce)
                        {
                            dl.AddCircle(centre, tile * 0.48f, Look.U32(BooperPieces.Bright, 0.7f), 28, Px(1.8f));
                        }
                        else
                        {
                            Look.Halo(dl, centre, tile * 0.7f, BooperPieces.Bright, 0.15f + (0.25f * pulse), 4);
                            scale *= 1f + (0.06f * pulse);
                        }
                        break;
                    }
                }
            }
            if (v.Scale > 1f)
            {
                v.Scale = MathF.Max(1f, v.Scale - (dt * 2.2f));
            }
            var landSquash = v.Land > 0f && !reduce ? new Vector2(1f + (0.18f * v.Land), 1f - (0.18f * v.Land)) : Vector2.One;
            BooperPieces.Lumi(ctx, dl, stage.AssetRoot, centre, tile * 1.02f * scale, v.Kind, alpha, tilt, landSquash);
        }
    }

    /// <summary>Popped Lumis lighting up in their own colour, swelling, and bursting into shards the
    /// frame they go; the points float up from the group's centre after.</summary>
    private void DrawPops(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Vector2 gtl, float tile)
    {
        var fxBottom = new Vector2(stage.Origin.X + (stage.Size.X * 0.5f), stage.Origin.Y + stage.Size.Y);
        var big = _pops.Count >= 6;
        foreach (var pop in _pops)
        {
            var p = stage.ReduceMotion ? 1f : Math.Clamp(pop.Age / PopSeconds, 0f, 1f);
            var centre = gtl + new Vector2((pop.Col + 0.5f) * tile, (pop.Row + 0.5f) * tile);
            var colour = KindColours[pop.Kind];
            if (pop.Age <= 0f || (pop.Age < 0.02f && !stage.ReduceMotion))
            {
                var at = GameScene.FxPoint(centre, fxBottom, stage.Size.Y);
                _fx.BurstRadial(ParticleKind.Shard, at, 5, colour, 4f, 95f, colorEnd: colour with { W = 0f }, sizeScale: 0.55f);
                _fx.BurstRadial(ParticleKind.Burst, at, 3, colour, 3f, 80f, colorEnd: colour with { W = 0f }, sizeScale: 0.6f);
                if (big)
                {
                    _fx.BurstRadial(ParticleKind.Sparkle, at, 3, BooperPieces.Bright, 6f, 130f, sizeScale: 0.7f);
                }
            }
            var ringIn = stage.ReduceMotion ? 1f : MathF.Min(1f, pop.Age / 0.06f);
            Look.Halo(dl, centre, tile * (0.55f + (0.3f * p)), colour, 0.3f * ringIn * (1f - p), 3);
            dl.AddCircle(centre, tile * (0.46f + (0.35f * p)), Look.U32(colour, 0.85f * ringIn * (1f - p)), 32, Px(1.6f));
            var scale = 1f + (0.25f * MathF.Sin(p * MathF.PI)) - (p * p);
            if (scale <= 0.02f)
            {
                continue;
            }
            BooperPieces.Lumi(ctx, dl, stage.AssetRoot, centre, tile * 1.02f * MathF.Max(0f, scale), pop.Kind, 1f - p, p * 1.2f, Vector2.One);
        }
        if (_pendingText is { } text && _pops.Count > 0)
        {
            _pendingText = null;
            var gold = text.Streak >= 3 || text.Size >= 9;
            _texts.Add(new FloatText(text.Centre, $"+{text.Points:N0}", gold ? BooperPieces.Gold : BooperPieces.Text,
                1f + (0.03f * Math.Min(text.Size, 20))));
            if (text.Streak >= 3)
            {
                _texts.Add(new FloatText(text.Centre + new Vector2(0f, -tile * 0.9f),
                    string.Format(Loc.T("os.aetherling_booper_streak"), text.Streak), BooperPieces.Gold, 1.15f));
            }
        }
    }

    private void DrawRings(ImDrawListPtr dl)
    {
        foreach (var ring in _rings)
        {
            var p = Look.EaseOut(Math.Clamp(ring.Age / ring.Life, 0f, 1f));
            dl.AddCircle(ring.Centre, ring.Radius * p, Look.U32(ring.Colour, 0.8f * (1f - p)), 64, ring.Thickness * (1f - (0.5f * p)));
        }
    }

    /// <summary>The rule line, swapped for the moment's news while it is fresh.</summary>
    private void DrawBottomBar(OsAppContext ctx, ImDrawListPtr dl, Vector2 origin, Vector2 size)
    {
        var left = origin.X + Px(PadX);
        var right = origin.X + size.X - Px(PadX);
        var h = Px(BottomHeight - 6f);
        var top = origin.Y + size.Y - Px(BottomHeight + 2f);
        BooperPieces.Plate(dl, new Vector2(left, top), new Vector2(right, top + h), h * 0.5f, 0.7f, 0.7f, Px(1.4f));
        var text = _banner ?? Loc.T("os.aetherling_game_booper_hint");
        var colour = _banner is null ? BooperPieces.Muted : BooperPieces.Gold;
        var scale = 0.88f;
        var w = ImGui.CalcTextSize(text).X * scale;
        var maxW = right - left - Px(20f);
        if (w > maxW)
        {
            scale *= maxW / w;
        }
        var lineH = ImGui.GetTextLineHeight() * scale;
        Look.Centred(dl, text, (left + right) * 0.5f, top + ((h - lineH) * 0.5f), Look.U32(colour), scale);
    }

    private void DrawTexts(ImDrawListPtr dl)
    {
        foreach (var t in _texts)
        {
            var p = Math.Clamp(t.Age / 0.9f, 0f, 1f);
            var at = t.At == Vector2.Zero
                ? ImGui.GetWindowPos() + (ImGui.GetWindowSize() * 0.5f)
                : t.At;
            at.Y -= p * Px(28f);
            var alpha = p < 0.7f ? 1f : 1f - ((p - 0.7f) / 0.3f);
            var size = ImGui.GetFontSize() * t.Scale * (1f + (0.3f * MathF.Sin(MathF.Min(p * 4f, 1f) * MathF.PI * 0.5f)));
            var sz = ImGui.CalcTextSize(t.Text) * (size / ImGui.GetFontSize());
            dl.AddText(ImGui.GetFont(), size, at - (sz * 0.5f) + new Vector2(1f, 1f), Look.U32(new Vector4(0f, 0f, 0f, 0.6f * alpha)), t.Text);
            dl.AddText(ImGui.GetFont(), size, at - (sz * 0.5f), Look.U32(t.Colour with { W = alpha }), t.Text);
        }
    }

    private Vis? FindVisAt(int col, int row)
    {
        foreach (var v in _vis.Values)
        {
            if (v.Col == col && (int)MathF.Round(v.TargetRow) == row)
            {
                return v;
            }
        }
        return null;
    }

    private int IdOf(Vis vis)
    {
        foreach (var (id, v) in _vis)
        {
            if (ReferenceEquals(v, vis))
            {
                return id;
            }
        }
        return -1;
    }

    /// <summary>After a shuffle or a sneeze the pieces kept their ids but changed kinds; the visuals
    /// re-read the board wholesale rather than tracking the redeal.</summary>
    private void SyncVisualsToBoard()
    {
        _vis.Clear();
        for (var c = 0; c < _board.Columns; c++)
        {
            for (var r = 0; r < _board.Rows; r++)
            {
                if (_board[c, r] is { } p)
                {
                    _vis[p.Id] = new Vis { Kind = p.Kind, Col = c, Y = r, TargetRow = r };
                }
            }
        }
    }
}
