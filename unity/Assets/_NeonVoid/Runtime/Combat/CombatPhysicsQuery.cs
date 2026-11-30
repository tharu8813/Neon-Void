using System;
using System.Collections.Generic;
using NeonVoid.Combat.Projectiles;
using UnityEngine;

namespace NeonVoid.Combat
{
    /// <summary>Main-thread scoped scratch storage. Nested queries hold independent leases.
    /// Saturation always falls back to the full query; returned buffers retain no collider references.</summary>
    public sealed class CombatPhysicsQuery : IDisposable
    {
        public const int Capacity=16;
        // Retention limit only, never a hit/actor limit.
        public const int MaxBufferCapacity=128;
        public const int MaxRetained=16;
        private static readonly Stack<CombatPhysicsQuery> Idle=new Stack<CombatPhysicsQuery>();
        private static readonly IComparer<RaycastHit> DistanceOrder=new DistanceComparer();
        private Collider[] _overlapBuffer, _overlaps;
        private RaycastHit[] _sweepBuffer, _hits;
        private ProjectileHitLedger _ledger;
        private bool _rented;
        private int _overlapWritten, _sweepWritten;
        public int Count {get;private set;}
        public bool UsedFullQuery {get;private set;}
        private sealed class DistanceComparer : IComparer<RaycastHit>
        {
            public int Compare(RaycastHit a, RaycastHit b)
            {
                int distance = a.distance.CompareTo(b.distance);
                if (distance != 0) return distance;
                // Initial overlaps can share distance zero. Solid scenery wins a tie,
                // otherwise a shot may damage an actor through a wall at its muzzle.
                bool aActor = a.collider != null && a.collider.GetComponentInParent<CombatActor>() != null;
                bool bActor = b.collider != null && b.collider.GetComponentInParent<CombatActor>() != null;
                return aActor.CompareTo(bActor);
            }
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetPool()=>Idle.Clear();
        private static CombatPhysicsQuery Rent()
        {
            var q=Idle.Count>0?Idle.Pop():new CombatPhysicsQuery();
            q._rented=true;
            return q;
        }
        public static CombatPhysicsQuery Overlap(Vector3 center,float radius)
        {
            var q=Rent();
            try
            {
                if(q._overlapBuffer==null) q._overlapBuffer=new Collider[Capacity];
                q._overlaps=q._overlapBuffer;
                q.Count=Physics.OverlapSphereNonAlloc(center,radius,q._overlaps,~0,QueryTriggerInteraction.Ignore);
                q._overlapWritten=q.Count;
                if(q.Count==q._overlapBuffer.Length)
                {
                    q._overlaps=Physics.OverlapSphere(center,radius,~0,QueryTriggerInteraction.Ignore);
                    q.Count=q._overlaps.Length;
                    q.UsedFullQuery=true;
                    // Learn the density for the next lease. The current full query is
                    // authoritative; a saturated non-alloc query may have omitted hits.
                    int next=CapacityFor(q._overlapBuffer.Length,q.Count);
                    if(next>q._overlapBuffer.Length)
                    {
                        q._overlapBuffer=new Collider[next];
                        q._overlapWritten=0;
                    }
                }
                return q;
            }
            catch {q.Dispose();throw;}
        }
        public static CombatPhysicsQuery Sweep(Vector3 origin,float radius,Vector3 direction,float distance,
            bool includeInitialOverlaps = true)
        {
            var q=Rent();
            try
            {
                // Preserve SphereCastAll's initial-overlap behavior, including at the muzzle.
                if(!includeInitialOverlaps || !Physics.CheckSphere(origin,radius,~0,QueryTriggerInteraction.Ignore))
                {
                    if(q._sweepBuffer==null) q._sweepBuffer=new RaycastHit[Capacity];
                    q._hits=q._sweepBuffer;
                    q.Count=Physics.SphereCastNonAlloc(origin,radius,direction,q._hits,distance,~0,QueryTriggerInteraction.Ignore);
                    q._sweepWritten=q.Count;
                }
                bool saturated=q._hits!=null && q.Count==q._sweepBuffer.Length;
                if(q._hits==null || saturated)
                {
                    q._hits=Physics.SphereCastAll(origin,radius,direction,distance,~0,QueryTriggerInteraction.Ignore);
                    q.Count=q._hits.Length;
                    q.UsedFullQuery=true;
                    // Initial overlap still requires SphereCastAll; only non-alloc
                    // saturation teaches the next lease a larger buffer size.
                    if(saturated)
                    {
                        int next=CapacityFor(q._sweepBuffer.Length,q.Count);
                        if(next>q._sweepBuffer.Length)
                        {
                            q._sweepBuffer=new RaycastHit[next];
                            q._sweepWritten=0;
                        }
                    }
                }
                Array.Sort(q._hits,0,q.Count,DistanceOrder);
                return q;
            }
            catch {q.Dispose();throw;}
        }
        private static int CapacityFor(int current,int fullCount)
        {
            // Reserve one spare slot so an exactly full buffer never masquerades as
            // a complete result. Bound retained memory; huge queries still use full results.
            while(current<=fullCount && current<MaxBufferCapacity)
                current*=2;
            return current;
        }

        /// <summary>Tests solid scenery between actors using the same filtering as shots.</summary>
        public static bool HasClearPath(Vector3 from, Vector3 to, float radius = 0.05f)
        {
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            if (distance <= 0.001f) return true;

            using var hits = Sweep(from, radius, delta / distance, distance, includeInitialOverlaps: false);
            for (int i = 0; i < hits.Count; ++i)
            {
                Collider collider = hits.HitAt(i).collider;
                if (collider != null && collider.GetComponentInParent<CombatActor>() == null)
                    return false;
            }
            return true;
        }

        public Collider ColliderAt(int i)
        {
            if(!_rented || _overlaps==null || i<0 || i>=Count) throw new ArgumentOutOfRangeException(nameof(i));
            return _overlaps[i];
        }
        public RaycastHit HitAt(int i)
        {
            if(!_rented || _hits==null || i<0 || i>=Count) throw new ArgumentOutOfRangeException(nameof(i));
            return _hits[i];
        }
        internal ProjectileHitLedger Ledger(int targets)
        {
            if(!_rented) throw new InvalidOperationException("Returned query.");
            if(_ledger==null) _ledger=new ProjectileHitLedger(targets);
            else _ledger.ResetForReuse(targets);
            return _ledger;
        }
        public void Dispose()
        {
            if(!_rented) return;
            _rented=false;
            if(_overlapWritten>0) Array.Clear(_overlapBuffer,0,_overlapWritten);
            if(_sweepWritten>0) Array.Clear(_sweepBuffer,0,_sweepWritten);
            _overlapWritten=0; _sweepWritten=0;
            _overlaps=null; _hits=null; _ledger?.ResetForReuse();
            Count=0; UsedFullQuery=false;
            if(Idle.Count<MaxRetained) Idle.Push(this);
        }
    }
}
