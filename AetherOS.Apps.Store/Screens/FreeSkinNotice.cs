using AetherLove.Services.Localization;
using AetherLove.Shared.Store;
using AetherLove.UI;
using AetherLove.Widgets;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace AetherOS.Apps.Store;

/// <summary>The one-time notice that a player's first phone skin is free. Shown over the product page of
/// the first skin they open while the server still marks skins free for them, as an in-page overlay drawn
/// last like the boosts sheet. Seen is a client flag; the gold line on every skin page keeps saying whether
/// the free pick is still open.</summary>
internal sealed class FreeSkinNotice(IAppStorage storage)
{
    internal const string SeenKey = "freeSkinNoticeSeen";

    private bool? _seen;
    private float _panelH;

    public void Draw(StoreProductDto? product)
    {
        _seen ??= storage.Get<bool>(SeenKey);
        if (_seen == true || product is not { ItemKind: StoreItemKind.ThemePack, FreeSkinEligible: true })
        {
            return;
        }
        if (ImGui.IsKeyPressed(ImGuiKey.Escape))
        {
            MarkSeen();
            return;
        }

        var dismissed = SharedUiHelpers.DrawPageOverlayPanel(
            "storeFreeSkin", ImGui.GetWindowPos(), ImGui.GetWindowSize(), ref _panelH, Px(220f), innerW =>
            {
                ModalUi.Header(innerW, FontAwesomeIcon.Gift, Loc.T("os.store_free_skin_title"), StorePalette.Blue);
                ImGui.PushTextWrapPos(innerW);
                ImGui.TextColored(UiColors.Body, Loc.T("os.store_free_skin_body"));
                ImGui.PopTextWrapPos();
                ImGui.Spacing();
                ImGui.Spacing();
                if (ModalUi.Button($"{Loc.T("os.store_free_skin_ok")}##freeSkinOk", innerW))
                {
                    MarkSeen();
                }
            });
        if (dismissed)
        {
            MarkSeen();
        }
    }

    private void MarkSeen()
    {
        _seen = true;
        storage.Set(SeenKey, true);
    }
}
