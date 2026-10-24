using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
using AetherLove;
using AetherLove.Services.Localization;
using AetherLove.Shared;
using AetherLove.Shared.Yapper;
using AetherLove.UI;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace AetherOS.Apps.Yapper.Screens;

/// <summary>The full-bleed composer: new yap, reply, quote and text edit share it. A Cancel / title / Post header,
/// the author with an audience picker, an open writing area, attachment previews, and a toolbar dock with Photos,
/// emoji, GIF, poll, the emoji-aware counter and the content warning. The draft survives back-navigation in memory
/// until posted or discarded.</summary>
internal sealed class ComposeScreen
{
    internal enum Mode { New, Reply, Quote, Edit }

    private const float HeaderH = 60f;
    private const float ToolRowH = 48f;

    /// <summary>The content warning only blurs pictures, so its toggle shows only while pictures are attached.</summary>
    private bool ShowsBlurToggle => _mode != Mode.Edit && _images.Count > 0;

    private float DockH => ShowsBlurToggle ? ToolRowH * 2f : ToolRowH;

    private readonly IYapperHost _host;
    private readonly YapperStore _store;
    private readonly YapperMediaCache _mediaCache;
    private readonly Func<YapperMyProfileDto?> _me;
    private readonly Action<YapDto> _posted;
    private readonly Action _cancelled;

    private Mode _mode = Mode.New;
    private YapDto? _target;
    private string _text = string.Empty;
    private readonly List<(string Path, byte[] Bytes, Vector4? Crop)> _images = [];

    // Attachments finish preparing on a worker thread; they queue here and join _images on the draw thread.
    private readonly ConcurrentQueue<(string Path, byte[] Bytes, Vector4? Crop)> _prepared = new();
    private IAppCapabilities? _caps;
    private bool _contentWarning;
    private bool _followersOnly;
    private YapEmbedKind _embedKind = YapEmbedKind.None;
    private Guid? _embedId;
    private string _embedTitle = string.Empty;
    private volatile bool _posting;
    private volatile string? _error;
    private readonly AetherLove.Emoji.EmojiPickerPopup _emojiPicker = new();
    private readonly SoftWrapInputField _textField = new();
    private readonly GifPicker _gifs;
    private readonly MentionAutocomplete _mentions;
    private GifItem? _gif;
    private bool _pollOn;
    private readonly List<string> _pollChoices = [];
    private int _pollHours = AetherLove.Shared.Polls.PollLimits.YapperDefaultDurationHours;

    public ComposeScreen(IYapperHost host, YapperStore store, YapperMediaCache mediaCache, Func<YapperMyProfileDto?> me,
        Action<YapDto> posted, Action cancelled, ImageSourceSheet imageSheet, Action<Action<string>> pickFromPhotos,
        GifPicker gifs)
    {
        _host = host;
        _store = store;
        _mediaCache = mediaCache;
        _me = me;
        _posted = posted;
        _cancelled = cancelled;
        _imageSheet = imageSheet;
        _pickFromPhotos = pickFromPhotos;
        _gifs = gifs;
        _mentions = new MentionAutocomplete(host);
    }

    private readonly ImageSourceSheet _imageSheet;
    private readonly Action<Action<string>> _pickFromPhotos;

    /// <summary>Starts a fresh draft. <paramref name="initialText"/> carries over text typed somewhere smaller, such
    /// as the conversation's reply dock.</summary>
    public void Open(Mode mode, YapDto? target, string? initialText = null)
    {
        _mode = mode;
        _target = target;
        _text = mode == Mode.Edit ? target?.Text ?? string.Empty : initialText ?? string.Empty;
        _images.Clear();
        while (_prepared.TryDequeue(out _))
        {
        }
        _contentWarning = false;
        _followersOnly = false;
        _embedKind = YapEmbedKind.None;
        _embedId = null;
        _embedTitle = string.Empty;
        _gif = null;
        _pollOn = false;
        _pollChoices.Clear();
        _pollHours = AetherLove.Shared.Polls.PollLimits.YapperDefaultDurationHours;
        _error = null;
        _posting = false;
        _textField.Reset(_text);
    }

    /// <summary>Opens the composer with shared-in content attached as an embed.</summary>
    public void OpenShare(YapEmbedKind kind, Guid id, string title)
    {
        Open(Mode.New, null);
        _embedKind = kind;
        _embedId = id;
        _embedTitle = title;
    }

    /// <summary>Opens a fresh composer with a shared-in picture already attached, the way the photos
    /// picker would have attached it.</summary>
    public void OpenWithImage(string path)
    {
        Open(Mode.New, null);
        AddImage(path);
    }

