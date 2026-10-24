using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin.Services;

namespace AetherLove.Services.Endpoints;

/// <summary>Points every request of its HttpClient at <see cref="ServerEndpoints.Current"/>. With
/// <c>retry</c> on, a request whose route fails is tried once more on the primary and then on the fallback,
/// and a fallback answer moves the whole session over. The client's own timeout must be infinite: the
/// handler applies <see cref="ServerEndpoints.AttemptTimeout"/> to each attempt instead.</summary>
public sealed class ServerFallbackHandler : DelegatingHandler
{
    private readonly ServerEndpoints _endpoints;
    private readonly IPluginLog _log;
    private readonly bool _retry;

    public ServerFallbackHandler(ServerEndpoints endpoints, IPluginLog log, bool retry)
    {
        _endpoints = endpoints;
        _log = log;
        _retry = retry;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (request.RequestUri is null)
        {
            return await base.SendAsync(request, ct).ConfigureAwait(false);
        }

        if (!_retry || !_endpoints.CanFallBack)
        {
            request.RequestUri = _endpoints.Rebase(request.RequestUri, _endpoints.Current);
            if (!_retry)
            {
                return await base.SendAsync(request, ct).ConfigureAwait(false);
            }
            return await SendOnceAsync(request, ct).ConfigureAwait(false);
        }

        if (request.Content is not null)
        {
            await request.Content.LoadIntoBufferAsync().ConfigureAwait(false);
        }

        var targets = new[] { _endpoints.Primary, _endpoints.Primary, _endpoints.Fallback };
        for (var i = 0; i < targets.Length; i++)
        {
            var last = i == targets.Length - 1;
            var attempt = Clone(request, _endpoints.Rebase(request.RequestUri, targets[i]));
            try
            {
                var response = await SendOnceAsync(attempt, ct).ConfigureAwait(false);
                if (!last && ServerEndpoints.IsGatewayFailure(response.StatusCode))
                {
                    _log.Warning("[ServerEndpoints] {Path} answered {Status} on attempt {Attempt}.",
                        request.RequestUri.AbsolutePath, (int)response.StatusCode, i + 1);
                    response.Dispose();
                    continue;
                }
                if (last && !ServerEndpoints.IsGatewayFailure(response.StatusCode))
                {
                    _log.Information("[ServerEndpoints] Primary host unreachable; using the fallback host for this session.");
                    _endpoints.SwitchToFallback();
                }
                return response;
            }
            catch (Exception ex) when (!last && ServerEndpoints.IsUnreachable(ex, ct))
            {
                _log.Warning("[ServerEndpoints] {Path} failed on attempt {Attempt}: {Error}",
                    request.RequestUri.AbsolutePath, i + 1, ex.Message);
            }
        }

        throw new InvalidOperationException("Unreachable: the last attempt returns or throws.");
    }

    private async Task<HttpResponseMessage> SendOnceAsync(HttpRequestMessage request, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ServerEndpoints.AttemptTimeout);
        try
        {
            return await base.SendAsync(request, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"No answer from {request.RequestUri?.Host} within {ServerEndpoints.AttemptTimeout.TotalSeconds:0}s.");
        }
    }

    /// <summary>A request message can be sent only once. The clone shares the buffered content, so it is
    /// deliberately never disposed: disposing it would dispose the original's content too.</summary>
    private static HttpRequestMessage Clone(HttpRequestMessage source, Uri uri)
    {
        var clone = new HttpRequestMessage(source.Method, uri)
        {
            Content = source.Content,
            Version = source.Version,
            VersionPolicy = source.VersionPolicy,
        };
        foreach (KeyValuePair<string, IEnumerable<string>> header in source.Headers)
        {
            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }
        foreach (var option in source.Options)
        {
            ((IDictionary<string, object?>)clone.Options)[option.Key] = option.Value;
        }
        return clone;
    }
}
