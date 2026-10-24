using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using AetherLove.Services.Localization;
using AetherLove.Shared.Yapper;
using AetherLove.UI;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace AetherOS.Apps.Yapper.Screens;

/// <summary>Explore: a search field over Top, Latest and People tabs. With no query it shows trending tags and
/// people to follow. A query of two or more characters searches 0.5 s after the last keystroke; each tab keeps its
/// own results and pages with Load more. A "#tag" query offers the tag's feed instead.</summary>
internal sealed class ExploreScreen
{
    private enum Tab { Top, Latest, People }

    private readonly IYapperHost _host;
    private readonly YapperStore _store;
    private readonly YapperMediaCache _mediaCache;
    private readonly Func<Guid?> _myProfileId;
    private readonly Action<string> _openTag;
    private readonly Action<Guid> _openProfile;
    private readonly Action _onFollowChanged;
    private readonly Action _back;
    private readonly Action _openMenu;

    private volatile YapperTrendingTagDto[]? _trending;
    private volatile YapperUserRowDto[]? _suggested;
    private volatile bool _loading;

    private string _query = string.Empty;
    private DateTime _queryEditedAt;
    private Tab _tab = Tab.Top;
    private readonly YapResults _top = new(YapSearchSort.Top);
    private readonly YapResults _latest = new(YapSearchSort.Latest);
    private readonly PeopleResults _people = new();

    /// <summary>One sorted yap search: the query it holds results for, the ids in order, and paging state.</summary>
    private sealed class YapResults(YapSearchSort sort)
    {
        public readonly YapSearchSort Sort = sort;
        public string Query = string.Empty;
        public List<Guid> Ids = [];
        public bool HasMore;
        public volatile bool Loading;
        public volatile string? Error;
        public int Generation;
    }

    private sealed class PeopleResults
    {
        public string Query = string.Empty;
        public YapperUserRowDto[] Rows = [];
        public volatile bool Loading;
        public volatile string? Error;
        public int Generation;
    }

    public ExploreScreen(IYapperHost host, YapperStore store, YapperMediaCache mediaCache, Func<Guid?> myProfileId,
        Action<string> openTag, Action<Guid> openProfile, Action onFollowChanged, Action back, Action openMenu)
    {
        _host = host;
        _store = store;
        _mediaCache = mediaCache;
        _myProfileId = myProfileId;
        _openTag = openTag;
        _openProfile = openProfile;
        _onFollowChanged = onFollowChanged;
        _back = back;
        _openMenu = openMenu;
    }

    public void OnShow()
    {
        Refresh();
        // Drop the cached result sets so a revisit re-runs the standing query with fresh follow state.
        _top.Query = string.Empty;
        _latest.Query = string.Empty;
        _people.Query = string.Empty;
    }

    private void Refresh()
    {
        if (_loading)
        {
            return;
        }
        _loading = true;
        _ = Task.Run(async () =>
        {
            try
            {
                _trending = await _host.GetTrendingAsync().ConfigureAwait(false);
                _suggested = await _host.GetSuggestedUsersAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                _trending ??= [];
                _suggested ??= [];
            }
            finally
            {
                _loading = false;
            }
        });
    }

    public void Draw(OsAppContext ctx, YapCard card, YapperStore store)
    {
        if (_trending is null && !_loading)
        {
            Refresh();
        }

        YapperChrome.ScreenHeader("yapExplore", Loc.T("os.yapper_nav_explore"), _back, _openMenu);
        DrawSearchField();
        var trimmed = _query.Trim();
        var searching = trimmed.Length >= 2 && !trimmed.StartsWith('#');
        if (searching)
        {
            var tab = (Tab)YapperChrome.Tabs("yapExplore",
                [Loc.T("os.yapper_search_top"), Loc.T("os.yapper_search_latest"), Loc.T("os.yapper_search_people")], (int)_tab);
            _tab = tab;
            MaybeRunSearch(trimmed);
        }

        PushScrollbarStyle();
        using var scroll = ImRaii.Child("##yapExplore", new Vector2(0f, 0f), false);
        if (!scroll.Success)
        {
            PopScrollbarStyle();
            return;
        }
        if (trimmed.StartsWith('#') && trimmed.Length >= 2)
        {
            DrawTagOffer(trimmed);
        }
        else if (searching)
        {
            if (_tab == Tab.People)
            {
                DrawPeopleResults(trimmed);
            }
            else
            {
                DrawYapResults(ctx, card, store, _tab == Tab.Top ? _top : _latest, trimmed);
            }
        }
        else
        {
            DrawIdle();
        }
        ImGui.Dummy(new Vector2(0f, Px(16f)));
        PopScrollbarStyle();
    }

