using UnityEngine;

namespace NeonVoid.Presentation
{
    public enum CombatSurfaceKind
    {
        PlayerShot = 0, HostileShot = 1, HomingShot = 2, Laser = 3, Boomerang = 4, Field = 5,
    }

    /// <summary>Shared asset material and per-renderer parameters; no simulation receiver or collider.</summary>
    public sealed class CombatSurfaceVisual
    {
        private static readonly int DataId = Shader.PropertyToID("_CueData");
        private static readonly int ColorId = Shader.PropertyToID("_CueColor");
        private readonly Renderer _renderer;
        private readonly MaterialPropertyBlock _properties = new MaterialPropertyBlock();
        private CombatSurfaceKind _kind;
        private float _radius;
        private readonly Material _material;
        private float _phase = -1f;

        private CombatSurfaceVisual(Renderer renderer, Material material, CombatSurfaceKind kind, float radius)
        {
            _renderer = renderer;
            _material=material;
            Reset(kind,radius);
        }

        public void Reset(CombatSurfaceKind kind,float radius)
        {
            _kind=kind;
            _radius=radius;
            _phase=-1f;
            _renderer.sharedMaterial=_material;
            _properties.Clear();
            _properties.SetColor(ColorId,ColorFor(kind));
            SetPhase(0f);
            if (kind == CombatSurfaceKind.PlayerShot || kind == CombatSurfaceKind.HostileShot ||
                kind == CombatSurfaceKind.HomingShot || kind == CombatSurfaceKind.Boomerang)
                NeonVfx.TrackShot(_renderer.transform, Mathf.Min(radius, 0.45f), ColorFor(kind));
        }

        public static CombatSurfaceVisual Bind(GameObject host, CombatSurfaceKind kind, float radius)
        {
            Renderer renderer = host.GetComponent<Renderer>();
            // Headless combat fixtures intentionally have no visual.
            if (renderer == null) return null;
            Material material = Resources.Load<Material>("NeonVoidCombatSurface");
            if (material == null)
            {
                Debug.LogError("Missing shared combat surface material; preserving original renderer.",host);
                return null;
            }
            return new CombatSurfaceVisual(renderer,material,kind,radius);
        }

        public void SetPhase(float phase)
        {
            phase = Mathf.Clamp01(phase);
            if (_renderer == null || _phase == phase) return;
            _phase = phase;
            _properties.SetVector(DataId,new Vector4((float)_kind,_phase,_radius,0f));
            _renderer.SetPropertyBlock(_properties);
        }

        public static void RemovePrimitiveCollider(GameObject host)
        {
            var collider=host.GetComponent<Collider>();
            if (collider == null) return;
            // Destroy is deferred. Disable immediately so a same-frame sweep cannot hit art.
            collider.enabled=false;
            Object.Destroy(collider);
        }

        private static Color ColorFor(CombatSurfaceKind kind)
        {
            switch (kind)
            {
                case CombatSurfaceKind.HostileShot: return new Color(1f,0.26f,0.55f,1f);
                case CombatSurfaceKind.HomingShot: return new Color(0.45f,0.74f,1f,1f);
                case CombatSurfaceKind.Laser: return new Color(0.43f,0.96f,1f,1f);
                case CombatSurfaceKind.Boomerang: return new Color(0.72f,0.52f,1f,1f);
                case CombatSurfaceKind.Field: return new Color(0.30f,0.67f,0.96f,1f);
                default: return new Color(0.34f,0.92f,0.92f,1f);
            }
        }
    }
}
