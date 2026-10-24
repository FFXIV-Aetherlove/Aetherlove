using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Numerics;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AetherLove.Services;
using AetherLove.Services.Localization;
using AetherLove.Shared.Gifs;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Gif;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace AetherLove.Os;

/// <summary>GIF search and playback over Klipy. Every request goes from this machine straight to Klipy, as
/// their terms require: the server only hands out the app key and an anonymous customer id. Frames are
/// decoded with ImageSharp (no OS codec, so WebP works on Wine too) and uploaded as raw textures, held in
/// memory only and evicted least-recently-drawn first.</summary>
public sealed class GifService : IGifService, IDisposable
{
    private const string ApiBase = "https://api.klipy.com/api/v1/";
    private const string ContentFilter = "low";
    private const int PerPage = 24;
    private const int MaxDownloadBytes = 8 * 1024 * 1024;
    private const int MaxDecodeSide = 360;
    private const long MaxFramePixels = 6_000_000;
    private const int MaxSourceFrames = 240;
    private const long TextureBudgetBytes = 96L * 1024 * 1024;
    private const float MinFrameDelay = 0.02f;
    private const float SlowFrameDelay = 0.1f;
    private const int DisposeAfterFrames = 3;
    private static readonly TimeSpan AccessRetry = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan AccessLifetime = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan FailureRetry = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan IdleEviction = TimeSpan.FromSeconds(90);

    private static readonly HttpClient Http = CreateClient();

    private readonly Services.Hub.AetherHubContext _hub;
    private readonly Config.Configuration _config;
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly List<(IDalamudTextureWrap[] Frames, int DisposeAtFrame)> _retired = new();
    private readonly SemaphoreSlim _decodeGate = new(3);
    private readonly CancellationTokenSource _disposed = new();
    private GifAccessDto? _access;
    private DateTime _accessFetchedUtc = DateTime.MinValue;
    private Task? _accessTask;
    private long _textureBytes;

    public GifService(Services.Hub.AetherHubContext hub, Config.Configuration config)
    {
        _hub = hub;
        _config = config;
    }

    public bool Available
    {
        get
        {
            EnsureAccess();
            return _access?.AppKey is not null;
        }
    }

    public bool Consented => _config.OsSettings.GifsEnabled;

    public void Consent()
    {
        _config.OsSettings.GifsEnabled = true;
        _config.Save();
    }

    public Task<GifPage?> TrendingAsync(int page, CancellationToken ct = default)
        => FetchPageAsync("trending", null, page, ct);

    public Task<GifPage?> SearchAsync(string query, int page, CancellationToken ct = default)
        => string.IsNullOrWhiteSpace(query) ? TrendingAsync(page, ct) : FetchPageAsync("search", query.Trim(), page, ct);

    public void NoteShared(string slug, string? query)
    {
        var access = _access;
        if (access?.AppKey is null || !GifRules.IsValidSlug(slug))
        {
            return;
        }
        var body = new Dictionary<string, string> { ["customer_id"] = access.CustomerId };
        if (!string.IsNullOrWhiteSpace(query))
        {
            body["q"] = query.Trim();
        }
        _ = PostQuietAsync($"{ApiBase}{Uri.EscapeDataString(access.AppKey)}/gifs/share/{slug}", body);
    }

    public void Report(string slug, string reason)
    {
        var access = _access;
        if (access?.AppKey is null || !GifRules.IsValidSlug(slug))
        {
            return;
        }
        var body = new Dictionary<string, string> { ["customer_id"] = access.CustomerId, ["reason"] = reason };
        _ = PostQuietAsync($"{ApiBase}{Uri.EscapeDataString(access.AppKey)}/gifs/report/{slug}", body);
    }

    public GifFrame Frame(string url)
    {
        DrainRetired();
        if (!Consented)
        {
            return new GifFrame(GifLoadState.NeedsConsent, default, Vector2.Zero);
        }
        if (!GifRules.IsAllowedUrl(url))
        {
            return new GifFrame(GifLoadState.Failed, default, Vector2.Zero);
        }

        var now = DateTime.UtcNow;
        if (!_entries.TryGetValue(url, out var entry))
        {
            entry = new Entry();
            _entries[url] = entry;
            StartLoad(url, entry);
        }
        entry.LastDrawnUtc = now;

        if (entry.Frames is { Length: > 0 } frames)
        {
            var index = AccessibilityService.ReduceMotion ? 0 : FrameIndexAt(entry.Delays!, entry.TotalSeconds, ImGui.GetTime());
            return new GifFrame(GifLoadState.Ready, frames[index].Handle, entry.Size);
        }
        if (entry.Failed)
        {
            if (now - entry.FailedAtUtc > FailureRetry)
            {
                entry.Failed = false;
                StartLoad(url, entry);
            }
            else
            {
                return new GifFrame(GifLoadState.Failed, default, Vector2.Zero);
            }
        }
        return new GifFrame(GifLoadState.Loading, default, Vector2.Zero);
    }

