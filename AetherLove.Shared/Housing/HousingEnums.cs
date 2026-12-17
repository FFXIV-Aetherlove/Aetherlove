namespace AetherLove.Shared.Housing;

public enum HousingPlotChangeKind : short
{
    Opened = 0,
    Updated = 1,
    Sold = 2,
}

/// <summary>Bits of <see cref="HousingPlotDto.PurchaseSystem"/>, as PaissaDB sends them.</summary>
public static class HousingPurchase
{
    public const int Lottery = 1;
    public const int FreeCompany = 2;
    public const int Individual = 4;
}

/// <summary>Values of <see cref="HousingPlotDto.LottoPhase"/>, as PaissaDB sends them.</summary>
public static class HousingLottoPhase
{
    public const int Accepting = 1;
    public const int Results = 2;
    public const int Unavailable = 3;
}