    private void DrawSearchField()
    {
        var pad = Px(16f);
        var w = ImGui.GetContentRegionAvail().X - pad * 2f;
        var h = Px(43f);
        ImGui.Dummy(new Vector2(0f, Px(4f)));
        ImGui.SetCursorPosX(pad);
        var tl = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(tl, tl + new Vector2(w, h), YapperTheme.U32(YapperTheme.Surface), Px(13f));
        dl.AddRect(tl, tl + new Vector2(w, h), YapperTheme.U32(YapperTheme.CardLine), Px(13f));
        IconDraw.AddCentered(dl, FontAwesomeIcon.Search, Px(15f), tl + new Vector2(Px(20f), h * 0.5f), YapperTheme.U32(YapperTheme.MutedInk));

        var clearW = _query.Length > 0 ? Px(34f) : 0f;
        ImGui.SetCursorScreenPos(tl + new Vector2(Px(38f), (h - ImGui.GetFrameHeight()) * 0.5f));
        ImGui.SetNextItemWidth(w - Px(44f) - clearW);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.TextDisabled, YapperTheme.FaintInk);
        var query = _query;
        if (ImGui.InputTextWithHint("##yapSearch", Loc.T("os.yapper_search_hint"), ref query, 100))
        {
            _query = query;
            _queryEditedAt = DateTime.UtcNow;
        }
        ImGui.PopStyleColor(4);
        if (clearW > 0f)
        {
            ImGui.SetCursorScreenPos(tl + new Vector2(w - clearW - Px(4f), (h - Px(30f)) * 0.5f));
            if (YapperChrome.IconButton("##yapSearchClear", FontAwesomeIcon.Times, Px(30f), Px(12f), YapperTheme.MutedInk))
            {
                _query = string.Empty;
            }
        }
        ImGui.SetCursorScreenPos(tl + new Vector2(-pad, h + Px(6f)));
        ImGui.Dummy(new Vector2(w, 0f));
    }

    /// <summary>Runs the visible tab's search once the query has rested; each tab searches only when shown.</summary>
    private void MaybeRunSearch(string trimmed)
    {
        if ((DateTime.UtcNow - _queryEditedAt).TotalSeconds < 0.5)
        {
            return;
        }
        if (_tab == Tab.People)
        {
            if (_people.Query != trimmed && !_people.Loading)
            {
                StartPeople(trimmed);
            }
            return;
        }
        var results = _tab == Tab.Top ? _top : _latest;
        if (results.Query != trimmed && !results.Loading)
        {
            StartYaps(results, trimmed, reset: true);
        }
    }

    private void StartYaps(YapResults results, string query, bool reset)
    {
        results.Loading = true;
        results.Error = null;
        var generation = ++results.Generation;
        if (reset)
        {
            results.Query = query;
            results.Ids = [];
            results.HasMore = false;
        }
        var offset = results.Ids.Count;
        _ = Task.Run(async () =>
        {
            try
            {
                var page = await _host.SearchYapsSortedAsync(query, results.Sort, offset).ConfigureAwait(false);
                if (generation != results.Generation)
                {
                    return;
                }
                var ids = new List<Guid>(results.Ids);
                foreach (var dto in page.Yaps)
                {
                    _store.Upsert(dto);
                    if (!ids.Contains(dto.Id))
                    {
                        ids.Add(dto.Id);
                    }
                }
                results.Ids = ids;
                results.HasMore = page.HasMore;
            }
            catch (Exception ex)
            {
                if (generation == results.Generation)
                {
                    results.Error = AetherLove.Services.HubErrorText.Localize(ex);
                }
            }
            finally
            {
                if (generation == results.Generation)
                {
                    results.Loading = false;
                }
            }
        });
    }

    private void StartPeople(string query)
    {
        _people.Loading = true;
        _people.Error = null;
        _people.Query = query;
        var generation = ++_people.Generation;
        _ = Task.Run(async () =>
        {
            try
            {
                var rows = await _host.SearchUsersAsync(query).ConfigureAwait(false);
                if (generation == _people.Generation)
                {
                    _people.Rows = rows;
                }
            }
            catch (Exception ex)
            {
                if (generation == _people.Generation)
                {
                    _people.Error = AetherLove.Services.HubErrorText.Localize(ex);
                    _people.Rows = [];
                }
            }
            finally
            {
                if (generation == _people.Generation)
                {
                    _people.Loading = false;
                }
            }
        });
    }

    private void DrawYapResults(OsAppContext ctx, YapCard card, YapperStore store, YapResults results, string trimmed)
    {
        ImGui.Dummy(new Vector2(0f, Px(10f)));
        var searched = results.Query == trimmed;
        if (!searched || (results.Loading && results.Ids.Count == 0))
        {
            YapperChrome.CenteredNote(Loc.T("os.yapper_loading"), 0.15f);
            return;
        }
        if (results.Error is { } error && results.Ids.Count == 0)
        {
            YapperChrome.CenteredNote(error, 0.15f);
            ImGui.SetCursorPosX(Px(16f));
            if (YapperChrome.TextButton("##yapSearchRetry", Loc.T("os.yapper_retry")))
            {
                StartYaps(results, trimmed, reset: true);
            }
            return;
        }
        if (results.Ids.Count == 0)
        {
            YapperChrome.CenteredNote(Loc.T("os.yapper_search_empty"), 0.15f);
            return;
        }
        YapperChrome.SectionTitle(trimmed, string.Format(Loc.T(results.HasMore ? "os.yapper_results_many" : "os.yapper_results"),
            results.Ids.Count));
        ImGui.Dummy(new Vector2(0f, Px(8f)));
        foreach (var id in results.Ids.ToArray())
        {
            if (store.Get(id) is { } dto)
            {
                card.Draw(ctx, dto);
            }
        }
        if (results.HasMore)
        {
            ImGui.SetCursorPosX(Px(16f));
            if (results.Loading)
            {
                ImGui.TextColored(YapperTheme.MutedInk, Loc.T("os.yapper_loading"));
            }
            else if (YapperChrome.TextButton("##yapSearchMore", Loc.T("os.yapper_load_more")))
            {
                StartYaps(results, trimmed, reset: false);
            }
        }
    }

    private void DrawPeopleResults(string trimmed)
    {
        ImGui.Dummy(new Vector2(0f, Px(6f)));
        if (_people.Query != trimmed || (_people.Loading && _people.Rows.Length == 0))
        {
            YapperChrome.CenteredNote(Loc.T("os.yapper_loading"), 0.15f);
            return;
        }
        if (_people.Error is { } error)
        {
            YapperChrome.CenteredNote(error, 0.15f);
            return;
        }
        if (_people.Rows.Length == 0)
        {
            YapperChrome.CenteredNote(Loc.T("os.yapper_search_people_empty"), 0.15f);
            return;
        }
        foreach (var row in _people.Rows)
        {
            DrawUserRow(row);
        }
    }

    private void DrawTagOffer(string trimmed)
    {
        ImGui.Dummy(new Vector2(0f, Px(14f)));
        ImGui.SetCursorPosX(Px(16f));
        using (YapperFonts.Get(YapperText.Control)?.Push())
        {
            var label = string.Format(Loc.T("os.yapper_open_tag"), trimmed);
            var w = MathF.Min(ImGui.CalcTextSize(label).X + Px(40f), ImGui.GetContentRegionAvail().X - Px(32f));
            if (YapperChrome.SoftButton("##yapOpenTag", label, new Vector2(w, Px(40f)), icon: FontAwesomeIcon.Hashtag))
            {
                _openTag(trimmed);
            }
        }
    }

    private void DrawIdle()
    {
        ImGui.Dummy(new Vector2(0f, Px(8f)));
        YapperChrome.SectionTitle(Loc.T("os.yapper_trending_title"));
        ImGui.Dummy(new Vector2(0f, Px(6f)));
        var trending = _trending;
        if (trending is null or { Length: 0 })
        {
            using (YapperFonts.Get(YapperText.Support)?.Push())
            {
                ImGui.SetCursorPosX(Px(16f));
                ImGui.TextColored(YapperTheme.MutedInk,
                    Loc.T(_loading && trending is null ? "os.yapper_loading" : "os.yapper_trending_empty"));
            }
        }
        else
        {
            for (var i = 0; i < trending.Length; i++)
            {
                DrawTrendRow(i, trending[i]);
            }
        }

        ImGui.Dummy(new Vector2(0f, Px(18f)));
        YapperChrome.SectionTitle(Loc.T("os.yapper_suggested_title"));
        ImGui.Dummy(new Vector2(0f, Px(6f)));
        var suggested = _suggested;
        if (suggested is null or { Length: 0 })
        {
            using (YapperFonts.Get(YapperText.Support)?.Push())
            {
                ImGui.SetCursorPosX(Px(16f));
                ImGui.TextColored(YapperTheme.MutedInk, Loc.T("os.yapper_suggested_empty"));
            }
        }
        else
        {
            foreach (var row in suggested)
            {
                DrawUserRow(row);
            }
        }
    }

    private void DrawTrendRow(int index, YapperTrendingTagDto trend)
    {
        var w = ImGui.GetContentRegionAvail().X;
        var pad = Px(16f);
        var rowH = Px(50f);
        var tl = ImGui.GetCursorScreenPos();
        if (ImGui.InvisibleButton($"##yapTrend{index}", new Vector2(w, rowH)))
        {
            _openTag(trend.Tag);
        }
        HandOnHover();
        var dl = ImGui.GetWindowDrawList();
        if (ImGui.IsItemHovered())
        {
            dl.AddRectFilled(tl, tl + new Vector2(w, rowH), YapperTheme.U32(YapperTheme.Hover));
        }
        using (YapperFonts.Get(YapperText.Meta)?.Push())
        {
            dl.AddText(tl + new Vector2(pad, Px(6f)), YapperTheme.U32(YapperTheme.MutedInk), $"{index + 1} · "
                + string.Format(Loc.T("os.yapper_trend_count"), trend.YapCount));
        }
        using (YapperFonts.Get(YapperText.Body)?.Push())
        {
            dl.AddText(tl + new Vector2(pad, Px(24f)), YapperTheme.U32(YapperTheme.Accent), TruncateToWidth($"#{trend.Tag}", w - pad * 2f));
        }
        ImGui.SetCursorScreenPos(tl + new Vector2(0f, rowH));
        ImGui.Dummy(new Vector2(w, 0f));
    }

    private void DrawUserRow(YapperUserRowDto row)
    {
        var w = ImGui.GetContentRegionAvail().X;
        var pad = Px(16f);
        var rowH = Px(60f);
        var tl = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();

        // You cannot follow yourself, so your own row carries no pill.
        var isMe = row.ProfileId == _myProfileId();

        // The follow pill is submitted first so its click wins over the row's open target.
        var pillLabel = Loc.T(row.FollowedByMe ? "os.yapper_unfollow" : "os.yapper_follow");
        float pillW;
        using (YapperFonts.Get(YapperText.Control)?.Push())
        {
            pillW = isMe ? 0f : ImGui.CalcTextSize(pillLabel).X + Px(28f);
        }
        var pillH = Px(32f);
        if (!isMe)
        {
            ImGui.SetCursorScreenPos(tl + new Vector2(w - pillW - pad, (rowH - pillH) * 0.5f));
            var clicked = row.FollowedByMe
                ? YapperChrome.SoftButton($"##yapFollow{row.ProfileId:N}", pillLabel, new Vector2(pillW, pillH))
                : YapperChrome.PrimaryButton($"##yapFollow{row.ProfileId:N}", pillLabel, new Vector2(pillW, pillH));
            if (clicked)
            {
                ToggleFollow(row);
            }
        }

        ImGui.SetCursorScreenPos(tl);
        if (ImGui.InvisibleButton($"##yapUser{row.ProfileId:N}", new Vector2(w - pillW - pad * 2f, rowH)))
        {
            _openProfile(row.ProfileId);
        }
        HandOnHover();

        var r = Px(20f);
        YapperChrome.Avatar(dl, _mediaCache, row.ProfileId, row.Avatar, row.DisplayName, row.FrameRef,
            tl + new Vector2(pad + r, rowH * 0.5f), r);
        var textX = tl.X + pad + r * 2f + Px(12f);
        var textW = w - (textX - tl.X) - pillW - pad * 2f;
        float nameH;
        using (YapperFonts.Get(YapperText.Body)?.Push())
        {
            nameH = ImGui.GetTextLineHeight();
            dl.AddText(new Vector2(textX, tl.Y + rowH * 0.5f - nameH), YapperTheme.U32(YapperTheme.AuthorInk),
                TruncateToWidth(row.DisplayName, textW));
        }
        using (YapperFonts.Get(YapperText.Meta)?.Push())
        {
            dl.AddText(new Vector2(textX, tl.Y + rowH * 0.5f + Px(1f)), YapperTheme.U32(YapperTheme.MutedInk),
                TruncateToWidth($"@{row.Handle}", textW));
        }
        ImGui.SetCursorScreenPos(tl + new Vector2(0f, rowH));
        ImGui.Dummy(new Vector2(w, 0f));
    }

    private void ToggleFollow(YapperUserRowDto row)
    {
        var target = !row.FollowedByMe;
        Flip(_suggested);
        Flip(_people.Rows);
        _ = Task.Run(async () =>
        {
            try
            {
                if (target)
                {
                    await _host.FollowAsync(row.ProfileId).ConfigureAwait(false);
                }
                else
                {
                    await _host.UnfollowAsync(row.ProfileId).ConfigureAwait(false);
                }
                _onFollowChanged();
            }
            catch (Exception)
            {
            }
        });

        void Flip(YapperUserRowDto[]? rows)
        {
            if (rows is null)
            {
                return;
            }
            for (var i = 0; i < rows.Length; i++)
            {
                if (rows[i].ProfileId == row.ProfileId)
                {
                    rows[i] = rows[i] with { FollowedByMe = target };
                }
            }
        }
    }
}
