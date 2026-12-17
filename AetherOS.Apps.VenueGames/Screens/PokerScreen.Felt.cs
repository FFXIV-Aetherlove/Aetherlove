using System;
using System.Linq;
using System.Numerics;
using AetherLove.Shared.VenueGames;
using AetherLove.UI;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.VenueGames.Screens;

/// <summary>The felt: the board and the pot at the top, then one row per seat with its two cards, its chips and its
/// bet. Cards are dealt in table order, two rounds starting left of the button, then the board, so a deal plays out
/// card by card on every phone; face-down cards turn over at showdown. Results pop in once the last card lands.</summary>
internal sealed partial class PokerScreen
{
    private readonly CardFlights _flights = new();
    private int _seenHand = -1;
    private PokerPhase _seenPhase;
    private double _settleAt = -1;

    private bool FlightsSettled() => _flights.Settled(ImGui.GetTime());

    private bool ResultsShown() => _flights.ReduceMotion || _settleAt < 0 || ImGui.GetTime() >= _settleAt;

    /// <summary>Schedules every card the snapshot shows that this phone has not seen yet.</summary>
    private void Observe(PokerTableDto table)
    {
        var now = ImGui.GetTime();
        if (table.Hand != _seenHand)
        {
            _seenHand = table.Hand;
            _flights.Reset();
            _settleAt = -1;
        }
        _flights.Begin(now);
        var count = table.Seats.Length;
        for (var card = 0; card < 2; card++)
        {
            for (var step = 1; step <= count; step++)
            {
                var seat = table.Seats[((table.Button + step) % count + count) % count];
                if (card < seat.Cards.Length)
                {
                    _flights.Schedule($"s{seat.SeatId}:{card}", seat.Cards[card], now);
                }
            }
        }
        for (var card = 0; card < table.Board.Length; card++)
        {
            _flights.Schedule($"b:{card}", table.Board[card], now);
        }
        if (table.Phase == PokerPhase.HandOver && _seenPhase != PokerPhase.HandOver)
        {
            _settleAt = _flights.NextSlot + 0.15;
        }
        _seenPhase = table.Phase;
    }

