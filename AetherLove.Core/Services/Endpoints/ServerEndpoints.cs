using System;
using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Threading;
using AetherLove.Shared;

namespace AetherLove.Services.Endpoints;

/// <summary>Which server host the client talks to. Every session starts on the primary host. When sign-in,
/// token refresh or the hub connect fails on the primary twice in a row and the fallback host answers, the
/// rest of the session stays on the fallback. Nothing is persisted: the next plugin load tries the primary
/// again.</summary>
public sealed class ServerEndpoints
{
    /// <summary>Per-attempt limit while a fallback is still possible, so a dead route costs seconds, not minutes.</summary>
    public static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(15);

    private volatile bool _usingFallback;

    public ServerEndpoints()
        : this(new Uri(AetherConstants.ServerBaseUrl), new Uri(AetherConstants.FallbackServerBaseUrl))
    {
    }

    public ServerEndpoints(Uri primary, Uri fallback)
    {
        Primary = primary;
        Fallback = fallback;
    }

    public Uri Primary { get; }

    public Uri Fallback { get; }

    public bool UsingFallback => _usingFallback;

    public Uri Current => _usingFallback ? Fallback : Primary;

    /// <summary>True while the primary is in use and a distinct fallback exists to move to.</summary>
    public bool CanFallBack => !_usingFallback && Primary != Fallback;

    public event Action? SwitchedToFallback;

    public void SwitchToFallback()
    {
        if (_usingFallback)
        {
            return;
        }
        _usingFallback = true;
        SwitchedToFallback?.Invoke();
    }

    /// <summary>Re-bases a request URI built against either host onto <paramref name="target"/>. Any other
    /// URI is returned unchanged.</summary>
    public Uri Rebase(Uri uri, Uri target)
    {
        foreach (var known in new[] { Primary, Fallback })
        {
            if (known.IsBaseOf(uri))
            {
                return new Uri(target, known.MakeRelativeUri(uri));
            }
        }
        return uri;
    }

    /// <summary>True for a failure that says the route to the server is broken (no answer, a reset, a timeout,
    /// or a Cloudflare/gateway error page) rather than the server refusing the request.</summary>
    public static bool IsUnreachable(Exception ex, CancellationToken callerToken)
    {
        if (callerToken.IsCancellationRequested)
        {
            return false;
        }
        return ex switch
        {
            HttpRequestException { StatusCode: { } status } => IsGatewayFailure(status),
            HttpRequestException => true,
            OperationCanceledException => true,
            TimeoutException => true,
            WebSocketException => true,
            System.IO.IOException => true,
            _ => ex.InnerException is not null && IsUnreachable(ex.InnerException, callerToken),
        };
    }

    /// <summary>502, 504 and Cloudflare's 52x/530 codes: the edge answered but could not reach the origin.</summary>
    public static bool IsGatewayFailure(HttpStatusCode status)
    {
        var code = (int)status;
        return code is 502 or 504 or (>= 520 and <= 527) or 530;
    }
}
