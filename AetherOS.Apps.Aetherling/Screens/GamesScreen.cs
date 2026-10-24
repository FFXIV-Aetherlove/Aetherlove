using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using AetherLove.Os;
using AetherLove.Shared.Aetherling;
using AetherLove.Shared.Arcade;
using AetherLove.UI;
using AetherLove.Widgets;
using AetherOS.PetKit.Engine;
using AetherOS.Apps.Aetherling.Screens.Games;
using AetherOS.Apps.Aetherling.Screens.Games.LumiLink;
using AetherOS.Apps.Aetherling.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace AetherOS.Apps.Aetherling.Screens;

/// <summary>Playtime: the little screen behind the pet page's Game door. A soft select hub with one card
/// per game, a gentle 3-2-1, the game itself, and a results moment; the weekly and all-time boards ride
/// the arcade's score system underneath but none of its looks. The companion in these games is a puppet
/// drawn from the shared body: a round of play never lifts its mood or resets its habits, so the creature
/// on the pet page is exactly as the player left it.</summary>
internal sealed class GamesScreen
{
    private const float PadX = 18f;
    private const float CountdownSeconds = 2.4f;

    private enum Phase
    {
        Select,
        Title,
        Countdown,
        Playing,
        Paused,
        Results,
        Leaderboard,
    }

    private readonly IAetherlingHost _host;
    private readonly PetRuntime _runtime;
    private readonly IArcadeScores _scores;
    private readonly IAppStorage _storage;

    /// <summary>Lumi-Link's tiles pick, made on its own panel off the title and handed to the game at
    /// every start.</summary>
    private int _lumiLinkTiles = LumiLinkPieces.RandomTiles;
    private readonly LumiLinkTilesPanel _lumiLinkTilesPanel = new();
    private readonly SoftLeaderboardPanel _leaderboard;
    private readonly CloudHopGame _cloudHop = new();
    private readonly Games.CrystalCatch.CrystalCatchGame _crystalCatch = new();
    private readonly Games.CrystalCatch.CrystalCatchGuide _crystalCatchGuide = new();
    private readonly Games.HillRoll.HillRollGame _hillRoll = new();
    private readonly Games.HillRoll.HillRollGuide _hillRollGuide = new();
    private readonly Games.LumiLink.LumiLinkGame _lumiLink = new();
    private readonly Games.LumiLink.LumiLinkGuide _lumiLinkGuide = new();
    private readonly Games.Gyre.GyreGame _gyre = new();
    private readonly Games.Gyre.GyreGuide _gyreGuide = new();
    private readonly Games.Plummet.PlummetGame _plummet = new();
    private readonly Games.Plummet.PlummetGuide _plummetGuide = new();
    private readonly Games.AetherPop.PopGame _aetherPop = new();
    private readonly Games.AetherPop.PopGuide _aetherPopGuide = new();
    private readonly Games.Booper.BooperGame _booper = new();
    private readonly Games.Booper.BooperGuide _booperGuide = new();
    private readonly Dictionary<ArcadeGame, int> _bests = [];

    /// <summary>Games this shelf has never been opened for. A card wears "New" until its first open, not
    /// until its first score: a run that ends badly is still a game the player has met.</summary>
    private readonly HashSet<ArcadeGame> _unopened = [];

    private Phase _phase = Phase.Select;
    private bool _playedSinceShow;
    private Phase _boardReturn = Phase.Select;
    private IPetGame? _active;
    private ArcadeGame _boardGame = ArcadeGame.CloudHop;
    private AetherlingDto? _core;
    private float _countdown;
    private float _runSeconds;
    private double _lastFrame;
    private bool _submitted;
    private bool _newBest;
    private int _lastScore;
    private bool _bestsLoaded;
    private const float LumiLinkSpeedPerLevel = 0.02f;

    /// <summary>What one Gyre stage adds to its chapter's loop, pitch and tempo together. Five stages a
    /// chapter, so a chapter ends about a seventh faster than it began: audible as the screws tightening,
    /// short of the chipmunk a whole run's worth of climbing would reach.</summary>
    private const float GyreSpeedPerStage = 0.035f;

    private const float GyreMusicPerEndlessStep = 0.02f;

    private const float GyreEndlessMusicCap = 0.30f;

    /// <summary>Aether Pop climbs the same way: a step per round inside its five-round chapter, and the
    /// Final round's own tightenings carry the loop up once there is no next round.</summary>
    private const float PopSpeedPerRound = 0.035f;

    private const float PopMusicPerFinalStep = 0.02f;

    private const float PopFinalMusicCap = 0.30f;

    /// <summary>Booper has one loop for the whole run and climbs it a step per stage; past the halfway
    /// stage every step counts double, so the board at its biggest plays 40% faster than the first
    /// three colours did and the second half of the ladder is where the screws audibly tighten.</summary>
    private const float BooperSpeedPerStage = 0.025f;

    private const int BooperHalfwayStage = 6;

    /// <summary>Crystal Catch's loop races for the whole Attunement and drops back the moment it ends.</summary>
    private const float CrystalCatchBonusMusicSpeed = 1.45f;
    private const float HillRollGlowMusicSpeed = 1.2f;
    private string? _bgmTrack;
    private float _bgmSpeed = 1f;

    /// <summary>On the game list rather than inside one, which is the only phase the app's nav bar may
    /// draw over: a run holds ImGui's active id, and the leaderboard sits over a run paused behind it.</summary>
    public bool AtHub => _phase == Phase.Select;

    /// <summary>Where the first game's card and its trophy corner were last drawn on the hub, for the
    /// tour's rings. Null off the hub.</summary>
    public (Vector2 TL, Vector2 BR)? FirstCardRect { get; private set; }

    public (Vector2 TL, Vector2 BR)? FirstTrophyRect { get; private set; }

    private (Vector2 TL, Vector2 BR) _lastTrophyRect;

    /// <summary>The music switch was flipped. The app owns the stored answer, since the ceremony's own mute
    /// button writes the same one.</summary>
    public event Action<bool>? MuteChanged;

    /// <summary>The music level, for the app to persist beside the mute it already stores.</summary>
    public event Action<float>? VolumeChanged;

    /// <summary>A round is in progress (counting down, playing or paused). The app mirrors this to the
    /// host so the phone battery can never die mid-run.</summary>
    public bool RunActive => _phase is Phase.Countdown or Phase.Playing or Phase.Paused;

    public bool ConsumePlayedSinceShow()
    {
        var played = _playedSinceShow;
        _playedSinceShow = false;
        return played;
    }

