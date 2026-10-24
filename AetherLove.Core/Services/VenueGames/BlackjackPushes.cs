using System;
using AetherLove.Shared.VenueGames;

namespace AetherLove.Services.VenueGames;

/// <summary>The server's Blackjack pushes, raised on the SignalR thread. Listeners park what they get and apply it
/// on the draw thread; nothing here touches ImGui.</summary>
public sealed class BlackjackPushes
{
    public event Action<BlackjackTableDto>? TableChanged;

    public event Action<Guid>? TableClosed;

    /// <summary>The hub came back after a drop. SignalR forgets group membership with the old connection, so a
    /// phone at a table asks for it again.</summary>
    public event Action? Reconnected;

    public void RaiseTable(BlackjackTableDto table) => TableChanged?.Invoke(table);

    public void RaiseClosed(Guid tableId) => TableClosed?.Invoke(tableId);

    public void RaiseReconnected() => Reconnected?.Invoke();
}
