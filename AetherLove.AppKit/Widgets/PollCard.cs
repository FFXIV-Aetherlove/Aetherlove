using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using AetherLove.Services;
using AetherLove.Services.Localization;
using AetherLove.Shared.Polls;
using AetherLove.UI;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace AetherLove.Widgets;

public enum PollCardMode
{
    /// <summary>Inside the Polls app, under a question the screen draws itself.</summary>
    Full,

    /// <summary>Inside a Yapper post: framed, with its own header for a community poll.</summary>
    Embed,
}

/// <summary>What the player did on the card this frame. The caller runs the hub call; the card only draws.</summary>
public readonly record struct PollCardResult(Guid[]? VotePicks, bool OpenInApp);

/// <summary>The one poll card, drawn by the Polls app and by Yapper for both player polls and shared community
/// polls, so a vote looks and behaves the same everywhere. One instance per poll on screen: it keeps the
/// player's unsent picks and whether they are changing a vote.</summary>
public sealed class PollCard
{
    private readonly HashSet<Guid> _picked = new();
    private Guid _pollId;
    private bool _changing;

    /// <summary>Draws the card at the cursor, <paramref name="x"/> in window-local space.</summary>
    public PollCardResult Draw(PollDto poll, float x, float width, PollCardMode mode, bool busy, string? error = null)
    {
        if (poll.Id != _pollId)
        {
            _pollId = poll.Id;
            _picked.Clear();
            _changing = false;
        }

        var t = ThemeService.Current;
        var dl = ImGui.GetWindowDrawList();
        var embed = mode == PollCardMode.Embed;
        var pad = embed ? Px(12f) : 0f;
        var innerW = width - pad * 2f;
        var open = poll.State == PollState.Open;
        var choosing = open && (!poll.HasVoted || _changing);
        var showCounts = !choosing && poll.Options.All(o => o.Votes is not null);
        var result = new PollCardResult(null, false);

        ImGui.Dummy(new Vector2(0f, embed ? Px(6f) : 0f));
        ImGui.SetCursorPosX(x);
        var frameTl = ImGui.GetCursorScreenPos();
        if (embed)
        {
            BeginFrame(dl);
        }
        ImGui.Dummy(new Vector2(0f, pad));

        if (embed && poll.Source == PollSource.Community)
        {
            result = result with { OpenInApp = DrawCommunityHeader(dl, t, poll.Id, x + pad, innerW) };
            var question = PollLanguage.Text(poll.Question);
            using (UiFonts.H3?.Push())
            {
                DrawWrappedLine(dl, question, x + pad, innerW, 0xFFFFFFFFu);
            }
            ImGui.Dummy(new Vector2(0f, Px(4f)));
        }

        if (choosing)
        {
            var hint = poll.MaxPicks > 1 ? Loc.T("os.polls_pick_up_to", poll.MaxPicks) : Loc.T("os.polls_pick_one");
            DrawWrappedLine(dl, hint, x + pad, innerW, ImGui.GetColorU32(UiColors.Subtle));
            ImGui.Dummy(new Vector2(0f, Px(2f)));
        }

        var total = Math.Max(1, poll.TotalVoters ?? 0);
        foreach (var option in poll.Options)
        {
            var clicked = DrawOptionRow(dl, t, poll, option, x + pad, innerW, choosing, showCounts, total, busy);
            if (clicked)
            {
                Toggle(poll, option.Id);
            }
        }

        ImGui.Dummy(new Vector2(0f, Px(2f)));
        DrawWrappedLine(dl, StatusLine(poll, showCounts), x + pad, innerW, ImGui.GetColorU32(UiColors.Muted));
        if (poll.HasVoted && !choosing && poll.ResultsHidden && poll.State != PollState.Ended)
        {
            DrawWrappedLine(dl, Loc.T("os.polls_results_later"), x + pad, innerW, ImGui.GetColorU32(UiColors.Subtle));
        }
        if (error is not null)
        {
            DrawWrappedLine(dl, error, x + pad, innerW, ImGui.GetColorU32(UiColors.Danger));
        }

        if (open)
        {
            var picks = DrawButtons(t, poll, x + pad, innerW, choosing, busy);
            if (picks is not null)
            {
                result = result with { VotePicks = picks };
            }
        }

        if (embed && poll.Source == PollSource.Community && poll.CommentsEnabled && open)
        {
            DrawWrappedLine(dl, Loc.T("os.polls_comment_in_app"), x + pad, innerW, ImGui.GetColorU32(UiColors.Subtle));
        }

        ImGui.Dummy(new Vector2(0f, pad));
        if (embed)
        {
            EndFrame(dl, t, frameTl, width);
        }
        return result;
    }

    /// <summary>Called after the vote the card asked for succeeded, so it leaves the change-vote mode.</summary>
    public void VoteSent()
    {
        _changing = false;
        _picked.Clear();
    }

