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

/// <summary>A conversation: the focused yap's ancestors, the yap itself in large type with its statistics, and its
/// replies with their own replies folded under them. A reply's branch loads only when the player opens it. The
/// reply dock at the bottom sends short replies inline, to the focused yap or to whichever reply the player picked;
/// the expand button carries the draft into the full composer for pictures, GIFs and longer text.</summary>
internal sealed class YapDetailScreen
{
    private readonly IYapperHost _host;
    private readonly YapperStore _store;
    private readonly YapCard _card;
    private readonly YapperMediaCache _mediaCache;
    private readonly Func<YapperMyProfileDto?> _me;
    private readonly Action _back;
    private readonly Action _openMenu;
    private readonly Action<YapDto, string> _openComposer;
    private readonly Action<YapDto> _onInlinePosted;
    private readonly MentionAutocomplete _mentions;

    private const int AncestorCap = 16;
    private const float DockBaseH = 62f;
    private const float TargetRowH = 30f;

    private Guid _yapId;
    private volatile bool _loading;
    private volatile string? _loadError;
    private List<Guid> _replyIds = [];
    private DateTimeOffset? _replyCursor;
    private volatile bool _repliesLoading;

    /// <summary>The focal yap's parent chain, root-first, drawn above it for context.</summary>
    private List<Guid> _parentChain = [];

    /// <summary>Scrolls the focal yap into view once its context has loaded, so the tapped post is what
    /// the user sees first even under a tall ancestor stack.</summary>
    private bool _scrollPending;

    // Yaps walked down into from this screen. The app's back stack only holds views, so descending a
    // thread needs its own chain to return one level rather than leaving the thread entirely.
    private readonly List<Guid> _ancestors = [];

    /// <summary>One reply's own replies, fetched when the player opens them.</summary>
    private sealed class Branch
    {
        public List<Guid> Ids = [];
        public DateTimeOffset? Cursor;
        public volatile bool Loading;
        public volatile bool Loaded;
        public volatile bool Failed;
        public bool Open;
    }

    private readonly Dictionary<Guid, Branch> _branches = [];

    private YapDto? _replyTarget;
    private string _replyText = string.Empty;
    private volatile bool _sending;
    private volatile string? _sendError;
    private volatile YapDto? _sentPending;

    public YapDetailScreen(IYapperHost host, YapperStore store, YapCard card, YapperMediaCache mediaCache,
        Func<YapperMyProfileDto?> me, Action back, Action openMenu, Action<YapDto, string> openComposer,
        Action<YapDto> onInlinePosted)
    {
        _host = host;
        _store = store;
        _card = card;
        _mediaCache = mediaCache;
        _me = me;
        _back = back;
        _openMenu = openMenu;
        _openComposer = openComposer;
        _onInlinePosted = onInlinePosted;
        _mentions = new MentionAutocomplete(host);
    }

    /// <summary>Focuses a yap. <paramref name="descend"/> means the caller was already on this screen and
    /// walked into a reply, so the yap being left becomes the back target.</summary>
    public void Open(YapDto dto, bool descend = false)
    {
        if (descend && _yapId != Guid.Empty && _yapId != dto.Id)
        {
            _ancestors.Add(_yapId);
            if (_ancestors.Count > AncestorCap)
            {
                _ancestors.RemoveAt(0);
            }
        }
        else if (!descend)
        {
            _ancestors.Clear();
        }
        _store.Upsert(dto);
        Focus(dto.Id);
    }

    private void Focus(Guid id)
    {
        if (_yapId != id)
        {
            _replyText = string.Empty;
            _sendError = null;
        }
        _yapId = id;
        _replyIds = [];
        _replyCursor = null;
        _parentChain = [];
        _branches.Clear();
        _replyTarget = null;
        _loadError = null;
        Refresh();
    }

    /// <summary>Back one level in the thread, or out of the screen once the chain is empty.</summary>
    private void GoBack()
    {
        if (_ancestors.Count == 0)
        {
            _back();
            return;
        }
        var parentId = _ancestors[^1];
        _ancestors.RemoveAt(_ancestors.Count - 1);
        Focus(parentId);
    }

    /// <summary>A reply posted from the full composer: it joins the list it answers.</summary>
    public void NotifyPosted(YapDto reply)
    {
        if (reply.ParentYapId == _yapId && !_replyIds.Contains(reply.Id))
        {
            _replyIds.Insert(0, reply.Id);
            return;
        }
        if (reply.ParentYapId is { } parentId && _branches.TryGetValue(parentId, out var branch) && !branch.Ids.Contains(reply.Id))
        {
            branch.Ids.Add(reply.Id);
            branch.Open = true;
        }
    }

