using System.Threading;
using System.Threading.Tasks;
using AetherLove.Shared.VenueGames;
using Microsoft.AspNetCore.SignalR.Client;

namespace AetherLove.Services.Hub;

/// <summary>Venue Games Poker: the server deals, so every table change is one of these calls. Each throws like every
/// other passthrough when there is no connection; the caller catches.</summary>
public sealed partial class AetherHubContext
{
    /// <summary>Calls one Poker hub method by name with its arguments and returns the table reply.</summary>
    public async Task<PokerReplyDto> PokerAsync(string method, object?[] args, CancellationToken ct = default) =>
        await (await ConnAsync(ct)).InvokeCoreAsync<PokerReplyDto>(method, args, ct).ConfigureAwait(false);

    public async Task<PokerError> PokerCloseAsync(System.Guid tableId, CancellationToken ct = default) =>
        await (await ConnAsync(ct)).InvokeAsync<PokerError>("PokerCloseAsync", tableId, ct).ConfigureAwait(false);
}
