using System;
using System.IO;
using System.Threading.Tasks;
using AetherLove.Config;
using AetherLove.Emoji;
using AetherLove.Navigation;
using AetherLove.Screens;
using AetherLove.Services;
using AetherLove.Services.Auth;
using AetherLove.Services.Localization;
using AetherLove.Services.Hub;
using AetherLove.Services.Signal;
using AetherLove.UI;
using AetherLove.Windows;
using AetherOS.Shell;
using Dalamud.Game;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AetherLove;

/// <summary>Plugin entry point.</summary>
public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static ITextureProvider TextureProvider { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IGameConfig GameConfig { get; private set; } = null!;
    [PluginService] internal static INotificationManager NotificationManager { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IDtrBar DtrBar { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IAddonLifecycle AddonLifecycle { get; private set; } = null!;
    [PluginService] internal static IMarketBoard MarketBoard { get; private set; } = null!;
    [PluginService] internal static IContextMenu ContextMenu { get; private set; } = null!;
    [PluginService] internal static IKeyState KeyState { get; private set; } = null!;
    [PluginService] internal static ITargetManager TargetManager { get; private set; } = null!;
    [PluginService] internal static IPartyList PartyList { get; private set; } = null!;
    [PluginService] internal static ISigScanner SigScanner { get; private set; } = null!;
    [PluginService] internal static IGameInteropProvider GameInterop { get; private set; } = null!;
    [PluginService] internal static IToastGui ToastGui { get; private set; } = null!;

    internal static string ServerBaseUrl => AetherLove.Shared.AetherConstants.ServerBaseUrl;

    internal static Configuration Configuration { get; private set; } = null!;
    internal static EmojiService EmojiService { get; private set; } = null!;

    private readonly IHost _host;

    public Plugin()
    {
        Configuration = LoadConfiguration();

        UiHost.Initialise(PluginInterface, Log, TextureProvider, GameConfig,
            DataManager, ObjectTable, ClientState, Configuration);

        UiScale.Apply(Configuration.PhoneSize);
        MiniScale.Apply(Configuration.MiniPhoneSize);
        ThemeService.Initialise(Configuration);
        LanguageProvider.Initialise(Configuration);
        EmojiService = new EmojiService();
        UiHost.SetEmojiService(EmojiService);
        // Returning players have the emoji pack on disk already; the asset sync reloads it when it changes.
        EmojiService.Reload();

        var configDir = PluginInterface.ConfigDirectory.FullName;
        if (!Directory.Exists(configDir))
        {
            Directory.CreateDirectory(configDir);
        }

        // Clear image caches left by a prior session (a crash skips the shutdown purge) before anything repopulates them.
        ImageCacheCleaner.PurgeAll();

        _host = new HostBuilder()
            .UseContentRoot(configDir)
            .ConfigureServices(ConfigureServices)
            .Build();

        _ = _host.StartAsync().ContinueWith(t =>
        {
            if (t.IsFaulted && t.Exception is not null)
            {
                Log.Error(t.Exception, "[AetherLove] Host startup failed.");
            }
        }, TaskScheduler.Default);
    }

    private void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton(PluginInterface);
        services.AddSingleton(Log);
        services.AddSingleton(TextureProvider);
        services.AddSingleton(ObjectTable);
        services.AddSingleton(ClientState);
        services.AddSingleton(Framework);
        services.AddSingleton(DataManager);
        services.AddSingleton(CommandManager);
        services.AddSingleton(GameConfig);
        services.AddSingleton(NotificationManager);
        services.AddSingleton(ChatGui);
        services.AddSingleton(DtrBar);

        services.AddSingleton(Configuration);
        services.AddSingleton(new WindowSystem("AetherLove"));
        services.AddSingleton(new ScreenRouter(Screen.Splash));
        services.AddSingleton<NotificationCenter>();
        services.AddSingleton<SiblingBadgeStore>();
        services.AddSingleton<NotificationDispatcher>();
        services.AddSingleton<Services.Signal.INotifier>(sp => sp.GetRequiredService<NotificationDispatcher>());
        services.AddSingleton<Services.Signal.ISignalHost, Services.Signal.SignalHostBridge>();
        services.AddSingleton<PulseService>();
        services.AddSingleton<Services.TomestoneEmoteService>();
        services.AddSingleton<ChatCategoryStore>();
        services.AddSingleton<Widgets.RateLimitModal>();
        services.AddSingleton<Widgets.SaveErrorModal>();
        services.AddSingleton<Widgets.ImageRequirementsModal>();
        services.AddSingleton<Services.Crypto.CryptoService>();
        services.AddSingleton<Services.Crypto.AccountEncryptionService>();
        services.AddSingleton<Services.Crypto.KeyStorageService>();
        services.AddSingleton<ChatEventBus>();
        services.AddSingleton<Services.Chat.ChatCacheStore>();
        services.AddSingleton<Services.Chat.ChatSyncService>();
        services.AddSingleton<Services.Hangouts.HangoutStateService>();
        services.AddSingleton<Services.Messenger.MessengerStore>();
        services.AddSingleton<Services.Messenger.MessengerCryptoService>();
        services.AddSingleton<Services.Messenger.MessengerSyncService>();
        services.AddSingleton<Services.Auth.PassphraseResetFlow>();
        services.AddSingleton<WebpCapabilityProbe>();
        services.AddSingleton<ScreenCaptureService>();
        services.AddSingleton<Widgets.SelfieCaptureOverlay>();
        services.AddSingleton<MaintenanceNoticeService>();

        services.AddSingleton<Services.Endpoints.ServerEndpoints>();

        // The fallback handler times each attempt itself, so these clients carry no timeout of their own.
        services.AddHttpClient<TokenService>(c =>
        {
            c.BaseAddress = new Uri(ServerBaseUrl);
            c.Timeout = System.Threading.Timeout.InfiniteTimeSpan;
        }).AddHttpMessageHandler(sp => new Services.Endpoints.ServerFallbackHandler(
            sp.GetRequiredService<Services.Endpoints.ServerEndpoints>(), Log, retry: true));

        services.AddHttpClient<AuthService>(c =>
        {
            c.BaseAddress = new Uri(ServerBaseUrl);
            c.Timeout = System.Threading.Timeout.InfiniteTimeSpan;
        }).AddHttpMessageHandler(sp => new Services.Endpoints.ServerFallbackHandler(
            sp.GetRequiredService<Services.Endpoints.ServerEndpoints>(), Log, retry: true));

        // A pack download runs for minutes on a slow line; the sync's own cancellation is the only timeout.
        services.AddHttpClient<Services.Assets.AssetLibrary>(c =>
        {
            c.BaseAddress = new Uri(ServerBaseUrl);
            c.Timeout = System.Threading.Timeout.InfiniteTimeSpan;
        }).AddHttpMessageHandler(sp => new Services.Endpoints.ServerFallbackHandler(
            sp.GetRequiredService<Services.Endpoints.ServerEndpoints>(), Log, retry: false));
        services.AddSingleton<Services.Assets.AssetSyncService>();
        services.AddSingleton<Services.Audio.BgmLibrary>();
        services.AddSingleton<Os.AssetUpdateCoordinator>();

        services.AddSingleton<Services.Yapper.YapperNotificationRelay>();
        services.AddSingleton<Services.Yapper.YapperDmCryptoService>();
        services.AddSingleton<AetherSignalService>();
        services.AddSingleton<AetherHubContext>();
        services.AddSingleton<Services.Sparks.SparkActivityReporter>();
        services.AddSingleton<Os.IArcadeRewards, Os.ArcadeRewardsService>();
        services.AddSingleton<Os.IArcadeScores, Os.ArcadeScoresService>();
        services.AddSingleton<Services.Echo.EchoHostLocator>();
        services.AddSingleton<Services.Echo.EchoHostInstaller>();
        services.AddSingleton<Services.Echo.EchoHostClient>();
        services.AddSingleton<Services.Echo.EchoStateService>();
        services.AddSingleton<Services.Together.TogetherStateService>();
        services.AddSingleton<Services.VenueGames.BlackjackPushes>();
        services.AddSingleton<Services.VenueGames.PokerPushes>();
        services.AddSingleton<Services.Together.WayfinderRunStateService>();
        services.AddSingleton<Services.Together.LumiRaceRunStateService>();
        services.AddSingleton<Services.Translation.TranslationService>();
        services.AddSingleton<Services.Echo.EchoSyncEngine>();
        services.AddSingleton<Services.EchoShareContext>();
        services.AddSingleton(sp => new Windows.EchoWindow(
            sp.GetRequiredService<Services.Echo.EchoHostClient>(),
            sp.GetRequiredService<Services.Echo.EchoStateService>(),
            sp.GetRequiredService<Services.Echo.EchoSyncEngine>(),
            sp.GetRequiredService<Services.Echo.EchoHostLocator>(),
            sp.GetRequiredService<Services.Hub.AetherHubContext>(),
            sp.GetRequiredService<Configuration>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<Services.Endpoints.ServerEndpoints>(),
            openTranslationSettings: () =>
            {
                sp.GetRequiredService<MainPluginWindow>().IsOpen = true;
                sp.GetRequiredService<Os.OsShell>().SendIntent("settings",
                    AetherOS.Sdk.OsIntents.Create(AetherOS.Sdk.OsIntents.OpenTranslationSettings));
            }));
        services.AddSingleton<AetherOS.Apps.EchoVidya.IEchoHost, Os.EchoHostService>();
        services.AddSingleton<Os.HousingLotteryWatchService>();
        services.AddSingleton<Os.RealtorPhaseWatchService>();
        services.AddSingleton<Os.EstateWatchService>();
        services.AddSingleton<Services.Patreon.PatreonLinkFlow>();
        services.AddSingleton<SessionBootstrapper>();
        services.AddSingleton<Services.Auth.AccountUnlockService>();
        services.AddSingleton<PendingMatchContext>();
        services.AddSingleton<VenueShareContext>();
        services.AddSingleton<PartyInviteShareContext>();
        services.AddSingleton<HangoutShareContext>();
        services.AddSingleton<NewsShareContext>();
        services.AddSingleton<CalendarShareContext>();
        services.AddSingleton<LevemeteShareContext>();
        services.AddSingleton<MarketShareContext>();
        services.AddSingleton<OwnAvatarCache>();
        services.AddSingleton<OsAvatarCache>();
        services.AddSingleton<AvatarRingService>();
        services.AddSingleton<Services.Store.PremiumThemeService>();
        services.AddSingleton<FlairCatalog>();

        services.AddSingleton<SplashScreen>();
        services.AddSingleton<OsOnboardingScreen>();
        services.AddSingleton<BannedScreen>();
        services.AddSingleton<WarningAcknowledgeScreen>();
        services.AddSingleton<ModeratorMessageScreen>();
        services.AddSingleton<StaffNoticeScreen>();
        services.AddSingleton<AssetUpdateScreen>();
        services.AddSingleton<PassphraseUnlockScreen>();
        services.AddSingleton<EncryptionRecoveryScreen>();
        services.AddSingleton<OfflineScreen>();
        services.AddSingleton<SessionExpiredScreen>();
        services.AddSingleton<OutdatedScreen>();

        services.AddSingleton<Os.AppStorageService>();
        services.AddSingleton<Os.AudioService>();
        services.AddSingleton<Os.ServerBarService>();
        services.AddSingleton<Os.GifService>();
        services.AddSingleton<Os.AppCapabilities>();
        services.AddSingleton<AetherOS.Sdk.IAppCapabilities>(sp => sp.GetRequiredService<Os.AppCapabilities>());
        services.AddSingleton<Os.ISocialBridge, Os.SocialBridgeService>();

        services.AddSingleton<Os.LoveHostService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Love.AetherLoveApp(
            sp.GetRequiredService<Os.LoveHostService>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<AetherHubContext>(),
            sp.GetRequiredService<PendingMatchContext>(),
            sp.GetRequiredService<NotificationCenter>(),
            sp.GetRequiredService<OwnAvatarCache>(),
            sp.GetRequiredService<FlairCatalog>(),
            sp.GetRequiredService<ChatEventBus>(),
            sp.GetRequiredService<Services.Crypto.CryptoService>(),
            sp.GetRequiredService<Services.Crypto.KeyStorageService>(),
            sp.GetRequiredService<Services.Crypto.AccountEncryptionService>(),
            sp.GetRequiredService<ChatCategoryStore>(),
            sp.GetRequiredService<Services.Chat.ChatSyncService>(),
            sp.GetRequiredService<Services.Chat.ChatCacheStore>(),
            sp.GetRequiredService<AetherSignalService>(),
            sp.GetRequiredService<TokenService>(),
            sp.GetRequiredService<SessionBootstrapper>(),
            sp.GetRequiredService<VenueShareContext>(),
            sp.GetRequiredService<HangoutShareContext>(),
            sp.GetRequiredService<NewsShareContext>(),
            sp.GetRequiredService<CalendarShareContext>(),
            sp.GetRequiredService<LevemeteShareContext>(),
            sp.GetRequiredService<MarketShareContext>(),
            sp.GetRequiredService<PartyInviteShareContext>(),
            sp.GetRequiredService<Services.Patreon.PatreonLinkFlow>(),
            sp.GetRequiredService<SiblingBadgeStore>(),
            sp.GetRequiredService<Services.Messenger.MessengerStore>(),
            sp.GetRequiredService<Services.Market.MarketDataService>(),
            sp.GetRequiredService<Services.Market.MarketItemIndex>()));
        services.AddSingleton<Os.SettingsHostService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Settings.SettingsApp(
            () => Services.Localization.Loc.T("common.nav_settings"),
            sp.GetRequiredService<Os.SettingsHostService>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>()));
        services.AddSingleton<Os.ClockAlarmService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Clock.ClockApp(
            () => Services.Localization.Loc.T("os.app_clock"),
            sp.GetRequiredService<Os.ClockAlarmService>()));
        services.AddSingleton<Os.CalendarStoreService>();
        services.AddSingleton<AetherOS.Apps.Calendar.ICalendarStore>(sp => sp.GetRequiredService<Os.CalendarStoreService>());
        services.AddSingleton<Os.TimerScheduleService>();
        services.AddSingleton<AetherOS.Apps.Timers.ITimersHost>(sp => sp.GetRequiredService<Os.TimerScheduleService>());
        services.AddSingleton<Os.RetainerFleetService>();
        services.AddSingleton<AetherOS.Apps.Timers.ITimersRetainers>(sp => sp.GetRequiredService<Os.RetainerFleetService>());
        services.AddSingleton<Services.TimersDtrService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Timers.TimersApp(
            () => Services.Localization.Loc.T("os.app_timers"),
            sp.GetRequiredService<AetherOS.Apps.Timers.ITimersHost>(),
            sp.GetRequiredService<AetherOS.Apps.Timers.ITimersRetainers>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<AetherOS.Sdk.IOsShell>()));
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.EchoVidya.EchoVidyaApp(
            () => Services.Localization.Loc.T("os.app_echo"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<Services.Hub.AetherHubContext>(),
            sp.GetRequiredService<Services.Echo.EchoStateService>(),
            sp.GetRequiredService<AetherOS.Apps.EchoVidya.IEchoHost>(),
            () => sp.GetRequiredService<SessionBootstrapper>().LastConnection?.EchoEnabled != false));
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Sudoku.SudokuApp(
            () => Services.Localization.Loc.T("os.app_sudoku"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<Os.IArcadeRewards>(),
            sp.GetRequiredService<Os.IArcadeScores>()));
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Racooner.RacoonerApp(
            () => Services.Localization.Loc.T("os.app_racooner"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<Os.IArcadeRewards>(),
            sp.GetRequiredService<Os.IArcadeScores>()));
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.SkySwarm.SkySwarmApp(
            () => Services.Localization.Loc.T("os.app_skyswarm"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<Os.IArcadeRewards>(),
            sp.GetRequiredService<Os.IArcadeScores>()));
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Eordle.EordleApp(
            () => Services.Localization.Loc.T("os.app_eordle"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<Os.IArcadeRewards>(),
            sp.GetRequiredService<Os.IArcadeScores>()));
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Doom.DoomApp(
            () => Services.Localization.Loc.T("os.app_doom"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<Os.IArcadeRewards>()));
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Snake.SnakeApp(
            () => Services.Localization.Loc.T("os.app_snake"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<Os.IArcadeRewards>(),
            sp.GetRequiredService<Os.IArcadeScores>()));
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Stacker.StackerApp(
            () => Services.Localization.Loc.T("os.app_stacker"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<Os.IArcadeRewards>(),
            sp.GetRequiredService<Os.IArcadeScores>()));
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Breaker.BreakerApp(
            () => Services.Localization.Loc.T("os.app_breaker"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<Os.IArcadeRewards>(),
            sp.GetRequiredService<Os.IArcadeScores>()));
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.MeteorCommand.MeteorCommandApp(
            () => Services.Localization.Loc.T("os.app_meteor"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<Os.IArcadeRewards>(),
            sp.GetRequiredService<Os.IArcadeScores>()));
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.VoidInvaders.VoidInvadersApp(
            () => Services.Localization.Loc.T("os.app_invaders"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<Os.IArcadeRewards>(),
            sp.GetRequiredService<Os.IArcadeScores>()));
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.MazeMuncher.MazeMuncherApp(
            () => Services.Localization.Loc.T("os.app_muncher"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<Os.IArcadeRewards>(),
            sp.GetRequiredService<Os.IArcadeScores>()));
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Plappy.PlappyApp(
            () => Services.Localization.Loc.T("os.app_plappy"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<Os.IArcadeRewards>(),
            sp.GetRequiredService<Os.IArcadeScores>()));
        services.AddSingleton<Os.WeatherStationService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Weather.WeatherApp(
            () => Services.Localization.Loc.T("os.app_weather"),
            sp.GetRequiredService<Os.WeatherStationService>()));
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Messenger.MessengerApp(
            () => Services.Localization.Loc.T("os.app_messenger"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<Services.Messenger.MessengerStore>(),
            sp.GetRequiredService<Services.Messenger.MessengerSyncService>(),
            sp.GetRequiredService<Services.Messenger.MessengerCryptoService>(),
            sp.GetRequiredService<AetherHubContext>(),
            sp.GetRequiredService<Services.Hangouts.HangoutStateService>(),
            sp.GetRequiredService<VenueShareContext>(),
            sp.GetRequiredService<HangoutShareContext>(),
            sp.GetRequiredService<LevemeteShareContext>(),
            sp.GetRequiredService<Services.Market.MarketDataService>(),
            sp.GetRequiredService<Services.Market.MarketItemIndex>()));
        services.AddSingleton<Os.PlacesHostService>();
        services.AddSingleton<Os.HangoutsHostService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Places.PlacesApp(
            () => Services.Localization.Loc.T("common.nav_places"),
            () => sp.GetRequiredService<SessionBootstrapper>().LastConnection?.PlacesEnabled != false,
            sp.GetRequiredService<Os.PlacesHostService>(),
            sp.GetRequiredService<Os.ISocialBridge>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>()));
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Hangouts.HangoutsApp(
            () => Services.Localization.Loc.T("common.nav_hangouts"),
            () => sp.GetRequiredService<SessionBootstrapper>().LastConnection?.HangoutsEnabled != false,
            sp.GetRequiredService<Os.HangoutsHostService>(),
            sp.GetRequiredService<Os.ISocialBridge>(),
            sp.GetRequiredService<Services.Hangouts.HangoutStateService>()));
        services.AddSingleton<Os.LevemetesHostService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Levemetes.LevemetesApp(
            () => Services.Localization.Loc.T("os.app_levemetes"),
            () => sp.GetRequiredService<SessionBootstrapper>().LastConnection?.LevemetesEnabled != false,
            sp.GetRequiredService<Os.LevemetesHostService>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>()));
        services.AddSingleton<Os.NewsHostService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.News.NewsApp(
            () => Services.Localization.Loc.T("os.app_news_tile"),
            sp.GetRequiredService<Os.NewsHostService>()));
        services.AddSingleton<Services.Market.UniversalisClient>();
        services.AddSingleton<Services.Market.MarketDataService>();
        services.AddSingleton(sp => new Services.Market.MarketItemIndex(
            sp.GetRequiredService<Services.Market.UniversalisClient>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>().Storage("market")));
        services.AddSingleton(sp => new Services.Market.MarketUserStore(
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>().Storage("market")));
        services.AddSingleton(sp => new Services.Market.MarketAlertStore(
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>().Storage("market")));
        services.AddSingleton<Os.MarketDeskService>();
        services.AddSingleton<AetherOS.Apps.Market.IMarketDesk>(sp => sp.GetRequiredService<Os.MarketDeskService>());
        services.AddSingleton<Os.MarketContextMenuService>();
        services.AddSingleton<Services.MarketAlertService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Market.MarketApp(
            () => Services.Localization.Loc.T("os.app_market"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<Services.Market.MarketDataService>(),
            sp.GetRequiredService<Services.Market.MarketItemIndex>(),
            sp.GetRequiredService<Services.Market.MarketUserStore>(),
            sp.GetRequiredService<Services.Market.MarketAlertStore>(),
            sp.GetRequiredService<AetherOS.Apps.Market.IMarketDesk>()));
        services.AddSingleton<Services.Realtor.RealtorDataService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Realtor.RealtorApp(
            () => Services.Localization.Loc.T("os.app_realtor"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<Services.Realtor.RealtorDataService>(),
            sp.GetRequiredService<Os.HousingLotteryWatchService>(),
            sp.GetRequiredService<Os.EstateWatchService>(),
            sp.GetRequiredService<Os.RealtorPhaseWatchService>()));
        services.AddSingleton<AetherOS.Apps.Store.IStoreHost, Os.StoreHostService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Store.StoreApp(
            () => Services.Localization.Loc.T("os.app_store"),
            sp.GetRequiredService<AetherOS.Apps.Store.IStoreHost>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>()));
        services.AddSingleton<AetherOS.Apps.Wallet.IWalletHost, Os.WalletHostService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Wallet.WalletApp(
            () => Services.Localization.Loc.T("os.app_wallet"),
            sp.GetRequiredService<AetherOS.Apps.Wallet.IWalletHost>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>()));
        services.AddSingleton(sp => new AetherOS.Apps.Groove.GrooveSettings(
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>().Storage("groove")));
        services.AddSingleton<Os.GrooveHostService>();
        services.AddSingleton<AetherOS.Apps.Groove.IGrooveHost>(sp => sp.GetRequiredService<Os.GrooveHostService>());
        services.AddSingleton<Os.IOsMediaRemote>(sp => sp.GetRequiredService<Os.GrooveHostService>());
        services.AddSingleton<Services.GrooveDtrService>();
        services.AddSingleton<Services.GrooveAutoMuteService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Groove.GrooveApp(
            () => Services.Localization.Loc.T("os.app_groove"),
            sp.GetRequiredService<AetherOS.Apps.Groove.IGrooveHost>(),
            sp.GetRequiredService<AetherOS.Apps.Groove.GrooveSettings>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>()));
        services.AddSingleton<Os.WayfinderHostService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Wayfinder.WayfinderApp(
            () => Services.Localization.Loc.T("os.app_wayfinder"),
            () => sp.GetRequiredService<SessionBootstrapper>().LastConnection?.WayfinderEnabled != false,
            sp.GetRequiredService<Os.WayfinderHostService>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>()));
        services.AddSingleton<Os.AetherlingHostService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Aetherling.AetherlingApp(
            // The tile takes the creature's name the moment this account has one.
            () => sp.GetRequiredService<Os.AetherlingHostService>().PetName
                  ?? Services.Localization.Loc.T("os.app_aetherling"),
            () => sp.GetRequiredService<SessionBootstrapper>().LastConnection?.AetherlingEnabled != false,
            sp.GetRequiredService<Os.AetherlingHostService>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<AetherLove.Os.IArcadeScores>()));
        services.AddSingleton<Os.YapperHostService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Yapper.YapperApp(
            () => Services.Localization.Loc.T("os.app_yapper"),
            () => sp.GetRequiredService<SessionBootstrapper>().LastConnection?.YapperEnabled != false,
            sp.GetRequiredService<Os.YapperHostService>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<Services.VenueShareContext>(),
            sp.GetRequiredService<Services.LevemeteShareContext>()));
        services.AddSingleton<Os.FeedbackHostService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Feedback.FeedbackApp(
            () => Services.Localization.Loc.T("os.app_feedback"),
            sp.GetRequiredService<Os.FeedbackHostService>()));
        services.AddSingleton<Os.CameraLibraryService>();
        services.AddSingleton<AetherOS.Apps.Camera.ICameraLibrary>(sp => sp.GetRequiredService<Os.CameraLibraryService>());
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Camera.CameraApp(
            () => Services.Localization.Loc.T("os.app_camera"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<AetherOS.Apps.Camera.ICameraLibrary>()));
        services.AddSingleton<Os.PhotoLibraryService>();
        services.AddSingleton<Os.ScreenshotImportService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Photos.PhotosApp(
            () => Services.Localization.Loc.T("os.app_photos"),
            sp.GetRequiredService<Os.PhotoLibraryService>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>()));
        services.AddSingleton<Os.CalendarHostService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Calendar.CalendarApp(
            () => Services.Localization.Loc.T("os.app_calendar"),
            sp.GetRequiredService<Os.CalendarHostService>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<AetherOS.Apps.Calendar.ICalendarStore>()));
        services.AddSingleton<Os.TogetherHostService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Together.TogetherApp(
            () => Services.Localization.Loc.T("os.app_together"),
            sp.GetRequiredService<Os.TogetherHostService>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>()));
        services.AddSingleton<Os.RacerHostService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Racer.RacerApp(
            () => Services.Localization.Loc.T("os.app_racer"),
            sp.GetRequiredService<Os.RacerHostService>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>()));
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Notes.NotesApp(
            () => Services.Localization.Loc.T("os.app_notes"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>()));
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.Calculator.CalculatorApp(
            () => Services.Localization.Loc.T("os.app_calculator"),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>()));
