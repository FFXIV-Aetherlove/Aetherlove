using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AetherOS.Apps.VenueGames.Engine;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace AetherOS.Apps.VenueGames.Screens;

/// <summary>Bingo's pages: the choice between hosting and joining, the host's ticket sales, the host's game with
/// the pull button and the calls, and the player's cards.</summary>
internal sealed partial class BingoScreen
{
    private static readonly string[] WinLabels = ["One line", "Full card"];
    private static readonly string[] ChannelLabels = ["Party", "Yell", "Shout"];

    internal void Draw(OsAppContext ctx)
    {
        _ctx = ctx;
        Drain();
        if (_role == Role.Player && _gameId != 0 && _winners is null && TicketsOf(_host.LocalPlayerName) > 0)
        {
            DrawPinned(ctx);
            return;
        }
        DrawPage(ctx);
    }

    /// <summary>A playing card holder's page: the cards scroll and the Bingo button stays in reach below them.</summary>
    private void DrawPinned(OsAppContext ctx)
    {
        var footer = ctx.Px(64f) + ctx.Px(16f);
        var height = MathF.Max(ctx.Px(120f), ImGui.GetContentRegionAvail().Y - footer);
        using (var scroll = ImRaii.Child("##bgCards", new Vector2(0f, height), false))
        {
            if (scroll)
            {
                DrawPage(ctx);
            }
        }
        ImGui.Dummy(new Vector2(0f, ctx.Px(8f)));
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        var width = ImGui.GetWindowSize().X - ctx.Px(VgUi.PadX) * 2f;
        if (DrawBingoButton(ctx, width, !_called))
        {
            CallBingo();
        }
    }

    private void DrawPage(OsAppContext ctx)
    {
        var page = (int)_role * 4 + (_gameId != 0 ? 1 : 0) + (_winners is not null ? 2 : 0);
        if (page != _lastPage)
        {
            _lastPage = page;
            ImGui.SetScrollY(0f);
        }
        var width = ImGui.GetWindowSize().X - ctx.Px(VgUi.PadX) * 2f;
        ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
        switch (_role)
        {
            case Role.Host when _gameId == 0:
                DrawSales(ctx, width);
                break;
            case Role.Host:
                DrawHostGame(ctx, width);
                break;
            case Role.Player:
                DrawPlayer(ctx, width);
                break;
            default:
                DrawChoice(ctx, width);
                break;
        }
        ImGui.Dummy(new Vector2(0f, ctx.Px(40f)));
    }

    private void DrawChoice(OsAppContext ctx, float width)
    {
        VgUi.Section(ctx, "Host a game");
        VgUi.Card(ctx, width, w =>
        {
            VgUi.Wrapped(ctx, "You sell the tickets and pull the numbers. Players mark their own cards.", VgArt.Body, w);
        });
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (VgActionButton.Draw(ctx, VgAction.Start, "Host Bingo##bgHost", width))
        {
            HostGame();
        }

        VgUi.Section(ctx, "Play");
        VgUi.Card(ctx, width, w =>
        {
            VgUi.Wrapped(ctx, "Players join from the host's post in chat.", VgArt.Body, w);
            var any = false;
            foreach (var host in OpenHosts().ToList())
            {
                any = true;
                ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
                if (VgUi.Button(ctx, $"Join {host}'s Bingo##bgJoin{host}", w, primary: true))
                {
                    var source = _seen[host][^1].Line.Source;
                    Follow(host, source switch
                    {
                        ChatSource.Yell => GameChannel.Yell,
                        ChatSource.Shout => GameChannel.Shout,
                        _ => GameChannel.Party,
                    });
                }
            }
            if (!any)
            {
                VgUi.Wrapped(ctx, "No Bingo game is open near you right now.", VgArt.Hint, w);
            }
        });
    }

