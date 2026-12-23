using NeonVoid.Missions;
using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// Five bosses with five bodies, from docs/01 section 2's own concepts. They stand on y = 0
    /// and face +Z; the slow outer pieces turn, so the fight has a moving silhouette even while
    /// the boss itself holds its ground.
    /// </summary>
    public static class BossModels
    {
        public static ModelSpec For(HardwareId hardware) =>
            ModelSpec.Cached($"boss/{hardware}", () => Build(hardware));

        private static ModelSpec Build(HardwareId hardware)
        {
            AreaTerrainTheme theme = AreaTerrainTheme.For(hardware);
            Color neon = theme.Neon;
            Color dark = Color.Lerp(new Color(0.08f, 0.08f, 0.11f), theme.Wall, 0.5f);
            Color plate = Color.Lerp(theme.Secondary, new Color(0.36f, 0.35f, 0.42f), 0.35f);
            Color eye = Color.Lerp(neon, Color.white, 0.45f);
            var spec = new ModelSpec { Signal = neon, GroundGlowRadius = 2.3f, HoverUnits = 0.06f, LeanDegrees = 4f };
            switch (hardware)
            {
                case HardwareId.Cpu: CoreWatcher(spec, dark, plate, neon, eye); break;
                case HardwareId.Gpu: RenderObserver(spec, dark, plate, neon, eye); break;
                case HardwareId.Ram: MemoryLeech(spec, dark, plate, neon, eye); break;
                case HardwareId.Ssd: StreamInterceptor(spec, dark, plate, neon, eye); break;
                default: SectorColossus(spec, dark, plate, neon, eye); break;
            }
            return spec;
        }

        // 코어 워처: a processor die that opened an eye, walled in by its own heat sink.
        private static void CoreWatcher(ModelSpec spec, Color dark, Color plate, Color neon, Color eye)
        {
            var die = new NeonMeshBuilder()
                .Block(new Vector3(0f, 0.22f, 0f), new Vector3(1.9f, 0.34f, 1.9f), dark, 0f, 0.92f)
                .Block(new Vector3(0f, 0.62f, 0f), new Vector3(1.36f, 0.50f, 1.36f), plate, 0f, 0.82f);
            for (int side = 0; side < 4; ++side)
                for (int pin = -3; pin <= 3; ++pin)
                    die.At(Quaternion.Euler(0f, side * 90f, 0f) * new Vector3(pin * 0.24f, 0.12f, 1.02f), new Vector3(0f, side * 90f, 0f))
                        .Block(Vector3.zero, new Vector3(0.10f, 0.12f, 0.22f), pin % 2 == 0 ? neon : plate, pin % 2 == 0 ? 0.7f : 0f);
            spec.Add(die, "Watcher die");
            spec.Add(new NeonMeshBuilder()
                .Prism(12, 0.40f, 0.52f, 0f, 0.20f, dark)
                .Prism(12, 0.52f, 0.30f, 0.20f, 0.46f, plate)
                .Prism(12, 0.29f, 0.16f, 0.46f, 0.56f, neon, 1f)
                .Prism(8, 0.12f, 0.05f, 0.56f, 0.62f, eye, 1f)
                .Block(new Vector3(0f, 0.26f, 0.48f), new Vector3(0.44f, 0.16f, 0.12f), eye, 1f), "Watcher eye",
                new Vector3(0f, 0.86f, 0f), ModelMotion.Bob, Vector3.up, 0.05f, 0.5f);
            var fins = new NeonMeshBuilder();
            for (int i = 0; i < 12; ++i)
            {
                float turn = i * 30f;
                fins.At(Quaternion.Euler(0f, turn, 0f) * new Vector3(0f, 0f, 1.22f), new Vector3(0f, turn, 0f))
                    .Block(Vector3.zero, new Vector3(0.09f, i % 3 == 0 ? 0.80f : 0.52f, 0.36f), i % 3 == 0 ? neon : plate, i % 3 == 0 ? 0.6f : 0f, 0.7f);
            }
            spec.Add(fins, "Watcher heat sink", new Vector3(0f, 0.66f, 0f), ModelMotion.Spin, Vector3.up, 26f);
        }

        // 렌더 옵저버: a hovering lens between two fan pods, with frames of light orbiting it.
        private static void RenderObserver(ModelSpec spec, Color dark, Color plate, Color neon, Color eye)
        {
            spec.HoverUnits = 0.12f;
            spec.Add(new NeonMeshBuilder()
                .Block(new Vector3(0f, 0.75f, -0.10f), new Vector3(1.0f, 0.46f, 1.5f), dark, 0f, 0.72f)
                .Block(new Vector3(0f, 1.02f, -0.18f), new Vector3(0.52f, 0.16f, 1.1f), plate, 0f, 0.7f)
                .Block(new Vector3(0f, 1.12f, -0.18f), new Vector3(0.14f, 0.06f, 0.94f), neon, 1f)
                .At(new Vector3(0f, 0.76f, 0.66f), new Vector3(90f, 0f, 0f))
                .Prism(10, 0.36f, 0.42f, 0f, 0.18f, plate)
                .Prism(10, 0.31f, 0.16f, 0.18f, 0.28f, neon, 1f)
                .Prism(8, 0.12f, 0.04f, 0.28f, 0.33f, eye, 1f), "Observer lens");
            for (int side = -1; side <= 1; side += 2)
            {
                spec.Add(new NeonMeshBuilder()
                    .Band(16, 0.52f, 0.66f, -0.12f, 0.12f, dark)
                    .Band(16, 0.60f, 0.67f, 0.12f, 0.15f, neon, 0.9f)
                    .Block(new Vector3(-side * 0.62f, 0f, 0f), new Vector3(0.34f, 0.12f, 0.28f), plate),
                    "Observer pod", new Vector3(side * 1.05f, 0.82f, -0.12f), ModelMotion.Bob, Vector3.up, 0.05f, 0.7f, side * 0.25f);
                var blades = new NeonMeshBuilder().Prism(8, 0.12f, 0.10f, -0.05f, 0.09f, neon, 1f);
                for (int i = 0; i < 6; ++i)
                    blades.At(Vector3.zero, new Vector3(0f, i * 60f, 0f))
                        .Block(new Vector3(0.05f, 0.02f, 0.30f), new Vector3(0.17f, 0.03f, 0.40f), plate);
                spec.Add(blades, "Observer fan", new Vector3(side * 1.05f, 0.82f, -0.12f), ModelMotion.Spin, Vector3.up, side * 520f);
            }
            for (int i = 0; i < 3; ++i)
                spec.Add(new NeonMeshBuilder()
                    .Block(new Vector3(0f, 0f, 0.13f), new Vector3(0.34f, 0.04f, 0.04f), neon, 1f)
                    .Block(new Vector3(0f, 0f, -0.13f), new Vector3(0.34f, 0.04f, 0.04f), neon, 1f)
                    .Block(new Vector3(0.15f, 0f, 0f), new Vector3(0.04f, 0.04f, 0.26f), neon, 1f)
                    .Block(new Vector3(-0.15f, 0f, 0f), new Vector3(0.04f, 0.04f, 0.26f), neon, 1f),
                    "Observer frame", new Vector3(0f, 1.32f, 1.05f), ModelMotion.Orbit, Vector3.up, 48f, 0f, i / 3f);
        }

        // 메모리 리치: a segmented worm of memory modules around one bright mouth.
        private static void MemoryLeech(ModelSpec spec, Color dark, Color plate, Color neon, Color eye)
        {
            spec.HoverUnits = 0.03f;
            spec.LeanDegrees = 8f;
            var head = new NeonMeshBuilder()
                .Prism(8, 0.58f, 0.70f, 0.10f, 0.50f, dark)
                .Prism(8, 0.70f, 0.38f, 0.50f, 0.96f, plate)
                .Prism(8, 0.26f, 0.12f, 0.96f, 1.08f, neon, 1f)
                .At(new Vector3(0f, 0.50f, 0.58f), new Vector3(90f, 0f, 0f))
                .Band(10, 0.20f, 0.34f, 0f, 0.16f, neon, 1f)
                .Prism(8, 0.18f, 0.08f, -0.05f, 0.06f, eye, 1f);
            for (int i = 0; i < 6; ++i)
                head.At(new Vector3(0f, 0.50f, 0.74f) + Quaternion.Euler(0f, 0f, i * 60f) * Vector3.up * 0.30f, new Vector3(70f, 0f, i * 60f))
                    .Prism(3, 0.07f, 0f, 0f, 0.28f, plate);
            spec.Add(head, "Leech head");
            for (int i = 0; i < 4; ++i)
            {
                float size = 1f - i * 0.17f;
                var segment = new NeonMeshBuilder()
                    .Block(new Vector3(0f, 0.32f * size, 0f), new Vector3(1.0f * size, 0.52f * size, 0.36f), dark, 0f, 0.8f);
                for (int stick = -1; stick <= 1; ++stick)
                    segment.Block(new Vector3(stick * 0.28f * size, 0.72f * size, 0f), new Vector3(0.09f, 0.46f * size, 0.30f), plate)
                        .Block(new Vector3(stick * 0.28f * size, 0.96f * size, 0f), new Vector3(0.10f, 0.05f, 0.30f), neon, 0.9f);
                spec.Add(segment, "Leech segment", new Vector3(0f, 0f, -0.62f - i * 0.44f),
                    ModelMotion.Bob, Vector3.right, 0.10f + i * 0.05f, 0.55f, i * 0.16f);
            }
            var hooks = new NeonMeshBuilder();
            for (int i = 0; i < 4; ++i)
            {
                float turn = 45f + i * 90f;
                hooks.At(Quaternion.Euler(0f, turn, 0f) * new Vector3(0f, 0.22f, 0.86f), new Vector3(18f, turn, 0f))
                    .Block(Vector3.zero, new Vector3(0.16f, 0.12f, 0.56f), plate, 0f, 0.5f)
                    .Block(new Vector3(0f, 0.02f, 0.32f), new Vector3(0.09f, 0.08f, 0.14f), neon, 1f, 0.3f);
            }
            spec.Add(hooks, "Leech hooks", default, ModelMotion.Swing, Vector3.up, 9f, 0.8f);
        }

        // 스트림 인터셉터: a swept interceptor. The longest, thinnest outline of the five.
        private static void StreamInterceptor(ModelSpec spec, Color dark, Color plate, Color neon, Color eye)
        {
            spec.HoverUnits = 0.14f;
            spec.LeanDegrees = 14f;
            var hull = new NeonMeshBuilder()
                .Block(new Vector3(0f, 0.72f, -0.20f), new Vector3(0.62f, 0.34f, 1.7f), dark, 0f, 0.7f)
                .Block(new Vector3(0f, 0.94f, -0.30f), new Vector3(0.30f, 0.14f, 1.2f), plate, 0f, 0.6f)
                .Block(new Vector3(0f, 1.03f, -0.10f), new Vector3(0.10f, 0.05f, 0.8f), eye, 1f)
                .At(new Vector3(0f, 0.72f, 0.62f), new Vector3(90f, 0f, 0f))
                .Prism(4, 0.34f, 0.02f, 0f, 0.95f, plate, 0f, 45f);
            for (int side = -1; side <= 1; side += 2)
            {
                hull.At(new Vector3(side * 0.78f, 0.70f, -0.34f), new Vector3(0f, side * 38f, side * -6f))
                    .Block(Vector3.zero, new Vector3(0.34f, 0.10f, 1.45f), plate, 0f, 0.55f)
                    .Block(new Vector3(side * 0.13f, 0.06f, 0f), new Vector3(0.05f, 0.04f, 1.25f), neon, 1f);
                hull.At(new Vector3(side * 0.30f, 0.72f, -1.10f), new Vector3(-90f, 0f, 0f))
                    .Prism(8, 0.20f, 0.24f, 0f, 0.26f, dark)
                    .Prism(8, 0.16f, 0.10f, 0.26f, 0.30f, neon, 1f);
            }
            spec.Add(hull, "Interceptor hull");
            for (int side = -1; side <= 1; side += 2)
                spec.Add(new NeonMeshBuilder()
                    .Block(Vector3.zero, new Vector3(0.12f, 0.12f, 0.80f), neon, 0.9f, 0.4f), "Interceptor stream",
                    new Vector3(side * 1.35f, 0.58f, 0.10f), ModelMotion.Bob, Vector3.forward, 0.30f, 1.3f, side * 0.25f);
        }

        // 섹터 콜로서스: a slow drive deck. Three platters at different speeds over a square bastion.
        private static void SectorColossus(ModelSpec spec, Color dark, Color plate, Color neon, Color eye)
        {
            spec.HoverUnits = 0f;
            spec.LeanDegrees = 2f;
            var deck = new NeonMeshBuilder()
                .Block(new Vector3(0f, 0.28f, 0f), new Vector3(2.1f, 0.52f, 2.1f), dark, 0f, 0.88f);
            for (int i = 0; i < 4; ++i)
            {
                float turn = 45f + i * 90f;
                deck.At(Quaternion.Euler(0f, turn, 0f) * new Vector3(0f, 0.46f, 1.30f), new Vector3(0f, turn, 0f))
                    .Block(Vector3.zero, new Vector3(0.46f, 0.86f, 0.40f), plate, 0f, 0.75f)
                    .Block(new Vector3(0f, 0.45f, 0f), new Vector3(0.22f, 0.06f, 0.20f), neon, 1f);
            }
            deck.At(new Vector3(0f, 0.44f, 1.02f)).Block(Vector3.zero, new Vector3(0.80f, 0.16f, 0.10f), eye, 1f);
            spec.Add(deck, "Colossus deck");
            for (int i = 0; i < 3; ++i)
            {
                float radius = 1.02f - i * 0.22f;
                spec.Add(new NeonMeshBuilder()
                    .Prism(20, radius, radius, -0.05f, 0.05f, plate)
                    .Band(20, radius * 0.66f, radius * 0.74f, 0.051f, 0.065f, neon, 0.9f, 0f, 210f)
                    .Band(20, radius - 0.03f, radius + 0.02f, -0.03f, 0.03f, neon, 0.6f, 40f, 120f), "Colossus platter",
                    new Vector3(0f, 0.68f + i * 0.24f, 0f), ModelMotion.Spin, Vector3.up, (i % 2 == 0 ? 1f : -1f) * (50f + i * 45f));
            }
            spec.Add(new NeonMeshBuilder()
                .Prism(8, 0.22f, 0.16f, 0f, 0.30f, eye, 1f)
                .Block(new Vector3(0f, 0.12f, 0.52f), new Vector3(0.14f, 0.08f, 1.0f), dark, 0f, 0.6f)
                .Block(new Vector3(0f, 0.12f, 1.02f), new Vector3(0.18f, 0.10f, 0.16f), neon, 1f), "Colossus arm",
                new Vector3(0f, 1.24f, 0f), ModelMotion.Swing, Vector3.up, 34f, 0.18f);
        }
    }
}
