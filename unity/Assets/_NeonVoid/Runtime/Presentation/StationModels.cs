using NeonVoid.Missions;
using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>Everything the player walks up to, shoots open or reads as a sign. Original geometry.</summary>
    public static class StationModels
    {
        private static readonly Color Frame = new Color(0.16f, 0.19f, 0.27f);
        private static readonly Color Metal = new Color(0.34f, 0.38f, 0.48f);

        /// <summary>The hologram over a hub terminal.</summary>
        public static ModelSpec Terminal(HubTerminalKind kind, Color color) =>
            ModelSpec.Cached($"terminal/{kind}", () =>
            {
                var spec = new ModelSpec { Signal = color, HoverUnits = 0.08f, LeanDegrees = 0f };
                var mesh = new NeonMeshBuilder();
                switch (kind)
                {
                    case HubTerminalKind.Mission: // a course laid in: arrowhead through a gate
                        mesh.At(Vector3.zero, new Vector3(0f, 0f, 0f))
                            .Band(4, 0.52f, 0.60f, -0.05f, 0.05f, color, 0.8f, 45f)
                            .At(new Vector3(0f, 0f, -0.10f), new Vector3(90f, 0f, 0f))
                            .Prism(3, 0.26f, 0f, 0f, 0.62f, color, 0.9f);
                        break;
                    case HubTerminalKind.Growth: // rising steps
                        for (int i = 0; i < 4; ++i)
                            mesh.At(Quaternion.Euler(0f, i * 90f, 0f) * new Vector3(0f, -0.25f + i * 0.18f, 0.30f))
                                .Block(Vector3.zero, new Vector3(0.28f, 0.14f + i * 0.10f, 0.28f), color, 0.55f + i * 0.13f, 0.85f);
                        mesh.AtOrigin().Prism(4, 0.10f, 0.10f, -0.36f, 0.46f, color, 0.5f, 45f);
                        break;
                    case HubTerminalKind.Database: // a stack of discs
                        for (int i = 0; i < 3; ++i)
                            mesh.Prism(14, 0.42f, 0.42f, -0.34f + i * 0.25f, -0.20f + i * 0.25f, color, 0.45f + i * 0.2f);
                        break;
                    default: // three skill shards
                        for (int i = 0; i < 3; ++i)
                            mesh.At(Quaternion.Euler(0f, i * 120f, 0f) * new Vector3(0f, 0f, 0.36f), new Vector3(0f, i * 120f, 0f))
                                .Crystal(4, 0.15f, 0.38f, color, 0.85f);
                        mesh.AtOrigin().Crystal(6, 0.12f, 0.16f, Color.Lerp(color, Color.white, 0.6f), 1f);
                        break;
                }
                return spec.Add(mesh, "Terminal hologram", default, ModelMotion.Spin, Vector3.up, 38f);
            });

        /// <summary>The component a motherboard socket leads into, as a small floating model.</summary>
        public static ModelSpec Hardware(HardwareId hardware) =>
            ModelSpec.Cached($"hardware/{hardware}", () =>
            {
                Color neon = AreaTerrainTheme.For(hardware).Neon;
                var spec = new ModelSpec { Signal = neon, HoverUnits = 0.10f, LeanDegrees = 0f };
                var mesh = new NeonMeshBuilder();
                switch (hardware)
                {
                    case HardwareId.Cpu:
                        mesh.Block(Vector3.zero, new Vector3(1.1f, 0.12f, 1.1f), Frame)
                            .Block(new Vector3(0f, 0.12f, 0f), new Vector3(0.66f, 0.14f, 0.66f), Metal, 0f, 0.9f)
                            .Block(new Vector3(0f, 0.20f, 0f), new Vector3(0.34f, 0.04f, 0.34f), neon, 1f);
                        for (int s = 0; s < 4; ++s)
                            for (int i = -2; i <= 2; ++i)
                                mesh.At(Quaternion.Euler(0f, s * 90f, 0f) * new Vector3(i * 0.20f, 0f, 0.62f), new Vector3(0f, s * 90f, 0f))
                                    .Block(Vector3.zero, new Vector3(0.07f, 0.06f, 0.16f), neon, 0.8f);
                        break;
                    case HardwareId.Gpu:
                        mesh.Block(Vector3.zero, new Vector3(1.5f, 0.16f, 0.72f), Frame, 0f, 0.95f)
                            .Block(new Vector3(0f, 0.02f, 0.38f), new Vector3(1.5f, 0.06f, 0.05f), neon, 1f);
                        for (int s = -1; s <= 1; s += 2)
                        {
                            mesh.At(new Vector3(s * 0.38f, 0.10f, 0f)).Band(14, 0.24f, 0.30f, 0f, 0.06f, neon, 0.9f);
                            for (int i = 0; i < 5; ++i)
                                mesh.At(new Vector3(s * 0.38f, 0.10f, 0f), new Vector3(0f, i * 72f, 0f))
                                    .Block(new Vector3(0f, 0.02f, 0.12f), new Vector3(0.09f, 0.03f, 0.20f), Metal);
                        }
                        break;
                    case HardwareId.Ram:
                        mesh.At(Vector3.zero, new Vector3(0f, 0f, 0f))
                            .Block(Vector3.zero, new Vector3(1.6f, 0.52f, 0.10f), Frame)
                            .Block(new Vector3(0f, -0.29f, 0f), new Vector3(1.45f, 0.07f, 0.08f), neon, 0.9f);
                        for (int i = 0; i < 5; ++i)
                            mesh.Block(new Vector3(-0.60f + i * 0.30f, 0.05f, 0f), new Vector3(0.20f, 0.28f, 0.18f), i == 2 ? neon : Metal, i == 2 ? 0.8f : 0f);
                        break;
                    case HardwareId.Ssd:
                        mesh.Block(Vector3.zero, new Vector3(0.52f, 0.08f, 1.5f), Frame)
                            .Block(new Vector3(0f, 0.08f, 0.34f), new Vector3(0.40f, 0.09f, 0.42f), Metal)
                            .Block(new Vector3(0f, 0.08f, -0.22f), new Vector3(0.40f, 0.09f, 0.42f), Metal)
                            .Block(new Vector3(-0.14f, 0.13f, 0.05f), new Vector3(0.04f, 0.03f, 1.2f), neon, 1f)
                            .Block(new Vector3(0.14f, 0.13f, 0.05f), new Vector3(0.04f, 0.03f, 1.2f), neon, 1f);
                        break;
                    default:
                        mesh.Block(new Vector3(0f, -0.10f, 0f), new Vector3(1.05f, 0.12f, 1.35f), Frame, 0f, 0.96f)
                            .Prism(20, 0.46f, 0.46f, -0.03f, 0.03f, Metal)
                            .Band(20, 0.30f, 0.34f, 0.031f, 0.045f, neon, 1f, 0f, 260f)
                            .Prism(8, 0.10f, 0.08f, 0.03f, 0.10f, neon, 1f)
                            .At(new Vector3(0.32f, 0.08f, -0.40f), new Vector3(0f, -28f, 0f))
                            .Block(new Vector3(0f, 0f, 0.26f), new Vector3(0.08f, 0.04f, 0.56f), neon, 0.7f, 0.6f);
                        break;
                }
                return spec.Add(mesh, "Hardware hologram", default, ModelMotion.Spin, Vector3.up, 30f);
            });

        /// <summary>A Destroy objective: a caged machine per hardware, built to be shot.</summary>
        public static ModelSpec Device(HardwareId hardware) =>
            ModelSpec.Cached($"device/{hardware}", () =>
            {
                AreaTerrainTheme theme = AreaTerrainTheme.For(hardware);
                var alarm = new Color(0.92f, 0.52f, 0.14f);
                var spec = new ModelSpec { Signal = alarm, GroundGlowRadius = 1.5f, HoverUnits = 0f, LeanDegrees = 0f };
                var cage = new NeonMeshBuilder()
                    .Prism(8, 0.86f, 0.74f, 0f, 0.24f, Color.Lerp(Frame, theme.Wall, 0.4f))
                    .Band(8, 0.70f, 0.78f, 0.24f, 0.29f, theme.Neon, 0.7f);
                for (int i = 0; i < 4; ++i)
                {
                    float turn = 45f + i * 90f;
                    cage.At(Quaternion.Euler(0f, turn, 0f) * new Vector3(0f, 0.78f, 0.62f), new Vector3(-9f, turn, 0f))
                        .Block(Vector3.zero, new Vector3(0.16f, 1.12f, 0.16f), Metal, 0f, 0.7f)
                        .Block(new Vector3(0f, 0.58f, 0f), new Vector3(0.18f, 0.06f, 0.18f), alarm, 0.9f);
                }
                spec.Add(cage, "Device cage");
                var core = new NeonMeshBuilder();
                switch (hardware)
                {
                    case HardwareId.Cpu:
                        core.Prism(6, 0.30f, 0.36f, -0.36f, 0f, alarm, 0.8f).Prism(6, 0.36f, 0.16f, 0f, 0.36f, alarm, 1f);
                        for (int i = 0; i < 4; ++i)
                            core.At(Vector3.zero, new Vector3(0f, i * 90f, 0f)).Block(new Vector3(0f, 0f, 0.42f), new Vector3(0.10f, 0.14f, 0.26f), Metal);
                        break;
                    case HardwareId.Gpu: core.Crystal(5, 0.38f, 0.52f, alarm, 0.9f); break;
                    case HardwareId.Ram:
                        for (int i = -1; i <= 1; ++i)
                            core.Block(new Vector3(i * 0.24f, 0f, 0f), new Vector3(0.12f, 0.70f, 0.54f), i == 0 ? alarm : Metal, i == 0 ? 1f : 0f);
                        break;
                    case HardwareId.Ssd:
                        core.Block(Vector3.zero, new Vector3(0.34f, 0.60f, 0.34f), alarm, 0.9f, 0.6f)
                            .Band(6, 0.42f, 0.50f, -0.05f, 0.05f, Metal);
                        break;
                    default:
                        for (int i = 0; i < 3; ++i)
                            core.Prism(14, 0.46f, 0.46f, -0.30f + i * 0.26f, -0.22f + i * 0.26f, i == 1 ? alarm : Metal, i == 1 ? 1f : 0f);
                        core.Prism(6, 0.10f, 0.10f, -0.34f, 0.40f, alarm, 1f);
                        break;
                }
                return spec.Add(core, "Device core", new Vector3(0f, 0.86f, 0f), ModelMotion.Spin, Vector3.up, 110f);
            });

        public enum Sign { Hold, Sequence, Supply, Challenge, Purification, Extraction, Event }

        public static Color ColorOf(Sign sign) => sign switch
        {
            Sign.Supply => new Color(0.36f, 1f, 0.58f),
            Sign.Challenge => new Color(1f, 0.42f, 0.36f),
            Sign.Purification => new Color(0.40f, 0.94f, 1f),
            Sign.Extraction => new Color(0.52f, 1f, 0.72f),
            Sign.Event => new Color(0.80f, 0.56f, 1f),
            _ => new Color(1f, 0.74f, 0.28f),
        };

        /// <summary>The hologram over a station the player stands on.</summary>
        public static ModelSpec Station(Sign sign) =>
            ModelSpec.Cached($"station/{sign}", () =>
            {
                Color c = ColorOf(sign);
                Color pale = Color.Lerp(c, Color.white, 0.5f);
                var spec = new ModelSpec { Signal = c, HoverUnits = 0.08f, LeanDegrees = 0f };
                var mesh = new NeonMeshBuilder();
                float spin = 42f;
                switch (sign)
                {
                    case Sign.Hold: // a shield to stand behind
                        mesh.Prism(6, 0.10f, 0.34f, -0.40f, -0.05f, c, 0.8f).Prism(6, 0.34f, 0.30f, -0.05f, 0.26f, c, 0.6f)
                            .Band(6, 0.36f, 0.42f, 0.02f, 0.10f, pale, 1f);
                        break;
                    case Sign.Event: // a signal broken open
                        mesh.Crystal(4, 0.20f, 0.34f, pale, 1f).Band(5, 0.40f, 0.46f, -0.04f, 0.04f, c, 0.9f);
                        break;
                    case Sign.Sequence: // linked nodes
                        for (int i = 0; i < 3; ++i)
                            mesh.At(Quaternion.Euler(0f, i * 120f, 0f) * new Vector3(0f, 0f, 0.34f), new Vector3(0f, i * 120f, 0f))
                                .Crystal(4, 0.14f, 0.18f, pale, 1f);
                        mesh.AtOrigin().Band(3, 0.30f, 0.35f, -0.03f, 0.03f, c, 0.8f);
                        break;
                    case Sign.Supply: // a cross
                        mesh.Block(Vector3.zero, new Vector3(0.20f, 0.66f, 0.20f), c, 0.9f)
                            .Block(Vector3.zero, new Vector3(0.66f, 0.20f, 0.20f), c, 0.9f);
                        break;
                    case Sign.Challenge: // a crowned skull-less crest: spikes round a core
                        mesh.Crystal(4, 0.20f, 0.30f, pale, 1f);
                        for (int i = 0; i < 5; ++i)
                            mesh.At(Quaternion.Euler(0f, i * 72f, 0f) * new Vector3(0f, -0.05f, 0.34f), new Vector3(12f, i * 72f, 0f))
                                .Prism(3, 0.09f, 0f, 0f, 0.42f, c, 0.9f);
                        break;
                    case Sign.Purification:
                        mesh.Crystal(6, 0.26f, 0.44f, pale, 1f).Band(16, 0.46f, 0.52f, -0.03f, 0.03f, c, 1f)
                            .At(Vector3.zero, new Vector3(68f, 0f, 0f)).Band(16, 0.56f, 0.60f, -0.02f, 0.02f, c, 0.8f);
                        break;
                    default: // extraction: stacked chevrons pointing up
                        for (int i = 0; i < 3; ++i)
                            mesh.At(new Vector3(0f, -0.36f + i * 0.28f, 0f)).Prism(4, 0.34f - i * 0.05f, 0f, 0f, 0.26f, i == 2 ? pale : c, 0.6f + i * 0.2f);
                        break;
                }
                return spec.Add(mesh, "Station hologram", default, ModelMotion.Spin, Vector3.up, spin);
            });
    }
}