    private void Toggle(PollDto poll, Guid optionId)
    {
        if (poll.MaxPicks <= 1)
        {
            _picked.Clear();
            _picked.Add(optionId);
            return;
        }
        if (!_picked.Remove(optionId) && _picked.Count < poll.MaxPicks)
        {
            _picked.Add(optionId);
        }
    }

    private bool DrawOptionRow(ImDrawListPtr dl, ThemeDefinition t, PollDto poll, PollOptionDto option,
        float x, float w, bool choosing, bool showCounts, int total, bool busy)
    {
        var text = PollLanguage.Text(option.Text);
        var markW = Px(22f);
        var pctW = showCounts ? ImGui.CalcTextSize("100%").X + Px(10f) : 0f;
        var textW = MathF.Max(Px(40f), w - markW - pctW - Px(12f));
        var textH = ImGui.CalcTextSize(text, false, textW).Y;
        var rowH = MathF.Max(Px(34f), textH + Px(16f));

        ImGui.SetCursorPosX(x);
        var tl = ImGui.GetCursorScreenPos();
        var br = tl + new Vector2(w, rowH);
        var mine = poll.MyPicks.Contains(option.Id);
        var selected = choosing ? _picked.Contains(option.Id) : mine;

        var clicked = false;
        var hovered = false;
        if (choosing && !busy)
        {
            clicked = ImGui.InvisibleButton($"##pollOpt{poll.Id:N}{option.Id:N}", new Vector2(w, rowH));
            HandOnHover();
            hovered = ImGui.IsItemHovered();
        }
        else
        {
            ImGui.Dummy(new Vector2(w, rowH));
        }

        var rounding = Px(9f);
        dl.AddRectFilled(tl, br, OsDrawShared.White(hovered ? 0.09f : 0.05f), rounding);
        if (showCounts && option.Votes is { } votes)
        {
            var share = votes / (float)total;
            if (share > 0f)
            {
                var fillW = MathF.Max(rounding * 2f, w * share);
                var fillCol = mine ? t.Accent with { W = 0.42f } : new Vector4(1f, 1f, 1f, 0.12f);
                dl.AddRectFilled(tl, new Vector2(tl.X + fillW, br.Y), ImGui.GetColorU32(fillCol), rounding);
            }
            var pct = (share * 100f).ToString("0", CultureInfo.InvariantCulture) + "%";
            var pctSize = ImGui.CalcTextSize(pct);
            dl.AddText(new Vector2(br.X - Px(10f) - pctSize.X, tl.Y + (rowH - pctSize.Y) * 0.5f),
                ImGui.GetColorU32(mine ? t.AccentLight : UiColors.Body), pct);
        }
        if (selected)
        {
            dl.AddRect(tl, br, ImGui.GetColorU32(t.Accent with { W = 0.85f }), rounding, ImDrawFlags.None, Px(1.5f));
        }

        var markCenter = new Vector2(tl.X + Px(14f), tl.Y + rowH * 0.5f);
        if (choosing)
        {
            var r = Px(6.5f);
            var markCol = ImGui.GetColorU32(selected ? t.Accent : new Vector4(1f, 1f, 1f, 0.45f));
            if (poll.MaxPicks > 1)
            {
                var half = new Vector2(r, r);
                dl.AddRect(markCenter - half, markCenter + half, markCol, Px(3f), ImDrawFlags.None, Px(1.5f));
                if (selected)
                {
                    dl.AddRectFilled(markCenter - half * 0.55f, markCenter + half * 0.55f, markCol, Px(2f));
                }
            }
            else
            {
                dl.AddCircle(markCenter, r, markCol, 0, Px(1.5f));
                if (selected)
                {
                    dl.AddCircleFilled(markCenter, r * 0.55f, markCol);
                }
            }
        }
        else if (mine)
        {
            IconDraw.AddCentered(dl, FontAwesomeIcon.Check, Px(11f), markCenter, ImGui.GetColorU32(t.AccentLight));
        }

        dl.AddText(ImGui.GetFont(), ImGui.GetFontSize(), new Vector2(tl.X + markW + Px(4f), tl.Y + (rowH - textH) * 0.5f),
            0xFFFFFFFFu, text, textW);
        ImGui.Dummy(new Vector2(0f, Px(4f)));
        return clicked;
    }

    private Guid[]? DrawButtons(ThemeDefinition t, PollDto poll, float x, float w, bool choosing, bool busy)
    {
        ImGui.Dummy(new Vector2(0f, Px(4f)));
        ImGui.SetCursorPosX(x);
        var h = Px(30f);
        var bw = MathF.Min(Px(140f), (w - Px(8f)) * 0.5f);
        Guid[]? picks = null;

        if (choosing)
        {
            var canVote = !busy && _picked.Count > 0;
            PushThemeButton(t);
            ImGui.BeginDisabled(!canVote);
            if (Button($"{Loc.T(busy ? "os.polls_sending" : "os.polls_vote")}##pollVote{poll.Id:N}", new Vector2(bw, h)))
            {
                picks = _picked.ToArray();
            }
            ImGui.EndDisabled();
            PopThemeButton();
            if (_changing)
            {
                ImGui.SameLine();
                if (Button($"{Loc.T("os.polls_cancel")}##pollCancel{poll.Id:N}", new Vector2(bw, h)))
                {
                    _changing = false;
                    _picked.Clear();
                }
            }
        }
        else if (poll.HasVoted)
        {
            if (Button($"{Loc.T("os.polls_change_vote")}##pollChange{poll.Id:N}", new Vector2(bw, h)))
            {
                _changing = true;
                _picked.Clear();
                foreach (var id in poll.MyPicks)
                {
                    _picked.Add(id);
                }
            }
        }
        return picks;
    }

