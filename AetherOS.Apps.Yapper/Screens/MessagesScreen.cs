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

/// <summary>The DM inbox: conversation rows with decrypted previews and unread dots, plus the
/// new-message people search.</summary>
internal sealed class MessagesScreen
{
    private readonly IYapperHost _host;
    private readonly DmStore _dms;
    private readonly YapperMediaCache _mediaCache;
    private readonly Action<Guid> _openChat;
    private readonly Action _back;
    private readonly Action _openMenu;

    private volatile bool _loading;
    private bool _composeOpen;
    private string _query = string.Empty;
    private string _searchedQuery = string.Empty;
    private DateTime _queryEditedAt;
    private volatile bool _searching;
    private volatile YapperUserRowDto[]? _results;

    public MessagesScreen(IYapperHost host, DmStore dms, YapperMediaCache mediaCache, Action<Guid> openChat, Action back,
        Action openMenu)
    {
        _host = host;
        _dms = dms;
        _mediaCache = mediaCache;
        _openChat = openChat;
        _back = back;
        _openMenu = openMenu;
    }

    public void OnShow()
    {
        _composeOpen = false;
        _query = string.Empty;
        _searchedQuery = string.Empty;
        _results = null;
        Refresh();
        _ = Task.Run(() => _host.EnsureDmKeysAsync());
    }

