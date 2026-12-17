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

/// <summary>No-limit Texas Hold'em, dealt by the server. The host opens a table with a buy-in and a big blind, posts
/// it in party chat, sells chips for gil by trade, deals each hand and buys the chips back when a player leaves.
/// Players join from the invite (or a table code) and play on their own phones; each phone only ever receives its
/// own hole cards. Every server answer and push lands in <see cref="_inbox"/> and is applied on the draw thread.</summary>
internal sealed partial class PokerScreen
{
    private const string TableKey = "pkTable";
    private const string HostKey = "pkHost";
    private const string TourKey = "pkTourSeen";
    private const string RulesKey = "pkRules";

    private readonly IVenueGamesHost _host;
    private readonly IAppStorage _storage;
    private readonly ConcurrentQueue<Action> _inbox = new();
    private readonly PokerTour _tour;
    private PokerTableDto? _table;
    private Guid? _seat;
    private bool _isHost;
    private int _calls;
    private string _error = string.Empty;
    private string _notice = string.Empty;
    private (string By, int Amount)? _paidOut;
    private PokerRulesDto _draft;
    private bool _editingRules;
    private bool _resumed;
    private string _codeInput = string.Empty;
    private bool _tourSeen;
    private bool _tourOpen;
    private (Guid?, PokerPhase?, int, bool) _lastPage;

    internal PokerScreen(IVenueGamesHost host, IAppStorage storage)
    {
        _host = host;
        _storage = storage;
        _draft = storage.Get<PokerRulesDto>(RulesKey) is { } saved && PokerCards.Valid(saved) ? saved : PokerRulesDto.Default;
        _tourSeen = storage.Get<bool?>(TourKey) == true;
        _tour = new PokerTour(() =>
        {
            _tourSeen = true;
            _tourOpen = false;
            _storage.Set(TourKey, true);
        });
        host.PokerChanged += table => _inbox.Enqueue(() =>
        {
            if (_table?.TableId == table.TableId)
            {
                Apply(table);
            }
        });
        host.PokerClosed += id => _inbox.Enqueue(() => OnClosed(id));
        host.ServerReconnected += () => _inbox.Enqueue(() => _resumed = false);
    }

    /// <summary>The table this phone is at, as the host or a player.</summary>
    internal PokerTableDto? Table => _table;

