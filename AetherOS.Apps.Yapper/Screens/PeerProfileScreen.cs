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

/// <summary>Another user's profile: header with follow/bell/overflow actions, counts, bio, joined
/// date and their posts. NSFW-matrix mismatches render the blurred variant with a reveal step.</summary>
internal sealed class PeerProfileScreen
{
    private readonly IYapperHost _host;
    private readonly YapperStore _store;
    private readonly YapperMediaCache _mediaCache;
    private readonly Action _back;
    private readonly YapperSheet _sheet;

    private Guid _profileId;
    private volatile YapperProfileViewDto? _view;
    private volatile bool _loading;
    private volatile string? _error;
    private readonly FeedPane?[] _panes = new FeedPane?[3];
    private bool _revealed;

    public PeerProfileScreen(IYapperHost host, YapperStore store, YapperMediaCache mediaCache, Action back,
        Action<Guid> openDm, Action<Guid, string> report, Action<Guid, string, bool, Action> moderate,
        Action<Guid, bool> openFollowList, Action onFollowChanged, Action<YapDto> openYap, YapperSheet sheet)
    {
        _openYap = openYap;
        _host = host;
        _store = store;
        _mediaCache = mediaCache;
        _back = back;
        _sheet = sheet;
        _openDm = openDm;
        _report = report;
        _moderate = moderate;
        _openFollowList = openFollowList;
        _onFollowChanged = onFollowChanged;
    }

    private readonly Action<Guid> _openDm;
    private readonly Action<Guid, string> _report;

    /// <summary>Profile id, handle, whether it is a block, and what to do once it goes through.</summary>
    private readonly Action<Guid, string, bool, Action> _moderate;
    private readonly Action<Guid, bool> _openFollowList;
    private readonly Action _onFollowChanged;
    private readonly Action<YapDto> _openYap;

    private static readonly YapperProfileTab[] Tabs = [YapperProfileTab.Posts, YapperProfileTab.Replies, YapperProfileTab.Media];
    private int _tab;

    private PinnedYapSlot? _pinnedSlot;

    public void Open(Guid profileId)
    {
        _profileId = profileId;
        _view = null;
        _error = null;
        _revealed = false;
        _tab = 0;
        for (var i = 0; i < Tabs.Length; i++)
        {
            var tab = Tabs[i];
            _panes[i] = new FeedPane(_store,
                cursor => _host.GetProfileYapsAsync(profileId, tab, cursor), _ => { });
        }
        _pinnedSlot = new PinnedYapSlot(_host, _store);
        Refresh();
    }

    private void Refresh()
    {
        if (_loading)
        {
            return;
        }
        _loading = true;
        var id = _profileId;
        _ = Task.Run(async () =>
        {
            try
            {
                _view = await _host.GetProfileAsync(id).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _error = AetherLove.Services.HubErrorText.Localize(ex);
            }
            finally
            {
                _loading = false;
            }
        });
    }

