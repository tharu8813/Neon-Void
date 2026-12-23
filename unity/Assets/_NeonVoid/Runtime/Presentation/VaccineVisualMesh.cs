using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// Original procedural silhouette of the vaccine program: a hovering guardian drone, not a
    /// person ([확정] docs/00: 주인공은 인체가 아니라 백신 프로그램). No imported assets or colliders.
    /// Vertex alpha is glow, for the shared model shader.
    /// </summary>
    public static class VaccineVisualMesh
    {
        private static readonly Color Shell = new Color(0.86f, 0.93f, 0.98f);
        private static readonly Color Under = new Color(0.13f, 0.20f, 0.30f);
        private static readonly Color Plate = new Color(0.36f, 0.50f, 0.64f);
        private static readonly Color Cyan = new Color(0.30f, 0.92f, 1f);
        private static readonly Color Core = new Color(0.72f, 1f, 1f);

        public static Mesh Body()
        {
            var g = new NeonMeshBuilder()
                // Hull: dark keel, pale armour, a lit seam between them.
                .Prism(8, 0.14f, 0.34f, -0.46f, -0.16f, Under, 0f, 22.5f)
                .Prism(8, 0.36f, 0.36f, -0.16f, -0.10f, Cyan, 0.95f, 22.5f)
                .Prism(8, 0.40f, 0.36f, -0.10f, 0.10f, Shell, 0f, 22.5f)
                .Prism(8, 0.36f, 0.20f, 0.10f, 0.30f, Shell * 0.92f, 0f, 22.5f)
                // Reactor: the round light that says 'this is me' from straight above.
                .Prism(10, 0.17f, 0.14f, 0.30f, 0.36f, Plate)
                .Prism(10, 0.12f, 0.05f, 0.36f, 0.43f, Core, 1f)
                // Visor, so the facing reads even when it is not firing.
                .Block(new Vector3(0f, 0.04f, 0.34f), new Vector3(0.34f, 0.11f, 0.12f), Under)
                .Block(new Vector3(0f, 0.05f, 0.405f), new Vector3(0.28f, 0.055f, 0.03f), Core, 1f);
            for (int side = -1; side <= 1; side += 2)
            {
                // Shoulder shields swept back, each with a lit edge.
                g.At(new Vector3(side * 0.37f, 0.04f, -0.05f), new Vector3(0f, side * 14f, side * -10f))
                    .Block(Vector3.zero, new Vector3(0.11f, 0.30f, 0.44f), Plate, 0f, 0.72f)
                    .Block(new Vector3(side * 0.045f, 0.02f, 0f), new Vector3(0.025f, 0.18f, 0.34f), Cyan, 0.9f);
                g.At(new Vector3(side * 0.17f, -0.10f, -0.36f), new Vector3(-24f, 0f, 0f))
                    .Block(Vector3.zero, new Vector3(0.15f, 0.15f, 0.18f), Under, 0f, 0.8f)
                    .Block(new Vector3(0f, 0f, -0.095f), new Vector3(0.09f, 0.09f, 0.02f), Cyan, 1f);
            }
            return g.ToMesh("Vaccine armored shell");
        }

        public static Mesh Weapon()
        {
            var g = new NeonMeshBuilder()
                .Block(new Vector3(0f, -0.02f, 0.44f), new Vector3(0.24f, 0.18f, 0.28f), Under, 0f, 0.85f)
                .Block(new Vector3(0f, 0.08f, 0.46f), new Vector3(0.08f, 0.04f, 0.22f), Core, 1f)
                .Prism(6, 0.05f, 0.05f, -0.14f, -0.11f, Cyan, 0.8f);
            for (int side = -1; side <= 1; side += 2)
                g.Block(new Vector3(side * 0.085f, 0f, 0.74f), new Vector3(0.075f, 0.11f, 0.40f), Shell, 0f, 0.8f)
                    .Block(new Vector3(side * 0.035f, 0.01f, 0.76f), new Vector3(0.022f, 0.05f, 0.40f), Cyan, 1f);
            return g.ToMesh("Vaccine dual rail weapon");
        }

        /// <summary>Three arcs that orbit the drone: its firewall. Drawn apart from the body.</summary>
        public static Mesh Halo()
        {
            var g = new NeonMeshBuilder();
            for (int i = 0; i < 3; ++i)
                g.Band(7, 0.60f, 0.64f, -0.02f, 0.02f, Cyan, 0.9f, i * 120f, 74f)
                    .Band(3, 0.58f, 0.67f, -0.035f, 0.035f, Shell, 0f, i * 120f + 31f, 14f);
            return g.ToMesh("Vaccine firewall halo");
        }
    }
}
