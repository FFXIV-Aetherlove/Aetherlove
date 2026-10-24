using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AetherLove.Shared.VenueGames;
using AetherLove.UI;
using AetherOS.Apps.VenueGames.Engine;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.VenueGames.Screens;

/// <summary>Blackjack, dealt by the server. The host opens a table with its mode and rules, posts it in party chat,
/// marks who traded the round's gil, and deals; the house plays the dealer. Players join from the invite (or a
/// table code) and play their hands on their own phones. After each round the host sees what to trade back to
/// each player. Every server answer and push lands in <see cref="_inbox"/> and is applied on the draw thread.</summary>
internal sealed partial class BlackjackScreen
{
    private const string TableKey = "bjTable";
    private const string HostKey = "bjHost";
    private const string TourKey = "bjTourSeen";
    private const string RulesKey = "bjRules";

    private readonly IVenueGamesHost _host;
    private readonly IAppStorage _storage;
    private readonly ConcurrentQueue<Action> _inbox = new();
    private readonly BlackjackTour _tour;
    private BlackjackTableDto? _table;
    private Guid? _seat;
    private bool _isHost;
    private int _calls;
    private string _error = string.Empty;
    private string _notice = string.Empty;
    private BlackjackRulesDto _draft;
    private bool _editingRules;
    private bool _resumed;
    private string _codeInput = string.Empty;
    private bool _tourSeen;
    private bool _tourOpen;
    private (Guid?, BlackjackPhase?, bool) _lastPage;

    internal BlackjackScreen(IVenueGamesHost host, IAppStorage storage)
    {
        _host = host;
        _storage = storage;
        _draft = storage.Get<BlackjackRulesDto>(RulesKey) is { } saved && BlackjackCards.Valid(saved) ? saved : BlackjackRulesDto.Default;
        _tourSeen = storage.Get<bool?>(TourKey) == true;
        _tour = new BlackjackTour(() =>
        {
            _tourSeen = true;
            _tourOpen = false;
            _storage.Set(TourKey, true);
        });
        // A push only updates the table this phone is at: after leaving, the connection can still be in the
        // table's group, and a later push must not seat the phone again.
        host.BlackjackChanged += table => _inbox.Enqueue(() =>
        {
            if (_table?.TableId == table.TableId)
            {
                Apply(table);
            }
        });
        host.BlackjackClosed += id => _inbox.Enqueue(() => OnClosed(id));
        host.ServerReconnected += () => _inbox.Enqueue(() => _resumed = false);
    }

    /// <summary>The table this phone is at, as the host or a player.</summary>
    internal BlackjackTableDto? Table => _table;

    internal bool IsHost => _isHost;

    internal IReadOnlyDictionary<string, string> DebugState => new Dictionary<string, string>
    {
        ["bjCode"] = _table?.Code ?? "",
        ["bjPhase"] = _table?.Phase.ToString() ?? "",
        ["bjRound"] = (_table?.Round ?? 0).ToString(),
        ["bjSeats"] = (_table?.Seats.Length ?? 0).ToString(),
        ["bjTurn"] = _table is { TurnSeat: >= 0 } t && t.TurnSeat < t.Seats.Length ? t.Seats[t.TurnSeat].Name : "",
        ["bjHost"] = _isHost.ToString(),
        ["bjError"] = _error,
        ["bjTour"] = _tourOpen.ToString(),
    };

    /// <summary>Joins the table an invite named.</summary>
    internal void JoinFromInvite(string code)
    {
        if (_table?.Code == code)
        {
            return;
        }
        Join(code);
    }

