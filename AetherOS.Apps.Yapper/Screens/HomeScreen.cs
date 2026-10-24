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

/// <summary>The Home feed: the Yapper header (menu button, wordmark, activity bell) over the
/// For you and Following tabs, each its own pane with independent scroll and cursor state.</summary>
internal sealed class HomeScreen
{
    public const float HeaderH = 66f;

    /// <summary>Scroll room below the last card, so the floating Yap button never sits on its actions for good.</summary>
    public const float FeedBottomRoom = 74f;

    private readonly FeedPane _following;
    private FeedPane? _forYou;
    private readonly Func<FeedPane?> _forYouFactory;
    private readonly Func<int> _unreadNotifications;
    private readonly Action _openMenu;
    private readonly Action _openActivity;
    private int _tab;

    public HomeScreen(YapperStore store, Func<DateTimeOffset?, Task<YapPageDto>> followingLoader,
        Func<FeedPane?> forYouFactory, Action<Guid> markSeen, Func<int> unreadNotifications,
        Action openMenu, Action openActivity)
    {
        _following = new FeedPane(store, followingLoader, markSeen);
        _forYouFactory = forYouFactory;
        _unreadNotifications = unreadNotifications;
        _openMenu = openMenu;
        _openActivity = openActivity;
    }

    public FeedPane Following => _following;

    public void OnShow()
    {
        if (_following.LoadedOnce)
        {
            _following.Refresh();
        }
        // For You has no cursor: every visit deals a fresh ranked hand.
        if (_forYou is not null)
        {
            _forYou = _forYouFactory();
        }
    }

    public void Draw(OsAppContext ctx, YapCard card)
    {
        DrawHeader();
        var tab = YapperChrome.Tabs("yapHome", [Loc.T("os.yapper_tab_foryou"), Loc.T("os.yapper_tab_following")], _tab);
        if (tab != _tab)
        {
            if (tab == 0 && _forYou is not null)
            {
                _forYou = _forYouFactory();
            }
            _tab = tab;
        }

        PushScrollbarStyle();
        using (var child = ImRaii.Child($"##yapHomeFeed{_tab}", new Vector2(0f, 0f), false))
        {
            if (child.Success)
            {
                ImGui.Dummy(new Vector2(0f, Px(12f)));
                if (_tab == 1)
                {
                    _following.DrawCards(ctx, card, "os.yapper_home_empty");
                }
                else
                {
                    _forYou ??= _forYouFactory();
                    if (_forYou is null)
                    {
                        YapperChrome.CenteredNote(Loc.T("os.yapper_foryou_empty"));
                    }
                    else
                    {
                        _forYou.DrawCards(ctx, card, "os.yapper_foryou_empty");
                    }
                }
                ImGui.Dummy(new Vector2(0f, Px(FeedBottomRoom)));
            }
        }
        PopScrollbarStyle();
    }

    private void DrawHeader()
    {
        var tl = ImGui.GetCursorScreenPos();
        var w = ImGui.GetContentRegionAvail().X;
        var h = Px(HeaderH);
        var pad = Px(16f);
        var dl = ImGui.GetWindowDrawList();

        var menuSize = Px(36f);
        var menuTl = tl + new Vector2(pad - Px(8f), (h - menuSize) * 0.5f);
        ImGui.SetCursorScreenPos(menuTl);
        if (YapperChrome.IconButton("##yapMenu", FontAwesomeIcon.Bars, menuSize, Px(19f)))
        {
            _openMenu();
        }
        DrawWordmark(dl, new Vector2(menuTl.X + menuSize + Px(6f), tl.Y), h);

        var slot = Px(38f);
        var bellTl = tl + new Vector2(w - pad - slot + Px(6f), (h - slot) * 0.5f);
        ImGui.SetCursorScreenPos(bellTl);
        if (YapperChrome.IconButton("##yapBell", FontAwesomeIcon.Bell, slot, Px(18f)))
        {
            _openActivity();
        }
        if (_unreadNotifications() > 0)
        {
            dl.AddCircleFilled(bellTl + new Vector2(slot * 0.5f + Px(8f), slot * 0.5f - Px(9f)), Px(4f),
                YapperTheme.U32(YapperTheme.Accent));
        }

        ImGui.SetCursorScreenPos(tl + new Vector2(0f, h));
        ImGui.Dummy(new Vector2(w, 0f));
    }

    /// <summary>The app icon's outlined Y, traced from <c>appicons/yapper.png</c> in its 256-px units with the
    /// origin at the outline's top-left; points run along the middle of the stroke.</summary>
    private static readonly Vector2[] LogoY =
    [
        new(6f, 6f), new(36f, 6f), new(72f, 60f), new(108f, 6f), new(138f, 6f),
        new(85f, 85.5f), new(85f, 161f), new(59f, 161f), new(59f, 85.5f),
    ];

    private const float LogoYWidth = 144f;
    private const float LogoYHeight = 167f;
    private const float LogoYStroke = 14f;

    /// <summary>"Yapper" with the app icon's outlined Y, in the accent colour, as its first letter.</summary>
    private static void DrawWordmark(ImDrawListPtr dl, Vector2 left, float headerH)
    {
        using (YapperFonts.Get(YapperText.Wordmark)?.Push())
        {
            const string rest = "apper";
            var size = ImGui.CalcTextSize(rest);
            var textY = left.Y + (headerH - size.Y) * 0.5f;
            var baseline = textY + ImGui.GetFont().Ascent;
            var logoH = MathF.Round(ImGui.GetFontSize() * 0.82f);
            var unit = logoH / LogoYHeight;
            var origin = new Vector2(left.X, baseline - logoH);
            foreach (var p in LogoY)
            {
                dl.PathLineTo(origin + p * unit);
            }
            dl.PathStroke(YapperTheme.U32(YapperTheme.Accent), ImDrawFlags.Closed, LogoYStroke * unit);
            dl.AddText(new Vector2(origin.X + LogoYWidth * unit + Px(2f), textY), YapperTheme.U32(YapperTheme.AuthorInk), rest);
        }
    }
}
