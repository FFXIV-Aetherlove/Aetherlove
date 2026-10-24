using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AetherLove.Shared.VenueGames;
using AetherLove.UI;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.VenueGames.Screens;

/// <summary>The felt and its animation. Every card has a slot key; a card seen for the first time is scheduled to
/// leave the shoe after the one before it, in dealing order (first card to each seat, the dealer's up card, the
/// second card to each seat, the dealer's second card), so a deal plays out card by card on every phone. A card
/// flies from the shoe with a spin and turns over as it lands; the dealer's hidden card turns over in place.
/// Results pop in once the last card has landed. Reduced motion skips all of it.</summary>
internal sealed partial class BlackjackScreen
{
    private const double Flight = 0.48;
    private const double Stagger = 0.2;
    private const double FlipTime = 0.4;

    private sealed class CardMotion
    {
        public double Start;
        public byte Code;
        public double FlipStart = -1;
    }

    private readonly Dictionary<string, CardMotion> _motion = new();
    private readonly List<Spark> _sparks = new();
    private readonly HashSet<string> _burst = new();
    private double _nextSlot;
    private double _settleAt = -1;
    private bool _reduceMotion;
    private int _seenRound = -1;
    private BlackjackPhase _seenPhase;

    private sealed class Spark
    {
        public Vector2 Pos;
        public Vector2 Vel;
        public double Born;
        public float Size;
        public uint Color;
    }

    private void ResetAnimations()
    {
        _motion.Clear();
        _sparks.Clear();
        _burst.Clear();
        _nextSlot = 0;
        _settleAt = -1;
    }

    /// <summary>Schedules every card the snapshot shows that this phone has not seen yet.</summary>
    private void Observe(BlackjackTableDto table)
    {
        var now = ImGui.GetTime();
        _nextSlot = Math.Max(_nextSlot, now);
        if (table.Round != _seenRound)
        {
            _seenRound = table.Round;
            _motion.Clear();
            _burst.Clear();
            _settleAt = -1;
        }
        var deep = 0;
        foreach (var seat in table.Seats)
        {
            foreach (var hand in seat.Hands)
            {
                deep = Math.Max(deep, hand.Cards.Length);
            }
        }
        deep = Math.Max(deep, table.DealerCards.Length);
        for (var card = 0; card < deep; card++)
        {
            foreach (var seat in table.Seats)
            {
                for (var h = 0; h < seat.Hands.Length; h++)
                {
                    if (card < seat.Hands[h].Cards.Length)
                    {
                        Schedule($"s{seat.SeatId}:{h}:{card}", seat.Hands[h].Cards[card], now);
                    }
                }
            }
            if (card < table.DealerCards.Length)
            {
                Schedule($"d:{card}", table.DealerCards[card], now);
            }
        }
        if (table.Phase == BlackjackPhase.Settled && _seenPhase != BlackjackPhase.Settled)
        {
            _settleAt = _nextSlot + 0.15;
        }
        _seenPhase = table.Phase;
    }