    internal IReadOnlyDictionary<string, string> DebugState => new Dictionary<string, string>
    {
        ["pkCode"] = _table?.Code ?? "",
        ["pkPhase"] = _table?.Phase.ToString() ?? "",
        ["pkStreet"] = _table?.Street.ToString() ?? "",
        ["pkHand"] = (_table?.Hand ?? 0).ToString(),
        ["pkSeats"] = (_table?.Seats.Length ?? 0).ToString(),
        ["pkTurn"] = _table is { TurnSeat: >= 0 } t && t.TurnSeat < t.Seats.Length ? t.Seats[t.TurnSeat].Name : "",
        ["pkHost"] = _isHost.ToString(),
        ["pkError"] = _error,
        ["pkNotice"] = _notice,
        ["pkTour"] = _tourOpen.ToString(),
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

        var page = (_table?.TableId, _table?.Phase, _table?.Hand ?? 0, _editingRules);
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
        if (_paidOut is var (by, amount))
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            VgUi.Wrapped(ctx, $"{by} pays you {Gil(ctx, amount)} gil.", UiColors.SparkGold, width);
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
                VgUi.Wrapped(ctx, "The AetherOS server deals Poker.", VgArt.Body, w);
                VgUi.Wrapped(ctx, "Sign in and connect, then open Poker again.", VgArt.Hint, w);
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
            VgUi.Wrapped(ctx, "You run the table and sell the chips. You do not play a seat.", VgArt.Body, w);
        });
        DrawRulesEditor(ctx, width);
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (VgActionButton.Draw(ctx, VgAction.Start, "Open the table##pkOpen", width, enabled: _calls == 0))
        {
            _storage.Set(RulesKey, _draft);
            _isHost = true;
            Call("PokerCreateAsync", [_draft, _host.LocalPlayerName ?? "Host"], reply =>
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
                enter = ImGui.InputText("##pkCode", ref _codeInput, BlackjackCards.CodeLength,
                    ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.CharsUppercase);
            }
            ImGui.SameLine(0f, gap);
            var ready = _codeInput.Trim().Length == BlackjackCards.CodeLength;
            if ((VgUi.Button(ctx, "Join##pkJoinCode", joinW, primary: true, enabled: ready) || enter) && ready)
            {
                Join(_codeInput.Trim());
            }
        });
    }

    private void Join(string code)
    {
        _isHost = false;
        _notice = string.Empty;
        _paidOut = null;
        Call("PokerJoinAsync", [code, _host.LocalPlayerName ?? "Player"], reply =>
        {
            if (reply.Table is { } joined && reply.Error == PokerError.None)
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
        Call("PokerGetAsync", [id], reply =>
        {
            if (reply.Table is null)
            {
                // A table that ended while this phone was away is not an error the player caused.
                _error = string.Empty;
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
        _flights.Reset();
    }

    private void Call(string method, object?[] args, Action<PokerReplyDto>? then = null)
    {
        _calls++;
        _error = string.Empty;
        _ = _host.Poker(method, args).ContinueWith(task => _inbox.Enqueue(() =>
        {
            _calls--;
            var reply = task.IsCompletedSuccessfully ? task.Result : null;
            if (reply is null)
            {
                _error = "The server did not answer. Try again.";
                return;
            }
            if (reply.SeatId is { } seat)
            {
                _seat = seat;
            }
            if (reply.Table is { } table)
            {
                Apply(table);
            }
            if (reply.Error != PokerError.None)
            {
                _error = ErrorText(reply.Error);
            }
            then?.Invoke(reply);
        }));
    }

    /// <summary>Takes a newer table snapshot. A push that arrives after a later reply is older and ignored. A player
    /// whose seat is gone was cashed out: the phone says what the host owes them and leaves the table.</summary>
    private void Apply(PokerTableDto table)
    {
        if (_table is { } current && current.TableId == table.TableId && table.Version <= current.Version)
        {
            return;
        }
        if (_table is { } previous && previous.TableId != table.TableId)
        {
            _flights.Reset();
        }
        if (!_isHost && _seat is { } seat && table.Seats.All(s => s.SeatId != seat))
        {
            var owed = table.CashOuts.Where(c => c.SeatId == seat).Sum(c => c.Amount);
            _notice = owed > 0 ? string.Empty : "You left the table.";
            _paidOut = owed > 0 ? (table.HostName, owed) : null;
            Forget();
            return;
        }
        Observe(table);
        _table = table;
        _notice = string.Empty;
        _paidOut = null;
    }

    private static string ErrorText(PokerError error) => error switch
    {
        PokerError.NoTable => "That table is not open any more.",
        PokerError.NotHost => "Only the host can do that.",
        PokerError.WrongPhase => "That is not possible right now.",
        PokerError.NotYourTurn => "It is not your turn.",
        PokerError.NotAllowed => "You cannot do that now.",
        PokerError.TableFull => "The table is full. It has eight seats.",
        PokerError.NotEnoughPlayers => "Two players need chips before you can deal.",
        PokerError.HostCannotSit => "You host this table, so you cannot take a seat.",
        PokerError.BadAmount => "That amount is not allowed.",
        _ => "The buy-in must be at least one big blind. The big blind must be at least 2.",
    };

    private int MySeatIndex() => _table is { } t && _seat is { } seat ? Array.FindIndex(t.Seats, s => s.SeatId == seat) : -1;

    private static string Gil(OsAppContext ctx, int amount) => amount.ToString("N0", ctx.Culture);

    private void PostInvite(PokerTableDto table)
    {
        if (_host.InGame)
        {
            _host.Announce(AnnounceChannel.Party,
                $"{ChatProtocol.Tag("PK")} Poker table {table.Code}, buy-in {table.Rules.BuyIn} gil. Open Venue Games to join.");
        }
    }

    private void PostClosed()
    {
        if (_host.InGame)
        {
            _host.Announce(AnnounceChannel.Party, $"{ChatProtocol.Tag("PK")} The Poker table is closed.");
        }
    }
}
