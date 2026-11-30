using NeonVoid.Combat.AI;
using NeonVoid.Missions;
using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>Shared material and silhouettes for the hardware area's generated enemies.</summary>
    public sealed class EnemyHardwareVisual : MonoBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColor = Shader.PropertyToID("_Color");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        private Material _material;
        private MaterialPropertyBlock _properties;
        private AreaTerrainTheme _theme;

        public void Configure(HardwareId hardware)
        {
            _theme = AreaTerrainTheme.For(hardware);
            if (_material != null) return;

            // The shipped Resources material already references the URP Lit shader.
            // A name-only Shader.Find can fail after player shader stripping.
            // Clone once per area: never mutate the asset or allocate a material per enemy.
            Material template = Resources.Load<Material>("NV_Wall");
            if (template != null)
                _material = new Material(template);
            else
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                if (shader == null) return;
                _material = new Material(shader);
            }
            _material.name = "Hardware enemy plating (runtime)";
            _material.EnableKeyword("_EMISSION");
            _properties = new MaterialPropertyBlock();
        }

        public void Build(Transform parent, EnemyArchetypeId role, bool elite)
        {
            Color metal = Color.Lerp(_theme.Wall, _theme.Secondary, 0.65f);
            Color signal = role switch
            {
                EnemyArchetypeId.Ranged => new Color(0.50f, 0.68f, 1f),
                EnemyArchetypeId.Support => new Color(0.50f, 1f, 0.68f),
                EnemyArchetypeId.Charger => new Color(0.97f, 0.68f, 0.27f),
                EnemyArchetypeId.Guardian => new Color(1f, 0.77f, 0.53f),
                _ => new Color(1f, 0.47f, 0.51f),
            };

            switch (role)
            {
                case EnemyArchetypeId.Ranged:
                    Cube("Optics chassis", parent, new Vector3(0f, 0f, -0.08f), new Vector3(0.56f, 0.45f, 0.75f), metal);
                    Cube("Rail emitter", parent, new Vector3(0f, 0.04f, 0.33f), new Vector3(0.21f, 0.18f, 0.85f), signal, true);
                    for (int side = -1; side <= 1; side += 2)
                        Cube("Wing", parent, new Vector3(side * 0.38f, 0f, -0.08f), new Vector3(0.24f, 0.16f, 0.73f), metal, false, side * 24f);
                    break;
                case EnemyArchetypeId.Support:
                    Cube("Relay core", parent, new Vector3(0f, 0.03f, 0f), new Vector3(0.53f, 0.55f, 0.53f), signal, true, 45f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Cube("Relay tower", parent, new Vector3(side * 0.39f, 0.12f, 0f), new Vector3(0.18f, 0.70f, 0.47f), metal);
                        Cube("Relay cap", parent, new Vector3(side * 0.39f, 0.50f, 0f), new Vector3(0.20f, 0.09f, 0.32f), signal, true);
                    }
                    break;
                case EnemyArchetypeId.Charger:
                    Cube("Ram chassis", parent, new Vector3(0f, -0.05f, -0.10f), new Vector3(0.72f, 0.46f, 1.05f), metal);
                    for (int side = -1; side <= 1; side += 2)
                        Cube("Ram prong", parent, new Vector3(side * 0.27f, 0.03f, 0.43f), new Vector3(0.17f, 0.22f, 0.65f), signal, true, side * -13f);
                    break;
                case EnemyArchetypeId.Guardian:
                    Cube("Shield carrier", parent, Vector3.zero, new Vector3(0.94f, 0.80f, 0.78f), metal);
                    Cube("Shield", parent, new Vector3(0f, 0.03f, 0.46f), new Vector3(1.20f, 0.68f, 0.20f), Color.Lerp(metal, signal, 0.30f));
                    Cube("Shield slit", parent, new Vector3(0f, 0.24f, 0.572f), new Vector3(0.78f, 0.08f, 0.04f), signal, true);
                    break;
                default:
                    Cube("Pursuit chassis", parent, Vector3.zero, new Vector3(0.61f, 0.55f, 0.67f), metal, false, 45f);
                    Cube("Pursuit optics", parent, new Vector3(0f, 0.05f, 0.35f), new Vector3(0.46f, 0.12f, 0.17f), signal, true);
                    for (int side = -1; side <= 1; side += 2)
                        Cube("Claw", parent, new Vector3(side * 0.34f, -0.10f, 0.19f), new Vector3(0.16f, 0.20f, 0.57f), metal, false, side * 24f);
                    break;
            }

            if (elite)
                Cube("Elite crest", parent, new Vector3(0f, 0.48f, -0.10f),
                    new Vector3(0.38f, 0.11f, 0.38f), new Color(1f, 0.84f, 0.43f), true, 45f);
        }

        private void Cube(string name, Transform parent, Vector3 position, Vector3 scale, Color color,
            bool glowing = false, float yaw = 0f)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            var collider = part.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            part.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            if (_material == null) return;

            var renderer = part.GetComponent<Renderer>();
            renderer.sharedMaterial = _material;
            _properties.SetColor(BaseColor, color);
            _properties.SetColor(LegacyColor, color);
            _properties.SetColor(EmissionColor, glowing ? color * 0.8f : Color.black);
            renderer.SetPropertyBlock(_properties);
        }

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
        }
    }
}
