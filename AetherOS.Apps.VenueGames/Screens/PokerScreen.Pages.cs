using System;
using System.Linq;
using System.Numerics;
using AetherLove.Shared.VenueGames;
using AetherLove.UI;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.VenueGames.Screens;

/// <summary>The rules editor, the table page and the buttons each person at the table gets.</summary>
internal sealed partial class PokerScreen
{
    private int _raiseTo;
    private (int, int, int) _raiseTurn = (-1, -1, -1);
    private long _scrolledVersion = -1;

    private void DrawRulesEditor(OsAppContext ctx, float width)
    {
        VgUi.Card(ctx, width, w =>
        {
            var buyIn = _draft.BuyIn;
            VgUi.Number(ctx, "Buy-in in gil", "pkBuyIn", ref buyIn, PokerCards.MinBigBlind, PokerCards.MaxChips, w);
            VgUi.Wrapped(ctx, "A player trades this to you and gets the same number of chips.", VgArt.Hint, w);
            var big = _draft.BigBlind;
            ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
            VgUi.Number(ctx, "Big blind", "pkBigBlind", ref big, PokerCards.MinBigBlind, PokerCards.MaxChips, w);
            _draft = new PokerRulesDto(buyIn, big);
            VgUi.Wrapped(ctx, $"The small blind is {Gil(ctx, PokerCards.SmallBlind(_draft))}.", VgArt.Hint, w);
            if (!PokerCards.Valid(_draft))
            {
                VgUi.Wrapped(ctx, "The buy-in must be at least one big blind.", UiColors.Danger, w);
            }
        });
    }

    private void DrawRulesPage(OsAppContext ctx, float width)
    {
        VgUi.Section(ctx, "Table settings");
        DrawRulesEditor(ctx, width);
        var gap = ctx.Px(8f);
        var half = (width - gap) * 0.5f;
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (VgUi.Button(ctx, "Save##pkSaveRules", half, primary: true, enabled: _calls == 0 && PokerCards.Valid(_draft))
            && _table is { } table)
        {
            _storage.Set(RulesKey, _draft);
            Call("PokerSetRulesAsync", [table.TableId, _draft], reply =>
            {
                if (reply.Error == PokerError.None)
                {
                    _editingRules = false;
                }
            });
        }
        ImGui.SameLine(0f, gap);
        if (VgUi.Button(ctx, "Cancel", half))
        {
            _editingRules = false;
        }
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        VgUi.Wrapped(ctx, "A new buy-in counts from the next buy-in. Chips already sold stay as they are.", VgArt.Hint, width);
    }

    private void DrawTablePage(OsAppContext ctx, PokerTableDto table, float width)
    {
        VgUi.Card(ctx, width, w =>
        {
            using (ctx.HeadingFont?.Push())
            {
                VgUi.Wrapped(ctx, $"Table {table.Code}", VgArt.Accent, w);
            }
            VgUi.Wrapped(ctx, $"Buy-in {Gil(ctx, table.Rules.BuyIn)} gil. Blinds {Gil(ctx, PokerCards.SmallBlind(table.Rules))} and {Gil(ctx, table.Rules.BigBlind)}.",
                VgArt.Body, w);
            VgUi.Wrapped(ctx, $"Host: {table.HostName}", VgArt.Hint, w);
        }, VgArt.MutedAccent with { W = 0.45f });

        DrawFelt(ctx, table, width);

        if (_isHost)
        {
            DrawHostControls(ctx, table, width);
        }
        else
        {
            DrawPlayerControls(ctx, table, width);
        }
    }

