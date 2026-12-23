using System;
using System.Globalization;
using NeonVoid.Combat;
using UnityEngine;

namespace NeonVoid.UI
{
    /// <summary>Bounded presentation groups of HP loss and absorbed hits. No combat side effects.</summary>
    public sealed class DamageNumberBuffer
    {
        public const int Capacity = 48;
        public const float MergeSeconds = 0.16f;
        public const float LifetimeSeconds = 0.8f;

        public struct Entry
        {
            public bool Active;
            public int ActorId;
            public DamageType Type;
            public bool Critical;
            public bool ShieldOnly;
            public bool Healing;
            public Vector3 Position;
            public double Total;
            public int Hits;
            public float StartedAt;
        }

        private readonly Entry[] _entries = new Entry[Capacity];
        public Entry At(int index) => _entries[index];

        // Counts occupied slots (including expired slots until Expire or replacement).
        public int ActiveCount { get; private set; }

        public void Clear()
        {
            if (ActiveCount == 0) return;
            Array.Clear(_entries, 0, _entries.Length);
            ActiveCount = 0;
        }

        public void Expire(float now)
        {
            if (ActiveCount == 0) return;
            for (int i = 0; i < Capacity; i++)
                if (_entries[i].Active && now - _entries[i].StartedAt >= LifetimeSeconds)
                {
                    _entries[i] = default;
                    ActiveCount--;
                }
        }

        public bool Add(int actorId, Vector3 position, in DamageOutcome damage, float now)
        {
            if (damage.Nullified) return false;
            bool health = AddAmount(actorId, position, damage.HealthRemoved, damage.Resolution.Type,
                damage.Resolution.IsCritical, false, false, now);
            bool shield = AddAmount(actorId, position, damage.ShieldAbsorbed, damage.Resolution.Type,
                false, true, false, now);
            return health || shield;
        }

        public bool AddHealing(int actorId, Vector3 position, float restored, float now) =>
            AddAmount(actorId, position, restored, DamageType.Physical, false, false, true, now);

        private bool AddAmount(int actorId, Vector3 position, float removed, DamageType type,
            bool critical, bool shieldOnly, bool healing, float now)
        {
            if (removed <= 0f || float.IsNaN(removed) || float.IsInfinity(removed) ||
                float.IsNaN(now) || float.IsInfinity(now)) return false;

            int vacant = -1;
            int oldest = 0;
            for (int i = 0; i < Capacity; i++)
            {
                ref Entry entry = ref _entries[i];
                if (!entry.Active || now - entry.StartedAt >= LifetimeSeconds)
                {
                    if (vacant < 0) vacant = i;
                    continue;
                }
                if (entry.ActorId == actorId && entry.Type == type &&
                    entry.ShieldOnly == shieldOnly && entry.Critical == critical && entry.Healing == healing &&
                    now >= entry.StartedAt && now - entry.StartedAt <= MergeSeconds)
                {
                    entry.Total += removed;
                    if (entry.Hits < int.MaxValue) entry.Hits++;
                    entry.Position = position;
                    return true;
                }
                if (entry.StartedAt < _entries[oldest].StartedAt) oldest = i;
            }

            int index = vacant >= 0 ? vacant : oldest;
            if (!_entries[index].Active) ActiveCount++;
            _entries[index] = new Entry
            {
                Active = true, ActorId = actorId, Position = position,
                Type = type, Critical = critical, ShieldOnly = shieldOnly, Healing = healing,
                Total = removed, Hits = 1, StartedAt = now,
            };
            return true;
        }

        public static string Format(in Entry entry)
        {
            string amount = entry.Total >= 1000d
                ? entry.Total.ToString("0", CultureInfo.InvariantCulture)
                : entry.Total.ToString("0.##", CultureInfo.InvariantCulture);
            if (entry.Total > 0d && entry.Total < 0.01d) amount = "<0.01";
            if (entry.Healing)
                return "+" + amount + " HP" +
                    (entry.Hits > 1 ? " x" + entry.Hits.ToString(CultureInfo.InvariantCulture) : "");
            string type = entry.ShieldOnly ? "보호막" : entry.Type == DamageType.Magic ? "AP" :
                entry.Type == DamageType.True ? "TRUE" : "AD";
            return (entry.Critical ? "CRIT " : "") + amount + " " + type +
                (entry.Hits > 1 ? " x" + entry.Hits.ToString(CultureInfo.InvariantCulture) : "");
        }
    }
}
