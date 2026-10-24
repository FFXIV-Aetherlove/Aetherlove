namespace AetherOS.Apps.Aetherling.Screens.Games;

/// <summary>Every number the three minigames score with, in one place. Must track
/// AetherLove.Server/Arcade/ArcadeScoreChecker.cs (the CloudHop, CrystalCatch and HillRoll consts): the
/// server bounds submitted scores with these same values, so if the two files disagree honest runs get
/// flagged for moderation. Tune them together or not at all.</summary>
internal static class GameScoring
{
    // Cloud Hop. The normal arc gains exactly one row: apex = BounceVy^2 / (2 * Gravity) = 100 units
    // against a 90 unit row spacing. A super cloud launches at SuperBounceFactor times that, sailing
    // several rows, and its bonus pays PER ROW GAINED rather than flat. Row points count the HIGHEST row
    // only, but the perfect bonus pays on every landing, so a long run scores far past ten a row and the
    // server must bound the two separately. MinSecondsPerRow is the super chain's own rate, the fastest
    // climb that can exist: ~0.278s per row on paper, but the Euler integrator flies a lower arc than
    // the continuous maths and lands the 5-row catch early, so a real chain averages ~0.26s per row.
    // MinSecondsPerLanding is BounceVy / Gravity, the soonest a bounce can come back down (landing at
    // the apex itself).
    public const float CloudHopGravity = 800f;
    public const float CloudHopBounceVy = 400f;
    public const float CloudHopSuperBounceFactor = 2.2f;
    public const float CloudHopRowSpacing = 90f;
    public const int CloudHopRowPoints = 10;
    public const int CloudHopPerfectBonus = 5;
    public const int CloudHopSuperBonusPerRow = 5;
    public const double CloudHopMinSecondsPerRow = 0.26;
    public const double CloudHopMinSecondsPerLanding = 0.5;

    // Crystal Catch. Catches cannot outpace the spawn interval, which floors at SpawnFloorSeconds during
    // a shower or an Attunement (0.45s otherwise). The combo multiplies every catch by up to 4 (x2 at
    // combo 10, x3 at 25, x4 at 50), an ember crystal is the richest base at EmberPoints and a perfect
    // or high catch adds PerfectBonus, so the richest single catch is EmberPoints * 4 + PerfectBonus.
    // A close bomb pays ClosePoints without a catch. An Attunement's tally is capped at BonusStageCap
    // and Metric2 counts the Attunements entered, so the server bounds catches and stages separately.
    public const int CrystalCatchPoints = 10;
    public const int CrystalCatchPrismPoints = 30;
    public const int CrystalCatchEmberPoints = 40;
    public const int CrystalCatchPerfectBonus = 5;
    public const int CrystalCatchClosePoints = 25;
    public const int CrystalCatchMeterPoints = 2_500;
    public const int CrystalCatchBonusStageCap = 3_000;
    public const float CrystalCatchBonusSeconds = 12f;
    public const float CrystalCatchSpawnFloorSeconds = 0.22f;

    // Hill Roll, the mine cart runner. A point a metre, 25 a crystal, 50 or 75 on top for a treat (at
    // most MaxTreatsPerDay per DayMetres), DodgePoints for every hazard cleared (hazards no closer than
    // MinHazardSpacing). Speed has no top: after the tutorial the base starts at RunSpeed and a cart at
    // its base gains SpeedGain m/s every second, and a descent or a ring carries it SpeedCeiling times
    // over its base. Crystals average no denser than one per MetresPerCrystal over a run, the upper
    // rail's close line included.
    public const double HillRollPointsPerMetre = 1.0;
    public const int HillRollCrystalPoints = 25;
    public const int HillRollTreatPoints = 50;
    public const int HillRollAetherTreatPoints = 75;
    public const int HillRollDodgePoints = 10;
    public const int HillRollMinHazardSpacing = 25;
    public const int HillRollMetresPerCrystal = 3;
    public const int HillRollMaxTreatsPerDay = 4;
    public const int HillRollDayMetres = 5_400;
    public const float HillRollRunSpeed = 21f;
    public const float HillRollSpeedGain = 0.2f;
    public const float HillRollSpeedCeiling = 1.6f;

    /// <summary>Metres per second to the km/h the HUD shows. Not 3.6: the cart is the size of a plush
    /// toy against hills of its own scale, and at true conversion a cruising cart read 120 km/h while
    /// looking like a stroll (owner, 2026-09-21). At 2.5 the tutorial reads 35 and the run starts at 52.</summary>
    public const float HillRollKmhPerSpeed = 2.5f;

