using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AetherLove.Services.Market;

namespace AetherOS.Apps.Market;

/// <summary>Reads prices for a <see cref="MarketView"/>. A single-source view asks its scope directly. A merged
/// view (a region with some data centres left out) asks each data centre in turn and folds the answers together:
/// the cheapest listing wins, sale velocities add up, the average sale price is weighted by each data centre's
/// sales, and listings and sales are interleaved by price and by time.</summary>
internal static class MarketViewData
{
    public static async Task<IReadOnlyDictionary<uint, AggregatedResult>> AggregatedAsync(MarketDataService data, MarketView view,
        IReadOnlyList<uint> ids, CancellationToken ct)
    {
        if (!view.Merged)
        {
            return await data.GetAggregatedAsync(view.Sources[0], ids, ct).ConfigureAwait(false);
        }
        var perSource = new List<(IReadOnlyDictionary<uint, AggregatedResult> Results, MarketScopeKind Tier)>(view.Sources.Length);
        foreach (var source in view.Sources)
        {
            var tier = source.Kind == MarketScopeKind.Region ? MarketScopeKind.Region : MarketScopeKind.DataCenter;
            perSource.Add((await data.GetAggregatedAsync(source, ids, ct).ConfigureAwait(false), tier));
        }
        var merged = new Dictionary<uint, AggregatedResult>();
        foreach (var id in ids.Distinct())
        {
            var parts = perSource
                .Select(p => p.Results.TryGetValue(id, out var r) ? (Result: r, p.Tier) : (Result: (AggregatedResult?)null, p.Tier))
                .Where(p => p.Result is not null)
                .ToArray();
            if (parts.Length == 0)
            {
                continue;
            }
            merged[id] = new AggregatedResult
            {
                ItemId = id,
                Nq = MergeQuality(parts.Select(p => (p.Result!.Nq, p.Tier))),
                Hq = MergeQuality(parts.Select(p => (p.Result!.Hq, p.Tier))),
            };
        }
        return merged;
    }

    /// <summary>Folds each source's figures, read at that source's own tier, into the region tier of one result.</summary>
    private static AggregatedQuality MergeQuality(IEnumerable<(AggregatedQuality Quality, MarketScopeKind Tier)> qualities)
    {
        AggregatedPricePoint? min = null;
        AggregatedPricePoint? recent = null;
        double velocity = 0;
        double weightedAverage = 0;
        double weight = 0;
        foreach (var (q, tier) in qualities)
        {
            if (q.MinListing?.At(tier) is { Price: > 0 } listing && (min is null || listing.Price < min.Price))
            {
                min = listing;
            }
            if (q.RecentPurchase?.At(tier) is { Price: > 0 } sale && (recent is null || (sale.Timestamp ?? 0) > (recent.Timestamp ?? 0)))
            {
                recent = sale;
            }
            var v = q.DailySaleVelocity?.At(tier)?.Quantity ?? 0;
            velocity += v;
            if (q.AverageSalePrice?.At(tier) is { Price: > 0 } average)
            {
                var w = Math.Max(v, 0.0001);
                weightedAverage += average.Price * w;
                weight += w;
            }
        }
        return new AggregatedQuality
        {
            MinListing = new AggregatedTier<AggregatedPricePoint> { Region = min },
            RecentPurchase = new AggregatedTier<AggregatedPricePoint> { Region = recent },
            AverageSalePrice = new AggregatedTier<AggregatedAverage>
            {
                Region = weight > 0 ? new AggregatedAverage { Price = weightedAverage / weight } : null,
            },
            DailySaleVelocity = new AggregatedTier<AggregatedVelocity> { Region = new AggregatedVelocity { Quantity = velocity } },
        };
    }

    public static async Task<MarketCurrentData?> ItemAsync(MarketDataService data, MarketView view, uint itemId, CancellationToken ct)
    {
        if (!view.Merged)
        {
            return await data.GetItemAsync(view.Sources[0], itemId, ct).ConfigureAwait(false);
        }
        var parts = new List<MarketCurrentData>();
        foreach (var source in view.Sources)
        {
            if (await data.GetItemAsync(source, itemId, ct).ConfigureAwait(false) is { } part)
            {
                parts.Add(part);
            }
        }
        if (parts.Count == 0)
        {
            return null;
        }
        static long MinPositive(IEnumerable<long> values) => values.Where(v => v > 0).DefaultIfEmpty(0).Min();
        return new MarketCurrentData
        {
            ItemId = itemId,
            LastUploadTime = parts.Max(p => p.LastUploadTime),
            Listings = [.. parts.SelectMany(p => p.Listings).OrderBy(l => l.PricePerUnit)],
            RecentHistory = [.. parts.SelectMany(p => p.RecentHistory).OrderByDescending(s => s.Timestamp)],
            MinPriceNQ = MinPositive(parts.Select(p => p.MinPriceNQ)),
            MinPriceHQ = MinPositive(parts.Select(p => p.MinPriceHQ)),
            MaxPriceNQ = parts.Max(p => p.MaxPriceNQ),
            MaxPriceHQ = parts.Max(p => p.MaxPriceHQ),
            NqSaleVelocity = parts.Sum(p => p.NqSaleVelocity),
            HqSaleVelocity = parts.Sum(p => p.HqSaleVelocity),
            HasData = parts.Any(p => p.HasData),
        };
    }

    public static async Task<MarketHistory?> HistoryAsync(MarketDataService data, MarketView view, uint itemId, TimeSpan window,
        CancellationToken ct)
    {
        if (!view.Merged)
        {
            return await data.GetHistoryAsync(view.Sources[0], itemId, window, ct).ConfigureAwait(false);
        }
        var parts = new List<MarketHistory>();
        foreach (var source in view.Sources)
        {
            if (await data.GetHistoryAsync(source, itemId, window, ct).ConfigureAwait(false) is { } part)
            {
                parts.Add(part);
            }
        }
        if (parts.Count == 0)
        {
            return null;
        }
        return new MarketHistory
        {
            ItemId = itemId,
            Entries = [.. parts.SelectMany(p => p.Entries).OrderByDescending(e => e.Timestamp)],
            NqSaleVelocity = parts.Sum(p => p.NqSaleVelocity),
            HqSaleVelocity = parts.Sum(p => p.HqSaleVelocity),
        };
    }
}
