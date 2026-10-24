using System.Threading;
using System.Threading.Tasks;
using AetherLove.Shared.VenueGames;
using Microsoft.AspNetCore.SignalR.Client;

namespace AetherLove.Services.Hub;

/// <summary>Venue Games Blackjack: the server deals, so every table change is one of these calls. Each throws like
/// every other passthrough when there is no connection; the caller catches.</summary>
public sealed partial class AetherHubContext
{
    /// <summary>Calls one Blackjack hub method by name with its arguments and returns the table reply.</summary>
    public async Task<BlackjackReplyDto> BlackjackAsync(string method, object?[] args, CancellationToken ct = default) =>
        await (await ConnAsync(ct)).InvokeCoreAsync<BlackjackReplyDto>(method, args, ct).ConfigureAwait(false);

    public async Task<BlackjackError> BlackjackCloseAsync(System.Guid tableId, CancellationToken ct = default) =>
        await (await ConnAsync(ct)).InvokeAsync<BlackjackError>("BlackjackCloseAsync", tableId, ct).ConfigureAwait(false);
}
