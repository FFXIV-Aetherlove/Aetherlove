using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AetherLove.Services.Hub;
using AetherLove.Shared.Housing;

namespace AetherLove.Services.Realtor;

/// <summary>Housing data for the Realtor app, read from the AetherLove server's PaissaDB mirror over the hub.
/// The world list is held for a day and per-world detail for a few minutes; concurrent requests for the same
/// key share one in-flight call. Live <c>HousingPlotsChanged</c> pushes patch the cached worlds in between,
/// and <see cref="Revision"/> ticks so open screens re-read.
///
/// A cached world is never mutated: a push builds a new <see cref="PaissaWorldDetail"/> and swaps it in, so
/// the draw thread can keep iterating the one it holds while a push lands on a thread-pool thread.</summary>
public sealed class RealtorDataService
{
    private static readonly TimeSpan WorldsTtl = TimeSpan.FromHours(24);
    private static readonly TimeSpan DetailTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan FailTtl = TimeSpan.FromSeconds(60);

    private readonly AetherHubContext _hub;
    private readonly object _gate = new();
    private Task<List<PaissaWorldSummary>?>? _worldsTask;
    private DateTimeOffset _worldsAt = DateTimeOffset.MinValue;
    private readonly Dictionary<int, (Task<PaissaWorldDetail?> Task, DateTimeOffset At)> _details = [];
    private int _revision;

    public RealtorDataService(AetherHubContext hub)
    {
        _hub = hub;
    }

    /// <summary>Ticks whenever a live push changes a cached world, or the cache is dropped.</summary>
    public int Revision => Volatile.Read(ref _revision);

    public Task<List<PaissaWorldSummary>?> GetWorldsAsync(CancellationToken ct)
    {
        lock (_gate)
        {
            if (_worldsTask is { } task && !IsStale(task, _worldsAt, WorldsTtl))
            {
                return task;
            }
            _worldsAt = DateTimeOffset.UtcNow;
            _worldsTask = FetchWorldsAsync(ct);
            return _worldsTask;
        }
    }

    public Task<PaissaWorldDetail?> GetWorldAsync(int worldId, CancellationToken ct)
    {
        lock (_gate)
        {
            if (_details.TryGetValue(worldId, out var entry) && !IsStale(entry.Task, entry.At, DetailTtl))
            {
                return entry.Task;
            }
            var task = FetchWorldDetailAsync(worldId, ct);
            _details[worldId] = (task, DateTimeOffset.UtcNow);
            return task;
        }
    }

    /// <summary>Patches every cached world a push touches. Worlds nobody has opened are skipped: their first
    /// read fetches the server's current copy anyway.</summary>
    public void ApplyPush(HousingPlotsChangedPushDto push)
    {
        var changed = false;
        lock (_gate)
        {
            foreach (var group in push.Changes.GroupBy(c => c.Plot.WorldId))
            {
                if (!_details.TryGetValue(group.Key, out var entry)
                    || !entry.Task.IsCompletedSuccessfully
                    || entry.Task.Result is not { } current)
                {
                    continue;
                }
                _details[group.Key] = (Task.FromResult<PaissaWorldDetail?>(Patch(current, group)), entry.At);
                changed = true;
            }
        }
        if (changed)
        {
            Interlocked.Increment(ref _revision);
        }
    }

    /// <summary>Drops every cached world. Called after a hub reconnect, since pushes sent while the
    /// connection was down are gone.</summary>
    public void Invalidate()
    {
        lock (_gate)
        {
            _details.Clear();
        }
        Interlocked.Increment(ref _revision);
    }

    /// <summary>A finished-null (failed) task goes stale after <see cref="FailTtl"/> so the next open
    /// retries; successes live for the full TTL and in-flight fetches are always reused.</summary>
    private static bool IsStale<T>(Task<T?> task, DateTimeOffset fetchedAt, TimeSpan ttl) where T : class
    {
        var age = DateTimeOffset.UtcNow - fetchedAt;
        if (!task.IsCompleted)
        {
            return false;
        }
        if (task.IsFaulted || task.IsCanceled || task.Result is null)
        {
            return age > FailTtl;
        }
        return age > ttl;
    }

