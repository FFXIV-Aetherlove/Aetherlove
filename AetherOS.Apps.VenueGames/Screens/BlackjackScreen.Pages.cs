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
internal sealed partial class BlackjackScreen
{
    private static readonly string[] ModeLabels = ["American", "European"];
    private static readonly string[] DeckLabels = ["1", "2", "4", "6", "8"];
    private static readonly byte[] DeckCounts = [1, 2, 4, 6, 8];
    private static readonly string[] PayoutLabels = ["3 to 2", "6 to 5"];
    private static readonly string[] Soft17Labels = ["Stands", "Hits"];
    private static readonly string[] DoubleLabels = ["Any two cards", "9 to 11", "10 and 11"];
    private static readonly string[] HandLabels = ["1", "2", "3", "4"];

    private void DrawRulesEditor(OsAppContext ctx, float width)
    {
        VgUi.Card(ctx, width, w =>
        {
            var rules = _draft;
            var mode = (int)rules.Variant;
            VgUi.Label(ctx, "Mode");
            if (VgUi.Choice(ctx, "bjMode", ModeLabels, ref mode, w))
            {
                rules = rules with { Variant = (BlackjackVariant)mode };
            }
            VgUi.Wrapped(ctx, rules.Variant == BlackjackVariant.American
                ? "The dealer takes a second card face down and checks it for blackjack before anyone plays."
                : "The dealer takes a second card after everyone plays. A dealer blackjack also takes doubles and splits.",
                VgArt.Hint, w);

            var stake = rules.Stake;
            ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
            VgUi.Number(ctx, "Gil per hand", "bjStake", ref stake, 1, BlackjackCards.MaxStake, w);
            rules = rules with { Stake = stake };

            var decks = Math.Max(0, Array.IndexOf(DeckCounts, rules.Decks));
            VgUi.Label(ctx, "Decks in the shoe");
            if (VgUi.Choice(ctx, "bjDecks", DeckLabels, ref decks, w))
            {
                rules = rules with { Decks = DeckCounts[decks] };
            }

            var payout = (int)rules.Payout;
            VgUi.Label(ctx, "Blackjack pays");
            if (VgUi.Choice(ctx, "bjPayout", PayoutLabels, ref payout, w))
            {
                rules = rules with { Payout = (BlackjackPayout)payout };
            }

            var soft17 = rules.DealerHitsSoft17 ? 1 : 0;
            VgUi.Label(ctx, "Dealer on soft 17");
            if (VgUi.Choice(ctx, "bjSoft17", Soft17Labels, ref soft17, w))
            {
                rules = rules with { DealerHitsSoft17 = soft17 == 1 };
            }

            var doubling = (int)rules.Double;
            VgUi.Label(ctx, "Double on");
            if (VgUi.Choice(ctx, "bjDouble", DoubleLabels, ref doubling, w))
            {
                rules = rules with { Double = (BlackjackDoubleRule)doubling };
            }

            var hands = rules.MaxHands - 1;
            VgUi.Label(ctx, "Most hands after splits");
            if (VgUi.Choice(ctx, "bjHands", HandLabels, ref hands, w))
            {
                rules = rules with { MaxHands = (byte)(hands + 1) };
            }
            VgUi.Wrapped(ctx, "1 means no splits.", VgArt.Hint, w);

            ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
            rules = Toggle(ctx, "Double after a split", "bjDas", rules.DoubleAfterSplit, rules, (r, v) => r with { DoubleAfterSplit = v });
            rules = Toggle(ctx, "Split aces again", "bjRsa", rules.ResplitAces, rules, (r, v) => r with { ResplitAces = v });
            rules = Toggle(ctx, "Hit split aces", "bjHsa", rules.HitSplitAces, rules, (r, v) => r with { HitSplitAces = v });
            rules = Toggle(ctx, "Late surrender", "bjSur", rules.LateSurrender, rules, (r, v) => r with { LateSurrender = v });
            rules = Toggle(ctx, "Insurance", "bjIns", rules.Insurance, rules, (r, v) => r with { Insurance = v });
            _draft = rules;
        });
    }

