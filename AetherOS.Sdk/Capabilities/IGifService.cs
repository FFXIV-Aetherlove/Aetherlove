using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Sdk;

/// <summary>One GIF from the catalog. <see cref="Url"/> is the size a message shows, <see cref="PreviewUrl"/>
/// the smaller one a picker grid shows.</summary>
public sealed record GifItem(
    string Slug,
    string Title,
    string Url,
    int Width,
    int Height,
    string PreviewUrl,
    int PreviewWidth,
    int PreviewHeight);

/// <summary>One page of search or trending results, in the order the catalog returned them.</summary>
public sealed record GifPage(IReadOnlyList<GifItem> Items, bool HasNext);

/// <summary>Where a GIF stands for drawing this frame.</summary>
public enum GifLoadState
{
    /// <summary>The user has not agreed to load GIFs; draw a tap-to-enable placeholder.</summary>
    NeedsConsent,

    /// <summary>Still fetching or decoding.</summary>
    Loading,

    /// <summary><see cref="GifFrame.Texture"/> holds the frame to draw now.</summary>
    Ready,

    /// <summary>The URL is not an allowed GIF host, or the fetch or decode failed.</summary>
    Failed,
}

/// <summary>The frame of an animated GIF to draw this frame, already advanced for the current time.</summary>
public readonly record struct GifFrame(GifLoadState State, ImTextureID Texture, Vector2 Size);

/// <summary>GIF search and playback through Klipy. Client-direct by Klipy's terms: every search and every
/// GIF a player sees is fetched from Klipy by that player's own machine, never through our server. Nothing
/// loads until the user opts in once through <see cref="Consent"/>. Content is capped at PG-13.</summary>
public interface IGifService
{
    /// <summary>Whether GIFs are switched on server-side (a Klipy key is configured).</summary>
    bool Available { get; }

    /// <summary>Whether the user has agreed to load GIFs from Klipy.</summary>
    bool Consented { get; }

    /// <summary>The user accepted the consent explainer: persists the opt-in.</summary>
    void Consent();

    /// <summary>Trending GIFs. Null on any failure.</summary>
    Task<GifPage?> TrendingAsync(int page, CancellationToken ct = default);

    /// <summary>GIFs matching <paramref name="query"/>. Null on any failure.</summary>
    Task<GifPage?> SearchAsync(string query, int page, CancellationToken ct = default);

    /// <summary>Tells Klipy a GIF was sent, which its terms ask for. Fire and forget.</summary>
    void NoteShared(string slug, string? query);

    /// <summary>Reports a GIF to Klipy with one of its reason codes ("nudity", "offensive", "other"...).
    /// Fire and forget.</summary>
    void Report(string slug, string reason);

    /// <summary>The frame of the GIF at <paramref name="url"/> to draw now. Starts the fetch on first call;
    /// shows the first frame only when reduced motion is on. Draw thread only.</summary>
    GifFrame Frame(string url);
}