    public GamesScreen(IAetherlingHost host, PetRuntime runtime, IArcadeScores scores, IAppStorage storage)
    {
        _host = host;
        _runtime = runtime;
        _scores = scores;
        _storage = storage;
        _lumiLinkTiles = storage.Get<int?>(LumiLinkTilesKey) ?? LumiLinkPieces.RandomTiles;
        _leaderboard = new SoftLeaderboardPanel(scores);
        _tiles = BuildTiles();
    }

    private IPetGame[] AllGames => [_cloudHop, _crystalCatch, _hillRoll, _lumiLink, _gyre, _aetherPop, _booper, _plummet];

    /// <summary>One shelf tile: the art file it wears and the game behind it. A tile with no game is art
    /// and nothing else, which is how a game reaches the shelf before it is playable: it does not open,
    /// carries no board and wears no New pill.</summary>
    private readonly record struct HubTile(string Art, IPetGame? Game, FontAwesomeIcon Fallback);

    private readonly HubTile[] _tiles;

    private HubTile[] BuildTiles()
    {
        var games = AllGames;
        var tiles = new HubTile[games.Length];
        for (var i = 0; i < games.Length; i++)
        {
            tiles[i] = new HubTile(ArtName(games[i].Id), games[i], Fallback(games[i].Id));
        }
        return tiles;
    }

    public void OnShow(AetherlingDto? core)
    {
        _core = core;
        _phase = Phase.Select;
        _playedSinceShow = false;
        _active = null;
        _lastFrame = ImGui.GetTime();
        if (core is not null)
        {
            _runtime.EnsureLoaded(_host.AssetRoot, PetState.FormFolder(core));
            _runtime.ApplyLook(core);
        }
        if (!_bestsLoaded)
        {
            _bestsLoaded = true;
            foreach (var game in AllGames)
            {
                _bests[game.Id] = _storage.Get<int?>(BestKey(game.Id)) ?? 0;
                // A shelf that predates the flag has been played for years: only a game whose badge has
                // never been offered counts as new, and a best score proves it was played before.
                var seen = _storage.Get<bool?>(OpenedKey(game.Id)) ?? _bests[game.Id] > 0;
                if (!seen && NewGames.Contains(game.Id))
                {
                    _unopened.Add(game.Id);
                }
            }
        }
    }

    /// <summary>The screen is no longer on show: the loop goes with it, whatever path led away. Called on
    /// every one of them, so a track can never outlive the game it belongs to.</summary>
    public void OnHide()
    {
        if (_bgmTrack is null)
        {
            return;
        }
        _bgmTrack = null;
        _host.StopBgm();
    }

    private static string BestKey(ArcadeGame game) => $"games.best.{game.ToString().ToLowerInvariant()}";

    private static string OpenedKey(ArcadeGame game) => $"games.opened.{game.ToString().ToLowerInvariant()}";

    /// <summary>Which games are new enough to say so. A game leaves this list when it stops being news;
    /// nothing else on the shelf has ever worn the badge, and an empty list is the resting state.</summary>
    private static readonly ArcadeGame[] NewGames = [ArcadeGame.Gyre, ArcadeGame.AetherPop, ArcadeGame.Booper, ArcadeGame.Plummet];

    private static string NameKey(ArcadeGame game) => $"os.aetherling_game_{game.ToString().ToLowerInvariant()}";

    /// <summary>The game's icon file under the downloaded games pack, without its extension.</summary>
    private static string ArtName(ArcadeGame game) => game.ToString().ToLowerInvariant();

    /// <summary>How the game is played, shown on the countdown where it is about to be needed.</summary>
    private static string HintKey(ArcadeGame game) => $"os.aetherling_game_{game.ToString().ToLowerInvariant()}_hint";

    /// <summary>What the game IS, for its title screen. The shelf itself says only the name and the
    /// week's score; the controls wait for the countdown, where they are about to be needed.</summary>
    private static string BlurbKey(ArcadeGame game) => $"os.aetherling_game_{game.ToString().ToLowerInvariant()}_blurb";

    /// <summary>Each game's own loop, under the plugin's bgm folder.</summary>
    private static string BgmFile(ArcadeGame game) => game switch
    {
        ArcadeGame.CloudHop => "bgm_cloudhop_dreamydandelion.ogg",
        ArcadeGame.CrystalCatch => "bgm_crystall_catch_treasure_trove.ogg",
        ArcadeGame.LumiLink => "bgm_lumi_link.ogg",
        _ => "bgm_hill_roll_firefly_forest.ogg",
    };

    private static FontAwesomeIcon Fallback(ArcadeGame game) => game switch
    {
        ArcadeGame.CloudHop => FontAwesomeIcon.Cloud,
        ArcadeGame.CrystalCatch => FontAwesomeIcon.Gem,
        ArcadeGame.LumiLink => FontAwesomeIcon.Th,
        ArcadeGame.Gyre => FontAwesomeIcon.CircleNotch,
        ArcadeGame.AetherPop => FontAwesomeIcon.Bullseye,
        ArcadeGame.Booper => FontAwesomeIcon.HandPointer,
        ArcadeGame.Plummet => FontAwesomeIcon.AngleDoubleDown,
        _ => FontAwesomeIcon.Mountain,
    };

    /// <summary>Booper's one loop; until it ships, Lumi-Link's stands in so the plumbing precedes the file.</summary>
    private string BooperBgm()
    {
        const string Track = "bgm_booper.ogg";
        return File.Exists(Path.Combine(_host.BgmRoot, Track)) ? Track : "bgm_lumi_link.ogg";
    }

    /// <summary>Plummet's one loop, played as it is: the track carries its own acceleration, so unlike the
    /// siblings nothing here pitches it (owner, 2026-09-19). Cloud Hop's stands in while the file is missing.</summary>
    private string PlummetBgm()
    {
        const string Track = "bgm_plummet.ogg";
        return File.Exists(Path.Combine(_host.BgmRoot, Track)) ? Track : "bgm_cloudhop_dreamydandelion.ogg";
    }

    /// <summary>Gyre swaps its loop per chapter of the ladder; a chapter whose track has not shipped
    /// yet falls back to the first one that exists, so the plumbing precedes the files.</summary>
    /// <summary>Gyre's two loops, alternating by chapter: the sky and the cavern share one, the hills and
    /// the core the other, and each chapter climbs its own pitch across its five stages (see
    /// <see cref="GyreSpeedPerStage"/>). Two tracks rather than four on purpose: a run is twenty stages
    /// long and hearing the same pair return, faster each time, reads as the descent tightening.</summary>
    private string GyreBgm(int chapter)
    {
        string[] tracks = ["bgm_gyre_1.ogg", "bgm_gyre_2.ogg", "bgm_gyre_1.ogg", "bgm_gyre_2.ogg"];
        var bgmDir = _host.BgmRoot;
        var wanted = tracks[Math.Clamp(chapter, 0, 3)];
        if (File.Exists(Path.Combine(bgmDir, wanted)))
        {
            return wanted;
        }
        foreach (var track in tracks)
        {
            if (File.Exists(Path.Combine(bgmDir, track)))
            {
                return track;
            }
        }
        return "bgm_lumi_link.ogg";
    }

