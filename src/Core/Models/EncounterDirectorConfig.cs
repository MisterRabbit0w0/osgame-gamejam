namespace Shopkeeper.Core.Models;

/// <summary>
/// Data-driven configuration for the Inventory-Aware Encounter Director.
/// Controls the buy/sell shuffle bag, DDA deadbands and response curves,
/// Smart Drop context/exploration split, soft utility multipliers, and stateful soft/hard pity.
/// </summary>
public sealed class EncounterDirectorConfig
{
    public bool Enabled { get; set; } = true;

    // Shuffle bag (without-replacement buy/sell pacing)
    public int BuySellBagSize { get; set; } = 4;

    // DDA deadbands, response curves & bias cap (actuator saturation)
    public double LowCashDeadbandMultiplier { get; set; } = 1.6;
    public double HighOccupancyDeadband { get; set; } = 0.70;
    public double MaxBuyBiasDelta { get; set; } = 0.24;
    public int LowStockDeadbandUnits { get; set; } = 3;
    public double EmptyStockSellerBiasDelta { get; set; } = -0.32;

    // Bounded rolling Adaptation Factor (feedback damper)
    public double MinAdaptationFactor { get; set; } = 0.65;
    public double MaxAdaptationFactor { get; set; } = 1.40;
    public double AdaptationStepOnStockout { get; set; } = 0.08;
    public double AdaptationStepOnOverflowStress { get; set; } = 0.06;
    public double AdaptationStepOnLowCashClosing { get; set; } = 0.10;
    public double AdaptationDecayOnHealthyTrade { get; set; } = 0.035;
    public double AdaptationDailyHealthyDecay { get; set; } = 0.06;

    // Smart Drop split (context-relevant pool vs. natural neighborhood exploration noise)
    public double BuyerContextSplitProbability { get; set; } = 0.80;
    public double SellerContextSplitProbability { get; set; } = 0.80;

    // Buyer utility multipliers & anti-script cooldown
    public double SameDayPurchaseCooldownMultiplier { get; set; } = 0.35;
    public int StagnantAgeStartDays { get; set; } = 2;
    public double MaxAgingWeightMultiplier { get; set; } = 2.20;
    public double CraftedOutputWeightMultiplier { get; set; } = 1.85;
    public double HighOccupancyLargeItemMultiplier { get; set; } = 1.65;
    public double RepeatRequestDecayMultiplier { get; set; } = 0.25;
    public double MaxSingleItemUtilityMultiplier { get; set; } = 3.20;

    // Seller utility, Dynamic Resupply (commission input deficit) & pool affinity
    public double CommissionDeficitWeightMultiplier { get; set; } = 2.40;
    public double PartialRecipeSynergyMultiplier { get; set; } = 1.35;
    public int EarlyDayAffinityMaxDay { get; set; } = 4;
    public double EarlyDayAffinityBonus { get; set; } = 0.25;
    public double ZeroStockRestockMultiplier { get; set; } = 1.30;
    public double OverstockedDuplicatePenaltyMultiplier { get; set; } = 0.45;
    public double LargeItemTightSpacePenaltyMultiplier { get; set; } = 0.40;

    // Stateful Soft / Hard Pity thresholds
    public int StockoutSoftPityThreshold { get; set; } = 1;
    public int StockoutHardPityThreshold { get; set; } = 2;
    public int StagnantItemSoftPityDays { get; set; } = 3;
    public int StagnantItemHardPityDays { get; set; } = 5;
    public int DirectiveSoftPitySellerVisits { get; set; } = 2;
    public int DirectiveHardPitySellerVisits { get; set; } = 5;
    public int CommissionInputSoftPitySellerVisits { get; set; } = 3;
    public int CommissionInputHardPitySellerVisits { get; set; } = 6;
}
