using System;
using System.Numerics;
using System.Threading.Tasks;
using AetherLove.Services;
using AetherLove.Services.Localization;
using AetherLove.Shared;
using AetherLove.Shared.Messaging;
using AetherLove.UI;
using Dalamud.Bindings.ImGui;

namespace AetherLove.Screens;

/// <summary>Klipy GIFs in a match chat: the attach-menu send and the bubble. A GIF travels by reference with no
/// ciphertext and every viewer loads it from Klipy, so unlike a selfie it has no viewer, expiry or report
/// flow; its right-click menu is the text bubble's, without copy and translate.</summary>
public partial class ChatScreen
{
    private readonly GifPicker _gifPicker;
    private string _gifError = string.Empty;
    private float _gifErrorTimer;

    /// <summary>Called from the picker inside <see cref="Draw"/>, so the reply target is read and cleared on the
    /// draw thread; the sent row is appended from the server's copy, as the peer only gets it by push.</summary>
    private void SendGif(GifItem item)
    {
        if (_peerId == Guid.Empty)
        {
            return;
        }
        var peer = _peerId;
        var gif = GifPicker.ToRef(item);
        var replyTarget = _replyingToId;
        _replyingToId = null;
        var replyForServer = replyTarget is { } target && !_unsentTempIds.Contains(target) ? replyTarget : null;
        _ = Task.Run(async () =>
        {
            try
            {
                var dto = await _hub.SendChatGifAsync(new SendChatGifRequest(peer, gif, replyForServer))
                    .ConfigureAwait(false);
                _uiActions.Enqueue(() =>
                {
                    if (_peerId != peer)
                    {
                        return;
                    }
                    lock (_messagesLock)
                    {
                        _messages.Add(new DisplayedMessage(dto.Id, string.Empty, true, dto.CreatedAtUtc, null,
                            Gif: dto.Gif ?? gif));
                        _entryAnim[dto.Id] = 0f;
                    }
                    if (replyTarget is { } rt)
                    {
                        _replyTo[dto.Id] = rt;
                    }
                    _msgRowH.Clear();
                    _scrollToBottom = 1f;
                });
            }
            catch (Exception ex)
            {
                var text = GifErrorText(ex);
                _uiActions.Enqueue(() =>
                {
                    _gifError = text;
                    _gifErrorTimer = 4f;
                });
                UiHost.Log.Warning(ex, "[ChatScreen] GIF send failed.");
            }
        });
    }

    private static string GifErrorText(Exception ex) =>
        ex is RateLimitException || ex.Message.Contains(HubErrors.Sentinel, StringComparison.Ordinal)
            ? HubErrorText.Localize(ex)
            : Loc.T("gif.send_failed");

    /// <summary>Reserve height for an undrawn GIF row, divider excluded; must mirror <see cref="DrawGifMessage"/>.</summary>
    private float GifRowHeight(DisplayedMessage msg, bool isGroupEnd, float windowWidth)
    {
        var gif = msg.Gif!;
        var lineH = ImGui.GetTextLineHeight();
        return ReplyQuoteHeight(msg.Id)
            + ThumbSize(gif.Width, gif.Height, windowWidth).Y
            + ReactionsHeight(msg.Id)
            + (isGroupEnd ? lineH + Px(8f) : Px(2f));
    }

    private void DrawGifMessage(DisplayedMessage msg, float windowWidth, bool isGroupEnd)
    {
        var gif = msg.Gif!;
        var dl = ImGui.GetWindowDrawList();
        var cursorPos = ImGui.GetCursorScreenPos();
        var size = ThumbSize(gif.Width, gif.Height, windowWidth);
        var rounding = Px(12f);

        var (entryDy, entryAlpha) = MessageEntrance(msg.Id);
        var fading = entryAlpha < 0.999f;
        if (fading)
        {
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, entryAlpha * ImGui.GetStyle().Alpha);
        }

        var left = msg.IsOwn ? cursorPos.X + windowWidth - size.X - Px(10f) : cursorPos.X + Px(10f);
        var quoteH = ReplyQuoteHeight(msg.Id);
        if (quoteH > 0f)
        {
            DrawReplyQuote(msg.Id, left, cursorPos.Y + entryDy, size.X);
        }
        var tl = new Vector2(left, cursorPos.Y + entryDy + quoteH);
        var br = tl + size;

        var state = _gifPicker.DrawInline(gif.Url, tl, br, rounding);
        if (_pinned.Contains(msg.Id))
        {
            DrawPinMarker(tl, size.X, msg.Id, msg.IsOwn);
        }
        if (msg.Id == _scrollTargetMessageId && _flashTimer > 0f)
        {
            var p = 1f - (_flashTimer / FlashDuration);
            var a = MathF.Abs(MathF.Sin(p * FlashPulses * MathF.PI));
            dl.AddRect(tl, br, ImGui.GetColorU32(ThemeService.Current.AccentDark with { W = a }), rounding,
                ImDrawFlags.RoundCornersAll, Px(4f));
        }

        ImGui.SetCursorScreenPos(tl);
        var clicked = ImGui.InvisibleButton($"##chatGif{msg.Id:N}", size);
        var needsConsent = state == GifLoadState.NeedsConsent;
        if (needsConsent)
        {
            HandOnHover();
        }
        if (clicked && needsConsent)
        {
            _gifPicker.RequestConsent();
        }
        if (ImGui.BeginPopupContextItem($"##msgCtx{msg.Id}", ImGuiPopupFlags.MouseButtonRight))
        {
            DrawMessageContextMenu(msg);
            ImGui.EndPopup();
        }

        var reactionsH = DrawReactions(msg, tl.X, br.Y, size.X);

        if (isGroupEnd)
        {
            var local = msg.SentAt.LocalDateTime;
            var seenSuffix = msg.IsOwn && msg.ReadByOtherAtUtc is not null ? Loc.T("chat.seen_suffix") : string.Empty;
            var timeStr = local.ToString("HH:mm") + seenSuffix;
            var timeSize = ImGui.CalcTextSize(timeStr);
            var timeX = msg.IsOwn ? br.X - timeSize.X : tl.X;
            dl.AddText(new Vector2(timeX, br.Y + reactionsH + Px(2f)),
                ImGui.GetColorU32(new Vector4(0.75f, 0.75f, 0.75f, 0.4f)), timeStr);
            ImGui.SetCursorScreenPos(cursorPos + new Vector2(0f, quoteH + size.Y + reactionsH + timeSize.Y + Px(8f)));
        }
        else
        {
            ImGui.SetCursorScreenPos(cursorPos + new Vector2(0f, quoteH + size.Y + reactionsH + Px(2f)));
        }

        if (fading)
        {
            ImGui.PopStyleVar();
        }
    }
}
