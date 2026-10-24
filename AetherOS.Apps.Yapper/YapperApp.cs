using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using AetherLove.Services;
using AetherLove.Services.Localization;
using AetherLove.Shared.Yapper;
using AetherOS.Apps.Yapper.Screens;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace AetherOS.Apps.Yapper;

/// <summary>Yapper: the microblogging + gallery social app. Bottom nav: Home, Explore, Inbox, You, with a floating
/// Yap button on Home and the activity bell in Home's header. A missing Yapper profile routes into onboarding
/// first. The whole app draws in the player's own accent over a tinted charcoal background.</summary>
public sealed class YapperApp : IAetherApp, IAppSettings
{
    internal enum View { Home, Explore, Profile, Onboarding, Tour, Compose, Detail, Bookmarks, PeerProfile, TagFeed, Settings, Messages, DmChat, FollowList, Activity }

    private const int BackStackCap = 16;

    private readonly Func<string> _name;
    private readonly Func<bool> _available;
    private readonly IYapperHost _host;
    private readonly IAppStorage _storage;
    private readonly YapperStore _store = new();
    private readonly YapperMediaCache _mediaCache;
    private readonly MediaViewer _mediaViewer;
    private readonly YapCard _yapCard;
    private readonly HomeScreen _home;
    private readonly ExploreScreen _explore;
    private readonly NotificationsScreen _notifications;
    private readonly ProfileScreen _profile;
    private readonly OnboardingScreen _onboarding;
    private readonly TourScreen _tour;
    private readonly ComposeScreen _compose;
    private readonly YapDetailScreen _detail;
    private readonly BookmarksScreen _bookmarks;
    private readonly PeerProfileScreen _peerProfile;
    private readonly FollowListScreen _followList;
    private readonly ImageSourceSheet _imageSheet = new();
    private Action<string>? _pendingPhotoPick;
    private readonly AetherLove.Services.VenueShareContext _venueShare;
    private readonly AetherLove.Services.LevemeteShareContext _levemeteShare;

    /// <summary>An embed card tap: hand off to the owning app with a back leg to Yapper.</summary>
    private void OpenEmbed(YapEmbedDto embed)
    {
        if (embed.Kind == YapEmbedKind.Venue)
        {
            _venueShare.PendingOpenVenueId = embed.Id;
            _venueShare.PendingOpenReturnApp = Id;
            _shell?.OpenApp("places");
        }
        else if (embed.Kind == YapEmbedKind.LevemeteAd)
        {
            _levemeteShare.PendingOpenLevemeteId = embed.Id;
            _levemeteShare.PendingOpenReturnApp = Id;
            _shell?.OpenApp("levemetes");
        }
        else if (embed.Kind == YapEmbedKind.Poll)
        {
            _shell?.SendIntent("news", OsIntents.CreateReturn(OsIntents.OpenPoll, embed.Id, Id));
        }
    }
    private readonly TagFeedScreen _tagFeed;
    private readonly SettingsScreen _settings;
    private readonly ReportOverlay _reportOverlay;
    private readonly ConfirmOverlay _confirmOverlay = new();
    private readonly DmStore _dms = new();
    private readonly MessagesScreen _messages;
    private readonly DmChatScreen _dmChat;
    private bool _dmKeysEnsured;
    private int _dmKeysEnsuring;

    private readonly YapperSheet _sheet = new();
    private readonly YapperAppearanceUi _appearanceUi = new();
    private YapperAppearance _appearance;
    private bool _appearanceStored;
    private bool _appearanceDirty;
    private double _appearanceChangedAt;
    private bool _colorPromptShown;

    private readonly List<View> _backStack = [];
    private readonly AetherLove.UI.EntranceAnimation _entrance = new();
    private View _view = View.Home;
    private YapperMyProfileDto? _me;
    private bool _meLoading;
    private bool _meLoaded;
    private bool _tourSeen;
    private bool _tourSeenLoaded;