    /// <summary>Aether Pop's four loops, one per five rounds; a chapter whose track has not shipped yet
    /// falls back to the nearest one that exists, so the plumbing precedes the files.</summary>
    private string PopBgm(int chapter)
    {
        string[] tracks = ["bgm_aetherpop_1.ogg", "bgm_aetherpop_2.ogg", "bgm_aetherpop_3.ogg", "bgm_aetherpop_4.ogg"];
        var bgmDir = _host.BgmRoot;
        var wanted = tracks[Math.Clamp(chapter, 0, 3)];
        if (File.Exists(Path.Combine(bgmDir, wanted)))
        {
            return wanted;
        }
        foreach (var track in tracks)
        {
            if (File.Exists(Path.Combine(bgmDir, track)))
            {
                return track;
            }
        }
        return GyreBgm(chapter);
    }

    public void Draw(OsAppContext ctx)
    {
        var dl = ImGui.GetWindowDrawList();
        var origin = ImGui.GetWindowPos();
        var size = ImGui.GetWindowSize();
        var now = ImGui.GetTime();
        var dt = Math.Clamp((float)(now - _lastFrame), 0f, 1f / 30f);
        var gap = now - _lastFrame;
        _lastFrame = now;

        _runtime.Tick(ctx.ReduceMotion);

        // The phone was away (home button, another app, combat hide): freeze rather than step, and let
        // the player choose to carry on.
        if (_phase == Phase.Playing && gap > 0.5)
        {
            _phase = Phase.Paused;
        }

        switch (_phase)
        {
            case Phase.Select:
                DrawSelect(ctx, dl, origin, size);
                break;
            case Phase.Title:
                DrawTitle(ctx, dl, origin, size);
                break;
            case Phase.Countdown:
                // A respawn countdown keeps the game alive under it: the player can slide the rescue
                // cloud while the numbers fall. A fresh start still holds the game at frame zero.
                var respawn = _active is { RespawnPending: true };
                DrawRun(ctx, dl, origin, size, respawn ? dt : 0f,
                    inputActive: respawn && !ChromeHovered(origin, size), countdown: true);
                DrawCountdown(ctx, dl, origin, size, dt);
                ClaimStage(origin, size);
                break;
            case Phase.Playing:
                _playedSinceShow = true;
                // A press on either corner chip is chrome, not play: the games read the mouse over the
                // whole stage, so without this a tap on pause also throttles the cart it is stopping.
                DrawRun(ctx, dl, origin, size, dt, inputActive: !ChromeHovered(origin, size));
                DrawPauseChip(dl, origin);
                ClaimStage(origin, size);
                // Escape always pauses, read raw from ImGui rather than through the capture service: the
                // capture's focused field monopolises the active id, and arming it from the PAUSE screen
                // would deaden the very buttons that resume.
                if (ImGui.IsKeyPressed(ImGuiKey.Escape, false))
                {
                    _phase = Phase.Paused;
                }
                if (_active is { Over: true })
                {
                    Finish();
                    _phase = Phase.Results;
                }
                else if (_active is { RespawnPending: true })
                {
                    _countdown = CountdownSeconds;
                    _phase = Phase.Countdown;
                }
                else
                {
                    _runSeconds += dt;
                }
                break;
            case Phase.Paused:
                // The board stays hidden: a pause must not be a free look at the next move.
                Look.Backdrop(dl, ctx.Theme, origin, size);
                DrawPausedOverlay(ctx, dl, origin, size);
                ClaimStage(origin, size);
                if (ImGui.IsKeyPressed(ImGuiKey.Escape, false))
                {
                    _phase = Phase.Playing;
                }
                break;
            case Phase.Results:
                Look.Backdrop(dl, ctx.Theme, origin, size);
                Look.Halo(dl, origin + new Vector2(size.X * 0.5f, size.Y * 0.3f), size.X * 0.6f, Look.Crystal, 0.1f);
                DrawResults(ctx, dl, origin, size);
                ClaimStage(origin, size);
                break;
            case Phase.Leaderboard:
                DrawLeaderboard(ctx, dl, origin, size);
                break;
        }

        SyncBgm();
        if (_bgmTrack is not null)
        {
            DrawMuteChip(dl, origin, size);
        }
    }

    /// <summary>The loop follows the chosen game: it comes up with the title screen and runs until the
    /// player is back on the shelf. Reconciled from the phase each frame rather than fired on transitions,
    /// so no exit path can leave music behind.</summary>
    /// <summary>How far into its own chapter a Gyre stage is, 0..4. The endless finale sits at the top of
    /// the last one and stays there.</summary>
    private static int StageInChapter(int stage) => Math.Clamp((Math.Max(1, stage) - 1) % 5, 0, 4);

    private void SyncBgm()
    {
        var wanted = _phase != Phase.Select && _active is { } game ? BgmFile(game.Id) : null;
        if (wanted is not null && _active is Games.Gyre.GyreGame gyre)
        {
            wanted = GyreBgm(gyre.Chapter);
        }
        else if (wanted is not null && _active is Games.AetherPop.PopGame pop)
        {
            wanted = PopBgm(pop.Chapter);
        }
        else if (wanted is not null && _active is Games.Booper.BooperGame)
        {
            wanted = BooperBgm();
        }
        else if (wanted is not null && _active is Games.Plummet.PlummetGame)
        {
            wanted = PlummetBgm();
        }
        // Lumi-Link's loop climbs two percent per level, pitch and tempo together; Gyre's climbs across
        // the five stages of a chapter and starts over when the next chapter brings the other loop in.
        var speed = 1f;
        if (wanted is not null && _active is Games.LumiLink.LumiLinkGame lumi)
        {
            speed = 1f + (LumiLinkSpeedPerLevel * Math.Max(0, lumi.Metric1 - 1));
        }
        else if (wanted is not null && _active is Games.Gyre.GyreGame gyreSpeed)
        {
            speed = 1f + (GyreSpeedPerStage * StageInChapter(gyreSpeed.Metric1));
            // The Core has no next stage to hand the climb to, so its own steps carry the loop up.
            speed += Math.Min(GyreEndlessMusicCap, GyreMusicPerEndlessStep * gyreSpeed.EndlessSteps);
        }
        else if (wanted is not null && _active is Games.AetherPop.PopGame popSpeed)
        {
            speed = 1f + (PopSpeedPerRound * StageInChapter(popSpeed.Metric1));
            speed += Math.Min(PopFinalMusicCap, PopMusicPerFinalStep * popSpeed.FinalSteps);
        }
        else if (wanted is not null && _active is Games.Booper.BooperGame booperSpeed)
        {
            var stage = booperSpeed.Metric1;
            speed = 1f + (BooperSpeedPerStage * (stage + Math.Max(0, stage - BooperHalfwayStage)));
        }
        else if (wanted is not null && _active is Games.CrystalCatch.CrystalCatchGame catchSpeed && catchSpeed.InBonus)
        {
            speed = CrystalCatchBonusMusicSpeed;
        }
        else if (wanted is not null && _active is Games.HillRoll.HillRollGame hill)
        {
            speed = hill.Boosting ? HillRollGlowMusicSpeed : 1f;
        }
        if (wanted == _bgmTrack && Math.Abs(speed - _bgmSpeed) < 0.001f)
        {
            return;
        }
        _bgmTrack = wanted;
        _bgmSpeed = speed;
        if (wanted is null)
        {
            _host.StopBgm();
        }
        else
        {
            _host.StartGameBgm(wanted, speed);
        }
    }

