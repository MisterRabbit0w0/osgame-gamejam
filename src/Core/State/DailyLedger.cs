namespace Shopkeeper.Core.State;

public sealed class DailyLedger
{
    public int Day { get; set; }
    public int StartingCash { get; set; }
    public int SalesIncome { get; set; }
    public int PurchaseExpense { get; set; }
    public int CommissionExpense { get; set; }
    public int UtilityCost { get; set; }
    public int OtherDelta { get; set; }
    public int EndingCash { get; set; }
    public int CustomersServed { get; set; }
    public int TradesCompleted { get; set; }
    public List<string> CompletedCommissionOutputs { get; set; } = new();
    public List<string> StolenCounterItems { get; set; } = new();

    public int NetChange => SalesIncome - PurchaseExpense - CommissionExpense - UtilityCost + OtherDelta;

    internal DailyLedger Copy()
    {
        var copy = (DailyLedger)MemberwiseClone();
        if (CompletedCommissionOutputs is not null)
        {
            copy.CompletedCommissionOutputs = new List<string>(CompletedCommissionOutputs);
        }
        if (StolenCounterItems is not null)
        {
            copy.StolenCounterItems = new List<string>(StolenCounterItems);
        }
        return copy;
    }
}
