using MessagePack;

namespace AetherLove.Shared.Gifs;

/// <summary>A GIF picked from the Klipy catalog, carried by reference: every viewer loads
/// <see cref="Url"/> straight from Klipy's CDN, and nothing ever uploads or re-hosts the bytes.
/// <see cref="GifRules.IsValid"/> gates it on the server at send and on every client before a fetch.</summary>
[MessagePackObject(keyAsPropertyName: true)]
public sealed record GifRefDto(
    string Slug,
    string Url,
    int Width,
    int Height);

/// <summary>The account's GIF search access: the Klipy app key and the anonymous customer id Klipy asks
/// for. Null key means GIFs are switched off server-side.</summary>
[MessagePackObject(keyAsPropertyName: true)]
public sealed record GifAccessDto(
    string? AppKey,
    string CustomerId);
