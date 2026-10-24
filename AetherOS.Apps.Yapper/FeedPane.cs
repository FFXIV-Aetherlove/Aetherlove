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

namespace AetherOS.Apps.Yapper;

/// <summary>One scrolling feed: an id list resolved through the store, keyset load-more near the
/// bottom, and per-card seen reporting. Every feed surface (home, profile tabs, bookmarks, tags,
/// threads) is an instance of this.</summary>
internal sealed class FeedPane(
    YapperStore store,
    Func<DateTimeOffset?, Task<YapPageDto>> loader,
    Action<Guid> markSeen)
{
    /// <summary>Past this many cards the oldest are dropped from the top as the feed pages, so a long
    /// scroll cannot grow the id list or the store without bound.</summary>
    private const int MaxIds = 300;

    /// <summary>Cards this far outside the scroll window are still drawn, so a wheel flick lands on
    /// painted rows rather than a blank band that fills in a frame late.</summary>
    private const float OverscanDesignPx = 400f;

    private readonly List<Guid> _ids = [];
    private float _trimSlack;
    private DateTimeOffset? _cursor;
    private bool _endReached;
    private volatile bool _loading;
    private volatile bool _loadedOnce;
    private volatile string? _error;

    public bool LoadedOnce => _loadedOnce;

    /// <summary>A yap drawn elsewhere on the surface (the pinned post); skipped in the list so it never
    /// shows twice.</summary>
    public Guid? ExcludeId { get; set; }

    public void Refresh()
    {
        if (_loading)
        {
            return;
        }
        _loading = true;
        _error = null;
        _ = Task.Run(async () =>
        {
            try
            {
                var page = await loader(null).ConfigureAwait(false);
                var ids = new List<Guid>(page.Yaps.Length);
                foreach (var yap in page.Yaps)
                {
                    store.Upsert(yap);
                    ids.Add(yap.Id);
                }
                _ids.Clear();
                _ids.AddRange(ids);
                _cursor = page.NextCursor;
                _endReached = page.NextCursor is null;
                _loadedOnce = true;
            }
            catch (Exception ex)
            {
                _error = AetherLove.Services.HubErrorText.Localize(ex);
            }
            finally
            {
                _loading = false;
            }
        });
    }

    private void LoadMore()
    {
        if (_loading || _endReached || _cursor is null)
        {
            return;
        }
        _loading = true;
        var cursor = _cursor;
        _ = Task.Run(async () =>
        {
            try
            {
                var page = await loader(cursor).ConfigureAwait(false);
                foreach (var yap in page.Yaps)
                {
                    store.Upsert(yap);
                    if (!_ids.Contains(yap.Id))
                    {
                        _ids.Add(yap.Id);
                    }
                }
                _cursor = page.NextCursor;
                _endReached = page.NextCursor is null;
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

    /// <summary>Prepends a freshly posted yap so it shows without a refetch.</summary>
    public void Prepend(Guid id)
    {
        if (!_ids.Contains(id))
        {
            _ids.Insert(0, id);
        }
    }

    public void RemoveId(Guid id) => _ids.Remove(id);

    /// <summary>Draws the cards into the CURRENT child window; the caller owns scrolling.</summary>
    public void DrawCards(OsAppContext ctx, YapCard card, string emptyKey)
    {
        if (!_loadedOnce)
        {
            Refresh();
        }
        if (_error is { } error && _ids.Count == 0)
        {
            CenteredText(error);
            return;
        }
        if (_ids.Count == 0)
        {
            if (_loading)
            {
                CenteredText(Loc.T("os.yapper_loading"));
            }
            else
            {
                CenteredText(Loc.T(emptyKey));
            }
            return;
        }

        TrimAbove();
        var spacingY = ImGui.GetStyle().ItemSpacing.Y;
        if (_trimSlack > 0f)
        {
            ImGui.Dummy(new Vector2(0f, MathF.Max(1f, _trimSlack - spacingY)));
            _trimSlack = 0f;
        }
        var overscan = Px(OverscanDesignPx);
        var viewTop = ImGui.GetScrollY() - overscan;
        var viewBottom = ImGui.GetScrollY() + ImGui.GetWindowSize().Y + overscan;

        var now = ImGui.GetTime();
        foreach (var id in _ids.ToArray())
        {
            if (id == ExcludeId)
            {
                continue;
            }
            if (store.Get(id) is not { } dto)
            {
                continue;
            }
            if (store.VanishProgress(dto, now) is { } vanish)
            {
                if (!DrawVanishing(ctx, card, dto, vanish))
                {
                    _ids.Remove(id);
                }
                continue;
            }
            // An off-screen card is stood in by its last height so nothing on it requests a texture,
            // which is what lets Dalamud release the image. A never-drawn card has no height and draws once.
            if (store.HeightOf(id) is { } height)
            {
                var top = ImGui.GetCursorPosY();
                if (top + height < viewTop || top > viewBottom)
                {
                    ImGui.Dummy(new Vector2(0f, MathF.Max(1f, height - spacingY)));
                    continue;
                }
            }
            card.Draw(ctx, dto);
            markSeen(id);
        }

        // Auto-page once the scroll approaches the bottom.
        if (!_endReached && ImGui.GetScrollY() >= ImGui.GetScrollMaxY() - Px(300f))
        {
            LoadMore();
        }
        if (_loading)
        {
            var label = Loc.T("os.yapper_loading");
            ImGui.SetCursorPosX((ImGui.GetWindowSize().X - ImGui.CalcTextSize(label).X) * 0.5f);
            ImGui.TextColored(YapperTheme.MutedInk, label);
        }
        else if (_endReached)
        {
            DrawCaughtUp();
        }
        ImGui.Dummy(new Vector2(0f, Px(10f)));
    }

    /// <summary>The end-of-feed line, shown only once the server said there is nothing more to load.</summary>
    private static void DrawCaughtUp()
    {
        ImGui.Dummy(new Vector2(0f, Px(8f)));
        using (YapperFonts.Get(YapperText.Support)?.Push())
        {
            var label = Loc.T("os.yapper_feed_end");
            var w = ImGui.CalcTextSize(label).X + Px(24f);
            var tl = ImGui.GetCursorScreenPos() + new Vector2((ImGui.GetWindowSize().X - w) * 0.5f, 0f);
            IconDraw.AddCentered(ImGui.GetWindowDrawList(), FontAwesomeIcon.CheckCircle, Px(14f),
                tl + new Vector2(Px(8f), ImGui.GetTextLineHeight() * 0.5f), YapperTheme.U32(YapperTheme.Accent));
            ImGui.SetCursorScreenPos(tl + new Vector2(Px(24f), 0f));
            ImGui.TextColored(YapperTheme.MutedInk, label);
        }
    }

    /// <summary>Drops the oldest cards once the list is past its cap, but only while every dropped card
    /// sits above the scroll window. The removed height is handed back as scroll and, for the frame the
    /// new scroll has not applied yet, as a spacer, so the rows on screen do not move.</summary>
    private void TrimAbove()
    {
        var excess = _ids.Count - MaxIds;
        if (excess <= 0 || _loading)
        {
            return;
        }
        var removed = 0f;
        for (var i = 0; i < excess; i++)
        {
            removed += store.HeightOf(_ids[i]) ?? 0f;
        }
        if (removed <= 0f || removed > ImGui.GetScrollY())
        {
            return;
        }
        _ids.RemoveRange(0, excess);
        _trimSlack = removed;
        ImGui.SetScrollY(ImGui.GetScrollY() - removed);
    }

    /// <summary>Draws the pane as a three-column mosaic of square image tiles (Twitter media-tab style),
    /// one tile per image, into the CURRENT child window; the caller owns scrolling. Tapping a tile opens
    /// the owning yap.</summary>
    public void DrawMediaMosaic(OsAppContext ctx, YapperMediaCache mediaCache, string emptyKey, Action<YapDto> openYap)
    {
        if (!_loadedOnce)
        {
            Refresh();
        }
        if (_error is { } error && _ids.Count == 0)
        {
            CenteredText(error);
            return;
        }
        if (_ids.Count == 0)
        {
            CenteredText(Loc.T(_loading ? "os.yapper_loading" : emptyKey));
            return;
        }

        var inset = Px(11f);
        var startX = ImGui.GetWindowPos().X + inset;
        var winW = ImGui.GetWindowSize().X;
        var gap = Px(4f);
        const int cols = 3;
        var tile = (winW - inset * 2f - gap * (cols - 1)) / cols;
        var col = 0;
        var rowY = ImGui.GetCursorScreenPos().Y;
        var dl = ImGui.GetWindowDrawList();
        var overscan = Px(OverscanDesignPx);
        var viewTop = ImGui.GetWindowPos().Y - overscan;
        var viewBottom = ImGui.GetWindowPos().Y + ImGui.GetWindowSize().Y + overscan;

        foreach (var id in _ids.ToArray())
        {
            if (store.Get(id) is not { } dto)
            {
                continue;
            }
            var tiles = dto.Media.Length > 0 ? dto.Media.Length : dto.Gif is not null ? 1 : 0;
            if (tiles == 0)
            {
                continue;
            }
            if (rowY + tile < viewTop || rowY > viewBottom)
            {
                col += tiles;
                rowY += (col / cols) * (tile + gap);
                col %= cols;
                continue;
            }
            markSeen(id);
            var obscure = (dto.Handicapped || dto.HasContentWarning
                || (dto.IsNsfw && store.ViewerBlursNsfw && dto.Author?.ProfileId != store.ViewerProfileId))
                && !store.IsRevealed(dto.Id);
            for (var j = 0; j < tiles; j++)
            {
                var tl = new Vector2(startX + col * (tile + gap), rowY);
                ImGui.SetCursorScreenPos(tl);
                if (ImGui.InvisibleButton($"##yapMosaic{id:N}_{j}", new Vector2(tile, tile)))
                {
                    openYap(dto);
                }
                HandOnHover();
                if (dto.Media.Length == 0)
                {
                    DrawGifTile(ctx.Capabilities.Gifs, dl, dto.Gif!.Url, tl, tile, obscure);
                }
                else
                {
                    var wrap = mediaCache.Get(dto.Media[j].ImageId, $"mosaic {id:N} img#{j}")?.Tex?.GetWrapOrDefault();
                    if (wrap is not null && wrap.Width > 0 && wrap.Height > 0)
                    {
                        var (uv0, uv1) = SquareCoverUv(new Vector2(wrap.Width, wrap.Height), tile);
                        if (obscure)
                        {
                            DrawBlurredCover(dl, wrap, tl, new Vector2(tile, tile), uv0, uv1, Px(8f));
                        }
                        else
                        {
                            dl.AddImageRounded(wrap.Handle, tl, tl + new Vector2(tile, tile), uv0, uv1, 0xFFFFFFFFu, Px(8f));
                        }
                    }
                    else
                    {
                        dl.AddRectFilled(tl, tl + new Vector2(tile, tile),
                            ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.06f)), Px(8f));
                    }
                }
                col++;
                if (col == cols)
                {
                    col = 0;
                    rowY += tile + gap;
                }
            }
        }
        if (col > 0)
        {
            rowY += tile + gap;
        }
        ImGui.SetCursorScreenPos(new Vector2(startX, rowY));

        if (!_endReached && ImGui.GetScrollY() >= ImGui.GetScrollMaxY() - Px(300f))
        {
            LoadMore();
        }
        if (_loading)
        {
            var label = Loc.T("os.yapper_loading");
            ImGui.SetCursorPosX((ImGui.GetWindowSize().X - ImGui.CalcTextSize(label).X) * 0.5f);
            ImGui.TextColored(new Vector4(1f, 1f, 1f, 0.4f), label);
        }
        ImGui.Dummy(new Vector2(0f, Px(10f)));
    }

    private static (Vector2 Uv0, Vector2 Uv1) SquareCoverUv(Vector2 image, float tile)
    {
        var scale = MathF.Max(tile / image.X, tile / image.Y);
        var visible = new Vector2(tile / (image.X * scale), tile / (image.Y * scale));
        var uv0 = (Vector2.One - visible) * 0.5f;
        return (uv0, uv0 + visible);
    }

    /// <summary>A GIF yap's mosaic tile, cropped square. An obscured GIF is never fetched and shows a dark
    /// cover; the consent and loading states show the plain placeholder, and the tile's tap opens the yap.</summary>
    private static void DrawGifTile(IGifService gifs, ImDrawListPtr dl, string url, Vector2 tl, float tile, bool obscure)
    {
        var br = tl + new Vector2(tile, tile);
        if (obscure)
        {
            dl.AddRectFilled(tl, br, ImGui.GetColorU32(new Vector4(0.06f, 0.06f, 0.08f, 0.92f)), Px(8f));
            IconDraw.AddCentered(dl, FontAwesomeIcon.EyeSlash, Px(16f), tl + new Vector2(tile, tile) * 0.5f,
                ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.6f)));
            return;
        }
        var frame = gifs.Frame(url);
        if (frame.State == GifLoadState.Ready && frame.Size.X > 0f && frame.Size.Y > 0f)
        {
            var (uv0, uv1) = SquareCoverUv(frame.Size, tile);
            dl.AddImageRounded(frame.Texture, tl, br, uv0, uv1, 0xFFFFFFFFu, Px(8f));
            return;
        }
        dl.AddRectFilled(tl, br, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.06f)), Px(8f));
        IconDraw.AddCentered(dl, FontAwesomeIcon.Film, Px(16f), tl + new Vector2(tile, tile) * 0.5f,
            ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.35f)));
    }

    /// <summary>The roll-up: the card carries on drawing inside a child that shrinks to nothing, so the rows
    /// below slide up to meet it. Clipping does the work rather than a fade, because most of a card is painted
    /// straight onto the draw list where a pushed alpha would not reach it. Returns false once the card is
    /// finished, or immediately when it has no measured height, which means it was never on screen.</summary>
    private bool DrawVanishing(OsAppContext ctx, YapCard card, YapDto dto, float t)
    {
        if (t >= 1f || store.HeightOf(dto.Id) is not { } full)
        {
            return false;
        }
        var eased = t * t;
        ImGui.SetCursorPosX(0f);
        using var clip = ImRaii.Child($"##yapVanish{dto.Id:N}",
            new Vector2(ImGui.GetWindowSize().X, MathF.Max(1f, full * (1f - eased))), false,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse
            | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs);
        if (clip)
        {
            card.Draw(ctx, dto);
        }
        return true;
    }

    private static void CenteredText(string text)
    {
        ImGui.Dummy(new Vector2(0f, ImGui.GetWindowSize().Y * 0.35f));
        ImGui.PushTextWrapPos(ImGui.GetWindowSize().X - Px(30f));
        ImGui.SetCursorPosX(Math.Max(Px(15f), (ImGui.GetWindowSize().X - ImGui.CalcTextSize(text).X) * 0.5f));
        ImGui.TextColored(new Vector4(1f, 1f, 1f, 0.45f), text);
        ImGui.PopTextWrapPos();
    }
}
