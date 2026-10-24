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

/// <summary>The caller's own profile hub: header with handle, bio, counts and joined date, the
/// Posts/Replies/Media tabs, and the bookmarks entry.</summary>
internal sealed class ProfileScreen
{
    private static readonly YapperProfileTab[] Tabs =
        [YapperProfileTab.Posts, YapperProfileTab.Replies, YapperProfileTab.Liked, YapperProfileTab.Media];

    private readonly IYapperHost _host;
    private readonly YapperStore _store;
    private readonly YapperMediaCache _mediaCache;
    private readonly Func<YapperMyProfileDto?> _me;
    private readonly Action _refresh;
    private readonly Action _openBookmarks;
    private readonly Action _openSettings;
    private readonly Action _openEditProfile;
    private readonly Action _back;
    private readonly Action _openMenu;
    private readonly Action<bool> _openFollowList;
    private readonly ImageSourceSheet _imageSheet;
    private readonly Action<Action<string>> _pickFromPhotos;
    private readonly Action<YapDto> _openYap;
    private readonly FeedPane[] _panes;
    private readonly PinnedYapSlot _pinnedSlot;
    private int _tab;

    public ProfileScreen(IYapperHost host, YapperStore store, YapperMediaCache mediaCache,
        Func<YapperMyProfileDto?> me, Action refresh, Action openBookmarks, Action openSettings,
        Action<bool> openFollowList, ImageSourceSheet imageSheet, Action<Action<string>> pickFromPhotos,
        Action<YapDto> openYap, Action openEditProfile, Action back, Action openMenu)
    {
        _openYap = openYap;
        _host = host;
        _store = store;
        _mediaCache = mediaCache;
        _me = me;
        _refresh = refresh;
        _openBookmarks = openBookmarks;
        _openSettings = openSettings;
        _openEditProfile = openEditProfile;
        _back = back;
        _openMenu = openMenu;
        _openFollowList = openFollowList;
        _imageSheet = imageSheet;
        _pickFromPhotos = pickFromPhotos;
        _panes = new FeedPane[Tabs.Length];
        for (var i = 0; i < Tabs.Length; i++)
        {
            var tab = Tabs[i];
            _panes[i] = new FeedPane(store,
                cursor => LoadTabAsync(tab, cursor), _ => { });
        }
        _pinnedSlot = new PinnedYapSlot(host, store);
    }

    public FeedPane PostsPane => _panes[0];

    /// <summary>Re-pulls every loaded tab so posts made since the last visit appear.</summary>
    public void OnShow()
    {
        foreach (var pane in _panes)
        {
            if (pane.LoadedOnce)
            {
                pane.Refresh();
            }
        }
    }

    /// <summary>Routes a fresh own yap into the tabs it belongs to.</summary>
    public void NotifyPosted(YapDto dto)
    {
        var tab = dto.Kind == YapKind.Reply ? YapperProfileTab.Replies : YapperProfileTab.Posts;
        _panes[Array.IndexOf(Tabs, tab)].Prepend(dto.Id);
        if (dto.Media.Length > 0 || dto.Gif is not null)
        {
            _panes[Array.IndexOf(Tabs, YapperProfileTab.Media)].Prepend(dto.Id);
        }
    }

    private async Task<YapPageDto> LoadTabAsync(YapperProfileTab tab, DateTimeOffset? cursor)
    {
        var me = _me() ?? throw new InvalidOperationException("No profile.");
        return await _host.GetProfileYapsAsync(me.ProfileId, tab, cursor).ConfigureAwait(false);
    }

