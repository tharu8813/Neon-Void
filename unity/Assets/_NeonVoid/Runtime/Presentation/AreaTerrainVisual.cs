using NeonVoid.Missions;
using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>Owns exactly two shared materials per built area; no new geometry or physics.</summary>
    [DisallowMultipleComponent]
    public sealed class AreaTerrainVisual : MonoBehaviour
    {
        public Material FloorMaterial { get; private set; }
        public Material WallMaterial { get; private set; }

        public void Configure(HardwareId hardware, Vector3 origin, float cellSize)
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
            Apply(FloorMaterial, theme, origin, cellSize, false);
            Apply(WallMaterial, theme, origin, cellSize, true);
        }

        private static void Apply(Material material, in AreaTerrainTheme theme, Vector3 origin,
            float cellSize, bool wall)
        {
            material.SetColor("_BaseColor", wall ? theme.Wall : theme.Floor);
            material.SetColor("_AccentColor", theme.Accent);
            material.SetColor("_SecondaryColor", theme.Secondary);
            material.SetVector("_AreaOriginCell", new Vector4(origin.x, origin.y, origin.z,
                Mathf.Max(0.01f, cellSize)));
            material.SetFloat("_Motif", (float)theme.Motif);
            material.SetFloat("_Wall", wall ? 1f : 0f);
        }

        private void OnDestroy()
        {
            if (FloorMaterial != null) Destroy(FloorMaterial);
            if (WallMaterial != null) Destroy(WallMaterial);
        }
    }
}
