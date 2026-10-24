using System;
using System.Collections.Generic;
using System.Linq;
using AetherLove.Services;
using AetherLove.Services.Market;
using AetherOS.Sdk;

namespace AetherOS.Apps.Market;

/// <summary>Where prices are read from. <see cref="Kind"/> is the tier a reader asks a result for. An "All" view
/// (<see cref="MarketScopeKind.Region"/>) usually spans more than one region, so its sources are whole regions and,
/// where some of a region's data centres are left out, single data centres; their answers are merged into the
/// region tier, so readers never need to know.</summary>
internal sealed record MarketView(MarketScopeKind Kind, MarketScope[] Sources, string World, string DataCenter, bool IsHome)
{
    /// <summary>True when the answers of the sources must be folded together: every "All" view except one that is
    /// exactly one whole region.</summary>
    public bool Merged => Kind == MarketScopeKind.Region && !(Sources.Length == 1 && Sources[0].Kind == MarketScopeKind.Region);

    /// <summary>The single scope an alert can be saved against: the player's own region for an "All" view.</summary>
    public MarketScope? Primary { get; init; }

    /// <summary>For an "All" view, whether some reachable data centres are left out.</summary>
    public bool Filtered { get; init; }
}

/// <summary>The player's pick on the World / data centre / All switch, shared by the lists and the item page: the
/// tier, which world and data centre the first two pills show, and which data centres "All" leaves out. By default
/// everything the player can travel to is included.</summary>
internal sealed class MarketViewPrefs
{
    /// <summary>A new key, not 2.7's "scopePref": every account starts on "All" once, as the owner asked
    /// (2026-10-24), whatever pill it last had.</summary>
    private const string KindKey = "scopeTier";
    private const string DcKey = "scopeDc";
    private const string WorldKey = "scopeWorld";
    private const string SkipKey = "regionSkip";
    private const string AddKey = "regionAdd";

    public MarketScopeKind Kind { get; set; } = MarketScopeKind.Region;

    /// <summary>The data centre the middle pill shows; null is the player's own.</summary>
    public string? DataCenter { get; set; }

    /// <summary>The world the first pill shows; null is the player's own, or the data centre's first world.</summary>
    public string? World { get; set; }

    /// <summary>Reachable data centres "All" leaves out.</summary>
    public HashSet<string> Skipped { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Data centres out of the player's reach that "All" takes in anyway.</summary>
    public HashSet<string> Added { get; } = new(StringComparer.OrdinalIgnoreCase);

    public static MarketViewPrefs Load(IAppStorage storage)
    {
        var prefs = new MarketViewPrefs();
        if (storage.Get<int?>(KindKey) is { } kind && kind is >= 0 and <= 2)
        {
            prefs.Kind = (MarketScopeKind)kind;
        }
        prefs.DataCenter = storage.Get<string>(DcKey) is { Length: > 0 } dc ? dc : null;
        prefs.World = storage.Get<string>(WorldKey) is { Length: > 0 } world ? world : null;
        foreach (var skipped in storage.Get<string[]>(SkipKey) ?? [])
        {
            prefs.Skipped.Add(skipped);
        }
        foreach (var added in storage.Get<string[]>(AddKey) ?? [])
        {
            prefs.Added.Add(added);
        }
        return prefs;
    }

    public void Save(IAppStorage storage)
    {
        storage.Set(KindKey, (int?)(int)Kind);
        storage.Set(DcKey, DataCenter);
        storage.Set(WorldKey, World);
        storage.Set(SkipKey, Skipped.ToArray());
        storage.Set(AddKey, Added.ToArray());
    }

    /// <summary>Whether "All" takes in a data centre: a reachable one unless left out, any other only when added.</summary>
    public bool Includes(string dc, string ownDc) =>
        MarketDataCenters.IsReachable(dc, ownDc) ? !Skipped.Contains(dc) : Added.Contains(dc);

    /// <summary>Sets whether "All" takes in a data centre.</summary>
    public void SetIncluded(string dc, string ownDc, bool on)
    {
        var set = MarketDataCenters.IsReachable(dc, ownDc) ? Skipped : Added;
        if (on == (set == Added))
        {
            set.Add(dc);
        }
        else
        {
            set.Remove(dc);
        }
    }

    /// <summary>Back to the default: every reachable data centre and nothing else.</summary>
    public void ResetIncluded()
    {
        Skipped.Clear();
        Added.Clear();
    }

    /// <summary>The data centres "All" includes, or the reachable ones when nothing would be left.</summary>
    public IReadOnlyList<string> Included(string ownDc)
    {
        var included = MarketDataCenters.All(ownDc).SelectMany(g => g.Dcs).Where(dc => Includes(dc, ownDc)).ToArray();
        return included.Length > 0 ? included : MarketDataCenters.Reachable(ownDc).SelectMany(g => g.Dcs).ToArray();
    }

    /// <summary>The view these prefs give from the player's own world, data centre and region. The middle pill's
    /// data centre is always one "All" includes, falling back to the player's own and then to the first included;
    /// the first pill's world is always one of that data centre's worlds.</summary>
    public MarketView Resolve((MarketScope World, MarketScope DataCenter, MarketScope Region) scopes)
    {
        var ownDc = scopes.DataCenter.ApiName;
        var ownWorld = scopes.World.ApiName;
        var included = Included(ownDc);
        var dc = Pick(DataCenter, included) ?? Pick(ownDc, included) ?? included[0];
        var worlds = MarketDataCenters.Worlds(dc, ownDc, ownWorld);
        var world = Pick(World, worlds) ?? Pick(ownWorld, worlds) ?? worlds[0];
        var homeDc = string.Equals(dc, ownDc, StringComparison.OrdinalIgnoreCase);
        var homeWorld = homeDc && string.Equals(world, ownWorld, StringComparison.OrdinalIgnoreCase);

        switch (Kind)
        {
            case MarketScopeKind.World:
            {
                var scope = homeWorld ? scopes.World : new MarketScope(MarketScopeKind.World, world);
                return new MarketView(MarketScopeKind.World, [scope], world, dc, homeWorld) { Primary = scope };
            }
            case MarketScopeKind.DataCenter:
            {
                var scope = homeDc ? scopes.DataCenter : new MarketScope(MarketScopeKind.DataCenter, dc);
                return new MarketView(MarketScopeKind.DataCenter, [scope], world, dc, homeDc) { Primary = scope };
            }
            default:
            {
                var sources = new List<MarketScope>();
                var filtered = false;
                foreach (var group in MarketDataCenters.All(ownDc))
                {
                    var kept = group.Dcs.Where(d => included.Contains(d, StringComparer.OrdinalIgnoreCase)).ToArray();
                    var reachable = group.Dcs.Any(d => MarketDataCenters.IsReachable(d, ownDc));
                    filtered |= reachable ? kept.Length < group.Dcs.Count : kept.Length > 0;
                    if (kept.Length == group.Dcs.Count)
                    {
                        sources.Add(new MarketScope(MarketScopeKind.Region, group.Region));
                        continue;
                    }
                    sources.AddRange(kept.Select(d => new MarketScope(MarketScopeKind.DataCenter, d)));
                }
                return new MarketView(MarketScopeKind.Region, [.. sources], world, dc, false)
                {
                    Primary = scopes.Region,
                    Filtered = filtered,
                };
            }
        }
    }

    private static string? Pick(string? wanted, IReadOnlyList<string> from) =>
        wanted is null ? null : from.FirstOrDefault(x => string.Equals(x, wanted, StringComparison.OrdinalIgnoreCase));
}

/// <summary>The public data centres and their worlds, from the game's sheets, keeping only data centres with public
/// worlds: Japan is one data centre, Elemental, with all 32 worlds (Gaia, Mana and Meteor have none), and a data
/// centre not open yet is left out. Without game data only the player's own data centre and world are known.</summary>
internal static class MarketDataCenters
{
    internal sealed record Group(string Region, IReadOnlyList<string> Dcs);