    public void Draw(OsAppContext ctx, YapCard card)
    {
        YapperChrome.ScreenHeader("yapProfile", Loc.T("os.yapper_menu_profile"), _back, _openMenu);
        var me = _me();
        if (me is null)
        {
            _refresh();
            YapperChrome.CenteredNote(Loc.T("os.yapper_loading"));
            return;
        }

        var pad = Px(16f);
        PushScrollbarStyle();
        using var scroll = ImRaii.Child("##yapProfileScroll", new Vector2(0f, 0f), false);
        if (!scroll.Success)
        {
            PopScrollbarStyle();
            return;
        }
        var winW = ImGui.GetWindowSize().X;

        DrawBannerHeader(ctx, me, winW, pad);
        YapperUi.DrawIdentity("yapMy", pad, winW, me.DisplayName, me.Handle, false, me.Bio, me.JoinedAtUtc,
            me.FollowingCount, me.FollowerCount, () => _openFollowList(false), () => _openFollowList(true));

        var labels = new string[Tabs.Length];
        for (var i = 0; i < Tabs.Length; i++)
        {
            labels[i] = YapperUi.ProfileTabLabel(Tabs[i]);
        }
        _tab = YapperChrome.Tabs("yapProfile", labels, _tab);
        ImGui.Dummy(new Vector2(0f, Px(10f)));
        if (Tabs[_tab] == YapperProfileTab.Media)
        {
            _panes[_tab].DrawMediaMosaic(ctx, _mediaCache, "os.yapper_profile_empty", _openYap);
        }
        else
        {
            if (Tabs[_tab] == YapperProfileTab.Posts)
            {
                _pinnedSlot.Draw(ctx, card, me.PinnedYapId);
                _panes[_tab].ExcludeId = me.PinnedYapId;
            }
            _panes[_tab].DrawCards(ctx, card, "os.yapper_profile_empty");
        }
        PopScrollbarStyle();
    }

    /// <summary>The banner with the avatar straddling its lower edge, and the owner's actions to the right: edit
    /// profile, bookmarks and settings. Clicking the banner or avatar opens the forced-aspect pick-and-crop and
    /// uploads the result.</summary>
    private void DrawBannerHeader(OsAppContext ctx, YapperMyProfileDto me, float winW, float pad)
    {
        const float BannerAspect = 3f / 8f;
        var dl = ImGui.GetWindowDrawList();
        var bannerH = Px(YapperUi.BannerH);
        var origin = ImGui.GetCursorScreenPos();

        ImGui.SetCursorScreenPos(origin);
        if (ImGui.InvisibleButton("##yapBannerEdit", new Vector2(winW, bannerH)) && !_uploading)
        {
            PickAndUpload(ctx, banner: true, BannerAspect);
        }
        var bannerHovered = ImGui.IsItemHovered();
        if (bannerHovered)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        }
        var bannerTex = me.Banner is { Length: > 0 } bannerBytes
            ? _mediaCache.GetInline("my_banner", bannerBytes)?.GetWrapOrDefault()
            : null;
        YapperUi.DrawBanner(dl, origin, winW, bannerTex);
        if (bannerHovered || bannerTex is null)
        {
            IconDraw.AddCentered(dl, FontAwesomeIcon.Camera, Px(16f), origin + new Vector2(winW * 0.5f, bannerH * 0.5f),
                ImGui.GetColorU32(new Vector4(1f, 1f, 1f, bannerHovered ? 0.85f : 0.4f)));
        }

