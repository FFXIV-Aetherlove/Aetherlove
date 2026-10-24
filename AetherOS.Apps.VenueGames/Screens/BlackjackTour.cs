using System;
using System.Numerics;
using AetherLove.UI;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace AetherOS.Apps.VenueGames.Screens;

/// <summary>The first-time explainer for Blackjack, in the house onboarding shape: four short pages on the goal,
/// the gil, the moves and the end of a round. Shown once to hosts and players alike, and again from "How
/// Blackjack works".</summary>
internal sealed class BlackjackTour
{
    private const int Steps = 4;
    private readonly Action _done;
    private int _step;

    internal BlackjackTour(Action done)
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
        using (var content = ImRaii.Child("##bjTourContent", new Vector2(0f, MathF.Max(ctx.Px(100f), ImGui.GetWindowSize().Y - top - nav)), false))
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
                OnboardingUi.DrawHero("venuegames_blackjack", FontAwesomeIcon.Dice, UiText.T(ctx, "Blackjack"),
                    UiText.T(ctx, "Get closer to 21 than the dealer without going over."), 36f);
                Row(ctx, FontAwesomeIcon.Users, "Everyone at the table plays on their own phone.");
                Row(ctx, FontAwesomeIcon.Server, "The server shuffles a new shoe every round. Nobody can see the next card.");
                Row(ctx, FontAwesomeIcon.Crown, "The house is the dealer. The host runs the table and does not play.");
                break;
            case 1:
                OnboardingUi.DrawHero("venuegames_blackjack_gil", FontAwesomeIcon.Coins, UiText.T(ctx, "Gil"),
                    UiText.T(ctx, "The app never moves gil. Players and the host trade in the game."), 36f);
                Row(ctx, FontAwesomeIcon.HandHoldingUsd, "Before each round, trade the hand's gil to the host.");
                Row(ctx, FontAwesomeIcon.CheckCircle, "The host marks who paid. Only paid players get cards.");
                Row(ctx, FontAwesomeIcon.Pause, "Not paid? You sit that round out and can play the next one.");
                break;
            case 2:
                OnboardingUi.DrawHero("venuegames_blackjack_moves", FontAwesomeIcon.HandPointer, UiText.T(ctx, "Your turn"),
                    UiText.T(ctx, "Number cards count their number. Faces count 10. An ace counts 1 or 11."), 36f);
                Row(ctx, FontAwesomeIcon.Plus, "Hit takes another card. Stand keeps your hand.");
                Row(ctx, FontAwesomeIcon.AngleDoubleUp, "Double puts in a second stake for exactly one more card.");
                Row(ctx, FontAwesomeIcon.Columns, "Split turns two equal cards into two hands, with a second stake.");
                break;
            default:
                OnboardingUi.DrawHero("venuegames_blackjack_end", FontAwesomeIcon.Trophy, UiText.T(ctx, "After the round"),
                    UiText.T(ctx, "The app shows the host what to trade back to each player."), 36f);
                Row(ctx, FontAwesomeIcon.Star, "A blackjack pays 3 to 2 at most tables. A win pays 1 to 1.");
                Row(ctx, FontAwesomeIcon.Equals, "A tie with the dealer is a push. You get your gil back.");
                Row(ctx, FontAwesomeIcon.Redo, "Every new round starts with paying again.");
                break;
        }
    }

    private static void Row(OsAppContext ctx, FontAwesomeIcon icon, string text) =>
        OnboardingUi.DrawFeatureRow(icon, UiText.T(ctx, text));
}