    // Lumi-Link. Scoring is per resolve step: a group pays by size, every point in a step is multiplied
    // by the cascade depth (capped), and specials pay per cell they clear. The clock is the only budget
    // (StartSeconds, refilled on every level-up), so the server bounds a score by the
    // run's ELAPSED TIME: the richest legal second is a Prism-and-Prism wipe, and no honest run chains
    // those back to back, so MaxPointsPerSecond sits well above any real run and well below a forged
    // one. Metric1 is the level reached, Metric2 the deepest cascade, bounded by MaxCascade.
    public const int LumiLinkMatch3 = 50;
    public const int LumiLinkMatch4 = 100;
    public const int LumiLinkMatch5 = 200;
    public const int LumiLinkPerExtraCell = 25;
    public const int LumiLinkSpecialPerCell = 15;
    public const int LumiLinkPrismPerCell = 20;
    public const int LumiLinkPrismPrism = 2_000;
    public const int LumiLinkPowerPerCell = 10;
    public const int LumiLinkCascadeCap = 8;
    public const int LumiLinkLevelUpBonus = 250;
    public const int LumiLinkLevel1Target = 525;
    public const float LumiLinkLevelGrowth = 1.15f;
    public const float LumiLinkStartSeconds = 60f;
    public const float LumiLinkIceFreezeSeconds = 10f;
    public const int LumiLinkPowerMeterPoints = 2_500;
    public const int LumiLinkMaxPointsPerSecond = 20_000;
    public const int LumiLinkMaxCascade = 40;

    // Gyre. A pop pays by group size, multiplied by the cascade depth (capped); a gap-back slam pays its
    // own bonus because it is the skill move. Points come only from chain pops and catches, so the server
    // bounds a score by ELAPSED TIME: the richest legal second is an Earth quake resolving into a full
    // cascade, and no honest run chains those. Stage clears cannot outpace the surge draining the
    // shortest chain (MinSecondsPerStage), and the ladder ends at stage 20, the endless Core. Metric1 is
    // the highest stage reached, Metric2 the deepest cascade, bounded by MaxCascade.
    public const int GyreMatch3 = 50;
    public const int GyrePerExtraMarble = 25;
    public const int GyreCascadeCap = 8;
    public const int GyreGapSlamBonus = 100;
    public const int GyrePowerupCatch = 50;
    public const int GyreStageClearBonus = 500;
    public const int GyreTimeBonusPerSecond = 15;
    public const int GyreHpRegainEvery = 50_000;
    public const int GyreHpRegain = 3;
    public const int GyreMaxHp = 10;
    public const float GyreShotSpeed = 1400f;
    public const float GyreAimSeconds = 10f;
    public const float GyreSlowSeconds = 8f;
    public const float GyreRecoilUnits = 400f;
    public const int GyreShatterShots = 3;
    public const int GyreNeedleShots = 3;
    public const float GyreDoubleSeconds = 8f;
    public const int GyreFireTorchCount = 12;
    public const float GyreIceFreezeSeconds = 10f;
    public const float GyreWindShoveUnits = 700f;
    public const int GyrePowerMeterPoints = 2_500;
    public const int GyreMaxPointsPerSecond = 15_000;
    public const int GyreMaxCascade = 12;
    public const double GyreMinSecondsPerStage = 12.0;
    public const int GyreMaxStage = 20;

    // Aether Pop. Puzzle Bobble's own table: ten a popped bubble, a drop that doubles per bubble from 20
    // and is capped, a round clear with a time bonus, and the AETHER letters. The server bounds a score
    // by elapsed time and the biggest drop by what a board holds (mirror
    // AetherLove.Server/Arcade/ArcadeScoreChecker.cs). Metric1 is the round reached, Metric2 the biggest
    // single drop.
    public const int PopPerBubble = 10;
    public const int PopDropBase = 20;
    public const int PopDropCap = 20_480;
    public const int PopSpecialTaken = 50;
    public const int PopRoundClearBonus = 500;
    public const int PopTimeBonusPerSecond = 50;
    public const int PopAetherBonus = 10_000;
    public const int PopAetherLiftRows = 3;
    public const int PopPowerMeterPoints = 2_500;
    public const float PopShotSpeed = 1700f;
    public const int PopFreezeShots = 3;
    public const int PopWindLiftRows = 2;
    public const float PopFinalFreeSeconds = 20f;
    public const float PopFinalRowSeconds = 15f;
    public const int PopFinalThinBubbles = 21;
    public const float PopFinalRefillSeconds = 2f;
    public const float PopFinalBarFirstSeconds = 60f;
    public const float PopFinalBarGapStart = 90f;
    public const float PopFinalBarGapCut = 8f;
    public const float PopFinalBarGapFloor = 15f;
    public const int PopMaxPointsPerSecond = 25_000;
    public const int PopMaxDrop = 120;
    public const double PopMinSecondsPerRound = 6.0;
    public const int PopMaxRound = 20;

