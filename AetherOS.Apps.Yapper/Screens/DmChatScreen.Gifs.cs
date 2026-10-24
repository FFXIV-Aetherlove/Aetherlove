using System;
using System.Numerics;
using System.Threading.Tasks;
using AetherLove.Services;
using AetherLove.Services.Localization;
using AetherLove.Shared;
using AetherLove.Shared.Yapper;
using AetherLove.UI;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.Yapper.Screens;

/// <summary>Klipy GIFs in a DM: sent by reference from the shared picker and drawn as a bare GIF in place of
/// a bubble. A GIF carries no ciphertext; the server stores the link, so it is not end-to-end encrypted.</summary>
internal sealed partial class DmChatScreen
{
    private readonly GifPicker _gifs;

    private void SendGif(Guid peerId, GifItem item)
    {
        if (peerId != _peerId)
        {
            return;
        }
        var replyTo = _replyingToId;
        _replyingToId = null;
        _chatError = null;
        _scrollToBottom = 1f;
        var request = new SendYapperDmGifRequest(peerId, GifPicker.ToRef(item), replyTo);
        _ = Task.Run(async () =>
        {
            try
            {
                var sent = await _host.SendDmGifAsync(request).ConfigureAwait(false);
                _dms.Append(peerId, sent, _dms.Peer(peerId), countUnread: false);
                _scrollToBottom = 1f;
            }
            catch (Exception ex)
            {
                _chatError = ex.Message?.Contains(HubErrors.Sentinel, StringComparison.Ordinal) == true
                    ? HubErrorText.Localize(ex)
                    : Loc.T("gif.send_failed");
                AetherLove.UiHost.Log.Warning(ex, "[YapperDm] GIF send failed.");
            }
        });
    }

    private Vector2 GifThumbSize(AetherLove.Shared.Gifs.GifRefDto gif, float windowWidth)
    {
        var maxW = windowWidth * 0.58f;
        var maxH = Px(ImageBubbleMaxH);
        float w = gif.Width > 0 ? gif.Width : 4;
        float h = gif.Height > 0 ? gif.Height : 3;
        var scale = MathF.Min(maxW / w, maxH / h);
        return new Vector2(MathF.Max(Px(80f), w * scale), MathF.Max(Px(60f), h * scale));
    }

    /// <summary>A GIF message: the reply quote, the GIF at its own aspect, reactions, pin marker and the time
    /// line, with the same right-click menu as a text bubble. A tap on the consent card asks for consent.</summary>
    private void DrawGifMessage(YapperDmMessageDto msg, byte[]? peerKey, float windowWidth, bool mine,
        bool isGroupStart, bool isGroupEnd)
    {
        var gif = msg.Gif!;
        var dl = ImGui.GetWindowDrawList();
        var cursorPos = ImGui.GetCursorScreenPos();
        var size = GifThumbSize(gif, windowWidth);

        var (entryDy, entryAlpha) = MessageEntrance(msg.Id);
        var fading = entryAlpha < 0.999f;
        if (fading)
        {
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, entryAlpha * ImGui.GetStyle().Alpha);
        }

        var left = mine ? cursorPos.X + windowWidth - size.X - Px(10f) : cursorPos.X + Px(10f);
        var quoteH = ReplyQuoteHeight(msg);
        if (quoteH > 0f)
        {
            DrawReplyQuote(msg, peerKey, left, cursorPos.Y + entryDy, size.X);
        }
        var tl = new Vector2(left, cursorPos.Y + entryDy + quoteH);
        var br = tl + size;

        ImGui.SetCursorScreenPos(tl);
        var clicked = ImGui.InvisibleButton($"##yapDmGif{msg.Id:N}", size);
        var state = _gifs.DrawInline(gif.Url, tl, br, Px(12f));
        if (state == GifLoadState.NeedsConsent)
        {
            SharedUiHelpers.HandOnHover();
            if (clicked)
            {
                _gifs.RequestConsent();
            }
        }
        if (ImGui.BeginPopupContextItem($"##yapDmGifCtx{msg.Id:N}", ImGuiPopupFlags.MouseButtonRight))
        {
            DrawMessageContextMenu(msg, null, mine);
            ImGui.EndPopup();
        }

        var corners = BubbleCorners(mine, isGroupStart, isGroupEnd);
        SyncPinState(msg);
        if (msg.PinnedAtUtc is not null)
        {
            DrawPinMarker(tl, size.X, msg.Id, mine);
        }
        if (msg.Id == _scrollTargetMessageId && _flashTimer > 0f)
        {
            var p = 1f - _flashTimer / FlashDuration;
            var a = MathF.Abs(MathF.Sin(p * FlashPulses * MathF.PI));
            dl.AddRect(tl, br, ImGui.GetColorU32(YapperTheme.Accent with { W = a }), Px(12f), corners,
                Px(4f));
        }

        var reactionsH = DrawReactions(msg, mine, left, br.Y, size.X);

        if (isGroupEnd)
        {
            var seenSuffix = mine && msg.ReadByPeerAtUtc is not null ? Loc.T("chat.seen_suffix") : string.Empty;
            var timeStr = msg.SentAtUtc.LocalDateTime.ToString("HH:mm") + seenSuffix;
            var tsz = ImGui.CalcTextSize(timeStr);
            var tx = mine ? br.X - tsz.X : tl.X;
            dl.AddText(new Vector2(tx, br.Y + reactionsH + Px(3f)),
                ImGui.GetColorU32(new Vector4(0.75f, 0.75f, 0.75f, 0.4f)), timeStr);
            ImGui.SetCursorScreenPos(cursorPos + new Vector2(0f, quoteH + size.Y + reactionsH + tsz.Y + Px(8f)));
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