    private async Task<List<PaissaWorldSummary>?> FetchWorldsAsync(CancellationToken ct)
    {
        try
        {
            var worlds = await _hub.GetHousingWorldsAsync(ct).ConfigureAwait(false);
            if (worlds.Length == 0)
            {
                UiHost.Log.Warning("[Realtor] The server has no housing worlds yet; its PaissaDB mirror has not loaded.");
                return null;
            }
            return [.. worlds.Select(w => new PaissaWorldSummary
            {
                Id = w.Id,
                Name = w.Name,
                DatacenterId = w.DatacenterId,
                DatacenterName = w.DatacenterName,
            })];
        }
        catch (Exception ex)
        {
            UiHost.Log.Warning($"[Realtor] World list fetch failed: {ex.Message}");
            return null;
        }
    }

    private async Task<PaissaWorldDetail?> FetchWorldDetailAsync(int worldId, CancellationToken ct)
    {
        try
        {
            var detail = await _hub.GetHousingWorldAsync(worldId, ct).ConfigureAwait(false);
            if (detail is null)
            {
                UiHost.Log.Warning($"[Realtor] The server has no housing data for world {worldId} yet; its PaissaDB mirror has not loaded it.");
                return null;
            }
            return Build(detail.Id, detail.Name,
                detail.Districts.Select(d => (d.Id, d.Name, d.OpenPlots.Select(ToPlot))));
        }
        catch (Exception ex)
        {
            UiHost.Log.Warning($"[Realtor] World {worldId} fetch failed: {ex.Message}");
            return null;
        }
    }

    private static PaissaWorldDetail Patch(PaissaWorldDetail current, IEnumerable<HousingPlotChangeDto> changes)
    {
        var districts = current.Districts.ToDictionary(
            d => d.Id,
            d => (d.Name, Plots: (d.OpenPlots ?? []).ToDictionary(p => (p.WardNumber, p.PlotNumber))));
        foreach (var change in changes)
        {
            var plot = change.Plot;
            if (!districts.TryGetValue(plot.DistrictId, out var district))
            {
                district = ("", []);
                districts[plot.DistrictId] = district;
            }
            if (change.Kind == HousingPlotChangeKind.Sold)
            {
                district.Plots.Remove((plot.WardNumber, plot.PlotNumber));
            }
            else
            {
                district.Plots[(plot.WardNumber, plot.PlotNumber)] = ToPlot(plot);
            }
        }
        return Build(current.Id, current.Name,
            districts.OrderBy(d => d.Key).Select(d => (d.Key, d.Value.Name, d.Value.Plots.Values.AsEnumerable())));
    }

    private static PaissaWorldDetail Build(int id, string name,
        IEnumerable<(int Id, string Name, IEnumerable<PaissaPlot> Plots)> districts)
    {
        var built = districts
            .Select(d =>
            {
                var plots = d.Plots.OrderBy(p => p.WardNumber).ThenBy(p => p.PlotNumber).ToList();
                return new PaissaDistrict
                {
                    Id = d.Id,
                    Name = d.Name,
                    OpenPlots = plots,
                    NumOpenPlots = plots.Count,
                    OldestPlotTime = plots.Count == 0 ? 0 : plots.Min(p => p.LastUpdatedTime),
                };
            })
            .ToList();
        var withPlots = built.Where(d => d.NumOpenPlots > 0).ToList();
        return new PaissaWorldDetail
        {
            Id = id,
            Name = name,
            Districts = built,
            NumOpenPlots = built.Sum(d => d.NumOpenPlots),
            OldestPlotTime = withPlots.Count == 0 ? 0 : withPlots.Min(d => d.OldestPlotTime),
        };
    }

    private static PaissaPlot ToPlot(HousingPlotDto p) => new()
    {
        WorldId = p.WorldId,
        DistrictId = p.DistrictId,
        WardNumber = p.WardNumber,
        PlotNumber = p.PlotNumber,
        Size = p.Size,
        Price = p.Price,
        LastUpdatedTime = p.LastUpdatedTime,
        FirstSeenTime = p.FirstSeenTime,
        EstTimeOpenMin = p.EstTimeOpenMin,
        EstTimeOpenMax = p.EstTimeOpenMax,
        PurchaseSystem = p.PurchaseSystem,
        LottoEntries = p.LottoEntries,
        LottoPhase = p.LottoPhase,
        LottoPhaseUntil = p.LottoPhaseUntil,
    };
}