    // Booper. One board that tightens: a pop pays PerCell times the square of (size - 2), so three
    // Lumis pay 5 and twenty pay 1,620, times a stage bonus and a streak bonus for pops in quick
    // succession. The bar is the only budget: it drains faster per stage and per elapsed second, so a
    // run always ends, and a pop puts time back by its size. Stages are score gates: three colours
    // become six, then the board grows a row and a column at a time from 7x10 to 15x18. The server
    // bounds a score by elapsed time and the stage by the pops a second allows (mirror
    // AetherLove.Server/Arcade/ArcadeScoreChecker.cs). Metric1 is the stage reached, Metric2 the
    // biggest group popped.
    public const int BooperPerCell = 5;
    public const float BooperStageBonus = 0.10f;
    public const float BooperStreakSeconds = 1.5f;
    public const float BooperStreakBonus = 0.10f;
    public const int BooperStreakCap = 10;
    public const int BooperStartColumns = 7;
    public const int BooperStartRows = 10;
    public const int BooperStartKinds = 3;
    public const int BooperMaxKinds = 6;
    public const int BooperMaxStage = 11;
    public static readonly int[] BooperStageScores =
        [7_500, 17_000, 29_000, 40_000, 53_000, 68_000, 85_000, 105_000, 128_000, 155_000, 185_000];
    public const float BooperDrainBase = 0.035f;
    public const float BooperDrainPerStage = 0.12f;
    public const float BooperDrainDoublingSeconds = 300f;
    public const float BooperRefillBase = 0.07f;
    public const float BooperRefillPerCell = 0.015f;
    public const float BooperRefillCap = 0.40f;
    public const float BooperRefillDecayPerStage = 0.08f;
    public const float BooperMatchBiasBase = 0.15f;
    public const float BooperMatchBiasPerKind = 0.07f;
    public const float BooperHintSeconds = 3f;
    public const int BooperSneezePoints = 5_000;
    public const int BooperMeterLateStage = 9;
    public static readonly int[] BooperLateMeterPoints = [7_500, 10_000, 15_000];
    public const int BooperMaxPointsPerSecond = 25_000;
    public const double BooperMinSecondsPerStage = 2.5;
    public const int BooperMaxGroup = 270;

    // Plummet. Depth is the base score, a point a metre and two while diving; the skill score is the
    // whoosh, a pass within WhooshMargin of a hazard that could have hurt, paid per chain step up to the
    // cap. Nothing regains a heart. The server bounds a score by ELAPSED TIME: the fall can never exceed
    // MaxSpeed times the dive factor, hazards cannot arrive faster than the spawn gap allows, so the
    // whoosh income has a ceiling per second too (mirror AetherLove.Server/Arcade/ArcadeScoreChecker.cs).
    // Metric1 is the depth in metres, Metric2 the longest whoosh chain.
    public const float PlummetChuteSpeed = 5f;
    public const float PlummetChuteSeconds = 16f;
    public const float PlummetTearSeconds = 4.5f;
    public const float PlummetBaseSpeed = 16f;
    public const float PlummetSpeedPerMetre = 1f / 60f;
    public const float PlummetMaxSpeed = 40f;
    public const float PlummetDiveFactor = 1.35f;
    public const float PlummetDivePoints = 2f;
    public const int PlummetHearts = 3;
    public const int PlummetWhooshPoints = 50;
    public const int PlummetWhooshChainCap = 10;
    public const int PlummetCleanStretchMetres = 100;
    public const int PlummetCleanStretchPoints = 100;
    public const int PlummetCrystalPoints = 10;
    public const int PlummetPrismPoints = 30;
    public const int PlummetPowerMeterPoints = 2_500;
    public const float PlummetInvulnerableSeconds = 1.2f;
    public const float PlummetMinHazardGapSeconds = 0.5f;
    public const float PlummetMinCrystalGapSeconds = 0.25f;
    public const int PlummetMaxPointsPerSecond = 3_000;
    public const int PlummetMaxSpeedForServer = 55;
}
