using System;
using NeonVoid.Missions;
using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>Draft visual motifs from docs/01 and docs/05. Never used by simulation or saves.</summary>
    public enum AreaTerrainMotif { HeatSink = 0, Raster = 1, MemoryPages = 2, Rails = 3, Platters = 4 }

    public readonly struct AreaTerrainTheme
    {
        public readonly AreaTerrainMotif Motif;
        public readonly Color Floor;
        public readonly Color Wall;
        public readonly Color Accent;
        public readonly Color Secondary;

        private AreaTerrainTheme(AreaTerrainMotif motif, Color32 floor, Color32 wall,
            Color32 accent, Color32 secondary)
        {
            Motif = motif;
            Floor = floor;
            Wall = wall;
            Accent = accent;
            Secondary = secondary;
        }

        private static Color32 Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        public static AreaTerrainTheme For(HardwareId hardware)
        {
            switch (hardware)
            {
                case HardwareId.Cpu:
                    return new AreaTerrainTheme(AreaTerrainMotif.HeatSink, Rgb(23, 24, 31),
                        Rgb(42, 38, 44), Rgb(130, 49, 56), Rgb(88, 83, 91));
                case HardwareId.Gpu:
                    return new AreaTerrainTheme(AreaTerrainMotif.Raster, Rgb(23, 20, 41),
                        Rgb(38, 32, 63), Rgb(111, 53, 140), Rgb(62, 73, 130));
                case HardwareId.Ram:
                    return new AreaTerrainTheme(AreaTerrainMotif.MemoryPages, Rgb(19, 31, 29),
                        Rgb(29, 48, 43), Rgb(46, 112, 80), Rgb(85, 65, 126));
                case HardwareId.Ssd:
                    return new AreaTerrainTheme(AreaTerrainMotif.Rails, Rgb(17, 27, 43),
                        Rgb(30, 45, 66), Rgb(44, 100, 149), Rgb(100, 117, 135));
                case HardwareId.Hdd:
                    return new AreaTerrainTheme(AreaTerrainMotif.Platters, Rgb(34, 28, 23),
                        Rgb(53, 42, 31), Rgb(132, 85, 44), Rgb(100, 84, 60));
                default:
                    throw new ArgumentOutOfRangeException(nameof(hardware), hardware, "No terrain theme.");
            }
        }
    }
}
