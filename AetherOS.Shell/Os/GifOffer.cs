using System;
using System.Numerics;
using AetherLove.Services;
using AetherLove.Services.Localization;
using AetherLove.UI;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace AetherLove.Os;

/// <summary>The one-time GIF opt-in for phones that predate the feature, shaped like
/// <see cref="TranslationOffer"/>: what GIFs are, that they come from KLIPY, an outside service that sees the
/// player's IP address, and an explicit switch that starts off. A fresh phone never sees this; the OS
/// onboarding's own GIF step marks the offer seen. Continue records the answer either way.</summary>
public sealed class GifOffer
{
    private float _in;
    private bool _enable;

    /// <summary>Whether the offer owns the screen. The caller keeps it off the boot intro, transitions, the
    /// tour and the other offers.</summary>
    public bool Active
    {
        get
        {
            var os = UiHost.Configuration.OsSettings;
            return !os.GifsOfferSeen && !os.GifsEnabled;
        }
    }

    public void Draw(Vector2 contentTL, Vector2 contentBR)
    {
        if (!Active)
        {
            return;
        }

        var size = contentBR - contentTL;
        ImGui.SetCursorScreenPos(contentTL);
        using var layer = ImRaii.Child("##gifOffer", size, false,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoBackground);
        if (!layer)
        {
            return;
        }

        var t = ThemeService.Current;
        var dl = ImGui.GetWindowDrawList();
        _in = AccessibilityService.ReduceMotion
            ? 1f
            : MathF.Min(1f, _in + (ImGui.GetIO().DeltaTime * 3.2f));
        var ease = 1f - MathF.Pow(1f - _in, 3f);

        dl.AddRectFilled(contentTL, contentBR, OsDraw.Black(ease));
        OsDraw.RoundedGradient(dl, contentTL, contentBR, 0f,
            t.SecondaryStart with { W = 0.40f }, t.SecondaryEnd with { W = 0.14f }, ease);

        var pad = Px(18f);
        var innerW = size.X - (pad * 2f);
        var top = contentTL.Y + Px(22f) + ((1f - ease) * Px(14f));

        var glyphC = new Vector2(contentTL.X + (size.X * 0.5f), top + Px(14f));
        dl.AddCircleFilled(glyphC, Px(20f), ImGui.ColorConvertFloat4ToU32(t.Accent with { W = 0.18f * ease }), 32);
        IconDraw.AddCentered(dl, FontAwesomeIcon.Film, Px(19f), glyphC,
            ImGui.ColorConvertFloat4ToU32(t.Accent with { W = 0.95f * ease }));

        var title = Loc.T("os.gif_offer_title");
        using (UiFonts.H2?.Push())
        {
            var titleSz = ImGui.CalcTextSize(title);
            dl.AddText(new Vector2(contentTL.X + ((size.X - titleSz.X) * 0.5f), top + Px(42f)),
                OsDraw.White(0.98f * ease), title);
        }

        var body = Loc.T("os.gif_offer_body") + "\n\n" + Loc.T("gif.consent_body");
        var bodyTL = new Vector2(contentTL.X + pad, top + Px(76f));
        var bodyH = ImGui.CalcTextSize(body, false, innerW).Y * 0.88f;
        dl.AddText(ImGui.GetFont(), ImGui.GetFontSize() * 0.88f, bodyTL, OsDraw.White(0.62f * ease), body, innerW);

        var linkTL = new Vector2(contentTL.X + pad, bodyTL.Y + bodyH + Px(10f));
        var linkH = SharedUiHelpers.DrawTextLink("gifOfferPrivacy", Loc.T("gif.privacy_link"),
            AetherLove.Shared.Gifs.GifRules.PrivacyPolicyUrl, linkTL, ease);

        var rowTL = new Vector2(contentTL.X + pad, linkTL.Y + linkH + Px(16f));
        var rowH = Px(40f);
        ImGui.SetCursorScreenPos(rowTL);
        if (ImGui.InvisibleButton("##gifOfferEnable", new Vector2(innerW, rowH)))
        {
            _enable = !_enable;
        }
        var hovered = ImGui.IsItemHovered();
        if (hovered)
        {
            SharedUiHelpers.HandOnHover();
        }
        dl.AddRectFilled(rowTL, rowTL + new Vector2(innerW, rowH),
            OsDraw.White((hovered ? 0.10f : 0.06f) * ease), Px(12f));
        dl.AddText(new Vector2(rowTL.X + Px(12f), rowTL.Y + (rowH - ImGui.GetTextLineHeight()) * 0.5f),
            OsDraw.White((_enable ? 0.97f : 0.7f) * ease), Loc.T("settings.gifs_load"));
        DrawSwitch(dl, new Vector2(rowTL.X + innerW - Px(34f), rowTL.Y + rowH * 0.5f), _enable, ease);

        var buttonH = Px(42f);
        var buttonTL = new Vector2(contentTL.X + pad, contentBR.Y - buttonH - Px(16f));
        ImGui.SetCursorScreenPos(buttonTL);
        var pressed = ImGui.InvisibleButton("##gifOfferGo", new Vector2(innerW, buttonH));
        var goHovered = ImGui.IsItemHovered();
        if (goHovered)
        {
            SharedUiHelpers.HandOnHover();
        }
        dl.AddRectFilled(buttonTL, buttonTL + new Vector2(innerW, buttonH),
            ImGui.ColorConvertFloat4ToU32(t.Accent with { W = (goHovered ? 0.95f : 0.82f) * ease }),
            buttonH * 0.5f);
        var goLabel = Loc.T(_enable ? "os.translate_offer_enable_go" : "os.translate_offer_skip_go");
        var goSz = ImGui.CalcTextSize(goLabel);
        dl.AddText(buttonTL + (new Vector2(innerW, buttonH) - goSz) * 0.5f, OsDraw.White(0.98f * ease), goLabel);
        if (pressed)
        {
            Commit();
        }
    }

    private void Commit()
    {
        var os = UiHost.Configuration.OsSettings;
        os.GifsOfferSeen = true;
        os.GifsEnabled = _enable;
        UiHost.Configuration.Save();
        _in = 0f;
    }

    private static void DrawSwitch(ImDrawListPtr dl, Vector2 centre, bool on, float ease)
    {
        var t = ThemeService.Current;
        var w = Px(42f);
        var h = Px(23f);
        var tl = centre - new Vector2(w * 0.5f, h * 0.5f);
        var br = tl + new Vector2(w, h);
        dl.AddRectFilled(tl, br,
            on ? ImGui.ColorConvertFloat4ToU32(t.Accent with { W = 0.85f * ease }) : OsDraw.White(0.16f * ease),
            h * 0.5f);
        var knob = new Vector2(on ? br.X - (h * 0.5f) : tl.X + (h * 0.5f), centre.Y);
        dl.AddCircleFilled(knob, (h * 0.5f) - Px(2.5f), OsDraw.White(0.96f * ease), 24);
    }
}
