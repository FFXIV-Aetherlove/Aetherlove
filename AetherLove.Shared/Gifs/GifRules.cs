using System;

namespace AetherLove.Shared.Gifs;

/// <summary>The one gate on a <see cref="GifRefDto"/>, shared by the server at send and every client before it
/// fetches. A GIF URL is loaded by every viewer, so a URL outside Klipy's CDN would hand a sender each viewer's
/// IP address; this check is what stops a modified client from doing that.</summary>
public static class GifRules
{
    public const int MaxSlugLength = 128;
    public const int MaxUrlLength = 512;
    public const int MaxDimension = 2048;

    /// <summary>KLIPY's privacy policy, linked wherever the phone asks a player to turn GIFs on.</summary>
    public const string PrivacyPolicyUrl = "https://klipy.com/support/privacy-policy";

    private static readonly string[] AllowedHosts =
    {
        "static.klipy.com",
        "static1.klipy.com",
        "static2.klipy.com",
    };

    public static bool IsValid(GifRefDto? gif)
    {
        if (gif is null)
        {
            return false;
        }

        return IsValidSlug(gif.Slug)
            && IsAllowedUrl(gif.Url)
            && gif.Width > 0 && gif.Width <= MaxDimension
            && gif.Height > 0 && gif.Height <= MaxDimension;
    }

    public static bool IsValidSlug(string? slug)
    {
        if (string.IsNullOrEmpty(slug) || slug.Length > MaxSlugLength)
        {
            return false;
        }

        foreach (var c in slug)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_'))
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsAllowedUrl(string? url)
    {
        if (string.IsNullOrEmpty(url) || url.Length > MaxUrlLength)
        {
            return false;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        return Array.IndexOf(AllowedHosts, uri.Host.ToLowerInvariant()) >= 0;
    }
}