    public void Draw(OsAppContext ctx)
    {
        _caps = ctx.Capabilities;
        while (_prepared.TryDequeue(out var image))
        {
            if (_gif is null && _images.Count < SupporterLimits.MaxYapImages(_host.IsSupporter))
            {
                _images.Add(image);
            }
        }

        var winW = ImGui.GetWindowSize().X;
        var winH = ImGui.GetWindowSize().Y;
        var pad = Px(16f);

        if (_posting)
        {
            // First-submitted wins: this swallows every click while the request runs.
            ImGui.SetCursorPos(Vector2.Zero);
            ImGui.InvisibleButton("##yapPostingBlock", ImGui.GetWindowSize());
            ImGui.SetCursorPos(Vector2.Zero);
        }

        DrawHeader(winW, pad);

        var bodyH = winH - Px(HeaderH) - Px(DockH);
        ImGui.SetCursorPos(new Vector2(0f, Px(HeaderH)));
        PushScrollbarStyle();
        using (var body = ImRaii.Child("##yapComposeBody", new Vector2(winW, bodyH), false))
        {
            if (body.Success)
            {
                DrawBody(ctx, winW, pad);
            }
        }
        PopScrollbarStyle();

        ImGui.SetCursorPos(new Vector2(0f, winH - Px(DockH)));
        DrawDock(winW, pad);

        if (_posting)
        {
            var dl = ImGui.GetWindowDrawList();
            var winPos = ImGui.GetWindowPos();
            var winSize = ImGui.GetWindowSize();
            dl.AddRectFilled(winPos, winPos + winSize, YapperTheme.U32(YapperTheme.Scrim));
            AetherLove.Widgets.LoadingSpinner.Draw(winPos + winSize * 0.5f, Px(16f), Px(3f), YapperTheme.U32(YapperTheme.Accent));
            var label = Loc.T("os.yapper_posting");
            dl.AddText(winPos + new Vector2((winSize.X - ImGui.CalcTextSize(label).X) * 0.5f, winSize.Y * 0.5f + Px(28f)),
                YapperTheme.U32(YapperTheme.Ink), label);
        }
    }

    private void DrawHeader(float winW, float pad)
    {
        var tl = ImGui.GetWindowPos();
        var h = Px(HeaderH);
        var dl = ImGui.GetWindowDrawList();

        using (YapperFonts.Get(YapperText.Control)?.Push())
        {
            ImGui.SetCursorScreenPos(tl + new Vector2(pad, (h - ImGui.GetTextLineHeight()) * 0.5f - Px(2f)));
        }
        if (YapperChrome.TextButton("##yapComposeCancel", Loc.T("common.cancel")))
        {
            _cancelled();
        }

        var postLabel = _posting ? Loc.T("os.yapper_posting") : Loc.T(_mode switch
        {
            Mode.Reply => "os.yapper_reply_btn",
            Mode.Edit => "os.yapper_save_btn",
            _ => "os.yapper_post_btn",
        });
        // A quote without text is a plain repost, which cannot carry a GIF, so a quoted GIF still needs words.
        var gifPostable = (_gif is not null && _mode != Mode.Quote) || (_mode == Mode.Edit && _target?.Gif is not null);
        var limit = YapperLimits.MaxTextLength(_host.IsSupporter);
        var used = YapTextParser.EffectiveLength(_text);
        var canPost = !_posting
            && used <= limit
            && (used > 0 || _images.Count > 0 || _embedKind != YapEmbedKind.None || gifPostable)
            && (!_pollOn || PollReady());
        float postW;
        using (YapperFonts.Get(YapperText.Control)?.Push())
        {
            postW = ImGui.CalcTextSize(postLabel).X + Px(34f);
        }
        var postSize = new Vector2(postW, Px(36f));
        ImGui.SetCursorScreenPos(tl + new Vector2(winW - pad - postW, (h - postSize.Y) * 0.5f));
        if (YapperChrome.PrimaryButton("##yapComposePost", postLabel, postSize, canPost))
        {
            Submit();
        }

        var titleKey = _mode switch
        {
            Mode.Reply => "os.yapper_compose_title_reply",
            Mode.Quote => "os.yapper_compose_title_quote",
            Mode.Edit => "os.yapper_compose_title_edit",
            _ => "os.yapper_compose_title_new",
        };
        using (YapperFonts.Get(YapperText.Title)?.Push())
        {
            var cancelW = Px(80f);
            var title = TruncateToWidth(Loc.T(titleKey), winW - MathF.Max(cancelW, postW + pad) * 2f);
            var ts = ImGui.CalcTextSize(title);
            dl.AddText(tl + new Vector2((winW - ts.X) * 0.5f, (h - ts.Y) * 0.5f), YapperTheme.U32(YapperTheme.AuthorInk), title);
        }
    }

