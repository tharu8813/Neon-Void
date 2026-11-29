using System;
using System.Collections.Generic;

namespace NeonVoid.Core
{
    /// <summary>Stable tick order. Removals take effect immediately, registrations begin next
    /// tick, even when a pooled receiver is returned and rented again during the same tick.
    /// No snapshot array or sorting allocation per tick.</summary>
    public sealed class TickReceiverSet
    {
        private readonly List<ISimulationTickReceiver> _active = new List<ISimulationTickReceiver>();
        private readonly List<ISimulationTickReceiver> _pending = new List<ISimulationTickReceiver>();
        private bool _stepping, _hasHoles;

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
            if(receiver==null || _active.Contains(receiver) || _pending.Contains(receiver)) return;
            if(_stepping) _pending.Add(receiver);
            else Insert(receiver);
        }

        private void Insert(ISimulationTickReceiver receiver)
        {
            int index=_active.Count;
            while(index>0 && _active[index-1].TickOrder>receiver.TickOrder) index--;
            _active.Insert(index,receiver);
        }

        public void Unregister(ISimulationTickReceiver receiver)
        {
            if(receiver==null) return;
            _pending.Remove(receiver);
            int index=_active.IndexOf(receiver);
            if(index<0) return;
            if(_stepping) { _active[index]=null; _hasHoles=true; }
            else _active.RemoveAt(index);
        }

        public void Step(long tick)
        {
            if(_stepping) throw new InvalidOperationException("Nested simulation tick.");
            _stepping=true;
            try
            {
                for(int i=0;i<_active.Count;i++) _active[i]?.OnSimulationTick(tick);
            }
            finally
            {
                _stepping=false;
                if(_hasHoles)
                {
                    int write=0;
                    for(int read=0;read<_active.Count;read++)
                        if(_active[read]!=null) _active[write++]=_active[read];
                    _active.RemoveRange(write,_active.Count-write);
                    _hasHoles=false;
                }
                foreach(var receiver in _pending) Insert(receiver);
                _pending.Clear();
            }
        }
    }
}
