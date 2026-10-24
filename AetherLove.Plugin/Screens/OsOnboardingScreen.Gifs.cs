using System.Numerics;
using AetherLove.Services.Localization;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using static AetherLove.UI.OnboardingUi;

namespace AetherLove.Screens;

public sealed partial class OsOnboardingScreen
{
    private bool _gifEnable;

    /// <summary>Records the answer either way, so the update offer never re-asks somebody who just said no.</summary>
    private void CommitGifStep()
    {
        var os = Plugin.Configuration.OsSettings;
        os.GifsOfferSeen = true;
        os.GifsEnabled = _gifEnable;
        Plugin.Configuration.Save();
    }

    /// <summary>The GIF opt-in step: what GIFs are, that they come from KLIPY, an outside service that sees the
    /// player's IP address, and an explicit switch that starts off.</summary>
    private void DrawGifs()
    {
        DrawHero("onb_gifs", FontAwesomeIcon.Film, Loc.T("os_onboarding.gifs_title"),
            Loc.T("os_onboarding.gifs_body"), 26f);

        var winW = ImGui.GetWindowSize().X;

        ImGui.SetCursorPosX(Px(16f));
        ImGui.PushTextWrapPos(winW - Px(16f));
        ImGui.TextColored(new Vector4(0.60f, 0.60f, 0.60f, 1f), Loc.T("gif.consent_body"));
        ImGui.PopTextWrapPos();
        ImGui.Dummy(new Vector2(0f, Px(4f)));
        ImGui.SetCursorPosX(Px(16f));
        AetherLove.UI.SharedUiHelpers.DrawTextLink("onbGifPrivacy", Loc.T("gif.privacy_link"),
            AetherLove.Shared.Gifs.GifRules.PrivacyPolicyUrl, ImGui.GetCursorScreenPos());
        ImGui.Dummy(new Vector2(0f, Px(12f)));

        ImGui.SetCursorPosX(Px(16f));
        ImGui.Checkbox(Loc.T("settings.gifs_load"), ref _gifEnable);
        HandOnHover();

        ImGui.Dummy(new Vector2(0f, Px(8f)));
        ImGui.SetCursorPosX(Px(16f));
        ImGui.PushTextWrapPos(winW - Px(16f));
        ImGui.TextColored(new Vector4(0.50f, 0.50f, 0.50f, 1f), Loc.T("os_onboarding.gifs_later"));
        ImGui.PopTextWrapPos();
    }
}