    public YapperApp(Func<string> name, Func<bool> available, IYapperHost host, IAppCapabilities caps,
        AetherLove.Services.VenueShareContext venueShare, AetherLove.Services.LevemeteShareContext levemeteShare)
    {
        _name = name;
        _available = available;
        _host = host;
        _venueShare = venueShare;
        _levemeteShare = levemeteShare;
        _storage = caps.Storage("yapper");
        YapperFonts.Preload();
        var storedLook = _storage.Get<YapperAppearance>(YapperAppearance.StorageKey);
        _appearanceStored = storedLook is not null;
        _appearance = storedLook?.Sanitized() ?? YapperAppearance.Default;
        _mediaCache = new YapperMediaCache(host, System.IO.Path.Combine(_storage.Directory, "MediaCache"));
        _mediaViewer = new MediaViewer(_mediaCache);
        _reportOverlay = new ReportOverlay(host, caps.Gifs);
        _translate = new AetherLove.UI.TranslateUi("yapper", caps.Translation,
            () => _shell?.SendIntent("settings", OsIntents.CreateReturn(OsIntents.OpenTranslationSettings, "yapper")));
        _gifs = new AetherLove.UI.GifPicker(caps.Gifs,
            () => _shell?.SendIntent("settings", OsIntents.CreateReturn(OsIntents.OpenGifSettings, "yapper")));
        _notifications = new NotificationsScreen(host, _mediaCache, OpenYapById, OpenPeerProfile,
            () => OpenFollowList(_me?.ProfileId, true), OnInboxRead, Back, OpenMenu);
        host.NotificationReceived += OnNotificationPush;
        _yapCard = new YapCard(host, _store, _mediaCache, _translate, _gifs, _sheet,
            () => _me?.ProfileId,
            OpenDetail,
            dto => OpenCompose(ComposeScreen.Mode.Reply, dto),
            dto => OpenCompose(ComposeScreen.Mode.Quote, dto),
            dto => OpenCompose(ComposeScreen.Mode.Edit, dto),
            _ => Back(),
            OpenPeerProfile,
            _mediaViewer.Open,
            dto => _reportOverlay.OpenForYap(dto),
            // Leaving the thread on the way out: the roll-up is a feed effect, and staying would leave the
            // yap you just acted on sitting there as if nothing happened.
            (author, block) => ConfirmModerate(author.ProfileId, author.Handle, block,
                () => { if (_view == View.Detail) { Back(); } }),
            OpenEmbed,
            () => _me?.PinnedYapId,
            SetPinned);
        _home = new HomeScreen(_store, c => host.GetFollowingFeedAsync(c), CreateForYouPane, MarkSeen,
            () => _me?.UnreadNotifications ?? 0, OpenMenu, () => Navigate(View.Activity));
        _explore = new ExploreScreen(host, _store, _mediaCache, () => _me?.ProfileId, OpenTag, OpenPeerProfile, OnFollowChanged, Back, OpenMenu);
        _profile = new ProfileScreen(host, _store, _mediaCache, () => _me, RefreshMe,
            () => Navigate(View.Bookmarks), () => Navigate(View.Settings),
            followers => OpenFollowList(_me?.ProfileId, followers), _imageSheet, RequestPhotoPick, OpenDetail,
            OpenEditProfile, Back, OpenMenu);
        _followList = new FollowListScreen(host, _mediaCache, () => _me?.ProfileId, Back, OpenPeerProfile, OnFollowChanged);
        _onboarding = new OnboardingScreen(host, OnOnboarded, () => _appearance, SetAppearance, () => _phoneTheme);
        _tour = new TourScreen(FinishTour);
        _compose = new ComposeScreen(host, _store, _mediaCache, () => _me, OnPosted, Back, _imageSheet, RequestPhotoPick, _gifs);
        _detail = new YapDetailScreen(host, _store, _yapCard, _mediaCache, () => _me, Back, OpenMenu,
            (target, draft) =>
            {
                _compose.Open(ComposeScreen.Mode.Reply, target, draft);
                Navigate(View.Compose);
            },
            reply =>
            {
                _profile.NotifyPosted(reply);
                RefreshMe();
            });
        _bookmarks = new BookmarksScreen(_store, c => host.GetBookmarksAsync(c), Back, OpenMenu);
        _peerProfile = new PeerProfileScreen(host, _store, _mediaCache, Back, OpenDmChat,
            (profileId, handle) => _reportOverlay.OpenForProfile(profileId, handle),
            ConfirmModerate,
            (profileId, followers) => OpenFollowList(profileId, followers), OnFollowChanged, OpenDetail, _sheet);
        _tagFeed = new TagFeedScreen(host, _store, Back, OpenMenu);
        _settings = new SettingsScreen(host, _mediaCache, () => _me, me => _me = me, Back,
            (title, body, confirmLabel, danger, onConfirm) =>
                _confirmOverlay.Open(title, body, confirmLabel, danger, onConfirm),
            OnProfileDeleted, () => _appearance, SetAppearance, () => _phoneTheme);
        _messages = new MessagesScreen(host, _dms, _mediaCache, OpenDmChat, Back, OpenMenu);
        _dmChat = new DmChatScreen(host, _dms, _mediaCache, _translate, () => _me?.ProfileId, Back, OpenPeerProfile,
            caps, _gifs);
        host.DmImageRemoved += imageId => _dmChat.OnDmImageRemoved(imageId);
        _dmChat.PickFromPhotos = RequestPhotoPick;
        host.DmReceived += OnDmPush;
        host.DmRead += payload => _dms.ApplyPeerRead(payload.PeerProfileId, payload.MessageIds, payload.ReadAtUtc);
        host.DmReaction += payload => _dms.ApplyReaction(payload.MessageId, payload.ProfileId, payload.Token, payload.Added);
        host.DmPinned += payload => _dms.ApplyPin(payload.MessageId, payload.PinnedAtUtc);
        host.DmDeleted += payload => _dms.ApplyDeleted(payload.MessageId);
    }

    internal void OpenDmChat(Guid peerProfileId)
    {
        _dmChat.Open(peerProfileId);
        Navigate(View.DmChat);
    }

    private void OnDmPush(YapperDmPushDto payload)
    {
        var peerId = payload.Sender.ProfileId;
        var chatOpen = _view == View.DmChat && _dmChat.PeerId == peerId;
        _dms.Append(peerId, payload.Message, payload.Sender, countUnread: !chatOpen);
        if (chatOpen)
        {
            _dmChat.NotifyIncoming();
            return;
        }
        _shell?.PostNotification(Id, Name,
            string.Format(AetherLove.Services.Localization.Loc.T("os.yapper_dm_notif"), payload.Sender.DisplayName),
            () =>
            {
                _shell?.OpenApp(Id);
                OpenDmChat(peerId);
            },
            $"yap:dm:{peerId:N}");
    }

    /// <summary>For You deals a fresh ranked hand per refresh (no keyset), filtering what this session
    /// already reported as seen.</summary>
    private FeedPane? CreateForYouPane() =>
        new(_store, async _ => new YapPageDto(
            await _host.GetForYouFeedAsync(RecentSeen()).ConfigureAwait(false), null), MarkSeen);

    private Guid[] RecentSeen()
    {
        lock (_seenPending)
        {
            return _seenReported.Count == 0 ? [] : _seenReported.TakeLast(256).ToArray();
        }
    }