    private const string LumiLinkGuideKey = "games.lumilink.guideSeen";
    private const string LumiLinkTilesKey = "games.lumilink.tiles";
    private const string GyreGuideKey = "games.gyre.guideSeen";
    private const string PopGuideKey = "games.aetherpop.guideSeen";
    private const string BooperGuideKey = "games.booper.guideSeen";
    private const string PlummetGuideKey = "games.plummet.guideSeen";
    private const string CrystalCatchGuideKey = "games.crystalcatch.guideSeen";
    private const string HillRollGuideKey = "games.hillroll.guideSeen";

    private void Start(IPetGame game)
    {
        if (game is Games.HillRoll.HillRollGame && _storage.Get<bool?>(HillRollGuideKey) != true && !_hillRollGuide.Active)
        {
            _hillRollGuide.Show(() =>
            {
                _storage.Set(HillRollGuideKey, true);
                Start(game);
            });
            return;
        }
        // The match-3 explains itself the first time; the explainer carries the start with it.
        if (game is Games.LumiLink.LumiLinkGame && _storage.Get<bool?>(LumiLinkGuideKey) != true && !_lumiLinkGuide.Active)
        {
            _lumiLinkGuide.Show(() =>
            {
                _storage.Set(LumiLinkGuideKey, true);
                Start(game);
            });
            return;
        }
        if (game is Games.Gyre.GyreGame && _storage.Get<bool?>(GyreGuideKey) != true && !_gyreGuide.Active)
        {
            _gyreGuide.Show(() =>
            {
                _storage.Set(GyreGuideKey, true);
                Start(game);
            });
            return;
        }
        if (game is Games.AetherPop.PopGame && _storage.Get<bool?>(PopGuideKey) != true && !_aetherPopGuide.Active)
        {
            _aetherPopGuide.Show(() =>
            {
                _storage.Set(PopGuideKey, true);
                Start(game);
            });
            return;
        }
        if (game is Games.Booper.BooperGame && _storage.Get<bool?>(BooperGuideKey) != true && !_booperGuide.Active)
        {
            _booperGuide.Show(() =>
            {
                _storage.Set(BooperGuideKey, true);
                Start(game);
            });
            return;
        }
        if (game is Games.Plummet.PlummetGame && _storage.Get<bool?>(PlummetGuideKey) != true && !_plummetGuide.Active)
        {
            _plummetGuide.Show(() =>
            {
                _storage.Set(PlummetGuideKey, true);
                Start(game);
            });
            return;
        }
        if (game is Games.CrystalCatch.CrystalCatchGame && _storage.Get<bool?>(CrystalCatchGuideKey) != true && !_crystalCatchGuide.Active)
        {
            _crystalCatchGuide.Show(() =>
            {
                _storage.Set(CrystalCatchGuideKey, true);
                Start(game);
            });
            return;
        }
        _lumiLink.SetCreature(_core);
        _lumiLink.Tiles = _lumiLinkTiles;
        _gyre.SetCreature(_core);
        _aetherPop.SetCreature(_core);
        _plummet.SetCreature(_core);
        _crystalCatch.SetCreature(_core);
        _active = game;
        game.Reset(new Random());
        _countdown = CountdownSeconds;
        _runSeconds = 0f;
        _submitted = false;
        _newBest = false;
        _phase = Phase.Countdown;
    }

    private void Finish()
    {
        if (_active is not { } game || _submitted)
        {
            return;
        }
        _submitted = true;
        _lastScore = game.Score;
        var best = _bests.GetValueOrDefault(game.Id);
        _newBest = _lastScore > best;
        if (_newBest)
        {
            _bests[game.Id] = _lastScore;
            _storage.Set(BestKey(game.Id), (int?)_lastScore);
        }
        if (_lastScore > 0)
        {
            _scores.SubmitScore(new ArcadeScoreSubmissionDto(
                game.Id, _lastScore, (int)(_runSeconds * 1000f), game.Metric1, game.Metric2));
            _host.NoteGameFinished();
            _leaderboard.Invalidate(game.Id);
        }
    }

    private void DrawSelect(OsAppContext ctx, ImDrawListPtr dl, Vector2 origin, Vector2 size)
    {
        Look.Backdrop(dl, ctx.Theme, origin, size);
        Look.Motes(dl, origin, size, 22, Look.CrystalPale, 0.4f, ImGui.GetTime(), ctx.ReduceMotion);

        var pad = Px(PadX);
        var y = PetPageUi.Header(ctx, dl, origin, ctx.Localize("os.aetherling_games_title"));

        // Under the title and on its left edge: centred, it landed beside the heading rather than below it.
        dl.AddText(ImGui.GetFont(), ImGui.GetFontSize() * 0.92f, new Vector2(origin.X + pad, y),
            Look.U32(Look.Whisper), ctx.Localize("os.aetherling_games_pick"));
        y += (ImGui.GetTextLineHeight() * 0.92f) + Px(12f);

        var gap = Px(10f);
        var cellW = (size.X - (pad * 2f) - gap) * 0.5f;
        var rows = (_tiles.Length + 1) / 2;
        var room = (origin.Y + size.Y - PetNavBar.Reserved) - y;
        var cellH = MathF.Min(Px(188f), (room - (gap * (rows - 1))) / rows);

        FirstCardRect = null;
        FirstTrophyRect = null;
        for (var i = 0; i < _tiles.Length; i++)
        {
            var tl = new Vector2(
                origin.X + pad + ((i % 2) * (cellW + gap)),
                y + ((i / 2) * (cellH + gap)));
            DrawGameTile(ctx, dl, _tiles[i], tl, new Vector2(cellW, cellH));
            if (FirstCardRect is null)
            {
                FirstCardRect = (tl, tl + new Vector2(cellW, cellH));
                FirstTrophyRect = _lastTrophyRect;
            }
        }
    }

