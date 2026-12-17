using MessagePack;

namespace AetherLove.Shared.Housing;

/// <summary>One world the housing mirror knows about.</summary>
[MessagePackObject(keyAsPropertyName: true)]
public sealed record HousingWorldDto(
    int Id,
    string Name,
    int DatacenterId,
    string DatacenterName);

/// <summary>One open plot as PaissaDB last reported it. Ward and plot numbers are 0-based; display adds 1.
/// Timestamps are unix epoch seconds. <see cref="PurchaseSystem"/> is a bit set of
/// <see cref="HousingPurchase"/>; <see cref="LottoPhase"/> is one of <see cref="HousingLottoPhase"/>.</summary>
[MessagePackObject(keyAsPropertyName: true)]
public sealed record HousingPlotDto(
    int WorldId,
    int DistrictId,
    int WardNumber,
    int PlotNumber,
    int Size,
    long Price,
    double LastUpdatedTime,
    double FirstSeenTime,
    double EstTimeOpenMin,
    double EstTimeOpenMax,
    int PurchaseSystem,
    int? LottoEntries,
    int? LottoPhase,
    double? LottoPhaseUntil);

/// <summary>One residential district of a world with every plot currently open in it.</summary>
[MessagePackObject(keyAsPropertyName: true)]
public sealed record HousingDistrictDto(
    int Id,
    string Name,
    HousingPlotDto[] OpenPlots);

/// <summary>A world's full open-plot picture, as the server's mirror holds it right now.</summary>
[MessagePackObject(keyAsPropertyName: true)]
public sealed record HousingWorldDetailDto(
    int Id,
    string Name,
    HousingDistrictDto[] Districts);

/// <summary>One live change to a plot. A <see cref="HousingPlotChangeKind.Sold"/> change only carries the
/// plot's address and size; its other fields are zero and must not be read.</summary>
[MessagePackObject(keyAsPropertyName: true)]
public sealed record HousingPlotChangeDto(
    HousingPlotChangeKind Kind,
    HousingPlotDto Plot);

/// <summary>Batched live plot changes, broadcast to every connected client.</summary>
[MessagePackObject(keyAsPropertyName: true)]
public sealed record HousingPlotsChangedPushDto(
    HousingPlotChangeDto[] Changes);