    /// <summary>Asks first, then mutes or blocks and clears the author off every open feed. The server only
    /// applies either on the next fetch, so the roll-up is what makes the action visibly land.</summary>
    private void ConfirmModerate(Guid profileId, string handle, bool block, Action? onDone = null)
    {
        _confirmOverlay.Open(
            string.Format(Loc.T(block ? "os.yapper_confirm_block_title" : "os.yapper_confirm_mute_title"), handle),
            Loc.T(block ? "os.yapper_confirm_block_body" : "os.yapper_confirm_mute_body"),
            Loc.T(block ? "os.yapper_menu_block" : "os.yapper_menu_mute"),
            block,
            () =>
            {
                _store.BeginVanish(profileId, ImGui.GetTime());
                _ = Task.Run(async () =>
                {
                    try
                    {
                        if (block)
                        {
                            await _host.BlockAsync(profileId).ConfigureAwait(false);
                        }
                        else
                        {
                            await _host.SetMuteAsync(profileId, true).ConfigureAwait(false);
                        }
                    }
                    catch (Exception)
                    {
                    }
                });
                onDone?.Invoke();
            });
    }

    internal void OpenPeerProfile(Guid profileId)
    {
        if (profileId == _me?.ProfileId)
        {
            Navigate(View.Profile);
            return;
        }
        _peerProfile.Open(profileId);
        Navigate(View.PeerProfile);
    }

    internal void OpenTag(string tag)
    {
        _tagFeed.Open(tag);
        Navigate(View.TagFeed);
    }