    private void DrawFelt(OsAppContext ctx, PokerTableDto table, float width)
    {
        _flights.ReduceMotion = ctx.ReduceMotion;
        var now = ImGui.GetTime();
        var pad = ctx.Px(12f);
        var gap = ctx.Px(5f);
        var cardW = ctx.Px(36f);
        var deckW = cardW * 0.9f;
        var boardW = MathF.Min(ctx.Px(54f), (width - pad * 2f - deckW - ctx.Px(12f) - gap * 4f) / 5f);
        var boardH = boardW * CardArt.Aspect;
        var cardH = cardW * CardArt.Aspect;
        var lineH = ImGui.GetTextLineHeight();
        var rowH = MathF.Max(cardH, lineH * 2f + ctx.Px(4f)) + ctx.Px(10f);
        var myIndex = MySeatIndex();
        var over = table.Phase == PokerPhase.HandOver;
        var results = over && ResultsShown();

        var potLines = over && results ? Math.Max(1, table.Pots.Length) : 1;
        var height = pad * 2f + lineH + ctx.Px(6f) + boardH + ctx.Px(10f) + potLines * (lineH + ctx.Px(2f)) + ctx.Px(14f)
            + table.Seats.Length * rowH;
        if (table.Seats.Length == 0)
        {
            height += lineH + ctx.Px(8f);
        }

        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        var at = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();
        var feltTop = new Vector4(0.07f, 0.24f, 0.17f, 1f);
        var feltBottom = new Vector4(0.03f, 0.13f, 0.09f, 1f);
        dl.AddRectFilledMultiColor(at, at + new Vector2(width, height), ImGui.GetColorU32(feltTop), ImGui.GetColorU32(feltTop),
            ImGui.GetColorU32(feltBottom), ImGui.GetColorU32(feltBottom));
        dl.AddRect(at, at + new Vector2(width, height), ImGui.GetColorU32(VgArt.Accent), ctx.Px(10f), ImDrawFlags.None, ctx.Px(2f));

        var y = at.Y + pad;
        var title = table.Hand > 0 ? UiText.T(ctx, $"Hand {table.Hand}") : UiText.T(ctx, "Waiting for the first hand");
        dl.AddText(new Vector2(at.X + pad, y), ImGui.GetColorU32(VgArt.Body), title);
        y += lineH + ctx.Px(6f);

        // The board sits under the seats, so it stays in view when the page scrolls down to a player's buttons.
        var seatsH = table.Seats.Length == 0 ? lineH + ctx.Px(8f) : table.Seats.Length * rowH;
        var boardTop = y + seatsH + ctx.Px(14f);
        var deck = new Vector2(at.X + width - pad - deckW * 0.5f, boardTop + boardH * 0.5f);

        if (table.Seats.Length == 0)
        {
            Centered(dl, UiText.T(ctx, "No players yet"), at.X, width, y, VgArt.Hint);
        }
        for (var s = 0; s < table.Seats.Length; s++)
        {
            DrawSeat(ctx, dl, table, s, s == myIndex, new Vector2(at.X, y), width, rowH, cardW, cardH, deck, now, results);
            y += rowH;
        }
        y = boardTop - ctx.Px(8f);
        dl.AddLine(new Vector2(at.X + pad, y), new Vector2(at.X + width - pad, y), ImGui.GetColorU32(VgArt.Accent with { W = 0.35f }),
            ctx.Px(1f));
        y = boardTop;

        var dealing = !_flights.Settled(now);
        for (var i = 3; i >= 0; i--)
        {
            var wobble = dealing && !_flights.ReduceMotion ? MathF.Sin((float)now * 30f + i) * ctx.Px(0.8f) : 0f;
            CardArt.Draw(ctx, dl, BlackjackCards.FaceDown, deck + new Vector2(i * ctx.Px(1.5f) + wobble, -i * ctx.Px(1.5f)),
                deckW, 0.08f, 0f);
        }
        var boardX = at.X + pad;
        for (var c = 0; c < 5; c++)
        {
            var center = new Vector2(boardX + boardW * 0.5f + c * (boardW + gap), y + boardH * 0.5f);
            dl.AddRect(center - new Vector2(boardW, boardH) * 0.5f, center + new Vector2(boardW, boardH) * 0.5f,
                ImGui.GetColorU32(VgArt.Accent with { W = 0.25f }), ctx.Px(5f), ImDrawFlags.None, ctx.Px(1f));
            if (c < table.Board.Length)
            {
                _flights.Draw(ctx, dl, $"b:{c}", table.Board[c], center, boardW, deck, now);
            }
        }
        y += boardH + ctx.Px(10f);

        if (results && table.Pots.Length > 0)
        {
            for (var p = 0; p < table.Pots.Length; p++)
            {
                var pot = table.Pots[p];
                var names = string.Join(", ", pot.Winners.Select(w => table.Seats.FirstOrDefault(s => s.SeatId == w)?.Name
                    ?? table.CashOuts.LastOrDefault(c => c.SeatId == w)?.Name ?? "?"));
                var label = p == 0
                    ? UiText.T(ctx, $"Main pot {Gil(ctx, pot.Amount)}: {names}")
                    : UiText.T(ctx, $"Side pot {Gil(ctx, pot.Amount)}: {names}");
                Centered(dl, label, at.X, width, y, UiColors.SparkGold);
                y += lineH + ctx.Px(2f);
            }
        }
        else
        {
            var pot = table.Phase == PokerPhase.Playing || (over && !results) ? table.Seats.Sum(s => s.InPot) : 0;
            var label = pot > 0 ? UiText.T(ctx, $"Pot {Gil(ctx, pot)}") : UiText.T(ctx, "No pot yet");
            Centered(dl, label, at.X, width, y, pot > 0 ? VgArt.Accent : VgArt.Hint);
        }

        _flights.DrawSparks(dl, now);
        ImGui.Dummy(new Vector2(width, height + ctx.Px(6f)));
    }