    public void Refresh()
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
                _dms.SetConversations(await _host.GetDmConversationsAsync().ConfigureAwait(false));
            }
            catch (Exception)
            {
            }
            finally
            {
                _loading = false;
            }
        });
    }

    public void Draw(OsAppContext ctx)
    {
        YapperChrome.ScreenHeader("yapInbox", Loc.T("os.yapper_nav_inbox"), _back, _openMenu);
        var winW = ImGui.GetWindowSize().X;
        var pad = Px(16f);

        ImGui.Dummy(new Vector2(0f, Px(6f)));
        var titleTl = ImGui.GetCursorScreenPos();
        YapperChrome.SectionTitle(Loc.T("os.yapper_messages_title"));
        ImGui.SetCursorScreenPos(new Vector2(titleTl.X + winW - pad - Px(34f), titleTl.Y - Px(6f)));
        if (YapperChrome.IconButton("##yapDmNew", _composeOpen ? FontAwesomeIcon.Times : FontAwesomeIcon.PenSquare, Px(34f), Px(16f),
                YapperTheme.Accent))
        {
            _composeOpen = !_composeOpen;
        }
        ImGui.SetCursorScreenPos(titleTl + new Vector2(0f, Px(30f)));

        if (_composeOpen)
        {
            ImGui.SetCursorPosX(pad);
            var tl = ImGui.GetCursorScreenPos();
            var fieldW = winW - pad * 2f;
            var h = Px(40f);
            var dl = ImGui.GetWindowDrawList();
            dl.AddRectFilled(tl, tl + new Vector2(fieldW, h), YapperTheme.U32(YapperTheme.Surface), Px(12f));
            dl.AddRect(tl, tl + new Vector2(fieldW, h), YapperTheme.U32(YapperTheme.CardLine), Px(12f));
            IconDraw.AddCentered(dl, FontAwesomeIcon.Search, Px(13f), tl + new Vector2(Px(18f), h * 0.5f), YapperTheme.U32(YapperTheme.MutedInk));
            ImGui.SetCursorScreenPos(tl + new Vector2(Px(34f), (h - ImGui.GetFrameHeight()) * 0.5f));
            ImGui.SetNextItemWidth(fieldW - Px(44f));
            ImGui.PushStyleColor(ImGuiCol.FrameBg, Vector4.Zero);
            ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, Vector4.Zero);
            ImGui.PushStyleColor(ImGuiCol.FrameBgActive, Vector4.Zero);
            ImGui.PushStyleColor(ImGuiCol.TextDisabled, YapperTheme.FaintInk);
            var query = _query;
            if (ImGui.InputTextWithHint("##yapDmSearch", Loc.T("os.yapper_dm_search_hint"), ref query, 100))
            {
                _query = query;
                _queryEditedAt = DateTime.UtcNow;
            }
            ImGui.PopStyleColor(4);
            ImGui.SetCursorScreenPos(tl + new Vector2(0f, h + Px(6f)));
            ImGui.Dummy(new Vector2(fieldW, 0f));
            MaybeSearch();
        }

        PushScrollbarStyle();
        using var scroll = ImRaii.Child("##yapDmList", new Vector2(0f, 0f), false);
        if (!scroll.Success)
        {
            PopScrollbarStyle();
            return;
        }

        if (_composeOpen && _query.Trim().Length >= 2)
        {
            foreach (var row in _results ?? [])
            {
                DrawUserRow(row, pad);
            }
            PopScrollbarStyle();
            return;
        }

        var conversations = _dms.Conversations();
        if (conversations.Count == 0)
        {
            YapperChrome.CenteredNote(Loc.T(_loading ? "os.yapper_loading" : "os.yapper_dm_empty"));
        }
        foreach (var conv in conversations)
        {
            DrawConversationRow(conv, pad, winW);
        }
        ImGui.Dummy(new Vector2(0f, Px(12f)));
        PopScrollbarStyle();
    }

    private void DrawConversationRow(YapperDmConversationDto conv, float pad, float winW)
    {
        var avatarR = Px(23f);
        var rowH = avatarR * 2f + Px(34f);
        var tl = ImGui.GetCursorScreenPos();
        if (ImGui.InvisibleButton($"##yapDmRow{conv.Peer.ProfileId:N}", new Vector2(winW, rowH)))
        {
            _openChat(conv.Peer.ProfileId);
        }
        HandOnHover();
        var dl = ImGui.GetWindowDrawList();
        if (ImGui.IsItemHovered())
        {
            dl.AddRectFilled(tl, tl + new Vector2(winW, rowH), YapperTheme.U32(YapperTheme.Hover));
        }

        var center = tl + new Vector2(pad + avatarR, rowH * 0.5f);
        YapperChrome.Avatar(dl, _mediaCache, conv.Peer.ProfileId, conv.Peer.Avatar, conv.Peer.DisplayName, conv.Peer.FrameRef,
            center, avatarR);

        var textX = tl.X + pad + avatarR * 2f + Px(12f);
        var rightW = Px(46f);
        var textW = winW - (textX - tl.X) - pad - rightW;
        float nameH;
        using (YapperFonts.Get(YapperText.Body)?.Push())
        {
            nameH = ImGui.GetTextLineHeight();
            dl.AddText(new Vector2(textX, tl.Y + Px(17f)), YapperTheme.U32(YapperTheme.AuthorInk),
                TruncateToWidth(conv.Peer.DisplayName, textW));
        }
        using (YapperFonts.Get(YapperText.Support)?.Push())
        {
            dl.AddText(new Vector2(textX, tl.Y + Px(17f) + nameH + Px(3f)),
                YapperTheme.U32(conv.Unread > 0 ? YapperTheme.Ink : YapperTheme.MutedInk), TruncateToWidth(Preview(conv), textW));
        }
        using (YapperFonts.Get(YapperText.Meta)?.Push())
        {
            var time = YapCard.RelativeTime(conv.LastMessageAtUtc);
            var tw = ImGui.CalcTextSize(time).X;
            dl.AddText(new Vector2(tl.X + winW - pad - tw, tl.Y + Px(19f)), YapperTheme.U32(YapperTheme.MutedInk), time);
        }
        if (conv.Unread > 0)
        {
            dl.AddCircleFilled(new Vector2(tl.X + winW - pad - Px(5f), tl.Y + Px(17f) + nameH + Px(12f)), Px(5f),
                YapperTheme.U32(YapperTheme.Accent));
        }
        dl.AddLine(new Vector2(textX, tl.Y + rowH - Px(1f)), new Vector2(tl.X + winW, tl.Y + rowH - Px(1f)),
            YapperTheme.U32(YapperTheme.Separator));
        ImGui.SetCursorScreenPos(tl + new Vector2(0f, rowH));
        ImGui.Dummy(new Vector2(winW, 0f));
    }

    private string Preview(YapperDmConversationDto conv)
    {
        if (conv.LastMessage is not { } last)
        {
            return Loc.T("os.yapper_dm_preview_none");
        }
        if (last.DeletedAtUtc is not null)
        {
            return Loc.T("os.yapper_dm_deleted");
        }
        if (last.Gif is not null)
        {
            return Loc.T("gif.preview");
        }
        // A picture with no caption carries no ciphertext, which is not the same as an unreadable message.
        if (last.Image is not null && last.Ciphertext.Length == 0)
        {
            return Loc.T("chat.preview_image");
        }
        // Keys provision asynchronously, so a preview drawn before they land must not claim the message is
        // undecryptable; it decrypts on a later frame once the pair is in.
        var key = _dms.PeerKey(conv.Peer.ProfileId) ?? conv.PeerPublicKey;
        if (!_host.HasDmKeys || key is null)
        {
            return Loc.T("os.yapper_dm_keys_pending");
        }
        var text = _host.DecryptDm(key, last.Ciphertext, last.Nonce);
        return text?.Replace('\n', ' ') ?? Loc.T("os.yapper_dm_undecryptable");
    }

    private void DrawUserRow(YapperUserRowDto row, float pad)
    {
        var winW = ImGui.GetWindowSize().X;
        var rowH = Px(56f);
        var tl = ImGui.GetCursorScreenPos();
        if (ImGui.InvisibleButton($"##yapDmPick{row.ProfileId:N}", new Vector2(winW, rowH)))
        {
            _openChat(row.ProfileId);
        }
        HandOnHover();
        var dl = ImGui.GetWindowDrawList();
        if (ImGui.IsItemHovered())
        {
            dl.AddRectFilled(tl, tl + new Vector2(winW, rowH), YapperTheme.U32(YapperTheme.Hover));
        }
        var r = Px(19f);
        YapperChrome.Avatar(dl, _mediaCache, row.ProfileId, row.Avatar, row.DisplayName, row.FrameRef,
            tl + new Vector2(pad + r, rowH * 0.5f), r);
        var textX = tl.X + pad + r * 2f + Px(12f);
        var textW = winW - (textX - tl.X) - pad;
        using (YapperFonts.Get(YapperText.Body)?.Push())
        {
            dl.AddText(new Vector2(textX, tl.Y + rowH * 0.5f - ImGui.GetTextLineHeight()), YapperTheme.U32(YapperTheme.AuthorInk),
                TruncateToWidth(row.DisplayName, textW));
        }
        using (YapperFonts.Get(YapperText.Meta)?.Push())
        {
            dl.AddText(new Vector2(textX, tl.Y + rowH * 0.5f + Px(1f)), YapperTheme.U32(YapperTheme.MutedInk),
                TruncateToWidth($"@{row.Handle}", textW));
        }
        ImGui.SetCursorScreenPos(tl + new Vector2(0f, rowH));
        ImGui.Dummy(new Vector2(winW, 0f));
    }

    private void MaybeSearch()
    {
        var trimmed = _query.Trim();
        if (trimmed.Length < 2 || _searching || trimmed == _searchedQuery
            || (DateTime.UtcNow - _queryEditedAt).TotalSeconds < 0.5)
        {
            return;
        }
        _searching = true;
        _ = Task.Run(async () =>
        {
            try
            {
                _results = await _host.SearchUsersAsync(trimmed).ConfigureAwait(false);
            }
            catch (Exception)
            {
                _results = [];
            }
            finally
            {
                // Settled either way, so a failing search is not retried every frame.
                _searchedQuery = trimmed;
                _searching = false;
            }
        });
    }
}