    private void DrawBody(OsAppContext ctx, float winW, float pad)
    {
        var contentW = winW - pad * 2f;
        ImGui.Dummy(new Vector2(0f, Px(6f)));

        if (_mode is Mode.Reply or Mode.Quote && _target is not null)
        {
            ImGui.SetCursorPosX(pad);
            using (YapperFonts.Get(YapperText.Meta)?.Push())
            {
                ImGui.PushTextWrapPos(pad + contentW);
                var context = _mode == Mode.Reply ? "os.yapper_replying_to" : "os.yapper_quoting";
                ImGui.TextColored(YapperTheme.Accent, string.Format(Loc.T(context), $"@{_target.Author?.Handle}"));
                var snippet = _target.Text ?? string.Empty;
                if (snippet.Length > 120)
                {
                    snippet = snippet[..120] + "…";
                }
                if (snippet.Length > 0)
                {
                    ImGui.SetCursorPosX(pad);
                    ImGui.TextColored(YapperTheme.MutedInk, snippet);
                }
                ImGui.PopTextWrapPos();
            }
            ImGui.Dummy(new Vector2(0f, Px(8f)));
        }

        DrawAuthorRow(pad, contentW);

        ImGui.Dummy(new Vector2(0f, Px(6f)));
        ImGui.SetCursorPosX(pad - Px(4f));
        ImGui.PushStyleColor(ImGuiCol.FrameBg, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.Text, YapperTheme.AuthorInk);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, Px(4f, 2f));
        var typedH = 0f;
        using (YapperFonts.Get(YapperText.Title)?.Push())
        {
            typedH = ImGui.CalcTextSize(_text.Length == 0 ? " " : _text).Y;
            if (_text.Length == 0)
            {
                var hintTl = ImGui.GetCursorScreenPos() + Px(4f, 2f);
                ImGui.GetWindowDrawList().AddText(hintTl, YapperTheme.U32(YapperTheme.FaintInk), Loc.T(_mode == Mode.Reply
                    ? "os.yapper_compose_hint_reply"
                    : "os.yapper_compose_hint"));
            }
            _textField.Draw("##yapComposeText", ref _text, YapperLimits.TextRawMaxLength,
                new Vector2(contentW + Px(8f), Px(156f)));
        }
        ImGui.PopStyleVar();
        ImGui.PopStyleColor(4);
        var fieldMin = ImGui.GetItemRectMin();
        var fieldMax = ImGui.GetItemRectMax();
        // The pills sit just under the typed text, where the player is looking, and never below the field.
        var pillsY = MathF.Min(fieldMin.Y + Px(2f) + typedH + Px(8f), fieldMax.Y - Px(32f));
        _mentions.Draw("yapCompose", ref _text, new Vector2(fieldMin.X + Px(4f), pillsY), fieldMax.X - fieldMin.X - Px(8f));

        if (_embedKind != YapEmbedKind.None)
        {
            ImGui.Dummy(new Vector2(0f, Px(4f)));
            ImGui.SetCursorPosX(pad);
            var chip = new Vector2(contentW, Px(40f));
            var tl = ImGui.GetCursorScreenPos();
            var dl = ImGui.GetWindowDrawList();
            dl.AddRectFilled(tl, tl + chip, YapperTheme.U32(YapperTheme.CardFill), Px(12f));
            dl.AddRect(tl, tl + chip, YapperTheme.U32(YapperTheme.CardLine), Px(12f));
            IconDraw.AddCentered(dl, FontAwesomeIcon.Link, Px(13f), tl + new Vector2(Px(18f), chip.Y * 0.5f), YapperTheme.U32(YapperTheme.Accent));
            dl.AddText(tl + new Vector2(Px(34f), (chip.Y - ImGui.GetTextLineHeight()) * 0.5f), YapperTheme.U32(YapperTheme.Ink),
                TruncateToWidth(_embedTitle, contentW - Px(76f)));
            ImGui.SetCursorScreenPos(tl + new Vector2(contentW - Px(36f), Px(4f)));
            if (YapperChrome.IconButton("##yapEmbedRemove", FontAwesomeIcon.Times, Px(32f), Px(12f), YapperTheme.MutedInk))
            {
                _embedKind = YapEmbedKind.None;
                _embedId = null;
            }
            ImGui.SetCursorScreenPos(tl + new Vector2(0f, chip.Y));
            ImGui.Dummy(new Vector2(contentW, 0f));
        }