    private void Schedule(string key, byte code, double now)
    {
        if (!_motion.TryGetValue(key, out var motion))
        {
            _motion[key] = new CardMotion { Start = _nextSlot, Code = code };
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

    /// <summary>True once every card on the table has landed, so a player never acts on a card still in the air.</summary>
    private bool DealSettled() => _reduceMotion || ImGui.GetTime() >= _nextSlot;

    /// <summary>True once the round's results may show.</summary>
    private bool SettleShown() => _reduceMotion || _settleAt < 0 || ImGui.GetTime() >= _settleAt;

    private void DrawFelt(OsAppContext ctx, BlackjackTableDto table, float width)
    {
        _reduceMotion = ctx.ReduceMotion;
        var now = ImGui.GetTime();
        var cardW = ctx.Px(50f);
        var cardH = cardW * CardArt.Aspect;
        var dealerW = ctx.Px(60f);
        var dealerH = dealerW * CardArt.Aspect;
        var pad = ctx.Px(12f);
        var lineH = ImGui.GetTextLineHeight();
        var myIndex = MySeatIndex();

        var seatsH = 0f;
        foreach (var seat in table.Seats)
        {
            seatsH += lineH + ctx.Px(8f) + seat.Hands.Length * (cardH + ctx.Px(10f)) + ctx.Px(8f);
        }
        var height = pad * 2f + lineH + dealerH + ctx.Px(20f) + seatsH;

        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        var at = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();
        var feltTop = new Vector4(0.07f, 0.24f, 0.17f, 1f);
        var feltBottom = new Vector4(0.03f, 0.13f, 0.09f, 1f);
        dl.AddRectFilledMultiColor(at, at + new Vector2(width, height), ImGui.GetColorU32(feltTop), ImGui.GetColorU32(feltTop),
            ImGui.GetColorU32(feltBottom), ImGui.GetColorU32(feltBottom));
        dl.AddRect(at, at + new Vector2(width, height), ImGui.GetColorU32(VgArt.Accent), ctx.Px(10f), ImDrawFlags.None, ctx.Px(2f));

        // The shoe: a short stack of backs in the top right corner that the cards fly out of.
        var shoe = at + new Vector2(width - pad - cardW * 0.6f, pad + cardH * 0.45f);
        var dealing = !_reduceMotion && now < _nextSlot;
        for (var i = 3; i >= 0; i--)
        {
            var wobble = dealing ? MathF.Sin((float)now * 30f + i) * ctx.Px(0.8f) : 0f;
            CardArt.Draw(ctx, dl, BlackjackCards.FaceDown, shoe + new Vector2(i * ctx.Px(1.5f) + wobble, -i * ctx.Px(1.5f)),
                cardW * 0.9f, 0.08f, 0f);
        }

        var y = at.Y + pad;
        dl.AddText(new Vector2(at.X + pad, y), ImGui.GetColorU32(VgArt.Body), UiText.T(ctx, "Dealer"));
        var dealerTotal = LandedTotal(table.DealerCards, "d", now);
        if (dealerTotal > 0)
        {
            var label = table.DealerCards.Length == 2 && dealerTotal == 21 && table.Phase == BlackjackPhase.Settled
                ? UiText.T(ctx, "Blackjack")
                : dealerTotal > 21 ? UiText.T(ctx, "Bust") : dealerTotal.ToString(ctx.Culture);
            var dealerLabel = UiText.T(ctx, "Dealer");
            dl.AddText(new Vector2(at.X + pad + ImGui.CalcTextSize(dealerLabel).X + ctx.Px(10f), y),
                ImGui.GetColorU32(VgArt.Accent), label);
        }
        y += lineH + ctx.Px(6f);
        for (var c = 0; c < table.DealerCards.Length; c++)
        {
            var target = new Vector2(at.X + pad + dealerW * 0.5f + c * dealerW * 0.62f, y + dealerH * 0.5f);
            DrawCard(ctx, dl, $"d:{c}", table.DealerCards[c], target, dealerW, shoe, now);
        }
        y += dealerH + ctx.Px(20f);
        dl.AddLine(new Vector2(at.X + pad, y - ctx.Px(10f)), new Vector2(at.X + width - pad, y - ctx.Px(10f)),
            ImGui.GetColorU32(VgArt.Accent with { W = 0.35f }), ctx.Px(1f));

        for (var s = 0; s < table.Seats.Length; s++)
        {
            var seat = table.Seats[s];
            var turnSeat = s == table.TurnSeat && table.Phase == BlackjackPhase.Playing;
            var name = seat.Name + (s == myIndex ? UiText.T(ctx, " (you)") : "");
            var status = seat.InRound ? "" : UiText.T(ctx, table.Phase == BlackjackPhase.Betting
                ? seat.Paid ? "Paid" : "Not paid"
                : "Sits out");
            var nameColor = turnSeat ? VgArt.Accent : seat.InRound || table.Phase == BlackjackPhase.Betting ? VgArt.Body : VgArt.Hint;
            if (turnSeat && !_reduceMotion)
            {
                var pulse = 0.5f + 0.5f * MathF.Sin((float)now * 5f);
                dl.AddRectFilled(new Vector2(at.X + ctx.Px(4f), y - ctx.Px(3f)),
                    new Vector2(at.X + width - ctx.Px(4f), y + lineH + ctx.Px(3f)),
                    ImGui.GetColorU32(VgArt.Accent with { W = 0.10f + 0.12f * pulse }), ctx.Px(6f));
            }
            dl.AddText(new Vector2(at.X + pad, y), ImGui.GetColorU32(nameColor), name);
            if (status.Length > 0)
            {
                var statusW = ImGui.CalcTextSize(status).X;
                dl.AddText(new Vector2(at.X + width - pad - statusW, y), ImGui.GetColorU32(VgArt.Hint), status);
            }
            y += lineH + ctx.Px(8f);
            for (var h = 0; h < seat.Hands.Length; h++)
            {
                var hand = seat.Hands[h];
                var turnHand = turnSeat && h == table.TurnHand;
                for (var c = 0; c < hand.Cards.Length; c++)
                {
                    var target = new Vector2(at.X + pad + cardW * 0.5f + c * cardW * 0.42f, y + cardH * 0.5f);
                    DrawCard(ctx, dl, $"s{seat.SeatId}:{h}:{c}", hand.Cards[c], target, cardW, shoe, now,
                        hand.Doubled && c == 2 ? MathF.PI * 0.5f : 0f);
                }
                // A doubled hand's last card lies sideways and reaches past the fan by half the difference.
                var sideways = hand.Doubled ? (cardH - cardW) * 0.5f : 0f;
                var infoX = at.X + pad + cardW + Math.Max(0, hand.Cards.Length - 1) * cardW * 0.42f + sideways + ctx.Px(14f);
                DrawHandInfo(ctx, dl, table, hand, $"s{seat.SeatId}:{h}", new Vector2(infoX, y + ctx.Px(4f)), turnHand, now);
                if (turnHand)
                {
                    dl.AddRect(new Vector2(at.X + pad - ctx.Px(5f), y - ctx.Px(4f)),
                        new Vector2(infoX - ctx.Px(6f), y + cardH + ctx.Px(4f)), ImGui.GetColorU32(VgArt.Accent),
                        ctx.Px(6f), ImDrawFlags.None, ctx.Px(2f));
                }
                y += cardH + ctx.Px(10f);
            }
            y += ctx.Px(8f);
        }

        DrawSparks(dl, now);
        ImGui.Dummy(new Vector2(width, height + ctx.Px(6f)));
    }

    /// <summary>One card at its place on the felt, or on its way there from the shoe.</summary>
    private void DrawCard(OsAppContext ctx, ImDrawListPtr dl, string key, byte code, Vector2 target, float width,
                          Vector2 shoe, double now, float restAngle = 0f)
    {
        if (!_motion.TryGetValue(key, out var motion) || _reduceMotion)
        {
            CardArt.Draw(ctx, dl, code, target, width, restAngle, 1f);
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
            var pos = Vector2.Lerp(shoe, target, eased) + arc;
            var angle = (1f - t) * -2.4f + restAngle * t + jitter * t;
            var face = Math.Clamp((t - 0.55f) / 0.45f, 0f, 1f);
            var scale = 1f + MathF.Sin(t * MathF.PI) * 0.18f;
            CardArt.Draw(ctx, dl, code, pos, width * scale, angle, code == BlackjackCards.FaceDown ? 0f : face, MathF.Sin(t * MathF.PI));
            return;
        }
        var faceUp = 1f;
        if (motion.FlipStart >= 0)
        {
            var f = (float)((now - motion.FlipStart) / FlipTime);
            faceUp = f < 0f ? 0f : Math.Clamp(f, 0f, 1f);
            if (f is > 0f and < 1f)
            {
                CardArt.Draw(ctx, dl, code, target - new Vector2(0f, MathF.Sin(f * MathF.PI) * width * 0.25f),
                    width * (1f + MathF.Sin(f * MathF.PI) * 0.1f), restAngle + jitter, faceUp, MathF.Sin(f * MathF.PI));
                return;
            }
            if (f <= 0f)
            {
                CardArt.Draw(ctx, dl, BlackjackCards.FaceDown, target, width, restAngle + jitter, 0f);
                return;
            }
        }
        CardArt.Draw(ctx, dl, code, target, width, restAngle + jitter, faceUp);
    }

    /// <summary>A hand's total once its cards have landed, its stake, and after the round its result, popping in
    /// with a bounce. A blackjack or a win throws sparks.</summary>
    private void DrawHandInfo(OsAppContext ctx, ImDrawListPtr dl, BlackjackTableDto table, BlackjackHandDto hand, string prefix,
                              Vector2 at, bool turn, double now)
    {
        var total = LandedTotal(hand.Cards, prefix, now);
        var lineH = ImGui.GetTextLineHeight();
        if (total > 0)
        {
            var soft = hand.Soft && total == hand.Total && total < 21;
            var natural = total == 21 && hand.Cards.Length == 2 && LandedCount(hand.Cards, prefix, now) == 2
                && table.Seats.Any(s => s.Hands.Length == 1 && ReferenceEquals(s.Hands[0], hand));
            var text = total > 21 ? UiText.T(ctx, "Bust")
                : natural ? UiText.T(ctx, "Blackjack")
                : soft ? $"{total} ({UiText.T(ctx, "soft")})" : total.ToString(ctx.Culture);
            dl.AddText(at, ImGui.GetColorU32(turn ? VgArt.Accent : VgArt.Body), text);
        }
        var stake = UiText.T(ctx, $"{Gil(ctx, hand.Stake)} gil") + (hand.Doubled ? $" ({UiText.T(ctx, "doubled")})" : "");
        dl.AddText(at + new Vector2(0f, lineH + ctx.Px(2f)), ImGui.GetColorU32(VgArt.Hint), stake);

        if (table.Phase != BlackjackPhase.Settled || hand.Result == BlackjackHandResult.Pending || !SettleShown())
        {
            return;
        }
        var (label, color) = hand.Result switch
        {
            BlackjackHandResult.Blackjack => ("Blackjack", UiColors.SparkGold),
            BlackjackHandResult.Win => ("Win", UiColors.SparkGold),
            BlackjackHandResult.Push => ("Push", VgArt.Body),
            BlackjackHandResult.Surrendered => ("Surrendered", VgArt.Hint),
            BlackjackHandResult.Bust => ("Bust", UiColors.Danger),
            _ => ("Lose", UiColors.Danger),
        };
        var caption = UiText.T(ctx, label);
        var age = _reduceMotion ? 1f : (float)(now - _settleAt);
        var pop = _reduceMotion ? 1f : EaseOutBack(Math.Clamp(age / 0.35f, 0f, 1f));
        var size = ImGui.CalcTextSize(caption) + new Vector2(ctx.Px(14f), ctx.Px(6f));
        var badge = at + new Vector2(0f, (lineH + ctx.Px(2f)) * 2f);
        var center = badge + size * 0.5f;
        var half = size * 0.5f * pop;
        dl.AddRectFilled(center - half, center + half, ImGui.GetColorU32(color with { W = 0.22f }), ctx.Px(6f));
        dl.AddRect(center - half, center + half, ImGui.GetColorU32(color), ctx.Px(6f), ImDrawFlags.None, ctx.Px(1.5f));
        if (pop > 0.6f)
        {
            dl.AddText(center - ImGui.CalcTextSize(caption) * 0.5f, ImGui.GetColorU32(color), caption);
        }
        if (!_reduceMotion && hand.Result is BlackjackHandResult.Blackjack or BlackjackHandResult.Win && age > 0f && _burst.Add(prefix))
        {
            Burst(center, hand.Result == BlackjackHandResult.Blackjack ? 26 : 12, ctx.Px(1f), now);
        }
    }

    private int LandedCount(byte[] cards, string prefix, double now)
    {
        var count = 0;
        for (var c = 0; c < cards.Length; c++)
        {
            if (_reduceMotion || !_motion.TryGetValue($"{prefix}:{c}", out var motion) || now >= motion.Start + Flight)
            {
                count++;
            }
        }
        return count;
    }

    /// <summary>The total of the cards that have finished landing, so a total never gives away a card in the air.</summary>
    private int LandedTotal(byte[] cards, string prefix, double now)
    {
        var landed = new List<byte>(cards.Length);
        for (var c = 0; c < cards.Length; c++)
        {
            var key = prefix == "d" ? $"d:{c}" : $"{prefix}:{c}";
            if (_reduceMotion || !_motion.TryGetValue(key, out var motion)
                || (now >= motion.Start + Flight && (motion.FlipStart < 0 || now >= motion.FlipStart + FlipTime)))
            {
                landed.Add(cards[c]);
            }
        }
        return BlackjackCards.Total(landed.ToArray()).Total;
    }

    private void Burst(Vector2 at, int count, float px, double now)
    {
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

    private void DrawSparks(ImDrawListPtr dl, double now)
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

    private static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        var u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }
}
