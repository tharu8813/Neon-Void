using NeonVoid.Combat.AI;
using NeonVoid.Missions;
using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// The virus roster as original low-poly silhouettes. Two things are read at a glance from a
    /// top-down view and each has its own channel: the <b>outline</b> and glow colour say the role
    /// (who will do what to me), and the pack it carries says which hardware it came out of.
    /// Models stand on y = 0 and face +Z.
    /// </summary>
    public static class EnemyModels
    {
        public static readonly Color EliteGold = new Color(1f, 0.80f, 0.28f);

        public static Color SignalOf(EnemyArchetypeId role) => role switch
        {
            EnemyArchetypeId.Ranged => new Color(0.74f, 0.40f, 1f),
            EnemyArchetypeId.Support => new Color(0.36f, 1f, 0.55f),
            EnemyArchetypeId.Charger => new Color(1f, 0.52f, 0.14f),
            EnemyArchetypeId.Guardian => new Color(1f, 0.74f, 0.40f),
            _ => new Color(1f, 0.24f, 0.36f),
        };

        public static ModelSpec For(HardwareId hardware, EnemyArchetypeId role, bool elite) =>
            ModelSpec.Cached($"enemy/{hardware}/{role}/{elite}", () => Build(hardware, role, elite));

        private static ModelSpec Build(HardwareId hardware, EnemyArchetypeId role, bool elite)
        {
            AreaTerrainTheme theme = AreaTerrainTheme.For(hardware);
            Color signal = SignalOf(role);
            Color dark = Color.Lerp(new Color(0.09f, 0.08f, 0.12f), theme.Wall, 0.40f);
            Color plate = Color.Lerp(theme.Secondary, new Color(0.30f, 0.29f, 0.36f), 0.35f);
            var spec = new ModelSpec { Signal = signal };

            switch (role)
            {
                case EnemyArchetypeId.Ranged: Lancer(spec, dark, plate, signal); break;
                case EnemyArchetypeId.Support: Relay(spec, dark, plate, signal); break;
                case EnemyArchetypeId.Charger: Ram(spec, dark, plate, signal); break;
                case EnemyArchetypeId.Guardian: Bulwark(spec, dark, plate, signal); break;
                default: Crawler(spec, dark, plate, signal); break;
            }

            Pack(spec, hardware, role, plate, theme.Neon);
            if (elite) Crown(spec);
            return spec;
        }

        // 추적형: a low spider-like bug with mandibles. Legs only work while it is travelling.
        private static void Crawler(ModelSpec spec, Color dark, Color plate, Color signal)
        {
            spec.GroundGlowRadius = 0.85f;
            var body = new NeonMeshBuilder()
                .Prism(6, 0.30f, 0.46f, 0.22f, 0.44f, dark)
                .Prism(6, 0.46f, 0.24f, 0.44f, 0.74f, plate)
                .Block(new Vector3(0f, 0.50f, 0.36f), new Vector3(0.52f, 0.12f, 0.16f), signal, 1f)
                .Prism(6, 0.13f, 0.08f, 0.73f, 0.82f, signal, 1f);
            for (int side = -1; side <= 1; side += 2)
                body.At(new Vector3(side * 0.24f, 0.36f, 0.52f), new Vector3(0f, side * -20f, 0f))
                    .Block(Vector3.zero, new Vector3(0.12f, 0.14f, 0.48f), plate, 0f, 0.55f)
                    .Block(new Vector3(side * -0.02f, 0f, 0.26f), new Vector3(0.07f, 0.09f, 0.14f), signal, 0.9f, 0.4f);
            spec.Add(body, "Crawler shell");
            for (int group = 0; group < 2; ++group)
            {
                var legs = new NeonMeshBuilder();
                for (int i = 0; i < 3; ++i)
                {
                    int side = (i + group) % 2 == 0 ? 1 : -1;
                    float turn = side * (55f + i * 35f);
                    Quaternion q = Quaternion.Euler(0f, turn, 0f);
                    legs.At(q * new Vector3(0f, 0.34f, 0.52f), new Vector3(28f, turn, 0f))
                        .Block(Vector3.zero, new Vector3(0.10f, 0.08f, 0.44f), dark);
                    legs.At(q * new Vector3(0f, 0.13f, 0.74f), new Vector3(66f, turn, 0f))
                        .Block(Vector3.zero, new Vector3(0.07f, 0.06f, 0.32f), plate, 0f, 0.5f);
                }
                spec.Add(legs, "Crawler legs", default, ModelMotion.Swing, Vector3.up, 15f, 1.1f, group * 0.5f, true);
            }
        }

        // 원거리형: a floating rail turret with two stabiliser fins that turn around it.
        private static void Lancer(ModelSpec spec, Color dark, Color plate, Color signal)
        {
            spec.GroundGlowRadius = 0.70f;
            spec.HoverUnits = 0.09f;
            spec.LeanDegrees = 13f;
            spec.Add(new NeonMeshBuilder()
                .Prism(4, 0.10f, 0.34f, 0.24f, 0.46f, dark, 0f, 45f)
                .Prism(4, 0.42f, 0.24f, 0.46f, 0.78f, plate, 0f, 45f)
                .Block(new Vector3(0f, 0.55f, 0.52f), new Vector3(0.24f, 0.20f, 0.74f), dark, 0f, 0.7f)
                .Block(new Vector3(-0.07f, 0.60f, 0.72f), new Vector3(0.05f, 0.08f, 0.78f), signal, 1f)
                .Block(new Vector3(0.07f, 0.60f, 0.72f), new Vector3(0.05f, 0.08f, 0.78f), signal, 1f)
                .At(new Vector3(0f, 0.80f, -0.02f)).Crystal(5, 0.12f, 0.13f, signal, 1f)
                .At(new Vector3(0f, 0.20f, 0f)).Prism(4, 0f, 0.12f, -0.10f, 0.08f, signal, 0.8f), "Lancer rail");
            var fins = new NeonMeshBuilder();
            for (int side = -1; side <= 1; side += 2)
                fins.At(new Vector3(side * 0.58f, 0.52f, 0f), new Vector3(0f, 0f, side * -16f))
                    .Block(Vector3.zero, new Vector3(0.10f, 0.34f, 0.46f), plate, 0f, 0.6f)
                    .Block(new Vector3(side * 0.06f, 0f, 0f), new Vector3(0.03f, 0.22f, 0.34f), signal, 0.8f);
            spec.Add(fins, "Lancer fins", default, ModelMotion.Swing, Vector3.up, 14f, 0.35f);
        }

        // 지원형: a beacon. The turning ring is the thing to shoot first, so it is the brightest.
        private static void Relay(ModelSpec spec, Color dark, Color plate, Color signal)
        {
            spec.GroundGlowRadius = 1.05f;
            spec.HoverUnits = 0.07f;
            var tower = new NeonMeshBuilder()
                .Prism(8, 0.44f, 0.30f, 0.05f, 0.24f, dark)
                .Prism(8, 0.20f, 0.14f, 0.24f, 0.46f, plate);
            for (int i = 0; i < 3; ++i)
            {
                float turn = i * 120f + 60f;
                tower.At(Quaternion.Euler(0f, turn, 0f) * new Vector3(0f, 0.36f, 0.42f), new Vector3(-14f, turn, 0f))
                    .Block(Vector3.zero, new Vector3(0.10f, 0.58f, 0.10f), plate, 0f, 0.5f)
                    .Block(new Vector3(0f, 0.32f, 0f), new Vector3(0.09f, 0.08f, 0.09f), signal, 1f);
            }
            spec.Add(tower, "Relay mast");
            spec.Add(new NeonMeshBuilder().Crystal(4, 0.21f, 0.30f, signal, 0.95f), "Relay core",
                new Vector3(0f, 0.80f, 0f), ModelMotion.Spin, Vector3.up, 90f);
            var ring = new NeonMeshBuilder();
            for (int i = 0; i < 3; ++i)
                ring.Band(5, 0.52f, 0.62f, -0.025f, 0.025f, signal, 1f, i * 120f, 78f);
            spec.Add(ring, "Relay ring", new Vector3(0f, 0.74f, 0f), ModelMotion.Spin, new Vector3(0.12f, 1f, 0f), -130f);
        }

        // 돌진형: a wedge with a ram and hot exhausts. Its outline is an arrow at rest too.
        private static void Ram(ModelSpec spec, Color dark, Color plate, Color signal)
        {
            spec.GroundGlowRadius = 0.90f;
            spec.LeanDegrees = 5f;
            var hull = new NeonMeshBuilder()
                .Block(new Vector3(0f, 0.36f, -0.16f), new Vector3(0.72f, 0.40f, 0.78f), dark, 0f, 0.82f)
                .Block(new Vector3(0f, 0.62f, -0.20f), new Vector3(0.44f, 0.16f, 0.56f), plate, 0f, 0.6f)
                .At(new Vector3(0f, 0.36f, 0.22f), new Vector3(90f, 0f, 0f))
                .Prism(4, 0.42f, 0.05f, 0f, 0.62f, plate, 0f, 45f)
                .AtOrigin();
            for (int side = -1; side <= 1; side += 2)
            {
                hull.At(new Vector3(side * 0.36f, 0.46f, 0.36f), new Vector3(0f, side * -15f, 0f))
                    .Block(Vector3.zero, new Vector3(0.13f, 0.16f, 0.74f), signal, 1f, 0.45f);
                hull.At(new Vector3(side * 0.24f, 0.38f, -0.60f))
                    .Block(Vector3.zero, new Vector3(0.20f, 0.20f, 0.14f), dark)
                    .Block(new Vector3(0f, 0f, -0.07f), new Vector3(0.13f, 0.13f, 0.05f), signal, 1f);
            }
            spec.Add(hull, "Ram hull");
            var treads = new NeonMeshBuilder();
            for (int side = -1; side <= 1; side += 2)
                treads.At(new Vector3(side * 0.42f, 0.16f, -0.12f))
                    .Block(Vector3.zero, new Vector3(0.18f, 0.28f, 0.86f), dark, 0f, 0.9f);
            spec.Add(treads, "Ram treads", default, ModelMotion.Bob, Vector3.up, 0.02f, 9f);
        }

        // 방패형: a wall that walks. The curved front plate is the silhouette.
        private static void Bulwark(ModelSpec spec, Color dark, Color plate, Color signal)
        {
            spec.GroundGlowRadius = 1.05f;
            spec.HoverUnits = 0f;
            spec.LeanDegrees = 3f;
            var body = new NeonMeshBuilder()
                .Block(new Vector3(0f, 0.18f, -0.10f), new Vector3(0.92f, 0.30f, 0.66f), dark, 0f, 0.9f)
                .Block(new Vector3(0f, 0.56f, -0.10f), new Vector3(0.70f, 0.48f, 0.54f), plate, 0f, 0.74f)
                .Prism(6, 0.17f, 0.12f, 0.78f, 0.94f, signal, 1f);
            for (int side = -1; side <= 1; side += 2)
                body.At(new Vector3(side * 0.52f, 0.62f, -0.10f))
                    .Block(Vector3.zero, new Vector3(0.30f, 0.34f, 0.46f), dark, 0f, 0.7f)
                    .Block(new Vector3(0f, 0.18f, 0f), new Vector3(0.10f, 0.04f, 0.30f), signal, 0.9f);
            spec.Add(body, "Bulwark carrier");
            spec.Add(new NeonMeshBuilder()
                .Band(8, 0.58f, 0.72f, -0.40f, 0.36f, plate, 0f, -62f, 124f)
                .Band(8, 0.725f, 0.745f, -0.06f, 0.04f, signal, 1f, -54f, 108f)
                .Band(8, 0.56f, 0.76f, 0.36f, 0.42f, signal, 0.55f, -62f, 124f), "Bulwark shield",
                new Vector3(0f, 0.46f, 0f), ModelMotion.Bob, Vector3.up, 0.025f, 0.6f);
        }

        /// <summary>What the body carries: the hardware it was infected from.</summary>
        private static void Pack(ModelSpec spec, HardwareId hardware, EnemyArchetypeId role, Color plate, Color neon)
        {
            float height = role == EnemyArchetypeId.Support ? 0.30f : role == EnemyArchetypeId.Guardian ? 0.80f : 0.70f;
            float back = role == EnemyArchetypeId.Support ? -0.52f : role == EnemyArchetypeId.Charger ? -0.24f : -0.30f;
            var at = new Vector3(0f, height, back);
            var pack = new NeonMeshBuilder();
            switch (hardware)
            {
                case HardwareId.Cpu: // heat-sink fins
                    for (int i = -1; i <= 1; ++i)
                        pack.Block(new Vector3(i * 0.13f, 0.09f, 0f), new Vector3(0.05f, 0.24f, 0.30f), i == 0 ? neon : plate, i == 0 ? 0.85f : 0f);
                    spec.Add(pack, "CPU pack", at);
                    break;
                case HardwareId.Gpu: // cooling fan
                    pack.Band(10, 0.20f, 0.25f, -0.03f, 0.06f, plate);
                    for (int i = 0; i < 4; ++i)
                        pack.At(Vector3.zero, new Vector3(0f, i * 90f, 0f))
                            .Block(new Vector3(0f, 0.02f, 0.11f), new Vector3(0.09f, 0.02f, 0.17f), neon, 0.75f);
                    spec.Add(pack, "GPU pack", at + Vector3.up * 0.05f, ModelMotion.Spin, Vector3.up, 420f);
                    break;
                case HardwareId.Ram: // memory sticks
                    for (int side = -1; side <= 1; side += 2)
                        pack.At(new Vector3(side * 0.12f, 0.10f, 0f), new Vector3(0f, 0f, side * -18f))
                            .Block(Vector3.zero, new Vector3(0.05f, 0.28f, 0.40f), plate)
                            .Block(new Vector3(0f, 0.15f, 0f), new Vector3(0.06f, 0.03f, 0.40f), neon, 0.9f);
                    spec.Add(pack, "RAM pack", at);
                    break;
                case HardwareId.Ssd: // swept data vanes
                    for (int side = -1; side <= 1; side += 2)
                        pack.At(new Vector3(side * 0.16f, 0.05f, -0.10f), new Vector3(-20f, side * 24f, 0f))
                            .Block(Vector3.zero, new Vector3(0.10f, 0.05f, 0.52f), plate, 0f, 0.6f)
                            .Block(new Vector3(0f, 0.035f, 0f), new Vector3(0.04f, 0.02f, 0.46f), neon, 0.95f);
                    spec.Add(pack, "SSD pack", at);
                    break;
                default: // spinning platter
                    pack.Prism(14, 0.27f, 0.27f, -0.02f, 0.02f, plate)
                        .Band(14, 0.17f, 0.20f, 0.021f, 0.030f, neon, 0.85f, 0f, 250f)
                        .Prism(8, 0.06f, 0.05f, 0.02f, 0.07f, neon, 0.8f);
                    spec.Add(pack, "HDD pack", at + Vector3.up * 0.06f, ModelMotion.Spin, Vector3.up, 260f);
                    break;
            }
        }

        private static void Crown(ModelSpec spec)
        {
            spec.GroundGlowRadius *= 1.35f;
            var crown = new NeonMeshBuilder().Band(12, 0.66f, 0.71f, -0.015f, 0.015f, EliteGold, 1f);
            for (int i = 0; i < 6; ++i)
            {
                float turn = i * 60f;
                crown.At(Quaternion.Euler(0f, turn, 0f) * new Vector3(0f, 0f, 0.69f), new Vector3(16f, turn, 0f))
                    .Prism(3, 0.07f, 0f, 0f, 0.24f, EliteGold, 1f);
            }
            spec.Add(crown, "Elite crown", new Vector3(0f, 0.98f, 0f), ModelMotion.Spin, Vector3.up, 70f);
        }
    }
}