    private void DrawHostControls(OsAppContext ctx, PokerTableDto table, float width)
    {
        if (table.Phase == PokerPhase.Playing)
        {
            DrawHostDuringPlay(ctx, table, width);
        }
        else
        {
            DrawSeatsBetweenHands(ctx, table, width);
        }
        DrawCashOuts(ctx, table, width);

        VgUi.Section(ctx, "More");
        var gap = ctx.Px(8f);
        var half = (width - gap) * 0.5f;
        var between = table.Phase != PokerPhase.Playing;
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (VgUi.Button(ctx, "Change the blinds", half, enabled: between))
        {
            _draft = table.Rules;
            _editingRules = true;
        }
        ImGui.SameLine(0f, gap);
        if (VgUi.Button(ctx, "Post the table again", half, enabled: _host.InGame))
        {
            PostInvite(table);
        }
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (VgUi.Button(ctx, "How Poker works", half))
        {
            ShowTour();
        }
        ImGui.SameLine(0f, gap);
        if (VgUi.Button(ctx, "Cash out everyone", half, enabled: between && table.Seats.Length > 0 && _calls == 0))
        {
            Call("PokerCashOutAllAsync", [table.TableId]);
        }
        var owing = table.Seats.Any(s => s.Stack > 0) || table.CashOuts.Any(c => !c.Traded);
        if (owing)
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            VgUi.Wrapped(ctx, "Players still have chips or trades. Closing the table deletes this list.", VgArt.Hint, width);
        }
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (VgUi.Button(ctx, "Close the table", width, enabled: _calls == 0))
        {
            var id = table.TableId;
            _calls++;
            _ = _host.PokerClose(id).ContinueWith(task => _inbox.Enqueue(() =>
            {
                _calls--;
                if (task.IsCompletedSuccessfully && task.Result)
                {
                    PostClosed();
                    Forget();
                }
                else
                {
                    _error = "The server did not answer. Try again.";
                }
            }));
        }
    }

    /// <summary>Between hands the host sells chips, cashes players out and deals.</summary>
    private void DrawSeatsBetweenHands(OsAppContext ctx, PokerTableDto table, float width)
    {
        VgUi.Section(ctx, $"Players ({table.Seats.Length} of {PokerCards.MaxSeats})");
        VgUi.Card(ctx, width, w =>
        {
            VgUi.Wrapped(ctx, $"Take {Gil(ctx, table.Rules.BuyIn)} gil from a player by trade. Then tap Paid to give them the chips.",
                VgArt.Body, w);
            if (table.Seats.Length == 0)
            {
                VgUi.Wrapped(ctx, "Nobody has joined yet. Post the table in party chat.", VgArt.Hint, w);
                return;
            }
            var gap = ctx.Px(6f);
            var third = (w - gap * 2f) / 3f;
            foreach (var seat in table.Seats)
            {
                ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
                VgUi.Wrapped(ctx, seat.Name, VgArt.Accent, w);
                VgUi.Wrapped(ctx, $"{Gil(ctx, seat.Stack)} chips. Paid in: {Gil(ctx, seat.BoughtIn)} gil.", VgArt.Hint, w);
                if (VgUi.Button(ctx, $"Paid##pkPaid{seat.SeatId}", third, primary: true, enabled: _calls == 0))
                {
                    Call("PokerBuyInAsync", [table.TableId, seat.SeatId, true]);
                }
                ImGui.SameLine(0f, gap);
                var undo = seat.Stack >= table.Rules.BuyIn && seat.BoughtIn >= table.Rules.BuyIn;
                if (VgUi.Button(ctx, $"Undo##pkUndo{seat.SeatId}", third, enabled: undo && _calls == 0))
                {
                    Call("PokerBuyInAsync", [table.TableId, seat.SeatId, false]);
                }
                ImGui.SameLine(0f, gap);
                if (VgUi.Button(ctx, $"Cash out##pkOut{seat.SeatId}", third, enabled: _calls == 0))
                {
                    Call("PokerCashOutAsync", [table.TableId, seat.SeatId]);
                }
            }
        });
        var ready = table.Seats.Count(s => s.Stack > 0);
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (VgActionButton.Draw(ctx, VgAction.Start, "Deal the next hand##pkDeal", width, enabled: ready >= 2 && _calls == 0))
        {
            Call("PokerDealAsync", [table.TableId]);
        }
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        VgUi.Wrapped(ctx, ready >= 2 ? "Players with no chips sit the hand out." : "Two players need chips before you can deal.",
            VgArt.Hint, width);
    }

    private void DrawHostDuringPlay(OsAppContext ctx, PokerTableDto table, float width)
    {
        if (table.TurnSeat < 0 || table.TurnSeat >= table.Seats.Length)
        {
            return;
        }
        var name = table.Seats[table.TurnSeat].Name;
        VgUi.Card(ctx, width, w =>
        {
            VgUi.Wrapped(ctx, $"Waiting for {name}.", VgArt.Body, w);
            VgUi.Wrapped(ctx, "If a player is away, skip them. They check, or fold if they owe chips.", VgArt.Hint, w);
            if (VgUi.Button(ctx, $"Skip {name}##pkSkip", w, enabled: _calls == 0))
            {
                Call("PokerSkipAsync", [table.TableId]);
            }
        });
    }

    /// <summary>What the host owes each player who left: their chips as gil. A Traded switch keeps count.</summary>
    private void DrawCashOuts(OsAppContext ctx, PokerTableDto table, float width)
    {
        if (table.CashOuts.Length == 0)
        {
            return;
        }
        VgUi.Section(ctx, "Trade back");
        VgUi.Card(ctx, width, w =>
        {
            foreach (var cashOut in table.CashOuts)
            {
                VgUi.Wrapped(ctx, $"Pay {cashOut.Name} {Gil(ctx, cashOut.Amount)} gil.", cashOut.Traded ? VgArt.Hint : VgArt.Accent, w);
                if (DrawToggleSwitch($"##pkTraded{cashOut.Id}", UiText.T(ctx, cashOut.Traded ? "Traded" : "Not traded yet"), cashOut.Traded))
                {
                    Call("PokerSetTradedAsync", [table.TableId, cashOut.Id, !cashOut.Traded]);
                }
                HandOnHover();
                ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
            }
        }, UiColors.SparkGold with { W = 0.5f });
    }

    private void DrawPlayerControls(OsAppContext ctx, PokerTableDto table, float width)
    {
        var index = MySeatIndex();
        if (index < 0)
        {
            return;
        }
        var me = table.Seats[index];
        if (table.Phase == PokerPhase.Playing && table.TurnSeat == index)
        {
            DrawActions(ctx, table, me, width);
        }
        else
        {
            VgUi.Card(ctx, width, w =>
            {
                var turn = table.TurnSeat >= 0 && table.TurnSeat < table.Seats.Length ? table.Seats[table.TurnSeat].Name : null;
                if (table.Phase == PokerPhase.Playing)
                {
                    VgUi.Wrapped(ctx, !me.InHand ? "You sit this hand out."
                        : me.Folded ? "You folded. Wait for the next hand."
                        : turn is null ? "Waiting for the cards." : $"Waiting for {turn}.", VgArt.Body, w);
                }
                else if (table.Phase == PokerPhase.HandOver && me.InHand && FlightsSettled())
                {
                    var net = me.Won - me.InPot;
                    using (ctx.HeadingFont?.Push())
                    {
                        VgUi.Wrapped(ctx, me.Won > 0 ? $"You win {Gil(ctx, me.Won)} chips." : "You lose this hand.",
                            me.Won > 0 ? UiColors.SparkGold : VgArt.Body, w);
                    }
                    if (me.Won > 0 && net != me.Won)
                    {
                        VgUi.Wrapped(ctx, net >= 0 ? $"That is {Gil(ctx, net)} more than you put in." : $"That is {Gil(ctx, -net)} less than you put in.",
                            VgArt.Hint, w);
                    }
                }
                if (table.Phase != PokerPhase.Playing)
                {
                    if (me.Stack == 0)
                    {
                        VgUi.Wrapped(ctx, $"Trade {Gil(ctx, table.Rules.BuyIn)} gil to {table.HostName} to buy in. You get the same number of chips.",
                            VgArt.Body, w);
                        VgUi.Wrapped(ctx, "You play once the host marks you as paid.", VgArt.Hint, w);
                    }
                    else
                    {
                        VgUi.Wrapped(ctx, $"You have {Gil(ctx, me.Stack)} chips. Wait for the host to deal.", VgArt.Hint, w);
                    }
                }
            });
        }

        VgUi.Section(ctx, "More");
        var gap = ctx.Px(8f);
        var half = (width - gap) * 0.5f;
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (VgUi.Button(ctx, "How Poker works", half))
        {
            ShowTour();
        }
        ImGui.SameLine(0f, gap);
        if (VgUi.Button(ctx, "Leave the table", half, enabled: _calls == 0))
        {
            Call("PokerLeaveAsync", [table.TableId]);
        }
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        VgUi.Wrapped(ctx, "When you leave, the host trades your chips back as gil. In a hand, you fold first.", VgArt.Hint, width);
    }

    /// <summary>Fold, check or call, and a raise with its amount. The raise amount starts at the smallest raise
    /// each new turn.</summary>
    private void DrawActions(OsAppContext ctx, PokerTableDto table, PokerSeatDto me, float width)
    {
        var turn = (table.Hand, (int)table.Street, table.CurrentBet);
        var most = me.Bet + me.Stack;
        if (turn != _raiseTurn)
        {
            _raiseTurn = turn;
            _raiseTo = Math.Min(table.MinRaiseTo, most);
        }
        var owed = Math.Min(table.CurrentBet - me.Bet, me.Stack);
        var pot = table.Seats.Sum(s => s.InPot);
        VgUi.Card(ctx, width, w =>
        {
            // The player's own two cards sit at the right of the heading, so they stay in view beside the buttons.
            var cardW = ctx.Px(30f);
            var headTop = ImGui.GetCursorScreenPos();
            var cardsW = cardW * 1.6f;
            for (var c = 0; c < me.Cards.Length; c++)
            {
                CardArt.Draw(ctx, ImGui.GetWindowDrawList(), me.Cards[c],
                    headTop + new Vector2(w - cardsW + cardW * 0.5f + c * cardW * 0.6f, cardW * CardArt.Aspect * 0.5f), cardW, 0f, 1f);
            }
            using (ctx.HeadingFont?.Push())
            {
                VgUi.Wrapped(ctx, "Your turn", VgArt.Accent, w - cardsW - ctx.Px(8f));
            }
            if (HandSentence(me.Cards, table.Board) is { } hand)
            {
                VgUi.Wrapped(ctx, hand, VgArt.Body, w - cardsW - ctx.Px(8f));
            }
            var below = headTop.Y + cardW * CardArt.Aspect + ctx.Px(6f);
            if (ImGui.GetCursorScreenPos().Y < below)
            {
                ImGui.Dummy(new Vector2(0f, below - ImGui.GetCursorScreenPos().Y));
            }
            var ready = FlightsSettled() && _calls == 0;
            var allowed = table.Allowed;
            var gap = ctx.Px(6f);
            var half = (w - gap) * 0.5f;
            if (allowed.Contains(PokerAction.Fold))
            {
                if (VgUi.Button(ctx, "Fold##pkFold", half, enabled: ready))
                {
                    Call("PokerActAsync", [table.TableId, PokerAction.Fold, 0]);
                }
                ImGui.SameLine(0f, gap);
            }
            if (allowed.Contains(PokerAction.Check))
            {
                if (VgUi.Button(ctx, "Check##pkCheck", allowed.Contains(PokerAction.Fold) ? half : w, primary: true, enabled: ready))
                {
                    Call("PokerActAsync", [table.TableId, PokerAction.Check, 0]);
                }
            }
            else if (allowed.Contains(PokerAction.Call))
            {
                var label = owed >= me.Stack ? $"Call {Gil(ctx, owed)} (all in)" : $"Call {Gil(ctx, owed)}";
                if (VgUi.Button(ctx, label + "##pkCall", half, primary: true, enabled: ready))
                {
                    Call("PokerActAsync", [table.TableId, PokerAction.Call, 0]);
                }
            }

            if (allowed.Contains(PokerAction.Raise))
            {
                ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
                var bet = table.CurrentBet == 0;
                VgUi.Number(ctx, bet ? "Bet" : "Raise to", "pkRaiseTo", ref _raiseTo, table.MinRaiseTo, most, w);
                _raiseTo = Math.Clamp(_raiseTo, table.MinRaiseTo, most);
                var third = (w - gap * 2f) / 3f;
                var potTo = table.CurrentBet + pot + Math.Max(0, table.CurrentBet - me.Bet);
                if (VgUi.Button(ctx, "Half##pkHalf", third))
                {
                    _raiseTo = Math.Clamp(table.CurrentBet + (potTo - table.CurrentBet) / 2, table.MinRaiseTo, most);
                }
                ImGui.SameLine(0f, gap);
                if (VgUi.Button(ctx, "Pot##pkPot", third))
                {
                    _raiseTo = Math.Clamp(potTo, table.MinRaiseTo, most);
                }
                ImGui.SameLine(0f, gap);
                if (VgUi.Button(ctx, "All in##pkMax", third))
                {
                    _raiseTo = most;
                }
                var allIn = _raiseTo == most;
                var raiseLabel = allIn ? $"All in ({Gil(ctx, most)})" : bet ? $"Bet {Gil(ctx, _raiseTo)}" : $"Raise to {Gil(ctx, _raiseTo)}";
                if (VgUi.Button(ctx, raiseLabel + "##pkRaise", w, primary: true, enabled: ready))
                {
                    Call("PokerActAsync", [table.TableId, allIn ? PokerAction.AllIn : PokerAction.Raise, allIn ? 0 : _raiseTo]);
                }
            }
            else if (allowed.Contains(PokerAction.AllIn))
            {
                if (VgUi.Button(ctx, $"All in ({Gil(ctx, most)})##pkAllIn", w, enabled: ready))
                {
                    Call("PokerActAsync", [table.TableId, PokerAction.AllIn, 0]);
                }
            }
        }, VgArt.Accent with { W = 0.6f });
        // The felt can push the buttons out of view, so the page scrolls to them once per new turn.
        if (table.Version != _scrolledVersion && FlightsSettled())
        {
            _scrolledVersion = table.Version;
            ImGui.SetScrollHereY(1f);
        }
    }

    /// <summary>A sentence naming the best hand these cards make with the board, or null before the flop.</summary>
    private static string? HandSentence(byte[] hole, byte[] board)
    {
        if (board.Length < 3 || hole.Length < 2 || hole.Any(c => c == BlackjackCards.FaceDown))
        {
            return null;
        }
        var value = PokerCards.Evaluate(hole.Concat(board).ToArray());
        return Royal(value) ? "You have a royal flush." : value.Rank switch
        {
            PokerHandRank.StraightFlush => "You have a straight flush.",
            PokerHandRank.FourOfAKind => "You have four of a kind.",
            PokerHandRank.FullHouse => "You have a full house.",
            PokerHandRank.Flush => "You have a flush.",
            PokerHandRank.Straight => "You have a straight.",
            PokerHandRank.ThreeOfAKind => "You have three of a kind.",
            PokerHandRank.TwoPair => "You have two pair.",
            PokerHandRank.Pair => "You have a pair.",
            _ => "You have high card.",
        };
    }

    private static bool Royal(PokerHandValue value) => value.Rank == PokerHandRank.StraightFlush && (value.Score >> 16 & 0xF) == 14;

    /// <summary>The short label a shown hand gets on the felt.</summary>
    private static string RankLabel(PokerHandRank rank, bool royal) => royal ? "Royal flush" : rank switch
    {
        PokerHandRank.StraightFlush => "Straight flush",
        PokerHandRank.FourOfAKind => "Four of a kind",
        PokerHandRank.FullHouse => "Full house",
        PokerHandRank.Flush => "Flush",
        PokerHandRank.Straight => "Straight",
        PokerHandRank.ThreeOfAKind => "Three of a kind",
        PokerHandRank.TwoPair => "Two pair",
        PokerHandRank.Pair => "Pair",
        _ => "High card",
    };
}
