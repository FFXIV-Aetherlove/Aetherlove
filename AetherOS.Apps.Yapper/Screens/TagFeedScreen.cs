using System;
using System.Numerics;
using AetherLove.UI;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace AetherOS.Apps.Yapper.Screens;

/// <summary>A hashtag's public timeline.</summary>
internal sealed class TagFeedScreen
{
    private readonly IYapperHost _host;
    private readonly YapperStore _store;
    private readonly Action _back;

    private string _tag = string.Empty;
    private FeedPane? _pane;

    private readonly Action _openMenu;

    public TagFeedScreen(IYapperHost host, YapperStore store, Action back, Action openMenu)
    {
        _host = host;
        _store = store;
        _back = back;
        _openMenu = openMenu;
    }

    public void Open(string tag)
    {
        _tag = tag.TrimStart('#');
        var captured = _tag;
        _pane = new FeedPane(_store, cursor => _host.GetTagFeedAsync(captured, cursor), _ => { });
    }

    public void Draw(OsAppContext ctx, YapCard card)
    {
        YapperChrome.ScreenHeader("yapTag", $"#{_tag}", _back, _openMenu);
        PushScrollbarStyle();
        using (var child = ImRaii.Child("##yapTagList", new Vector2(0f, 0f), false))
        {
            if (child.Success)
            {
                ImGui.Dummy(new Vector2(0f, Px(8f)));
                _pane?.DrawCards(ctx, card, "os.yapper_tag_empty");
            }
        }
        PopScrollbarStyle();
    }
}