    /// <summary>One tile on the shelf: the art, and this week's own score under it. The art carries the
    /// game's name, so the tile does not repeat it. The tile fits the room it is given rather than a fixed
    /// guess, so every row lands above the nav bar at any phone size. A tile with no game behind it draws
    /// the same but takes no clicks.</summary>
    private void DrawGameTile(OsAppContext ctx, ImDrawListPtr dl, HubTile tile, Vector2 tl, Vector2 size)
    {
        const float ScoreScale = 0.8f;
        var padIn = Px(8f);
        var trophySide = Px(22f);
        var lineH = ImGui.GetTextLineHeight();
        var textBlock = lineH * ScoreScale;
        var iconSide = MathF.Max(Px(24f),
            MathF.Min(size.X - (padIn * 2f), size.Y - (padIn * 2f) - textBlock - Px(6f)));

        // The trophy is submitted before the tile's own button, so its little corner wins the click.
        var trophyTL = tl + new Vector2(size.X - trophySide - Px(5f), size.Y - trophySide - Px(4f));
        var trophyClicked = false;
        var trophyHovered = false;
        var clicked = false;
        var hovered = false;
        if (tile.Game is { } playable)
        {
            _lastTrophyRect = (trophyTL, trophyTL + new Vector2(trophySide, trophySide));
            ImGui.SetCursorScreenPos(trophyTL);
            trophyClicked = ImGui.InvisibleButton($"##gameTrophy{tile.Art}", new Vector2(trophySide, trophySide));
            HandOnHover();
            trophyHovered = ImGui.IsItemHovered();

            ImGui.SetCursorScreenPos(tl);
            clicked = ImGui.InvisibleButton($"##gameCard{tile.Art}", size);
            HandOnHover();
            hovered = ImGui.IsItemHovered();

            if (trophyClicked)
            {
                _boardGame = playable.Id;
                _boardReturn = Phase.Select;
                _phase = Phase.Leaderboard;
            }
            else if (clicked)
            {
                if (_unopened.Remove(playable.Id))
                {
                    _storage.Set(OpenedKey(playable.Id), (bool?)true);
                }
                _active = playable;
                _phase = Phase.Title;
            }
        }

        var radius = Px(16f);
        dl.AddRectFilled(tl, tl + size, Look.U32(new Vector4(1f, 1f, 1f, hovered ? 0.10f : 0.055f)), radius);
        dl.AddRect(tl, tl + size,
            Look.U32(hovered ? Look.Crystal with { W = 0.5f } : new Vector4(1f, 1f, 1f, 0.12f)),
            radius, ImDrawFlags.RoundCornersAll, Px(1.2f));

        var blockTop = tl.Y + ((size.Y - iconSide - Px(6f) - textBlock) * 0.5f);
        var iconTL = new Vector2(tl.X + ((size.X - iconSide) * 0.5f), blockTop);
        DrawGameIcon(ctx, dl, tile.Art, tile.Fallback, iconTL, iconSide);

        var centreX = tl.X + (size.X * 0.5f);
        var textY = blockTop + iconSide + Px(6f);

        if (tile.Game is { } scored)
        {
            var weekly = _leaderboard.MyWeekly(scored.Id);
            var weeklyText = string.Format(ctx.Localize("os.aetherling_game_weekly"),
                weekly is { } points ? points.ToString("N0") : "-");
            var scoreLimit = (size.X - (padIn * 2f) - trophySide) / ScoreScale;
            Look.Centred(dl, TruncateToWidth(weeklyText, scoreLimit),
                centreX - (trophySide * 0.5f), textY, Look.U32(Look.Spark, 0.9f), ScoreScale);

            IconDraw.AddCentered(dl, FontAwesomeIcon.Trophy, Px(12f),
                trophyTL + new Vector2(trophySide * 0.5f, trophySide * 0.5f),
                Look.U32(trophyHovered ? Look.Spark : Look.Whisper));

            if (_unopened.Contains(scored.Id))
            {
                DrawNewRibbon(ctx, dl, iconTL, iconSide);
            }
        }
    }

    /// <summary>The corner sash an unopened game's art wears, painted in the phone's own language. It is
    /// laid over the art at the art's own size and rounding, since it is drawn on the same square canvas.
    /// Falls back to the text pill while the games pack is still downloading.</summary>
    private void DrawNewRibbon(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl, float side)
    {
        var path = Path.Combine(_host.AssetRoot, "games", $"new-{ctx.Culture.TwoLetterISOLanguageName}.png");
        if (ctx.Capabilities.Textures.Get(path) is { } ribbon)
        {
            dl.AddImageRounded(ribbon, tl, tl + new Vector2(side, side), Vector2.Zero, Vector2.One,
                Look.U32(new Vector4(1f, 1f, 1f, 1f)), side * 0.22f);
            return;
        }
        DrawNewBadge(ctx, dl, tl + new Vector2(Px(5f), Px(5f)));
    }

    /// <summary>The little "New" pill in an unopened tile's top corner.</summary>
    private static void DrawNewBadge(OsAppContext ctx, ImDrawListPtr dl, Vector2 tl)
    {
        const float Scale = 0.78f;
        var badge = ctx.Localize("os.news_new");
        var badgeH = (ImGui.GetTextLineHeight() * Scale) + Px(3f);
        var badgeW = (ImGui.CalcTextSize(badge).X * Scale) + Px(10f);
        dl.AddRectFilled(tl, tl + new Vector2(badgeW, badgeH), Look.U32(Look.Spark, 0.92f), badgeH * 0.5f);
        dl.AddText(ImGui.GetFont(), ImGui.GetFontSize() * Scale, tl + new Vector2(Px(5f), Px(1f)),
            Look.U32(Look.Void), badge);
    }