#if DEBUG
        // Venue Games is held back from Release builds until it has been tested in game. Nothing outside this
        // block may require VenueGamesHostService, or a Release build fails to start.
        services.AddSingleton<Os.VenueGamesHostService>();
        services.AddSingleton<AetherOS.Sdk.IAetherApp>(sp => new AetherOS.Apps.VenueGames.VenueGamesApp(
            () => Services.Localization.Loc.T("os.app_venuegames"),
            sp.GetRequiredService<Os.VenueGamesHostService>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            sp.GetRequiredService<AetherOS.Sdk.IOsShell>()));
#endif
        services.AddSingleton<Os.IOsAccountInfo, Os.OsAccountInfo>();
        services.AddSingleton<Os.IOsTogether, Os.OsTogetherService>();
        services.AddAetherOsShell();

        services.AddSingleton<MainPluginWindow>();
        services.AddSingleton<MiniWindow>();
        services.AddSingleton(sp => new PartyDockWindow(
            sp.GetRequiredService<Os.IOsTogether>(),
            sp.GetRequiredService<AetherOS.Sdk.IAppCapabilities>(),
            openPhone: () =>
            {
                // The party card lives on the widget page now, so the dock opens the phone there rather
                // than on the shade it used to pin to.
                sp.GetRequiredService<MainPluginWindow>().IsOpen = true;
                sp.GetRequiredService<Navigation.ScreenRouter>().Navigate(Navigation.Screen.Home);
                sp.GetRequiredService<HomeScreen>().ShowPage(-1);
            },
            openTranslationSettings: () =>
            {
                sp.GetRequiredService<MainPluginWindow>().IsOpen = true;
                sp.GetRequiredService<Os.OsShell>().SendIntent("settings",
                    AetherOS.Sdk.OsIntents.Create(AetherOS.Sdk.OsIntents.OpenTranslationSettings));
            },
            openNotice: line =>
            {
                // A tapped activity notice follows the host: the room by its join intent, the hunt by
                // opening the app, whose foreground lands on the party run by itself.
                sp.GetRequiredService<MainPluginWindow>().IsOpen = true;
                var shell = sp.GetRequiredService<Os.OsShell>();
                if (line.Kind == "echo" && line.RefId is { } roomId && line.Code is { Length: > 0 } code)
                {
                    shell.SendIntent("echo", AetherOS.Sdk.OsIntents.CreateRoomJoin(AetherOS.Sdk.OsIntents.EchoJoin, roomId, code));
                }
                else if (line.Kind is { Length: > 0 } appId)
                {
                    shell.OpenApp(appId);
                }
            }));
        services.AddSingleton<SkinPreviewWindow>();
        services.AddSingleton<Services.DtrBarService>();
        services.AddSingleton<ChangelogWindow>();
        services.AddSingleton<DebugWindow>();
        services.AddSingleton<AetherlingDebugWindow>();

        services.AddSingleton<AetherLoveBootstrap>();
        services.AddHostedService(sp => sp.GetRequiredService<AetherLoveBootstrap>());
    }

    /// <summary>Loads the persisted config, rewriting legacy assembly tokens on disk.</summary>
    private static Configuration LoadConfiguration()
    {
        try
        {
            var file = PluginInterface.ConfigFile;
            if (file is { Exists: true })
            {
                var text = File.ReadAllText(file.FullName);
                var cfg = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(
                    text,
                    new Newtonsoft.Json.JsonSerializerSettings
                    {
                        TypeNameHandling = Newtonsoft.Json.TypeNameHandling.All,
                        SerializationBinder = new PluginContextBinder(),
                    });
                if (cfg is not null)
                {
                    // Migrate legacy assembly tokens to AetherLove.AppKit.
                    if (text.Contains(", AetherLovePlugin\"", StringComparison.Ordinal)
                        || text.Contains(", AetherLove.ClientCore\"", StringComparison.Ordinal))
                    {
                        var fixedText = System.Text.RegularExpressions.Regex.Replace(
                            text,
                            "(\"AetherLove\\.Config\\.[^\"]+?), (?:AetherLovePlugin|AetherLove\\.ClientCore)\"",
                            "$1, AetherLove.AppKit\"");
                        File.WriteAllText(file.FullName, fixedText);
                        Log.Information("[AetherLove] Migrated config type names to AetherLove.AppKit.");
                    }
                    return cfg;
                }
            }
        }
        catch (Exception ex)
        {
            var file = PluginInterface.ConfigFile;
            if (File.Exists(file.FullName))
            {
                File.Copy(file.FullName, file.FullName + ".unreadable-" + Guid.NewGuid().ToString("N"), overwrite: false);
            }
            Log.Warning(ex, "[AetherLove] Self-load failed; the original file is preserved before trying the Dalamud backup.");
        }

        // Dalamud's loader can serve a ReliableFileStorage BACKUP even when the json itself was deleted, and it
        // deserializes with Newtonsoft's default binder, which cannot resolve types living in the plugin's
        // collectible ALC ("Resolving to a collectible assembly is not supported"). That must never kill the
        // plugin load: a wipe-and-reinstall lands here on purpose and gets a fresh configuration.
        try
        {
            if (PluginInterface.GetPluginConfig() is Configuration cfg)
            {
                return cfg;
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "[AetherLove] Dalamud config load failed; starting with a fresh configuration.");
        }
        return new Configuration();
    }

    /// <summary>Resolves persisted <c>$type</c> tokens against the known assemblies by type name, bypassing assembly mismatches.</summary>
    private sealed class PluginContextBinder : Newtonsoft.Json.Serialization.ISerializationBinder
    {
        private static readonly System.Reflection.Assembly[] Known =
        {
            typeof(Plugin).Assembly,
            typeof(Config.Configuration).Assembly,
            typeof(AetherOS.Sdk.OsConfig).Assembly,
        };

        public Type BindToType(string? assemblyName, string typeName)
        {
            foreach (var asm in Known)
            {
                var t = asm.GetType(typeName, throwOnError: false);
                if (t is not null)
                {
                    return t;
                }
            }
            var full = string.IsNullOrEmpty(assemblyName) ? typeName : typeName + ", " + assemblyName;
            return Type.GetType(full) ?? throw new Newtonsoft.Json.JsonSerializationException("Cannot resolve type " + full);
        }

        public void BindToName(Type serializedType, out string? assemblyName, out string? typeName)
        {
            assemblyName = serializedType.Assembly.GetName().Name;
            typeName = serializedType.FullName;
        }
    }

    public void Dispose()
    {
        try
        {
            _host.StopAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "[AetherLove] Host shutdown failed.");
        }
        finally
        {
            _host.Dispose();
            Services.NotificationSoundPlayer.Stop();
            ImageCacheCleaner.PurgeAll();
        }
    }
}
