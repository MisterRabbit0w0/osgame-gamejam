namespace Shopkeeper.Core.Models;

public sealed class GameConfig
{
    public const int DefaultWarehouseWidth = 6;
    public const int DefaultWarehouseHeight = 5;
    public const int DefaultDailyCommissionLimit = 3;
    public const int DefaultDailyCommissionPerRecipeLimit = 1;

    public int TotalDays { get; set; } = 15;
    public int StartingCash { get; set; } = 180;
    public int DailyUtilityCost { get; set; } = 28;
    public int BankruptcyThreshold { get; set; } = 0;
    public int WarehouseWidth { get; set; } = DefaultWarehouseWidth;
    public int WarehouseHeight { get; set; } = DefaultWarehouseHeight;
    public int DailyCommissionLimit { get; set; } = DefaultDailyCommissionLimit;
    public int DailyCommissionPerRecipeLimit { get; set; } = DefaultDailyCommissionPerRecipeLimit;
    public double NormalNpcBuyProbability { get; set; } = 0.5;
    public double NormalNpcInStockBuyWeight { get; set; } = 12.0;
    public double NormalNpcOutOfStockBuyWeight { get; set; } = 1.0;
    public double NormalNpcPreferredItemMultiplier { get; set; } = 1.5;
    public EncounterDirectorConfig EncounterDirector { get; set; } = new();
    public Dictionary<string, int> StartingInventory { get; set; } = new();
    public List<DayQuotaBand> DailyQuotaBands { get; set; } = new()
    {
        new DayQuotaBand { FromDay = 1, ToDay = 5, Quota = 5 },
        new DayQuotaBand { FromDay = 6, ToDay = 14, Quota = 6 },
        new DayQuotaBand { FromDay = 15, ToDay = 15, Quota = 7 }
    };

    public int GetQuotaForDay(int day)
    {
        foreach (var band in DailyQuotaBands)
        {
            if (day >= band.FromDay && day <= band.ToDay)
            {
                if (band.ForenoonQuota.HasValue || band.AfternoonQuota.HasValue)
                {
                    int forenoon = Math.Max(0, band.ForenoonQuota ?? Math.Max(0, band.Quota - (band.AfternoonQuota ?? 0)));
                    int afternoon = Math.Max(0, band.AfternoonQuota ?? Math.Max(0, band.Quota - forenoon));
                    return forenoon + afternoon;
                }
                return band.Quota;
            }
        }
        return 5;
    }

    public (int ForenoonQuota, int AfternoonQuota) GetPeriodQuotasForDay(int day)
    {
        foreach (var band in DailyQuotaBands)
        {
            if (day >= band.FromDay && day <= band.ToDay)
            {
                if (band.ForenoonQuota.HasValue || band.AfternoonQuota.HasValue)
                {
                    int forenoon = Math.Max(0, band.ForenoonQuota ?? Math.Max(0, band.Quota - (band.AfternoonQuota ?? 0)));
                    int afternoon = Math.Max(0, band.AfternoonQuota ?? Math.Max(0, band.Quota - forenoon));
                    return (forenoon, afternoon);
                }
                return SplitDailyQuota(band.Quota);
            }
        }
        return SplitDailyQuota(GetQuotaForDay(day));
    }

    public static (int ForenoonQuota, int AfternoonQuota) SplitDailyQuota(int totalQuota)
    {
        int total = Math.Max(0, totalQuota);
        int forenoon = (total + 1) / 2;
        int afternoon = total - forenoon;
        return (forenoon, afternoon);
    }
}

public sealed class DayQuotaBand
{
    public int FromDay { get; set; }
    public int ToDay { get; set; }
    public int Quota { get; set; }
    public int? ForenoonQuota { get; set; }
    public int? AfternoonQuota { get; set; }
}