    public void Dispose()
    {
        _disposed.Cancel();
        foreach (var entry in _entries.Values)
        {
            DisposeFrames(entry.Frames);
        }
        _entries.Clear();
        foreach (var (frames, _) in _retired)
        {
            DisposeFrames(frames);
        }
        _retired.Clear();
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        var version = "dev";
        try
        {
            version = UiHost.PluginInterface.Manifest.AssemblyVersion.ToString();
        }
        catch
        {
            // UiHost is not initialised under tests; the fallback UA is fine there.
        }
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", $"AetherOS/{version}");
        return client;
    }

    private void EnsureAccess()
    {
        if (_accessTask is { IsCompleted: false })
        {
            return;
        }
        var age = DateTime.UtcNow - _accessFetchedUtc;
        if (_access is not null ? age < AccessLifetime : age < AccessRetry)
        {
            return;
        }
        _accessFetchedUtc = DateTime.UtcNow;
        _accessTask = FetchAccessAsync();
    }

    private async Task FetchAccessAsync()
    {
        try
        {
            _access = await _hub.GetGifAccessAsync(_disposed.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            UiHost.Log.Debug($"[Gifs] access fetch failed: {ex.Message}");
        }
    }

    private static string Locale()
    {
        return LanguageProvider.CurrentCulture.TwoLetterISOLanguageName switch
        {
            "de" => "de",
            "es" => "es",
            "fr" => "fr",
            "pt" => "br",
            "ru" => "ru",
            _ => "us",
        };
    }

    private async Task<GifPage?> FetchPageAsync(string endpoint, string? query, int page, CancellationToken ct)
    {
        EnsureAccess();
        if (_accessTask is { } pending)
        {
            await pending.ConfigureAwait(false);
        }
        var access = _access;
        if (access?.AppKey is null)
        {
            return null;
        }

        var url = $"{ApiBase}{Uri.EscapeDataString(access.AppKey)}/gifs/{endpoint}?page={Math.Max(1, page)}&per_page={PerPage}"
            + $"&customer_id={Uri.EscapeDataString(access.CustomerId)}&locale={Locale()}"
            + $"&content_filter={ContentFilter}&format_filter=webp,gif";
        if (query is not null)
        {
            url += $"&q={Uri.EscapeDataString(query)}";
        }

        try
        {
            using var response = await Http.GetAsync(url, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                UiHost.Log.Debug($"[Gifs] {endpoint} returned {(int)response.StatusCode}");
                return null;
            }
            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            return ParsePage(doc.RootElement);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            UiHost.Log.Debug($"[Gifs] {endpoint} failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>Reads Klipy's page shape (data.data[], each with a file.{hd,md,sm,xs}.{webp,gif} ladder) and keeps
    /// only items whose chosen URLs pass <see cref="GifRules"/>, so nothing off the CDN is ever shown or sent.</summary>
    internal static GifPage? ParsePage(JsonElement root)
    {
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("data", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var list = new List<GifItem>();
        foreach (var item in items.EnumerateArray())
        {
            if (item.TryGetProperty("type", out var type) && type.GetString() is { } kind && kind != "gif")
            {
                continue;
            }
            var slug = item.TryGetProperty("slug", out var s) ? s.GetString() : null;
            var title = item.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
            if (slug is null || !GifRules.IsValidSlug(slug) || !item.TryGetProperty("file", out var file))
            {
                continue;
            }
            var full = PickFile(file, "md") ?? PickFile(file, "hd") ?? PickFile(file, "sm");
            var preview = PickFile(file, "sm") ?? PickFile(file, "xs") ?? full;
            if (full is null || preview is null)
            {
                continue;
            }
            var reference = new GifRefDto(slug, full.Value.Url, full.Value.Width, full.Value.Height);
            if (!GifRules.IsValid(reference) || !GifRules.IsAllowedUrl(preview.Value.Url))
            {
                continue;
            }
            list.Add(new GifItem(slug, title, full.Value.Url, full.Value.Width, full.Value.Height,
                preview.Value.Url, preview.Value.Width, preview.Value.Height));
        }

        var hasNext = data.TryGetProperty("has_next", out var next) && next.ValueKind == JsonValueKind.True;
        return new GifPage(list, hasNext);
    }

    private static (string Url, int Width, int Height)? PickFile(JsonElement file, string size)
    {
        if (!file.TryGetProperty(size, out var tier) || tier.ValueKind != JsonValueKind.Object)
        {
            return null;
        }
        foreach (var format in new[] { "webp", "gif" })
        {
            if (tier.TryGetProperty(format, out var f) && f.ValueKind == JsonValueKind.Object
                && f.TryGetProperty("url", out var u) && u.GetString() is { Length: > 0 } url
                && f.TryGetProperty("width", out var w) && w.TryGetInt32(out var width)
                && f.TryGetProperty("height", out var h) && h.TryGetInt32(out var height))
            {
                return (url, width, height);
            }
        }
        return null;
    }

    private async Task PostQuietAsync(string url, Dictionary<string, string> body)
    {
        try
        {
            using var response = await Http.PostAsJsonAsync(url, body, _disposed.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            UiHost.Log.Debug($"[Gifs] post failed: {ex.Message}");
        }
    }

    private void StartLoad(string url, Entry entry)
    {
        entry.Loading = true;
        var token = _disposed.Token;
        _ = Task.Run(async () =>
        {
            await _decodeGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var bytes = await DownloadAsync(url, token).ConfigureAwait(false);
                var (pixels, width, height, delays) = Decode(bytes);
                var wraps = new List<IDalamudTextureWrap>(pixels.Length);
                var spec = RawImageSpecification.Rgba32(width, height);
                try
                {
                    foreach (var frame in pixels)
                    {
                        wraps.Add(await UiHost.TextureProvider
                            .CreateFromRawAsync(spec, frame, "AetherOS.Gif", token)
                            .ConfigureAwait(false));
                    }
                    token.ThrowIfCancellationRequested();
                }
                catch
                {
                    DisposeFrames(wraps.ToArray());
                    throw;
                }
                entry.Pending = new LoadResult(wraps.ToArray(), delays, new Vector2(width, height));
            }
            catch (OperationCanceledException)
            {
                entry.PendingFailed = true;
            }
            catch (Exception ex)
            {
                UiHost.Log.Debug($"[Gifs] load failed for {url}: {ex.Message}");
                entry.PendingFailed = true;
            }
            finally
            {
                _decodeGate.Release();
            }
        }, token);
    }

    private static async Task<byte[]> DownloadAsync(string url, CancellationToken ct)
    {
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is > MaxDownloadBytes)
        {
            throw new InvalidOperationException("GIF too large");
        }
        var bytes = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        if (bytes.Length > MaxDownloadBytes)
        {
            throw new InvalidOperationException("GIF too large");
        }
        return bytes;
    }

    /// <summary>Decodes every frame, scales them to fit <see cref="MaxDecodeSide"/>, then keeps every Nth frame so
    /// the whole animation stays under <see cref="MaxFramePixels"/>, folding a dropped frame's delay into the kept
    /// one before it so playback speed is unchanged.</summary>
    internal static (byte[][] Pixels, int Width, int Height, float[] Delays) Decode(byte[] bytes)
    {
        var options = new DecoderOptions { MaxFrames = MaxSourceFrames };
        using var image = Image.Load<Rgba32>(options, bytes);
        var format = image.Metadata.DecodedImageFormat;
        var rawDelays = new float[image.Frames.Count];
        for (var i = 0; i < rawDelays.Length; i++)
        {
            var delay = format is WebpFormat
                ? image.Frames[i].Metadata.GetWebpMetadata().FrameDelay / 1000f
                : image.Frames[i].Metadata.GetGifMetadata().FrameDelay / 100f;
            rawDelays[i] = delay < MinFrameDelay ? SlowFrameDelay : delay;
        }

        if (image.Width > MaxDecodeSide || image.Height > MaxDecodeSide)
        {
            image.Mutate(x => x.Resize(new ResizeOptions { Size = new Size(MaxDecodeSide, MaxDecodeSide), Mode = ResizeMode.Max }));
        }

        var framePixels = (long)image.Width * image.Height;
        var keepEvery = 1;
        if (framePixels * rawDelays.Length > MaxFramePixels)
        {
            var fit = Math.Max(1L, MaxFramePixels / framePixels);
            keepEvery = (int)((rawDelays.Length + fit - 1) / fit);
        }

        var kept = (rawDelays.Length + keepEvery - 1) / keepEvery;
        var pixels = new byte[kept][];
        var delays = new float[kept];
        for (var k = 0; k < kept; k++)
        {
            var start = k * keepEvery;
            var end = Math.Min(start + keepEvery, rawDelays.Length);
            for (var i = start; i < end; i++)
            {
                delays[k] += rawDelays[i];
            }
            var buffer = new byte[checked(image.Width * image.Height * 4)];
            image.Frames[start].CopyPixelDataTo(buffer);
            pixels[k] = buffer;
        }
        return (pixels, image.Width, image.Height, delays);
    }

    private static int FrameIndexAt(float[] delays, float total, double time)
    {
        if (delays.Length <= 1 || total <= 0f)
        {
            return 0;
        }
        var wrapped = (float)(time % total);
        var accumulated = 0f;
        for (var i = 0; i < delays.Length; i++)
        {
            accumulated += delays[i];
            if (wrapped < accumulated)
            {
                return i;
            }
        }
        return delays.Length - 1;
    }

    /// <summary>Adopts finished loads, evicts idle and over-budget entries and disposes retired frames once no
    /// frame still in flight can reference them. Runs on the draw thread from <see cref="Frame"/>.</summary>
    private void DrainRetired()
    {
        var frame = ImGui.GetFrameCount();
        if (frame == _lastDrainFrame)
        {
            return;
        }
        _lastDrainFrame = frame;

        var now = DateTime.UtcNow;
        foreach (var entry in _entries.Values)
        {
            if (entry.Pending is { } done)
            {
                entry.Pending = null;
                entry.Frames = done.Frames;
                entry.Delays = done.Delays;
                entry.TotalSeconds = done.Delays.Sum();
                entry.Size = done.Size;
                entry.Bytes = (long)done.Size.X * (long)done.Size.Y * 4 * done.Frames.Length;
                entry.Loading = false;
                _textureBytes += entry.Bytes;
            }
            else if (entry.PendingFailed)
            {
                entry.PendingFailed = false;
                entry.Loading = false;
                entry.Failed = true;
                entry.FailedAtUtc = now;
            }
        }

        List<string>? evict = null;
        foreach (var (url, entry) in _entries)
        {
            if (!entry.Loading && now - entry.LastDrawnUtc > IdleEviction)
            {
                (evict ??= new List<string>()).Add(url);
            }
        }
        if (_textureBytes > TextureBudgetBytes)
        {
            foreach (var (url, entry) in _entries.Where(e => e.Value.Frames is not null).OrderBy(e => e.Value.LastDrawnUtc))
            {
                if (_textureBytes <= TextureBudgetBytes || now - entry.LastDrawnUtc < TimeSpan.FromSeconds(1))
                {
                    break;
                }
                (evict ??= new List<string>()).Add(url);
                _textureBytes -= entry.Bytes;
                entry.Bytes = 0;
            }
        }
        if (evict is not null)
        {
            foreach (var url in evict.Distinct())
            {
                var entry = _entries[url];
                _entries.Remove(url);
                _textureBytes -= entry.Bytes;
                if (entry.Frames is not null)
                {
                    _retired.Add((entry.Frames, frame + DisposeAfterFrames));
                }
            }
        }

        for (var i = _retired.Count - 1; i >= 0; i--)
        {
            if (_retired[i].DisposeAtFrame <= frame)
            {
                DisposeFrames(_retired[i].Frames);
                _retired.RemoveAt(i);
            }
        }
    }

    private int _lastDrainFrame = -1;

    private static void DisposeFrames(IDalamudTextureWrap[]? frames)
    {
        if (frames is null)
        {
            return;
        }
        foreach (var wrap in frames)
        {
            wrap.Dispose();
        }
    }

    private sealed class Entry
    {
        public IDalamudTextureWrap[]? Frames;
        public float[]? Delays;
        public float TotalSeconds;
        public Vector2 Size;
        public long Bytes;
        public bool Loading;
        public bool Failed;
        public DateTime FailedAtUtc;
        public DateTime LastDrawnUtc;
        public volatile LoadResult? Pending;
        public volatile bool PendingFailed;
    }

    private sealed record LoadResult(IDalamudTextureWrap[] Frames, float[] Delays, Vector2 Size);
}
