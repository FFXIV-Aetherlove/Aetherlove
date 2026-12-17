using System;
using AetherLove.Shared.VenueGames;

namespace AetherLove.Services.VenueGames;

/// <summary>The server's Poker pushes, raised on the SignalR thread. Each table push is this phone's own copy, with
/// only its own hole cards. Listeners park what they get and apply it on the draw thread; nothing here touches
/// ImGui. A reconnect is announced by <see cref="BlackjackPushes.Reconnected"/>.</summary>
public sealed class PokerPushes
{
    public event Action<PokerTableDto>? TableChanged;

    public event Action<Guid>? TableClosed;

    public void RaiseTable(PokerTableDto table) => TableChanged?.Invoke(table);

    public void RaiseClosed(Guid tableId) => TableClosed?.Invoke(tableId);
}