    /// <summary>The game's own title screen, the way a cabinet would open: the name up in lights over its
    /// art, the personal best, the how-to, and the three doors.</summary>
    private void DrawTitle(OsAppContext ctx, ImDrawListPtr dl, Vector2 origin, Vector2 size)
    {
        if (_active is not { } game)
        {
            _phase = Phase.Select;
            return;
        }
        Look.Backdrop(dl, ctx.Theme, origin, size);
        Look.Motes(dl, origin, size, 26, Look.CrystalPale, 0.45f, ImGui.GetTime(), ctx.ReduceMotion);

        var centreX = origin.X + (size.X * 0.5f);
        var iconSide = Px(116f);
        var y = origin.Y + (size.Y * 0.08f);
        Look.Halo(dl, new Vector2(centreX, y + (iconSide * 0.5f)), iconSide * 1.3f, Look.Crystal, 0.25f, 4);
        DrawGameIcon(ctx, dl, ArtName(game.Id), Fallback(game.Id),
            new Vector2(centreX - (iconSide * 0.5f), y), iconSide);
        y += iconSide + Px(20f);

        Look.GlowText(dl, ctx.Localize(NameKey(game.Id)), centreX, y, Look.U32(Look.CrystalPale), 1.5f,
            Look.Crystal, 0.7f);
        y += Px(46f);

        if (_bests.GetValueOrDefault(game.Id) is > 0 and var best)
        {
            y += Look.Pill(dl, string.Format(ctx.Localize("os.aetherling_game_best"), best.ToString("N0")),
                centreX, y, Look.Spark, 0.9f) + Px(12f);
        }

        var wrap = size.X - Px(64f);
        var blurb = ctx.Localize(BlurbKey(game.Id));
        Look.CentredWrapped(dl, blurb, centreX, y, wrap, Look.U32(Look.Body), 0.95f);
        y += Look.WrappedHeight(blurb, wrap, 0.95f) + Px(24f);

        var buttonsTop = MathF.Max(y, origin.Y + (size.Y * 0.58f));
        if (DrawSoftButton(ctx, dl, "##titleStart", ctx.Localize("os.aetherling_game_start"), centreX,
            buttonsTop, true))
        {
            Start(game);
        }
        if (DrawSoftButton(ctx, dl, "##titleBoards", ctx.Localize("os.arcade_leaderboard"), centreX,
            buttonsTop + Px(52f), false))
        {
            _boardGame = game.Id;
            _boardReturn = Phase.Title;
            _phase = Phase.Leaderboard;
        }
        var backTop = buttonsTop + Px(104f);
        if (game is Games.LumiLink.LumiLinkGame)
        {
            if (DrawSoftButton(ctx, dl, "##titleHelp", ctx.Localize("os.aetherling_lumilink_help"), centreX,
                backTop, false))
            {
                _lumiLinkGuide.Show(null);
            }
            backTop += Px(52f);
            if (DrawSoftButton(ctx, dl, "##titleTiles", ctx.Localize("os.aetherling_lumilink_tiles"), centreX,
                backTop, false))
            {
                _lumiLinkTilesPanel.Show();
            }
            backTop += Px(52f);
        }
        if (game is Games.Gyre.GyreGame)
        {
            if (DrawSoftButton(ctx, dl, "##titleHelp", ctx.Localize("os.aetherling_gyre_help"), centreX,
                backTop, false))
            {
                _gyreGuide.Show(null);
            }
            backTop += Px(52f);
        }
        if (game is Games.AetherPop.PopGame)
        {
            if (DrawSoftButton(ctx, dl, "##titleHelp", ctx.Localize("os.aetherling_pop_help"), centreX,
                backTop, false))
            {
                _aetherPopGuide.Show(null);
            }
            backTop += Px(52f);
        }
        if (game is Games.Booper.BooperGame)
        {
            if (DrawSoftButton(ctx, dl, "##titleHelp", ctx.Localize("os.aetherling_booper_help"), centreX,
                backTop, false))
            {
                _booperGuide.Show(null);
            }
            backTop += Px(52f);
        }
        if (game is Games.Plummet.PlummetGame)
        {
            if (DrawSoftButton(ctx, dl, "##titleHelp", ctx.Localize("os.aetherling_plummet_help"), centreX,
                backTop, false))
            {
                _plummetGuide.Show(null);
            }
            backTop += Px(52f);
        }
        if (game is Games.CrystalCatch.CrystalCatchGame)
        {
            if (DrawSoftButton(ctx, dl, "##titleHelp", ctx.Localize("os.aetherling_crystalcatch_help"), centreX,
                backTop, false))
            {
                _crystalCatchGuide.Show(null);
            }
            backTop += Px(52f);
        }
        if (game is Games.HillRoll.HillRollGame)
        {
            if (DrawSoftButton(ctx, dl, "##titleHelp", ctx.Localize("os.aetherling_hillroll_help"), centreX,
                backTop, false))
            {
                _hillRollGuide.Show(null);
            }
            backTop += Px(52f);
        }
        if (DrawSoftButton(ctx, dl, "##titleBack", ctx.Localize("os.aetherling_game_tohub"), centreX,
            backTop, false))
        {
            _active = null;
            _phase = Phase.Select;
        }
        _lumiLinkGuide.Draw(ctx, origin, size, _host.AssetRoot, _core);
        if (_lumiLinkTilesPanel.Draw(ctx, origin, size, _host.AssetRoot, ref _lumiLinkTiles))
        {
            _storage.Set(LumiLinkTilesKey, (int?)_lumiLinkTiles);
        }
        _gyreGuide.Draw(ctx, origin, size, _host.AssetRoot, _core, _runtime);
        _aetherPopGuide.Draw(ctx, origin, size, _host.AssetRoot, _core, _runtime);
        _booperGuide.Draw(ctx, origin, size, _host.AssetRoot, _runtime);
        _plummetGuide.Draw(ctx, origin, size, _host.AssetRoot, _runtime, (AetherlingElement)PetState.AttunedElement(_core));
        _crystalCatchGuide.Draw(ctx, origin, size, _host.AssetRoot, _runtime, (AetherlingElement)PetState.AttunedElement(_core));
        _hillRollGuide.Draw(ctx, origin, size, _host.AssetRoot, _runtime);
    }

    private void DrawGameIcon(OsAppContext ctx, ImDrawListPtr dl, string art, FontAwesomeIcon fallback,
        Vector2 tl, float side)
    {
        var radius = side * 0.22f;
        var path = Path.Combine(_host.AssetRoot, "games", $"{art}.png");
        if (ctx.Capabilities.Textures.Get(path) is { } texture)
        {
            // The art carries its own frame and glow, so it gets the tile to itself: a plate behind it
            // only shows up as a mismatched square at the corners.
            dl.AddImageRounded(texture, tl, tl + new Vector2(side, side), Vector2.Zero, Vector2.One,
                Look.U32(new Vector4(1f, 1f, 1f, 1f)), radius);
            return;
        }
        dl.AddRectFilled(tl, tl + new Vector2(side, side), Look.U32(Look.Crystal, 0.12f), radius);
        IconDraw.AddCentered(dl, fallback, side * 0.44f, tl + new Vector2(side * 0.5f, side * 0.5f),
            Look.U32(Look.Crystal));
    }

