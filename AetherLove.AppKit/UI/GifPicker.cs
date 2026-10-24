using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using AetherLove.Services;
using AetherLove.Services.Localization;
using AetherLove.Shared.Gifs;
using AetherLove.Widgets;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace AetherLove.UI;

/// <summary>The shared GIF surface, one instance per screen like <see cref="TranslateUi"/>: the Klipy picker as
/// an in-phone overlay, the "GIFs are off" notice, and <see cref="DrawInline"/> for a GIF inside a bubble or
/// card. The opt-in itself lives in onboarding, the update offer and Settings; while GIFs are off every GIF
/// button still shows, and a tap explains they are off and deep-links to Settings via
/// <paramref name="openSettings"/>. Call <see cref="Draw"/> once after the screen's content so the overlays
/// layer on top. Search results land from a worker thread and are adopted at the top of <see cref="Draw"/>.</summary>
public sealed class GifPicker(IGifService gifs, Action openSettings)
{
    private const int GridColumns = 2;
    private const double SearchDebounceSeconds = 0.4;

    private Action<GifItem, string?>? _onPicked;
    private bool _pickerOpen;
    private bool _consentOpen;
    private float _pickerPanelH;
    private float _consentPanelH;
    private bool _focusSearch;
    private string _query = string.Empty;
    private string _shownQuery = string.Empty;
    private double _queryChangedAt;
    private bool _queryDirty;
    private readonly List<GifItem> _items = new();
    private bool _hasNext;
    private int _page;
    private bool _loading;
    private bool _failed;
    private int _requestId;
    private volatile PageResult? _pending;
    private CancellationTokenSource? _cts;

    private sealed record PageResult(int RequestId, GifPage? Page, bool Append);

    /// <summary>Whether GIFs are switched on server-side; hide the GIF entry point while false.</summary>
    public bool Available => gifs.Available;

    /// <summary>Whether the picker or the "GIFs are off" notice is up, for screens that gate their own input.</summary>
    public bool IsOpen => _pickerOpen || _consentOpen;

    public static GifRefDto ToRef(GifItem item) => new(item.Slug, item.Url, item.Width, item.Height);

    /// <summary>Opens the picker, or the "GIFs are off" notice when the user has not turned GIFs on.</summary>
    public void Open(Action<GifItem, string?> onPicked)
    {
        _onPicked = onPicked;
        if (!gifs.Consented)
        {
            OpenConsent();
            return;
        }
        OpenPicker();
    }

    /// <summary>Shows the "GIFs are off" notice, for a tap on a "tap to show GIFs" card.</summary>
    public void RequestConsent()
    {
        OpenConsent();
    }

