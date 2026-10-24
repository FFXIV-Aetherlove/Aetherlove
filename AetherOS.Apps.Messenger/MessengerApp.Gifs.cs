using System;
using System.Numerics;
using System.Threading.Tasks;
using AetherLove.Services;
using AetherLove.Services.Localization;
using AetherLove.Shared.Messenger;
using AetherLove.UI;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace AetherOS.Apps.Messenger;

/// <summary>Klipy GIFs in a chat: the attach-menu entry, the send, and the in-bubble player. A GIF message
/// carries no ciphertext, only a reference every viewer loads from Klipy directly, so its previews come from
/// the reference rather than from decryption.</summary>
public sealed partial class MessengerApp
{
    private static readonly Vector4 GifTimeColor = new(0.75f, 0.75f, 0.75f, 0.40f);

    private static bool IsGifMessage(MessengerMessageDto msg) => msg.Gif is not null && msg.DeletedAtUtc is null;

    private void DrawAttachGifMenu()
    {
        if (!_gifPicker.Available)
        {
            return;
        }
        if (DrawIconMenuItem(FontAwesomeIcon.Film, Loc.T("gif.attach")))
        {
            ImGui.CloseCurrentPopup();
            _gifPicker.Open((item, _) => SendGif(item));
        }
    }

    /// <summary>Sends a picked GIF to whichever chat is open when the pick lands, as a reply when the composer
    /// has a reply target.</summary>
    private void SendGif(GifItem item)
    {
        if (_view != View.Chat || ResolveOpenChat() is not { } open)
        {
            return;
        }
        var epoch = open.Kind == MessengerChatKind.Group ? open.Group!.KeyEpoch : 0;
        var replyTo = _replyingToId;
        _replyingToId = null;
        _chatError = null;
        _scrollToBottom = 1f;
        var req = new SendMessengerGifRequest(open.ChatId, open.Kind, epoch, GifPicker.ToRef(item), replyTo);
        _ = Task.Run(async () =>
        {
            try
            {
                var dto = await _hub.SendMessengerGifAsync(req).ConfigureAwait(false);
                _store.ApplyMessage(dto);
                _uiActions.Enqueue(() => _scrollToBottom = 1f);
            }
            catch (Exception ex)
            {
                _chatError = GifSendError(ex);
                _uiActions.Enqueue(() =>
                {
                    if (_replyingToId is null && _chatId == open.ChatId)
                    {
                        _replyingToId = replyTo;
                    }
                });
                AetherLove.UiHost.Log.Warning(ex, "[MessengerApp] GIF send failed.");
            }
        });
    }

    private string GifSendError(Exception ex)
        => ex is Microsoft.AspNetCore.SignalR.HubException or RateLimitException or InvalidOperationException
           || !_hub.IsConnected
            ? FriendlyHubError(ex)
            : Loc.T("gif.send_failed");

    private float GifFooterHeight(bool isGroupEnd)
        => isGroupEnd ? ImGui.GetTextLineHeight() + Px(10f) : Px(6f);

    /// <summary>Mirrors <see cref="DrawGifMessage"/>'s layout for rows not drawn yet.</summary>
    private float GifRowHeight(OpenChatInfo open, MessengerMessageDto msg, bool isGroupStart, bool isGroupEnd,
        float windowWidth)
    {
        var size = ThumbSize(msg.Gif!.Width, msg.Gif.Height, windowWidth);
        return AuthorNameHeight(open, msg, isGroupStart) + ReplyQuoteHeight(open, msg) + size.Y
            + ReactionsHeight(msg) + GifFooterHeight(isGroupEnd);
    }

