using NeonVoid.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonVoid.Presentation
{
    public enum CombatBurstKind { Chain, Explosion, Cone, Blink, Heal, Shield, Cleanse, LockOn, EnemyDefeat, BossDefeat }

    /// <summary>
    /// Bounded, world-space cast/proc cues owned by the caster. These are decorative
    /// activation outlines, not a second hit test or a persistent status indicator.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CombatActor))]
    public sealed class CombatBurstVisual : MonoBehaviour
    {
        public const int Capacity = 24;
        public const int ArcSegments = 48;
        public const float Lifetime = 0.24f;
        public const float ExplosionLifetime = 0.36f;

        private static readonly Vector3[] RingDirections = BuildDirections();
        private static Vector3[] BuildDirections()
        {
            var result = new Vector3[ArcSegments];
            for (int i = 0; i < result.Length; i++)
            {
                float angle = 2f * Mathf.PI * i / ArcSegments;
                result[i] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            }
            return result;
        }

        private sealed class Slot
        {
            public LineRenderer Line;
            public float Started;
            public float Duration;
            public bool Defeat;
            public Vector3 ExplosionCenter;
            public float ExplosionRadius;
            public bool StationaryExplosion;
            public float BaseWidth;
            public Color Color;
        }

        private readonly Slot[] _slots = new Slot[Capacity];
        private CombatActor _owner;
        private Material _material;
        private int _next;
        public int AllocatedCount { get; private set; }
        public int EmittedCount { get; private set; }
        public CombatBurstKind LastKind { get; private set; }

        private void Awake() => _owner = GetComponent<CombatActor>();
        private void OnEnable() => _owner.Died += OnDeath;
        private void OnDisable()
        {
            if (_owner != null) _owner.Died -= OnDeath;
            Clear();
        }

        private void OnDeath(CombatActor actor) => Clear();

        public void Clear()
        {
            foreach (Slot slot in _slots)
                if (slot != null && slot.Line != null) slot.Line.enabled = false;
        }

        private static CombatBurstVisual For(CombatActor owner)
        {
            if (owner == null || !owner.IsAlive || !owner.gameObject.activeInHierarchy)
                return null;
            var pool = owner.GetComponent<CombatBurstVisual>();
            if (pool == null) pool = owner.gameObject.AddComponent<CombatBurstVisual>();
            return pool.isActiveAndEnabled ? pool : null;
        }

        public static void Link(CombatActor owner, CombatBurstKind kind, Vector3 from, Vector3 to)
        {
            var pool = For(owner);
            if (pool == null || (to-from).sqrMagnitude <= 1e-6f) return;
            NeonVfx.Sparks(to, to - from, ColorOf(kind), kind == CombatBurstKind.Chain ? 7 : 3, 7f);
            int segments = kind == CombatBurstKind.Chain ? 8 : 1;
            Slot slot = pool.Acquire(kind, segments+1, false);
            if (slot == null) return;
            Vector3 direction = to-from;
            Vector3 side = Vector3.Cross(Vector3.up, direction).normalized;
            float width = Mathf.Min(0.22f, direction.magnitude * 0.12f);
            for (int i=0; i<=segments; i++)
            {
                float t=i/(float)segments;
                // Uneven, tapered lightning silhouette, deterministic and independent
                // of combat RNG. Endpoints always remain the actual resolved link.
                float taper = Mathf.Sin(Mathf.PI * t);
                float variation = 0.65f + ((i * 7) % 5) * 0.0875f;
                float zigzag=i==0 || i==segments ? 0f :
                    (i%2==0 ? -width : width) * taper * variation;
                slot.Line.SetPosition(i,Vector3.Lerp(from,to,t)+side*zigzag);
            }
        }

        public static void Ring(CombatActor owner, CombatBurstKind kind, Vector3 center, float radius)
        {
            if (!ValidRadius(radius)) return;
            var pool=For(owner);
            if (pool==null) return;
            pool.DrawRing(kind,center,radius);
            FillRing(kind, center, radius);
        }

        // The outline above is the honest radius; this is the light inside it.
        private static void FillRing(CombatBurstKind kind, Vector3 center, float radius)
        {
            Color color = ColorOf(kind);
            switch (kind)
            {
                case CombatBurstKind.Explosion:
                    NeonVfx.Floor(FloorEffect.Shockwave, center, radius, color, 0.42f);
                    NeonVfx.Floor(FloorEffect.Glow, center, radius, color, 0.30f);
                    NeonVfx.Sparks(center, Vector3.zero, color, 14, 11f);
                    NeonVfx.Bits(center, color, 6, 6f);
                    break;
                case CombatBurstKind.Heal:
                    NeonVfx.Floor(FloorEffect.Heal, center, radius * 1.9f, color, 0.75f);
                    NeonVfx.Rise(center, radius * 1.3f, color, 22);
                    break;
                case CombatBurstKind.Shield:
                    NeonVfx.Floor(FloorEffect.Hex, center, radius * 1.9f, color, 0.65f);
                    NeonVfx.Rise(center, radius, color, 8, 1.6f);
                    break;
                case CombatBurstKind.Cleanse:
                    NeonVfx.Floor(FloorEffect.Cleanse, center, radius * 2f, color, 0.55f);
                    NeonVfx.Rise(center, radius, color, 14, 4f);
                    break;
                case CombatBurstKind.Cone:
                    NeonVfx.Floor(FloorEffect.Shockwave, center, radius, color, 0.38f);
                    break;
            }
        }

        /// <summary>Decorative world-space defeat outlines; not reward or damage radii.</summary>
        public static void Defeat(CombatActor owner, Vector3 center, bool boss)
        {
            if (!PresentationOptions.HitRings) return;
            NeonVfx.Defeat(center, ColorOf(boss ? CombatBurstKind.BossDefeat : CombatBurstKind.EnemyDefeat), boss ? 2.2f : 1f, boss);
            var pool = For(owner);
            if (pool == null) return;
            if (boss)
            {
                pool.DrawRing(CombatBurstKind.BossDefeat, center, 2.6f);
                pool.DrawRing(CombatBurstKind.BossDefeat, center, 1.45f);
            }
            else
                pool.DrawRing(CombatBurstKind.EnemyDefeat, center, 0.95f);
        }

        public static void Blink(CombatActor owner, Vector3 from, Vector3 to)
        {
            if ((from-to).sqrMagnitude<=1e-6f) return;
            var pool=For(owner);
            if (pool==null) return;
            pool.DrawRing(CombatBurstKind.Blink,from,0.65f);
            pool.DrawRing(CombatBurstKind.Blink,to,0.90f);
            Color blink = ColorOf(CombatBurstKind.Blink);
            NeonVfx.Floor(FloorEffect.Implode, from, 1.5f, blink, 0.38f);
            NeonVfx.Floor(FloorEffect.Shockwave, to, 1.9f, blink, 0.36f);
            NeonVfx.Bits(from, blink, 12, 2.5f);
            NeonVfx.Sparks(to, Vector3.zero, blink, 14, 9f);
            NeonPostProcessing.Pulse(0.35f);
        }

        public static void Cone(CombatActor owner, Vector3 center, Vector2 facing, float radius, float halfAngle)
        {
            if (!ValidRadius(radius) || float.IsNaN(halfAngle) || halfAngle<=0f) return;
            var pool=For(owner);
            if (pool==null) return;
            if (halfAngle>=180f || facing.sqrMagnitude<=1e-8f)
            {
                pool.DrawRing(CombatBurstKind.Cone,center,radius);
                FillRing(CombatBurstKind.Cone, center, radius);
                return;
            }
            Color coneColor = ColorOf(CombatBurstKind.Cone);
            NeonVfx.Floor(FloorEffect.Cone, center, radius, coneColor, 0.40f, facing, halfAngle);
            NeonVfx.Sparks(center, new Vector3(facing.x, 0f, facing.y), coneColor, 16, radius * 3.2f,
                Mathf.Clamp01(halfAngle / 110f));

            Slot slot=pool.Acquire(CombatBurstKind.Cone,ArcSegments+2,true);
            if (slot==null) return;
            float angle=Mathf.Atan2(facing.y,facing.x);
            float half=halfAngle*Mathf.Deg2Rad;
            center.y-=0.35f;
            slot.Line.SetPosition(0,center);
            for(int i=0;i<=ArcSegments;i++)
            {
                float a=angle-half+2f*half*i/ArcSegments;
                slot.Line.SetPosition(i+1,center+new Vector3(Mathf.Cos(a)*radius,0f,Mathf.Sin(a)*radius));
            }
        }

        private static bool ValidRadius(float radius) =>
            radius>0f && !float.IsNaN(radius) && !float.IsInfinity(radius);

        private void DrawRing(CombatBurstKind kind,Vector3 center,float radius)
        {
            Slot slot=Acquire(kind,ArcSegments,true);
            if(slot==null) return;
            center.y-=0.35f;
            if (kind == CombatBurstKind.Explosion)
            {
                slot.ExplosionCenter = center;
                slot.ExplosionRadius = radius;
                WriteExplosion(slot, 0f);
                return;
            }
            for(int i=0;i<ArcSegments;i++)
            {
                float a=2f*Mathf.PI*i/ArcSegments;
                // Shield and cleanse use angular outlines, unlike the circular heal cue.
                if(kind==CombatBurstKind.Shield || kind==CombatBurstKind.Cleanse)
                {
                    int sides=kind==CombatBurstKind.Shield ? 6 : 4;
                    float sector=2f*Mathf.PI/sides;
                    float local=(a+sector*0.5f)%sector-sector*0.5f;
                    float r=radius*Mathf.Cos(sector*0.5f)/Mathf.Cos(local);
                    slot.Line.SetPosition(i,center+RingDirections[i]*r);
                }
                else
                    slot.Line.SetPosition(i,center+RingDirections[i]*radius);
            }
        }

        // A decorative expanding pulse, never an attack radius indicator. Reduced motion
        // keeps a complete stationary circle. No per-frame allocations or physics queries.
        private static void WriteExplosion(Slot slot, float age)
        {
            bool still = PresentationOptions.ReducedMotion;
            slot.StationaryExplosion = still;
            float spread = still ? 1f : Mathf.Lerp(0.62f, 1f, 1f - Mathf.Pow(1f - Mathf.Clamp01(age), 2f));
            for (int i = 0; i < ArcSegments; i++)
            {
                // Subtle radial teeth make the short pulse read as energy rather than a
                // targeting ring. Every outer vertex stays inside the supplied radius.
                float tooth = still || (i % 4 == 0) ? 1f : 0.90f;
                slot.Line.SetPosition(i, slot.ExplosionCenter +
                    RingDirections[i] * (slot.ExplosionRadius * spread * tooth));
            }
        }

        private Slot Acquire(CombatBurstKind kind,int count,bool loop)
        {
            if(_material==null)
            {
                Shader shader=Resources.Load<Shader>("NeonVoidCombatCue");
                if(shader==null)
                {
                    Debug.LogError("Missing combat burst cue shader.",this);
                    enabled=false;
                    return null;
                }
                _material=new Material(shader){name="Combat burst cues (runtime)"};
            }

            // Reuse an inactive slot first; under saturation overwrite a bounded round-robin slot.
            int limit=Mathf.Min(Capacity,PresentationOptions.BurstLimit);
            TrimToOptions(limit);
            int index=_next%limit;
            for(int i=0;i<limit;i++)
            {
                int candidate=(index+i)%limit;
                if(_slots[candidate]==null || !_slots[candidate].Line.enabled)
                {
                    index=candidate;
                    break;
                }
            }
            _next=(index+1)%limit;
            Slot slot=_slots[index];
            if(slot==null)
            {
                var go=new GameObject("Combat burst cue");
                go.transform.SetParent(transform,false);
                var line=go.AddComponent<LineRenderer>();
                line.useWorldSpace=true;
                line.sharedMaterial=_material;
                line.shadowCastingMode=ShadowCastingMode.Off;
                line.receiveShadows=false;
                slot=new Slot{Line=line};
                _slots[index]=slot;
                AllocatedCount++;
            }
            slot.Started=Time.time;
            slot.Defeat=kind==CombatBurstKind.EnemyDefeat || kind==CombatBurstKind.BossDefeat;
            slot.Duration=kind==CombatBurstKind.BossDefeat ? 0.65f :
                kind==CombatBurstKind.EnemyDefeat ? 0.32f :
                kind==CombatBurstKind.Explosion ? ExplosionLifetime : Lifetime;
            slot.ExplosionRadius=0f;
            slot.StationaryExplosion=false;
            slot.Color=ColorOf(kind);
            if (slot.Line.positionCount != count) slot.Line.positionCount=count;
            slot.Line.loop=loop;
            slot.Line.startColor=slot.Line.endColor=slot.Color;
            slot.BaseWidth=kind==CombatBurstKind.BossDefeat ? 0.18f :
                kind==CombatBurstKind.EnemyDefeat ? 0.12f : kind==CombatBurstKind.Chain ? 0.12f :
                kind==CombatBurstKind.Explosion ? 0.16f : 0.085f;
            slot.Line.widthMultiplier=slot.BaseWidth;
            slot.Line.enabled=true;
            LastKind=kind;
            EmittedCount++;
            return slot;
        }

        private static Color ColorOf(CombatBurstKind kind)
        {
            switch(kind)
            {
                case CombatBurstKind.EnemyDefeat: return new Color(0.40f,0.95f,0.88f,1f);
                case CombatBurstKind.BossDefeat: return new Color(1f,0.81f,0.32f,1f);
                case CombatBurstKind.Chain: return new Color(0.68f,0.80f,1f,1f);
                case CombatBurstKind.Explosion: return new Color(1f,0.56f,0.25f,1f);
                case CombatBurstKind.Heal: return new Color(0.48f,1f,0.68f,1f);
                case CombatBurstKind.Shield: return new Color(0.47f,0.77f,1f,1f);
                case CombatBurstKind.Cleanse: return new Color(0.91f,0.94f,1f,1f);
                case CombatBurstKind.Blink: return new Color(0.70f,0.54f,1f,1f);
                default: return new Color(0.44f,0.95f,1f,1f);
            }
        }

        // Apply the current cap before new emissions as well as on frame refresh.
        // Retired slots stay allocated for reuse, but never resume an old cue.
        private void TrimToOptions(int limit)
        {
            bool showDefeats = PresentationOptions.HitRings;
            for (int i = 0; i < _slots.Length; i++)
            {
                Slot slot = _slots[i];
                if (slot == null || !slot.Line.enabled) continue;
                if (i >= limit || (slot.Defeat && !showDefeats))
                    slot.Line.enabled = false;
            }
        }

        private void LateUpdate()
        {
            if(!_owner.IsAlive) { Clear(); return; }
            int limit = Mathf.Min(Capacity, PresentationOptions.BurstLimit);
            TrimToOptions(limit);
            for(int i=0;i<limit;i++)
            {
                Slot slot=_slots[i];
                if(slot==null || !slot.Line.enabled) continue;
                float age=(Time.time-slot.Started)/slot.Duration;
                if(age>=1f) { slot.Line.enabled=false; continue; }
                Color c=slot.Color;
                bool still = PresentationOptions.ReducedMotion;
                if (!still) c.a*=1f-Mathf.Clamp01(age);
                // A stationary explosion has already written its vertices. Rewrite only
                // on a motion-mode transition or while it is actually expanding.
                if (slot.ExplosionRadius > 0f && (!still || !slot.StationaryExplosion))
                    WriteExplosion(slot, age);
                slot.Line.widthMultiplier=still ? slot.BaseWidth :
                    slot.BaseWidth * Mathf.Lerp(1f, 0.55f, Mathf.Clamp01(age));
                slot.Line.startColor=slot.Line.endColor=c;
            }
        }

        private void OnDestroy()
        {
            foreach(Slot slot in _slots)
                if(slot!=null && slot.Line!=null) Destroy(slot.Line.gameObject);
            if(_material!=null) Destroy(_material);
        }
    }
}
