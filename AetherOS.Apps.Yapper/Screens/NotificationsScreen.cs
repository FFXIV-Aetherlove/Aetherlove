using System;
using System.Collections.Generic;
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

/// <summary>Activity: the notification inbox under All, Replies and Mentions tabs, grouped by day. Entering marks
/// everything read; each row taps through to the yap, the followers list, or the actor's profile.</summary>
internal sealed class NotificationsScreen
{
    private static readonly YapperNotificationKind[][] TabKinds =
    [
        [],
        [YapperNotificationKind.Reply],
        [YapperNotificationKind.Mention],
    ];

    private readonly IYapperHost _host;
    private readonly YapperMediaCache _mediaCache;
    private readonly Action<Guid> _openYap;
    private readonly Action<Guid> _openProfile;
    private readonly Action _openMyFollowers;
    private readonly Action _markedRead;
    private readonly Action _back;
    private readonly Action _openMenu;

    private readonly TabState[] _tabs = [new(), new(), new()];
    private int _tab;

    /// <summary>Arrival stamps for live pushes so a freshly landed row flashes; written on the push thread.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, DateTime> _flashAt = new();

    private const float FlashSeconds = 1.8f;

    private sealed class TabState
    {
        public List<YapperNotificationDto> Rows = [];
        public DateTimeOffset? Cursor;
        public volatile bool Loading;
        public volatile bool LoadedOnce;
        public volatile string? Error;
    }

    public NotificationsScreen(IYapperHost host, YapperMediaCache mediaCache, Action<Guid> openYap,
        Action<Guid> openProfile, Action openMyFollowers, Action markedRead, Action back, Action openMenu)
    {
        _host = host;
        _mediaCache = mediaCache;
        _openYap = openYap;
        _openProfile = openProfile;
        _openMyFollowers = openMyFollowers;
        _markedRead = markedRead;
        _back = back;
        _openMenu = openMenu;
    }

    /// <summary>Prepends a live push to every tab it belongs in, so the open inbox updates without a refetch.</summary>
    public void ApplyPush(YapperNotificationDto dto)
    {
        for (var i = 0; i < _tabs.Length; i++)
        {
            if (TabKinds[i].Length > 0 && Array.IndexOf(TabKinds[i], dto.Kind) < 0)
            {
                continue;
            }
            var rows = new List<YapperNotificationDto>(_tabs[i].Rows);
            rows.RemoveAll(r => r.Id == dto.Id);
            rows.Insert(0, dto);
            _tabs[i].Rows = rows;
        }
        _flashAt[dto.Id] = DateTime.UtcNow;
        if (_flashAt.Count > 64)
        {
            _flashAt.Clear();
        }
    }

    /// <summary>Clears every badge surface immediately; the server mark-read rides the refresh.</summary>
    public void OnShow()
    {
        _markedRead();
        foreach (var state in _tabs)
        {
            state.LoadedOnce = false;
        }
        Refresh(_tab);
    }

    private void Refresh(int tab)
    {
        var state = _tabs[tab];
        if (state.Loading)
        {
            return;
        }
        state.Loading = true;
        state.Error = null;
        _ = Task.Run(async () =>
        {
            try
            {
                var page = await Fetch(tab, null).ConfigureAwait(false);
                state.Rows = [.. page.Notifications];
                state.Cursor = page.NextCursor;
                state.LoadedOnce = true;
                await _host.MarkNotificationsReadAsync().ConfigureAwait(false);
                _markedRead();
            }
            catch (Exception ex)
            {
                state.Error = AetherLove.Services.HubErrorText.Localize(ex);
                state.LoadedOnce = true;
            }
            finally
            {
                state.Loading = false;
            }
        });
    }

    private Task<YapperNotificationPageDto> Fetch(int tab, DateTimeOffset? cursor) =>
        TabKinds[tab].Length == 0
            ? _host.GetNotificationsAsync(cursor)
            : _host.GetNotificationsByKindAsync(cursor, TabKinds[tab]);

    private void LoadMore(int tab)
    {
        var state = _tabs[tab];
        if (state.Loading || state.Cursor is null)
        {
            return;
        }
        state.Loading = true;
        var cursor = state.Cursor;
        _ = Task.Run(async () =>
        {
            try
            {
                var page = await Fetch(tab, cursor).ConfigureAwait(false);
                var rows = new List<YapperNotificationDto>(state.Rows);
                foreach (var dto in page.Notifications)
                {
                    if (!rows.Exists(r => r.Id == dto.Id))
                    {
                        rows.Add(dto);
                    }
                }
                state.Rows = rows;
                state.Cursor = page.NextCursor;
            }
            catch (Exception)
            {
            }
            finally
            {
                state.Loading = false;
            }
        });
    }