    private static BlackjackRulesDto Toggle(OsAppContext ctx, string label, string id, bool value, BlackjackRulesDto rules,
                                            Func<BlackjackRulesDto, bool, BlackjackRulesDto> set)
    {
        var on = value;
        if (ImGui.Checkbox(UiText.T(ctx, label) + "##" + id, ref on))
        {
            rules = set(rules, on);
        }
        HandOnHover();
        return rules;
    }

    private void DrawRulesPage(OsAppContext ctx, float width)
    {
        VgUi.Section(ctx, "Table rules");
        DrawRulesEditor(ctx, width);
        var gap = ctx.Px(8f);
        var half = (width - gap) * 0.5f;
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (VgUi.Button(ctx, "Save the rules", half, primary: true, enabled: _calls == 0) && _table is { } table)
        {
            _storage.Set(RulesKey, _draft);
            Call("BlackjackSetRulesAsync", [table.TableId, _draft], reply =>
            {
                if (reply.Error == BlackjackError.None)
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
    }

    private void DrawTablePage(OsAppContext ctx, BlackjackTableDto table, float width)
    {
        VgUi.Card(ctx, width, w =>
        {
            using (ctx.HeadingFont?.Push())
            {
                VgUi.Wrapped(ctx, $"Table {table.Code}", VgArt.Accent, w);
            }
            VgUi.Wrapped(ctx, $"{Gil(ctx, table.Rules.Stake)} gil a hand. Host: {table.HostName}.", VgArt.Body, w);
            VgUi.Wrapped(ctx, Summary(ctx, table.Rules), VgArt.Hint, w);
            if (table.Round > 0)
            {
                VgUi.Wrapped(ctx, $"Round {table.Round}", VgArt.Hint, w);
            }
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

    /// <summary>The rules in one line, each part translated on its own.</summary>
    private static string Summary(OsAppContext ctx, BlackjackRulesDto rules)
    {
        var parts = new[]
        {
            rules.Variant == BlackjackVariant.American ? "American" : "European",
            rules.Decks == 1 ? "1 deck" : $"{rules.Decks} decks",
            rules.Payout == BlackjackPayout.ThreeToTwo ? "blackjack pays 3 to 2" : "blackjack pays 6 to 5",
            rules.DealerHitsSoft17 ? "dealer hits soft 17" : "dealer stands on soft 17",
        };
        return string.Join(", ", parts.Select(part => UiText.T(ctx, part))) + ".";
    }

    private static string Gil(OsAppContext ctx, int amount) => amount.ToString("N0", ctx.Culture);

    private void DrawHostControls(OsAppContext ctx, BlackjackTableDto table, float width)
    {
        switch (table.Phase)
        {
            case BlackjackPhase.Betting:
                DrawBetting(ctx, table, width);
                break;
            case BlackjackPhase.Insurance:
            case BlackjackPhase.Playing:
                DrawHostDuringPlay(ctx, table, width);
                break;
            case BlackjackPhase.Settled:
                DrawPayouts(ctx, table, width);
                break;
        }

        VgUi.Section(ctx, "More");
        var gap = ctx.Px(8f);
        var half = (width - gap) * 0.5f;
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        var between = table.Phase is BlackjackPhase.Betting or BlackjackPhase.Settled;
        if (VgUi.Button(ctx, "Change the rules", half, enabled: between))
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
        if (VgUi.Button(ctx, "How Blackjack works", half))
        {
            ShowTour();
        }
        ImGui.SameLine(0f, gap);
        if (VgUi.Button(ctx, "Close the table", half, enabled: _calls == 0))
        {
            var id = table.TableId;
            _calls++;
            _ = _host.BlackjackClose(id).ContinueWith(task => _inbox.Enqueue(() =>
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

    /// <summary>The betting list: every seated player with a Paid switch. Only paid players are dealt in, and every
    /// mark clears when the next round starts.</summary>
    private void DrawBetting(OsAppContext ctx, BlackjackTableDto table, float width)
    {
        VgUi.Section(ctx, $"Players ({table.Seats.Length} of {BlackjackCards.MaxSeats})");
        VgUi.Card(ctx, width, w =>
        {
            VgUi.Wrapped(ctx, $"Take {Gil(ctx, table.Rules.Stake)} gil from each player by trade. Then mark them as paid.",
                VgArt.Body, w);
            if (table.Seats.Length == 0)
            {
                VgUi.Wrapped(ctx, "Nobody has joined yet. Post the table in party chat.", VgArt.Hint, w);
                return;
            }
            ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
            foreach (var seat in table.Seats)
            {
                var label = seat.Paid ? $"{seat.Name}: paid" : $"{seat.Name}: not paid";
                if (DrawToggleSwitch($"##bjPaid{seat.SeatId}", UiText.T(ctx, label), seat.Paid))
                {
                    Call("BlackjackSetPaidAsync", [table.TableId, seat.SeatId, !seat.Paid]);
                }
                HandOnHover();
                ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
            }
        });
        var paid = table.Seats.Count(s => s.Paid);
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (VgActionButton.Draw(ctx, VgAction.Start, "Deal the cards##bjDeal", width, enabled: paid > 0 && _calls == 0))
        {
            Call("BlackjackDealAsync", [table.TableId]);
        }
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        VgUi.Wrapped(ctx, paid == 0 ? "Players who have not paid sit this round out." : $"{paid} paid. Players who have not paid sit this round out.",
            VgArt.Hint, width);
    }

    private void DrawHostDuringPlay(OsAppContext ctx, BlackjackTableDto table, float width)
    {
        string? waitingOn = table.Phase == BlackjackPhase.Insurance
            ? string.Join(", ", table.Seats.Where(s => s.InRound && s.Insurance is null).Select(s => s.Name))
            : table.TurnSeat >= 0 && table.TurnSeat < table.Seats.Length ? table.Seats[table.TurnSeat].Name : null;
        if (string.IsNullOrEmpty(waitingOn))
        {
            return;
        }
        VgUi.Card(ctx, width, w =>
        {
            VgUi.Wrapped(ctx, table.Phase == BlackjackPhase.Insurance
                ? $"Waiting for insurance: {waitingOn}."
                : $"Waiting for {waitingOn}.", VgArt.Body, w);
            VgUi.Wrapped(ctx, "If a player is away, skip them. Their hand stands.", VgArt.Hint, w);
            if (VgUi.Button(ctx, table.Phase == BlackjackPhase.Insurance ? "Skip insurance##bjSkip" : $"Skip {waitingOn}##bjSkip", w,
                    enabled: _calls == 0))
            {
                Call("BlackjackSkipAsync", [table.TableId]);
            }
        });
    }

    /// <summary>What to trade back to each player: their stake and winnings, or what they still owe for doubles,
    /// splits and insurance they lost. A Traded switch per player keeps count while the host trades.</summary>
    private void DrawPayouts(OsAppContext ctx, BlackjackTableDto table, float width)
    {
        if (!SettleShown())
        {
            return;
        }
        VgUi.Section(ctx, "Trades after this round");
        VgUi.Card(ctx, width, w =>
        {
            foreach (var seat in table.Seats.Where(s => s.InRound))
            {
                var line = seat.Net switch
                {
                    > 0 => $"Pay {seat.Name} {Gil(ctx, seat.Net)} gil.",
                    < 0 => $"{seat.Name} owes you {Gil(ctx, -seat.Net)} gil.",
                    _ => $"Nothing to trade with {seat.Name}.",
                };
                VgUi.Wrapped(ctx, line, seat.Net > 0 ? VgArt.Accent : VgArt.Body, w);
                if (seat.Net != 0 && DrawToggleSwitch($"##bjDone{seat.SeatId}", UiText.T(ctx, seat.Settled ? "Traded" : "Not traded yet"), seat.Settled))
                {
                    Call("BlackjackSetSettledAsync", [table.TableId, seat.SeatId, !seat.Settled]);
                }
                HandOnHover();
                ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
            }
        }, UiColors.SparkGold with { W = 0.5f });
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (VgActionButton.Draw(ctx, VgAction.PostResult, "Post the results##bjPost", width, enabled: _host.InGame))
        {
            PostResults(table);
        }
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (VgActionButton.Draw(ctx, VgAction.Start, "Next round##bjNext", width, enabled: _calls == 0))
        {
            Call("BlackjackNextRoundAsync", [table.TableId]);
        }
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        VgUi.Wrapped(ctx, "Next round clears every paid mark. Players pay again before you deal.", VgArt.Hint, width);
    }

    private void DrawPlayerControls(OsAppContext ctx, BlackjackTableDto table, float width)
    {
        var index = MySeatIndex();
        var me = index >= 0 ? table.Seats[index] : null;
        if (me is null)
        {
            return;
        }
        switch (table.Phase)
        {
            case BlackjackPhase.Betting:
                VgUi.Card(ctx, width, w =>
                {
                    VgUi.Wrapped(ctx, $"Trade {Gil(ctx, table.Rules.Stake)} gil to {table.HostName} to play the next round.", VgArt.Body, w);
                    VgUi.Wrapped(ctx, me.Paid ? "You are in. Wait for the deal." : "The host has not marked you as paid. You sit out until they do.",
                        me.Paid ? VgArt.Accent : VgArt.Hint, w);
                });
                break;
            case BlackjackPhase.Insurance when me.InRound && me.Insurance is null:
                DrawInsurance(ctx, table, width);
                break;
            case BlackjackPhase.Playing when table.TurnSeat == index:
                DrawActions(ctx, table, width);
                break;
            case BlackjackPhase.Insurance:
            case BlackjackPhase.Playing:
                VgUi.Card(ctx, width, w =>
                {
                    var turn = table.TurnSeat >= 0 && table.TurnSeat < table.Seats.Length ? table.Seats[table.TurnSeat].Name : null;
                    VgUi.Wrapped(ctx, !me.InRound ? "You sit this round out." : turn is null ? "Waiting for the other players." : $"Waiting for {turn}.",
                        VgArt.Hint, w);
                });
                break;
            case BlackjackPhase.Settled when me.InRound && SettleShown():
                VgUi.Card(ctx, width, w =>
                {
                    using (ctx.HeadingFont?.Push())
                    {
                        VgUi.Wrapped(ctx, me.Net switch
                        {
                            > 0 => $"{table.HostName} pays you {Gil(ctx, me.Net)} gil.",
                            < 0 => $"You owe {table.HostName} {Gil(ctx, -me.Net)} gil.",
                            _ => "Nothing to trade this round.",
                        }, me.Net > 0 ? UiColors.SparkGold : VgArt.Body, w);
                    }
                    if (me.Net != 0)
                    {
                        VgUi.Wrapped(ctx, me.Settled ? "The host marked this as traded." : "The trade happens in the game.", VgArt.Hint, w);
                    }
                }, me.Net > 0 ? UiColors.SparkGold with { W = 0.5f } : null);
                break;
        }

        VgUi.Section(ctx, "More");
        var gap = ctx.Px(8f);
        var half = (width - gap) * 0.5f;
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (VgUi.Button(ctx, "How Blackjack works", half))
        {
            ShowTour();
        }
        ImGui.SameLine(0f, gap);
        if (VgUi.Button(ctx, "Leave the table", half, enabled: _calls == 0))
        {
            Call("BlackjackLeaveAsync", [table.TableId], reply =>
            {
                if (reply.Error == BlackjackError.None)
                {
                    Forget();
                }
            });
        }
    }

    private void DrawInsurance(OsAppContext ctx, BlackjackTableDto table, float width)
    {
        var cost = table.Rules.Stake / 2;
        VgUi.Card(ctx, width, w =>
        {
            VgUi.Wrapped(ctx, "The dealer shows an ace. Insurance pays 2 to 1 if the dealer has blackjack.", VgArt.Body, w);
            VgUi.Wrapped(ctx, $"Insurance costs {Gil(ctx, cost)} gil. You settle it with the host after the round.", VgArt.Hint, w);
            var gap = ctx.Px(6f);
            var half = (w - gap) * 0.5f;
            var ready = DealSettled();
            if (VgUi.Button(ctx, "Take insurance", half, primary: true, enabled: ready && _calls == 0))
            {
                Call("BlackjackInsureAsync", [table.TableId, true]);
            }
            ImGui.SameLine(0f, gap);
            if (VgUi.Button(ctx, "No insurance", half, enabled: ready && _calls == 0))
            {
                Call("BlackjackInsureAsync", [table.TableId, false]);
            }
        }, VgArt.Accent with { W = 0.6f });
    }

    private static readonly (BlackjackAction Action, string Label)[] ActionLabels =
    [
        (BlackjackAction.Hit, "Hit"),
        (BlackjackAction.Stand, "Stand"),
        (BlackjackAction.Double, "Double"),
        (BlackjackAction.Split, "Split"),
        (BlackjackAction.Surrender, "Surrender"),
    ];

    private void DrawActions(OsAppContext ctx, BlackjackTableDto table, float width)
    {
        VgUi.Card(ctx, width, w =>
        {
            using (ctx.HeadingFont?.Push())
            {
                VgUi.Wrapped(ctx, "Your turn", VgArt.Accent, w);
            }
            var me = table.Seats[table.TurnSeat];
            if (me.Hands.Length > 1)
            {
                VgUi.Wrapped(ctx, $"Hand {table.TurnHand + 1} of {me.Hands.Length}", VgArt.Hint, w);
            }
            var ready = DealSettled();
            var shown = ActionLabels.Where(a => table.Allowed.Contains(a.Action)).ToArray();
            var gap = ctx.Px(6f);
            var columns = Math.Min(2, shown.Length);
            var bw = (w - gap * (columns - 1)) / Math.Max(1, columns);
            for (var i = 0; i < shown.Length; i++)
            {
                if (i % columns != 0)
                {
                    ImGui.SameLine(0f, gap);
                }
                var (action, label) = shown[i];
                var extra = action is BlackjackAction.Double or BlackjackAction.Split
                    ? $" (+{Gil(ctx, table.Rules.Stake)} gil)"
                    : "";
                if (VgUi.Button(ctx, UiText.T(ctx, label) + extra + $"##bjAct{(int)action}", bw,
                        primary: action is BlackjackAction.Hit or BlackjackAction.Stand, enabled: ready && _calls == 0))
                {
                    Call("BlackjackActAsync", [table.TableId, action]);
                }
            }
            if (shown.Any(a => a.Action is BlackjackAction.Double or BlackjackAction.Split))
            {
                VgUi.Wrapped(ctx, "Double and split put another stake on the table. You settle it with the host after the round.",
                    VgArt.Hint, w);
            }
        }, VgArt.Accent with { W = 0.6f });
        // The felt can push the buttons out of view, so the page scrolls to them once per new turn.
        var turn = (table.Round, table.TurnSeat, table.TurnHand);
        if (turn != _scrolledTurn && DealSettled())
        {
            _scrolledTurn = turn;
            ImGui.SetScrollHereY(1f);
        }
    }

    private (int, int, int) _scrolledTurn = (-1, -1, -1);
}
