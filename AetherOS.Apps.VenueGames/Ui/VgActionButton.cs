using System;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.VenueGames.Ui;

internal enum VgAction
{
    Start,
    Roll,
    Tell,
    Players,
    StopRound,
    PostResult,
    Join,
    Watch,
    Leave,
}

internal static class VgActionButton
{
    internal static bool Draw(OsAppContext ctx, VgAction action, string label, float width, bool enabled = true)
    {
        var primary = action is not (VgAction.Watch or VgAction.Leave);
        var clicked = VgUi.Button(ctx, label, width, primary, enabled);
        var separator = label.IndexOf("##", StringComparison.Ordinal);
        var caption = UiText.T(ctx, separator >= 0 ? label[..separator] : label);
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.SetTooltip(caption);
        }
        return clicked;
    }
}