    private void DrawSales(OsAppContext ctx, float width)
    {
        VgUi.Card(ctx, width, w =>
        {
            VgUi.Wrapped(ctx, "Players trade you the ticket price. You add them to the ticket list.", VgArt.Body, w);
            VgUi.Wrapped(ctx, "Each ticket is one card. Players need Venue Games to see their card.", VgArt.Hint, w);
        });

        VgUi.Section(ctx, "Rules");
        VgUi.Card(ctx, width, w =>
        {
            VgUi.Number(ctx, "Ticket price in gil", "bgPrice", ref _price, 1, MaxPrice, w);
            VgUi.Label(ctx, "Win with");
            var win = _fullCard ? 1 : 0;
            if (VgUi.Choice(ctx, "bgWin", WinLabels, ref win, w))
            {
                _fullCard = win == 1;
            }
            VgUi.Wrapped(ctx, _fullCard ? "A player needs every number on one card." : "A row, a column or a diagonal wins. The free centre counts.",
                VgArt.Hint, w);
            VgUi.Label(ctx, "Play in");
            var channel = Array.IndexOf(Channels, _channel);
            if (VgUi.Choice(ctx, "bgChannel", ChannelLabels, ref channel, w))
            {
                _channel = Channels[channel];
            }
            ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
            if (VgUi.Button(ctx, _opened ? "Post the ticket price again##bgOpen" : "Post the ticket price##bgOpen", w))
            {
                PostOpen();
            }
            if (!_host.InGame)
            {
                VgUi.Wrapped(ctx, "Posting only works in the game.", VgArt.Hint, w);
            }
            else if (_opened)
            {
                VgUi.Wrapped(ctx, "Posted. Players who see it can join from the app.", VgArt.Hint, w);
            }
        });

        DrawTicketList(ctx, width);
        DrawAddTicket(ctx, width);

        ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        var ready = _tickets.Count > 0;
        if (VgActionButton.Draw(ctx, VgAction.Start, "Start the game##bgStart", width, enabled: ready))
        {
            StartGame();
        }
        if (!ready)
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            VgUi.Text(ctx, VgArt.Hint, "Add at least one ticket first.");
        }
    }

    private void DrawTicketList(OsAppContext ctx, float width)
    {
        var total = _tickets.Sum(t => t.Count);
        VgUi.Section(ctx, $"Tickets ({total})");
        if (_tickets.Count == 0)
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            VgUi.Text(ctx, VgArt.Hint, "Nobody has a ticket yet.");
            return;
        }
        var dl = ImGui.GetWindowDrawList();
        (Ticket Ticket, int Count)? change = null;
        foreach (var ticket in _tickets)
        {
            var icon = ctx.Px(28f);
            var gap = ctx.Px(6f);
            var controlsW = icon * 3f + gap * 2f + ctx.Px(28f);
            var nameWidth = width - controlsW - ctx.Px(20f);
            var nameSize = ImGui.CalcTextSize(ticket.Name, false, nameWidth);
            var rowH = MathF.Max(ctx.Px(44f), nameSize.Y + ctx.Px(16f));
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            var tl = ImGui.GetCursorScreenPos();
            var br = tl + new Vector2(width, rowH);
            VgArt.Panel(ctx, tl, br - tl);
            dl.AddText(ImGui.GetFont(), ImGui.GetFontSize(), new Vector2(tl.X + ctx.Px(12f), tl.Y + (rowH - nameSize.Y) * 0.5f),
                ImGui.GetColorU32(VgArt.Body), ticket.Name, nameWidth);
            var midY = tl.Y + rowH * 0.5f;
            var x = br.X - ctx.Px(10f) - icon * 0.5f;
            if (VgUi.IconButton(ctx, $"##bgRemove{ticket.Name}", FontAwesomeIcon.Times, "Remove", new Vector2(x, midY), icon))
            {
                change = (ticket, 0);
            }
            x -= icon + gap;
            if (ticket.Count < BingoProtocol.MaxTicketsEach
                && VgUi.IconButton(ctx, $"##bgMore{ticket.Name}", FontAwesomeIcon.Plus, "One more ticket", new Vector2(x, midY), icon))
            {
                change = (ticket, ticket.Count + 1);
            }
            var countText = $"{ticket.Count}";
            var countSize = ImGui.CalcTextSize(countText);
            dl.AddText(new Vector2(x - icon * 0.5f - ctx.Px(14f) - countSize.X * 0.5f, midY - countSize.Y * 0.5f),
                ImGui.GetColorU32(VgArt.Accent), countText);
            x -= icon + gap + ctx.Px(28f);
            if (ticket.Count > 1
                && VgUi.IconButton(ctx, $"##bgLess{ticket.Name}", FontAwesomeIcon.Minus, "One ticket less", new Vector2(x, midY), icon))
            {
                change = (ticket, ticket.Count - 1);
            }
            ImGui.SetCursorScreenPos(new Vector2(tl.X, br.Y + ctx.Px(4f)));
            ImGui.Dummy(Vector2.Zero);
        }
        if (change is { } c)
        {
            ChangeTickets(c.Ticket.Name, c.Ticket.World, c.Count);
        }
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        VgUi.Text(ctx, VgArt.Accent, $"Pot: {Gil(ctx, total * (long)_price)} gil");
    }

    /// <summary>The ways to add a ticket: the current target, a party member, or a typed name.</summary>
    private void DrawAddTicket(OsAppContext ctx, float width)
    {
        VgUi.Section(ctx, "Add a ticket");
        VgUi.Card(ctx, width, w =>
        {
            VgUi.Wrapped(ctx, "When a player trades you the ticket price, add them here.", VgArt.Hint, w);
            ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
            var me = _host.LocalPlayerName;
            if (_host.TargetPlayer is { } target && !string.Equals(target.Name, me, StringComparison.OrdinalIgnoreCase))
            {
                if (VgUi.Button(ctx, $"Add my target: {target.Name}##bgTarget", w))
                {
                    AddTicket(target.Name, target.World);
                }
            }
            var party = _host.PartyMembers.Where(m => !string.Equals(m.Name, me, StringComparison.OrdinalIgnoreCase)).ToList();
            if (party.Count > 0)
            {
                VgUi.Label(ctx, "From my party");
                foreach (var member in party)
                {
                    if (VgUi.Button(ctx, $"{member.Name}##bgParty{member.Name}", w))
                    {
                        AddTicket(member.Name, member.World);
                    }
                }
            }
            ImGui.Dummy(new Vector2(0f, ctx.Px(2f)));
            VgUi.Wrapped(ctx, "Or type a name (Name@World)", VgArt.Hint, w);
            var gap = ctx.Px(6f);
            var addW = VgUi.ButtonWidth(ctx, "Add", 64f);
            ImGui.SetNextItemWidth(w - addW - gap);
            bool enter;
            using (VgUi.TallFrame(ctx))
            {
                enter = ImGui.InputText("##bgName", ref _nameInput, 40, ImGuiInputTextFlags.EnterReturnsTrue);
            }
            ImGui.SameLine(0f, gap);
            var add = VgUi.Button(ctx, "Add##bgAddName", addW, primary: true, enabled: _nameInput.Trim().Length > 0);
            if ((enter || add) && _nameInput.Trim().Length > 0 && AddTicket(_nameInput, null))
            {
                _nameInput = string.Empty;
            }
            if (_nameError.Length > 0)
            {
                VgUi.Wrapped(ctx, _nameError, AetherLove.UI.UiColors.Danger, w);
            }
        });
    }

    private void DrawHostGame(OsAppContext ctx, float width)
    {
        DrawBall(ctx, width);
        if (_winners is { } winners)
        {
            DrawOutcome(ctx, width, winners);
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            if (VgActionButton.Draw(ctx, VgAction.Start, "New game##bgNew", width))
            {
                NewGame();
            }
        }
        else
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            var left = _pulled.Count < BingoCards.Balls;
            if (VgActionButton.Draw(ctx, VgAction.Roll, "Pull a number##bgPull", width, enabled: left))
            {
                PullNumber();
            }
            if (!_host.InGame)
            {
                ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
                VgUi.Text(ctx, VgArt.Hint, "Posting only works in the game.");
            }
            DrawCalls(ctx, width);
        }

        VgUi.Section(ctx, "Numbers");
        DrawBoard(ctx, width);

        if (_winners is null)
        {
            DrawTicketList(ctx, width);
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            if (VgUi.Button(ctx, _addOpen ? "Hide##bgAddToggle" : "Add a ticket##bgAddToggle", width))
            {
                _addOpen = !_addOpen;
            }
            if (_addOpen)
            {
                DrawAddTicket(ctx, width);
            }
            ImGui.Dummy(new Vector2(0f, ctx.Px(10f)));
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            if (VgUi.Button(ctx, "End the game##bgEnd", width))
            {
                PostWinners();
            }
        }
    }

    private void DrawCalls(OsAppContext ctx, float width)
    {
        if (_calls.Count == 0)
        {
            return;
        }
        VgUi.Section(ctx, "Bingo calls");
        for (var index = _calls.Count - 1; index >= 0; index--)
        {
            var call = _calls[index];
            var id = index;
            VgUi.Card(ctx, width, w =>
            {
                VgUi.Wrapped(ctx, $"{call.Name} calls Bingo!", call.State == CallState.Waiting ? VgArt.Accent : VgArt.Body, w);
                VgUi.Wrapped(ctx, $"After {call.AtCount} numbers.", VgArt.Hint, w);
                if (TicketsOf(call.Name) == 0)
                {
                    VgUi.Wrapped(ctx, $"{call.Name} has no ticket.", AetherLove.UI.UiColors.Danger, w);
                }
                switch (call.State)
                {
                    case CallState.Won:
                        VgUi.Wrapped(ctx, "Marked as a winner.", VgArt.Accent, w);
                        break;
                    case CallState.Refused:
                        VgUi.Wrapped(ctx, "Not a bingo. The game goes on.", VgArt.Hint, w);
                        break;
                }
                ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
                if (VgUi.Button(ctx, $"Check the card##bgCheck{id}", w, primary: call.State == CallState.Waiting))
                {
                    _checking = call;
                    _checkTicket = 1;
                    _checkPanelH = 0f;
                }
            }, call.State == CallState.Waiting ? VgArt.Accent : (Vector4?)null);
        }
        if (_calls.Any(c => c.State == CallState.Won))
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            if (VgActionButton.Draw(ctx, VgAction.PostResult, "Post the winners##bgWinners", width))
            {
                PostWinners();
            }
        }
    }

    private void DrawPlayer(OsAppContext ctx, float width)
    {
        var me = _host.LocalPlayerName;
        var mine = TicketsOf(me);
        VgUi.Card(ctx, width, w =>
        {
            VgUi.Wrapped(ctx, $"{_hostName} runs this Bingo.", VgArt.Body, w);
            VgUi.Wrapped(ctx, _fullCard ? "Win with a full card." : "Win with one line.", VgArt.Hint, w);
            if (_price > 0)
            {
                VgUi.Wrapped(ctx, $"A ticket costs {Gil(ctx, _price)} gil.", VgArt.Hint, w);
            }
        });

        if (_gameId == 0)
        {
            VgUi.Card(ctx, width, w =>
            {
                VgUi.Wrapped(ctx, $"Trade {Gil(ctx, _price)} gil to {_hostName} for a ticket.", VgArt.Body, w);
                VgUi.Wrapped(ctx, "The host posts the ticket list when the game starts. Your card shows up then.", VgArt.Hint, w);
            });
        }
        else
        {
            DrawBall(ctx, width);
            if (_winners is { } winners)
            {
                DrawOutcome(ctx, width, winners);
            }
            if (mine == 0)
            {
                VgUi.Card(ctx, width, w =>
                {
                    VgUi.Wrapped(ctx, "You have no ticket for this game. You can watch.", VgArt.Body, w);
                });
            }
            else
            {
                DrawMyCards(ctx, width, mine);
                ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
                var shown = _windowsOn && _closedWindows.Count < mine;
                if (VgUi.Button(ctx, shown ? "Hide my cards on screen##bgWindows" : "Show my cards on screen##bgWindows", width))
                {
                    if (shown)
                    {
                        _windowsOn = false;
                    }
                    else
                    {
                        ShowWindows();
                    }
                }
                ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
                VgUi.Text(ctx, VgArt.Hint, "Your cards also open as windows on your screen. Drag them by the frame.");
            }
            VgUi.Section(ctx, "Numbers");
            DrawRecent(ctx, width);
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            if (VgUi.Button(ctx, _showBoard ? "Hide all numbers##bgBoard" : "Show all numbers##bgBoard", width))
            {
                _showBoard = !_showBoard;
            }
            if (_showBoard)
            {
                ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
                DrawBoard(ctx, width);
            }
        }

        ImGui.Dummy(new Vector2(0f, ctx.Px(12f)));
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (VgActionButton.Draw(ctx, VgAction.Leave, "Leave##bgLeave", width))
        {
            Reset(Role.None);
        }
    }

    private void DrawMyCards(OsAppContext ctx, float width, int count)
    {
        var me = _host.LocalPlayerName!;
        var running = _winners is null;
        if (_notice.Length > 0)
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            VgUi.Text(ctx, VgArt.Accent, _notice);
        }
        if (running)
        {
            ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
            if (_called)
            {
                VgUi.Text(ctx, VgArt.Accent, "You called Bingo. The host checks your card.");
            }
            else if (!_host.InGame)
            {
                VgUi.Text(ctx, VgArt.Hint, "Posting only works in the game.");
            }
            else
            {
                VgUi.Text(ctx, VgArt.Hint, "Tap a number on your card when the host pulls it.");
            }
        }
        for (var ticket = 1; ticket <= count; ticket++)
        {
            if (count > 1)
            {
                VgUi.Section(ctx, $"Card {ticket}");
            }
            else
            {
                ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
            }
            var numbers = BingoCards.Card(_gameId, me, ticket);
            _stamps.TryGetValue(ticket, out var stamps);
            var t = ticket;
            var clicked = DrawCard(ctx, $"bgCard{ticket}", numbers, width,
                cell => cell == BingoCards.FreeCell || stamps?.Contains(cell) == true,
                cell => _stampedAt.TryGetValue((t, cell), out var at) ? at : -1d, running);
            if (clicked >= 0)
            {
                Stamp(ticket, clicked, ImGui.GetTime());
            }
        }
    }

    private void DrawOutcome(OsAppContext ctx, float width, IReadOnlyList<string> winners)
    {
        var me = _host.LocalPlayerName;
        var won = me is not null && winners.Any(w => string.Equals(w, me, StringComparison.OrdinalIgnoreCase));
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        VgArt.ResultBanner(ctx, width, winners.Count > 0);
        VgUi.Card(ctx, width, w =>
        {
            using (VgFonts.Heading?.Push())
            {
                var text = _role == Role.Player && won ? "You won"
                    : winners.Count == 0 ? "No winner"
                    : winners.Count == 1 ? $"Winner: {winners[0]}" : $"Winners: {string.Join(", ", winners)}";
                VgUi.Wrapped(ctx, text, VgArt.Accent, w);
            }
            if (_role == Role.Host && winners.Count > 0)
            {
                VgUi.Wrapped(ctx, $"Pot: {Gil(ctx, _tickets.Sum(t => t.Count) * (long)_price)} gil", VgArt.Hint, w);
            }
        }, VgArt.Accent);
    }

    /// <summary>The host's check of one caller: their cards with every pulled number marked, and the verdict.</summary>
    internal void DrawOverlay(OsAppContext ctx, Vector2 origin, Vector2 size)
    {
        if (_role != Role.Host || _checking is not { } call)
        {
            return;
        }
        var name = call.Name;
        ImGui.SetCursorScreenPos(origin);
        using var layer = ImRaii.Child("##bgCheckLayer", size, false,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoBackground);
        if (!layer)
        {
            return;
        }
        var close = false;
        var panelW = MathF.Min(ctx.Px(360f), size.X - ctx.Px(20f));
        var dismissed = DrawPageOverlayPanel("bgCheck", ImGui.GetWindowPos(), ImGui.GetWindowSize(), ref _checkPanelH,
            ctx.Px(420f), w =>
            {
                using (ctx.HeadingFont?.Push())
                {
                    VgUi.Wrapped(ctx, $"{name}'s card", VgArt.Accent, w);
                }
                VgUi.Wrapped(ctx, "Marked numbers are pulled. Check if the card wins.", VgArt.Hint, w);
                var count = TicketsOf(name);
                if (count == 0)
                {
                    VgUi.Wrapped(ctx, $"{name} has no ticket.", AetherLove.UI.UiColors.Danger, w);
                }
                if (count > 1)
                {
                    ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
                    var labels = new string[count];
                    for (var i = 0; i < count; i++)
                    {
                        labels[i] = $"Card {i + 1}";
                    }
                    var pick = System.Math.Clamp(_checkTicket - 1, 0, count - 1);
                    VgUi.Choice(ctx, "bgCheckPick", labels, ref pick, w);
                    _checkTicket = pick + 1;
                }
                if (count > 0)
                {
                    ImGui.Dummy(new Vector2(0f, ctx.Px(4f)));
                    var ticket = System.Math.Clamp(_checkTicket, 1, count);
                    var numbers = BingoCards.Card(_gameId, name, ticket);
                    DrawCard(ctx, $"bgCheckCard{ticket}", numbers, w,
                        cell => cell == BingoCards.FreeCell || _pulled.Contains(numbers[cell]), _ => -1d, false, indent: false,
                        maxCard: 280f);
                }
                ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
                if (call is { State: CallState.Waiting })
                {
                    if (VgUi.Button(ctx, $"Mark {name} as a winner##bgWin", w, primary: true))
                    {
                        call.State = CallState.Won;
                        close = true;
                    }
                    if (VgUi.Button(ctx, "Not a bingo##bgRefuse", w))
                    {
                        Refuse(call);
                        close = true;
                    }
                }
                if (VgUi.Button(ctx, "Close##bgCheckClose", w))
                {
                    close = true;
                }
            }, panelColor: VgArt.PanelFill, borderColor: VgArt.MutedAccent, panelWidth: panelW);
        if (dismissed || close)
        {
            _checking = null;
        }
    }

    private static string Gil(OsAppContext ctx, long amount) => amount.ToString("N0", ctx.Culture);
}
