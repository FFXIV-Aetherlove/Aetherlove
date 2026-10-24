using System;
using System.Numerics;
using System.Threading.Tasks;
using AetherLove.Services.Localization;
using AetherLove.Shared.Yapper;
using AetherLove.UI;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace AetherOS.Apps.Yapper.Screens;

/// <summary>The private bookmarks list.</summary>
internal sealed class BookmarksScreen
{
    private readonly FeedPane _pane;
    private readonly Action _back;
    private readonly Action _openMenu;

    public BookmarksScreen(YapperStore store, Func<DateTimeOffset?, Task<YapPageDto>> loader, Action back, Action openMenu)
    {
        _pane = new FeedPane(store, loader, _ => { });
        _back = back;
        _openMenu = openMenu;
    }

    public void OnShow() => _pane.Refresh();

    public void Draw(OsAppContext ctx, YapCard card)
    {
        YapperChrome.ScreenHeader("yapBookmarks", Loc.T("os.yapper_bookmarks_title"), _back, _openMenu);
        PushScrollbarStyle();
        using (var child = ImRaii.Child("##yapBookmarksList", new Vector2(0f, 0f), false))
        {
            if (child.Success)
            {
                ImGui.Dummy(new Vector2(0f, Px(8f)));
                _pane.DrawCards(ctx, card, "os.yapper_bookmarks_empty");
            }
        }
        PopScrollbarStyle();
    }
}