    internal void OpenYapById(Guid yapId)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                var dto = await _host.GetYapAsync(yapId).ConfigureAwait(false);
                _store.Upsert(dto);
                OpenDetail(dto);
            }
            catch (Exception)
            {
            }
        });
    }

    private const string NotifTag = "yap:notif";
    private IOsShell? _shell;
    private readonly AetherLove.UI.TranslateUi _translate;

    /// <summary>The one GIF picker every Yapper screen shares; only the visible screen can open it, and the
    /// app draws it once per frame above the content.</summary>
    private readonly AetherLove.UI.GifPicker _gifs;

    private void OnInboxRead()
    {
        if (_me is { } me)
        {
            _me = me with { UnreadNotifications = 0 };
        }
        _shell?.DismissByTag(NotifTag);
    }

    private void OnNotificationPush(YapperNotificationPushDto payload)
    {
        if (_view == View.Activity)
        {
            // The inbox is on screen: absorb the push as already-read (server included), so neither
            // the badges nor the OS notification ever blip.
            _notifications.ApplyPush(payload.Notification with { Read = true });
            _ = Task.Run(() => _host.MarkNotificationsReadAsync(default));
            return;
        }
        if (_me is { } me)
        {
            _me = me with { UnreadNotifications = payload.Unread };
        }
        _notifications.ApplyPush(payload.Notification);
        _shell?.PostNotification(Id,
            Name,
            Screens.NotificationsScreen.Headline(payload.Notification),
            OpenNotificationsTab,
            NotifTag);
    }

    private readonly HashSet<Guid> _seenReported = [];
    private readonly List<Guid> _seenPending = [];
    private DateTime _seenLastFlush = DateTime.UtcNow;

    private void MarkSeen(Guid id)
    {
        lock (_seenPending)
        {
            if (!_seenReported.Add(id))
            {
                return;
            }
            _seenPending.Add(id);
        }
    }

    private void FlushSeen(bool force)
    {
        Guid[] batch;
        lock (_seenPending)
        {
            var due = force || _seenPending.Count >= 25
                || (DateTime.UtcNow - _seenLastFlush).TotalSeconds >= 15;
            if (!due || _seenPending.Count == 0)
            {
                return;
            }
            batch = _seenPending.ToArray();
            _seenPending.Clear();
            _seenLastFlush = DateTime.UtcNow;
        }
        _ = Task.Run(() => _host.ReportViewsAsync(batch, default));
    }

    internal YapperStore Store => _store;
    internal YapCard Card => _yapCard;

    internal void OpenCompose(ComposeScreen.Mode mode, YapDto? target)
    {
        _compose.Open(mode, target);
        Navigate(View.Compose);
    }

    internal void OpenDetail(YapDto dto)
    {
        // Descending from one yap into a reply keeps its own chain: Navigate is a no-op when the view is
        // already Detail, so the view back stack cannot represent a step within the thread.
        _detail.Open(dto, descend: _view == View.Detail);
        Navigate(View.Detail);
    }

    private void OnPosted(YapDto dto)
    {
        Back();
        // Bump the parent's counters in the store so every already-drawn card reflects the new
        // reply/repost without waiting for a refetch.
        if (dto.Kind == YapKind.Reply && dto.ParentYapId is { } parentId)
        {
            _store.Update(parentId, p => p with { ReplyCount = p.ReplyCount + 1 });
        }
        else if (dto.Kind == YapKind.Repost && dto.RepostOf is { } repostOf)
        {
            // One repost per person: a quote from someone who already reposted doesn't bump the count.
            _store.Update(repostOf.Id, p => p.RepostedByMe
                ? p
                : p with { RepostedByMe = true, RepostCount = p.RepostCount + 1 });
        }
        _detail.NotifyPosted(dto);
        _profile.NotifyPosted(dto);
        if (dto.Kind == YapKind.Post || (dto.Kind == YapKind.Repost && dto.Text is not null))
        {
            OpenDetail(dto);
        }
        RefreshMe();
    }

    public string Id => "yapper";
    public string Name => _name();
    public FontAwesomeIcon Icon => FontAwesomeIcon.CommentDots;
    public Vector4 TileTop => new(0.36f, 0.62f, 0.98f, 1f);
    public Vector4 TileBottom => new(0.12f, 0.28f, 0.62f, 1f);
    public int Badge => (_me?.UnreadNotifications ?? 0) + _dms.TotalUnread();
    public bool HasSurface => true;
    public bool Available => _available();
    public bool RequiresConnection => true;
    public bool LocksShell => _view is View.Onboarding;

    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Strings => Localization.AppStrings.Packs;

    /// <summary>The cursor Yapper asked for on its last frame, so a journey can prove a control shows the hand.</summary>
    public IReadOnlyDictionary<string, string>? DebugState => new Dictionary<string, string>
    {
        ["cursor"] = _lastCursor.ToString(),
    };

    private ImGuiMouseCursor _lastCursor;

    public void Open()
    {
    }

    public void OnForeground()
    {
        RefreshMe();
        // Walking out of the wizard means leaving it, not pausing it: coming back starts at the first step.
        if (_view == View.Onboarding)
        {
            _onboarding.OnShow();
        }
        if (_view == View.Home)
        {
            _home.OnShow();
        }
    }

    /// <summary>Publishes the DM keypair as soon as a profile is known, so peers can message this user
    /// before they ever open the Messages tab. Marked ensured only on success: a failed attempt runs
    /// again on the next profile refresh, and the host keeps retrying on its own in between.</summary>
    private async Task EnsureDmKeysAsync()
    {
        if (_dmKeysEnsured || Interlocked.CompareExchange(ref _dmKeysEnsuring, 1, 0) != 0)
        {
            return;
        }
        try
        {
            if (await _host.EnsureDmKeysAsync().ConfigureAwait(false))
            {
                _dmKeysEnsured = true;
                _messages.Refresh();
            }
        }
        catch (Exception)
        {
        }
        finally
        {
            Interlocked.Exchange(ref _dmKeysEnsuring, 0);
        }
    }

    public void OnBackground()
    {
        FlushSeen(force: true);
        if (_appearanceDirty)
        {
            FlushAppearance(force: true);
        }
    }

    public void Draw(OsAppContext ctx)
    {
        _shell = ctx.Shell;
        _phoneTheme = ctx.Theme;
        YapperTheme.Apply(_appearance, ctx.Theme);
        var winPos = ImGui.GetWindowPos();
        YapperTheme.DrawBackground(ImGui.GetWindowDrawList(), winPos, winPos + ImGui.GetWindowSize());
        AetherLove.Emoji.Segments.SegmentText.HighlightHashtags = true;
        AetherLove.Emoji.Segments.SegmentText.OnHashtagClick = OpenTag;
        AetherLove.Emoji.Segments.SegmentText.HighlightMentions = true;
        AetherLove.Emoji.Segments.SegmentText.OnMentionClick = OpenMention;
        AetherLove.Emoji.Segments.SegmentText.HighlightColor = YapperTheme.U32(YapperTheme.Accent);
        var font = YapperFonts.Get(YapperText.Body)?.Push();
        ImGui.PushStyleColor(ImGuiCol.Text, YapperTheme.Ink);
        try
        {
            DrawCore(ctx);
        }
        finally
        {
            ImGui.PopStyleColor();
            font?.Dispose();
            AetherLove.Emoji.Segments.SegmentText.HighlightHashtags = false;
            AetherLove.Emoji.Segments.SegmentText.OnHashtagClick = null;
            AetherLove.Emoji.Segments.SegmentText.HighlightMentions = false;
            AetherLove.Emoji.Segments.SegmentText.OnMentionClick = null;
            AetherLove.Emoji.Segments.SegmentText.HighlightColor = null;
        }
    }

    private void DrawCore(OsAppContext ctx)
    {
        _store.ViewerBlursNsfw = _me?.BlurNsfw ?? false;
        _store.ViewerProfileId = _me?.ProfileId;
        if (!_meLoaded)
        {
            DrawLoading(ctx);
            return;
        }
        if (_me is null && _view != View.Onboarding)
        {
            _view = View.Onboarding;
            _onboarding.OnShow();
        }
        if (_view == View.Home && _me is not null && ShouldAutoRunTour())
        {
            _view = View.Tour;
            _tour.OnShow();
        }
        if (_me is not null && _pendingShare is { } pendingShare)
        {
            _pendingShare = null;
            _compose.OpenShare(pendingShare.Kind, pendingShare.RefId, pendingShare.Title ?? string.Empty);
            Navigate(View.Compose);
        }
        if (_me is not null && _pendingPhotoShare is { } pendingPhoto)
        {
            _pendingPhotoShare = null;
            _compose.OpenWithImage(pendingPhoto);
            Navigate(View.Compose);
        }

        if (_me is not null && _view == View.Home && !_appearanceStored && !_colorPromptShown && !_sheet.IsOpen)
        {
            _colorPromptShown = true;
            OpenColorPrompt();
        }

        var navH = HasBottomNav(_view) ? Px(NavH) : 0f;
        var contentH = ImGui.GetWindowSize().Y - navH;
        ImGui.SetCursorPos(Vector2.Zero);
        // Pinned headers: every screen with a header scrolls its body in its own child, so the host never scrolls.
        var contentFlags = _view is View.Home or View.Activity or View.Explore or View.Messages or View.Bookmarks or View.Compose or View.Detail
            or View.TagFeed or View.FollowList
            ? ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse
            : ImGuiWindowFlags.None;
        using (var content = Dalamud.Interface.Utility.Raii.ImRaii.Child(
            "##yapperContent", new Vector2(0f, contentH), false, contentFlags))
        {
            if (content.Success)
            {
                _entrance.BeginFrame();
                switch (_view)
                {
                    case View.Home:
                        _home.Draw(ctx, _yapCard);
                        break;
                    case View.Explore:
                        _explore.Draw(ctx, _yapCard, _store);
                        break;
                    case View.Profile:
                        _profile.Draw(ctx, _yapCard);
                        break;
                    case View.Bookmarks:
                        _bookmarks.Draw(ctx, _yapCard);
                        break;
                    case View.PeerProfile:
                        _peerProfile.Draw(ctx, _yapCard);
                        break;
                    case View.FollowList:
                        _followList.Draw(ctx);
                        break;
                    case View.TagFeed:
                        _tagFeed.Draw(ctx, _yapCard);
                        break;
                    case View.Settings:
                        _settings.Draw(ctx);
                        break;
                    case View.Messages:
                        _messages.Draw(ctx);
                        break;
                    case View.DmChat:
                        _dmChat.Draw(ctx);
                        break;
                    case View.Onboarding:
                        _onboarding.Draw(ctx);
                        break;
                    case View.Tour:
                        _tour.Draw(ctx);
                        break;
                    case View.Compose:
                        _compose.Draw(ctx);
                        break;
                    case View.Detail:
                        _detail.Draw(ctx);
                        break;
                    case View.Activity:
                        _notifications.Draw(ctx);
                        break;
                }
                _entrance.EndFrame();
            }
        }

        if (navH > 0f)
        {
            DrawBottomNav(navH);
        }
        if (_view == View.Home)
        {
            DrawYapButton(navH);
        }
        _sheet.Draw();
        _reportOverlay.Draw(ctx);
        _confirmOverlay.Draw(ctx);
        _translate.DrawConsentOverlay(ImGui.GetWindowPos(), ImGui.GetWindowSize());
        _gifs.Draw(ImGui.GetWindowPos(), ImGui.GetWindowSize());
        _imageSheet.Draw(ctx);
        _mediaViewer.Draw();
        FlushSeen(force: false);
        FlushAppearance(force: false);
        _lastCursor = ImGui.GetMouseCursor();
    }

    private const float NavH = 68f;

    private static bool HasBottomNav(View view) =>
        view is not (View.Onboarding or View.Tour or View.Compose or View.Detail or View.DmChat);

    public IReadOnlyList<string> AcceptedShareTypes =>
        [ShareTypes.Venue, ShareTypes.Levemete, ShareTypes.Party, ShareTypes.Photo, ShareTypes.Poll];

    public void OnIntent(OsIntent intent)
    {
        if (intent.Type == OsIntents.PhotoPicked && OsIntents.TryGetPath(intent, out var photoPath))
        {
            var pending = _pendingPhotoPick;
            _pendingPhotoPick = null;
            pending?.Invoke(photoPath);
            return;
        }
        if (intent.Type == ShareIntent.Type && ShareIntent.TryUnwrap(intent, out var picture)
            && picture.Type == ShareTypes.Photo && picture.LocalPath is { Length: > 0 } picturePath)
        {
            // A shared picture is a yap with the picture attached; the profile gate is the same as any share.
            if (_me is null)
            {
                _pendingPhotoShare = picturePath;
                return;
            }
            _compose.OpenWithImage(picturePath);
            Navigate(View.Compose);
            return;
        }
        if (intent.Type == ShareIntent.Type && ShareIntent.TryUnwrap(intent, out var shared)
            && Guid.TryParse(shared.RefId, out var refId))
        {
            // A party invite goes to a DM, not a yap: the code is for people you pick, not the feed. It is
            // staged as input text for the next opened chat; the messages list is the picker.
            if (shared.Type == ShareTypes.Party)
            {
                if (shared.Subtitle.Length > 0)
                {
                    _dmChat.PendingParty = (refId, shared.Subtitle);
                    Navigate(View.Messages);
                }
                return;
            }
            var kind = shared.Type switch
            {
                ShareTypes.Venue => YapEmbedKind.Venue,
                ShareTypes.Levemete => YapEmbedKind.LevemeteAd,
                ShareTypes.Poll => YapEmbedKind.Poll,
                _ => YapEmbedKind.None,
            };
            if (kind == YapEmbedKind.None)
            {
                return;
            }
            if (_me is null)
            {
                // Cold start: the profile hasn't loaded yet; Draw consumes this once it has.
                _pendingShare = (kind, refId, shared.Title);
                return;
            }
            _compose.OpenShare(kind, refId, shared.Title);
            Navigate(View.Compose);
        }
    }

    private (YapEmbedKind Kind, Guid RefId, string? Title)? _pendingShare;
    private string? _pendingPhotoShare;

    internal void Navigate(View view)
    {
        if (view == _view)
        {
            return;
        }
        if (view == View.Home)
        {
            _home.OnShow();
        }
        if (view == View.Bookmarks)
        {
            _bookmarks.OnShow();
        }
        if (view == View.Explore)
        {
            _explore.OnShow();
        }
        if (view == View.Settings)
        {
            _settings.OnShow();
        }
        if (view == View.Profile)
        {
            _profile.OnShow();
        }
        if (view == View.Messages)
        {
            _messages.OnShow();
        }
        if (view == View.Activity)
        {
            _notifications.OnShow();
        }
        _sheet.Close();
        _backStack.Add(_view);
        if (_backStack.Count > BackStackCap)
        {
            _backStack.RemoveAt(0);
        }
        _view = view;
        _entrance.Arm();
    }

    internal void Back()
    {
        if (_backStack.Count == 0)
        {
            _view = View.Home;
        }
        else
        {
            _view = _backStack[^1];
            _backStack.RemoveAt(_backStack.Count - 1);
        }
        _entrance.Arm();
    }

    /// <summary>The IAppSettings surface, shown inside the OS Settings app.</summary>
    public void DrawSettings(OsAppContext ctx, Action? onBack)
    {
        if (_me is null && !_meLoaded)
        {
            RefreshMe();
        }
        _phoneTheme = ctx.Theme;
        YapperTheme.Apply(_appearance, ctx.Theme);
        _settings.DrawSettings(ctx, onBack);
        if (_appearanceDirty)
        {
            FlushAppearance(force: false);
        }
    }

    /// <summary>Leaves Yapper after the profile is gone. Everything cached belonged to a profile that no
    /// longer exists, so it is dropped rather than carried into whatever the account starts next; the server
    /// now resolves no profile for this account, so the next open runs onboarding.</summary>
    private void OnProfileDeleted()
    {
        _me = null;
        _dmKeysEnsured = false;
        _store.Clear();
        _dms.Clear();
        _backStack.Clear();
        _view = View.Home;
        _shell?.GoHome();
    }

    private void OnOnboarded(YapperMyProfileDto me)
    {
        _me = me;
        _appearanceDirty = true;
        FlushAppearance(force: true);
        _ = Task.Run(EnsureDmKeysAsync);
        _view = View.Tour;
        _tour.OnShow();
    }

    private void RefreshMe()
    {
        if (_meLoading)
        {
            return;
        }
        _meLoading = true;
        Task.Run(async () =>
        {
            try
            {
                var me = await _host.GetMyProfileAsync().ConfigureAwait(false);
                if (me is not null && _view == View.Activity)
                {
                    // The inbox is on screen: a count fetched before the mark-read round trip landed
                    // must never resurrect the badge under the user's nose.
                    me = me with { UnreadNotifications = 0 };
                }
                _me = me;
                _meLoaded = true;
                if (me is not null)
                {
                    _ = EnsureDmKeysAsync();
                }
            }
            catch (Exception)
            {
                // Offline or disabled; the loading state stays until the next foreground retry.
            }
            finally
            {
                _meLoading = false;
            }
        });
    }

    private bool ShouldAutoRunTour()
    {
        if (!_tourSeenLoaded)
        {
            _tourSeen = _storage.Get<bool>("tour_seen");
            _tourSeenLoaded = true;
        }
        return !_tourSeen;
    }

    private void FinishTour()
    {
        _tourSeen = true;
        _tourSeenLoaded = true;
        _storage.Set("tour_seen", true);
        _view = View.Home;
        _backStack.Clear();
    }

    private static void DrawLoading(OsAppContext ctx)
    {
        var label = ctx.Localize("os.yapper_loading");
        var size = ImGui.CalcTextSize(label);
        ImGui.SetCursorPos((ImGui.GetWindowSize() - size) * 0.5f);
        ImGui.TextColored(new Vector4(1f, 1f, 1f, 0.55f), label);
    }

    /// <summary>Entry from an OS notification tap: the shade runs OnTap instead of opening the app, so
    /// this must bring the app to the foreground itself before switching tabs.</summary>
    internal void OpenNotificationsTab()
    {
        _shell?.OpenApp(Id);
        if (_view == View.Activity)
        {
            _notifications.OnShow();
            return;
        }
        Navigate(View.Activity);
    }

    /// <summary>Sends the user into the Photos app in pick mode; the picked path comes back via the
    /// PhotoPicked intent and lands in <paramref name="onPicked"/> while this app's state is intact.</summary>
    private void RequestPhotoPick(Action<string> onPicked)
    {
        _pendingPhotoPick = onPicked;
        _shell?.SendIntent("photos", OsIntents.CreateReturn(OsIntents.PickPhoto, Id));
    }

    /// <summary>A tapped @mention: resolve the handle through people search (exact match only) and open
    /// the profile; an unknown handle is a silent no-op.</summary>
    private void OpenMention(string handle)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                var rows = await _host.SearchUsersAsync(handle).ConfigureAwait(false);
                var hit = System.Linq.Enumerable.FirstOrDefault(rows,
                    r => string.Equals(r.Handle, handle, StringComparison.OrdinalIgnoreCase));
                if (hit is not null)
                {
                    OpenPeerProfile(hit.ProfileId);
                }
            }
            catch (Exception)
            {
            }
        });
    }

    private void OpenFollowList(Guid? profileId, bool followers)
    {
        if (profileId is not { } id)
        {
            return;
        }
        _followList.Open(id, followers);
        Navigate(View.FollowList);
    }

    /// <summary>A follow/unfollow round trip succeeded somewhere: re-pull my counts and the Following
    /// feed so every surface reflects it without an app restart.</summary>
    private void OnFollowChanged()
    {
        RefreshMe();
        _home.Following.Refresh();
    }

    private void SetPinned(Guid? yapId)
    {
        if (_me is { } me)
        {
            _me = me with { PinnedYapId = yapId };
        }
        _ = Task.Run(() => _host.SetPinAsync(yapId, default));
    }

    /// <summary>The four-destination bar: an opaque lightly tinted footer with a faint rule, icons over labels, and
    /// a soft wash behind the current destination's icon.</summary>
    private void DrawBottomNav(float navH)
    {
        var dl = ImGui.GetWindowDrawList();
        var winPos = ImGui.GetWindowPos();
        var winSize = ImGui.GetWindowSize();
        var barTop = winPos + new Vector2(0f, winSize.Y - navH);
        dl.AddRectFilled(barTop, winPos + winSize, YapperTheme.U32(YapperTheme.Nav));
        dl.AddLine(barTop, barTop + new Vector2(winSize.X, 0f), YapperTheme.U32(YapperTheme.Separator));

        var slotW = winSize.X / 4f;
        DrawNavSlot(dl, barTop, slotW, navH, 0, FontAwesomeIcon.Home, "os.yapper_nav_home", View.Home);
        DrawNavSlot(dl, barTop, slotW, navH, 1, FontAwesomeIcon.Search, "os.yapper_nav_explore", View.Explore);
        DrawNavSlot(dl, barTop, slotW, navH, 2, FontAwesomeIcon.Envelope, "os.yapper_nav_inbox", View.Messages, _dms.TotalUnread());
        DrawNavSlot(dl, barTop, slotW, navH, 3, FontAwesomeIcon.User, "os.yapper_nav_you", View.Profile);
    }

    private void DrawNavSlot(ImDrawListPtr dl, Vector2 barTop, float slotW, float navH, int index,
        FontAwesomeIcon icon, string labelKey, View target, int badge = 0)
    {
        var tl = barTop + new Vector2(slotW * index, 0f);
        ImGui.SetCursorScreenPos(tl);
        if (ImGui.InvisibleButton($"##yapNav{index}", new Vector2(slotW, navH)))
        {
            GoToDestination(target);
        }
        HandOnHover();

        var active = _view == target;
        var hovered = ImGui.IsItemHovered();
        var iconCenter = tl + new Vector2(slotW * 0.5f, Px(24f));
        if (active)
        {
            var wash = new Vector2(Px(22f), Px(14f));
            dl.AddRectFilled(iconCenter - wash, iconCenter + wash, YapperTheme.U32(YapperTheme.Wash), Px(14f));
        }
        var color = active ? YapperTheme.Accent : hovered ? YapperTheme.Ink : YapperTheme.MutedInk;
        AetherLove.UI.IconDraw.AddCentered(dl, icon, Px(19f), iconCenter, YapperTheme.U32(color));
        using (YapperFonts.Get(YapperText.Meta)?.Push())
        {
            var label = TruncateToWidth(Loc.T(labelKey), slotW - Px(6f));
            var size = ImGui.CalcTextSize(label);
            dl.AddText(new Vector2(tl.X + (slotW - size.X) * 0.5f, tl.Y + Px(42f)),
                YapperTheme.U32(active ? YapperTheme.AuthorInk : YapperTheme.MutedInk), label);
        }

        if (badge > 0)
        {
            var badgeCenter = iconCenter + Px(13f, -9f);
            var text = badge > 9 ? "9+" : badge.ToString();
            using (YapperFonts.Get(YapperText.Meta)?.Push())
            {
                var sz = ImGui.CalcTextSize(text);
                var r = MathF.Max(Px(8f), sz.X * 0.5f + Px(4f));
                dl.AddCircleFilled(badgeCenter, r, YapperTheme.U32(YapperTheme.Accent));
                dl.AddText(badgeCenter - sz * 0.5f, YapperTheme.U32(YapperTheme.OnAccent), text);
            }
        }
    }

    /// <summary>A bottom-bar or menu destination: a fresh start at that screen rather than a push onto whatever was
    /// open, so the back button inside it returns to where the player came from only one level.</summary>
    private void GoToDestination(View target)
    {
        if (_view == target)
        {
            return;
        }
        Navigate(target);
    }

    /// <summary>The floating "+ Yap" pill above the bar on Home.</summary>
    private void DrawYapButton(float navH)
    {
        var winPos = ImGui.GetWindowPos();
        var winSize = ImGui.GetWindowSize();
        var label = Loc.T("os.yapper_fab");
        float textW;
        using (YapperFonts.Get(YapperText.Control)?.Push())
        {
            textW = ImGui.CalcTextSize(label).X;
        }
        var size = new Vector2(textW + Px(56f), Px(43f));
        var tl = new Vector2(winPos.X + winSize.X - Px(16f) - size.X, winPos.Y + winSize.Y - navH - Px(15f) - size.Y);
        // Its own child, submitted after the feed's, so it draws and takes clicks above the scrolling cards.
        ImGui.SetCursorScreenPos(tl);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        using var layer = Dalamud.Interface.Utility.Raii.ImRaii.Child("##yapFabLayer", size + Px(0f, 4f), false,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoBackground);
        ImGui.PopStyleVar();
        if (!layer.Success)
        {
            return;
        }
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(tl + Px(0f, 3f), tl + size + Px(0f, 3f), YapperTheme.U32(new Vector4(0f, 0f, 0f, 0.28f)), Px(17f));
        ImGui.SetCursorScreenPos(tl);
        if (ImGui.InvisibleButton("##yapFab", size))
        {
            OpenCompose(ComposeScreen.Mode.New, null);
        }
        HandOnHover();
        var fill = ImGui.IsItemHovered() ? Vector4.Lerp(YapperTheme.Accent, Vector4.One, 0.12f) : YapperTheme.Accent;
        dl.AddRectFilled(tl, tl + size, YapperTheme.U32(fill), Px(17f));
        var ink = YapperTheme.U32(YapperTheme.OnAccent);
        AetherLove.UI.IconDraw.AddCentered(dl, FontAwesomeIcon.Plus, Px(14f), tl + new Vector2(Px(24f), size.Y * 0.5f), ink);
        using (YapperFonts.Get(YapperText.Control)?.Push())
        {
            dl.AddText(new Vector2(tl.X + Px(40f), tl.Y + (size.Y - ImGui.GetTextLineHeight()) * 0.5f), ink, label);
        }
    }

    /// <summary>The navigation sheet: who is signed in, every destination, the look, and a Write button.</summary>
    internal void OpenMenu()
    {
        _sheet.Open(Loc.T("os.yapper_menu_title"), width =>
        {
            if (_me is { } me)
            {
                var dl = ImGui.GetWindowDrawList();
                var tl = ImGui.GetCursorScreenPos();
                var r = Px(22f);
                YapperChrome.Avatar(dl, _mediaCache, me.ProfileId, me.Avatar, me.DisplayName, me.EquippedFrameRef,
                    tl + new Vector2(r, r), r);
                using (YapperFonts.Get(YapperText.Body)?.Push())
                {
                    dl.AddText(tl + new Vector2(r * 2f + Px(12f), Px(2f)), YapperTheme.U32(YapperTheme.AuthorInk),
                        TruncateToWidth(me.DisplayName, width - r * 2f - Px(12f)));
                }
                using (YapperFonts.Get(YapperText.Meta)?.Push())
                {
                    dl.AddText(tl + new Vector2(r * 2f + Px(12f), Px(24f)), YapperTheme.U32(YapperTheme.MutedInk),
                        TruncateToWidth($"@{me.Handle}", width - r * 2f - Px(12f)));
                }
                ImGui.Dummy(new Vector2(width, r * 2f + Px(10f)));
                var lineY = ImGui.GetCursorScreenPos().Y;
                dl.AddLine(new Vector2(tl.X, lineY), new Vector2(tl.X + width, lineY), YapperTheme.U32(YapperTheme.Separator));
                ImGui.Dummy(new Vector2(width, Px(8f)));
            }
            MenuDestination(width, FontAwesomeIcon.Home, "os.yapper_nav_home", View.Home);
            MenuDestination(width, FontAwesomeIcon.Search, "os.yapper_nav_explore", View.Explore);
            MenuDestination(width, FontAwesomeIcon.Bell, "os.yapper_activity_title", View.Activity);
            MenuDestination(width, FontAwesomeIcon.Envelope, "os.yapper_nav_inbox", View.Messages);
            MenuDestination(width, FontAwesomeIcon.User, "os.yapper_menu_profile", View.Profile);
            MenuDestination(width, FontAwesomeIcon.Bookmark, "os.yapper_bookmarks_title", View.Bookmarks);
            MenuDestination(width, FontAwesomeIcon.Cog, "os.yapper_menu_settings", View.Settings);
            if (YapperChrome.SheetRow("##yapMenuLook", FontAwesomeIcon.Circle, Loc.T("os.yapper_menu_appearance"), width,
                    iconColor: YapperTheme.Accent))
            {
                OpenAppearance();
            }
            ImGui.Dummy(new Vector2(width, Px(10f)));
            if (YapperChrome.PrimaryButton("##yapMenuWrite", Loc.T("os.yapper_menu_write"), new Vector2(width, Px(44f))))
            {
                _sheet.Close();
                OpenCompose(ComposeScreen.Mode.New, null);
            }
        });
    }

    private void MenuDestination(float width, FontAwesomeIcon icon, string labelKey, View target)
    {
        if (YapperChrome.SheetRow($"##yapMenu{target}", icon, Loc.T(labelKey), width, active: _view == target))
        {
            _sheet.Close();
            GoToDestination(target);
        }
    }

    /// <summary>The profile's Edit button: settings, opened straight on the profile editor.</summary>
    private void OpenEditProfile()
    {
        Navigate(View.Settings);
        _settings.OpenProfilePage();
    }

    /// <summary>The "Make it yours" sheet. Changes show at once; Done or closing the sheet keeps them.</summary>
    internal void OpenAppearance() => OpenAppearanceSheet(Loc.T("os.yapper_appearance_title"), null);

    /// <summary>The one-time color pick for a player who set up Yapper before colors existed.</summary>
    private void OpenColorPrompt() => OpenAppearanceSheet(Loc.T("os.yapper_pick_color_title"), Loc.T("os.yapper_pick_color_body"));

    private void OpenAppearanceSheet(string title, string? intro)
    {
        _sheet.Open(title, width =>
        {
            if (intro is not null)
            {
                using (YapperFonts.Get(YapperText.Support)?.Push())
                {
                    ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
                    ImGui.TextColored(YapperTheme.MutedInk, intro);
                    ImGui.PopTextWrapPos();
                }
                ImGui.Dummy(new Vector2(width, Px(8f)));
            }
            var next = _appearanceUi.Draw("yapLook", width, _appearance, _phoneTheme);
            SetAppearance(next);
            ImGui.Dummy(new Vector2(width, Px(6f)));
            if (YapperChrome.PrimaryButton("##yapLookDone", Loc.T("os.yapper_appearance_done"), new Vector2(width, Px(44f))))
            {
                _sheet.Close();
            }
        }, () => FlushAppearance(force: true));
    }

    private OsTheme _phoneTheme;

    /// <summary>Applies a look at once; the write to storage waits until the player pauses, so a slider drag is
    /// not a file write per frame.</summary>
    internal void SetAppearance(YapperAppearance look)
    {
        if (look == _appearance)
        {
            return;
        }
        _appearance = look;
        _appearanceDirty = true;
        _appearanceChangedAt = ImGui.GetTime();
    }

    private void FlushAppearance(bool force)
    {
        if (!force && (!_appearanceDirty || ImGui.GetTime() - _appearanceChangedAt < 0.6))
        {
            return;
        }
        if (!_appearanceDirty && _appearanceStored)
        {
            return;
        }
        _appearanceDirty = false;
        _appearanceStored = true;
        _storage.Set(YapperAppearance.StorageKey, _appearance);
    }
}
