using NeonVoid.Missions;
using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>Owns exactly two shared materials per built area; no new geometry or physics.</summary>
    [DisallowMultipleComponent]
    public sealed class AreaTerrainVisual : MonoBehaviour
    {
        /// <summary>[초안] how tall a wall is drawn. Its collider keeps the full height; the lower
        /// picture is what lets a tilted camera see an actor standing behind it (docs/01 section 1).</summary>
        public const float DrawnWallHeightUnits = 1.5f;

        private static readonly int MotionId = Shader.PropertyToID("_Motion");
        private bool _animated = true;

        public Material FloorMaterial { get; private set; }
        public Material WallMaterial { get; private set; }

        public void Configure(HardwareId hardware, Vector3 origin, float cellSize, float wallHeight = 3f)
        {
            AreaTerrainTheme theme = AreaTerrainTheme.For(hardware);
            Shader shader = Resources.Load<Shader>("NeonVoidTerrainTheme");
            if (shader == null)
            {
                Debug.LogError("Missing area terrain theme shader.", this);
                return;
            }

            // Configure once per built area. Updating the two existing materials is also safe.
            if (FloorMaterial == null)
                FloorMaterial = new Material(shader) { name = hardware + " floor (runtime)" };
            if (WallMaterial == null)
                WallMaterial = new Material(shader) { name = hardware + " wall (runtime)" };
            NeonBackdrop.SetTint(Color.Lerp(NeonBackdrop.DeckTint, theme.Neon, 0.75f));
            NeonVfx.SetMoteTint(theme.Neon);
            NeonVfx.SetFloor(origin.y);
            Apply(FloorMaterial, theme, origin, cellSize, wallHeight, false);
            Apply(WallMaterial, theme, origin, cellSize, wallHeight, true);
        }

        private const float HubMotif = 5f;
        private const float MotherboardMotif = 6f;

        /// <summary>Dresses the hub or motherboard deck. The collider and size stay the deck's own.</summary>
        public static void DressDeck(GameObject floor, bool motherboard)
        {
            Shader shader = Resources.Load<Shader>("NeonVoidTerrainTheme");
            var renderer = floor != null ? floor.GetComponent<Renderer>() : null;
            if (shader == null || renderer == null) return;
            var material = new Material(shader) { name = motherboard ? "Motherboard deck (runtime)" : "Hub deck (runtime)" };
            material.SetColor("_BaseColor", motherboard ? new Color(0.05f, 0.10f, 0.11f) : new Color(0.08f, 0.11f, 0.19f));
            material.SetColor("_AccentColor", motherboard ? new Color(0.13f, 0.40f, 0.36f) : new Color(0.18f, 0.34f, 0.56f));
            material.SetColor("_SecondaryColor", motherboard ? new Color(0.36f, 0.42f, 0.30f) : new Color(0.22f, 0.40f, 0.62f));
            material.SetColor("_NeonColor", motherboard ? new Color(0.30f, 1f, 0.80f) : new Color(0.36f, 0.80f, 1f));
            Vector3 at = floor.transform.position;
            material.SetVector("_AreaOriginCell", new Vector4(at.x, at.y, at.z, 2f));
            material.SetFloat("_Motif", motherboard ? MotherboardMotif : HubMotif);
            material.SetFloat("_Wall", 0f);
            renderer.sharedMaterial = material;
            floor.AddComponent<OwnedMaterial>().Own(material);
        }

        private static void Apply(Material material, in AreaTerrainTheme theme, Vector3 origin,
            float cellSize, float wallHeight, bool wall)
        {
            material.SetColor("_BaseColor", wall ? theme.Wall : theme.Floor);
            material.SetColor("_AccentColor", theme.Accent);
            material.SetColor("_SecondaryColor", theme.Secondary);
            material.SetVector("_AreaOriginCell", new Vector4(origin.x, origin.y, origin.z,
                Mathf.Max(0.01f, cellSize)));
            material.SetFloat("_Motif", (float)theme.Motif);
            material.SetFloat("_Wall", wall ? 1f : 0f);
            material.SetFloat("_WallHeight", Mathf.Max(0.01f, wallHeight));
            material.SetFloat("_VisualWallHeight", Mathf.Min(wallHeight, DrawnWallHeightUnits));
            material.SetColor("_NeonColor", theme.Neon);
        }

        private void LateUpdate()
        {
            bool animate = !PresentationOptions.ReducedMotion;
            if (animate == _animated || FloorMaterial == null) return;
            _animated = animate;
            FloorMaterial.SetFloat(MotionId, animate ? 1f : 0f);
            WallMaterial.SetFloat(MotionId, animate ? 1f : 0f);
        }

        private void OnDestroy()
        {
            NeonBackdrop.SetTint(NeonBackdrop.DeckTint);
            NeonVfx.SetMoteTint(NeonBackdrop.DeckTint);
            if (FloorMaterial != null) Destroy(FloorMaterial);
            if (WallMaterial != null) Destroy(WallMaterial);
        }
    }
}