    /// <summary>A GIF bubble: sized like a picture, with the text bubble's reply quote, pin, reactions and
    /// right-click menu. A left click only matters while GIFs wait for consent.</summary>
    private void DrawGifMessage(OpenChatInfo open, MessengerMessageDto msg, float windowWidth, bool isGroupStart,
        bool isGroupEnd)
    {
        var gif = msg.Gif!;
        var mine = msg.SenderAccountId == _store.MyAccountId;
        var dl = ImGui.GetWindowDrawList();
        var cursorPos = ImGui.GetCursorScreenPos();
        var groupPeer = open.Kind == MessengerChatKind.Group && !mine;
        var avatarGutter = groupPeer ? Px(34f) : 0f;

        var (entryDy, entryAlpha) = MessageEntrance(msg.Id);
        var fading = entryAlpha < 0.999f;
        if (fading)
        {
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, entryAlpha * ImGui.GetStyle().Alpha);
        }

        var size = ThumbSize(gif.Width, gif.Height, windowWidth);
        var left = mine ? cursorPos.X + windowWidth - size.X - Px(10f) : cursorPos.X + Px(10f) + avatarGutter;

        var authorH = AuthorNameHeight(open, msg, isGroupStart);
        if (authorH > 0f)
        {
            dl.AddText(new Vector2(left + Px(2f), cursorPos.Y + entryDy),
                AuthorColor(msg.SenderAccountId), SenderName(open, msg.SenderAccountId));
        }

        var quoteH = ReplyQuoteHeight(open, msg);
        if (quoteH > 0f)
        {
            var quoteW = MathF.Max(size.X, windowWidth * ImageBubbleMaxWidthFraction);
            var quoteLeft = mine ? left + size.X - quoteW : left;
            DrawReplyQuote(open, msg, quoteLeft, cursorPos.Y + entryDy + authorH, quoteW);
        }

        var tl = new Vector2(left, cursorPos.Y + entryDy + authorH + quoteH);
        var br = tl + size;
        var rounding = Px(12f);

        ImGui.SetCursorScreenPos(tl);
        var clicked = ImGui.InvisibleButton($"##msgrGif{msg.Id:N}", size);
        var state = _gifPicker.DrawInline(gif.Url, tl, br, rounding);
        if (state == GifLoadState.NeedsConsent)
        {
            SharedUiHelpers.HandOnHover();
            if (clicked)
            {
                _gifPicker.RequestConsent();
            }
        }
        if (ImGui.BeginPopupContextItem($"##msgrCtx{msg.Id}", ImGuiPopupFlags.MouseButtonRight))
        {
            DrawMessageContextMenu(msg, null);
            ImGui.EndPopup();
        }

        SyncPinState(msg);
        if (msg.PinnedAtUtc is not null)
        {
            DrawPinMarker(tl, size.X, msg.Id, mine);
        }
        if (msg.Id == _scrollTargetMessageId && _flashTimer > 0f)
        {
            var p = 1f - _flashTimer / FlashDuration;
            var a = MathF.Abs(MathF.Sin(p * FlashPulses * MathF.PI));
            dl.AddRect(tl, br, ImGui.GetColorU32(ThemeService.Current.AccentDark with { W = a }), rounding,
                ImDrawFlags.None, Px(4f));
        }
        if (groupPeer && isGroupEnd)
        {
            DrawSenderGutterAvatar(open, msg, dl, cursorPos.X, br.Y);
        }

        var reactionsH = DrawReactions(msg, mine, tl.X, br.Y, size.X);

        if (isGroupEnd)
        {
            var seenSuffix = mine && msg.Kind == MessengerChatKind.Direct && msg.ReadByPeerAtUtc is not null
                ? Loc.T("chat.seen_suffix")
                : string.Empty;
            var timeStr = msg.CreatedAtUtc.LocalDateTime.ToString("HH:mm") + seenSuffix;
            var tsz = ImGui.CalcTextSize(timeStr);
            var tx = mine ? br.X - tsz.X : tl.X;
            dl.AddText(new Vector2(tx, br.Y + reactionsH + Px(3f)), Col(GifTimeColor), timeStr);
        }
        ImGui.SetCursorScreenPos(cursorPos
            + new Vector2(0, authorH + quoteH + size.Y + reactionsH + GifFooterHeight(isGroupEnd)));

        if (fading)
        {
            ImGui.PopStyleVar();
        }
    }
}
