namespace AetherLove.Shared;

/// <summary>Build-time constants shared between the plugin and the server.</summary>
public static class AetherConstants
{
#if DEBUG
    //public const string ServerBaseUrl = "https://localhost:7246/";
    //public const string ServerBaseUrl = "https://apialpha.aetherlove.space/";
    public const string ServerBaseUrl = "https://api-beta.aether-os.space/";
    public const string FallbackServerBaseUrl = "https://api-beta-fallback.aether-os.space/";
    //public const string ServerBaseUrl = "https://api.aether-os.space/";
#else
    public const string ServerBaseUrl = "https://api.aether-os.space/";
    public const string FallbackServerBaseUrl = "https://api-fallback.aether-os.space/";
#endif

    /// <summary>Public Patreon campaign page URL.</summary>
    public const string PatreonCampaignUrl = "https://www.patreon.com/cw/FFXIV_Aether";
}