        if (_mode != Mode.Edit)
        {
            if (_gif is { } gif)
            {
                DrawGifPreview(gif, pad, winW);
            }
            else if (_pollOn)
            {
                DrawPollEditor(pad, winW);
            }
            else
            {
                DrawAttachments(pad, contentW);
            }
        }

        if (_error is { } error)
        {
            ImGui.Dummy(new Vector2(0f, Px(6f)));
            ImGui.SetCursorPosX(pad);
            ImGui.PushTextWrapPos(pad + contentW);
            ImGui.TextColored(UiColors.Danger, error);
            ImGui.PopTextWrapPos();
        }
        ImGui.Dummy(new Vector2(0f, Px(12f)));
    }

    /// <summary>Avatar, name and, where the mode allows a choice, the audience pill (Everyone or Followers only).</summary>
    private void DrawAuthorRow(float pad, float contentW)
    {
        var dl = ImGui.GetWindowDrawList();
        ImGui.SetCursorPosX(pad);
        var tl = ImGui.GetCursorScreenPos();
        var r = Px(23f);
        var me = _me();
        YapperChrome.Avatar(dl, _mediaCache, me?.ProfileId ?? Guid.Empty, me?.Avatar, me?.DisplayName, me?.EquippedFrameRef,
            tl + new Vector2(r, r), r);
        var textX = tl.X + r * 2f + Px(12f);
        float nameH;
        using (YapperFonts.Get(YapperText.Body)?.Push())
        {
            nameH = ImGui.GetTextLineHeight();
            dl.AddText(new Vector2(textX, tl.Y + Px(2f)), YapperTheme.U32(YapperTheme.AuthorInk),
                TruncateToWidth(me?.DisplayName ?? string.Empty, contentW - r * 2f - Px(12f)));
        }
        if (_mode is Mode.New or Mode.Quote)
        {
            using (YapperFonts.Get(YapperText.Meta)?.Push())
            {
                var label = Loc.T(_followersOnly ? "os.yapper_audience_followers" : "os.yapper_audience_everyone");
                var pill = new Vector2(ImGui.CalcTextSize(label).X + Px(46f), Px(24f));
                var pillTl = new Vector2(textX, tl.Y + nameH + Px(6f));
                ImGui.SetCursorScreenPos(pillTl);
                if (ImGui.InvisibleButton("##yapAudience", pill))
                {
                    ImGui.OpenPopup("##yapAudienceMenu");
                }
                HandOnHover();
                dl.AddRectFilled(pillTl, pillTl + pill, YapperTheme.U32(ImGui.IsItemHovered() ? YapperTheme.Wash : YapperTheme.Surface),
                    Px(8f));
                IconDraw.AddCentered(dl, _followersOnly ? FontAwesomeIcon.UserFriends : FontAwesomeIcon.GlobeAmericas, Px(11f),
                    pillTl + new Vector2(Px(13f), pill.Y * 0.5f), YapperTheme.U32(YapperTheme.Accent));
                dl.AddText(pillTl + new Vector2(Px(24f), (pill.Y - ImGui.GetTextLineHeight()) * 0.5f),
                    YapperTheme.U32(YapperTheme.Ink), label);
                IconDraw.AddCentered(dl, FontAwesomeIcon.ChevronDown, Px(9f),
                    pillTl + new Vector2(pill.X - Px(12f), pill.Y * 0.5f), YapperTheme.U32(YapperTheme.MutedInk));
            }
            if (ImGui.BeginPopup("##yapAudienceMenu"))
            {
                if (DrawIconMenuItem(FontAwesomeIcon.GlobeAmericas, Loc.T("os.yapper_audience_everyone")))
                {
                    _followersOnly = false;
                    ImGui.CloseCurrentPopup();
                }
                if (DrawIconMenuItem(FontAwesomeIcon.UserFriends, Loc.T("os.yapper_audience_followers")))
                {
                    _followersOnly = true;
                    ImGui.CloseCurrentPopup();
                }
                ImGui.EndPopup();
            }
        }
        ImGui.SetCursorScreenPos(tl + new Vector2(0f, r * 2f));
        ImGui.Dummy(new Vector2(contentW, 0f));
    }

    /// <summary>Attached pictures in two columns with a remove button on each.</summary>
    private void DrawAttachments(float pad, float contentW)
    {
        if (_images.Count == 0)
        {
            return;
        }
        ImGui.Dummy(new Vector2(0f, Px(8f)));
        ImGui.SetCursorPosX(pad);
        var origin = ImGui.GetCursorScreenPos();
        var gap = Px(9f);
        var tileW = (contentW - gap) * 0.5f;
        var tileH = Px(145f);
        var dl = ImGui.GetWindowDrawList();
        var removeAt = -1;
        for (var i = 0; i < _images.Count; i++)
        {
            var tl = origin + new Vector2((i % 2) * (tileW + gap), (i / 2) * (tileH + gap));
            var size = new Vector2(tileW, tileH);
            var tex = UiHost.TextureProvider.GetFromFile(_images[i].Path).GetWrapOrDefault();
            if (tex is not null)
            {
                var (uv0, uv1) = CoverFitUvs(tex.Width, tex.Height, size.X, size.Y);
                dl.AddImageRounded(tex.Handle, tl, tl + size, uv0, uv1, 0xFFFFFFFFu, Px(12f));
            }
            else
            {
                dl.AddRectFilled(tl, tl + size, YapperTheme.U32(YapperTheme.Surface), Px(12f));
            }
            var closeR = Px(13f);
            var closeC = new Vector2(tl.X + size.X - closeR - Px(6f), tl.Y + closeR + Px(6f));
            ImGui.SetCursorScreenPos(closeC - new Vector2(closeR, closeR));
            if (ImGui.InvisibleButton($"##yapImgRemove{i}", new Vector2(closeR * 2f, closeR * 2f)))
            {
                removeAt = i;
            }
            HandOnHover();
            dl.AddCircleFilled(closeC, closeR, YapperTheme.U32(new Vector4(0f, 0f, 0f, ImGui.IsItemHovered() ? 0.85f : 0.6f)));
            IconDraw.AddCentered(dl, FontAwesomeIcon.Times, Px(11f), closeC, 0xFFFFFFFFu);
        }
        var rows = (_images.Count + 1) / 2;
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2(contentW, rows * tileH + (rows - 1) * gap));
        if (removeAt >= 0)
        {
            _images.RemoveAt(removeAt);
        }
    }

    /// <summary>The bottom dock: attach tools and the counter on one row, the content warning on the next.</summary>
    private void DrawDock(float winW, float pad)
    {
        var tl = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();
        var dockH = Px(DockH);
        dl.AddRectFilled(tl, tl + new Vector2(winW, dockH), YapperTheme.U32(YapperTheme.Nav));
        dl.AddLine(tl, tl + new Vector2(winW, 0f), YapperTheme.U32(YapperTheme.Separator));

        var rowH = Px(ToolRowH);
        var x = tl.X + pad - Px(6f);
        var canAttach = _mode != Mode.Edit && _gif is null && !_pollOn && _embedKind == YapEmbedKind.None;
        var imageCap = SupporterLimits.MaxYapImages(_host.IsSupporter);

        if (_mode != Mode.Edit)
        {
            var photosOn = canAttach && _images.Count < imageCap;
            ImGui.SetCursorScreenPos(new Vector2(x, tl.Y + (rowH - Px(34f)) * 0.5f));
            using (YapperFonts.Get(YapperText.Control)?.Push())
            {
                var label = Loc.T("os.yapper_compose_photos");
                var w = ImGui.CalcTextSize(label).X + Px(36f);
                var btnTl = ImGui.GetCursorScreenPos();
                if (ImGui.InvisibleButton("##yapAddImg", new Vector2(w, Px(34f))) && photosOn)
                {
                    OpenImageSources();
                }
                if (photosOn)
                {
                    HandOnHover();
                }
                var ink = YapperTheme.U32(photosOn ? YapperTheme.Accent : YapperTheme.FaintInk);
                IconDraw.AddCentered(dl, FontAwesomeIcon.Image, Px(16f), btnTl + new Vector2(Px(14f), Px(17f)), ink);
                dl.AddText(btnTl + new Vector2(Px(28f), (Px(34f) - ImGui.GetTextLineHeight()) * 0.5f), ink, label);
                x += w + Px(4f);
            }
        }

        ImGui.SetCursorScreenPos(new Vector2(x, tl.Y + (rowH - Px(34f)) * 0.5f));
        var emojiClicked = YapperChrome.IconButton("##yapComposeEmoji", FontAwesomeIcon.Smile, Px(34f), Px(17f), YapperTheme.Accent);
        x += Px(38f);
        var gifClicked = false;
        if (_gifs.Available && _mode != Mode.Edit)
        {
            var gifOn = canAttach && _images.Count == 0;
            ImGui.SetCursorScreenPos(new Vector2(x, tl.Y + (rowH - Px(34f)) * 0.5f));
            gifClicked = YapperChrome.IconButton("##yapComposeGif", FontAwesomeIcon.Film, Px(34f), Px(16f),
                gifOn ? YapperTheme.Accent : YapperTheme.FaintInk) && gifOn;
            x += Px(38f);
        }
        if (_mode == Mode.New)
        {
            var pollOn = !_pollOn && _gif is null && _images.Count == 0 && _embedKind == YapEmbedKind.None;
            ImGui.SetCursorScreenPos(new Vector2(x, tl.Y + (rowH - Px(34f)) * 0.5f));
            if (YapperChrome.IconButton("##yapPollAdd", FontAwesomeIcon.Poll, Px(34f), Px(16f),
                    pollOn ? YapperTheme.Accent : YapperTheme.FaintInk) && pollOn)
            {
                _pollOn = true;
                _pollChoices.Clear();
                _pollChoices.Add(string.Empty);
                _pollChoices.Add(string.Empty);
            }
        }
        _emojiPicker.Draw();
        if (emojiClicked)
        {
            _emojiPicker.Open(name => _text += $":{name}: ");
        }
        if (gifClicked)
        {
            _gifs.Open((item, _) =>
            {
                _gif = item;
                _error = null;
            });
        }

        var limit = YapperLimits.MaxTextLength(_host.IsSupporter);
        var used = YapTextParser.EffectiveLength(_text);
        using (YapperFonts.Get(YapperText.Meta)?.Push())
        {
            var count = $"{used}/{limit}";
            var cs = ImGui.CalcTextSize(count);
            dl.AddText(new Vector2(tl.X + winW - pad - cs.X, tl.Y + (rowH - cs.Y) * 0.5f),
                YapperTheme.U32(used > limit ? UiColors.Danger : YapperTheme.MutedInk), count);
        }

        if (ShowsBlurToggle)
        {
            var cwTop = tl.Y + rowH;
            dl.AddLine(new Vector2(tl.X + pad, cwTop), new Vector2(tl.X + winW - pad, cwTop), YapperTheme.U32(YapperTheme.Separator));
            ImGui.SetCursorScreenPos(new Vector2(tl.X + pad, cwTop + (dockH - rowH - Px(26f)) * 0.5f));
            if (DrawToggleSwitch("##yapCw", Loc.T("os.yapper_cw_toggle"), _contentWarning))
            {
                _contentWarning = !_contentWarning;
            }
        }
    }

    private void OpenImageSources()
    {
        if (_caps is not { } caps)
        {
            return;
        }
        _imageSheet.Open(
            onSelfie: () => caps.Camera.Capture(new CameraRequest(FreeForm: true),
                shot => AddImage(shot.Path, shot.Crop)),
            onPhotos: () => _pickFromPhotos(path =>
                caps.Images.CropFile(path, PickCrop(), pick => AddImage(pick.Path, pick.Crop))),
            onFile: () => caps.Images.PickAndCrop(PickCrop(), pick => AddImage(pick.Path, pick.Crop)));
    }

    /// <summary>The shared emoji-picker button: the grinning emoji image with a text fallback.</summary>
    internal static bool DrawEmojiButton(string id)
    {
        var iconH = ImGui.GetTextLineHeight();
        var grinTex = AetherLove.UiHost.EmojiService.GetEmoji("grinning")?.GetWrapOrDefault();
        ImGui.PushID(id);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, Px(2f, 2f));
        var clicked = grinTex != null
            ? ImGui.ImageButton(grinTex.Handle, new Vector2(iconH - Px(2f)))
            : ImGui.SmallButton(":)");
        ImGui.PopStyleVar();
        ImGui.PopID();
        HandOnHover();
        return clicked;
    }

    /// <summary>The attached GIF at its own aspect, with a remove button in its corner. A GIF rides alone, so
    /// it takes the attachments' place while attached.</summary>
    private void DrawGifPreview(GifItem gif, float pad, float winW)
    {
        ImGui.Dummy(new Vector2(0f, Px(8f)));
        ImGui.SetCursorPosX(pad);
        var maxW = winW - pad * 2f;
        var aspect = gif.Width > 0 && gif.Height > 0 ? (float)gif.Height / gif.Width : 0.56f;
        var h = Math.Clamp(maxW * aspect, Px(80f), Px(200f));
        var size = new Vector2(MathF.Min(maxW, h / aspect), h);
        var tl = ImGui.GetCursorScreenPos();
        var state = _gifs.DrawInline(gif.Url, tl, tl + size, Px(12f));

        var dl = ImGui.GetWindowDrawList();
        var closeR = Px(13f);
        var closeC = new Vector2(tl.X + size.X - closeR - Px(6f), tl.Y + closeR + Px(6f));
        ImGui.SetCursorScreenPos(closeC - new Vector2(closeR, closeR));
        var remove = ImGui.InvisibleButton("##yapGifRemove", new Vector2(closeR * 2f, closeR * 2f));
        HandOnHover();
        dl.AddCircleFilled(closeC, closeR,
            ImGui.GetColorU32(new Vector4(0f, 0f, 0f, ImGui.IsItemHovered() ? 0.85f : 0.65f)));
        IconDraw.AddCentered(dl, FontAwesomeIcon.Times, Px(11f), closeC, 0xFFFFFFFFu);

        if (state == GifLoadState.NeedsConsent)
        {
            ImGui.SetCursorScreenPos(tl);
            if (ImGui.InvisibleButton("##yapGifConsent", size))
            {
                _gifs.RequestConsent();
            }
            HandOnHover();
        }

        ImGui.SetCursorScreenPos(tl);
        ImGui.Dummy(size);
        if (remove)
        {
            _gif = null;
        }
    }

    /// <summary>A post with a poll needs its question as the post text and 2 to 4 different, non-blank choices.</summary>
    private bool PollReady()
    {
        if (YapTextParser.EffectiveLength(_text) == 0)
        {
            return false;
        }
        var choices = _pollChoices.ConvertAll(c => c.Trim());
        return choices.Count >= AetherLove.Shared.Polls.PollLimits.YapperMinOptions
            && choices.TrueForAll(c => c.Length > 0)
            && new HashSet<string>(choices, StringComparer.OrdinalIgnoreCase).Count == choices.Count;
    }

    /// <summary>The player's own poll: 2 to 4 choices and a length. The post text above is the question.</summary>
    private void DrawPollEditor(float pad, float winW)
    {
        var fieldW = winW - pad * 2f;
        ImGui.Dummy(new Vector2(0f, Px(8f)));
        if (YapTextParser.EffectiveLength(_text) == 0)
        {
            ImGui.SetCursorPosX(pad);
            ImGui.PushTextWrapPos(winW - pad);
            ImGui.TextColored(YapperTheme.MutedInk, Loc.T("os.yapper_poll_needs_text"));
            ImGui.PopTextWrapPos();
        }

        ImGui.PushStyleColor(ImGuiCol.FrameBg, YapperTheme.Surface);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, Px(10f));
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, Px(10f, 8f));
        var removeAt = -1;
        for (var i = 0; i < _pollChoices.Count; i++)
        {
            ImGui.SetCursorPosX(pad);
            var canRemove = _pollChoices.Count > AetherLove.Shared.Polls.PollLimits.YapperMinOptions;
            ImGui.SetNextItemWidth(canRemove ? fieldW - Px(40f) : fieldW);
            var choice = _pollChoices[i];
            if (ImGui.InputTextWithHint($"##yapPollChoice{i}", Loc.T("os.yapper_poll_choice", i + 1), ref choice,
                AetherLove.Shared.Polls.PollLimits.YapperOptionMaxLength))
            {
                _pollChoices[i] = choice;
            }
            if (canRemove)
            {
                ImGui.SameLine();
                if (YapperChrome.IconButton($"##yapPollDel{i}", FontAwesomeIcon.Times, ImGui.GetFrameHeight(), Px(12f), YapperTheme.MutedInk))
                {
                    removeAt = i;
                }
            }
        }
        ImGui.PopStyleVar(2);
        ImGui.PopStyleColor();
        if (removeAt >= 0)
        {
            _pollChoices.RemoveAt(removeAt);
        }
        if (_pollChoices.Count < AetherLove.Shared.Polls.PollLimits.YapperMaxOptions)
        {
            ImGui.SetCursorPosX(pad);
            if (YapperChrome.TextButton("##yapPollMore", Loc.T("os.yapper_poll_add_choice")))
            {
                _pollChoices.Add(string.Empty);
            }
        }

        ImGui.Dummy(new Vector2(0f, Px(6f)));
        ImGui.SetCursorPosX(pad);
        ImGui.TextColored(YapperTheme.MutedInk, Loc.T("os.yapper_poll_length"));
        ImGui.SetCursorPosX(pad);
        var dl = ImGui.GetWindowDrawList();
        var x = 0f;
        var pillH = ImGui.GetTextLineHeight() + Px(10f);
        foreach (var hours in AetherLove.Shared.Polls.PollLimits.YapperDurationChoices)
        {
            var label = Loc.T($"os.yapper_poll_hours_{hours}");
            var pillW = ImGui.CalcTextSize(label).X + Px(20f);
            if (x > 0f && x + pillW > fieldW)
            {
                x = 0f;
                ImGui.Dummy(new Vector2(0f, Px(2f)));
                ImGui.SetCursorPosX(pad);
            }
            else if (x > 0f)
            {
                ImGui.SameLine(pad + x);
            }
            var tl = ImGui.GetCursorScreenPos();
            var clicked = ImGui.InvisibleButton($"##yapPollHours{hours}", new Vector2(pillW, pillH));
            HandOnHover();
            var hovered = ImGui.IsItemHovered();
            var active = _pollHours == hours;
            dl.AddRectFilled(tl, tl + new Vector2(pillW, pillH),
                YapperTheme.U32(active ? YapperTheme.Accent : hovered ? YapperTheme.Wash : YapperTheme.Surface), pillH * 0.5f);
            dl.AddText(tl + new Vector2(Px(10f), Px(5f)), YapperTheme.U32(active ? YapperTheme.OnAccent : YapperTheme.Ink), label);
            if (clicked)
            {
                _pollHours = hours;
            }
            x += pillW + Px(6f);
        }

        ImGui.Dummy(new Vector2(0f, Px(6f)));
        ImGui.SetCursorPosX(pad);
        if (YapperChrome.TextButton("##yapPollRemove", Loc.T("os.yapper_poll_remove"), YapperText.Control, UiColors.Danger))
        {
            _pollOn = false;
            _pollChoices.Clear();
        }
    }

    /// <summary>A yap image keeps whatever shape the user gives it, so the crop is free-hand and starts as the
    /// whole picture; the popup is where the user can also rotate it.</summary>
    private static ImageCropRequest PickCrop() =>
        new(Loc.T("os.yapper_pick_image"), "Images{.png,.jpg,.jpeg,.webp}", Loc.T("common.adjust_picture"), 1f, 1, 1, FreeForm: true);

    /// <summary>Oversized picks are downscaled host-side before upload (the server re-encodes to fit
    /// 1920x1080 anyway), so a stack of raw screenshots can never blow past the hub message limit.</summary>
    private void AddImage(string path, Vector4? crop = null)
    {
        var effects = _caps?.Effects;
        if (effects is null)
        {
            AddPrepared(path, crop);
            return;
        }
        effects.PrepareUpload(path, 1920, 1080, (prepared, scale) =>
        {
            if (prepared is null)
            {
                _error = Loc.T("huberror.yap_image_invalid");
                return;
            }
            AddPrepared(prepared, crop is { } c ? c * scale : null);
        });
    }

    private void AddPrepared(string path, Vector4? crop)
    {
        try
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length > 0 && bytes.Length <= YapperLimits.MaxImageUploadBytes)
            {
                _prepared.Enqueue((path, bytes, crop));
                _error = null;
            }
            else
            {
                _error = Loc.T("huberror.yap_image_too_large");
            }
        }
        catch (Exception)
        {
            _error = Loc.T("huberror.yap_image_invalid");
        }
    }

    private void Submit()
    {
        _posting = true;
        _error = null;
        var mode = _mode;
        var target = _target;
        var text = _textField.Value(_text);
        var images = _images.Count == 0
            ? null
            : _images.ConvertAll(i => new AetherLove.Shared.Profile.PhotoUploadDto(
                Convert.ToBase64String(i.Bytes),
                (int)(i.Crop?.X ?? 0), (int)(i.Crop?.Y ?? 0), (int)(i.Crop?.Z ?? 0), (int)(i.Crop?.W ?? 0),
                false)).ToArray();
        var visibility = _followersOnly ? YapVisibility.FollowersOnly : YapVisibility.Everyone;
        var contentWarning = _contentWarning && _images.Count > 0;
        var gif = _gif is { } picked ? GifPicker.ToRef(picked) : null;
        var poll = _pollOn && mode == Mode.New
            ? new AetherLove.Shared.Polls.YapPollDraftDto(_pollChoices.ConvertAll(c => c.Trim()).ToArray(), _pollHours)
            : null;

        _ = Task.Run(async () =>
        {
            try
            {
                YapDto result;
                if (mode == Mode.Edit && target is not null)
                {
                    result = await _host.EditYapAsync(target.Id, text).ConfigureAwait(false);
                }
                else
                {
                    var req = mode switch
                    {
                        Mode.Reply => new YapCreateDto(YapKind.Reply, text, target!.Id, null, visibility, contentWarning,
                            images, Gif: gif),
                        Mode.Quote => new YapCreateDto(YapKind.Repost, text, null, target!.Id, visibility, contentWarning,
                            images, Gif: gif),
                        _ => new YapCreateDto(YapKind.Post, text, null, null, visibility, contentWarning, images,
                            _embedKind, _embedId, gif, poll),
                    };
                    result = await _host.CreateYapAsync(req).ConfigureAwait(false);
                }
                _store.Upsert(result);
                _posted(result);
            }
            catch (Exception ex)
            {
                _error = AetherLove.Services.HubErrorText.Localize(ex);
            }
            finally
            {
                _posting = false;
            }
        });
    }
}
