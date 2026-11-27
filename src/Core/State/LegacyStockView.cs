namespace Shopkeeper.Core.State;

/// <summary>Compatibility view for the timber UI. Warehouse instances remain the source of truth.</summary>
public sealed class LegacyStockView : Dictionary<string, int>
{
    private readonly GameState? _state;
    public LegacyStockView() : base(StringComparer.Ordinal) { }
    public LegacyStockView(GameState state) : this()
    {
        _state = state;
        foreach (string id in state.WarehouseItems.Select(i => i.ItemId)
            .Concat(state.CounterItem is null ? Array.Empty<string>() : new[] { state.CounterItem.ItemId })
            .Concat(state.PendingDeliveryItemIds))
            base[id] = this.GetValueOrDefault(id) + 1;
    }

    public new int this[string id]
    {
        get => base[id];
        set
        {
            if (_state is not null)
            {
                int current = _state.WarehouseItems.Count(i => i.ItemId == id) +
                    (_state.CounterItem?.ItemId == id ? 1 : 0) + _state.PendingDeliveryItemIds.Count(i => i == id);
                for (int n = current; n < value; n++) _state.PendingDeliveryItemIds.Add(id);
                for (int n = current; n > value; n--)
                {
                    int pending = _state.PendingDeliveryItemIds.FindLastIndex(i => i == id);
                    int warehouse = _state.WarehouseItems.FindLastIndex(i => i.ItemId == id);
                    if (pending >= 0) _state.PendingDeliveryItemIds.RemoveAt(pending);
                    else if (warehouse >= 0) _state.WarehouseItems.RemoveAt(warehouse);
                    else if (_state.CounterItem?.ItemId == id) _state.CounterItem = null;
                }
            }
            if (value <= 0) base.Remove(id); else base[id] = value;
        }
    }

    public new void Clear()
    {
        if (_state is not null)
        {
            _state.WarehouseItems.Clear();
            _state.PendingDeliveryItemIds.Clear();
            _state.CounterItem = null;
        }
        base.Clear();
    }
}
