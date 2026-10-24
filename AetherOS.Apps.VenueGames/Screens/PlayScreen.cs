using System;
using System.Collections.Generic;
using System.Numerics;
using AetherLove.Services;
using AetherLove.Shared.VenueGames;
using AetherLove.UI;
using AetherOS.Apps.VenueGames.Engine;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace AetherOS.Apps.VenueGames.Screens;

/// <summary>A running or finished game. One card says whose turn it is and offers the one thing to do next:
/// roll on your own turn, tell the player whose turn it is, or start and stop a round. Hand entry and ending the
/// game sit under "More".</summary>
internal sealed class PlayScreen
{
    private const double RollPendingSeconds = 3.0;
    private const int LatestShown = 4;
    private const int LogShown = 40;

    /// <summary>Space under the hand entry so its player list opens downward even when scrolled to the end.</summary>
    private const float BottomRoom = 140f;

    private readonly IVenueGamesHost _host;
    private readonly ChatPoster _poster;
    private readonly Action<Table> _leave;
    private readonly Action<Table, VenueGameEventKind> _report;
    private int _manualPlayer;
    private int _manualValue = 1;
    private double _rollPendingUntil;
    private Player? _lastCurrent;
    private int _lastPhase;
    private bool _showMore;
    private bool _showFullLog;

    internal PlayScreen(IVenueGamesHost host, ChatPoster poster, Action<Table> leave,
                        Action<Table, VenueGameEventKind> report)
    {
        _host = host;
        _poster = poster;
        _leave = leave;
        _report = report;
    }

    internal void OnSelfRoll()
    {
        _rollPendingUntil = 0;
    }

    internal void Draw(OsAppContext ctx, Table table)
    {
        var game = table.Game;
        var phase = game.Running ? 1 : 2;
        if (phase != _lastPhase)
        {
            _lastPhase = phase;
            _showMore = false;
            _showFullLog = false;
            ImGui.SetScrollY(0f);
        }

        var width = ImGui.GetWindowSize().X - ctx.Px(VgUi.PadX) * 2f;
        ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
        if (game.Running)
        {
            DrawTurnCard(ctx, table, width);
        }
        else
        {
            DrawResult(ctx, table, width);
        }
        DrawPlayers(ctx, table, width);
        DrawLatest(ctx, table, width);
        if (game.Running)
        {
            DrawMore(ctx, table, width);
        }
        ImGui.Dummy(new Vector2(0f, ctx.Px(BottomRoom)));
    }

