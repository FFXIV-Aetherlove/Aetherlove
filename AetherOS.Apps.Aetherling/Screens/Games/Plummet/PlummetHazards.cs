using System;
using System.Collections.Generic;
using System.Numerics;
using AetherLove.Services.Localization;
using AetherLove.Shared.Aetherling;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.Aetherling.Screens.Games.Plummet;

/// <summary>The shaft's contents: what can appear, how it is placed ahead of the fall, how it moves,
/// what touching it does, and how it is drawn. Two classes: a bonk costs a heart, a bother only shoves,
/// slows, hides or holds. Every bonk is telegraphed by a shadow at the foot of the screen before it
/// arrives, and a ledge always leaves a gap wider than the creature.</summary>
internal sealed partial class PlummetGame
{
    private const float FirebarArmMetres = 4.5f;
    private const float FirebarFlameMetres = 0.8f;
    private const float LightningWarnSeconds = 0.7f;
    private const float LightningStrikeSeconds = 0.35f;
    private const float ShadowLeadMetres = 14f;
    private const float BalloonPopSeconds = 0.3f;

    private enum Kind
    {
        Pipes,
        SpikeBar,
        Branches,
        CrystalSpikes,
        Firebar,
        Seagull,
        FatBird,
        HotAir,
        Airship,
        Lightning,
        Gust,
        Geyser,
        Frost,
        Balloon,
        BalloonBunch,
        Rain,
        Fog,
        Waterfall,
        Bees,
        Seeds,
        Laundry,
        Kite,
        Ghost,
        Mushroom,
        Wisp,
        Steam,
        Snow,
        Crystal,
        Prism,
        Feather,
        Magnet,
    }

    private sealed class Hazard
    {
        public Kind Kind;
        public float X;
        public float Y;
        public float HalfW;
        public float HalfH;
        public float AEnd;
        public float BStart = 1f;
        public float GapX;
        public float GapHalf;
        public int Side;
        public float Vx;
        public float Phase;
        public float Spin;
        public float Timer;
        public int Variant;
        public float Age;
        public float MinClear = float.MaxValue;
        public int ClearSide;
        public bool Whooshed;
        public bool Touched;
        public bool Passed;
        public bool Inside;
        public int Consumed;
        public float PopT;
        public bool Dead;
    }

    private static bool IsBonk(Kind kind) => kind is Kind.Pipes or Kind.SpikeBar or Kind.Branches or Kind.CrystalSpikes
        or Kind.Firebar or Kind.Seagull or Kind.FatBird or Kind.HotAir or Kind.Airship or Kind.Lightning;

    private static bool IsLedge(Kind kind) => kind is Kind.Pipes or Kind.SpikeBar or Kind.Branches or Kind.CrystalSpikes;

    private static bool IsPickup(Kind kind) => kind is Kind.Crystal or Kind.Prism or Kind.Feather or Kind.Magnet;

    private static bool IsMover(Kind kind) => kind is Kind.Seagull or Kind.FatBird or Kind.Airship or Kind.Firebar
        or Kind.Ghost or Kind.Wisp or Kind.Bees or Kind.Lightning or Kind.SpikeBar;

    private float _petHalfLane = 0.063f;
    private float _lastGapX = 0.5f;
    private Kind _lastKind = Kind.Balloon;

    private Hazard AddHazard(Kind kind, float x, float y, int variant = 0, int side = 0)
    {
        var h = new Hazard { Kind = kind, X = x, Y = y, Variant = variant, Side = side, Phase = (float)_rng.NextDouble() * MathF.Tau };
        switch (kind)
        {
            case Kind.Seagull:
            case Kind.FatBird:
                h.HalfW = 0.11f;
                h.HalfH = 1.9f;
                break;
            case Kind.HotAir:
                h.HalfW = 0.22f;
                h.HalfH = 5.2f;
                break;
            case Kind.Airship:
                h.HalfW = 0.3f;
                h.HalfH = 1.9f;
                break;
            case Kind.Firebar:
                h.HalfW = 0.02f;
                h.HalfH = 0.6f;
                h.Spin = (1.5f + ((float)_rng.NextDouble() * 0.9f)) * (_rng.NextDouble() < 0.5 ? -1f : 1f);
                break;
            case Kind.Lightning:
                h.HalfW = 0.05f;
                h.HalfH = ViewMetres;
                break;
            case Kind.Gust:
                h.HalfW = 1f;
                h.HalfH = 2.5f;
                h.Side = _rng.NextDouble() < 0.5 ? -1 : 1;
                break;
            case Kind.Geyser:
                h.HalfW = 0.16f;
                h.HalfH = 8f;
                break;
            case Kind.Steam:
                h.HalfW = 0.16f;
                h.HalfH = 6.5f;
                break;
            case Kind.Frost:
                h.HalfW = 0.26f;
                h.HalfH = 3.2f;
                break;
            case Kind.Balloon:
                h.HalfW = 0.075f;
                h.HalfH = 2.2f;
                break;
            case Kind.BalloonBunch:
                h.HalfW = 0.17f;
                h.HalfH = 4.4f;
                break;
            case Kind.Rain:
            case Kind.Fog:
                h.HalfW = 1f;
                h.HalfH = 1f;
                break;
            case Kind.Waterfall:
                h.HalfW = 0.15f;
                h.HalfH = 15f;
                break;
            case Kind.Bees:
                h.HalfW = 0.12f;
                h.HalfH = 2.4f;
                break;
            case Kind.Seeds:
                h.HalfW = 0.3f;
                h.HalfH = 4.5f;
                break;
            case Kind.Laundry:
                h.HalfW = 1f;
                h.HalfH = 2.4f;
                break;
            case Kind.Kite:
                h.HalfW = 0.12f;
                h.HalfH = 3f;
                break;
            case Kind.Ghost:
                h.HalfW = 0.11f;
                h.HalfH = 2.3f;
                break;
            case Kind.Mushroom:
                h.HalfW = 0.11f;
                h.HalfH = 2.3f;
                break;
            case Kind.Wisp:
                h.HalfW = 0.07f;
                h.HalfH = 1.5f;
                break;
            case Kind.Snow:
                h.HalfW = 1f;
                h.HalfH = 10f;
                break;
            case Kind.Crystal:
            case Kind.Prism:
            case Kind.Feather:
            case Kind.Magnet:
                h.HalfW = 0.06f;
                h.HalfH = 1.5f;
                break;
        }
        _hazards.Add(h);
        return h;
    }

    private void AddPickup(Kind kind, float x, float y) => AddHazard(kind, x, y);

    /// <summary>A ledge: two pieces from the walls with one gap the creature fits through, the gap
    /// never a whole lane away from the last one.</summary>
    private Hazard AddLedge(Kind kind, float y, float depth)
    {
        var ease = Math.Clamp(depth / 2600f, 0f, 1f);
        var gapHalf = _petHalfLane * float.Lerp(2.5f, 1.75f, ease);
        var reach = 0.72f;
        var gapX = Math.Clamp(_lastGapX + ((((float)_rng.NextDouble() * 2f) - 1f) * reach), gapHalf + 0.05f, 1f - gapHalf - 0.05f);
        _lastGapX = gapX;
        var h = AddHazard(kind, gapX, y);
        h.GapX = gapX;
        h.GapHalf = gapHalf;
        h.HalfH = kind switch
        {
            Kind.Pipes => 1.2f,
            Kind.SpikeBar => 0.7f,
            _ => 1.3f,
        };
        if (kind is Kind.Branches or Kind.CrystalSpikes)
        {
            // One piece from one wall: the open side is the whole rest of the lane.
            h.Side = gapX < 0.5f ? 1 : -1;
            var length = kind == Kind.Branches ? (_rng.NextDouble() < 0.5 ? 0.58f : 0.42f) : 0.4f;
            h.Variant = length > 0.5f ? 0 : 1;
            if (h.Side < 0)
            {
                h.AEnd = MathF.Min(length, gapX - gapHalf);
                h.BStart = 1f;
            }
            else
            {
                h.AEnd = 0f;
                h.BStart = MathF.Max(1f - length, gapX + gapHalf);
            }
        }
        else
        {
            h.AEnd = gapX - gapHalf;
            h.BStart = gapX + gapHalf;
            if (kind == Kind.SpikeBar && depth > 900f && _rng.NextDouble() < 0.45)
            {
                h.Variant = 1;
                h.Spin = 0.9f + ((float)_rng.NextDouble() * 0.6f);
            }
        }
        return h;
    }

