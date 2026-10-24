using System;
using System.Numerics;
using System.Threading.Tasks;
using AetherLove.Services.Localization;
using AetherLove.Shared.Gifs;
using AetherLove.Shared.Yapper;
using AetherLove.UI;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace AetherOS.Apps.Yapper;

/// <summary>How a yap is framed. <see cref="Feed"/> is a lightly lifted card in a list; <see cref="Focal"/> is the
/// open yap at the head of a conversation, larger and unframed; <see cref="Reply"/> is a compact row under it.</summary>
internal enum YapCardStyle
{
    Feed,
    Focal,
    Reply,
}

/// <summary>What a reply row in a conversation needs beyond the yap: where it hangs in the thread and what its
/// controls do.</summary>
internal sealed record YapReplyRow(
    string? ToHandle,
    bool ConnectAbove,
    bool ConnectBelow,
    Action OnReply,
    string? FoldLabel,
    Action? OnFold,
    float IndentPx);

/// <summary>The workhorse card: author row, text, full-width gallery, embed card, blur states, action row with
/// optimistic counts and reactions, the options sheet, tombstone and one-level repost inset. Reads and writes
/// through the store so every surface stays in sync.</summary>
internal sealed class YapCard(
    IYapperHost host,
    YapperStore store,
    YapperMediaCache mediaCache,
    AetherLove.UI.TranslateUi translate,
    GifPicker gifs,
    YapperSheet sheet,
    Func<Guid?> myProfileId,
    Action<YapDto> openDetail,
    Action<YapDto> onReply,
    Action<YapDto> onQuote,
    Action<YapDto> onEdit,
    Action<YapDto> onDeleted,
    Action<Guid> openProfile,
    Action<YapDto, int> openImage,
    Action<YapDto> onReport,
    Action<YapAuthorDto, bool> onModerate,
    Action<YapEmbedDto> openEmbed,
    Func<Guid?> pinnedYapId,
    Action<Guid?> setPinned)
{
    private const float FeedMarginX = 11f;
    private const float FeedPadX = 12f;
    private const float FeedPadTop = 13f;
    private const float FeedPadBottom = 3f;
    private const float FeedGap = 10f;
    private const float FeedRadius = 16f;
    private const float FlatPadX = 16f;
    private const float MosaicRadius = 11f;

    private readonly System.Collections.Generic.Dictionary<Guid, (string Src, AetherLove.Emoji.ParsedMessage Parsed)> _parsed = [];

    /// <summary>Emoji-aware parse of a yap body, memoized per yap so feeds don't re-parse every frame.</summary>
    private AetherLove.Emoji.ParsedMessage Parse(Guid id, string text)
    {
        if (_parsed.TryGetValue(id, out var entry) && entry.Src == text)
        {
            return entry.Parsed;
        }
        if (_parsed.Count > 600)
        {
            _parsed.Clear();
        }
        var parsed = AetherLove.Emoji.ParsedMessage.Parse(text);
        _parsed[id] = (text, parsed);
        return parsed;
    }

    /// <summary>Draws one card; its height is remembered so a muted or blocked author's cards can roll up from
    /// the size they actually had, and so the feed card's surface can be laid under it next frame. An inset card
    /// is a quote or reply parent rather than a feed row, so its height is not the row's.</summary>
    public void Draw(OsAppContext ctx, YapDto dto, bool inset = false, bool clickable = true, bool replyContext = true,
        YapCardStyle style = YapCardStyle.Feed, YapReplyRow? reply = null)
    {
        var top = ImGui.GetCursorPosY();
        if (style == YapCardStyle.Reply && reply is not null)
        {
            DrawReplyRow(ctx, dto, reply);
        }
        else
        {
            DrawCard(ctx, dto, clickable, replyContext, style);
        }
        if (!inset)
        {
            store.NoteHeight(dto.Id, dto.Author?.ProfileId, ImGui.GetCursorPosY() - top);
        }
    }

    private void DrawCard(OsAppContext ctx, YapDto dto, bool clickable, bool replyContext, YapCardStyle style)
    {
        var live = store.Get(dto.Id) ?? store.Upsert(dto);
        var winW = ImGui.GetWindowSize().X;
        var feed = style == YapCardStyle.Feed;
        var cardL = feed ? Px(FeedMarginX) : 0f;
        var cardR = feed ? winW - Px(FeedMarginX) : winW;
        var innerL = cardL + Px(feed ? FeedPadX : FlatPadX);
        var innerR = cardR - Px(feed ? FeedPadX : FlatPadX);
        var contentW = innerR - innerL;
        var startY = ImGui.GetCursorPosY();
        var startScreen = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();

        var knownH = feed ? store.HeightOf(live.Id) : null;
        if (knownH is { } h && h > Px(FeedGap))
        {
            DrawSurface(dl, startScreen, cardL, cardR, h - Px(FeedGap));
        }

        if (live.Deleted)
        {
            DrawTombstone(innerL, contentW, live);
            FinishCard(dl, feed, knownH, startScreen, startY, cardL, cardR);
            return;
        }
        if (live.Handicapped && !store.IsRevealed(live.Id))
        {
            DrawHandicapped(live, innerL);
            FinishCard(dl, feed, knownH, startScreen, startY, cardL, cardR);
            return;
        }

        ImGui.SetCursorPos(new Vector2(innerL, startY + Px(feed ? FeedPadTop : 12f)));
        DrawHeader(live, innerL, innerR, avatarR: Px(20f));

        if (replyContext && live.Kind == YapKind.Reply && live.InReplyTo is { } parent)
        {
            DrawNested(ctx, parent, innerL, contentW);
        }
        if (live.RepostOf is not null && live.Text is null)
        {
            // Plain repost: the target IS the content, framed under the reposter's header.
            DrawNested(ctx, live.RepostOf, innerL, contentW);
        }
        else
        {
            if (!string.IsNullOrEmpty(live.Text))
            {
                ImGui.Dummy(new Vector2(0f, Px(style == YapCardStyle.Focal ? 10f : 8f)));
                ImGui.SetCursorPosX(innerL);
                using (YapperFonts.Get(style == YapCardStyle.Focal ? YapperText.Parent : YapperText.Body)?.Push())
                {
                    // The body renders in its own child, which sits above the whole-card target, so the text
                    // itself must carry the open action or tapping it goes nowhere.
                    Parse(live.Id, translate.Display(live.Id, live.Text)).DrawWrapped(
                        $"##yapBody{live.Id:N}", contentW,
                        clickable ? () => openDetail(live) : null);
                }
                if (ImGui.BeginPopupContextItem($"##yapTrCtx{live.Id:N}", ImGuiPopupFlags.MouseButtonRight))
                {
                    translate.DrawMenuItems(live.Id, live.Text);
                    ImGui.EndPopup();
                }
            }
            DrawGallery(live, innerL, contentW, style == YapCardStyle.Focal);
            if (live.Gif is { } gif)
            {
                DrawGif(live, gif, innerL, contentW);
            }
            if (live.Embed is { } embed)
            {
                DrawEmbed(ctx, embed, innerL, contentW);
            }
            if (live.RepostOf is not null)
            {
                DrawNested(ctx, live.RepostOf, innerL, contentW);
            }
        }

        if (style == YapCardStyle.Focal)
        {
            DrawFocalStats(live, innerL, contentW);
        }
        else
        {
            ImGui.Dummy(new Vector2(0f, Px(4f)));
        }
        DrawActions(live, innerL, contentW);

        if (clickable)
        {
            // The whole-card open target is submitted last, so buttons above win their clicks.
            var endY = ImGui.GetCursorPosY();
            ImGui.SetCursorPos(new Vector2(cardL, startY));
            if (ImGui.InvisibleButton($"##yapOpen{live.Id:N}", new Vector2(cardR - cardL, Math.Max(1f, endY - startY))))
            {
                openDetail(live);
            }
            HandOnHover();
            ImGui.SetCursorPosY(endY);
        }
        FinishCard(dl, feed, knownH, startScreen, startY, cardL, cardR);
    }

    /// <summary>Closes a card: a feed card gets its bottom padding and the gap to the next one; a card that had no
    /// remembered height yet gets its surface now, so its first frame is framed too.</summary>
    private void FinishCard(ImDrawListPtr dl, bool feed, float? knownH, Vector2 startScreen, float startY,
        float cardL, float cardR)
    {
        if (!feed)
        {
            return;
        }
        ImGui.Dummy(new Vector2(0f, Px(FeedPadBottom)));
        if (knownH is null)
        {
            DrawSurface(dl, startScreen, cardL, cardR, ImGui.GetCursorPosY() - startY);
        }
        ImGui.Dummy(new Vector2(0f, Px(FeedGap) - ImGui.GetStyle().ItemSpacing.Y));
    }

    private static void DrawSurface(ImDrawListPtr dl, Vector2 startScreen, float cardL, float cardR, float height)
    {
        var winX = ImGui.GetWindowPos().X;
        var tl = new Vector2(winX + cardL, startScreen.Y);
        var br = new Vector2(winX + cardR, startScreen.Y + height);
        dl.AddRectFilled(tl, br, YapperTheme.U32(YapperTheme.CardFill), Px(FeedRadius));
        dl.AddRect(tl, br, YapperTheme.U32(YapperTheme.CardLine), Px(FeedRadius));
    }

    /// <summary>The author row: avatar, name over "@handle · time", and the options button at the right edge.</summary>
    private void DrawHeader(YapDto dto, float innerL, float innerR, float avatarR)
    {
        var dl = ImGui.GetWindowDrawList();
        var origin = ImGui.GetCursorScreenPos();
        var center = origin + new Vector2(avatarR, avatarR);
        var optionsW = Px(30f);

        // Submitted before the whole-card target so tapping the avatar or name opens the author instead.
        if (dto.Author is { } who)
        {
            ImGui.SetCursorScreenPos(origin);
            if (ImGui.InvisibleButton($"##yapAvatar{dto.Id:N}", new Vector2(avatarR * 2f, avatarR * 2f)))
            {
                openProfile(who.ProfileId);
            }
            HandOnHover();
        }
        YapperChrome.Avatar(dl, mediaCache, dto.Author?.ProfileId ?? Guid.Empty, dto.Author?.Avatar,
            dto.Author?.DisplayName, dto.Author?.FrameRef, center, avatarR);

        var textX = origin.X + avatarR * 2f + Px(10f);
        var textW = origin.X + (innerR - innerL) - optionsW - textX;
        float nameH;
        using (YapperFonts.Get(YapperText.Body)?.Push())
        {
            nameH = ImGui.GetTextLineHeight();
            var name = TruncateToWidth(dto.Author?.DisplayName ?? "?", textW - (dto.Author?.IsSupporter == true ? Px(16f) : 0f));
            dl.AddText(new Vector2(textX, origin.Y + Px(1f)), YapperTheme.U32(YapperTheme.AuthorInk), name);
            if (dto.Author?.IsSupporter == true)
            {
                IconDraw.AddCentered(dl, FontAwesomeIcon.Star, Px(10f),
                    new Vector2(textX + ImGui.CalcTextSize(name).X + Px(9f), origin.Y + Px(1f) + nameH * 0.5f),
                    ImGui.GetColorU32(UiColors.FavoriteStar));
            }
        }
        using (YapperFonts.Get(YapperText.Meta)?.Push())
        {
            var meta = $"@{dto.Author?.Handle} · {RelativeTime(dto.CreatedAtUtc)}"
                + (dto.EditedAtUtc is not null ? $" · {Loc.T("os.yapper_edited")}" : "");
            dl.AddText(new Vector2(textX, origin.Y + Px(1f) + nameH + Px(1f)), YapperTheme.U32(YapperTheme.MutedInk),
                TruncateToWidth(meta, textW));
        }

        ImGui.SetCursorScreenPos(new Vector2(origin.X + (innerR - innerL) - optionsW, origin.Y));
        if (YapperChrome.IconButton($"##yapMore{dto.Id:N}", FontAwesomeIcon.EllipsisH, optionsW, Px(14f), YapperTheme.MutedInk))
        {
            OpenOptions(dto);
        }
        ImGui.SetCursorScreenPos(origin + new Vector2(0f, avatarR * 2f));
        ImGui.Dummy(new Vector2(1f, 0f));
    }

    /// <summary>The yap options sheet: what the viewer may do to this yap, owner and peer actions alike.</summary>
    private void OpenOptions(YapDto dto)
    {
        sheet.Open(Loc.T("os.yapper_options_title"), width =>
        {
            var live = store.Get(dto.Id) ?? dto;
            var mine = live.Author?.ProfileId == myProfileId();
            if (YapperChrome.SheetRow("##yapOptOpen", FontAwesomeIcon.CommentDots, Loc.T("os.yapper_options_open"), width))
            {
                sheet.Close();
                openDetail(live);
            }
            if (YapperChrome.SheetRow("##yapOptSave", FontAwesomeIcon.Bookmark,
                    Loc.T(live.BookmarkedByMe ? "os.yapper_options_unsave" : "os.yapper_options_save"), width, chevron: false))
            {
                sheet.Close();
                ToggleBookmark(live);
            }
            if (!live.Deleted && live.Visibility == YapVisibility.Everyone
                && YapperChrome.SheetRow("##yapOptQuote", FontAwesomeIcon.QuoteRight, Loc.T("os.yapper_menu_quote"), width))
            {
                sheet.Close();
                onQuote(live);
            }
            if (!mine && live.Author is { } author
                && YapperChrome.SheetRow("##yapOptProfile", FontAwesomeIcon.User, Loc.T("os.yapper_options_profile"), width))
            {
                sheet.Close();
                openProfile(author.ProfileId);
            }
            if (mine)
            {
                if (live.Kind != YapKind.Reply)
                {
                    var pinned = pinnedYapId() == live.Id;
                    if (YapperChrome.SheetRow("##yapOptPin", pinned ? FontAwesomeIcon.ThumbtackSlash : FontAwesomeIcon.Thumbtack,
                            Loc.T(pinned ? "os.yapper_menu_unpin" : "os.yapper_menu_pin"), width, chevron: false))
                    {
                        sheet.Close();
                        setPinned(pinned ? null : live.Id);
                    }
                }
                if (YapperChrome.SheetRow("##yapOptEdit", FontAwesomeIcon.Edit, Loc.T("os.yapper_menu_edit"), width))
                {
                    sheet.Close();
                    onEdit(live);
                }
                if (YapperChrome.SheetRow("##yapOptDelete", FontAwesomeIcon.Trash, Loc.T("os.yapper_menu_delete"), width,
                        danger: true, chevron: false))
                {
                    sheet.Close();
                    var id = live.Id;
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await host.DeleteYapAsync(id).ConfigureAwait(false);
                            store.Remove(id);
                            onDeleted(live);
                        }
                        catch (Exception)
                        {
                        }
                    });
                }
            }
            else
            {
                if (live.Author is { } who)
                {
                    if (YapperChrome.SheetRow("##yapOptMute", FontAwesomeIcon.VolumeMute, Loc.T("os.yapper_menu_mute"), width,
                            chevron: false))
                    {
                        sheet.Close();
                        onModerate(who, false);
                    }
                    if (YapperChrome.SheetRow("##yapOptBlock", FontAwesomeIcon.Ban, Loc.T("os.yapper_menu_block"), width,
                            danger: true, chevron: false))
                    {
                        sheet.Close();
                        onModerate(who, true);
                    }
                }
                if (YapperChrome.SheetRow("##yapOptReport", FontAwesomeIcon.Flag, Loc.T("os.yapper_menu_report"), width,
                        danger: true, chevron: false))
                {
                    sheet.Close();
                    onReport(live);
                }
            }
        });
    }

    /// <summary>Twitter-style mosaic across the full content width: 1 image at its own aspect, 2 side by side,
    /// 3 as a tall left and two stacked right, 4+ as 2x2 with a "+N" overlay. A content-warned gallery blurs until
    /// any tile is clicked; an unblurred tile click opens the breakout viewer.</summary>
    private void DrawGallery(YapDto dto, float x, float availW, bool focal)
    {
        var n = dto.Media.Length;
        if (n == 0)
        {
            return;
        }
        var blur = ShouldBlur(dto);
        ImGui.Dummy(new Vector2(0f, Px(6f)));
        ImGui.SetCursorPosX(x);
        var origin = ImGui.GetCursorScreenPos();
        var gap = Px(3f);
        var half = (availW - gap) * 0.5f;
        const ImDrawFlags tl = ImDrawFlags.RoundCornersTopLeft;
        const ImDrawFlags tr = ImDrawFlags.RoundCornersTopRight;
        const ImDrawFlags bl = ImDrawFlags.RoundCornersBottomLeft;
        const ImDrawFlags br = ImDrawFlags.RoundCornersBottomRight;

        float totalH;
        if (n == 1)
        {
            var aspect = dto.Media[0].Width > 0 ? (float)dto.Media[0].Height / dto.Media[0].Width : 0.56f;
            var naturalH = availW * aspect;
            totalH = Math.Clamp(naturalH, Px(80f), Px(360f));
            // A single image is never crop-fitted: when the height cap clips its natural size,
            // contain-fit so the full picture stays visible (no cut-off heads).
            DrawTile(dto, 0, origin, new Vector2(availW, totalH), blur, 0, ImDrawFlags.RoundCornersAll,
                contain: naturalH > totalH + 0.5f);
        }
        else if (n == 2)
        {
            totalH = Px(focal ? 170f : 190f);
            DrawTile(dto, 0, origin, new Vector2(half, totalH), blur, 0, tl | bl);
            DrawTile(dto, 1, origin + new Vector2(half + gap, 0f), new Vector2(half, totalH), blur, 0, tr | br);
        }
        else if (n == 3)
        {
            totalH = Px(230f);
            var rowH = (totalH - gap) * 0.5f;
            DrawTile(dto, 0, origin, new Vector2(half, totalH), blur, 0, tl | bl);
            DrawTile(dto, 1, origin + new Vector2(half + gap, 0f), new Vector2(half, rowH), blur, 0, tr);
            DrawTile(dto, 2, origin + new Vector2(half + gap, rowH + gap), new Vector2(half, rowH), blur, 0, br);
        }
        else
        {
            var rowH = Px(118f);
            totalH = rowH * 2f + gap;
            DrawTile(dto, 0, origin, new Vector2(half, rowH), blur, 0, tl);
            DrawTile(dto, 1, origin + new Vector2(half + gap, 0f), new Vector2(half, rowH), blur, 0, tr);
            DrawTile(dto, 2, origin + new Vector2(0f, rowH + gap), new Vector2(half, rowH), blur, 0, bl);
            DrawTile(dto, 3, origin + new Vector2(half + gap, rowH + gap), new Vector2(half, rowH), blur, n - 4, br);
        }

        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2(availW, totalH));
    }

    /// <summary>A GIF yap shows its GIF where the gallery goes, sized like a single gallery image. A tap on the
    /// content-warning cover reveals it, the same way a gallery tile does; any other tap opens the yap.</summary>
    private void DrawGif(YapDto dto, GifRefDto gif, float x, float availW)
    {
        ImGui.Dummy(new Vector2(0f, Px(6f)));
        ImGui.SetCursorPosX(x);
        var tl = ImGui.GetCursorScreenPos();
        var size = GifBoxSize(gif, availW, Px(80f), Px(360f));
        DrawGifBox(dto, gif, tl, size, Px(MosaicRadius), "yapGif", revealable: true);
        ImGui.Dummy(size);
    }

    /// <summary>The GIF's box at its own aspect: the height is clamped to [minH, maxH] and the width follows,
    /// never wider than the column.</summary>
    private static Vector2 GifBoxSize(GifRefDto gif, float availW, float minH, float maxH)
    {
        var aspect = gif.Width > 0 && gif.Height > 0 ? (float)gif.Height / gif.Width : 0.56f;
        var h = Math.Clamp(availW * aspect, minH, maxH);
        return new Vector2(MathF.Min(availW, h / aspect), h);
    }

    /// <summary>Draws a yap's GIF filling tl..tl+size and leaves the cursor at tl. A blurred GIF is never
    /// fetched: it shows a dark cover instead. A tap on the consent card asks for consent, and when
    /// <paramref name="revealable"/> a tap on the cover lifts the warning. Both taps are real buttons,
    /// submitted before the card's own open target so they win the click.</summary>
    private void DrawGifBox(YapDto dto, GifRefDto gif, Vector2 tl, Vector2 size, float rounding, string idPrefix,
        bool revealable)
    {
        var blur = ShouldBlur(dto);
        var state = GifLoadState.Loading;
        if (blur)
        {
            DrawGifCover(tl, size, rounding, revealable);
        }
        else
        {
            state = gifs.DrawInline(gif.Url, tl, tl + size, rounding);
        }

        var needsConsent = state == GifLoadState.NeedsConsent;
        if (needsConsent || (blur && revealable))
        {
            ImGui.SetCursorScreenPos(tl);
            if (ImGui.InvisibleButton($"##{idPrefix}{dto.Id:N}", size))
            {
                if (needsConsent)
                {
                    gifs.RequestConsent();
                }
                else
                {
                    store.Reveal(dto.Id);
                }
            }
            HandOnHover();
        }
        ImGui.SetCursorScreenPos(tl);
    }

    private static void DrawGifCover(Vector2 tl, Vector2 size, float rounding, bool withLabel)
    {
        var dl = ImGui.GetWindowDrawList();
        var br = tl + size;
        dl.AddRectFilled(tl, br, ImGui.GetColorU32(new Vector4(0.06f, 0.06f, 0.08f, 0.92f)), rounding);
        dl.AddRect(tl, br, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.12f)), rounding);
        var center = tl + size * 0.5f;
        var muted = ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.6f));
        if (!withLabel)
        {
            IconDraw.AddCentered(dl, FontAwesomeIcon.EyeSlash, Px(16f), center, muted);
            return;
        }
        var label = TruncateToWidth(Loc.T("os.yapper_reveal"), size.X - Px(16f));
        var labelSize = ImGui.CalcTextSize(label);
        IconDraw.AddCentered(dl, FontAwesomeIcon.EyeSlash, Px(18f), center - new Vector2(0f, Px(12f)), muted);
        dl.AddText(new Vector2(center.X - labelSize.X * 0.5f, center.Y + Px(6f)), muted, label);
    }

    /// <summary>Draw-list-only media tile for the quote inset: no item is submitted, so the inset's
    /// whole-card open target underneath receives the clicks.</summary>
    private void DrawTileRaw(ImDrawListPtr dl, YapDto dto, int index, Vector2 tl, Vector2 size, bool blur, bool contain)
    {
        var wrap = mediaCache.Get(dto.Media[index].ImageId, $"quote {dto.Id:N} img#{index}")?.Tex?.GetWrapOrDefault();
        if (wrap is null)
        {
            dl.AddRectFilled(tl, tl + size, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.06f)), Px(8f));
            return;
        }
        var (uv0, uv1) = CoverFitUvs(wrap.Width, wrap.Height, size.X, size.Y);
        if (blur)
        {
            DrawBlurredCover(dl, wrap, tl, size, uv0, uv1, rounding: Px(8f));
        }
        else if (contain && wrap.Width > 0 && wrap.Height > 0)
        {
            dl.AddRectFilled(tl, tl + size, ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.35f)), Px(8f));
            var scale = MathF.Min(size.X / wrap.Width, size.Y / wrap.Height);
            var drawn = new Vector2(wrap.Width * scale, wrap.Height * scale);
            var inner = tl + (size - drawn) * 0.5f;
            dl.AddImageRounded(wrap.Handle, inner, inner + drawn, Vector2.Zero, Vector2.One, 0xFFFFFFFFu, Px(8f));
        }
        else
        {
            dl.AddImageRounded(wrap.Handle, tl, tl + size, uv0, uv1, 0xFFFFFFFFu, Px(8f));
        }
    }

    private void DrawTile(YapDto dto, int index, Vector2 tl, Vector2 size, bool blur, int overflow, ImDrawFlags corners,
        bool contain = false)
    {
        ImGui.SetCursorScreenPos(tl);
        if (ImGui.InvisibleButton($"##yapImg{dto.Id:N}_{index}", size))
        {
            if (blur)
            {
                store.Reveal(dto.Id);
            }
            else
            {
                openImage(dto, index);
            }
        }
        HandOnHover();

        var dl = ImGui.GetWindowDrawList();
        var r = Px(MosaicRadius);
        var wrap = mediaCache.Get(dto.Media[index].ImageId, $"yap {dto.Id:N} img#{index}")?.Tex?.GetWrapOrDefault();
        if (wrap is not null)
        {
            var (uv0, uv1) = CoverFitUvs(wrap.Width, wrap.Height, size.X, size.Y);
            if (blur)
            {
                DrawBlurredCover(dl, wrap, tl, size, uv0, uv1, rounding: r);
            }
            else if (contain && wrap.Width > 0 && wrap.Height > 0)
            {
                dl.AddRectFilled(tl, tl + size, ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.35f)), r, corners);
                var scale = MathF.Min(size.X / wrap.Width, size.Y / wrap.Height);
                var drawn = new Vector2(wrap.Width * scale, wrap.Height * scale);
                var inner = tl + (size - drawn) * 0.5f;
                dl.AddImageRounded(wrap.Handle, inner, inner + drawn, Vector2.Zero, Vector2.One, 0xFFFFFFFFu, r);
            }
            else
            {
                dl.AddImageRounded(wrap.Handle, tl, tl + size, uv0, uv1, 0xFFFFFFFFu, r, corners);
            }
        }
        else
        {
            dl.AddRectFilled(tl, tl + size, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.06f)), r, corners);
        }
        if (overflow > 0)
        {
            dl.AddRectFilled(tl, tl + size, ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.55f)), r, corners);
            var label = $"+{overflow}";
            using (YapperFonts.Get(YapperText.Title)?.Push())
            {
                var sz = ImGui.CalcTextSize(label);
                dl.AddText(tl + (size - sz) * 0.5f, 0xFFFFFFFFu, label);
            }
        }
    }

    private sealed record VenueEmbedVisual(AetherLove.Shared.Places.VenueCardDto? Card,
        Dalamud.Interface.Textures.ISharedImmediateTexture? Tex, bool LogoBackdrop);

    private sealed record LeveEmbedVisual(AetherLove.Shared.Levemetes.LevemeteCardDto? Card,
        Dalamud.Interface.Textures.ISharedImmediateTexture? Tex);

    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, VenueEmbedVisual> _venueEmbeds = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, LeveEmbedVisual> _leveEmbeds = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, byte> _embedFetches = new();

    private void StartVenueEmbedFetch(Guid venueId)
    {
        if (_venueEmbeds.ContainsKey(venueId) || !_embedFetches.TryAdd(venueId, 0))
        {
            return;
        }
        _ = Task.Run(async () =>
        {
            try
            {
                var dto = await host.GetVenueCardAsync(venueId).ConfigureAwait(false);
                Dalamud.Interface.Textures.ISharedImmediateTexture? tex = null;
                var logoBackdrop = false;
                var cacheDir = System.IO.Path.Combine(AetherLove.UiHost.PluginInterface.ConfigDirectory.FullName, "PlacesCache");
                if (dto.BannerWebp is { Length: > 0 })
                {
                    tex = AetherLove.Services.AvatarDiskCache.Store(cacheDir, $"yapvenue_{venueId:N}", dto.BannerWebp);
                }
                else if (dto.Summary.LogoWebp is { Length: > 0 })
                {
                    tex = AetherLove.Services.AvatarDiskCache.Store(cacheDir, $"yapvenuelogo_{venueId:N}", dto.Summary.LogoWebp);
                    logoBackdrop = true;
                }
                _venueEmbeds[venueId] = new VenueEmbedVisual(dto, tex, logoBackdrop);
            }
            catch (Exception)
            {
                _venueEmbeds[venueId] = new VenueEmbedVisual(null, null, false);
            }
            finally
            {
                _embedFetches.TryRemove(venueId, out _);
            }
        });
    }

    private void StartLeveEmbedFetch(Guid adId)
    {
        if (_leveEmbeds.ContainsKey(adId) || !_embedFetches.TryAdd(adId, 0))
        {
            return;
        }
        _ = Task.Run(async () =>
        {
            try
            {
                var dto = await host.GetLevemeteCardAsync(adId).ConfigureAwait(false);
                Dalamud.Interface.Textures.ISharedImmediateTexture? tex = null;
                if (dto?.CoverWebp is { Length: > 0 })
                {
                    var cacheDir = System.IO.Path.Combine(AetherLove.UiHost.PluginInterface.ConfigDirectory.FullName, "LevemetesCache");
                    tex = AetherLove.Services.AvatarDiskCache.Store(cacheDir, $"yapleve_{adId:N}", dto.CoverWebp);
                }
                _leveEmbeds[adId] = new LeveEmbedVisual(dto, tex);
            }
            catch (Exception)
            {
                _leveEmbeds[adId] = new LeveEmbedVisual(null, null);
            }
            finally
            {
                _embedFetches.TryRemove(adId, out _);
            }
        });
    }

    private void DrawEmbed(OsAppContext ctx, YapEmbedDto embed, float x, float availW)
    {
        if (embed.Unavailable)
        {
            DrawEmbedPill(ctx, embed, x, availW, Loc.T("os.yapper_embed_gone"));
            return;
        }
        if (embed.Kind == YapEmbedKind.Poll)
        {
            DrawPollEmbed(ctx, embed, x, availW);
            return;
        }
        if (embed.Kind == YapEmbedKind.Venue)
        {
            StartVenueEmbedFetch(embed.Id);
            if (!_venueEmbeds.TryGetValue(embed.Id, out var visual))
            {
                DrawEmbedPill(ctx, embed, x, availW, Loc.T("places.share_loading"));
                return;
            }
            if (visual.Card is not { } card)
            {
                DrawEmbedPill(ctx, embed, x, availW, Loc.T("places.share_unavailable"));
                return;
            }
            DrawVenueEmbedCard(ctx, embed, card, visual, x, availW);
            return;
        }
        StartLeveEmbedFetch(embed.Id);
        if (!_leveEmbeds.TryGetValue(embed.Id, out var leveVisual))
        {
            DrawEmbedPill(ctx, embed, x, availW, Loc.T("chat.leve_card_loading"));
            return;
        }
        if (leveVisual.Card is not { } leveCard)
        {
            DrawEmbedPill(ctx, embed, x, availW, Loc.T("chat.leve_card_unavailable"));
            return;
        }
        DrawLeveEmbedCard(ctx, embed, leveCard, leveVisual, x, availW);
    }

    /// <summary>One poll on screen: the resolved poll, the in-flight vote and the shared card's own state.
    /// Written by hub continuations, read and drained on the draw thread.</summary>
    private sealed class PollEmbedState
    {
        public readonly AetherLove.Widgets.PollCard Card = new();
        public volatile AetherLove.Shared.Polls.PollDto? Poll;
        public volatile bool Missing;
        public volatile bool Voting;
        public volatile bool VoteLanded;
        public volatile string? Error;
        public DateTime FetchedAtUtc;
    }

    private static readonly TimeSpan PollEmbedRefresh = TimeSpan.FromSeconds(60);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, PollEmbedState> _pollEmbeds = new();

    private void StartPollEmbedFetch(Guid pollId, PollEmbedState state)
    {
        if (!_embedFetches.TryAdd(pollId, 0))
        {
            return;
        }
        state.FetchedAtUtc = DateTime.UtcNow;
        _ = Task.Run(async () =>
        {
            try
            {
                var poll = await host.GetPollAsync(pollId).ConfigureAwait(false);
                state.Poll = poll;
                state.Missing = poll is null;
            }
            catch (Exception)
            {
                state.Missing = state.Poll is null;
            }
            finally
            {
                _embedFetches.TryRemove(pollId, out _);
            }
        });
    }

    private void StartPollVote(Guid pollId, PollEmbedState state, Guid[] picks)
    {
        if (state.Voting)
        {
            return;
        }
        state.Voting = true;
        state.Error = null;
        _ = Task.Run(async () =>
        {
            try
            {
                state.Poll = await host.VotePollAsync(pollId, picks).ConfigureAwait(false);
                state.VoteLanded = true;
            }
            catch (Exception ex)
            {
                state.Error = AetherLove.Services.HubErrorText.Localize(ex);
            }
            finally
            {
                state.Voting = false;
            }
        });
    }

    /// <summary>A poll in a yap: the player's own poll or a shared community poll, drawn with the same card as
    /// the Polls app. Refetched a minute after it was loaded so counts stay close to live.</summary>
    private void DrawPollEmbed(OsAppContext ctx, YapEmbedDto embed, float x, float availW)
    {
        var state = _pollEmbeds.GetOrAdd(embed.Id, _ => new PollEmbedState());
        if (state.Poll is null && !state.Missing)
        {
            StartPollEmbedFetch(embed.Id, state);
            DrawEmbedPill(ctx, embed, x, availW, Loc.T("os.yapper_poll_loading"));
            return;
        }
        if (state.Poll is not { } poll)
        {
            DrawEmbedPill(ctx, embed, x, availW, Loc.T("os.polls_unavailable"));
            return;
        }
        if (!state.Voting && DateTime.UtcNow - state.FetchedAtUtc > PollEmbedRefresh)
        {
            StartPollEmbedFetch(embed.Id, state);
        }
        if (state.VoteLanded)
        {
            state.VoteLanded = false;
            state.Card.VoteSent();
        }
        var result = state.Card.Draw(poll, x, availW, AetherLove.Widgets.PollCardMode.Embed, state.Voting, state.Error);
        if (result.VotePicks is { } picks)
        {
            StartPollVote(embed.Id, state, picks);
        }
        if (result.OpenInApp)
        {
            openEmbed(embed);
        }
    }

    private void DrawEmbedPill(OsAppContext ctx, YapEmbedDto embed, float x, float availW, string label)
    {
        ImGui.Dummy(new Vector2(0f, Px(6f)));
        ImGui.SetCursorPosX(x);
        var dl = ImGui.GetWindowDrawList();
        var tl = ImGui.GetCursorScreenPos();
        var h = Px(44f);
        dl.AddRectFilled(tl, tl + new Vector2(availW, h), ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.05f)), Px(8f));
        dl.AddRect(tl, tl + new Vector2(availW, h), ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.12f)), Px(8f));
        var icon = embed.Kind switch
        {
            YapEmbedKind.Venue => FontAwesomeIcon.MapMarkerAlt,
            YapEmbedKind.Poll => FontAwesomeIcon.Poll,
            _ => FontAwesomeIcon.Briefcase,
        };
        IconDraw.AddCentered(dl, icon, Px(15f), tl + new Vector2(Px(20f), h * 0.5f),
            ImGui.GetColorU32(embed.Unavailable ? new Vector4(1f, 1f, 1f, 0.35f) : YapperTheme.Accent));
        dl.AddText(tl + new Vector2(Px(38f), (h - ImGui.GetTextLineHeight()) * 0.5f),
            ImGui.GetColorU32(new Vector4(1f, 1f, 1f, embed.Unavailable ? 0.4f : 0.9f)),
            TruncateToWidth(label, availW - Px(48f)));
        ImGui.Dummy(new Vector2(availW, h));
    }

    private void DrawVenueEmbedCard(OsAppContext ctx, YapEmbedDto embed,
        AetherLove.Shared.Places.VenueCardDto card, VenueEmbedVisual visual, float x, float availW)
    {
        ImGui.Dummy(new Vector2(0f, Px(6f)));
        ImGui.SetCursorPosX(x);
        var dl = ImGui.GetWindowDrawList();
        var tl = ImGui.GetCursorScreenPos();
        var h = Px(150f);
        var br = tl + new Vector2(availW, h);
        if (ImGui.InvisibleButton($"##yapEmbedV{embed.Id:N}", new Vector2(availW, h)))
        {
            openEmbed(embed);
        }
        HandOnHover();
        var hovered = ImGui.IsItemHovered();

        var venue = card.Summary;
        var wrap = visual.Tex?.GetWrapOrDefault();
        if (wrap is not null)
        {
            var (uv0, uv1) = CoverFitUvs(wrap.Width, wrap.Height, availW, h);
            dl.AddImageRounded(wrap.Handle, tl, br, uv0, uv1, 0xFFFFFFFFu, Px(12f), ImDrawFlags.RoundCornersAll);
            if (visual.LogoBackdrop)
            {
                dl.AddRectFilled(tl, br, 0x59000000u, Px(12f));
            }
        }
        else
        {
            dl.AddRectFilled(tl, br, ImGui.GetColorU32(YapperTheme.Accent with { W = 0.14f }), Px(12f));
        }
        dl.AddRectFilledMultiColor(new Vector2(tl.X, br.Y - Px(84f)), br,
            0x00000000u, 0x00000000u, 0xD8000000u, 0xD8000000u);
        dl.AddRect(tl, br, ImGui.GetColorU32(YapperTheme.Accent with { W = hovered ? 0.90f : 0.55f }), Px(12f),
            ImDrawFlags.None, Px(1.5f));
        VenueFields.DrawStarSummary(dl, tl + new Vector2(Px(12f), Px(11f)),
            venue.AverageRating, venue.ReviewCount, Px(12f));

        var textX = tl.X + Px(14f);
        var textMaxW = availW - Px(28f);
        float nameH;
        using (UiFonts.H3?.Push())
        {
            nameH = ImGui.GetFontSize();
            dl.AddText(ImGui.GetFont(), nameH, new Vector2(textX, br.Y - Px(58f)),
                0xFFFFFFFFu, TruncateToWidth(venue.Name, textMaxW));
        }
        dl.AddText(new Vector2(textX, br.Y - Px(58f) + nameH + Px(3f)), ImGui.GetColorU32(UiColors.Body),
            TruncateToWidth(VenueFields.LocationLine(venue), textMaxW - Px(12f)));
        ImGui.SetCursorScreenPos(new Vector2(tl.X, br.Y));
    }

    private void DrawLeveEmbedCard(OsAppContext ctx, YapEmbedDto embed,
        AetherLove.Shared.Levemetes.LevemeteCardDto card, LeveEmbedVisual visual, float x, float availW)
    {
        ImGui.Dummy(new Vector2(0f, Px(6f)));
        ImGui.SetCursorPosX(x);
        var dl = ImGui.GetWindowDrawList();
        var tl = ImGui.GetCursorScreenPos();
        var h = Px(120f);
        var br = tl + new Vector2(availW, h);
        if (ImGui.InvisibleButton($"##yapEmbedL{embed.Id:N}", new Vector2(availW, h)))
        {
            openEmbed(embed);
        }
        HandOnHover();
        var hovered = ImGui.IsItemHovered();

        var wrap = visual.Tex?.GetWrapOrDefault();
        if (wrap is not null)
        {
            var (uv0, uv1) = CoverFitUvs(wrap.Width, wrap.Height, availW, h);
            dl.AddImageRounded(wrap.Handle, tl, br, uv0, uv1, 0xFFFFFFFFu, Px(12f), ImDrawFlags.RoundCornersAll);
        }
        else
        {
            dl.AddRectFilled(tl, br, ImGui.GetColorU32(YapperTheme.Accent with { W = 0.14f }), Px(12f));
        }
        dl.AddRectFilledMultiColor(new Vector2(tl.X, br.Y - Px(70f)), br,
            0x00000000u, 0x00000000u, 0xD8000000u, 0xD8000000u);
        dl.AddRect(tl, br, ImGui.GetColorU32(YapperTheme.Accent with { W = hovered ? 0.90f : 0.55f }), Px(12f),
            ImDrawFlags.None, Px(1.5f));

        var textX = tl.X + Px(14f);
        var textMaxW = availW - Px(28f);
        float nameH;
        using (UiFonts.H3?.Push())
        {
            nameH = ImGui.GetFontSize();
            dl.AddText(ImGui.GetFont(), nameH, new Vector2(textX, br.Y - Px(52f)),
                0xFFFFFFFFu, TruncateToWidth(card.Title, textMaxW));
        }
        var kindLabel = Loc.T(card.Kind == (short)AetherLove.Shared.Levemetes.LevemeteKind.Offering
            ? "chat.leve_kind_offering"
            : "chat.leve_kind_looking");
        var catLabel = Enum.IsDefined((AetherLove.Shared.Levemetes.LevemeteCategory)card.Category)
            ? Loc.T($"chat.leve_cat_{card.Category}")
            : Loc.T("chat.leve_cat_unknown");
        dl.AddText(new Vector2(textX, br.Y - Px(52f) + nameH + Px(3f)), ImGui.GetColorU32(UiColors.Body),
            TruncateToWidth($"{kindLabel} · {catLabel}", textMaxW - Px(12f)));
        ImGui.SetCursorScreenPos(new Vector2(tl.X, br.Y));
    }

    private void DrawNested(OsAppContext ctx, YapDto nested, float x, float availW)
    {
        ImGui.Dummy(new Vector2(0f, Px(6f)));
        ImGui.SetCursorPosX(x);
        var dl = ImGui.GetWindowDrawList();
        var tl = ImGui.GetCursorScreenPos();
        var startY = ImGui.GetCursorPosY();
        var lineH = ImGui.GetTextLineHeight();

        ImGui.SetCursorPos(new Vector2(x + Px(10f), startY + Px(8f)));
        if (nested.Deleted)
        {
            ImGui.PushTextWrapPos(x + availW - Px(10f));
            ImGui.TextColored(new Vector4(1f, 1f, 1f, 0.4f), Loc.T(TombstoneKey(nested)));
            ImGui.PopTextWrapPos();
        }
        else
        {
            // The author and media lines go on the draw list, not as items, so the inset's open target
            // underneath receives their clicks; only the text child needs its own handler.
            dl.AddText(ImGui.GetCursorScreenPos(), ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.7f)),
                TruncateToWidth($"{nested.Author?.DisplayName}  @{nested.Author?.Handle}", availW - Px(20f)));
            ImGui.Dummy(new Vector2(0f, lineH + ImGui.GetStyle().ItemSpacing.Y));
            if (!string.IsNullOrEmpty(nested.Text))
            {
                ImGui.SetCursorPosX(x + Px(10f));
                Parse(nested.Id, nested.Text).DrawWrapped($"##yapNested{nested.Id:N}", availW - Px(20f),
                    () => openDetail(nested));
            }
            if (nested.Media.Length > 0)
            {
                ImGui.SetCursorPosX(x + Px(10f));
                ImGui.Dummy(new Vector2(0f, Px(2f)));
                ImGui.SetCursorPosX(x + Px(10f));
                var innerW = availW - Px(20f);
                var mediaTl = ImGui.GetCursorScreenPos();
                var blur = ShouldBlur(nested);
                float mediaH;
                if (nested.Media.Length == 1)
                {
                    var meta = nested.Media[0];
                    var aspect = meta.Width > 0 ? (float)meta.Height / meta.Width : 0.56f;
                    var naturalH = innerW * aspect;
                    mediaH = Math.Clamp(naturalH, Px(60f), Px(220f));
                    DrawTileRaw(dl, nested, 0, mediaTl, new Vector2(innerW, mediaH), blur, naturalH > mediaH + 0.5f);
                }
                else
                {
                    mediaH = Px(84f);
                    var gap = Px(3f);
                    var tileW = (innerW - gap * (nested.Media.Length - 1)) / nested.Media.Length;
                    for (var i = 0; i < nested.Media.Length; i++)
                    {
                        DrawTileRaw(dl, nested, i, mediaTl + new Vector2((tileW + gap) * i, 0f),
                            new Vector2(tileW, mediaH), blur, contain: false);
                    }
                }
                ImGui.Dummy(new Vector2(0f, mediaH + ImGui.GetStyle().ItemSpacing.Y));
            }
            if (nested.Gif is { } gif)
            {
                ImGui.SetCursorPosX(x + Px(10f));
                ImGui.Dummy(new Vector2(0f, Px(2f)));
                ImGui.SetCursorPosX(x + Px(10f));
                var size = GifBoxSize(gif, availW - Px(20f), Px(60f), Px(220f));
                DrawGifBox(nested, gif, ImGui.GetCursorScreenPos(), size, Px(8f), "yapNestedGif", revealable: false);
                ImGui.Dummy(new Vector2(0f, size.Y + ImGui.GetStyle().ItemSpacing.Y));
            }
        }
        var endY = ImGui.GetCursorPosY() + Px(8f);
        dl.AddRect(tl, new Vector2(tl.X + availW, tl.Y + (endY - startY)),
            ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.14f)), Px(10f));

        // The quote is its own destination: tapping anywhere on the inset opens the quoted yap.
        if (!nested.Deleted)
        {
            var saved = ImGui.GetCursorPos();
            ImGui.SetCursorScreenPos(tl);
            if (ImGui.InvisibleButton($"##yapNestedOpen{nested.Id:N}", new Vector2(availW, endY - startY)))
            {
                openDetail(nested);
            }
            HandOnHover();
            ImGui.SetCursorPos(saved);
        }
        ImGui.SetCursorPosY(endY);
    }


    /// <summary>The open yap's statistics strip: full date and time at the left, views at the right, and the
    /// count per reaction kind under it when there are any.</summary>
    private void DrawFocalStats(YapDto dto, float x, float availW)
    {
        ImGui.Dummy(new Vector2(0f, Px(10f)));
        var dl = ImGui.GetWindowDrawList();
        ImGui.SetCursorPosX(x);
        var tl = ImGui.GetCursorScreenPos();
        using (YapperFonts.Get(YapperText.Meta)?.Push())
        {
            var local = dto.CreatedAtUtc.ToLocalTime();
            var when = $"{local.ToString("d MMM yyyy", AetherLove.Services.Localization.LanguageProvider.CurrentCulture)} · {local.ToString("t", AetherLove.Services.Localization.LanguageProvider.CurrentCulture)}";
            dl.AddText(tl, YapperTheme.U32(YapperTheme.MutedInk), when);
            var views = string.Format(Loc.T("os.yapper_views"), Compact(dto.ViewCount));
            dl.AddText(new Vector2(tl.X + availW - ImGui.CalcTextSize(views).X, tl.Y), YapperTheme.U32(YapperTheme.MutedInk), views);
            ImGui.Dummy(new Vector2(availW, ImGui.GetTextLineHeight()));
        }
        if (dto.Reactions is { Length: > 0 } reactions)
        {
            ImGui.Dummy(new Vector2(0f, Px(6f)));
            ImGui.SetCursorPosX(x);
            var chipTl = ImGui.GetCursorScreenPos();
            var chipH = Px(26f);
            var cx = chipTl.X;
            using (YapperFonts.Get(YapperText.Meta)?.Push())
            {
                foreach (var r in reactions)
                {
                    var count = Compact(r.Count);
                    var cw = Px(38f) + ImGui.CalcTextSize(count).X;
                    if (cx + cw > chipTl.X + availW)
                    {
                        break;
                    }
                    var mine = dto.MyReaction == r.Kind;
                    dl.AddRectFilled(new Vector2(cx, chipTl.Y), new Vector2(cx + cw, chipTl.Y + chipH),
                        YapperTheme.U32(mine ? YapperTheme.Wash : YapperTheme.CardFill), chipH * 0.5f);
                    dl.AddRect(new Vector2(cx, chipTl.Y), new Vector2(cx + cw, chipTl.Y + chipH),
                        YapperTheme.U32(mine ? YapperTheme.Accent : YapperTheme.CardLine), chipH * 0.5f);
                    YapReactions.Draw(dl, r.Kind, new Vector2(cx + Px(16f), chipTl.Y + chipH * 0.5f), Px(16f));
                    dl.AddText(new Vector2(cx + Px(29f), chipTl.Y + (chipH - ImGui.GetTextLineHeight()) * 0.5f),
                        YapperTheme.U32(YapperTheme.Ink), count);
                    cx += cw + Px(6f);
                }
            }
            ImGui.Dummy(new Vector2(availW, chipH));
        }
        ImGui.Dummy(new Vector2(0f, Px(4f)));
        var lineY = ImGui.GetCursorScreenPos().Y;
        dl.AddLine(new Vector2(tl.X, lineY), new Vector2(tl.X + availW, lineY), YapperTheme.U32(YapperTheme.Separator));
        ImGui.Dummy(new Vector2(0f, Px(2f)));
    }

    /// <summary>The action row: reply, repost, like and react spread across the width, bookmark at the right edge.
    /// Icons and counts stay quiet until selected or hovered.</summary>
    private void DrawActions(YapDto dto, float x, float availW)
    {
        var rowH = Px(42f);
        var bookmarkW = Px(34f);
        var slotW = (availW - bookmarkW) / 4f;
        var rowY = ImGui.GetCursorPosY();
        var mine = dto.Author?.ProfileId == myProfileId();

        DrawAction(0, x, slotW, FontAwesomeIcon.Comment, dto.ReplyCount, YapperTheme.MutedInk, () => onReply(dto));
        // FollowersOnly yaps are not repostable, so the button goes inert instead of erroring.
        var canRepost = dto.Visibility == YapVisibility.Everyone;
        DrawAction(1, x + slotW, slotW, FontAwesomeIcon.Retweet, dto.RepostCount,
            dto.RepostedByMe ? YapperTheme.Repost : YapperTheme.MutedInk,
            canRepost ? () => ImGui.OpenPopup($"##yapRepostMenu{dto.Id:N}") : null);
        // Liking or reacting to your own yap is rejected server-side, so the counts still show but taps do nothing.
        DrawAction(2, x + slotW * 2f, slotW, FontAwesomeIcon.Heart, dto.LikeCount,
            dto.LikedByMe ? YapperTheme.Heart : YapperTheme.MutedInk, mine ? null : () => ToggleLike(dto));
        DrawReactSlot(dto, x + slotW * 3f, rowY, slotW, rowH, mine);
        DrawAction(4, x + availW - bookmarkW, bookmarkW, FontAwesomeIcon.Bookmark, 0,
            dto.BookmarkedByMe ? YapperTheme.Accent : YapperTheme.MutedInk, () => ToggleBookmark(dto));

        void DrawAction(int slot, float left, float width, FontAwesomeIcon icon, int count, Vector4 color, Action? onClick)
        {
            var dl = ImGui.GetWindowDrawList();
            ImGui.SetCursorPos(new Vector2(left, rowY));
            var tl = ImGui.GetCursorScreenPos();
            var hitW = MathF.Min(width, Px(64f));
            if (ImGui.InvisibleButton($"##yapAct{slot}{dto.Id:N}", new Vector2(hitW, rowH)) && onClick is not null)
            {
                onClick();
            }
            var ink = color;
            if (onClick is not null)
            {
                HandOnHover();
                if (ImGui.IsItemHovered() && ink == YapperTheme.MutedInk)
                {
                    ink = YapperTheme.Ink;
                }
            }
            IconDraw.AddCentered(dl, icon, Px(17f), tl + new Vector2(Px(10f), rowH * 0.5f), YapperTheme.U32(ink));
            if (count > 0)
            {
                using (YapperFonts.Get(YapperText.Meta)?.Push())
                {
                    dl.AddText(tl + new Vector2(Px(24f), (rowH - ImGui.GetTextLineHeight()) * 0.5f), YapperTheme.U32(ink),
                        Compact(count));
                }
            }
        }

        if (ImGui.BeginPopup($"##yapRepostMenu{dto.Id:N}"))
        {
            if (DrawIconMenuItem(FontAwesomeIcon.Retweet,
                Loc.T(dto.RepostedByMe ? "os.yapper_menu_unrepost" : "os.yapper_menu_repost")))
            {
                ImGui.CloseCurrentPopup();
                ToggleRepost(dto);
            }
            if (DrawIconMenuItem(FontAwesomeIcon.QuoteRight, Loc.T("os.yapper_menu_quote")))
            {
                ImGui.CloseCurrentPopup();
                onQuote(dto);
            }
            ImGui.EndPopup();
        }
        ImGui.SetCursorPos(new Vector2(x, rowY + rowH));
        ImGui.Dummy(new Vector2(availW, 0f));
    }

    /// <summary>The reaction slot: the viewer's own reaction or a smile when they have none, then the top kinds
    /// given and the total. A tap opens the strip of five.</summary>
    private void DrawReactSlot(YapDto dto, float left, float rowY, float width, float rowH, bool mine)
    {
        var dl = ImGui.GetWindowDrawList();
        ImGui.SetCursorPos(new Vector2(left, rowY));
        var tl = ImGui.GetCursorScreenPos();
        var popupId = $"##yapReactPick{dto.Id:N}";
        if (ImGui.InvisibleButton($"##yapReact{dto.Id:N}", new Vector2(MathF.Min(width, Px(72f)), rowH)) && !mine)
        {
            ImGui.OpenPopup(popupId);
        }
        var hovered = false;
        if (!mine)
        {
            HandOnHover();
            hovered = ImGui.IsItemHovered();
            if (hovered)
            {
                ImGui.SetTooltip(Loc.T("os.yapper_react_tip"));
            }
        }
        var cy = tl.Y + rowH * 0.5f;
        var total = 0;
        if (dto.Reactions is { } reactions)
        {
            foreach (var r in reactions)
            {
                total += r.Count;
            }
        }
        var penX = tl.X + Px(10f);
        if (dto.MyReaction != YapReactionKind.None)
        {
            YapReactions.Draw(dl, dto.MyReaction, new Vector2(penX, cy), Px(18f));
        }
        else if (total > 0 && dto.Reactions is { } shown)
        {
            var drawn = 0;
            for (var i = Math.Min(shown.Length, 3) - 1; i >= 0; i--)
            {
                YapReactions.Draw(dl, shown[i].Kind, new Vector2(penX + Px(8f) * i, cy), Px(16f));
                drawn++;
            }
            penX += Px(8f) * (drawn - 1);
        }
        else
        {
            IconDraw.AddCentered(dl, FontAwesomeIcon.Smile, Px(17f), new Vector2(penX, cy),
                YapperTheme.U32(hovered ? YapperTheme.Ink : YapperTheme.MutedInk));
        }
        if (total > 0)
        {
            using (YapperFonts.Get(YapperText.Meta)?.Push())
            {
                dl.AddText(new Vector2(penX + Px(14f), cy - ImGui.GetTextLineHeight() * 0.5f),
                    YapperTheme.U32(dto.MyReaction != YapReactionKind.None ? YapperTheme.Ink : YapperTheme.MutedInk),
                    Compact(total));
            }
        }

        var strip = new Vector2(Px(10f) + YapReactions.Kinds.Length * Px(40f), Px(48f));
        ImGui.SetNextWindowPos(new Vector2(MathF.Max(ImGui.GetWindowPos().X + Px(8f), tl.X - strip.X * 0.5f), tl.Y - strip.Y - Px(4f)));
        ImGui.PushStyleColor(ImGuiCol.PopupBg, YapperTheme.Sheet);
        ImGui.PushStyleColor(ImGuiCol.Border, YapperTheme.CardLine);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, Px(24f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Px(5f, 4f));
        if (ImGui.BeginPopup(popupId))
        {
            var pdl = ImGui.GetWindowDrawList();
            foreach (var kind in YapReactions.Kinds)
            {
                var btl = ImGui.GetCursorScreenPos();
                if (ImGui.InvisibleButton($"##yapReactKind{(int)kind}", Px(40f, 40f)))
                {
                    ImGui.CloseCurrentPopup();
                    SetReaction(dto, dto.MyReaction == kind ? YapReactionKind.None : kind);
                }
                HandOnHover();
                var center = btl + Px(20f, 20f);
                var chosen = dto.MyReaction == kind;
                if (chosen || ImGui.IsItemHovered())
                {
                    pdl.AddCircleFilled(center, Px(19f), YapperTheme.U32(chosen ? YapperTheme.Wash : YapperTheme.Hover));
                }
                if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip(Loc.T(YapReactions.NameKey(kind)));
                }
                YapReactions.Draw(pdl, kind, center, Px(ImGui.IsItemHovered() ? 28f : 24f));
                ImGui.SameLine(0f, 0f);
            }
            ImGui.NewLine();
            ImGui.EndPopup();
        }
        ImGui.PopStyleVar(2);
        ImGui.PopStyleColor(2);
    }

    /// <summary>A reply under the open yap: a smaller avatar with the thread line through its gutter, name and time,
    /// "to @handle" for a reply to a reply, the body and media, then Reply, like and the fold control.</summary>
    private void DrawReplyRow(OsAppContext ctx, YapDto dto, YapReplyRow row)
    {
        var live = store.Get(dto.Id) ?? store.Upsert(dto);
        var winW = ImGui.GetWindowSize().X;
        var dl = ImGui.GetWindowDrawList();
        var pad = Px(FlatPadX);
        var avatarR = Px(17f);
        var left = pad + row.IndentPx;
        var bodyX = left + avatarR * 2f + Px(10f);
        var bodyW = winW - bodyX - pad;
        var startY = ImGui.GetCursorPosY();
        var start = ImGui.GetCursorScreenPos();
        var gutterX = ImGui.GetWindowPos().X + left + avatarR;
        var avatarTop = start.Y + Px(10f);

        if (live.Deleted || (live.Handicapped && !store.IsRevealed(live.Id)))
        {
            if (live.Deleted)
            {
                DrawTombstone(bodyX, bodyW, live);
            }
            else
            {
                DrawHandicapped(live, bodyX);
            }
            DrawConnectors(dl, row, gutterX, start.Y, avatarTop, avatarTop + avatarR * 2f, start.Y + (ImGui.GetCursorPosY() - startY));
            return;
        }

        var avatarTl = new Vector2(ImGui.GetWindowPos().X + left, avatarTop);
        if (live.Author is { } who)
        {
            ImGui.SetCursorScreenPos(avatarTl);
            if (ImGui.InvisibleButton($"##yapReplyAvatar{live.Id:N}", new Vector2(avatarR * 2f, avatarR * 2f)))
            {
                openProfile(who.ProfileId);
            }
            HandOnHover();
        }
        YapperChrome.Avatar(dl, mediaCache, live.Author?.ProfileId ?? Guid.Empty, live.Author?.Avatar,
            live.Author?.DisplayName, live.Author?.FrameRef, avatarTl + new Vector2(avatarR, avatarR), avatarR);

        var headTl = new Vector2(ImGui.GetWindowPos().X + bodyX, avatarTop);
        var optionsW = Px(26f);
        float nameH;
        using (YapperFonts.Get(YapperText.Meta)?.Push())
        {
            var time = RelativeTime(live.CreatedAtUtc);
            var tw = ImGui.CalcTextSize(time).X;
            dl.AddText(new Vector2(headTl.X + bodyW - optionsW - tw - Px(4f), headTl.Y + Px(3f)), YapperTheme.U32(YapperTheme.MutedInk), time);
            using (YapperFonts.Get(YapperText.Body)?.Push())
            {
                nameH = ImGui.GetTextLineHeight();
                dl.AddText(headTl, YapperTheme.U32(YapperTheme.AuthorInk),
                    TruncateToWidth(live.Author?.DisplayName ?? "?", bodyW - optionsW - tw - Px(12f)));
            }
        }
        ImGui.SetCursorScreenPos(new Vector2(headTl.X + bodyW - optionsW, headTl.Y - Px(3f)));
        if (YapperChrome.IconButton($"##yapReplyMore{live.Id:N}", FontAwesomeIcon.EllipsisH, optionsW, Px(12f), YapperTheme.MutedInk))
        {
            OpenOptions(live);
        }
        var y = headTl.Y + nameH + Px(2f);
        if (row.ToHandle is { } to)
        {
            using (YapperFonts.Get(YapperText.Meta)?.Push())
            {
                dl.AddText(new Vector2(headTl.X, y), YapperTheme.U32(YapperTheme.Accent),
                    TruncateToWidth(string.Format(Loc.T("os.yapper_reply_to"), to), bodyW));
                y += ImGui.GetTextLineHeight() + Px(2f);
            }
        }
        var ruleY = MathF.Round(y + Px(6f));
        dl.AddLine(new Vector2(headTl.X, ruleY), new Vector2(headTl.X + bodyW, ruleY), YapperTheme.U32(YapperTheme.Separator));
        ImGui.SetCursorScreenPos(new Vector2(headTl.X, y + Px(12f)));
        if (!string.IsNullOrEmpty(live.Text))
        {
            Parse(live.Id, translate.Display(live.Id, live.Text)).DrawWrapped($"##yapReplyBody{live.Id:N}", bodyW,
                () => openDetail(live));
            if (ImGui.BeginPopupContextItem($"##yapReplyTr{live.Id:N}", ImGuiPopupFlags.MouseButtonRight))
            {
                translate.DrawMenuItems(live.Id, live.Text);
                ImGui.EndPopup();
            }
        }
        DrawGallery(live, bodyX, bodyW, focal: false);
        if (live.Gif is { } gif)
        {
            DrawGif(live, gif, bodyX, bodyW);
        }
        if (live.Embed is { } embed)
        {
            DrawEmbed(ctx, embed, bodyX, bodyW);
        }
        if (live.RepostOf is not null)
        {
            DrawNested(ctx, live.RepostOf, bodyX, bodyW);
        }

        ImGui.Dummy(new Vector2(0f, Px(2f)));
        ImGui.SetCursorPosX(bodyX);
        var controlsY = ImGui.GetCursorPosY();
        if (YapperChrome.TextButton($"##yapReplyTo{live.Id:N}", Loc.T("os.yapper_reply_action"), YapperText.Meta))
        {
            row.OnReply();
        }
        var mine = live.Author?.ProfileId == myProfileId();
        ImGui.SameLine(0f, Px(18f));
        var likeTl = ImGui.GetCursorScreenPos();
        using (YapperFonts.Get(YapperText.Meta)?.Push())
        {
            var likeText = live.LikeCount > 0 ? Compact(live.LikeCount) : string.Empty;
            var likeW = Px(20f) + ImGui.CalcTextSize(likeText).X;
            if (ImGui.InvisibleButton($"##yapReplyLike{live.Id:N}", new Vector2(likeW, ImGui.GetTextLineHeight() + Px(4f))) && !mine)
            {
                ToggleLike(live);
            }
            if (!mine)
            {
                HandOnHover();
            }
            var ink = live.LikedByMe ? YapperTheme.Heart : YapperTheme.MutedInk;
            IconDraw.AddCentered(dl, FontAwesomeIcon.Heart, Px(12f), likeTl + new Vector2(Px(6f), ImGui.GetTextLineHeight() * 0.5f + Px(2f)),
                YapperTheme.U32(ink));
            if (likeText.Length > 0)
            {
                dl.AddText(likeTl + new Vector2(Px(16f), Px(2f)), YapperTheme.U32(ink), likeText);
            }
        }
        if (row.FoldLabel is { } fold && row.OnFold is { } onFold)
        {
            ImGui.SameLine(0f, Px(18f));
            if (YapperChrome.TextButton($"##yapReplyFold{live.Id:N}", fold, YapperText.Meta))
            {
                onFold();
            }
        }
        ImGui.SetCursorPosY(MathF.Max(ImGui.GetCursorPosY(), controlsY + Px(22f)) + Px(8f));
        var endY = ImGui.GetCursorPosY();
        DrawConnectors(dl, row, gutterX, start.Y, avatarTop, avatarTop + avatarR * 2f, start.Y + (endY - startY));
    }

    /// <summary>The thread line in a reply's avatar gutter: into the avatar from the reply above, and on from it to
    /// the reply below.</summary>
    private static void DrawConnectors(ImDrawListPtr dl, YapReplyRow row, float gutterX, float rowTop, float avatarTop,
        float avatarBottom, float rowBottom)
    {
        var col = YapperTheme.U32(YapperTheme.Separator with { W = 0.16f });
        var thick = Px(2f);
        if (row.ConnectAbove)
        {
            dl.AddLine(new Vector2(gutterX, rowTop), new Vector2(gutterX, avatarTop - Px(3f)), col, thick);
        }
        if (row.ConnectBelow)
        {
            dl.AddLine(new Vector2(gutterX, avatarBottom + Px(3f)), new Vector2(gutterX, rowBottom), col, thick);
        }
    }

    private void ToggleLike(YapDto dto)
    {
        var target = !dto.LikedByMe;
        store.Update(dto.Id, d => d with { LikedByMe = target, LikeCount = Math.Max(0, d.LikeCount + (target ? 1 : -1)) });
        _ = Task.Run(() => host.SetYapLikeAsync(dto.Id, target, default));
    }

    /// <summary>Sets the viewer's reaction at once and asks the server; a failed call puts the old one back.</summary>
    private void SetReaction(YapDto dto, YapReactionKind kind)
    {
        var before = store.Get(dto.Id) ?? dto;
        var previous = before.MyReaction;
        if (previous == kind)
        {
            return;
        }
        store.Update(dto.Id, d => YapReactions.WithMine(d, kind));
        _ = Task.Run(async () =>
        {
            try
            {
                await host.SetYapReactionAsync(dto.Id, kind).ConfigureAwait(false);
            }
            catch (Exception)
            {
                store.Update(dto.Id, d => YapReactions.WithMine(d, previous));
            }
        });
    }

    private void ToggleBookmark(YapDto dto)
    {
        var target = !dto.BookmarkedByMe;
        store.Update(dto.Id, d => d with { BookmarkedByMe = target, BookmarkCount = Math.Max(0, d.BookmarkCount + (target ? 1 : -1)) });
        _ = Task.Run(() => host.SetYapBookmarkAsync(dto.Id, target, default));
    }

    private void ToggleRepost(YapDto dto)
    {
        if (dto.RepostedByMe)
        {
            store.Update(dto.Id, d => d with { RepostedByMe = false, RepostCount = Math.Max(0, d.RepostCount - 1) });
            _ = Task.Run(async () =>
            {
                try
                {
                    await host.UndoYapRepostAsync(dto.Id).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    store.Update(dto.Id, d => d with { RepostedByMe = true, RepostCount = d.RepostCount + 1 });
                }
            });
            return;
        }
        store.Update(dto.Id, d => d with { RepostedByMe = true, RepostCount = d.RepostCount + 1 });
        _ = Task.Run(async () =>
        {
            try
            {
                var created = await host.CreateYapAsync(new YapCreateDto(
                    YapKind.Repost, null, null, dto.Id, YapVisibility.Everyone, false, null)).ConfigureAwait(false);
                store.Upsert(created);
            }
            catch (Exception)
            {
                store.Update(dto.Id, d => d with { RepostedByMe = false, RepostCount = Math.Max(0, d.RepostCount - 1) });
            }
        });
    }

    /// <summary>Own posts never blur under the viewer preference; a content warning blurs for everyone
    /// (the author asked for it).</summary>
    private bool ShouldBlur(YapDto dto) =>
        (dto.HasContentWarning
            || (dto.IsNsfw && store.ViewerBlursNsfw && dto.Author?.ProfileId != myProfileId()))
        && !store.IsRevealed(dto.Id);

    private static string TombstoneKey(YapDto dto) => dto switch
    {
        { BlockedAuthor: true } => "os.yapper_tombstone_blocked",
        { RemovedByModeration: true } => "os.yapper_tombstone_removed",
        _ => "os.yapper_tombstone",
    };

    private static void DrawTombstone(float x, float width, YapDto dto)
    {
        ImGui.Dummy(new Vector2(0f, Px(12f)));
        ImGui.SetCursorPosX(x);
        ImGui.PushTextWrapPos(x + width);
        ImGui.TextColored(YapperTheme.MutedInk, Loc.T(TombstoneKey(dto)));
        ImGui.PopTextWrapPos();
        ImGui.Dummy(new Vector2(0f, Px(12f)));
    }

    private void DrawHandicapped(YapDto dto, float x)
    {
        ImGui.Dummy(new Vector2(0f, Px(12f)));
        ImGui.SetCursorPosX(x);
        ImGui.TextColored(YapperTheme.MutedInk, Loc.T("os.yapper_nsfw_hidden"));
        ImGui.Dummy(new Vector2(0f, Px(4f)));
        ImGui.SetCursorPosX(x);
        if (YapperChrome.TextButton($"##hd{dto.Id:N}", Loc.T("os.yapper_reveal")))
        {
            store.Reveal(dto.Id);
        }
        ImGui.Dummy(new Vector2(0f, Px(12f)));
    }

    internal static string RelativeTime(DateTimeOffset utc)
    {
        var span = DateTimeOffset.UtcNow - utc;
        if (span.TotalMinutes < 1)
        {
            return Loc.T("os.yapper_now");
        }
        if (span.TotalHours < 1)
        {
            return $"{(int)span.TotalMinutes}m";
        }
        if (span.TotalDays < 1)
        {
            return $"{(int)span.TotalHours}h";
        }
        if (span.TotalDays < 7)
        {
            return $"{(int)span.TotalDays}d";
        }
        return utc.ToLocalTime().ToString("d MMM", AetherLove.Services.Localization.LanguageProvider.CurrentCulture);
    }

    internal static string Compact(int count) => count switch
    {
        >= 1_000_000 => $"{count / 1_000_000f:0.#}M",
        >= 1_000 => $"{count / 1_000f:0.#}K",
        _ => count.ToString(),
    };
}