    private void Refresh()
    {
        if (_loading)
        {
            return;
        }
        _loading = true;
        _scrollPending = true;
        var id = _yapId;
        _ = Task.Run(async () =>
        {
            try
            {
                var dto = await _host.GetYapAsync(id).ConfigureAwait(false);
                _store.Upsert(dto);
                await LoadParentChainAsync(id, dto.ParentYapId).ConfigureAwait(false);
                await LoadRepliesAsync(reset: true).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _loadError = AetherLove.Services.HubErrorText.Localize(ex);
            }
            finally
            {
                _loading = false;
            }
        });
    }

    /// <summary>Walks the reply chain upward so the focal yap renders under its full context; a parent
    /// that fails to load simply truncates the chain there.</summary>
    private async Task LoadParentChainAsync(Guid focalId, Guid? parentId)
    {
        var chain = new List<Guid>();
        while (parentId is { } pid && chain.Count < AncestorCap)
        {
            YapDto parent;
            try
            {
                parent = await _host.GetYapAsync(pid).ConfigureAwait(false);
            }
            catch (Exception)
            {
                break;
            }
            _store.Upsert(parent);
            chain.Insert(0, parent.Id);
            parentId = parent.ParentYapId;
        }
        if (_yapId == focalId)
        {
            _parentChain = chain;
        }
    }

    private async Task LoadRepliesAsync(bool reset)
    {
        if (_repliesLoading)
        {
            return;
        }
        _repliesLoading = true;
        try
        {
            var page = await _host.GetYapRepliesAsync(_yapId, reset ? null : _replyCursor).ConfigureAwait(false);
            var ids = new List<Guid>(reset ? [] : _replyIds);
            foreach (var reply in page.Yaps)
            {
                _store.Upsert(reply);
                if (!ids.Contains(reply.Id))
                {
                    ids.Add(reply.Id);
                }
            }
            _replyIds = ids;
            _replyCursor = page.NextCursor;
        }
        catch (Exception)
        {
        }
        finally
        {
            _repliesLoading = false;
        }
    }

    /// <summary>Loads one page of a reply's own replies. Called only from a tap, never per frame.</summary>
    private void LoadBranch(Guid parentId, Branch branch)
    {
        if (branch.Loading)
        {
            return;
        }
        branch.Loading = true;
        branch.Failed = false;
        var cursor = branch.Loaded ? branch.Cursor : null;
        _ = Task.Run(async () =>
        {
            try
            {
                var page = await _host.GetYapRepliesAsync(parentId, cursor).ConfigureAwait(false);
                var ids = new List<Guid>(branch.Ids);
                foreach (var reply in page.Yaps)
                {
                    _store.Upsert(reply);
                    if (!ids.Contains(reply.Id))
                    {
                        ids.Add(reply.Id);
                    }
                }
                branch.Ids = ids;
                branch.Cursor = page.NextCursor;
                branch.Loaded = true;
            }
            catch (Exception)
            {
                branch.Failed = true;
            }
            finally
            {
                branch.Loading = false;
            }
        });
    }

    public void Draw(OsAppContext ctx)
    {
        if (_sentPending is { } sent)
        {
            _sentPending = null;
            ApplyInlineSent(sent);
        }

        var winW = ImGui.GetWindowSize().X;
        var winH = ImGui.GetWindowSize().Y;
        ImGui.SetCursorPos(Vector2.Zero);
        YapperChrome.ScreenHeader("yapDetail", Loc.T("os.yapper_detail_title"), GoBack, _openMenu);

        var dockH = Px(DockBaseH) + (_replyTarget is not null ? Px(TargetRowH) : 0f) + (_sendError is not null ? Px(22f) : 0f);
        var contentH = winH - ImGui.GetCursorPosY() - dockH;
        PushScrollbarStyle();
        using (var content = ImRaii.Child("##yapDetailScroll", new Vector2(0f, contentH), false))
        {
            if (content.Success)
            {
                DrawThread(ctx, winW);
            }
        }
        PopScrollbarStyle();

        ImGui.SetCursorPos(new Vector2(0f, winH - dockH));
        DrawDock(winW, dockH);
    }

