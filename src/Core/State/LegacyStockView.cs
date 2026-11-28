using System.Collections;
using System.Diagnostics.CodeAnalysis;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.Core.State;

/// <summary>
/// Compatibility dictionary view over <see cref="GameState"/> stock instances.
/// <see cref="GameState.WarehouseItems"/>, <see cref="GameState.CounterItem"/>, and
/// <see cref="GameState.PendingDeliveryItemIds"/> remain the single source of truth.
/// </summary>
public sealed class LegacyStockView : IDictionary<string, int>, IReadOnlyDictionary<string, int>
{
    private readonly GameState? _state;
    private readonly Dictionary<string, int>? _detached;

    public LegacyStockView()
    {
        _detached = new Dictionary<string, int>(StringComparer.Ordinal);
    }

    public LegacyStockView(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        _state = state;
    }

    public int this[string key]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(key);
            if (TryGetValue(key, out int value))
            {
                return value;
            }
            throw new KeyNotFoundException($"The given key '{key}' was not present in the stock view.");
        }
        set
        {
            ArgumentNullException.ThrowIfNull(key);
            SetCount(key, value);
        }
    }

    public ICollection<string> Keys => Snapshot().Keys;
    public ICollection<int> Values => Snapshot().Values;
    IEnumerable<string> IReadOnlyDictionary<string, int>.Keys => Snapshot().Keys;
    IEnumerable<int> IReadOnlyDictionary<string, int>.Values => Snapshot().Values;

    public int Count => Snapshot().Count;
    public bool IsReadOnly => false;

    public int GetValueOrDefault(string key, int defaultValue = 0) =>
        key is not null && TryGetValue(key, out int value) ? value : defaultValue;

    public bool ContainsKey(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return TryGetValue(key, out _);
    }

    public bool TryGetValue(string key, [MaybeNullWhen(false)] out int value)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (_state is null)
        {
            return _detached!.TryGetValue(key, out value) && value > 0;
        }

        int count = CountInState(_state, key);
        if (count > 0)
        {
            value = count;
            return true;
        }

        value = 0;
        return false;
    }

    public void Add(string key, int value)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (value < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Stock quantity cannot be negative.");
        }
        if (ContainsKey(key))
        {
            throw new ArgumentException($"An item with the same key '{key}' already exists.", nameof(key));
        }
        if (value > 0)
        {
            SetCount(key, value);
        }
    }

    public bool TryAdd(string key, int value)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (value < 0 || ContainsKey(key))
        {
            return false;
        }
        if (value > 0)
        {
            SetCount(key, value);
        }
        return true;
    }

    public bool Remove(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!ContainsKey(key))
        {
            return false;
        }
        SetCount(key, 0);
        return true;
    }

    public bool Remove(string key, out int value)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!TryGetValue(key, out value))
        {
            return false;
        }
        SetCount(key, 0);
        return true;
    }

    public void Clear()
    {
        if (_state is null)
        {
            _detached!.Clear();
            return;
        }

        foreach (var w in _state.WarehouseItems)
        {
            _state.StoragePlacements?.Remove(w.InstanceId);
        }
        if (_state.CounterItem is not null)
        {
            _state.StoragePlacements?.Remove(_state.CounterItem.InstanceId);
        }

        _state.WarehouseItems.Clear();
        _state.PendingDeliveryItemIds.Clear();
        _state.CounterItem = null;
    }

    public void Add(KeyValuePair<string, int> item) => Add(item.Key, item.Value);

    public bool Contains(KeyValuePair<string, int> item) =>
        item.Key is not null && TryGetValue(item.Key, out int val) && val == item.Value;

    public void CopyTo(KeyValuePair<string, int>[] array, int arrayIndex) =>
        ((ICollection<KeyValuePair<string, int>>)Snapshot()).CopyTo(array, arrayIndex);

    public bool Remove(KeyValuePair<string, int> item)
    {
        if (!Contains(item))
        {
            return false;
        }
        SetCount(item.Key, 0);
        return true;
    }

    public IEnumerator<KeyValuePair<string, int>> GetEnumerator() => Snapshot().GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private Dictionary<string, int> Snapshot()
    {
        if (_state is null)
        {
            return _detached!;
        }

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var w in _state.WarehouseItems)
        {
            if (!string.IsNullOrWhiteSpace(w.ItemId))
            {
                counts[w.ItemId] = counts.GetValueOrDefault(w.ItemId) + 1;
            }
        }

        if (_state.CounterItem is { ItemId.Length: > 0 } counter)
        {
            counts[counter.ItemId] = counts.GetValueOrDefault(counter.ItemId) + 1;
        }

        foreach (var pendingId in _state.PendingDeliveryItemIds)
        {
            if (!string.IsNullOrWhiteSpace(pendingId))
            {
                counts[pendingId] = counts.GetValueOrDefault(pendingId) + 1;
            }
        }

        return counts;
    }

    private static int CountInState(GameState state, string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return 0;
        }

        int count = 0;
        foreach (var w in state.WarehouseItems)
        {
            if (string.Equals(w.ItemId, id, StringComparison.Ordinal))
            {
                count++;
            }
        }

        if (state.CounterItem is not null &&
            string.Equals(state.CounterItem.ItemId, id, StringComparison.Ordinal))
        {
            count++;
        }

        foreach (var pendingId in state.PendingDeliveryItemIds)
        {
            if (string.Equals(pendingId, id, StringComparison.Ordinal))
            {
                count++;
            }
        }

        return count;
    }

    private void SetCount(string id, int rawValue)
    {
        int target = Math.Max(0, rawValue);
        if (_state is null)
        {
            if (target == 0)
            {
                _detached!.Remove(id);
            }
            else
            {
                _detached![id] = target;
            }
            return;
        }

        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        int current = CountInState(_state, id);
        if (target > current)
        {
            var economy = new EconomySystem();
            for (int n = current; n < target; n++)
            {
                if (!economy.TryAddItemToWarehouse(_state, data: null, id, out _).Success)
                {
                    _state.PendingDeliveryItemIds.Add(id);
                }
            }
            return;
        }

        // Deduct in the exact same order as EconomySystem.RemoveItem:
        // WarehouseItems (from back) -> CounterItem -> PendingDeliveryItemIds (from back).
        for (int n = current; n > target; n--)
        {
            int warehouseIdx = _state.WarehouseItems.FindLastIndex(
                w => string.Equals(w.ItemId, id, StringComparison.Ordinal));
            if (warehouseIdx >= 0)
            {
                var removedId = _state.WarehouseItems[warehouseIdx].InstanceId;
                _state.WarehouseItems.RemoveAt(warehouseIdx);
                _state.StoragePlacements?.Remove(removedId);
                continue;
            }

            if (_state.CounterItem is not null &&
                string.Equals(_state.CounterItem.ItemId, id, StringComparison.Ordinal))
            {
                var removedId = _state.CounterItem.InstanceId;
                _state.CounterItem = null;
                _state.StoragePlacements?.Remove(removedId);
                continue;
            }

            int pendingIdx = _state.PendingDeliveryItemIds.FindLastIndex(
                p => string.Equals(p, id, StringComparison.Ordinal));
            if (pendingIdx >= 0)
            {
                _state.PendingDeliveryItemIds.RemoveAt(pendingIdx);
            }
        }
    }
}