    private static float TerminalAt(float depth) => MathF.Min(GameScoring.PlummetMaxSpeed,
        GameScoring.PlummetBaseSpeed + (depth * GameScoring.PlummetSpeedPerMetre));

    private void SpawnAhead(Geometry geo)
    {
        _petHalfLane = geo.PetHalfX / PetHitFraction;
        if (_phase == Phase.Chute)
        {
            return;
        }
        var ahead = geo.CameraTop(_depth) + ViewMetres + 6f;
        while (_nextHazardY < ahead)
        {
            var y = _nextHazardY;
            var kind = SpawnPattern(y);
            var ease = Math.Clamp(y / 2400f, 0f, 1f);
            var reaction = float.Lerp(1.05f, 0.62f, ease);
            var gap = MathF.Max(9f, TerminalAt(y) * reaction * (0.9f + ((float)_rng.NextDouble() * 0.45f)));
            gap += kind switch
            {
                Kind.HotAir => 6f,
                Kind.Airship => 3f,
                Kind.Waterfall => 16f,
                Kind.Geyser => 9f,
                Kind.Steam => 7f,
                Kind.Snow => 11f,
                Kind.Seeds => 5f,
                _ => 0f,
            };
            _nextHazardY = y + gap;
        }
        while (_nextCrystalY < ahead)
        {
            SpawnCrystals(_nextCrystalY);
            _nextCrystalY += 18f + ((float)_rng.NextDouble() * 20f);
        }
        while (_nextRareY < ahead)
        {
            var band = PaletteIndex(_nextRareY);
            var kind = (_rareIndex++ % 3) switch
            {
                0 => Kind.Feather,
                1 => Kind.Magnet,
                _ => band <= 1 ? Kind.BalloonBunch : Kind.Magnet,
            };
            AddHazard(kind, 0.2f + ((float)_rng.NextDouble() * 0.6f), _nextRareY);
            _nextRareY += 200f + ((float)_rng.NextDouble() * 120f);
        }
    }

    /// <summary>One thing placed at a depth, picked from that palette's own table. Bonks are outnumbered
    /// by bothers about one to two, and the same kind never comes twice running.</summary>
    private Kind SpawnPattern(float y)
    {
        var band = PaletteIndex(y);
        Span<(Kind Kind, float Weight)> table = band switch
        {
            0 =>
            [
                (Kind.Pipes, 5f), (Kind.Seagull, 4f), (Kind.Balloon, 4f), (Kind.Gust, 3f), (Kind.Geyser, 2f),
                (Kind.HotAir, y > 120f ? 2f : 0f), (Kind.FatBird, y > 200f ? 2f : 0f), (Kind.Rain, y > 150f ? 1.5f : 0f),
            ],
            1 =>
            [
                (Kind.Pipes, 4f), (Kind.SpikeBar, 3f), (Kind.Seagull, 3f), (Kind.Airship, 3f), (Kind.Lightning, 2.5f),
                (Kind.Fog, 1.5f), (Kind.Gust, 3f), (Kind.Geyser, 2f), (Kind.Balloon, 2f), (Kind.HotAir, 1.5f), (Kind.Snow, 1.5f),
            ],
            2 =>
            [
                (Kind.Branches, 5f), (Kind.Pipes, 2f), (Kind.SpikeBar, 2f), (Kind.Firebar, 3f), (Kind.Bees, 2.5f),
                (Kind.Laundry, 2.5f), (Kind.Kite, 2f), (Kind.Mushroom, 3f), (Kind.Seeds, 2.5f), (Kind.FatBird, 2f),
                (Kind.Ghost, 1.5f),
            ],
            3 =>
            [
                (Kind.CrystalSpikes, 5f), (Kind.SpikeBar, 3f), (Kind.Firebar, 3f), (Kind.Waterfall, 3f), (Kind.Frost, 3f),
                (Kind.Ghost, 2f), (Kind.Mushroom, 2f), (Kind.Snow, 1f), (Kind.Geyser, 1f), (Kind.Wisp, 1f),
            ],
            _ =>
            [
                (Kind.CrystalSpikes, 4f), (Kind.Firebar, 4f), (Kind.SpikeBar, 4f), (Kind.Lightning, 3f), (Kind.Wisp, 3f),
                (Kind.Steam, 3f), (Kind.Ghost, 2f), (Kind.Frost, 2f), (Kind.Airship, 1f),
            ],
        };
        var total = 0f;
        foreach (var entry in table)
        {
            if (entry.Kind != _lastKind)
            {
                total += entry.Weight;
            }
        }
        var roll = (float)_rng.NextDouble() * total;
        var kind = table[0].Kind;
        foreach (var entry in table)
        {
            if (entry.Kind == _lastKind)
            {
                continue;
            }
            roll -= entry.Weight;
            if (roll <= 0f)
            {
                kind = entry.Kind;
                break;
            }
        }
        _lastKind = kind;
        Place(kind, y);
        return kind;
    }

    private void Place(Kind kind, float y)
    {
        var free = 0.15f + ((float)_rng.NextDouble() * 0.7f);
        var ease = Math.Clamp(y / 2400f, 0f, 1f);
        switch (kind)
        {
            case Kind.Pipes:
            case Kind.SpikeBar:
            case Kind.Branches:
            case Kind.CrystalSpikes:
                AddLedge(kind, y, y);
                break;
            case Kind.Seagull:
            case Kind.FatBird:
            case Kind.Airship:
            {
                var fromLeft = _rng.NextDouble() < 0.5;
                var h = AddHazard(kind, fromLeft ? -0.2f : 1.2f, y);
                var speed = kind == Kind.Airship ? 0.32f + (ease * 0.1f) : 0.6f + (ease * 0.35f) + ((float)_rng.NextDouble() * 0.2f);
                h.Vx = fromLeft ? speed : -speed;
                break;
            }
            case Kind.HotAir:
                AddHazard(kind, 0.42f + ((float)_rng.NextDouble() * 0.16f), y);
                break;
            case Kind.Firebar:
                AddHazard(kind, 0.28f + ((float)_rng.NextDouble() * 0.44f), y);
                break;
            case Kind.Lightning:
                AddHazard(kind, 0.1f + ((float)_rng.NextDouble() * 0.8f), y);
                break;
            case Kind.Gust:
            case Kind.Rain:
            case Kind.Fog:
            case Kind.Snow:
            case Kind.Laundry:
                AddHazard(kind, 0.5f, y);
                break;
            case Kind.Mushroom:
            {
                var side = _rng.NextDouble() < 0.5 ? -1 : 1;
                AddHazard(kind, side < 0 ? 0.07f : 0.93f, y, _rng.Next(2), side);
                break;
            }
            case Kind.Balloon:
                AddHazard(kind, free, y, _rng.Next(3));
                break;
            case Kind.Waterfall:
                AddHazard(kind, 0.22f + ((float)_rng.NextDouble() * 0.56f), y);
                break;
            case Kind.Ghost:
            case Kind.Wisp:
            {
                var h = AddHazard(kind, free, y);
                h.Vx = 0.12f + ((float)_rng.NextDouble() * 0.1f);
                break;
            }
            default:
                AddHazard(kind, free, y, _rng.Next(2));
                break;
        }
    }

    /// <summary>A short line of crystals, slanted, that runs through a nearby ledge's gap when there is
    /// one: the greed line is laid through the danger, never around it.</summary>
    private void SpawnCrystals(float y)
    {
        var count = 3 + _rng.Next(3);
        var x = 0.2f + ((float)_rng.NextDouble() * 0.6f);
        foreach (var h in _hazards)
        {
            if (IsLedge(h.Kind) && MathF.Abs(h.Y - y) < 7f)
            {
                x = h.GapX;
                break;
            }
        }
        var slant = (((float)_rng.NextDouble() * 2f) - 1f) * 0.06f;
        var prism = _rng.NextDouble() < 0.18 ? _rng.Next(count) : -1;
        for (var i = 0; i < count; i++)
        {
            var cx = Math.Clamp(x + (slant * i), 0.06f, 0.94f);
            AddPickup(i == prism ? Kind.Prism : Kind.Crystal, cx, y + (i * 2.6f));
        }
    }

