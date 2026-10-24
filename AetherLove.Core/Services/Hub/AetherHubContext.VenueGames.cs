using System.Threading;
using System.Threading.Tasks;
using AetherLove.Shared.VenueGames;
using Microsoft.AspNetCore.SignalR.Client;

namespace AetherLove.Services.Hub;

/// <summary>Venue Games usage passthrough.</summary>
public sealed partial class AetherHubContext
{
    /// <summary>Sends one batch of usage events. Throws like every other passthrough when there is no
    /// connection or the server refuses the call; the caller catches.</summary>
    public async Task ReportVenueGameEventsAsync(VenueGameEventDto[] events, CancellationToken ct = default) =>
        await (await ConnAsync(ct)).InvokeAsync("ReportVenueGameEventsAsync", events, ct).ConfigureAwait(false);
}