    private void DrawThread(OsAppContext ctx, float winW)
    {
        var dto = _store.Get(_yapId);
        if (dto is null)
        {
            YapperChrome.CenteredNote(_loadError ?? Loc.T("os.yapper_loading"), 0.2f);
            return;
        }

        for (var i = 0; i < _parentChain.Count; i++)
        {
            if (_store.Get(_parentChain[i]) is { } parent)
            {
                _card.Draw(ctx, parent, style: YapCardStyle.Reply, reply: new YapReplyRow(
                    ToHandle: null, ConnectAbove: i > 0, ConnectBelow: true, OnReply: () => SetTarget(parent),
                    FoldLabel: null, OnFold: null, IndentPx: 0f));
                DrawDivider(winW, Px(16f) + Px(44f));
            }
        }
        if (_scrollPending && !_loading)
        {
            if (_parentChain.Count > 0)
            {
                ImGui.SetScrollHereY(0f);
            }
            else
            {
                ImGui.SetScrollY(0f);
            }
            _scrollPending = false;
        }

        _card.Draw(ctx, dto, clickable: false, replyContext: false, style: YapCardStyle.Focal);

        ImGui.Dummy(new Vector2(0f, Px(10f)));
        YapperChrome.SectionTitle(Loc.T("os.yapper_replies_title"), dto.ReplyCount > 0 ? YapCard.Compact(dto.ReplyCount) : null);
        ImGui.Dummy(new Vector2(0f, Px(4f)));

        if (_replyIds.Count == 0)
        {
            using (YapperFonts.Get(YapperText.Support)?.Push())
            {
                ImGui.SetCursorPosX(Px(16f));
                ImGui.TextColored(YapperTheme.MutedInk, Loc.T(_repliesLoading || _loading ? "os.yapper_loading" : "os.yapper_replies_empty"));
            }
        }
        foreach (var replyId in _replyIds.ToArray())
        {
            if (_store.Get(replyId) is not { } reply)
            {
                continue;
            }
            DrawDivider(winW);
            DrawReplyWithBranch(ctx, reply, toHandle: null, connectAbove: false);
        }
        if (_replyCursor is not null)
        {
            ImGui.Dummy(new Vector2(0f, Px(4f)));
            ImGui.SetCursorPosX(Px(16f));
            if (_repliesLoading)
            {
                ImGui.TextColored(YapperTheme.MutedInk, Loc.T("os.yapper_loading"));
            }
            else if (YapperChrome.TextButton("##yapRepliesMore", Loc.T("os.yapper_load_more")))
            {
                _ = Task.Run(() => LoadRepliesAsync(reset: false));
            }
        }
        ImGui.Dummy(new Vector2(0f, Px(16f)));
    }

    /// <summary>One reply and, when opened, its own replies right under it, joined by the thread line. Deeper
    /// replies stay at the same indent and say who they answer.</summary>
    private void DrawReplyWithBranch(OsAppContext ctx, YapDto reply, string? toHandle, bool connectAbove)
    {
        _branches.TryGetValue(reply.Id, out var branch);
        var open = branch is { Open: true };
        string? foldLabel = null;
        Action? onFold = null;
        if (reply.ReplyCount > 0)
        {
            foldLabel = open
                ? Loc.T("os.yapper_hide_replies")
                : string.Format(Loc.T(reply.ReplyCount == 1 ? "os.yapper_show_reply" : "os.yapper_show_replies"), reply.ReplyCount);
            onFold = () => ToggleBranch(reply);
        }
        _card.Draw(ctx, reply, style: YapCardStyle.Reply, reply: new YapReplyRow(
            ToHandle: toHandle, ConnectAbove: connectAbove, ConnectBelow: open, OnReply: () => SetTarget(reply),
            FoldLabel: foldLabel, OnFold: onFold, IndentPx: 0f));

        if (!open || branch is null)
        {
            return;
        }
        var ids = branch.Ids;
        var handle = reply.Author?.Handle;
        for (var i = 0; i < ids.Count; i++)
        {
            if (_store.Get(ids[i]) is { } child)
            {
                DrawReplyWithBranch(ctx, child, handle, connectAbove: true);
            }
        }
        using (YapperFonts.Get(YapperText.Meta)?.Push())
        {
            var x = Px(16f) + Px(44f);
            if (branch.Loading)
            {
                ImGui.SetCursorPosX(x);
                ImGui.TextColored(YapperTheme.MutedInk, Loc.T("os.yapper_loading"));
            }
            else if (branch.Failed)
            {
                ImGui.SetCursorPosX(x);
                if (YapperChrome.TextButton($"##yapBranchRetry{reply.Id:N}", Loc.T("os.yapper_retry"), YapperText.Meta))
                {
                    LoadBranch(reply.Id, branch);
                }
            }
            else if (branch.Cursor is not null)
            {
                ImGui.SetCursorPosX(x);
                if (YapperChrome.TextButton($"##yapBranchMore{reply.Id:N}", Loc.T("os.yapper_load_more"), YapperText.Meta))
                {
                    LoadBranch(reply.Id, branch);
                }
            }
        }
    }