    /// <summary>Draws the GIF at <paramref name="url"/> filling min..max, or the card that stands in for it while
    /// it loads, failed, or waits for consent. Draw-list only: the caller owns the click target and should call
    /// <see cref="RequestConsent"/> when the returned state is <see cref="GifLoadState.NeedsConsent"/>.</summary>
    public GifLoadState DrawInline(string url, Vector2 min, Vector2 max, float rounding)
    {
        var dl = ImGui.GetWindowDrawList();
        var frame = gifs.Frame(url);
        if (frame.State == GifLoadState.Ready)
        {
            dl.AddImageRounded(frame.Texture, min, max, Vector2.Zero, Vector2.One, 0xFFFFFFFFu, rounding);
            DrawBadge(dl, min, max);
            return frame.State;
        }

        dl.AddRectFilled(min, max, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.06f)), rounding);
        var center = (min + max) * 0.5f;
        switch (frame.State)
        {
            case GifLoadState.NeedsConsent:
                DrawCenteredLines(dl, center, max.X - min.X, "GIF", Loc.T("gif.tap_to_show"));
                break;
            case GifLoadState.Failed:
                DrawCenteredLines(dl, center, max.X - min.X, "GIF", Loc.T("gif.unavailable"));
                break;
            default:
                DrawLoadingDots(dl, center);
                break;
        }
        return frame.State;
    }

    /// <summary>Draws the consent explainer or the picker over the screen. Call once, after the content.</summary>
    public void Draw(Vector2 winPos, Vector2 winSize)
    {
        AdoptPending();
        if (_consentOpen)
        {
            DrawConsent(winPos, winSize);
            return;
        }
        if (_pickerOpen)
        {
            DrawPicker(winPos, winSize);
        }
    }

    private void OpenConsent()
    {
        _consentOpen = true;
        _consentPanelH = 0f;
    }

    private void OpenPicker()
    {
        _pickerOpen = true;
        _pickerPanelH = 0f;
        _focusSearch = true;
        _query = string.Empty;
        _queryDirty = false;
        Load(string.Empty, append: false);
    }

    private void Close()
    {
        _pickerOpen = false;
        _cts?.Cancel();
        _items.Clear();
    }

    private void Load(string query, bool append)
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        var id = ++_requestId;
        var page = append ? _page + 1 : 1;
        _loading = true;
        _failed = false;
        if (!append)
        {
            _shownQuery = query;
        }
        _ = Task.Run(async () =>
        {
            var result = await gifs.SearchAsync(query, page, token).ConfigureAwait(false);
            if (!token.IsCancellationRequested)
            {
                _pending = new PageResult(id, result, append);
            }
        }, token);
    }

    private void AdoptPending()
    {
        if (_pending is not { } done)
        {
            return;
        }
        _pending = null;
        if (done.RequestId != _requestId)
        {
            return;
        }
        _loading = false;
        if (done.Page is null)
        {
            _failed = !done.Append || _items.Count == 0;
            _hasNext = false;
            return;
        }
        if (!done.Append)
        {
            _items.Clear();
            _page = 1;
        }
        else
        {
            _page++;
        }
        _items.AddRange(done.Page.Items);
        _hasNext = done.Page.HasNext;
    }

    private void DrawConsent(Vector2 winPos, Vector2 winSize)
    {
        if (ImGui.IsKeyPressed(ImGuiKey.Escape))
        {
            _consentOpen = false;
            return;
        }

        var toSettings = false;
        var cancel = false;
        var dismissed = SharedUiHelpers.DrawPageOverlayPanel("gifOff", winPos, winSize, ref _consentPanelH,
            Px(220f), innerW =>
        {
            ModalUi.Header(innerW, FontAwesomeIcon.Film, Loc.T("gif.off_title"), ThemeService.Current.Accent);
            ImGui.Spacing();
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + innerW);
            ImGui.TextColored(UiColors.Body, Loc.T("gif.off_body"));
            ImGui.PopTextWrapPos();
            ImGui.Spacing();
            ImGui.Spacing();

            var btnW = (innerW - Px(10f)) * 0.5f;
            if (ModalUi.Button($"{Loc.T("gif.off_open_settings")}##gifOffSettings", btnW))
            {
                toSettings = true;
            }
            ImGui.SameLine(0f, Px(10f));
            if (ModalUi.Button($"{Loc.T("gif.consent_cancel")}##gifOffNo", btnW))
            {
                cancel = true;
            }
        });

        if (toSettings)
        {
            _consentOpen = false;
            openSettings();
        }
        else if (cancel || dismissed)
        {
            _consentOpen = false;
        }
    }

    private void DrawPicker(Vector2 winPos, Vector2 winSize)
    {
        if (ImGui.IsKeyPressed(ImGuiKey.Escape))
        {
            Close();
            return;
        }

        if (_queryDirty && ImGui.GetTime() - _queryChangedAt >= SearchDebounceSeconds)
        {
            _queryDirty = false;
            if (_query.Trim() != _shownQuery)
            {
                Load(_query.Trim(), append: false);
            }
        }

        var close = false;
        GifItem? picked = null;
        var panelW = winSize.X - Px(24f);
        var gridH = MathF.Max(Px(160f), winSize.Y * 0.62f);
        var dismissed = SharedUiHelpers.DrawPageOverlayPanel("gifPicker", winPos, winSize, ref _pickerPanelH,
            gridH + Px(120f), innerW =>
        {
            var left = ImGui.GetCursorScreenPos().X;
            if (ModalUi.CloseButton("##gifPickerClose", innerW))
            {
                close = true;
            }
            ModalUi.Header(innerW, FontAwesomeIcon.Film, Loc.T("gif.picker_title"), ThemeService.Current.Accent);

            ImGui.SetCursorScreenPos(new Vector2(left, ImGui.GetCursorScreenPos().Y));
            DrawSearchBar(innerW);
            ImGui.SetCursorScreenPos(new Vector2(left, ImGui.GetCursorScreenPos().Y + Px(6f)));
            picked = DrawGrid(innerW, gridH);
            ImGui.SetCursorScreenPos(new Vector2(left, ImGui.GetCursorScreenPos().Y));

            var dl = ImGui.GetWindowDrawList();
            var footer = Loc.T("gif.powered_by");
            var size = ImGui.CalcTextSize(footer);
            var pos = ImGui.GetCursorScreenPos() + new Vector2((innerW - size.X) * 0.5f, Px(4f));
            dl.AddText(pos, UiColors.TextMuted, footer);
            ImGui.Dummy(new Vector2(innerW, size.Y + Px(4f)));
        }, panelWidth: panelW);

        if (picked is { } item)
        {
            var query = string.IsNullOrWhiteSpace(_shownQuery) ? null : _shownQuery;
            gifs.NoteShared(item.Slug, query);
            var handler = _onPicked;
            Close();
            handler?.Invoke(item, query);
            return;
        }
        if (close || dismissed)
        {
            Close();
        }
    }

    private void DrawSearchBar(float width)
    {
        var dl = ImGui.GetWindowDrawList();
        var h = Px(34f);
        var tl = ImGui.GetCursorScreenPos();
        var br = tl + new Vector2(width, h);
        dl.AddRectFilled(tl, br, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.07f)), h * 0.5f);
        IconDraw.AddCentered(dl, FontAwesomeIcon.Search, Px(12f), new Vector2(tl.X + Px(17f), tl.Y + h * 0.5f),
            ImGui.GetColorU32(UiColors.Hint));

        ImGui.SetCursorScreenPos(new Vector2(tl.X + Px(32f), tl.Y + (h - ImGui.GetFrameHeight()) * 0.5f));
        ImGui.SetNextItemWidth(width - Px(42f));
        if (_focusSearch)
        {
            ImGui.SetKeyboardFocusHere();
            _focusSearch = false;
        }
        using (ImRaii.PushColor(ImGuiCol.FrameBg, Vector4.Zero))
        using (ImRaii.PushColor(ImGuiCol.FrameBgHovered, Vector4.Zero))
        using (ImRaii.PushColor(ImGuiCol.FrameBgActive, Vector4.Zero))
        {
            var changed = ImGui.InputTextWithHint("##gifSearch", Loc.T("gif.search_hint"), ref _query, 100);
            SharedUiHelpers.ArmPasteIfIgnored(changed);
            if (changed)
            {
                _queryDirty = true;
                _queryChangedAt = ImGui.GetTime();
            }
        }
        ImGui.SetCursorScreenPos(new Vector2(tl.X, br.Y));
    }

    /// <summary>The result grid in the catalog's own order (Klipy's terms forbid reordering). Returns the item
    /// tapped this frame. Only cells on screen ask for their frames, so off-screen GIFs never decode.</summary>
    private GifItem? DrawGrid(float width, float height)
    {
        GifItem? picked = null;
        using var child = ImRaii.Child("##gifGrid", new Vector2(width, height), false);
        if (!child.Success)
        {
            return null;
        }

        var dl = ImGui.GetWindowDrawList();
        var gap = Px(6f);
        var scrollbar = ImGui.GetScrollMaxY() > 0f ? ImGui.GetStyle().ScrollbarSize : 0f;
        var cellW = (width - scrollbar - gap * (GridColumns - 1)) / GridColumns;
        var cellH = cellW * 0.8f;
        var rounding = Px(8f);
        var origin = ImGui.GetCursorScreenPos();

        if (_items.Count == 0)
        {
            var message = _loading ? Loc.T("gif.loading") : _failed ? Loc.T("gif.error") : Loc.T("gif.empty");
            DrawCenteredLines(dl, origin + new Vector2(width * 0.5f, height * 0.4f), width, message, null);
            return null;
        }

        for (var i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            var col = i % GridColumns;
            var row = i / GridColumns;
            var min = origin + new Vector2(col * (cellW + gap), row * (cellH + gap));
            var max = min + new Vector2(cellW, cellH);
            ImGui.SetCursorScreenPos(min);
            if (ImGui.InvisibleButton($"##gif{i}", new Vector2(cellW, cellH)))
            {
                picked = item;
            }
            SharedUiHelpers.HandOnHover();
            var hovered = ImGui.IsItemHovered();
            if (!ImGui.IsRectVisible(min, max))
            {
                continue;
            }

            var frame = gifs.Frame(item.PreviewUrl);
            if (frame.State == GifLoadState.Ready && frame.Size.X > 0f && frame.Size.Y > 0f)
            {
                var (uv0, uv1) = CoverUv(frame.Size, new Vector2(cellW, cellH));
                dl.AddImageRounded(frame.Texture, min, max, uv0, uv1, 0xFFFFFFFFu, rounding);
            }
            else
            {
                dl.AddRectFilled(min, max, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.06f)), rounding);
            }
            if (hovered)
            {
                dl.AddRect(min, max, ImGui.GetColorU32(ThemeService.Current.Accent), rounding, ImDrawFlags.None, Px(2f));
            }
        }

        var rows = (_items.Count + GridColumns - 1) / GridColumns;
        ImGui.SetCursorScreenPos(origin + new Vector2(0f, rows * (cellH + gap)));
        if (_loading)
        {
            DrawLoadingDots(dl, ImGui.GetCursorScreenPos() + new Vector2(width * 0.5f, Px(12f)));
        }
        ImGui.Dummy(new Vector2(width, Px(24f)));

        if (_hasNext && !_loading && ImGui.GetScrollY() >= ImGui.GetScrollMaxY() - cellH)
        {
            Load(_shownQuery, append: true);
        }
        return picked;
    }

    private static (Vector2 Uv0, Vector2 Uv1) CoverUv(Vector2 image, Vector2 cell)
    {
        var imageAspect = image.X / image.Y;
        var cellAspect = cell.X / cell.Y;
        if (imageAspect > cellAspect)
        {
            var keep = cellAspect / imageAspect;
            var off = (1f - keep) * 0.5f;
            return (new Vector2(off, 0f), new Vector2(off + keep, 1f));
        }
        var keepY = imageAspect / cellAspect;
        var offY = (1f - keepY) * 0.5f;
        return (new Vector2(0f, offY), new Vector2(1f, offY + keepY));
    }

    private static void DrawBadge(ImDrawListPtr dl, Vector2 min, Vector2 max)
    {
        const string label = "GIF";
        var size = ImGui.CalcTextSize(label) * 0.8f;
        var pad = new Vector2(Px(5f), Px(2f));
        var tl = new Vector2(min.X + Px(6f), max.Y - Px(6f) - size.Y - pad.Y * 2f);
        var br = tl + size + pad * 2f;
        dl.AddRectFilled(tl, br, ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.55f)), (br.Y - tl.Y) * 0.5f);
        dl.AddText(ImGui.GetFont(), ImGui.GetFontSize() * 0.8f, tl + pad, 0xF2FFFFFFu, label);
    }

    private static void DrawCenteredLines(ImDrawListPtr dl, Vector2 center, float width, string first, string? second)
    {
        var firstSize = ImGui.CalcTextSize(first);
        var secondSize = second is null ? Vector2.Zero : ImGui.CalcTextSize(second, false, width - Px(12f));
        var total = firstSize.Y + (second is null ? 0f : Px(4f) + secondSize.Y);
        var y = center.Y - total * 0.5f;
        dl.AddText(new Vector2(center.X - firstSize.X * 0.5f, y), ImGui.GetColorU32(UiColors.Body), first);
        if (second is not null)
        {
            dl.AddText(ImGui.GetFont(), ImGui.GetFontSize(),
                new Vector2(center.X - secondSize.X * 0.5f, y + firstSize.Y + Px(4f)), UiColors.TextMuted, second,
                width - Px(12f));
        }
    }

    private static void DrawLoadingDots(ImDrawListPtr dl, Vector2 center)
    {
        var t = AccessibilityService.ReduceMotion ? 0.0 : ImGui.GetTime();
        for (var i = 0; i < 3; i++)
        {
            var phase = (float)((t * 2.0 + i * 0.33) % 1.0);
            var alpha = 0.3f + 0.6f * MathF.Abs(MathF.Sin(phase * MathF.PI));
            dl.AddCircleFilled(center + new Vector2((i - 1) * Px(10f), 0f), Px(3f),
                ImGui.GetColorU32(new Vector4(1f, 1f, 1f, alpha)));
        }
    }
}