    private static readonly (AetherLove.Shared.Profile.Enums.Region Region, string Name)[] Regions =
    [
        (AetherLove.Shared.Profile.Enums.Region.NorthAmerica, "North-America"),
        (AetherLove.Shared.Profile.Enums.Region.Europe, "Europe"),
        (AetherLove.Shared.Profile.Enums.Region.Oceania, "Oceania"),
        (AetherLove.Shared.Profile.Enums.Region.Japan, "Japan"),
    ];

    /// <summary>The regions a player can travel to from each region, their own first: North America and Europe
    /// each reach Oceania, Oceania reaches both, Japan stays on its own.</summary>
    private static readonly Dictionary<string, string[]> Travel = new()
    {
        ["North-America"] = ["North-America", "Oceania"],
        ["Europe"] = ["Europe", "Oceania"],
        ["Oceania"] = ["Oceania", "North-America", "Europe"],
        ["Japan"] = ["Japan"],
    };

    /// <summary>The regions reachable from <paramref name="ownDc"/>'s region, each with its public data centres.
    /// Without readable sheets, just the player's own data centre.</summary>
    public static IReadOnlyList<Group> Reachable(string ownDc)
    {
        var own = GameWorldData.RegionOfDataCenter(ownDc) is { } region
            ? Regions.FirstOrDefault(r => r.Region == region).Name
            : null;
        if (own is null || !Travel.TryGetValue(own, out var reachable))
        {
            return [new Group(own ?? "", [ownDc])];
        }
        var groups = new List<Group>();
        foreach (var name in reachable)
        {
            var dcs = DataCenters(Regions.First(r => r.Name == name).Region);
            if (dcs.Count > 0)
            {
                groups.Add(new Group(name, dcs));
            }
        }
        return groups.Count > 0 ? groups : [new Group(own, [ownDc])];
    }

    /// <summary>Every region with its public data centres: the reachable regions first, in reach order, then the rest.</summary>
    public static IReadOnlyList<Group> All(string ownDc)
    {
        var groups = Reachable(ownDc).ToList();
        foreach (var (region, name) in Regions)
        {
            if (groups.Any(g => g.Region == name))
            {
                continue;
            }
            var dcs = DataCenters(region);
            if (dcs.Count > 0)
            {
                groups.Add(new Group(name, dcs));
            }
        }
        return groups;
    }

    public static bool IsReachable(string dc, string ownDc) =>
        Reachable(ownDc).Any(g => g.Dcs.Contains(dc, StringComparer.OrdinalIgnoreCase));

    /// <summary>A data centre's public worlds, sorted; without readable sheets, the player's own world.</summary>
    public static IReadOnlyList<string> Worlds(string dc, string ownDc, string ownWorld)
    {
        var worlds = GameWorldData.Worlds(dc);
        if (worlds.Count > 0)
        {
            return worlds;
        }
        return [string.Equals(dc, ownDc, StringComparison.OrdinalIgnoreCase) ? ownWorld : dc];
    }

    private static IReadOnlyList<string> DataCenters(AetherLove.Shared.Profile.Enums.Region region) =>
        GameWorldData.DataCenters(region).Where(dc => GameWorldData.Worlds(dc).Count > 0).ToArray();
}