    private void DrawRun(OsAppContext ctx, ImDrawListPtr dl, Vector2 origin, Vector2 size, float dt, bool inputActive,
        bool countdown = false)
    {
        if (_active is not { } game || _runtime.Manifest is not { } manifest)
        {
            _phase = Phase.Select;
            return;
        }

        // The mute chip and its bar are the screen's, so the screen is what swallows or softens a
        // sound; the games only ever say what happened.
        var audio = ctx.Capabilities.Audio;
        var stage = new GameStage(origin, size, _runtime, manifest, _host.AssetRoot, ctx.ReduceMotion,
            inputActive,
            sound =>
            {
                if (!_host.BgmMuted)
                {
                    GameSounds.Play(audio, _host.SoundRoot, sound, _host.BgmVolume);
                }
            },
            countdown);
        game.UpdateAndDraw(ctx, dl, stage, dt);
    }

    /// <summary>The stage's catch-all, submitted LAST in the frame so every real button before it wins its
    /// clicks. It draws nothing; it exists because a held click on bare phone body drags the phone window,
    /// which is the last thing a Hill Roll throttle should do.</summary>
    private static void ClaimStage(Vector2 origin, Vector2 size)
    {
        ImGui.SetCursorScreenPos(origin);
        ImGui.InvisibleButton("##gameStage", size);
    }

    private static float ChipSide => Px(32f);

    /// <summary>How much of the top-right corner the mute chip claims, for a game's own HUD to stay clear
    /// of. Derived from the chip rather than typed twice: the hearts sat under it until this existed.</summary>
    internal static float CornerReserve => ChipSide + Px(22f);

    private static Vector2 PauseChipTL(Vector2 origin) => origin + new Vector2(Px(12f), Px(10f));

    private static Vector2 MuteChipTL(Vector2 origin, Vector2 size) =>
        origin + new Vector2(size.X - ChipSide - Px(12f), Px(10f));

    private static bool OverChip(Vector2 tl)
    {
        var mouse = ImGui.GetIO().MousePos;
        var side = ChipSide;
        return mouse.X >= tl.X && mouse.X <= tl.X + side && mouse.Y >= tl.Y && mouse.Y <= tl.Y + side;
    }

    private static bool ChromeHovered(Vector2 origin, Vector2 size) =>
        OverChip(PauseChipTL(origin)) || OverChip(MuteChipTL(origin, size));