    private void DrawSeat(OsAppContext ctx, ImDrawListPtr dl, PokerTableDto table, int index, bool mine, Vector2 at, float width,
                          float rowH, float cardW, float cardH, Vector2 deck, double now, bool results)
    {
        var seat = table.Seats[index];
        var pad = ctx.Px(12f);
        var lineH = ImGui.GetTextLineHeight();
        var turn = index == table.TurnSeat && table.Phase == PokerPhase.Playing;
        if (turn && !_flights.ReduceMotion)
        {
            var pulse = 0.5f + 0.5f * MathF.Sin((float)now * 5f);
            dl.AddRectFilled(new Vector2(at.X + ctx.Px(4f), at.Y - ctx.Px(3f)), new Vector2(at.X + width - ctx.Px(4f), at.Y + rowH - ctx.Px(7f)),
                ImGui.GetColorU32(VgArt.Accent with { W = 0.10f + 0.12f * pulse }), ctx.Px(6f));
        }
        else if (turn)
        {
            dl.AddRect(new Vector2(at.X + ctx.Px(4f), at.Y - ctx.Px(3f)), new Vector2(at.X + width - ctx.Px(4f), at.Y + rowH - ctx.Px(7f)),
                ImGui.GetColorU32(VgArt.Accent), ctx.Px(6f), ImDrawFlags.None, ctx.Px(1.5f));
        }

        var tint = seat.Folded ? 0x80FFFFFFu : 0xFFFFFFFFu;
        for (var c = 0; c < seat.Cards.Length; c++)
        {
            var center = new Vector2(at.X + pad + cardW * 0.5f + c * cardW * 0.55f, at.Y + cardH * 0.5f);
            _flights.Draw(ctx, dl, $"s{seat.SeatId}:{c}", seat.Cards[c], center, cardW, deck, now, tint);
        }

        var textX = at.X + pad + cardW * 1.55f + ctx.Px(12f);
        var chips = UiText.T(ctx, $"{Gil(ctx, seat.Stack)} chips");
        var chipsW = ImGui.CalcTextSize(chips).X;
        dl.AddText(new Vector2(at.X + width - pad - chipsW, at.Y), ImGui.GetColorU32(VgArt.Body), chips);

        var markers = new System.Collections.Generic.List<(string Text, Vector4 Color)>();
        if (index == table.Button && table.Hand > 0)
        {
            markers.Add(("D", VgArt.Body));
        }
        if (index == table.SmallBlindSeat)
        {
            markers.Add((UiText.T(ctx, "SB"), VgArt.Hint));
        }
        if (index == table.BigBlindSeat)
        {
            markers.Add((UiText.T(ctx, "BB"), VgArt.Hint));
        }
        var markersW = markers.Sum(m => ImGui.CalcTextSize(m.Text).X + ctx.Px(12f)) + (markers.Count > 0 ? ctx.Px(6f) : 0f);
        var room = at.X + width - pad - chipsW - ctx.Px(8f) - textX - markersW;
        var name = Fit(seat.Name + (mine ? UiText.T(ctx, " (you)") : ""), room);
        var nameColor = turn ? VgArt.Accent : seat.InHand && !seat.Folded || table.Phase != PokerPhase.Playing ? VgArt.Body : VgArt.Hint;
        dl.AddText(new Vector2(textX, at.Y), ImGui.GetColorU32(nameColor), name);
        var markerX = textX + ImGui.CalcTextSize(name).X + ctx.Px(6f);
        foreach (var (text, color) in markers)
        {
            markerX += Marker(ctx, dl, text, new Vector2(markerX, at.Y), color);
        }

        var line2 = new Vector2(textX, at.Y + lineH + ctx.Px(4f));
        if (table.Phase == PokerPhase.HandOver && seat.InHand && results)
        {
            DrawResult(ctx, dl, table, seat, line2, now);
            return;
        }
        string? status = !seat.InHand
            ? table.Phase == PokerPhase.Playing ? "Sits out" : seat.Stack == 0 ? "Needs a buy-in" : null
            : seat.Folded ? "Folded"
            : seat.Left ? "Leaving"
            : null;
        if (status is not null)
        {
            dl.AddText(line2, ImGui.GetColorU32(VgArt.Hint), UiText.T(ctx, status));
            return;
        }
        if (seat.InHand)
        {
            var text = seat.AllIn ? UiText.T(ctx, "All in") : seat.Bet > 0 ? UiText.T(ctx, $"Bet: {Gil(ctx, seat.Bet)}") : "";
            if (seat.AllIn && seat.Bet > 0)
            {
                text = UiText.T(ctx, $"All in, bet {Gil(ctx, seat.Bet)}");
            }
            if (text.Length > 0)
            {
                dl.AddText(line2, ImGui.GetColorU32(seat.AllIn ? UiColors.SparkGold : VgArt.Accent), text);
            }
        }
    }

