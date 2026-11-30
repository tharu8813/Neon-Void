using System;
using System.Collections.Generic;
using NeonVoid.Missions;
using NeonVoid.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace NeonVoid.Tests
{
    public sealed class AreaTerrainThemeTests
    {
        [Test]
        public void EveryHardwareHasDistinctMotifAndMutedPalette()
        {
            var motifs = new HashSet<AreaTerrainMotif>();
            var colors = new HashSet<Color>();
            foreach (HardwareId hardware in HardwareIds.All)
            {
                AreaTerrainTheme theme = AreaTerrainTheme.For(hardware);
                Assert.IsTrue(motifs.Add(theme.Motif));
                Assert.IsTrue(colors.Add(theme.Floor));
                Assert.AreNotEqual(theme.Floor, theme.Wall);
                Assert.Less(theme.Floor.maxColorComponent, 0.25f);
                Assert.Less(theme.Accent.maxColorComponent, 0.65f);
                Assert.AreEqual(1f, theme.Accent.a);
            }
            Assert.AreEqual(5, motifs.Count);
        }

        [Test]
        public void NonAreaHasNoTheme()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => AreaTerrainTheme.For(HardwareId.None));
        }
    }
}