    /// <summary>Hit-tested by hand rather than as an ImGui item: while a game polls the keyboard, the
    /// capture field holds the active id and ImGui refuses to hover ANY other item, so a real button here
    /// is structurally dead for exactly as long as it is needed. Raw mouse reads do not care.</summary>
    private void DrawPauseChip(ImDrawListPtr dl, Vector2 origin)
    {
        var tl = PauseChipTL(origin);
        var hovered = OverChip(tl);
        if (hovered)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                _phase = Phase.Paused;
            }
        }
        DrawChip(dl, tl, FontAwesomeIcon.Pause, hovered);
    }

    /// <summary>The music switch, top right of every screen that has music: it comes up with the title
    /// screen and stays put through the countdown and the run, so it is always in the same place. Hand
    /// hit-tested for the same reason the pause chip is.</summary>
    private void DrawMuteChip(ImDrawListPtr dl, Vector2 origin, Vector2 size)
    {
        var tl = MuteChipTL(origin, size);
        var hovered = OverChip(tl);
        if (hovered)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                var muted = !_host.BgmMuted;
                _host.BgmMuted = muted;
                MuteChanged?.Invoke(muted);
                if (!muted && _bgmTrack is { } track)
                {
                    _host.StartGameBgm(track);
                }
            }
        }
        DrawChip(dl, tl, _host.BgmMuted ? FontAwesomeIcon.VolumeMute : FontAwesomeIcon.VolumeDown, hovered);

        // The same loop the app's own chip carries, so the bar under either one moves the other.
        var barMuted = _host.BgmMuted;
        var volume = _host.BgmVolume;
        if (VolumeBar.Draw("aetherlingGamesBgm", dl, tl, new Vector2(ChipSide, ChipSide), ref barMuted, ref volume,
            Look.U32(Look.CrystalPale, 0.9f), Look.U32(new Vector4(0f, 0f, 0f, 0.45f)),
            Look.U32(Look.CrystalPale, 0.95f), UiScale.S))
        {
            _host.BgmVolume = volume;
            VolumeChanged?.Invoke(volume);
            if (barMuted != _host.BgmMuted)
            {
                _host.BgmMuted = barMuted;
                MuteChanged?.Invoke(barMuted);
                if (!barMuted && _bgmTrack is { } resumed)
                {
                    _host.StartGameBgm(resumed);
                }
            }
        }
    }

    private static void DrawChip(ImDrawListPtr dl, Vector2 tl, FontAwesomeIcon icon, bool hovered)
    {
        var centre = tl + new Vector2(ChipSide * 0.5f, ChipSide * 0.5f);
        dl.AddCircleFilled(centre, ChipSide * 0.5f, Look.U32(new Vector4(0f, 0f, 0f, hovered ? 0.5f : 0.32f)), 24);
        IconDraw.AddCentered(dl, icon, Px(11f), centre, Look.U32(Look.CrystalPale, 0.9f));
    }

    private void DrawCountdown(OsAppContext ctx, ImDrawListPtr dl, Vector2 origin, Vector2 size, float dt)
    {
        _countdown -= dt;
        if (_countdown <= 0f)
        {
            _phase = Phase.Playing;
            return;
        }
        var step = (int)MathF.Ceiling(_countdown / (CountdownSeconds / 3f));
        var text = _countdown <= 0.4f ? ctx.Localize("os.aetherling_game_go") : step.ToString();
        var within = 1f - ((_countdown % (CountdownSeconds / 3f)) / (CountdownSeconds / 3f));
        var scale = ctx.ReduceMotion ? 2.2f : 2.6f - (0.5f * Look.EaseOut(within));
        var centreX = origin.X + (size.X * 0.5f);
        var y = origin.Y + (size.Y * 0.26f);

        // The block sits on its own dim panel: over a bright cloud the bare text was unreadable, and the
        // how-to is the one thing a first run must be able to read.
        var wrap = size.X - Px(72f);
        var hint = _active is { } game ? ctx.Localize(HintKey(game.Id)) : string.Empty;
        var hintH = hint.Length > 0 ? Look.WrappedHeight(hint, wrap, 0.95f) : 0f;
        var panelTL = new Vector2(origin.X + Px(22f), y - Px(16f));
        var panelBR = new Vector2(origin.X + size.X - Px(22f), y + Px(118f) + hintH);
        dl.AddRectFilled(panelTL, panelBR, Look.U32(new Vector4(0.01f, 0.015f, 0.03f, 0.66f)), Px(16f));
        dl.AddRect(panelTL, panelBR, Look.U32(new Vector4(1f, 1f, 1f, 0.1f)), Px(16f),
            ImDrawFlags.RoundCornersAll, Px(1f));

        Look.GlowText(dl, text, centreX, y, Look.U32(Look.CrystalPale), scale, Look.Crystal, 0.7f);
        Look.Centred(dl, ctx.Localize("os.aetherling_game_ready"), centreX, y + Px(78f), Look.U32(Look.Body));
        if (hint.Length > 0)
        {
            Look.CentredWrapped(dl, hint, centreX, y + Px(104f), wrap, Look.U32(Look.CrystalPale), 0.95f);
        }
    }

    private void DrawPausedOverlay(OsAppContext ctx, ImDrawListPtr dl, Vector2 origin, Vector2 size)
    {
        dl.AddRectFilled(origin, origin + size, Look.U32(new Vector4(0f, 0f, 0f, 0.55f)));
        var centreX = origin.X + (size.X * 0.5f);
        var y = origin.Y + (size.Y * 0.3f);
        Look.GlowText(dl, ctx.Localize("os.aetherling_game_paused"), centreX, y, Look.U32(Look.CrystalPale),
            1.4f, Look.Crystal, 0.5f);

        y += Px(70f);
        if (DrawSoftButton(ctx, dl, "##gameResume", ctx.Localize("os.aetherling_game_resume"), centreX, y, true))
        {
            _phase = Phase.Playing;
        }
        y += Px(52f);
        if (DrawSoftButton(ctx, dl, "##gameQuit", ctx.Localize("os.aetherling_game_quit"), centreX, y, false))
        {
            Finish();
            _phase = Phase.Results;
        }
    }

    private void DrawResults(OsAppContext ctx, ImDrawListPtr dl, Vector2 origin, Vector2 size)
    {
        var centreX = origin.X + (size.X * 0.5f);
        var y = origin.Y + (size.Y * 0.2f);

        Look.GlowText(dl, ctx.Localize("os.aetherling_game_done"), centreX, y, Look.U32(Look.CrystalPale),
            1.5f, Look.Crystal, 0.6f);
        y += Px(58f);
        Look.GlowText(dl, _lastScore.ToString("N0"), centreX, y, Look.U32(Look.Body), 2.1f,
            _newBest ? Look.Spark : Look.Crystal, _newBest ? 0.8f : 0.4f);
        y += Px(66f);
        if (_newBest)
        {
            Look.Pill(dl, ctx.Localize("os.aetherling_game_newbest"), centreX, y, Look.Spark, 1f);
            y += Px(46f);
        }
        else if (_active is { } game && _bests.GetValueOrDefault(game.Id) is > 0 and var best)
        {
            Look.Centred(dl, string.Format(ctx.Localize("os.aetherling_game_best"), best.ToString("N0")),
                centreX, y, Look.U32(Look.Whisper));
            y += Px(40f);
        }

        if (_active is { } lined)
        {
            const float LineScale = 0.85f;
            var step = Look.LineStep(LineScale);
            var halfGap = Px(8f);
            var lines = lined.ResultLines(ctx);
            foreach (var (label, value) in lines)
            {
                var labelW = ImGui.CalcTextSize(label).X * LineScale;
                dl.AddText(ImGui.GetFont(), ImGui.GetFontSize() * LineScale, new Vector2(centreX - halfGap - labelW, y),
                    Look.U32(Look.Whisper), label);
                dl.AddText(ImGui.GetFont(), ImGui.GetFontSize() * LineScale, new Vector2(centreX + halfGap, y),
                    Look.U32(Look.Body), value);
                y += step;
            }
            if (lines.Count > 0)
            {
                y += Px(10f);
            }
        }

        if (DrawSoftButton(ctx, dl, "##gameAgain", ctx.Localize("os.aetherling_game_again"), centreX, y, true))
        {
            Start(_active!);
        }
        y += Px(52f);
        if (DrawSoftButton(ctx, dl, "##gameBoards", ctx.Localize("os.arcade_leaderboard"), centreX, y, false))
        {
            _boardGame = _active!.Id;
            _boardReturn = Phase.Results;
            _phase = Phase.Leaderboard;
        }
        y += Px(52f);
        if (DrawSoftButton(ctx, dl, "##gameToHub", ctx.Localize("os.aetherling_game_tohub"), centreX, y, false))
        {
            _phase = Phase.Select;
            _active = null;
        }
    }

    private void DrawLeaderboard(OsAppContext ctx, ImDrawListPtr dl, Vector2 origin, Vector2 size)
    {
        Look.Backdrop(dl, ctx.Theme, origin, size);
        var name = _core?.PetName ?? AetherlingLimits.DefaultName;
        var y = PetPageUi.HeaderWithBack(ctx, dl, origin, name, ctx.Localize(NameKey(_boardGame)), () =>
        {
            _phase = _active is not null && _boardReturn is Phase.Title or Phase.Results
                ? _boardReturn
                : Phase.Select;
        });
        var pad = Px(PadX);
        _leaderboard.Draw(ctx, dl, new Vector2(origin.X + pad, y),
            new Vector2(size.X - (pad * 2f), origin.Y + size.Y - y - Px(12f)), _boardGame);
    }

    private static bool DrawSoftButton(OsAppContext ctx, ImDrawListPtr dl, string id, string label,
        float centreX, float y, bool primary)
    {
        var textW = ImGui.CalcTextSize(label).X;
        var w = MathF.Max(Px(150f), textW + Px(44f));
        var h = ImGui.GetTextLineHeight() + Px(18f);
        var tl = new Vector2(centreX - (w * 0.5f), y);
        ImGui.SetCursorScreenPos(tl);
        var clicked = ImGui.InvisibleButton(id, new Vector2(w, h));
        HandOnHover();
        var hovered = ImGui.IsItemHovered();
        var radius = h * 0.5f;
        dl.AddRectFilled(tl, tl + new Vector2(w, h), Look.U32(primary
            ? Look.Crystal with { W = hovered ? 0.4f : 0.28f }
            : new Vector4(1f, 1f, 1f, hovered ? 0.14f : 0.08f)), radius);
        dl.AddRect(tl, tl + new Vector2(w, h),
            Look.U32(primary ? Look.Crystal : Look.Whisper, hovered ? 0.8f : 0.45f), radius,
            ImDrawFlags.None, 1.2f);
        Look.Centred(dl, label, centreX, tl.Y + Px(9f), Look.U32(primary ? Look.CrystalPale : Look.Body));
        return clicked;
    }
}
