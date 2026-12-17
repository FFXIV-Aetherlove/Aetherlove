using System;
using System.Numerics;
using AetherLove.UI;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace AetherOS.Apps.VenueGames.Screens;

/// <summary>The first-time explainer for Poker, in the house onboarding shape: four short pages on the game, the
/// chips, the moves and the hands. Shown once to hosts and players alike, and again from "How Poker works".</summary>
internal sealed class PokerTour
{
    private const int Steps = 4;
    private readonly Action _done;
    private int _step;

    internal PokerTour(Action done)
    {
        _done = done;
    }

    internal void Restart()
    {
        _step = 0;
    }

    internal void Draw(OsAppContext ctx)
    {
        if (OnboardingUi.DrawProgress(_step, Steps, _step > 0))
        {
            _step--;
        }
        var top = ctx.Px(34f);
        var nav = ctx.Px(62f);
        ImGui.SetCursorPos(new Vector2(0f, top));
        using (var content = ImRaii.Child("##pkTourContent", new Vector2(0f, MathF.Max(ctx.Px(100f), ImGui.GetWindowSize().Y - top - nav)), false))
        {
            if (content.Success)
            {
                DrawStep(ctx);
            }
        }
        var last = _step == Steps - 1;
        ImGui.SetCursorPos(new Vector2(0f, ImGui.GetWindowSize().Y - ctx.Px(54f)));
        if (OnboardingUi.DrawPrimaryButton(UiText.T(ctx, last ? "Got it" : "Next"), true))
        {
            if (last)
            {
                _step = 0;
                _done();
                return;
            }
            _step++;
        }
    }

    private void DrawStep(OsAppContext ctx)
    {
        switch (_step)
        {
            case 0:
                OnboardingUi.DrawHero("venuegames_poker", FontAwesomeIcon.Dice, ctx.Localize("os.venuegames_poker"),
                    UiText.T(ctx, "Texas Hold'em. Make the best hand of five from your two cards and the five shared cards."), 36f);
                Row(ctx, FontAwesomeIcon.Users, "Everyone at the table plays on their own phone.");
                Row(ctx, FontAwesomeIcon.Server, "The server shuffles a new deck every hand. Only you see your two cards.");
                Row(ctx, FontAwesomeIcon.Crown, "The host runs the table and does not play.");
                break;
            case 1:
                OnboardingUi.DrawHero("venuegames_poker_chips", FontAwesomeIcon.Coins, UiText.T(ctx, "Chips"),
                    UiText.T(ctx, "One chip is one gil. The app never moves gil. You trade in the game."), 36f);
                Row(ctx, FontAwesomeIcon.HandHoldingUsd, "Trade the buy-in to the host. The host gives you the same number of chips.");
                Row(ctx, FontAwesomeIcon.SignOutAlt, "When you leave, the host trades your chips back as gil.");
                Row(ctx, FontAwesomeIcon.Redo, "Out of chips? Buy in again between hands.");
                break;
            case 2:
                OnboardingUi.DrawHero("venuegames_poker_moves", FontAwesomeIcon.HandPointer, UiText.T(ctx, "Your turn"),
                    UiText.T(ctx, "Two players post blinds. Then everyone bets in turn, four times a hand."), 36f);
                Row(ctx, FontAwesomeIcon.Times, "Fold gives up the hand. Check passes when nobody has bet.");
                Row(ctx, FontAwesomeIcon.Equals, "Call matches the bet. Bet or raise makes it bigger.");
                Row(ctx, FontAwesomeIcon.AngleDoubleUp, "All in puts in every chip you have.");
                break;
            default:
                OnboardingUi.DrawHero("venuegames_poker_hands", FontAwesomeIcon.Trophy, UiText.T(ctx, "Who wins"),
                    UiText.T(ctx, "The best hand takes the pot. If everyone else folds, you win without showing."), 36f);
                Row(ctx, FontAwesomeIcon.Star, "Best first: royal flush, straight flush, four of a kind, full house.");
                Row(ctx, FontAwesomeIcon.ListOl, "Then flush, straight, three of a kind, two pair, a pair, high card.");
                Row(ctx, FontAwesomeIcon.Columns, "Equal hands split the pot. The app works out every side pot.");
                break;
        }
    }

    private static void Row(OsAppContext ctx, FontAwesomeIcon icon, string text) =>
        OnboardingUi.DrawFeatureRow(icon, UiText.T(ctx, text));
}