    private static bool DrawCommunityHeader(ImDrawListPtr dl, ThemeDefinition t, Guid pollId, float x, float w)
    {
        ImGui.SetCursorPosX(x);
        var tl = ImGui.GetCursorScreenPos();
        var lineH = ImGui.GetTextLineHeight();
        IconDraw.AddCentered(dl, FontAwesomeIcon.Poll, Px(12f), tl + new Vector2(Px(7f), lineH * 0.5f), ImGui.GetColorU32(t.AccentLight));
        dl.AddText(tl + new Vector2(Px(18f), 0f), ImGui.GetColorU32(t.AccentLight), Loc.T("os.polls_community"));

        var link = Loc.T("os.polls_open_in_app");
        var linkW = ImGui.CalcTextSize(link).X;
        ImGui.SetCursorScreenPos(new Vector2(tl.X + w - linkW, tl.Y));
        var clicked = ImGui.InvisibleButton($"##pollOpenInApp{pollId:N}", new Vector2(linkW, lineH));
        HandOnHover();
        var hovered = ImGui.IsItemHovered();
        dl.AddText(new Vector2(tl.X + w - linkW, tl.Y), ImGui.GetColorU32(hovered ? t.AccentLight : UiColors.Subtle), link);
        ImGui.SetCursorScreenPos(new Vector2(tl.X, tl.Y + lineH + Px(6f)));
        return clicked;
    }

    private static string StatusLine(PollDto poll, bool showCounts)
    {
        var parts = new List<string>();
        if (showCounts && poll.TotalVoters is { } voters)
        {
            parts.Add(voters == 1 ? Loc.T("os.polls_votes_one") : Loc.T("os.polls_votes", voters));
        }
        switch (poll.State)
        {
            case PollState.Ended:
                parts.Add(Loc.T("os.polls_final"));
                break;
            case PollState.Locked:
                parts.Add(Loc.T("os.polls_locked"));
                break;
            case PollState.Scheduled when poll.StartsAtUtc is { } start:
                parts.Add(Loc.T("os.polls_opens_on", LanguageProvider.FormatDate(start.ToLocalTime().Date, "d MMM")));
                break;
            case PollState.Open when poll.EndsAtUtc is { } end:
                parts.Add(TimeLeft(end - poll.ServerNowUtc));
                break;
        }
        return string.Join("  ·  ", parts);
    }

    /// <summary>Time left until a poll ends, anchored to the server clock so a wrong system clock cannot move it.</summary>
    public static string TimeLeft(TimeSpan left)
    {
        if (left.TotalDays >= 1)
        {
            var days = (int)Math.Floor(left.TotalDays);
            return days == 1 ? Loc.T("os.polls_left_day") : Loc.T("os.polls_left_days", days);
        }
        if (left.TotalHours >= 1)
        {
            var hours = (int)Math.Floor(left.TotalHours);
            return hours == 1 ? Loc.T("os.polls_left_hour") : Loc.T("os.polls_left_hours", hours);
        }
        return Loc.T("os.polls_left_soon");
    }

    private static void DrawWrappedLine(ImDrawListPtr dl, string text, float x, float w, uint col)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }
        ImGui.SetCursorPosX(x);
        var tl = ImGui.GetCursorScreenPos();
        var h = ImGui.CalcTextSize(text, false, w).Y;
        dl.AddText(ImGui.GetFont(), ImGui.GetFontSize(), tl, col, text, w);
        ImGui.Dummy(new Vector2(w, h));
    }

    /// <summary>Splits the draw list so the frame can be painted under content whose height is only known once
    /// the content is drawn.</summary>
    private static void BeginFrame(ImDrawListPtr dl)
    {
        dl.ChannelsSplit(2);
        dl.ChannelsSetCurrent(1);
    }

    private static void EndFrame(ImDrawListPtr dl, ThemeDefinition t, Vector2 tl, float width)
    {
        var br = new Vector2(tl.X + width, ImGui.GetCursorScreenPos().Y);
        dl.ChannelsSetCurrent(0);
        dl.AddRectFilled(tl, br, OsDrawShared.White(0.04f), Px(12f));
        dl.AddRect(tl, br, ImGui.GetColorU32(t.Accent with { W = 0.45f }), Px(12f), ImDrawFlags.None, Px(1.2f));
        dl.ChannelsMerge();
    }
}
