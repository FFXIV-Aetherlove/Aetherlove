using System;
using System.Threading;
using System.Threading.Tasks;
using AetherLove.Shared.Polls;
using AetherLove.Shared.Profile.Enums;
using Microsoft.AspNetCore.SignalR.Client;

namespace AetherLove.Services.Hub;

/// <summary>Poll engine passthroughs, shared by News (community poll announcements) and Yapper's poll cards.</summary>
public sealed partial class AetherHubContext
{
    public async Task<PollDto?> GetPollAsync(Guid pollId, Language language, CancellationToken ct = default) =>
        await (await ConnAsync(ct)).InvokeAsync<PollDto?>("GetPollAsync", pollId, language, ct).ConfigureAwait(false);

    public async Task<PollDto> VotePollAsync(Guid pollId, Guid[] optionIds, Language language, CancellationToken ct = default) =>
        await (await ConnAsync(ct)).InvokeAsync<PollDto>("VotePollAsync", pollId, optionIds, language, ct).ConfigureAwait(false);

    public async Task<PollDto> SetPollCommentAsync(Guid pollId, string? text, Language language, CancellationToken ct = default) =>
        await (await ConnAsync(ct)).InvokeAsync<PollDto>("SetPollCommentAsync", pollId, text, language, ct).ConfigureAwait(false);
}