    private void UpdateHazards(GameStage stage, Geometry geo, float dt)
    {
        var camTop = geo.CameraTop(_depth);
        var visibleFrom = camTop + ViewMetres + 4f;
        var frozen = Frozen;
        for (var i = _hazards.Count - 1; i >= 0; i--)
        {
            var h = _hazards[i];
            if (h.Dead || h.Y < camTop - 24f)
            {
                _hazards.RemoveAt(i);
                continue;
            }
            if (h.PopT > 0f)
            {
                h.PopT -= dt;
                if (h.PopT <= 0f)
                {
                    h.Dead = true;
                }
                continue;
            }
            if (h.Y > visibleFrom)
            {
                continue;
            }
            h.Age += dt;
            if (frozen && IsMover(h.Kind))
            {
                continue;
            }
            switch (h.Kind)
            {
                case Kind.Seagull:
                case Kind.FatBird:
                case Kind.Airship:
                    h.X += h.Vx * dt;
                    if (MathF.Abs(h.X - 0.5f) > 0.85f)
                    {
                        _hazards.RemoveAt(i);
                    }
                    break;
                case Kind.Firebar:
                    h.Phase += h.Spin * dt;
                    break;
                case Kind.SpikeBar when h.Variant == 1:
                {
                    var wobble = MathF.Sin(h.Age * h.Spin) * 0.16f;
                    var gapX = Math.Clamp(h.GapX + wobble, h.GapHalf + 0.05f, 1f - h.GapHalf - 0.05f);
                    h.AEnd = gapX - h.GapHalf;
                    h.BStart = gapX + h.GapHalf;
                    break;
                }
                case Kind.Lightning:
                    h.Timer += dt;
                    if (h.Timer > LightningWarnSeconds + LightningStrikeSeconds + 0.3f)
                    {
                        h.Dead = true;
                    }
                    break;
                case Kind.Ghost:
                case Kind.Wisp:
                    h.X = Math.Clamp(h.X + (MathF.Sin(h.Age * 1.4f + h.Phase) * h.Vx * dt), 0.06f, 0.94f);
                    break;
                case Kind.Mushroom:
                    h.Timer = MathF.Max(0f, h.Timer - dt);
                    break;
                case Kind.Bees when h.Touched:
                    h.X += (_x - h.X) * MathF.Min(1f, dt * 4f);
                    h.Y = _depth - (geo.PetPx * 0.5f / geo.PxPerMetre) - 2.2f;
                    if (_bees <= 0f)
                    {
                        h.Dead = true;
                    }
                    break;
                case Kind.Crystal:
                case Kind.Prism:
                    if (_magnet > 0f)
                    {
                        var cy = _depth - (geo.PetPx * 0.5f / geo.PxPerMetre);
                        if (MathF.Abs(h.X - _x) < 0.4f && MathF.Abs(h.Y - cy) < 9f)
                        {
                            h.X += (_x - h.X) * MathF.Min(1f, dt * 7f);
                            h.Y += (cy - h.Y) * MathF.Min(1f, dt * 7f);
                        }
                    }
                    break;
            }
        }
    }

    private void Collide(GameStage stage, Geometry geo)
    {
        var cy = _depth - (geo.PetPx * 0.5f / geo.PxPerMetre);
        var petLeft = _x - geo.PetHalfX;
        var petRight = _x + geo.PetHalfX;
        var marginLane = Px(WhooshMarginDesignPx) / geo.LaneWidth;
        var phasing = Phasing;
        _inGeyser = false;
        _inWaterfall = false;
        _inSnow = false;
        var bonked = false;

        foreach (var h in _hazards)
        {
            if (h.Dead || h.PopT > 0f)
            {
                continue;
            }
            var dy = h.Y - cy;
            var vertical = MathF.Abs(dy) < h.HalfH + geo.PetHalfM;
            var near = MathF.Abs(dy) < h.HalfH + geo.PetHalfM + (marginLane * geo.LaneWidth / geo.PxPerMetre);

            if (IsBonk(h.Kind))
            {
                if (!h.Passed && dy < -(h.HalfH + geo.PetHalfM + 0.5f))
                {
                    h.Passed = true;
                    if (!h.Touched && !h.Whooshed && h.MinClear <= marginLane && !phasing)
                    {
                        h.Whooshed = true;
                        Whoosh(stage, geo, h.ClearSide);
                    }
                }
                if (h.Passed)
                {
                    continue;
                }
                var hit = false;
                var clear = float.MaxValue;
                var side = 0;
                switch (h.Kind)
                {
                    case Kind.Pipes:
                    case Kind.SpikeBar:
                    case Kind.Branches:
                    case Kind.CrystalSpikes:
                        if (vertical)
                        {
                            hit = petLeft < h.AEnd || petRight > h.BStart;
                            var toA = h.AEnd > 0f ? petLeft - h.AEnd : float.MaxValue;
                            var toB = h.BStart < 1f ? h.BStart - petRight : float.MaxValue;
                            clear = MathF.Min(toA, toB);
                            side = toA < toB ? -1 : 1;
                        }
                        break;
                    case Kind.Firebar:
                    {
                        var pivot = new Vector2(geo.ScreenX(h.X), geo.ScreenY(_depth, h.Y));
                        var pet = new Vector2(geo.ScreenX(_x), geo.ScreenY(_depth, cy));
                        var petR = geo.PetHalfX * geo.LaneWidth;
                        var flameR = FirebarFlameMetres * geo.PxPerMetre;
                        var armPx = FirebarArmMetres * geo.PxPerMetre;
                        var best = float.MaxValue;
                        for (var arm = 0; arm < 4; arm++)
                        {
                            var a = h.Phase + (arm * MathF.PI * 0.5f);
                            var tip = pivot + (new Vector2(MathF.Cos(a), MathF.Sin(a)) * armPx);
                            best = MathF.Min(best, SegmentDistance(pet, pivot, tip));
                        }
                        var d = best - petR - flameR;
                        hit = d < 0f;
                        clear = d / geo.LaneWidth;
                        side = pet.X < pivot.X ? 1 : -1;
                        break;
                    }
                    case Kind.Lightning:
                    {
                        var striking = h.Timer > LightningWarnSeconds && h.Timer < LightningWarnSeconds + LightningStrikeSeconds;
                        if (striking)
                        {
                            var d = MathF.Abs(h.X - _x) - h.HalfW - geo.PetHalfX;
                            hit = d < 0f;
                            clear = d;
                            side = h.X > _x ? 1 : -1;
                        }
                        break;
                    }
                    default:
                        if (vertical)
                        {
                            var shrink = h.Kind is Kind.HotAir or Kind.Airship ? 0.88f : 0.8f;
                            var d = MathF.Abs(h.X - _x) - (h.HalfW * shrink) - geo.PetHalfX;
                            hit = d < 0f;
                            clear = d;
                            side = h.X > _x ? 1 : -1;
                        }
                        break;
                }
                if (near && clear < h.MinClear)
                {
                    h.MinClear = clear;
                    h.ClearSide = side;
                }
                if (hit && !phasing && !h.Touched)
                {
                    h.Touched = true;
                    if (!bonked)
                    {
                        bonked = true;
                        Bonk(stage, geo);
                    }
                }
                continue;
            }

            if (!vertical)
            {
                h.Inside = false;
                continue;
            }
            var overlap = h.HalfW >= 1f || MathF.Abs(h.X - _x) < h.HalfW + geo.PetHalfX;
            if (!overlap)
            {
                h.Inside = false;
                continue;
            }
            if (IsPickup(h.Kind))
            {
                var reach = h.Kind == Kind.Crystal || h.Kind == Kind.Prism ? 1.4f : 1.1f;
                if (MathF.Abs(h.X - _x) < (h.HalfW * reach) + geo.PetHalfX)
                {
                    h.Dead = true;
                    Collect(stage, geo, h);
                }
                continue;
            }
            if (phasing)
            {
                continue;
            }
            var entered = !h.Inside;
            h.Inside = true;
            switch (h.Kind)
            {
                case Kind.Gust:
                    _gustPush = h.Side * 1.3f;
                    break;
                case Kind.Geyser:
                case Kind.Steam:
                    _inGeyser = true;
                    if (entered)
                    {
                        Bother();
                    }
                    break;
                case Kind.Waterfall:
                    _inWaterfall = true;
                    break;
                case Kind.Snow:
                    _inSnow = true;
                    break;
                case Kind.Frost:
                    if (entered)
                    {
                        _frost = 2f;
                        stage.Sound(GameSound.Tick);
                    }
                    break;
                case Kind.Rain:
                    if (entered)
                    {
                        _rain = 3f;
                    }
                    break;
                case Kind.Fog:
                    if (entered)
                    {
                        _fog = 3f;
                    }
                    break;
                case Kind.Balloon:
                    h.PopT = BalloonPopSeconds;
                    _shove += (_x < h.X ? -1f : 1f) * 0.5f;
                    Bother();
                    stage.Sound(GameSound.Pop);
                    break;
                case Kind.BalloonBunch:
                    h.Dead = true;
                    _bunch = 2f;
                    Bother();
                    stage.Sound(GameSound.Jump);
                    break;
                case Kind.Bees:
                    if (!h.Touched)
                    {
                        h.Touched = true;
                        _bees = 3f;
                        Bother();
                        stage.Sound(GameSound.Bad);
                    }
                    break;
                case Kind.Seeds:
                {
                    var seedHit = SeedHit(h, cy, geo);
                    if (seedHit >= 0)
                    {
                        h.Consumed |= 1 << seedHit;
                        _slowT = 0.4f;
                        _slowMul = 0.75f;
                    }
                    break;
                }
                case Kind.Laundry:
                {
                    var garment = GarmentHit(h, geo);
                    if (garment >= 0)
                    {
                        h.Consumed |= 1 << garment;
                        _slowT = 1f;
                        _slowMul = 0.6f;
                        if (garment == 0)
                        {
                            _shirt = 1f;
                        }
                        Bother();
                        stage.Sound(GameSound.Thud);
                    }
                    break;
                }
                case Kind.Kite:
                    if (!h.Touched)
                    {
                        h.Touched = true;
                        h.Dead = true;
                        _kite = 1.5f;
                        _wiggles = 0;
                        _lastDir = 0;
                        Bother();
                        stage.Sound(GameSound.Swap);
                    }
                    break;
                case Kind.Ghost:
                    if (!h.Touched)
                    {
                        h.Touched = true;
                        h.Variant = 1;
                        _blush = 1f;
                        Bother();
                        stage.Sound(GameSound.Bad);
                        _texts.Add(new FloatText(HazardScreen(geo, h) - new Vector2(0f, Px(20f)),
                            Loc.T("os.aetherling_plummet_boo"), Look.CrystalPale, 0.95f));
                    }
                    break;
                case Kind.Wisp:
                    if (!h.Touched)
                    {
                        h.Touched = true;
                        Bother();
                    }
                    break;
                case Kind.Mushroom:
                    if (entered)
                    {
                        _shove = -h.Side * 1.8f;
                        h.Timer = 0.3f;
                        Bother();
                        stage.Sound(GameSound.Jump);
                    }
                    break;
            }
        }
    }