    public void Draw(OsAppContext ctx)
    {
        YapperChrome.ScreenHeader("yapActivity", Loc.T("os.yapper_activity_title"), _back, _openMenu);
        var tab = YapperChrome.Tabs("yapActivity",
            [Loc.T("os.yapper_activity_all"), Loc.T("os.yapper_activity_replies"), Loc.T("os.yapper_activity_mentions")], _tab);
        if (tab != _tab)
        {
            _tab = tab;
            if (!_tabs[_tab].LoadedOnce)
            {
                Refresh(_tab);
            }
        }
        var state = _tabs[_tab];
        if (!state.LoadedOnce && !state.Loading)
        {
            Refresh(_tab);
        }

        PushScrollbarStyle();
        using var scroll = ImRaii.Child("##yapNotifList", new Vector2(0f, 0f), false);
        if (!scroll.Success)
        {
            PopScrollbarStyle();
            return;
        }

        var rows = state.Rows;
        if (rows.Count == 0)
        {
            var note = state.Error ?? Loc.T(state.Loading || !state.LoadedOnce ? "os.yapper_loading" : "os.yapper_notif_empty");
            YapperChrome.CenteredNote(note);
        }
        else
        {
            ImGui.Dummy(new Vector2(0f, Px(10f)));
            string? group = null;
            foreach (var row in rows)
            {
                var rowGroup = GroupKey(row.UpdatedAtUtc);
                if (rowGroup != group)
                {
                    group = rowGroup;
                    ImGui.Dummy(new Vector2(0f, Px(4f)));
                    YapperChrome.SectionTitle(Loc.T(rowGroup));
                    ImGui.Dummy(new Vector2(0f, Px(6f)));
                }
                DrawRow(row);
            }
            if (state.Cursor is not null && ImGui.GetScrollY() >= ImGui.GetScrollMaxY() - Px(200f))
            {
                LoadMore(_tab);
            }
            ImGui.Dummy(new Vector2(0f, Px(16f)));
        }
        PopScrollbarStyle();
    }

    private static string GroupKey(DateTimeOffset utc)
    {
        var day = utc.ToLocalTime().Date;
        var today = DateTime.Now.Date;
        if (day >= today)
        {
            return "os.yapper_group_today";
        }
        if (day >= today.AddDays(-1))
        {
            return "os.yapper_group_yesterday";
        }
        return day >= today.AddDays(-6) ? "os.yapper_group_week" : "os.yapper_group_earlier";
    }

    private void DrawRow(YapperNotificationDto row)
    {
        var pad = Px(16f);
        var w = ImGui.GetContentRegionAvail().X;
        var tl = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();
        var avatarR = Px(20f);
        var textX = pad + avatarR * 2f + Px(12f);
        var textW = w - textX - pad - Px(12f);

        float headH;
        float metaH;
        string headline;
        using (YapperFonts.Get(YapperText.Body)?.Push())
        {
            headline = Headline(row);
            headH = ImGui.CalcTextSize(headline, false, textW).Y;
        }
        using (YapperFonts.Get(YapperText.Meta)?.Push())
        {
            metaH = ImGui.GetTextLineHeight();
        }
        var snippetH = 0f;
        string? snippet = null;
        if (row.Snippet is { Length: > 0 } raw)
        {
            using (YapperFonts.Get(YapperText.Support)?.Push())
            {
                snippet = TruncateToWidth(raw.ReplaceLineEndings(" ").Trim(), textW);
                snippetH = ImGui.GetTextLineHeight() + Px(2f);
            }
        }
        var rowH = MathF.Max(avatarR * 2f, headH + snippetH + metaH + Px(4f)) + Px(20f);

        if (ImGui.InvisibleButton($"##yapNotif{row.Id:N}", new Vector2(w, rowH)))
        {
            if (row.YapId is { } yapId)
            {
                _openYap(yapId);
            }
            else if (row.Kind == YapperNotificationKind.Follow && row.ActorCount > 1)
            {
                // A coalesced follow row stores only its newest actor, so the other followers are
                // unreachable through it; the followers list is newest-first and holds them all.
                _openMyFollowers();
            }
            else if (row.Actor is { } actor)
            {
                _openProfile(actor.ProfileId);
            }
        }
        HandOnHover();
        if (ImGui.IsItemHovered())
        {
            dl.AddRectFilled(tl, tl + new Vector2(w, rowH), YapperTheme.U32(YapperTheme.Hover));
        }
        DrawFlash(dl, row.Id, tl, new Vector2(w, rowH));

        var avatarCenter = tl + new Vector2(pad + avatarR, Px(10f) + avatarR);
        if (row.Actor is { } who)
        {
            YapperChrome.Avatar(dl, _mediaCache, who.ProfileId, who.Avatar, who.DisplayName, who.FrameRef, avatarCenter, avatarR);
        }
        var (icon, color) = KindIcon(row.Kind);
        var badgeC = avatarCenter + new Vector2(avatarR * 0.72f, avatarR * 0.72f);
        dl.AddCircleFilled(badgeC, Px(9f), YapperTheme.U32(YapperTheme.GradientTop));
        dl.AddCircleFilled(badgeC, Px(7.5f), YapperTheme.U32(color));
        IconDraw.AddCentered(dl, icon, Px(8f), badgeC, YapperTheme.U32(YapperTheme.OnAccent));

        var y = tl.Y + Px(10f);
        using (YapperFonts.Get(YapperText.Body)?.Push())
        {
            dl.AddText(ImGui.GetFont(), ImGui.GetFontSize(), new Vector2(tl.X + textX, y),
                YapperTheme.U32(row.Read ? YapperTheme.Ink : YapperTheme.AuthorInk), headline, textW);
        }
        y += headH + Px(2f);
        if (snippet is not null)
        {
            using (YapperFonts.Get(YapperText.Support)?.Push())
            {
                dl.AddText(new Vector2(tl.X + textX, y), YapperTheme.U32(YapperTheme.MutedInk), snippet);
            }
            y += snippetH;
        }
        using (YapperFonts.Get(YapperText.Meta)?.Push())
        {
            dl.AddText(new Vector2(tl.X + textX, y), YapperTheme.U32(YapperTheme.FaintInk), YapCard.RelativeTime(row.UpdatedAtUtc));
        }
        if (!row.Read)
        {
            dl.AddCircleFilled(new Vector2(tl.X + w - pad, tl.Y + rowH * 0.5f), Px(4f), YapperTheme.U32(YapperTheme.Accent));
        }
        dl.AddLine(new Vector2(tl.X + textX, tl.Y + rowH - Px(1f)), new Vector2(tl.X + w, tl.Y + rowH - Px(1f)),
            YapperTheme.U32(YapperTheme.Separator));
        ImGui.SetCursorScreenPos(new Vector2(tl.X, tl.Y + rowH));
        ImGui.Dummy(new Vector2(w, 0f));
    }