    /// <summary>The thin rule between replies, so a reply's header never runs into the row before it. Under an
    /// ancestor it starts at the text column, clear of the thread line.</summary>
    private static void DrawDivider(float winW, float fromX = -1f)
    {
        var tl = ImGui.GetCursorScreenPos();
        var x = ImGui.GetWindowPos().X;
        var start = fromX >= 0f ? fromX : Px(16f);
        ImGui.GetWindowDrawList().AddLine(new Vector2(x + start, tl.Y), new Vector2(x + winW - Px(16f), tl.Y),
            YapperTheme.U32(YapperTheme.Separator));
        ImGui.Dummy(new Vector2(0f, Px(1f)));
    }

    private void ToggleBranch(YapDto reply)
    {
        if (!_branches.TryGetValue(reply.Id, out var branch))
        {
            branch = new Branch();
            _branches[reply.Id] = branch;
        }
        branch.Open = !branch.Open;
        if (branch.Open && !branch.Loaded)
        {
            LoadBranch(reply.Id, branch);
        }
    }

    private void SetTarget(YapDto reply)
    {
        _replyTarget = reply.Id == _yapId ? null : reply;
    }

    /// <summary>The dock: who the reply answers (with a cancel), then avatar, field, expand and send.</summary>
    private void DrawDock(float winW, float dockH)
    {
        var tl = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();
        var pad = Px(12f);
        dl.AddRectFilled(tl, tl + new Vector2(winW, dockH), YapperTheme.U32(YapperTheme.Nav));
        dl.AddLine(tl, tl + new Vector2(winW, 0f), YapperTheme.U32(YapperTheme.Separator));

        var focal = _store.Get(_yapId);
        var target = _replyTarget ?? focal;
        var y = tl.Y;
        if (_replyTarget is { } picked)
        {
            using (YapperFonts.Get(YapperText.Meta)?.Push())
            {
                var rowH = Px(TargetRowH);
                var label = string.Format(Loc.T("os.yapper_replying_to"), $"@{picked.Author?.Handle}");
                dl.AddText(new Vector2(tl.X + Px(16f), y + (rowH - ImGui.GetTextLineHeight()) * 0.5f),
                    YapperTheme.U32(YapperTheme.Accent), TruncateToWidth(label, winW - Px(64f)));
                ImGui.SetCursorScreenPos(new Vector2(tl.X + winW - Px(40f), y + (rowH - Px(26f)) * 0.5f));
                if (YapperChrome.IconButton("##yapTargetCancel", FontAwesomeIcon.Times, Px(26f), Px(11f), YapperTheme.MutedInk))
                {
                    _replyTarget = null;
                }
                y += rowH;
            }
        }
        if (_sendError is { } error)
        {
            using (YapperFonts.Get(YapperText.Meta)?.Push())
            {
                dl.AddText(new Vector2(tl.X + Px(16f), y + Px(3f)), ImGui.GetColorU32(UiColors.Danger),
                    TruncateToWidth(error, winW - Px(32f)));
            }
            y += Px(22f);
        }

        var rowTop = y;
        var baseH = Px(DockBaseH);
        var avatarR = Px(16f);
        var me = _me();
        YapperChrome.Avatar(dl, _mediaCache, me?.ProfileId ?? Guid.Empty, me?.Avatar, me?.DisplayName, me?.EquippedFrameRef,
            new Vector2(tl.X + pad + avatarR, rowTop + baseH * 0.5f), avatarR);

        var sendSize = Px(36f);
        var expandSize = Px(32f);
        var fieldX = tl.X + pad + avatarR * 2f + Px(10f);
        var fieldW = winW - (fieldX - tl.X) - pad - sendSize - expandSize - Px(12f);
        var fieldH = Px(40f);
        var fieldTl = new Vector2(fieldX, rowTop + (baseH - fieldH) * 0.5f);
        dl.AddRectFilled(fieldTl, fieldTl + new Vector2(fieldW, fieldH), YapperTheme.U32(YapperTheme.Surface), fieldH * 0.5f);
        dl.AddRect(fieldTl, fieldTl + new Vector2(fieldW, fieldH), YapperTheme.U32(YapperTheme.CardLine), fieldH * 0.5f);

        var canReply = target is { Deleted: false } && !_sending;
        ImGui.SetCursorScreenPos(fieldTl + new Vector2(Px(14f), (fieldH - ImGui.GetFrameHeight()) * 0.5f));
        ImGui.SetNextItemWidth(fieldW - Px(24f));
        ImGui.PushStyleColor(ImGuiCol.FrameBg, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.TextDisabled, YapperTheme.FaintInk);
        var submitted = ImGui.InputTextWithHint("##yapInlineReply", Loc.T("os.yapper_reply_hint"), ref _replyText,
            YapperLimits.TextRawMaxLength, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.PopStyleColor(4);
        _mentions.Draw("yapInline", ref _replyText, new Vector2(fieldTl.X, fieldTl.Y - Px(34f)), fieldW);

        ImGui.SetCursorScreenPos(new Vector2(fieldTl.X + fieldW + Px(4f), rowTop + (baseH - expandSize) * 0.5f));
        if (YapperChrome.IconButton("##yapInlineExpand", FontAwesomeIcon.ExpandAlt, expandSize, Px(13f), YapperTheme.MutedInk)
            && target is { Deleted: false } expandTarget)
        {
            var draft = _replyText;
            _replyText = string.Empty;
            _openComposer(expandTarget, draft);
        }

        var limit = YapperLimits.MaxTextLength(_host.IsSupporter);
        var used = YapTextParser.EffectiveLength(_replyText);
        var canSend = canReply && used > 0 && used <= limit;
        var sendTl = new Vector2(tl.X + winW - pad - sendSize, rowTop + (baseH - sendSize) * 0.5f);
        ImGui.SetCursorScreenPos(sendTl);
        var sendClicked = ImGui.InvisibleButton("##yapInlineSend", new Vector2(sendSize, sendSize));
        if (canSend)
        {
            HandOnHover();
        }
        var sendC = sendTl + new Vector2(sendSize, sendSize) * 0.5f;
        dl.AddCircleFilled(sendC, sendSize * 0.5f, YapperTheme.U32(canSend ? YapperTheme.Accent : YapperTheme.Accent with { W = 0.3f }));
        if (_sending)
        {
            AetherLove.Widgets.LoadingSpinner.Draw(sendC, Px(8f), Px(2f), YapperTheme.U32(YapperTheme.OnAccent));
        }
        else
        {
            IconDraw.AddCentered(dl, FontAwesomeIcon.ArrowUp, Px(14f), sendC, YapperTheme.U32(YapperTheme.OnAccent));
        }
        if (used > limit)
        {
            using (YapperFonts.Get(YapperText.Meta)?.Push())
            {
                var count = $"{used}/{limit}";
                dl.AddText(new Vector2(fieldTl.X + fieldW - ImGui.CalcTextSize(count).X - Px(14f), fieldTl.Y - Px(16f)),
                    ImGui.GetColorU32(UiColors.Danger), count);
            }
        }
        if ((sendClicked || submitted) && canSend && target is not null)
        {
            SendInline(target);
        }
    }

    /// <summary>Posts the dock's text as a reply through the normal create call. The draft stays on failure, and a
    /// second send cannot start while one is in flight.</summary>
    private void SendInline(YapDto target)
    {
        _sending = true;
        _sendError = null;
        var text = _replyText;
        var parentId = target.Id;
        _ = Task.Run(async () =>
        {
            try
            {
                var created = await _host.CreateYapAsync(new YapCreateDto(
                    YapKind.Reply, text, parentId, null, YapVisibility.Everyone, false, null)).ConfigureAwait(false);
                _store.Upsert(created);
                _sentPending = created;
            }
            catch (Exception ex)
            {
                _sendError = AetherLove.Services.HubErrorText.Localize(ex);
            }
            finally
            {
                _sending = false;
            }
        });
    }

    /// <summary>Runs on the draw thread: clears the draft and puts the new reply where it belongs.</summary>
    private void ApplyInlineSent(YapDto created)
    {
        _replyText = string.Empty;
        _replyTarget = null;
        if (created.ParentYapId is { } parentId)
        {
            _store.Update(parentId, p => p with { ReplyCount = p.ReplyCount + 1 });
            if (parentId == _yapId)
            {
                if (!_replyIds.Contains(created.Id))
                {
                    _replyIds.Insert(0, created.Id);
                }
            }
            else
            {
                if (!_branches.TryGetValue(parentId, out var branch))
                {
                    branch = new Branch { Loaded = false };
                    _branches[parentId] = branch;
                }
                if (!branch.Ids.Contains(created.Id))
                {
                    branch.Ids.Add(created.Id);
                }
                branch.Open = true;
                if (!branch.Loaded)
                {
                    LoadBranch(parentId, branch);
                }
            }
        }
        _onInlinePosted(created);
    }
}