    public void Draw(OsAppContext ctx, YapCard card)
    {
        var pad = Px(16f);
        var view = _view;
        YapperChrome.ScreenHeader("yapPeer", view?.DisplayName ?? Loc.T("os.yapper_menu_profile"), _back,
            view is null ? null : () => OpenOptions(view));

        if (view is null)
        {
            YapperChrome.CenteredNote(_error ?? Loc.T("os.yapper_loading"));
            return;
        }
        if (view.Handicapped && !_revealed)
        {
            YapperChrome.CenteredNote(Loc.T("os.yapper_profile_nsfw"));
            return;
        }

        PushScrollbarStyle();
        using var scroll = ImRaii.Child("##yapPeerScroll", new Vector2(0f, 0f), false);
        if (!scroll.Success)
        {
            PopScrollbarStyle();
            return;
        }
        var winW = ImGui.GetWindowSize().X;
        var dl = ImGui.GetWindowDrawList();
        var origin = ImGui.GetCursorScreenPos();
        var bannerTex = view.Banner is { Length: > 0 } bannerBytes
            ? _mediaCache.GetInline($"peer_banner_{view.ProfileId:N}", bannerBytes)?.GetWrapOrDefault()
            : null;
        YapperUi.DrawBanner(dl, origin, winW, bannerTex);
        var avatarCenter = YapperUi.DrawProfileAvatar(dl, _mediaCache, origin, pad, view.ProfileId, view.Avatar,
            view.DisplayName, view.FrameRef);
        var avatarR = Px(YapperUi.ProfileAvatarR);

        var btnH = Px(34f);
        var rowY = origin.Y + Px(YapperUi.BannerH) + Px(10f);
        var pillLabel = Loc.T(view.FollowedByMe ? "os.yapper_unfollow" : "os.yapper_follow");
        float pillW;
        using (YapperFonts.Get(YapperText.Control)?.Push())
        {
            pillW = ImGui.CalcTextSize(pillLabel).X + Px(34f);
        }
        var x = origin.X + winW - pad - pillW;
        ImGui.SetCursorScreenPos(new Vector2(x, rowY));
        var followClicked = view.FollowedByMe
            ? YapperChrome.SoftButton("##yapPeerFollow", pillLabel, new Vector2(pillW, btnH))
            : YapperChrome.PrimaryButton("##yapPeerFollow", pillLabel, new Vector2(pillW, btnH));
        if (followClicked)
        {
            ToggleFollow(view);
        }
        x -= btnH + Px(8f);
        if (x > avatarCenter.X + avatarR)
        {
            ImGui.SetCursorScreenPos(new Vector2(x, rowY));
            if (YapperChrome.SoftButton("##yapPeerDm", string.Empty, new Vector2(btnH, btnH), icon: FontAwesomeIcon.Envelope))
            {
                _openDm(view.ProfileId);
            }
        }
        ImGui.SetCursorScreenPos(origin + new Vector2(0f, Px(YapperUi.BannerH) + avatarR * 2f - Px(30f) + Px(12f)));
        ImGui.Dummy(new Vector2(winW, 0f));

        YapperUi.DrawIdentity("yapPeer", pad, winW, view.DisplayName, view.Handle, view.FollowsMe, view.Bio, view.JoinedAtUtc,
            view.FollowingCount, view.FollowerCount,
            () => _openFollowList(view.ProfileId, false), () => _openFollowList(view.ProfileId, true));

        var labels = new string[Tabs.Length];
        for (var i = 0; i < Tabs.Length; i++)
        {
            labels[i] = YapperUi.ProfileTabLabel(Tabs[i]);
        }
        _tab = YapperChrome.Tabs("yapPeer", labels, _tab);
        ImGui.Dummy(new Vector2(0f, Px(10f)));
        if (Tabs[_tab] == YapperProfileTab.Media)
        {
            _panes[_tab]?.DrawMediaMosaic(ctx, _mediaCache, "os.yapper_peer_empty", _openYap);
        }
        else
        {
            if (Tabs[_tab] == YapperProfileTab.Posts && _panes[_tab] is { } postsPane)
            {
                _pinnedSlot?.Draw(ctx, card, view.PinnedYapId);
                postsPane.ExcludeId = view.PinnedYapId;
            }
            _panes[_tab]?.DrawCards(ctx, card, "os.yapper_peer_empty");
        }
        PopScrollbarStyle();
    }

    /// <summary>The peer's options sheet: mute or unmute, block, report.</summary>
    private void OpenOptions(YapperProfileViewDto view)
    {
        _sheet.Open("@" + view.Handle, width =>
        {
            var current = _view ?? view;
            if (YapperChrome.SheetRow("##yapPeerMute", FontAwesomeIcon.VolumeMute,
                    Loc.T(current.MutedByMe ? "os.yapper_menu_unmute" : "os.yapper_menu_mute"), width, chevron: false))
            {
                _sheet.Close();
                if (current.MutedByMe)
                {
                    // Unmuting gives nothing away and undoes itself, so it asks nothing.
                    _view = current with { MutedByMe = false };
                    _ = Task.Run(() => _host.SetMuteAsync(current.ProfileId, false, default));
                }
                else
                {
                    _moderate(current.ProfileId, current.Handle, false, () => _view = current with { MutedByMe = true });
                }
            }
            if (YapperChrome.SheetRow("##yapPeerBlock", FontAwesomeIcon.Ban, Loc.T("os.yapper_menu_block"), width,
                    danger: true, chevron: false))
            {
                _sheet.Close();
                _moderate(current.ProfileId, current.Handle, true, _back);
            }
            if (YapperChrome.SheetRow("##yapPeerReport", FontAwesomeIcon.Flag, Loc.T("os.yapper_menu_report"), width,
                    danger: true, chevron: false))
            {
                _sheet.Close();
                _report(current.ProfileId, current.Handle);
            }
        });
    }

    private void ToggleFollow(YapperProfileViewDto view)
    {
        var target = !view.FollowedByMe;
        _view = view with
        {
            FollowedByMe = target,
            FollowerCount = Math.Max(0, view.FollowerCount + (target ? 1 : -1)),
        };
        _ = Task.Run(async () =>
        {
            try
            {
                if (target)
                {
                    await _host.FollowAsync(view.ProfileId).ConfigureAwait(false);
                }
                else
                {
                    await _host.UnfollowAsync(view.ProfileId).ConfigureAwait(false);
                }
                _onFollowChanged();
            }
            catch (Exception)
            {
                _view = view;
            }
        });
    }
}
