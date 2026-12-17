using System;
using System.Collections.Generic;
using System.Numerics;
using AetherLove.Shared.VenueGames;
using AetherLove.UI;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.VenueGames.Ui;

/// <summary>The dealing animation for a server-dealt card table, in the Blackjack felt's style. Every card has a slot
/// key; a card seen for the first time leaves the deck after the one before it, flies on an arc with a spin and a
/// lift shadow, and turns face up as it lands. A face-down card that later shows its face turns over in place.
/// Also carries the gold sparks a win throws. Reduced motion draws every card in place.</summary>
internal sealed class CardFlights
{
    private const double Flight = 0.48;
    private const double Stagger = 0.2;
    private const double FlipTime = 0.4;

    private sealed class Motion
    {
        public double Start;
        public byte Code;
        public double FlipStart = -1;
    }

    private sealed class Spark
    {
        public Vector2 Pos;
        public Vector2 Vel;
        public double Born;
        public float Size;
        public uint Color;
    }

    private readonly Dictionary<string, Motion> _motion = new();
    private readonly List<Spark> _sparks = new();
    private readonly HashSet<string> _burst = new();
    private double _nextSlot;

    internal bool ReduceMotion { get; set; }

    /// <summary>When the last scheduled card lands or turns over.</summary>
    internal double NextSlot => _nextSlot;

    internal void Reset()
    {
        _motion.Clear();
        _sparks.Clear();
        _burst.Clear();
        _nextSlot = 0;
    }

    /// <summary>Starts a batch of new cards no earlier than now.</summary>
    internal void Begin(double now) => _nextSlot = Math.Max(_nextSlot, now);

    /// <summary>Queues a card this phone has not seen yet, or turns over one that was face down.</summary>
    internal void Schedule(string key, byte code, double now)
    {
        if (!_motion.TryGetValue(key, out var motion))
        {
            _motion[key] = new Motion { Start = _nextSlot, Code = code };
            _nextSlot += Stagger;
            return;
        }
        if (motion.Code == BlackjackCards.FaceDown && code != BlackjackCards.FaceDown)
        {
            motion.FlipStart = Math.Max(now, Math.Max(_nextSlot, motion.Start + Flight));
            _nextSlot = motion.FlipStart + FlipTime;
        }
        motion.Code = code;
    }

    /// <summary>True once every card has landed and turned.</summary>
    internal bool Settled(double now) => ReduceMotion || now >= _nextSlot;

    /// <summary>True once the card under <paramref name="key"/> lies face up or face down at its place.</summary>
    internal bool Landed(string key, double now) =>
        ReduceMotion || !_motion.TryGetValue(key, out var motion)
        || (now >= motion.Start + Flight && (motion.FlipStart < 0 || now >= motion.FlipStart + FlipTime));

    /// <summary>One card at its place, or on its way there from <paramref name="deck"/>.</summary>
    internal void Draw(OsAppContext ctx, ImDrawListPtr dl, string key, byte code, Vector2 target, float width,
                       Vector2 deck, double now, uint tint = 0xFFFFFFFF)
    {
        if (!_motion.TryGetValue(key, out var motion) || ReduceMotion)
        {
            CardArt.Draw(ctx, dl, code, target, width, 0f, 1f, 0f, tint);
            return;
        }
        var t = (float)((now - motion.Start) / Flight);
        if (t < 0f)
        {
            return;
        }
        var jitter = (key.GetHashCode() % 7) * 0.012f;
        if (t < 1f)
        {
            var eased = EaseOutBack(t);
            var arc = new Vector2(0f, -MathF.Sin(t * MathF.PI) * width * 0.6f);
            var pos = Vector2.Lerp(deck, target, eased) + arc;
            var angle = (1f - t) * -2.4f + jitter * t;
            var face = Math.Clamp((t - 0.55f) / 0.45f, 0f, 1f);
            var scale = 1f + MathF.Sin(t * MathF.PI) * 0.18f;
            CardArt.Draw(ctx, dl, code, pos, width * scale, angle, code == BlackjackCards.FaceDown ? 0f : face,
                MathF.Sin(t * MathF.PI), tint);
            return;
        }
        if (motion.FlipStart >= 0)
        {
            var f = (float)((now - motion.FlipStart) / FlipTime);
            if (f <= 0f)
            {
                CardArt.Draw(ctx, dl, BlackjackCards.FaceDown, target, width, jitter, 0f, 0f, tint);
                return;
            }
            if (f < 1f)
            {
                CardArt.Draw(ctx, dl, code, target - new Vector2(0f, MathF.Sin(f * MathF.PI) * width * 0.25f),
                    width * (1f + MathF.Sin(f * MathF.PI) * 0.1f), jitter, f, MathF.Sin(f * MathF.PI), tint);
                return;
            }
        }
        CardArt.Draw(ctx, dl, code, target, width, jitter, 1f, 0f, tint);
    }

    /// <summary>Throws gold sparks from <paramref name="at"/> once per <paramref name="key"/>.</summary>
    internal void Burst(string key, Vector2 at, int count, float px, double now)
    {
        if (ReduceMotion || !_burst.Add(key))
        {
            return;
        }
        var random = new Random(at.GetHashCode());
        for (var i = 0; i < count; i++)
        {
            var angle = random.NextSingle() * MathF.Tau;
            var speed = (60f + random.NextSingle() * 140f) * px;
            _sparks.Add(new Spark
            {
                Pos = at,
                Vel = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * speed,
                Born = now,
                Size = (1.5f + random.NextSingle() * 2.5f) * px,
                Color = ImGui.GetColorU32(i % 3 == 0 ? VgArt.Body : UiColors.SparkGold),
            });
        }
    }

    internal void DrawSparks(ImDrawListPtr dl, double now)
    {
        for (var i = _sparks.Count - 1; i >= 0; i--)
        {
            var spark = _sparks[i];
            var age = (float)(now - spark.Born);
            if (age > 0.9f)
            {
                _sparks.RemoveAt(i);
                continue;
            }
            var pos = spark.Pos + spark.Vel * age + new Vector2(0f, 120f * age * age);
            var alpha = 1f - age / 0.9f;
            var color = (spark.Color & 0x00FFFFFFu) | ((uint)(alpha * 255f) << 24);
            dl.AddCircleFilled(pos, spark.Size * (1f - age * 0.5f), color);
        }
    }

    internal static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        var u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }
}