    private void DrawTurnCard(OsAppContext ctx, Table table, float width)
    {
        var game = table.Game;
        var me = _host.LocalPlayerName is { } name ? table.Find(name) : null;
        var current = game.Current;
        var canRoll = me is not null ? game.IsUp(me) : game.AcceptsNewPlayers && _host.LocalPlayerName is not null;

        VgUi.Card(ctx, width, w =>
        {
            if (table.Notice is { } notice)
            {
                using (ctx.HeadingFont?.Push())
                {
                    VgUi.Wrapped(ctx, notice, UiColors.Danger, w);
                }
                ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
            }
            game.DrawBoard(ctx, w);
            ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));

            using (ctx.HeadingFont?.Push())
            {
                VgUi.Wrapped(ctx, TurnLine(game, current, me), VgArt.Accent, w);
            }
            VgUi.Wrapped(ctx, game.Prompt, VgArt.Hint, w);
            ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));

            if (current is not null && game.NeedsCall(current) && (current == me || !table.IsFollower))
            {
                DrawCalls(ctx, table, current, current == me, w);
            }

            if (canRoll)
            {
                var pending = ImGui.GetTime() < _rollPendingUntil;
                var mustCall = me is not null && game.NeedsCall(me);
                var label = pending ? "Rolling..." : mustCall ? "Pick your call first" : $"Roll 1-{game.RollMax}";
                if (pending || mustCall)
                {
                    VgUi.Wrapped(ctx, label, VgArt.Hint, w);
                }
                if (VgActionButton.Draw(ctx, VgAction.Roll, $"{label}##vgRoll", w, enabled: _poster.CanPost && !pending && !mustCall))
                {
                    _host.Roll(game.RollMax, game.RollsInParty);
                    _report(table, VenueGameEventKind.RollSent);
                    _rollPendingUntil = ImGui.GetTime() + RollPendingSeconds;
                }
            }

            if (table.FollowedHost is { } host)
            {
                VgUi.Wrapped(ctx, $"{host} runs this game. Your app follows along.", VgArt.Hint, w);
            }
            else if (game.GroupRounds)
            {
                DrawRoundButtons(ctx, table, w);
            }
            else if (current is not null && current != me)
            {
                if (VgActionButton.Draw(ctx, VgAction.Tell, $"Tell {current.Name}##vgTell", w, enabled: _poster.CanPost))
                {
                    _poster.ToPlayer(current, game.ChatLine(table.Notice ?? game.Prompt));
                    _report(table, VenueGameEventKind.TellSent);
                }
            }
            if (!_poster.CanPost)
            {
                VgUi.Text(ctx, VgArt.Hint, "Posting and rolling only work in the game.");
            }
        }, VgArt.MutedAccent with { W = 0.45f });
    }

    private static string TurnLine(VenueGame game, Player? current, Player? me)
    {
        if (game.GroupRounds)
        {
            return game.RoundOpen ? "Everyone rolls" : $"Round {game.Round} is ready";
        }
        return current is null ? "" : current == me ? "Your turn" : $"{current.Name}'s turn";
    }

    /// <summary>Start and Stop for a game played in rounds. Each click also posts the matching line, so players
    /// and followers see the round open and close.</summary>
    private void DrawRoundButtons(OsAppContext ctx, Table table, float w)
    {
        var game = table.Game;
        if (game.CanCloseRound)
        {
            if (VgActionButton.Draw(ctx, VgAction.StopRound, $"Stop round {game.Round}##vgStop", w))
            {
                var round = game.Round;
                game.CloseRound();
                _poster.ToTable(table, game.ChatLine($"Round {round} is closed."));
                _report(table, VenueGameEventKind.RoundClosed);
            }
            VgUi.Text(ctx, VgArt.Hint, "Stop ends the round. Anyone without a roll is out.");
        }
        else if (game.CanOpenRound)
        {
            if (VgActionButton.Draw(ctx, VgAction.Start, $"Start round {game.Round}##vgStartRound", w))
            {
                game.OpenRound();
                _poster.ToTable(table, game.ChatLine(game.Prompt));
                _report(table, VenueGameEventKind.RoundOpened);
            }
        }
    }

    /// <summary>The call buttons: the player's own call, or the host setting a call a player said out loud. Each
    /// click posts the call, so the host's app and every follower learn it.</summary>
    private void DrawCalls(OsAppContext ctx, Table table, Player current, bool mine, float w)
    {
        var game = table.Game;
        if (game.CallOptions is not { } calls)
        {
            return;
        }
        VgUi.Wrapped(ctx, mine ? "Your call:" : $"What did {current.Name} call?", VgArt.Hint, w);
        var gap = ctx.Px(6f);
        var columns = Math.Min(2, calls.Count);
        var bw = (w - gap * (columns - 1)) / columns;
        var start = ImGui.GetCursorScreenPos();
        var rowY = start.Y;
        var rowHeight = 0f;
        for (var i = 0; i < calls.Count; i++)
        {
            var column = i % columns;
            if (i > 0 && column == 0)
            {
                rowY += rowHeight + gap;
                rowHeight = 0f;
            }
            var lastAlone = calls.Count % columns == 1 && i == calls.Count - 1;
            var x = lastAlone ? (w - bw) * 0.5f : column * (bw + gap);
            ImGui.SetCursorScreenPos(new Vector2(start.X + x, rowY));
            if (VgUi.CallButton(ctx, $"##vgCall{i}", calls[i], bw) && game.TrySetCall(current, calls[i]))
            {
                _poster.ToTable(table, game.CallLine(current, calls[i]));
                _report(table, VenueGameEventKind.CallSet);
            }
            rowHeight = MathF.Max(rowHeight, ImGui.GetItemRectSize().Y);
        }
        ImGui.SetCursorScreenPos(new Vector2(start.X, rowY + rowHeight));
        ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
    }

    private void DrawResult(OsAppContext ctx, Table table, float width)
    {
        var game = table.Game;
        var (headline, celebrate) = ResultPresentation(table);
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        VgArt.ResultBanner(ctx, width, celebrate);
        ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
        VgUi.Card(ctx, width, w =>
        {
            using (ctx.TitleFont?.Push())
            {
                VgUi.Wrapped(ctx, headline, celebrate ? UiColors.SparkGold : VgArt.Body, w);
            }
            ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
            VgUi.Wrapped(ctx, game.Outcome ?? "The host ended the game.", VgArt.Body, w);
        }, celebrate ? UiColors.SparkGold with { W = 0.5f } : VgArt.MutedAccent);

        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (table.IsFollower)
        {
            if (VgActionButton.Draw(ctx, VgAction.Leave, "Leave##vgLeaveDone", width))
            {
                _leave(table);
            }
            return;
        }
        if (VgActionButton.Draw(ctx, VgAction.PostResult, "Post the result", width, enabled: _poster.CanPost && game.Outcome is not null))
        {
            _poster.ToTable(table, game.ResultLine);
            _report(table, VenueGameEventKind.ResultPosted);
        }
        var gap = ctx.Px(8f);
        var half = (width - gap) * 0.5f;
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (VgUi.Button(ctx, "Play again", half))
        {
            game.Reset();
            table.SetupStep = 1;
            _report(table, VenueGameEventKind.PlayAgain);
        }
        ImGui.SameLine(0f, gap);
        if (VgUi.Button(ctx, "Change the setup", half))
        {
            game.Reset();
            table.SetupStep = 0;
        }
    }

    /// <summary>A player in someone else's game sees their own result; the host (and a watcher) sees who won,
    /// even when the host is the winner.</summary>
    private (string Headline, bool Celebrate) ResultPresentation(Table table)
    {
        var game = table.Game;
        var winners = game.Winners;
        var me = _host.LocalPlayerName is { } name ? table.Find(name) : null;
        if (table.IsFollower && me is not null)
        {
            foreach (var w in winners)
            {
                if (w == me)
                {
                    return ("You won", true);
                }
            }
            return ("You lost", false);
        }
        if (winners.Count == 0)
        {
            return (game.AgainstHouse ? "Winner: the house" : "No winner", false);
        }
        var names = new List<string>();
        foreach (var w in winners)
        {
            names.Add(w.Name);
        }
        return (winners.Count == 1 ? $"Winner: {names[0]}" : $"Winners: {string.Join(", ", names)}", true);
    }

    private static void DrawPlayers(OsAppContext ctx, Table table, float width)
    {
        var game = table.Game;
        VgUi.Section(ctx, $"Players ({table.Players.Count})");
        if (table.Players.Count == 0)
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            VgUi.Text(ctx, VgArt.Hint, "Nobody has rolled yet.");
            return;
        }
        var dl = ImGui.GetWindowDrawList();
        for (var i = 0; i < table.Players.Count; i++)
        {
            var p = table.Players[i];
            var status = UiText.T(ctx, game.PlayerStatus(p));
            var contentW = width - ctx.Px(44f);
            var statusW = ImGui.CalcTextSize(status).X;
            var nameW = ImGui.CalcTextSize(p.Name).X;
            var stacked = nameW + statusW + ctx.Px(12f) > contentW;
            var nameSize = ImGui.CalcTextSize(p.Name, false, stacked ? contentW : MathF.Max(1f, contentW - statusW - ctx.Px(12f)));
            var statusSize = ImGui.CalcTextSize(status, false, contentW);
            var rowH = MathF.Max(ctx.Px(38f), nameSize.Y + ctx.Px(16f) +
                (stacked && status.Length > 0 ? statusSize.Y + ctx.Px(4f) : 0f));
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            var tl = ImGui.GetCursorScreenPos();
            var br = tl + new Vector2(width, rowH);
            var up = game.IsUp(p);
            VgArt.Panel(ctx, tl, br - tl, highlighted: up);

            var textY = tl.Y + ctx.Px(8f);
            dl.AddText(new Vector2(tl.X + ctx.Px(10f), textY), ImGui.GetColorU32(VgArt.Hint), $"{i + 1}");
            dl.AddText(ImGui.GetFont(), ImGui.GetFontSize(), new Vector2(tl.X + ctx.Px(32f), textY),
                ImGui.GetColorU32(p.Out ? VgArt.Hint : VgArt.Body), p.Name, contentW);
            if (status.Length > 0)
            {
                var statusAt = stacked
                    ? new Vector2(tl.X + ctx.Px(32f), textY + nameSize.Y + ctx.Px(4f))
                    : new Vector2(br.X - ctx.Px(12f) - statusW, textY);
                dl.AddText(ImGui.GetFont(), ImGui.GetFontSize(), statusAt,
                    ImGui.GetColorU32(up ? VgArt.Accent : VgArt.Hint), status, contentW);
            }
            ImGui.SetCursorScreenPos(new Vector2(tl.X, br.Y + ctx.Px(4f)));
            ImGui.Dummy(Vector2.Zero);
        }
    }

    private void DrawLatest(OsAppContext ctx, Table table, float width)
    {
        VgUi.Section(ctx, "Latest");
        var log = table.Log;
        if (log.Count == 0)
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            VgUi.Text(ctx, VgArt.Hint, "Rolls from chat show up here.");
            return;
        }
        var limit = _showFullLog ? LogShown : LatestShown;
        VgUi.Card(ctx, width, w =>
        {
            var shown = 0;
            for (var i = log.Count - 1; i >= 0 && shown < limit; i--, shown++)
            {
                var e = log[i];
                var color = e.Kind switch
                {
                    LogKind.Accepted => VgArt.Body,
                    LogKind.Ignored => UiColors.WarningAccent,
                    LogKind.Result => UiColors.SparkGold,
                    _ => VgArt.Hint,
                };
                VgUi.Wrapped(ctx, $"{e.Utc.ToLocalTime():HH:mm:ss}  {UiText.T(ctx, e.Text)}", color, w);
            }
        });
        if (log.Count > LatestShown)
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            if (VgUi.Button(ctx, _showFullLog ? "Show less" : "Show the whole log", width))
            {
                _showFullLog = !_showFullLog;
            }
        }
    }

    private void DrawMore(OsAppContext ctx, Table table, float width)
    {
        VgUi.Section(ctx, "More");
        var gap = ctx.Px(8f);
        var half = (width - gap) * 0.5f;
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (VgUi.Button(ctx, _showMore ? "Hide hand entry" : "Enter a roll by hand", half, primary: _showMore))
        {
            _showMore = !_showMore;
        }
        ImGui.SameLine(0f, gap);
        if (table.IsFollower)
        {
            if (VgUi.Button(ctx, "Leave the game", half))
            {
                _leave(table);
            }
        }
        else if (VgUi.Button(ctx, "End the game", half))
        {
            table.Game.Stop();
            table.SetupStep = 1;
            _report(table, VenueGameEventKind.GameEnded);
        }
        if (_showMore)
        {
            ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
            VgUi.Card(ctx, width, w => DrawManualRoll(ctx, table, w));
        }
    }

    private void DrawManualRoll(OsAppContext ctx, Table table, float w)
    {
        var game = table.Game;
        var players = table.Players;
        if (players.Count == 0)
        {
            VgUi.Text(ctx, VgArt.Hint, "Nobody is in the game yet.");
            return;
        }
        if (game.Current is { } current && current != _lastCurrent)
        {
            _manualPlayer = players.IndexOf(current);
        }
        _lastCurrent = game.Current;
        _manualPlayer = Math.Clamp(_manualPlayer, 0, players.Count - 1);

        var gap = ctx.Px(6f);
        var addW = VgUi.ButtonWidth(ctx, "Add", 72f);
        var valueW = MathF.Max(ctx.Px(100f), w - addW - gap);
        using var frame = VgUi.TallFrame(ctx);
        ImGui.SetNextItemWidth(w);
        using (var combo = ImRaii.Combo("##vgManualPlayer", players[_manualPlayer].Name))
        {
            HandOnHover();
            if (combo)
            {
                for (var i = 0; i < players.Count; i++)
                {
                    if (ImGui.Selectable(players[i].Name, i == _manualPlayer))
                    {
                        _manualPlayer = i;
                    }
                    HandOnHover();
                }
            }
        }
        ImGui.SetNextItemWidth(valueW);
        ImGui.InputInt("##vgManualValue", ref _manualValue, 0);
        ImGui.SameLine(0f, gap);
        if (VgUi.Button(ctx, "Add", addW, primary: true))
        {
            var p = players[_manualPlayer];
            table.OnRoll(new ChatRoll(p.Name, Math.Max(0, _manualValue), game.RollMax, false, DateTime.UtcNow, ByHand: true));
            _report(table, VenueGameEventKind.HandRoll);
        }
        VgUi.Text(ctx, VgArt.Hint, "For a roll the reader missed.");
    }
}