        var avatarR = Px(YapperUi.ProfileAvatarR);
        var avatarCenter = origin + new Vector2(pad + avatarR, bannerH + avatarR - Px(30f));
        ImGui.SetCursorScreenPos(avatarCenter - new Vector2(avatarR, avatarR));
        if (ImGui.InvisibleButton("##yapAvatarEdit", new Vector2(avatarR * 2f, avatarR * 2f)) && !_uploading)
        {
            PickAndUpload(ctx, banner: false, aspect: 1f);
        }
        var avatarHovered = ImGui.IsItemHovered();
        if (avatarHovered)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        }
        YapperUi.DrawProfileAvatar(dl, _mediaCache, origin, pad, me.ProfileId, me.Avatar, me.DisplayName, me.EquippedFrameRef);
        if (avatarHovered)
        {
            IconDraw.AddCentered(dl, FontAwesomeIcon.Camera, Px(14f), avatarCenter, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.9f)));
        }

        var btnH = Px(34f);
        var rowY = origin.Y + bannerH + Px(10f);
        var x = origin.X + winW - pad;
        x -= btnH;
        ImGui.SetCursorScreenPos(new Vector2(x, rowY));
        if (YapperChrome.SoftButton("##yapSettingsOpen", string.Empty, new Vector2(btnH, btnH), icon: FontAwesomeIcon.Cog))
        {
            _openSettings();
        }
        x -= btnH + Px(8f);
        ImGui.SetCursorScreenPos(new Vector2(x, rowY));
        if (YapperChrome.SoftButton("##yapBookmarksOpen", string.Empty, new Vector2(btnH, btnH), icon: FontAwesomeIcon.Bookmark))
        {
            _openBookmarks();
        }
        float editW;
        using (YapperFonts.Get(YapperText.Control)?.Push())
        {
            editW = ImGui.CalcTextSize(Loc.T("os.yapper_edit_profile")).X + Px(30f);
        }
        x -= editW + Px(8f);
        if (x > avatarCenter.X + avatarR + Px(8f))
        {
            ImGui.SetCursorScreenPos(new Vector2(x, rowY));
            if (YapperChrome.SoftButton("##yapEditProfile", Loc.T("os.yapper_edit_profile"), new Vector2(editW, btnH)))
            {
                _openEditProfile();
            }
        }

        ImGui.SetCursorScreenPos(origin + new Vector2(0f, bannerH + avatarR * 2f - Px(30f) + Px(12f)));
        ImGui.Dummy(new Vector2(winW, 0f));
    }

    private bool _uploading;
    private IImageEffects? _effects;

    private void PickAndUpload(OsAppContext ctx, bool banner, float aspect)
    {
        var caps = ctx.Capabilities;
        _effects = caps.Effects;
        var request = new AetherOS.Sdk.ImageCropRequest(
            Loc.T("os.yapper_pick_image"), "Images{.png,.jpg,.jpeg,.webp}",
            Loc.T(banner ? "os.yapper_crop_banner" : "os.yapper_crop_avatar"),
            aspect,
            banner ? 600 : 100,
            banner ? 225 : 100);
        _imageSheet.Open(
            onSelfie: () => caps.Camera.Capture(
                new AetherOS.Sdk.CameraRequest(aspect, banner ? 600 : 100),
                shot => Upload(banner, shot.Path, shot.Crop)),
            onPhotos: () => _pickFromPhotos(path => caps.Images.CropFile(path, request,
                cropped => Upload(banner, cropped.Path, cropped.Crop))),
            onFile: () => caps.Images.PickAndCrop(request,
                cropped => Upload(banner, cropped.Path, cropped.Crop)));
    }

    /// <summary>Oversized picks are downscaled host-side before upload (the server re-encodes the banner
    /// to 1500x500 and the avatar to 100x100 anyway), so a raw screenshot can never trip the server's
    /// input-size cap.</summary>
    private void Upload(bool banner, string path, Vector4 crop)
    {
        const int UploadMaxWidth = 1920;
        const int UploadMaxHeight = 1080;
        _uploading = true;
        if (_effects is not { } effects)
        {
            UploadPrepared(banner, path, crop);
            return;
        }
        effects.PrepareUpload(path, UploadMaxWidth, UploadMaxHeight, (prepared, scale) =>
        {
            if (prepared is null)
            {
                _uploading = false;
                return;
            }
            UploadPrepared(banner, prepared, crop * scale);
        });
    }

    private void UploadPrepared(bool banner, string path, Vector4 crop)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                var bytes = System.IO.File.ReadAllBytes(path);
                var upload = new AetherLove.Shared.Profile.PhotoUploadDto(
                    Convert.ToBase64String(bytes),
                    (int)crop.X, (int)crop.Y, (int)crop.Z, (int)crop.W,
                    false);
                if (banner)
                {
                    await _host.SetBannerAsync(upload).ConfigureAwait(false);
                }
                else
                {
                    await _host.SetAvatarAsync(upload).ConfigureAwait(false);
                }
                _refresh();
            }
            catch (Exception)
            {
            }
            finally
            {
                _uploading = false;
            }
        });
    }

}
