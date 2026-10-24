using System;
using System.Numerics;
using System.Threading.Tasks;
using AetherLove;
using AetherLove.Services;
using AetherLove.Services.Localization;
using AetherLove.Shared.Polls;
using AetherLove.UI;
using AetherLove.Widgets;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace AetherOS.Apps.News;

/// <summary>The poll inside a poll announcement: the description, the team's outcome note once the poll has
/// ended, the shared poll card with vote and change vote, the privacy line and the private comment box. Hub
/// results land in volatile fields and are drained on the draw thread.</summary>
internal sealed class NewsPollSection(INewsHost host)
{
    private readonly PollCard _card = new();

    private volatile PollDto? _poll;
    private volatile bool _loading;
    private volatile bool _missing;
    private Guid _pollId;

    private volatile bool _voting;
    private volatile bool _voteLanded;
    private volatile string? _voteError;

    private string _commentDraft = string.Empty;
    private Guid _commentSeededFor;
    private volatile bool _commentSaving;
    private volatile bool _commentSaved;
    private volatile string? _commentError;

    public PollDto? Poll => _poll;

    /// <summary>Starts loading the poll an announcement carries. Safe to call from a hub continuation.</summary>
    public void Load(Guid pollId)
    {
        if (_pollId != pollId)
        {
            _poll = null;
            _commentSeededFor = Guid.Empty;
        }
        _pollId = pollId;
        _missing = false;
        _loading = true;
        _voteError = null;
        _commentError = null;
        _commentSaved = false;
        _ = Task.Run(async () =>
        {
            try
            {
                var poll = await host.GetPollAsync(pollId).ConfigureAwait(false);
                if (_pollId == pollId)
                {
                    _poll = poll;
                    _missing = poll is null;
                }
            }
            catch (Exception ex)
            {
                UiHost.Log.Warning(ex, "[NewsPollSection] Poll fetch failed.");
                _missing = _poll is null;
            }
            finally
            {
                _loading = false;
            }
        });
    }

    public void Reset()
    {
        _pollId = Guid.Empty;
        _poll = null;
        _missing = false;
        _loading = false;
    }

    public void Draw(float x, float contentW)
    {
        if (_voteLanded)
        {
            _voteLanded = false;
            _card.VoteSent();
        }
        var poll = _poll;
        if (poll is null)
        {
            if (_loading)
            {
                LoadingIndicator.Draw();
            }
            else if (_missing)
            {
                ImGui.SetCursorPosX(x);
                ImGui.PushTextWrapPos(x + contentW);
                ImGui.TextColored(UiColors.Body, Loc.T("os.polls_unavailable"));
                ImGui.PopTextWrapPos();
            }
            return;
        }

        var t = ThemeService.Current;
        if (poll.Description is { } description)
        {
            ImGui.SetCursorPosX(x);
            ImGui.PushTextWrapPos(x + contentW);
            ImGui.TextColored(UiColors.Body, PollLanguage.Text(description));
            ImGui.PopTextWrapPos();
            ImGui.Dummy(new Vector2(1f, Px(8f)));
        }
        if (poll.State == PollState.Ended && poll.Outcome is { } outcome)
        {
            DrawOutcome(t, PollLanguage.Text(outcome), x, contentW);
        }

        var result = _card.Draw(poll, x, contentW, PollCardMode.Full, _voting, _voteError);
        if (result.VotePicks is { } picks)
        {
            StartVote(poll.Id, picks);
        }

        ImGui.Dummy(new Vector2(1f, Px(6f)));
        ImGui.SetCursorPosX(x);
        ImGui.PushTextWrapPos(x + contentW);
        IconLine(FontAwesomeIcon.Lock, Loc.T("os.polls_private"));
        ImGui.PopTextWrapPos();

        if (poll.CommentsEnabled)
        {
            DrawComment(t, poll, x, contentW);
        }
    }

    private void StartVote(Guid pollId, Guid[] picks)
    {
        if (_voting)
        {
            return;
        }
        _voting = true;
        _voteError = null;
        _ = Task.Run(async () =>
        {
            try
            {
                var poll = await host.VotePollAsync(pollId, picks).ConfigureAwait(false);
                if (_pollId == pollId)
                {
                    _poll = poll;
                }
                _voteLanded = true;
            }
            catch (Exception ex)
            {
                UiHost.Log.Warning(ex, "[NewsPollSection] Vote failed.");
                _voteError = HubErrorText.Localize(ex);
                await RefreshQuietlyAsync(pollId).ConfigureAwait(false);
            }
            finally
            {
                _voting = false;
            }
        });
    }

    private async Task RefreshQuietlyAsync(Guid pollId)
    {
        try
        {
            var poll = await host.GetPollAsync(pollId).ConfigureAwait(false);
            if (_pollId == pollId && poll is not null)
            {
                _poll = poll;
            }
        }
        catch (Exception)
        {
        }
    }