    private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var len = ab.LengthSquared();
        var t = len <= 0.0001f ? 0f : Math.Clamp(Vector2.Dot(p - a, ab) / len, 0f, 1f);
        return Vector2.Distance(p, a + (ab * t));
    }

    /// <summary>Where a seed cluster's seeds sit, in lane and metre offsets from its centre; the same
    /// layout for the hit test and the draw.</summary>
    private static (float Dx, float Dy) SeedOffset(Hazard h, int index)
    {
        var a = h.Phase + (index * 2.4f);
        var r = 0.35f + (0.65f * ((index * 0.37f) % 1f));
        return (MathF.Cos(a) * h.HalfW * r, MathF.Sin(a) * h.HalfH * r);
    }

    private const int SeedCount = 8;

    private int SeedHit(Hazard h, float cy, Geometry geo)
    {
        for (var i = 0; i < SeedCount; i++)
        {
            if ((h.Consumed & (1 << i)) != 0)
            {
                continue;
            }
            var (dx, dy) = SeedOffset(h, i);
            if (MathF.Abs(h.X + dx - _x) < 0.035f + geo.PetHalfX && MathF.Abs(h.Y + dy - cy) < 0.8f + geo.PetHalfM)
            {
                return i;
            }
        }
        return -1;
    }

    private static readonly float[] GarmentSlots = [0.22f, 0.5f, 0.78f];

    private static float GarmentX(Hazard h, int index) =>
        GarmentSlots[index] + (MathF.Sin(h.Phase + (index * 1.7f)) * 0.06f);

    private int GarmentHit(Hazard h, Geometry geo)
    {
        for (var i = 0; i < GarmentSlots.Length; i++)
        {
            if ((h.Consumed & (1 << i)) != 0)
            {
                continue;
            }
            if (MathF.Abs(GarmentX(h, i) - _x) < 0.1f + geo.PetHalfX)
            {
                return i;
            }
        }
        return -1;
    }

    private void DrawBackdrop(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Geometry geo)
    {
        var camTop = geo.CameraTop(_depth);
        var (index, next, blend) = PaletteBlend(_depth);
        var reduce = stage.ReduceMotion;
        DrawPalette(ctx, dl, stage, camTop, index, 1f, reduce);
        if (blend > 0f)
        {
            DrawPalette(ctx, dl, stage, camTop, next, blend, reduce);
        }
    }

    /// <summary>The palette in force and how far the next one has faded in over it.</summary>
    private static (int Index, int Next, float Blend) PaletteBlend(float depth)
    {
        var index = PaletteIndex(depth);
        var next = Math.Min(index + 1, PlummetPieces.Palettes.Length - 1);
        if (next == index)
        {
            return (index, next, 0f);
        }
        var boundary = PlummetPieces.PaletteStartMetres[next];
        var from = boundary - PlummetPieces.PaletteFadeMetres;
        if (depth < from)
        {
            return (index, next, 0f);
        }
        var blend = Look.EaseInOut((depth - from) / (PlummetPieces.PaletteFadeMetres * 2f));
        return (index, next, blend);
    }

    private void DrawPalette(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, float camTop, int index, float alpha, bool reduce)
    {
        var name = PlummetPieces.Palettes[index];
        var left = stage.Origin.X;
        var width = stage.Size.X;
        var scroll = camTop * (stage.Size.Y / ViewMetres);
        if (!PlummetPieces.Layer(ctx, dl, stage.AssetRoot, $"bg_{name}_far", left, width, stage.Origin.Y, stage.Size.Y,
            reduce ? 0f : scroll * PlummetPieces.FarFactor, alpha))
        {
            var top = PlummetPieces.PaletteTop[index] with { W = alpha };
            var bottom = PlummetPieces.PaletteBottom[index] with { W = alpha };
            var t = Look.U32(top);
            var b = Look.U32(bottom);
            dl.AddRectFilledMultiColor(stage.Origin, stage.Origin + stage.Size, t, t, b, b);
        }
        PlummetPieces.Layer(ctx, dl, stage.AssetRoot, $"bg_{name}_mid", left, width, stage.Origin.Y, stage.Size.Y,
            reduce ? 0f : scroll * PlummetPieces.MidFactor, alpha);
        if (!reduce)
        {
            PlummetPieces.Layer(ctx, dl, stage.AssetRoot, $"bg_{name}_near", left, width, stage.Origin.Y, stage.Size.Y,
                scroll * PlummetPieces.NearFactor, alpha);
        }
    }

    private void DrawWalls(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Geometry geo)
    {
        var camTop = geo.CameraTop(_depth);
        var (index, next, blend) = PaletteBlend(_depth);
        var scroll = camTop * geo.PxPerMetre;
        var wallW = stage.Size.X * PlummetPieces.WallWidthFraction;
        var drawn = DrawWallPair(ctx, dl, stage, PlummetPieces.Palettes[index], wallW, scroll, 1f);
        if (blend > 0f)
        {
            drawn |= DrawWallPair(ctx, dl, stage, PlummetPieces.Palettes[next], wallW, scroll, blend);
        }
        if (!drawn)
        {
            var rock = Look.U32(PlummetPieces.Stone, 0.9f);
            var inset = stage.Size.X * LaneInset * 0.6f;
            dl.AddRectFilled(stage.Origin, new Vector2(stage.Origin.X + inset, stage.Origin.Y + stage.Size.Y), rock);
            dl.AddRectFilled(new Vector2(stage.Origin.X + stage.Size.X - inset, stage.Origin.Y), stage.Origin + stage.Size, rock);
        }
    }

    private static bool DrawWallPair(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, string palette, float wallW,
        float scroll, float alpha)
    {
        var height = stage.Size.Y;
        var tileH = stage.Size.X * 2f;
        var leftDrawn = WallLayer(ctx, dl, stage, $"bg_{palette}_wall_left", stage.Origin.X, wallW, tileH, scroll, alpha);
        var rightDrawn = WallLayer(ctx, dl, stage, $"bg_{palette}_wall_right", stage.Origin.X + stage.Size.X - wallW, wallW,
            tileH, scroll, alpha);
        return leftDrawn && rightDrawn && height > 0f;
    }

    /// <summary>A wall strip is 200 by 1856, so its tile is as tall as the background's, not twice its own width.</summary>
    private static bool WallLayer(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, string name, float left, float width,
        float tileH, float scroll, float alpha)
    {
        var path = PlummetPieces.Path(stage.AssetRoot, name);
        if (ctx.Capabilities.Textures.Get(path) is not { } handle)
        {
            return false;
        }
        var phase = scroll % tileH;
        if (phase < 0f)
        {
            phase += tileH;
        }
        var colour = Look.U32(new Vector4(1f, 1f, 1f, alpha));
        for (var y = stage.Origin.Y - phase; y < stage.Origin.Y + stage.Size.Y; y += tileH)
        {
            dl.AddImage(handle, new Vector2(left, y), new Vector2(left + width, y + tileH), Vector2.Zero, Vector2.One, colour);
        }
        return true;
    }

    private void DrawBridges(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Geometry geo)
    {
        var tileH = stage.Size.X * 2f;
        for (var i = 1; i < PlummetPieces.Palettes.Length; i++)
        {
            var centreY = geo.ScreenY(_depth, PlummetPieces.PaletteStartMetres[i]);
            if (centreY < stage.Origin.Y - tileH || centreY > stage.Origin.Y + stage.Size.Y + tileH)
            {
                continue;
            }
            PlummetPieces.Strip(ctx, dl, stage.AssetRoot, $"bridge_{PlummetPieces.Palettes[i - 1]}_{PlummetPieces.Palettes[i]}",
                stage.Origin.X, stage.Size.X, centreY, 1f);
        }
    }

    /// <summary>The shadow every bonk casts at the foot of the screen before it arrives: the one thing
    /// that keeps the fall fair once it is fast.</summary>
    private void DrawShadows(ImDrawListPtr dl, GameStage stage, Geometry geo)
    {
        var camTop = geo.CameraTop(_depth);
        var bottom = camTop + ViewMetres;
        var y = stage.Origin.Y + stage.Size.Y - Px(7f);
        var thickness = Px(5f);
        foreach (var h in _hazards)
        {
            if (!IsBonk(h.Kind) || h.Dead || h.Y - h.HalfH < bottom || h.Y - h.HalfH > bottom + ShadowLeadMetres)
            {
                continue;
            }
            var alpha = (1f - ((h.Y - h.HalfH - bottom) / ShadowLeadMetres)) * 0.55f;
            var colour = Look.U32(new Vector4(0.05f, 0.04f, 0.1f, alpha));
            switch (h.Kind)
            {
                case Kind.Pipes:
                case Kind.SpikeBar:
                case Kind.Branches:
                case Kind.CrystalSpikes:
                    if (h.AEnd > 0f)
                    {
                        Shadow(dl, geo.LaneLeft - Px(10f), geo.ScreenX(h.AEnd), y, thickness, colour);
                    }
                    if (h.BStart < 1f)
                    {
                        Shadow(dl, geo.ScreenX(h.BStart), geo.LaneLeft + geo.LaneWidth + Px(10f), y, thickness, colour);
                    }
                    break;
                case Kind.Firebar:
                {
                    var arm = FirebarArmMetres * geo.PxPerMetre;
                    Shadow(dl, geo.ScreenX(h.X) - arm, geo.ScreenX(h.X) + arm, y, thickness, colour);
                    break;
                }
                case Kind.Lightning:
                    Shadow(dl, geo.ScreenX(h.X - h.HalfW), geo.ScreenX(h.X + h.HalfW), y, thickness, colour);
                    break;
                case Kind.Seagull:
                case Kind.FatBird:
                case Kind.Airship:
                {
                    // A crosser is not yet where it will be, so its shadow runs the way it is going.
                    var from = h.Vx > 0f ? geo.LaneLeft : geo.ScreenX(0.5f);
                    var to = h.Vx > 0f ? geo.ScreenX(0.5f) : geo.LaneLeft + geo.LaneWidth;
                    Shadow(dl, from, to, y, thickness * 0.7f, colour);
                    break;
                }
                default:
                    Shadow(dl, geo.ScreenX(h.X - h.HalfW), geo.ScreenX(h.X + h.HalfW), y, thickness, colour);
                    break;
            }
        }
    }

    private static void Shadow(ImDrawListPtr dl, float left, float right, float y, float thickness, uint colour)
    {
        if (right - left < 2f)
        {
            return;
        }
        dl.AddRectFilled(new Vector2(left, y - thickness), new Vector2(right, y + thickness), colour, thickness);
    }

    private void DrawHazards(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Geometry geo, bool behind)
    {
        var shake = Shake(stage);
        var time = ImGui.GetTime();
        var top = stage.Origin.Y - Px(80f);
        var bottom = stage.Origin.Y + stage.Size.Y + Px(80f);
        var frozen = Frozen;
        foreach (var h in _hazards)
        {
            if (h.Dead)
            {
                continue;
            }
            var front = h.Kind is Kind.Bees or Kind.Seeds or Kind.Snow;
            if (front == behind)
            {
                continue;
            }
            var centre = new Vector2(geo.ScreenX(h.X), geo.ScreenY(_depth, h.Y)) + shake;
            var reach = h.HalfH * geo.PxPerMetre;
            if (centre.Y + reach < top || centre.Y - reach > bottom)
            {
                continue;
            }
            var hPx = h.HalfH * 2f * geo.PxPerMetre;
            var wPx = h.HalfW * 2f * geo.LaneWidth;
            var alpha = Phasing && !IsPickup(h.Kind) ? 0.55f : 1f;
            switch (h.Kind)
            {
                case Kind.Pipes:
                    DrawPipes(ctx, dl, stage, geo, h, centre.Y, hPx, alpha);
                    break;
                case Kind.SpikeBar:
                    DrawSpikeBar(ctx, dl, stage, geo, h, centre.Y, hPx, alpha);
                    break;
                case Kind.Branches:
                    DrawWallPiece(ctx, dl, stage, geo, h, centre.Y, h.Variant == 0 ? "branch" : "branch_short", "", PlummetPieces.Wood, alpha);
                    break;
                case Kind.CrystalSpikes:
                    DrawWallPiece(ctx, dl, stage, geo, h, centre.Y, "crystalspike", h.Variant == 0 ? "_a" : "_b", PlummetPieces.Glow, alpha);
                    break;
                case Kind.Firebar:
                    DrawFirebar(ctx, dl, stage, geo, h, centre, time, alpha);
                    break;
                case Kind.Seagull:
                case Kind.FatBird:
                {
                    var frame = stage.ReduceMotion || frozen ? 0 : (int)(h.Age * 9f) % 3;
                    var bob = stage.ReduceMotion ? 0f : MathF.Sin(h.Age * 5f + h.Phase) * hPx * 0.08f;
                    var name = h.Kind == Kind.Seagull ? "seagull" : "fatbird";
                    var at = centre + new Vector2(0f, bob);
                    if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, $"{name}_{frame}", at, hPx * 1.15f, alpha: alpha, flipX: h.Vx < 0f)
                        && !PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, $"{name}_0", at, hPx * 1.15f, alpha: alpha, flipX: h.Vx < 0f))
                    {
                        dl.AddCircleFilled(at, hPx * 0.42f, Look.U32(h.Kind == Kind.Seagull ? PlummetPieces.Cloud : Look.Spark, alpha), 22);
                    }
                    break;
                }
                case Kind.HotAir:
                {
                    var bob = stage.ReduceMotion ? 0f : MathF.Sin((float)time * 1.1f + h.Phase) * hPx * 0.02f;
                    var at = centre + new Vector2(0f, bob);
                    if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "hotair", at, hPx * 1.08f, alpha: alpha))
                    {
                        dl.AddCircleFilled(at - new Vector2(0f, hPx * 0.2f), wPx * 0.5f, Look.U32(PlummetPieces.Heart, alpha), 32);
                        PlummetPieces.Block(dl, at + new Vector2(0f, hPx * 0.38f), new Vector2(wPx * 0.2f, hPx * 0.1f), PlummetPieces.Wood, alpha);
                    }
                    break;
                }
                case Kind.Airship:
                {
                    var flip = h.Vx < 0f;
                    if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "airship", centre, hPx * 1.4f, wPx * 1.05f, alpha, flip))
                    {
                        PlummetPieces.Block(dl, centre, new Vector2(wPx * 0.5f, hPx * 0.5f), PlummetPieces.Stone, alpha, hPx * 0.4f);
                    }
                    var propAt = centre + new Vector2((flip ? 1f : -1f) * wPx * 0.5f, 0f);
                    var frame = stage.ReduceMotion || frozen ? 0 : (int)(time * 16) % 2;
                    PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, $"airship_prop_{frame}", propAt, hPx * 0.5f, alpha: alpha, flipX: flip);
                    break;
                }
                case Kind.Lightning:
                    DrawLightning(ctx, dl, stage, geo, h, centre.X, time, alpha);
                    break;
                case Kind.Gust:
                {
                    var streakW = geo.LaneWidth * 0.42f;
                    var slide = stage.ReduceMotion ? 0f : (float)((time * h.Side * geo.LaneWidth * 0.9) % (streakW * 1.1f));
                    for (var i = -1; i <= 2; i++)
                    {
                        var x = geo.LaneLeft + (i * streakW * 1.1f) + slide;
                        var yy = centre.Y + ((i % 2 == 0 ? -1f : 1f) * hPx * 0.18f);
                        if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "gust_streak", new Vector2(x, yy), hPx * 0.42f, streakW,
                            0.8f * alpha, h.Side < 0))
                        {
                            dl.AddLine(new Vector2(x - (streakW * 0.4f), yy), new Vector2(x + (streakW * 0.4f), yy),
                                Look.U32(Look.CrystalPale, 0.5f * alpha), Px(2f));
                        }
                    }
                    break;
                }
                case Kind.Geyser:
                case Kind.Steam:
                {
                    var frame = stage.ReduceMotion ? 0 : (int)(time * 7 + h.Phase) % 3;
                    var name = h.Kind == Kind.Geyser ? "geyser" : "steam";
                    if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, $"{name}_{frame}", centre, hPx, alpha: 0.9f * alpha)
                        && !PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, $"{name}_0", centre, hPx, alpha: 0.9f * alpha))
                    {
                        PlummetPieces.Block(dl, centre, new Vector2(wPx * 0.5f, hPx * 0.5f), PlummetPieces.Cloud, 0.5f * alpha);
                    }
                    break;
                }
                case Kind.Frost:
                    if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "frostcloud", centre, hPx, alpha: 0.95f * alpha))
                    {
                        PlummetPieces.Block(dl, centre, new Vector2(wPx * 0.5f, hPx * 0.5f), PlummetPieces.Sky, 0.7f * alpha);
                    }
                    break;
                case Kind.Balloon:
                {
                    var sway = stage.ReduceMotion ? 0f : MathF.Sin((float)time * 1.6f + h.Phase) * 0.12f;
                    if (h.PopT > 0f)
                    {
                        var p = h.PopT / BalloonPopSeconds;
                        if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "balloon_pop", centre, hPx, alpha: p * alpha))
                        {
                            dl.AddCircle(centre, hPx * 0.3f * (2f - p), Look.U32(Look.CrystalPale, p), 20, Px(2f));
                        }
                        break;
                    }
                    if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, $"balloon_{h.Variant}", centre, hPx, alpha: alpha, angle: sway))
                    {
                        Vector4[] colours = [PlummetPieces.Heart, Look.Spark, PlummetPieces.Sky];
                        dl.AddCircleFilled(centre - new Vector2(0f, hPx * 0.2f), wPx * 0.5f, Look.U32(colours[h.Variant % 3], alpha), 24);
                        dl.AddLine(centre, centre + new Vector2(0f, hPx * 0.45f), Look.U32(Look.CrystalPale, 0.7f * alpha), 1.2f);
                    }
                    break;
                }
                case Kind.BalloonBunch:
                    if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "balloon_bunch", centre, hPx, alpha: alpha))
                    {
                        for (var i = 0; i < 3; i++)
                        {
                            dl.AddCircleFilled(centre + new Vector2((i - 1) * wPx * 0.3f, -hPx * 0.2f), wPx * 0.24f,
                                Look.U32(new Vector4(1f, 0.5f + (i * 0.2f), 0.55f, 0.9f * alpha)), 18);
                        }
                    }
                    break;
                case Kind.Rain:
                case Kind.Fog:
                {
                    var band = h.Kind == Kind.Rain ? new Vector4(0.45f, 0.55f, 0.75f, 1f) : PlummetPieces.Cloud;
                    dl.AddRectFilled(new Vector2(geo.LaneLeft, centre.Y - (hPx * 0.5f)), new Vector2(geo.LaneLeft + geo.LaneWidth, centre.Y + (hPx * 0.5f)),
                        Look.U32(band, 0.18f * alpha), hPx * 0.5f);
                    break;
                }
                case Kind.Waterfall:
                {
                    var tl = new Vector2(centre.X - (wPx * 0.5f), centre.Y - (hPx * 0.5f));
                    var br = new Vector2(centre.X + (wPx * 0.5f), centre.Y + (hPx * 0.5f));
                    var scroll = stage.ReduceMotion ? 0f : (float)(time * geo.PxPerMetre * 30.0);
                    if (!PlummetPieces.Column(ctx, dl, stage.AssetRoot, "waterfall_tile", tl, br, scroll, 0.9f * alpha))
                    {
                        dl.AddRectFilled(tl, br, Look.U32(PlummetPieces.Sky, 0.45f * alpha));
                    }
                    PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "waterfall_top", new Vector2(centre.X, tl.Y), wPx, alpha: alpha);
                    break;
                }
                case Kind.Bees:
                    if (!h.Touched)
                    {
                        DrawBeeSwarm(ctx, dl, stage, centre, hPx, time, alpha);
                    }
                    break;
                case Kind.Seeds:
                {
                    var seedPx = MathF.Max(Px(10f), hPx * 0.16f);
                    for (var i = 0; i < SeedCount; i++)
                    {
                        if ((h.Consumed & (1 << i)) != 0)
                        {
                            continue;
                        }
                        var (dx, dy) = SeedOffset(h, i);
                        var drift = stage.ReduceMotion ? 0f : MathF.Sin((float)time * 1.5f + i) * seedPx * 0.3f;
                        var at = new Vector2(geo.ScreenX(h.X + dx) + drift, geo.ScreenY(_depth, h.Y + dy)) + shake;
                        if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "seed", at, seedPx, alpha: alpha, angle: (float)(time * 0.5) + i))
                        {
                            dl.AddCircleFilled(at, seedPx * 0.3f, Look.U32(Look.CrystalPale, 0.8f * alpha), 10);
                        }
                    }
                    break;
                }
                case Kind.Laundry:
                    DrawLaundry(ctx, dl, stage, geo, h, centre.Y, hPx, time, alpha);
                    break;
                case Kind.Kite:
                {
                    var sway = stage.ReduceMotion ? 0f : MathF.Sin((float)time * 1.2f + h.Phase) * 0.18f;
                    var stringH = hPx * 1.2f;
                    PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "kite_string", centre - new Vector2(0f, (hPx * 0.5f) + (stringH * 0.4f)),
                        stringH, alpha: 0.9f * alpha, angle: sway * 0.5f);
                    if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "kite", centre, hPx, alpha: alpha, angle: sway))
                    {
                        PlummetPieces.Block(dl, centre, new Vector2(wPx * 0.5f, hPx * 0.4f), Look.Spark, alpha);
                    }
                    break;
                }
                case Kind.Ghost:
                {
                    var frame = stage.ReduceMotion || frozen ? 0 : (int)(time * 3 + h.Phase) % 2;
                    var bob = stage.ReduceMotion ? 0f : MathF.Sin((float)time * 2f + h.Phase) * hPx * 0.06f;
                    var at = centre + new Vector2(0f, bob);
                    var name = h.Variant == 1 ? "ghost_blush" : $"ghost_{frame}";
                    if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, name, at, hPx, alpha: 0.92f * alpha)
                        && !PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "ghost_0", at, hPx, alpha: 0.92f * alpha))
                    {
                        dl.AddCircleFilled(at, hPx * 0.4f, Look.U32(PlummetPieces.Cloud, 0.85f * alpha), 24);
                        var ink = Look.U32(Look.Void, alpha);
                        dl.AddCircleFilled(at + new Vector2(-hPx * 0.12f, -hPx * 0.05f), hPx * 0.05f, ink, 8);
                        dl.AddCircleFilled(at + new Vector2(hPx * 0.12f, -hPx * 0.05f), hPx * 0.05f, ink, 8);
                    }
                    break;
                }
                case Kind.Mushroom:
                {
                    var squashed = h.Timer > 0f;
                    var suffix = h.Variant == 0 ? "a" : "b";
                    var name = $"mushroom_{(squashed ? 1 : 0)}_{suffix}";
                    var at = new Vector2(h.Side < 0 ? geo.LaneLeft + (wPx * 0.35f) : geo.LaneLeft + geo.LaneWidth - (wPx * 0.35f), centre.Y);
                    if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, name, at, hPx, alpha: alpha, flipX: h.Side > 0)
                        && !PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, $"mushroom_0_{suffix}", at, hPx, alpha: alpha, flipX: h.Side > 0))
                    {
                        dl.AddCircleFilled(at, hPx * 0.4f, Look.U32(PlummetPieces.Heart, alpha), 20);
                    }
                    break;
                }
                case Kind.Wisp:
                {
                    var frame = stage.ReduceMotion || frozen ? 0 : (int)(time * 4 + h.Phase) % 2;
                    var glow = h.Touched ? 0.5f : 0.25f;
                    Look.Halo(dl, centre, hPx * 1.2f, PlummetPieces.Glow, glow * alpha, 4);
                    if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, $"wisp_{frame}", centre, hPx, alpha: alpha)
                        && !PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "wisp_0", centre, hPx, alpha: alpha))
                    {
                        dl.AddCircleFilled(centre, hPx * 0.3f, Look.U32(PlummetPieces.Glow, 0.9f * alpha), 16);
                    }
                    break;
                }
                case Kind.Snow:
                {
                    var flakePx = Px(12f);
                    for (var i = 0; i < 18; i++)
                    {
                        var fx = ((i * 0.618f) + (stage.ReduceMotion ? 0f : (float)(time * 0.05 * (1 + (i % 3))))) % 1f;
                        var fy = h.Y - h.HalfH + (((i * 0.37f) + (stage.ReduceMotion ? 0f : (float)(time * 0.9))) % 1f * h.HalfH * 2f);
                        var at = new Vector2(geo.ScreenX(fx), geo.ScreenY(_depth, fy)) + shake;
                        if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "snowflake", at, flakePx * (0.7f + (0.6f * ((i * 0.53f) % 1f))),
                            alpha: 0.85f * alpha, angle: (float)(time * 0.4) + i))
                        {
                            dl.AddCircleFilled(at, flakePx * 0.2f, Look.U32(Look.CrystalPale, 0.8f * alpha), 8);
                        }
                    }
                    break;
                }
                case Kind.Crystal:
                case Kind.Prism:
                {
                    var prism = h.Kind == Kind.Prism;
                    var pulse = stage.ReduceMotion ? 0.5f : Look.Breathe(time, 1.3f, h.Phase);
                    var size = hPx * (prism ? 1.15f : 0.95f);
                    Look.Halo(dl, centre, size * (prism ? 1.5f : 1.1f), prism ? Look.Spark : Look.Crystal, (0.16f + (0.12f * pulse)) * alpha, 4);
                    if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, prism ? "prism" : "crystal", centre, size, alpha: alpha,
                        angle: stage.ReduceMotion ? 0f : MathF.Sin((float)time * 1.5f + h.Phase) * 0.15f))
                    {
                        GameScene.Crystal(dl, centre, size * 0.42f, prism ? Look.Spark : Look.Crystal, alpha);
                    }
                    break;
                }
                case Kind.Feather:
                case Kind.Magnet:
                {
                    var pulse = stage.ReduceMotion ? 0.5f : Look.Breathe(time, 1.6f, h.Phase);
                    Look.Halo(dl, centre, hPx * 1.3f, Look.CrystalPale, (0.14f + (0.1f * pulse)) * alpha, 4);
                    var name = h.Kind == Kind.Feather ? "feather" : "magnet";
                    if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, name, centre, hPx, alpha: alpha,
                        angle: stage.ReduceMotion ? 0f : MathF.Sin((float)time * 1.1f + h.Phase) * 0.2f))
                    {
                        PlummetPieces.Block(dl, centre, new Vector2(hPx * 0.3f, hPx * 0.4f), Look.CrystalPale, alpha);
                    }
                    break;
                }
            }
            if (frozen && IsMover(h.Kind))
            {
                if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "frozen_tint", centre, MathF.Max(hPx, wPx) * 1.1f, alpha: 0.7f))
                {
                    Look.Halo(dl, centre, MathF.Max(hPx, wPx) * 0.7f, PlummetPieces.ElementColour(AetherlingElement.Ice), 0.3f, 3);
                }
            }
        }
    }

    private void DrawPipes(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Geometry geo, Hazard h, float y, float hPx, float alpha)
    {
        var half = hPx * 0.5f;
        var capW = hPx * 2f;
        var wallIn = stage.Size.X * LaneInset * 0.5f;
        if (h.AEnd > 0f)
        {
            var end = geo.ScreenX(h.AEnd);
            var bodyTl = new Vector2(geo.LaneLeft - wallIn, y - (half * 0.86f));
            var bodyBr = new Vector2(end - (capW * 0.5f), y + (half * 0.86f));
            if (!PlummetPieces.Run(ctx, dl, stage.AssetRoot, "pipe_body", bodyTl, bodyBr, alpha))
            {
                PlummetPieces.Block(dl, (bodyTl + bodyBr) * 0.5f, (bodyBr - bodyTl) * 0.5f, PlummetPieces.Pipe, alpha, Px(4f));
            }
            if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "pipe_cap", new Vector2(end - (capW * 0.5f), y), hPx, alpha: alpha))
            {
                PlummetPieces.Block(dl, new Vector2(end - (capW * 0.2f), y), new Vector2(capW * 0.2f, half), PlummetPieces.Pipe, alpha, Px(4f));
            }
        }
        if (h.BStart < 1f)
        {
            var start = geo.ScreenX(h.BStart);
            var bodyTl = new Vector2(start + (capW * 0.5f), y - (half * 0.86f));
            var bodyBr = new Vector2(geo.LaneLeft + geo.LaneWidth + wallIn, y + (half * 0.86f));
            if (!PlummetPieces.Run(ctx, dl, stage.AssetRoot, "pipe_body", bodyTl, bodyBr, alpha))
            {
                PlummetPieces.Block(dl, (bodyTl + bodyBr) * 0.5f, (bodyBr - bodyTl) * 0.5f, PlummetPieces.Pipe, alpha, Px(4f));
            }
            if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "pipe_cap", new Vector2(start + (capW * 0.5f), y), hPx, alpha: alpha, flipX: true))
            {
                PlummetPieces.Block(dl, new Vector2(start + (capW * 0.2f), y), new Vector2(capW * 0.2f, half), PlummetPieces.Pipe, alpha, Px(4f));
            }
        }
    }

    private void DrawSpikeBar(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Geometry geo, Hazard h, float y, float hPx, float alpha)
    {
        var half = hPx * 0.5f;
        var wallIn = stage.Size.X * LaneInset * 0.5f;
        var endW = hPx;
        Span<(float Left, float Right, bool CapRight)> parts =
        [
            (geo.LaneLeft - wallIn, geo.ScreenX(h.AEnd), true),
            (geo.ScreenX(h.BStart), geo.LaneLeft + geo.LaneWidth + wallIn, false),
        ];
        foreach (var (left, right, capRight) in parts)
        {
            if (right - left < 2f)
            {
                continue;
            }
            var tl = new Vector2(left, y - half);
            var br = new Vector2(right, y + half);
            if (!PlummetPieces.Run(ctx, dl, stage.AssetRoot, "spikebar_body", tl, br, alpha))
            {
                dl.AddRectFilled(new Vector2(left, y - (half * 0.35f)), new Vector2(right, y + (half * 0.35f)), Look.U32(PlummetPieces.Spike, alpha));
                var spike = Look.U32(PlummetPieces.Spike, alpha);
                for (var x = left + (half * 0.5f); x < right - (half * 0.3f); x += half * 1.2f)
                {
                    dl.AddTriangleFilled(new Vector2(x - (half * 0.4f), y - (half * 0.3f)), new Vector2(x, y - half), new Vector2(x + (half * 0.4f), y - (half * 0.3f)), spike);
                    dl.AddTriangleFilled(new Vector2(x - (half * 0.4f), y + (half * 0.3f)), new Vector2(x, y + half), new Vector2(x + (half * 0.4f), y + (half * 0.3f)), spike);
                }
            }
            var endAt = new Vector2(capRight ? right - (endW * 0.4f) : left + (endW * 0.4f), y);
            PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "spikebar_end", endAt, hPx, alpha: alpha, flipX: !capRight);
        }
    }

    /// <summary>A branch or a crystal spike growing in from one wall: drawn at the art's own aspect over
    /// its whole length, hit only along its thinner core.</summary>
    private void DrawWallPiece(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Geometry geo, Hazard h, float y, string name,
        string suffix, Vector4 fallback, float alpha)
    {
        var wallIn = stage.Size.X * LaneInset * 0.5f;
        if (h.AEnd > 0f)
        {
            var left = geo.LaneLeft - wallIn;
            var right = geo.ScreenX(h.AEnd);
            var width = right - left;
            var centre = new Vector2((left + right) * 0.5f, y);
            var drawH = width * (name.StartsWith("branch") ? 192f / 448f : 192f / 288f);
            if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, $"{name}_left{suffix}", centre, drawH, width, alpha))
            {
                PlummetPieces.Block(dl, centre, new Vector2(width * 0.5f, h.HalfH * geo.PxPerMetre), fallback, alpha, Px(6f));
            }
        }
        if (h.BStart < 1f)
        {
            var left = geo.ScreenX(h.BStart);
            var right = geo.LaneLeft + geo.LaneWidth + wallIn;
            var width = right - left;
            var centre = new Vector2((left + right) * 0.5f, y);
            var drawH = width * (name.StartsWith("branch") ? 192f / 448f : 192f / 288f);
            if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, $"{name}_right{suffix}", centre, drawH, width, alpha))
            {
                PlummetPieces.Block(dl, centre, new Vector2(width * 0.5f, h.HalfH * geo.PxPerMetre), fallback, alpha, Px(6f));
            }
        }
    }

    private void DrawFirebar(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Geometry geo, Hazard h, Vector2 pivot, double time, float alpha)
    {
        var flamePx = FirebarFlameMetres * 2f * geo.PxPerMetre;
        var armPx = FirebarArmMetres * geo.PxPerMetre;
        const int Flames = 3;
        for (var arm = 0; arm < 4; arm++)
        {
            var a = h.Phase + (arm * MathF.PI * 0.5f);
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
            for (var i = 1; i <= Flames; i++)
            {
                var at = pivot + (dir * (armPx * i / Flames));
                var frame = stage.ReduceMotion ? 0 : (int)(time * 10 + i + arm) % 2;
                Look.Halo(dl, at, flamePx * 0.8f, PlummetPieces.Flame, 0.12f * alpha, 3);
                if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, $"flame_{frame}", at, flamePx * 1.2f, alpha: alpha, angle: a + (MathF.PI * 0.5f))
                    && !PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "flame_0", at, flamePx * 1.2f, alpha: alpha, angle: a + (MathF.PI * 0.5f)))
                {
                    dl.AddCircleFilled(at, flamePx * 0.45f, Look.U32(PlummetPieces.Flame, alpha), 16);
                    dl.AddCircleFilled(at, flamePx * 0.22f, Look.U32(Look.Spark, alpha), 12);
                }
            }
        }
        if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "firebar_pivot", pivot, flamePx * 0.9f, alpha: alpha))
        {
            dl.AddCircleFilled(pivot, flamePx * 0.3f, Look.U32(PlummetPieces.Stone, alpha), 16);
        }
    }

    private void DrawLightning(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Geometry geo, Hazard h, float x, double time, float alpha)
    {
        var top = stage.Origin.Y - Px(10f);
        var height = stage.Size.Y + Px(20f);
        var centre = new Vector2(x, top + (height * 0.5f));
        if (h.Timer <= LightningWarnSeconds)
        {
            var blink = stage.ReduceMotion ? 0.7f : 0.5f + (0.5f * MathF.Sin((float)time * 24f));
            var a = (0.35f + (0.5f * blink)) * MathF.Min(1f, h.Timer * 4f) * alpha;
            if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "flashline", centre, height, Px(10f), a))
            {
                dl.AddLine(new Vector2(x, top), new Vector2(x, top + height), Look.U32(Look.Spark, a), Px(2f));
            }
            return;
        }
        var strike = h.Timer - LightningWarnSeconds;
        if (strike > LightningStrikeSeconds)
        {
            var fade = 1f - MathF.Min(1f, (strike - LightningStrikeSeconds) / 0.3f);
            dl.AddRectFilled(new Vector2(x - (h.HalfW * geo.LaneWidth), top), new Vector2(x + (h.HalfW * geo.LaneWidth), top + height),
                Look.U32(Look.CrystalPale, 0.2f * fade * alpha));
            return;
        }
        var frame = stage.ReduceMotion ? 0 : (int)(time * 20) % 2;
        var width = h.HalfW * 2f * geo.LaneWidth * 1.6f;
        Look.Halo(dl, centre, width * 2f, Look.Spark, 0.3f * alpha, 3);
        if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, $"bolt_{frame}", centre, height, width, alpha)
            && !PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "bolt_0", centre, height, width, alpha))
        {
            dl.AddLine(new Vector2(x, top), new Vector2(x, top + height), Look.U32(Look.Spark, alpha), Px(4f));
            dl.AddLine(new Vector2(x, top), new Vector2(x, top + height), Look.U32(Look.CrystalPale, alpha), Px(1.5f));
        }
    }

    private void DrawLaundry(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Geometry geo, Hazard h, float y, float hPx, double time, float alpha)
    {
        var ropeY = y - (hPx * 0.42f);
        var ropeH = Px(5f);
        var tl = new Vector2(geo.LaneLeft - Px(10f), ropeY - (ropeH * 0.5f));
        var br = new Vector2(geo.LaneLeft + geo.LaneWidth + Px(10f), ropeY + (ropeH * 0.5f));
        if (!PlummetPieces.Run(ctx, dl, stage.AssetRoot, "laundry_line", tl, br, alpha))
        {
            dl.AddLine(new Vector2(tl.X, ropeY), new Vector2(br.X, ropeY), Look.U32(PlummetPieces.Wood, alpha), Px(1.6f));
        }
        string[] garments = ["laundry_shirt", "laundry_sock", "laundry_towel"];
        for (var i = 0; i < GarmentSlots.Length; i++)
        {
            if ((h.Consumed & (1 << i)) != 0)
            {
                continue;
            }
            var x = geo.ScreenX(GarmentX(h, i));
            var sway = stage.ReduceMotion ? 0f : MathF.Sin((float)time * 1.4f + i + h.Phase) * 0.08f;
            PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "laundry_peg", new Vector2(x, ropeY + Px(2f)), Px(12f), alpha: alpha);
            if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, garments[i], new Vector2(x, ropeY + (hPx * 0.45f)), hPx * 0.9f, alpha: alpha, angle: sway))
            {
                PlummetPieces.Block(dl, new Vector2(x, ropeY + (hPx * 0.45f)), new Vector2(hPx * 0.28f, hPx * 0.38f), PlummetPieces.Cloud, alpha, Px(4f));
            }
        }
    }

    private void DrawBeeSwarm(OsAppContext ctx, ImDrawListPtr dl, GameStage stage, Vector2 centre, float size, double time, float alpha)
    {
        var beePx = MathF.Max(Px(9f), size * 0.28f);
        for (var i = 0; i < 6; i++)
        {
            var a = (float)(time * (1.6 + (i * 0.2))) + (i * 1.1f);
            var off = stage.ReduceMotion
                ? new Vector2(MathF.Cos(i * 1.05f), MathF.Sin(i * 1.05f)) * size * 0.3f
                : new Vector2(MathF.Cos(a) * size * 0.38f, MathF.Sin(a * 1.3f) * size * 0.28f);
            var at = centre + off;
            var frame = stage.ReduceMotion ? 0 : (int)(time * 24 + i) % 2;
            var flip = stage.ReduceMotion ? i % 2 == 0 : MathF.Sin(a) < 0f;
            if (!PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, $"bee_{frame}", at, beePx, alpha: alpha, flipX: flip)
                && !PlummetPieces.Sprite(ctx, dl, stage.AssetRoot, "bee_0", at, beePx, alpha: alpha, flipX: flip))
            {
                dl.AddCircleFilled(at, beePx * 0.3f, Look.U32(Look.Spark, alpha), 10);
                dl.AddCircleFilled(at + new Vector2(beePx * 0.15f, 0f), beePx * 0.14f, Look.U32(Look.Void, alpha), 8);
            }
        }
    }
}