    private static (FontAwesomeIcon Icon, Vector4 Color) KindIcon(YapperNotificationKind kind) => kind switch
    {
        YapperNotificationKind.Like => (FontAwesomeIcon.Heart, YapperTheme.Heart),
        YapperNotificationKind.Reaction => (FontAwesomeIcon.Smile, YapperTheme.Heart),
        YapperNotificationKind.Repost => (FontAwesomeIcon.Retweet, YapperTheme.Repost),
        YapperNotificationKind.Reply => (FontAwesomeIcon.Comment, YapperTheme.Accent),
        YapperNotificationKind.Mention => (FontAwesomeIcon.At, YapperTheme.Accent),
        YapperNotificationKind.Follow => (FontAwesomeIcon.UserPlus, YapperTheme.Accent),
        _ => (FontAwesomeIcon.Bell, YapperTheme.Accent),
    };

    /// <summary>A fading accent wash over a row that just arrived live, so the update is unmissable.</summary>
    private void DrawFlash(ImDrawListPtr dl, Guid id, Vector2 tl, Vector2 size)
    {
        if (!_flashAt.TryGetValue(id, out var at))
        {
            return;
        }
        var age = (float)(DateTime.UtcNow - at).TotalSeconds;
        if (age >= FlashSeconds)
        {
            _flashAt.TryRemove(id, out _);
            return;
        }
        var alpha = AetherLove.Services.AccessibilityService.ReduceMotion
            ? 0.18f
            : 0.30f * (1f - age / FlashSeconds);
        dl.AddRectFilled(tl, tl + size, YapperTheme.U32(YapperTheme.Accent with { W = alpha }));
        dl.AddRectFilled(tl, tl + new Vector2(Px(3f), size.Y), YapperTheme.U32(YapperTheme.Accent));
    }

    internal static string Headline(YapperNotificationDto row)
    {
        var name = row.Actor?.DisplayName ?? "?";
        var key = row.Kind switch
        {
            YapperNotificationKind.Like => "os.yapper_notif_like",
            YapperNotificationKind.Reaction => "os.yapper_notif_reaction",
            YapperNotificationKind.Reply => "os.yapper_notif_reply",
            YapperNotificationKind.Repost => "os.yapper_notif_repost",
            YapperNotificationKind.Mention => "os.yapper_notif_mention",
            YapperNotificationKind.Follow => "os.yapper_notif_follow",
            _ => "os.yapper_notif_newpost",
        };
        var actorText = row.ActorCount > 1
            ? string.Format(Loc.T("os.yapper_notif_many"), name, row.ActorCount - 1)
            : name;
        return string.Format(Loc.T(key), actorText);
    }
}