    private void StartSaveComment(Guid pollId, string text)
    {
        _commentSaving = true;
        _commentSaved = false;
        _commentError = null;
        _ = Task.Run(async () =>
        {
            try
            {
                var poll = await host.SetPollCommentAsync(pollId, string.IsNullOrWhiteSpace(text) ? null : text).ConfigureAwait(false);
                if (_pollId == pollId)
                {
                    _poll = poll;
                }
                _commentSaved = true;
            }
            catch (Exception ex)
            {
                UiHost.Log.Warning(ex, "[NewsPollSection] Comment save failed.");
                _commentError = HubErrorText.Localize(ex);
            }
            finally
            {
                _commentSaving = false;
            }
        });
    }

    private static void IconLine(FontAwesomeIcon icon, string text)
    {
        var dl = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        IconDraw.AddCentered(dl, icon, Px(10f), pos + new Vector2(Px(6f), ImGui.GetTextLineHeight() * 0.5f),
            ImGui.GetColorU32(UiColors.Subtle));
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Px(16f));
        ImGui.TextColored(UiColors.Subtle, text);
    }

    private static void DrawOutcome(ThemeDefinition t, string text, float x, float contentW)
    {
        var dl = ImGui.GetWindowDrawList();
        ImGui.SetCursorPosX(x);
        var tl = ImGui.GetCursorScreenPos();
        var innerW = contentW - Px(24f);
        var lineH = ImGui.GetTextLineHeight();
        var bodyH = ImGui.CalcTextSize(text, false, innerW).Y;
        var h = Px(12f) + lineH + Px(6f) + bodyH + Px(12f);
        var br = tl + new Vector2(contentW, h);
        dl.AddRectFilled(tl, br, ImGui.GetColorU32(t.Accent with { W = 0.14f }), Px(12f));
        dl.AddRect(tl, br, ImGui.GetColorU32(t.Accent with { W = 0.55f }), Px(12f), ImDrawFlags.None, Px(1.2f));
        IconDraw.AddCentered(dl, FontAwesomeIcon.Bullhorn, Px(11f), tl + new Vector2(Px(19f), Px(12f) + lineH * 0.5f),
            ImGui.GetColorU32(t.AccentLight));
        dl.AddText(tl + new Vector2(Px(30f), Px(12f)), ImGui.GetColorU32(t.AccentLight), Loc.T("os.polls_outcome_title"));
        dl.AddText(ImGui.GetFont(), ImGui.GetFontSize(), tl + new Vector2(Px(12f), Px(12f) + lineH + Px(6f)),
            ImGui.GetColorU32(UiColors.Body), text, innerW);
        ImGui.Dummy(new Vector2(contentW, h));
        ImGui.Dummy(new Vector2(1f, Px(8f)));
    }

    private void DrawComment(ThemeDefinition t, PollDto poll, float x, float contentW)
    {
        if (_commentSeededFor != poll.Id)
        {
            _commentSeededFor = poll.Id;
            _commentDraft = poll.MyComment ?? string.Empty;
        }
        var editable = poll.State == PollState.Open;

        ImGui.Dummy(new Vector2(1f, Px(10f)));
        ImGui.SetCursorPosX(x);
        using (UiFonts.H3?.Push())
        {
            ImGui.TextColored(t.AccentLight, Loc.T("os.polls_comment_title"));
        }
        ImGui.SetCursorPosX(x);
        ImGui.PushTextWrapPos(x + contentW);
        ImGui.TextColored(UiColors.Subtle, Loc.T(editable ? "os.polls_comment_help" : "os.polls_comment_closed"));
        ImGui.PopTextWrapPos();

        if (!editable)
        {
            if (!string.IsNullOrEmpty(poll.MyComment))
            {
                ImGui.SetCursorPosX(x);
                ImGui.PushTextWrapPos(x + contentW);
                ImGui.TextColored(UiColors.Body, poll.MyComment);
                ImGui.PopTextWrapPos();
            }
            return;
        }

        ImGui.SetCursorPosX(x);
        if (InputTextMultilineWithPaste("##newsPollComment", ref _commentDraft, PollLimits.CommentMaxLength,
            new Vector2(contentW, Px(84f))))
        {
            _commentSaved = false;
        }
        ImGui.SetCursorPosX(x);
        var saving = _commentSaving;
        var changed = !string.Equals(_commentDraft.Trim(), poll.MyComment ?? string.Empty, StringComparison.Ordinal);
        var canSave = !saving && changed;
        PushThemeButton(t);
        ImGui.BeginDisabled(!canSave);
        if (Button($"{Loc.T("os.polls_comment_save")}##newsPollCommentSave", new Vector2(Px(140f), Px(28f))))
        {
            StartSaveComment(poll.Id, _commentDraft.Trim());
        }
        ImGui.EndDisabled();
        PopThemeButton();
        ImGui.SameLine();
        var counter = $"{_commentDraft.Length}/{PollLimits.CommentMaxLength}";
        ImGui.SetCursorPosX(x + contentW - ImGui.CalcTextSize(counter).X);
        ImGui.TextColored(UiColors.Muted, counter);
        if (_commentSaved && !changed)
        {
            ImGui.SetCursorPosX(x);
            ImGui.TextColored(UiColors.SuccessSoft, Loc.T("os.polls_comment_saved"));
        }
        if (_commentError is { } error)
        {
            ImGui.SetCursorPosX(x);
            ImGui.PushTextWrapPos(x + contentW);
            ImGui.TextColored(UiColors.Danger, error);
            ImGui.PopTextWrapPos();
        }
    }
}
