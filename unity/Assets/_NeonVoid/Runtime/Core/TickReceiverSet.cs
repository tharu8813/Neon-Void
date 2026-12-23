using System;
using System.Collections.Generic;

namespace NeonVoid.Core
{
    /// <summary>Stable tick order. Removals take effect immediately, registrations begin next
    /// tick, even when a pooled receiver is returned and rented again during the same tick.
    /// No snapshot array or sorting allocation per tick.</summary>
    public sealed class TickReceiverSet
    {
        private List<ISimulationTickReceiver> _active = new List<ISimulationTickReceiver>();
        private List<ISimulationTickReceiver> _merged = new List<ISimulationTickReceiver>();
        private readonly List<ISimulationTickReceiver> _pending = new List<ISimulationTickReceiver>();
        private readonly Dictionary<ISimulationTickReceiver, int> _activeIndices =
            new Dictionary<ISimulationTickReceiver, int>();
        private readonly Dictionary<ISimulationTickReceiver, int> _pendingIndices =
            new Dictionary<ISimulationTickReceiver, int>();
        private readonly List<PendingEntry> _orderedPending = new List<PendingEntry>();
        private bool _stepping, _hasHoles;

        private readonly struct PendingEntry : IComparable<PendingEntry>
        {
            public readonly ISimulationTickReceiver Receiver;
            public readonly int Order;
            private readonly int _sequence;
            public PendingEntry(ISimulationTickReceiver receiver, int sequence)
            {
                Receiver = receiver;
                Order = receiver.TickOrder;
                _sequence = sequence;
            }

            public int CompareTo(PendingEntry other)
            {
                int order = Order.CompareTo(other.Order);
                return order != 0 ? order : _sequence.CompareTo(other._sequence);
            }
        }

        // Sample only between ticks. Pending registrations and holes are not live receivers.
        public int CountOf<T>() where T : class, ISimulationTickReceiver
        {
            int count = 0;
            foreach (var receiver in _active)
                if (receiver is T) count++;
            return count;
        }

        public void Register(ISimulationTickReceiver receiver)
        {
            if (receiver == null || _activeIndices.ContainsKey(receiver) ||
                _pendingIndices.ContainsKey(receiver)) return;
            if (_stepping)
            {
                _pendingIndices.Add(receiver, _pending.Count);
                _pending.Add(receiver);
            }
            else Insert(receiver);
        }

        private void Insert(ISimulationTickReceiver receiver)
        {
            // Upper bound preserves insertion order among equal priorities.
            int low = 0, high = _active.Count;
            int order = receiver.TickOrder;
            while (low < high)
            {
                int mid = low + (high - low) / 2;
                if (_active[mid].TickOrder <= order) low = mid + 1;
                else high = mid;
            }
            _active.Insert(low, receiver);
            ReindexFrom(low);
        }

        private void ReindexFrom(int start)
        {
            for (int i = start; i < _active.Count; i++)
                _activeIndices[_active[i]] = i;
        }

        public void Unregister(ISimulationTickReceiver receiver)
        {
            if (receiver == null) return;
            if (_pendingIndices.TryGetValue(receiver, out int pending))
            {
                _pendingIndices.Remove(receiver);
                _pending[pending] = null;
                return;
            }

            if (!_activeIndices.TryGetValue(receiver, out int index)) return;
            _activeIndices.Remove(receiver);
            if (_stepping)
            {
                _active[index] = null;
                _hasHoles = true;
            }
            else
            {
                _active.RemoveAt(index);
                ReindexFrom(index);
            }
        }

        public void Step(long tick)
        {
            if (_stepping) throw new InvalidOperationException("Nested simulation tick.");
            _stepping = true;
            try
            {
                for (int i = 0; i < _active.Count; i++)
                    _active[i]?.OnSimulationTick(tick);
            }
            finally
            {
                _stepping = false;
                FlushChanges();
            }
        }

        private void FlushChanges()
        {
            if (_pendingIndices.Count == 0)
            {
                if (_hasHoles)
                {
                    int write = 0;
                    for (int read = 0; read < _active.Count; read++)
                        if (_active[read] != null) _active[write++] = _active[read];
                    _active.RemoveRange(write, _active.Count - write);
                    ReindexFrom(0);
                    _hasHoles = false;
                }
                _pending.Clear();
                return;
            }

            // Sort only newly registered receivers; sequence breaks equal-priority ties.
            // Existing receivers always precede newly registered ones at the same priority.
            for (int i = 0; i < _pending.Count; i++)
                if (_pending[i] != null) _orderedPending.Add(new PendingEntry(_pending[i], i));
            _orderedPending.Sort();
            int oldIndex = 0, newIndex = 0;
            while (oldIndex < _active.Count || newIndex < _orderedPending.Count)
            {
                if (oldIndex < _active.Count && _active[oldIndex] == null)
                {
                    oldIndex++;
                    continue;
                }

                if (newIndex >= _orderedPending.Count ||
                    (oldIndex < _active.Count &&
                     _active[oldIndex].TickOrder <= _orderedPending[newIndex].Order))
                    _merged.Add(_active[oldIndex++]);
                else
                    _merged.Add(_orderedPending[newIndex++].Receiver);
            }

            var previous = _active;
            _active = _merged;
            _merged = previous;
            _merged.Clear();
            ReindexFrom(0);
            _pending.Clear();
            _pendingIndices.Clear();
            _orderedPending.Clear();
            _hasHoles = false;
        }
    }
}