    internal void Draw(OsAppContext ctx)
    {
        while (_inbox.TryDequeue(out var apply))
        {
            apply();
        }
        if (!_tourSeen || _tourOpen)
        {
            _tourOpen = true;
            _tour.Draw(ctx);
            return;
        }
        ResumeIfNeeded();

        var page = (_table?.TableId, _table?.Phase, _editingRules);
        if (page != _lastPage)
        {
            _lastPage = page;
            ImGui.SetScrollY(0f);
        }
        var width = ImGui.GetWindowSize().X - ctx.Px(VgUi.PadX) * 2f;
        ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
        if (_notice.Length > 0)
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            VgUi.Wrapped(ctx, _notice, VgArt.Accent, width);
        }
        if (_error.Length > 0)
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            VgUi.Wrapped(ctx, _error, UiColors.Danger, width);
        }

        if (_table is not { } table)
        {
            DrawNoTable(ctx, width);
        }
        else if (_editingRules && _isHost)
        {
            DrawRulesPage(ctx, width);
        }
        else
        {
            DrawTablePage(ctx, table, width);
        }
        ImGui.Dummy(new Vector2(0f, ctx.Px(40f)));
    }

    /// <summary>Opens the explainer again from the table's help button.</summary>
    internal void ShowTour()
    {
        _tour.Restart();
        _tourOpen = true;
    }

    private void DrawNoTable(OsAppContext ctx, float width)
    {
        if (!_host.ServerConnected)
        {
            VgUi.Card(ctx, width, w =>
            {
                VgUi.Wrapped(ctx, "The AetherOS server deals Blackjack.", VgArt.Body, w);
                VgUi.Wrapped(ctx, "Sign in and connect, then open Blackjack again.", VgArt.Hint, w);
            });
            return;
        }
        if (_calls > 0)
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            VgUi.Text(ctx, VgArt.Hint, "Talking to the server...");
            return;
        }

        VgUi.Section(ctx, "Host a table");
        VgUi.Card(ctx, width, w =>
        {
            VgUi.Wrapped(ctx, "You run the table. The house deals and plays the dealer. You do not play a seat.", VgArt.Body, w);
        });
        DrawRulesEditor(ctx, width);
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (VgActionButton.Draw(ctx, VgAction.Start, "Open the table##bjOpen", width, enabled: _calls == 0))
        {
            _storage.Set(RulesKey, _draft);
            _isHost = true;
            Call("BlackjackCreateAsync", [_draft, _host.LocalPlayerName ?? "Host"], reply =>
            {
                if (reply.Table is { } created)
                {
                    _storage.Set(TableKey, created.TableId.ToString());
                    _storage.Set(HostKey, true);
                    PostInvite(created);
                }
                else
                {
                    _isHost = false;
                }
            });
        }

        VgUi.Section(ctx, "Join a table");
        VgUi.Card(ctx, width, w =>
        {
            VgUi.Wrapped(ctx, "Most players join from the invite in party chat. You can also type the table code.", VgArt.Hint, w);
            var gap = ctx.Px(6f);
            var joinW = VgUi.ButtonWidth(ctx, "Join", 72f);
            ImGui.SetNextItemWidth(w - joinW - gap);
            bool enter;
            using (VgUi.TallFrame(ctx))
            {
                enter = ImGui.InputText("##bjCode", ref _codeInput, BlackjackCards.CodeLength,
                    ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.CharsUppercase);
            }
            ImGui.SameLine(0f, gap);
            var ready = _codeInput.Trim().Length == BlackjackCards.CodeLength;
            if ((VgUi.Button(ctx, "Join##bjJoinCode", joinW, primary: true, enabled: ready) || enter) && ready)
            {
                Join(_codeInput.Trim());
            }
        });
    }

    private void Join(string code)
    {
        _isHost = false;
        _notice = string.Empty;
        Call("BlackjackJoinAsync", [code, _host.LocalPlayerName ?? "Player"], reply =>
        {
            if (reply.Table is { } joined && reply.Error == BlackjackError.None)
            {
                _storage.Set(TableKey, joined.TableId.ToString());
                _storage.Set(HostKey, false);
            }
        });
    }

    /// <summary>After a restart or a dropped connection, asks the server for the table this phone was at.</summary>
    private void ResumeIfNeeded()
    {
        if (_resumed || !_host.ServerConnected)
        {
            return;
        }
        _resumed = true;
        var id = _table?.TableId ?? (Guid.TryParse(_storage.Get<string>(TableKey), out var stored) ? stored : Guid.Empty);
        if (id == Guid.Empty)
        {
            return;
        }
        _isHost = _table is not null ? _isHost : _storage.Get<bool?>(HostKey) == true;
        Call("BlackjackGetAsync", [id], reply =>
        {
            if (reply.Table is null)
            {
                Forget();
            }
        });
    }

    private void OnClosed(Guid tableId)
    {
        if (_table?.TableId != tableId)
        {
            return;
        }
        if (!_isHost)
        {
            _notice = $"{_table.HostName} closed the table.";
        }
        Forget();
    }

    private void Forget()
    {
        _table = null;
        _seat = null;
        _isHost = false;
        _editingRules = false;
        _storage.Set<string?>(TableKey, null);
        _storage.Set(HostKey, false);
        ResetAnimations();
    }

    private void Call(string method, object?[] args, Action<BlackjackReplyDto>? then = null)
    {
        _calls++;
        _error = string.Empty;
        _ = _host.Blackjack(method, args).ContinueWith(task => _inbox.Enqueue(() =>
        {
            _calls--;
            var reply = task.IsCompletedSuccessfully ? task.Result : null;
            if (reply is null)
            {
                _error = "The server did not answer. Try again.";
                return;
            }
            if (reply.Table is { } table)
            {
                Apply(table);
            }
            if (reply.SeatId is { } seat)
            {
                _seat = seat;
            }
            if (reply.Error != BlackjackError.None)
            {
                _error = ErrorText(reply.Error);
            }
            then?.Invoke(reply);
        }));
    }

    /// <summary>Takes a newer table snapshot. A push that arrives after a later reply is older and ignored.</summary>
    private void Apply(BlackjackTableDto table)
    {
        if (_table is { } current && current.TableId == table.TableId && table.Version <= current.Version)
        {
            return;
        }
        if (_table is { } previous && (previous.TableId != table.TableId || previous.Round != table.Round))
        {
            ResetAnimations();
        }
        Observe(table);
        _table = table;
        _notice = string.Empty;
    }

    private static string ErrorText(BlackjackError error) => error switch
    {
        BlackjackError.NoTable => "That table is not open any more.",
        BlackjackError.NotHost => "Only the host can do that.",
        BlackjackError.WrongPhase => "That is not possible right now.",
        BlackjackError.NotYourTurn => "It is not your turn.",
        BlackjackError.NotAllowed => "The table rules do not allow that.",
        BlackjackError.TableFull => "The table is full. It has seven seats.",
        BlackjackError.NobodyPaid => "Mark at least one player as paid first.",
        BlackjackError.HostCannotSit => "You host this table. The house deals, so you cannot take a seat.",
        _ => "The table rules are not valid.",
    };

    private int MySeatIndex() => _table is { } t && _seat is { } seat ? Array.FindIndex(t.Seats, s => s.SeatId == seat) : -1;

    private void PostInvite(BlackjackTableDto table)
    {
        if (_host.InGame)
        {
            _host.Announce(AnnounceChannel.Party,
                $"{ChatProtocol.Tag("BJ")} Blackjack table {table.Code}, {table.Rules.Stake} gil a hand. Open Venue Games to join.");
        }
    }

    private void PostResults(BlackjackTableDto table)
    {
        if (!_host.InGame)
        {
            return;
        }
        var parts = table.Seats.Where(s => s.InRound).Select(s => s.Net switch
        {
            > 0 => $"{s.Name} gets {s.Net} gil",
            < 0 => $"{s.Name} owes {-s.Net} gil",
            _ => $"{s.Name} gets nothing back",
        });
        _host.Announce(AnnounceChannel.Party, $"{ChatProtocol.Tag("BJ")} Round {table.Round}: {string.Join(", ", parts)}.");
    }

    private void PostClosed()
    {
        if (_host.InGame)
        {
            _host.Announce(AnnounceChannel.Party, $"{ChatProtocol.Tag("BJ")} The Blackjack table is closed.");
        }
    }
}