    /// <summary>A shown hand's name and, for a winner, a gold badge with what they take, popping in with a bounce.</summary>
    private void DrawResult(OsAppContext ctx, ImDrawListPtr dl, PokerTableDto table, PokerSeatDto seat, Vector2 at, double now)
    {
        var x = at.X;
        if (seat.Shown != PokerHandRank.None)
        {
            var royal = seat.Shown == PokerHandRank.StraightFlush
                && Royal(PokerCards.Evaluate(seat.Cards.Concat(table.Board).ToArray()));
            var label = UiText.T(ctx, RankLabel(seat.Shown, royal));
            dl.AddText(at, ImGui.GetColorU32(VgArt.Body), label);
            x += ImGui.CalcTextSize(label).X + ctx.Px(8f);
        }
        else if (seat.Folded)
        {
            dl.AddText(at, ImGui.GetColorU32(VgArt.Hint), UiText.T(ctx, "Folded"));
            return;
        }
        if (seat.Won <= 0)
        {
            return;
        }
        var caption = UiText.T(ctx, $"Wins {Gil(ctx, seat.Won)}");
        var age = _flights.ReduceMotion ? 1f : (float)(now - _settleAt);
        var pop = _flights.ReduceMotion ? 1f : CardFlights.EaseOutBack(Math.Clamp(age / 0.35f, 0f, 1f));
        var size = ImGui.CalcTextSize(caption) + new Vector2(ctx.Px(12f), ctx.Px(4f));
        var center = new Vector2(x, at.Y - ctx.Px(2f)) + size * 0.5f;
        var half = size * 0.5f * pop;
        dl.AddRectFilled(center - half, center + half, ImGui.GetColorU32(UiColors.SparkGold with { W = 0.22f }), ctx.Px(6f));
        dl.AddRect(center - half, center + half, ImGui.GetColorU32(UiColors.SparkGold), ctx.Px(6f), ImDrawFlags.None, ctx.Px(1.5f));
        if (pop > 0.6f)
        {
            dl.AddText(center - ImGui.CalcTextSize(caption) * 0.5f, ImGui.GetColorU32(UiColors.SparkGold), caption);
        }
        if (age > 0f)
        {
            _flights.Burst($"{table.Hand}:{seat.SeatId}", center, 14, ctx.Px(1f), now);
        }
    }

    /// <summary>A small round-cornered tag after the name (the button, the blinds). Returns its width with spacing.</summary>
    private static float Marker(OsAppContext ctx, ImDrawListPtr dl, string text, Vector2 at, Vector4 color)
    {
        var size = ImGui.CalcTextSize(text) + new Vector2(ctx.Px(8f), 0f);
        dl.AddRect(at, at + size, ImGui.GetColorU32(color), ctx.Px(4f), ImDrawFlags.None, ctx.Px(1f));
        dl.AddText(at + new Vector2(ctx.Px(4f), 0f), ImGui.GetColorU32(color), text);
        return size.X + ctx.Px(4f);
    }

    /// <summary>The text cut short with an ellipsis so it fits <paramref name="room"/>.</summary>
    private static string Fit(string text, float room)
    {
        if (ImGui.CalcTextSize(text).X <= room)
        {
            return text;
        }
        for (var length = text.Length - 1; length > 1; length--)
        {
            var cut = text[..length].TrimEnd() + "...";
            if (ImGui.CalcTextSize(cut).X <= room)
            {
                return cut;
            }
        }
        return text[..1] + "...";
    }

    private static void Centered(ImDrawListPtr dl, string text, float left, float width, float y, Vector4 color)
    {
        var w = ImGui.CalcTextSize(text).X;
        dl.AddText(new Vector2(left + (width - w) * 0.5f, y), ImGui.GetColorU32(color), text);
    }
}
