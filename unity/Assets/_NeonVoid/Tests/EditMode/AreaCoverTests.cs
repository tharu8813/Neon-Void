using System.Collections.Generic;
using NeonVoid.Missions;
using NeonVoid.Missions.Generation;
using NUnit.Framework;

namespace NeonVoid.Tests.EditMode
{
    public sealed class AreaCoverTests
    {
        private static readonly HardwareId[] All =
            { HardwareId.Cpu, HardwareId.Gpu, HardwareId.Ram, HardwareId.Ssd, HardwareId.Hdd };

        private static AreaLayout Build(HardwareId hardware, uint seed, int version)
        {
            var spec = new AreaSpec(hardware, seed, 3, 100, generatorVersion: version);
            Assert.IsTrue(AreaGenerator.TryGenerate(spec, out AreaLayout layout, out string failure), failure);
            return layout;
        }

        [Test]
        public void CoverOnlyClosesFloorAndMovesNothingElse()
        {
            foreach (HardwareId hardware in All)
                for (uint seed = 1; seed <= 25; ++seed)
                {
                    AreaLayout before = Build(hardware, seed, 9), after = Build(hardware, seed, 10);
                    Assert.AreEqual(before.EffectiveSeed, after.EffectiveSeed, $"{hardware} {seed} needed another seed");
                    CollectionAssert.AreEqual(before.Objectives, after.Objectives);
                    CollectionAssert.AreEqual(before.Hazards, after.Hazards);
                    Assert.AreEqual(before.Enemies.Count, after.Enemies.Count);
                    for (int i = 0; i < before.Enemies.Count; ++i)
                        Assert.AreEqual(before.Enemies[i].Cell, after.Enemies[i].Cell);
                    Assert.AreEqual(before.SupplyCell, after.SupplyCell);
                    Assert.AreEqual(before.ChallengeCell, after.ChallengeCell);
                    Assert.LessOrEqual(after.Grid.WalkableCount, before.Grid.WalkableCount);
                }
        }

        [Test]
        public void EveryOpenCellCanStillBeReached()
        {
            foreach (HardwareId hardware in All)
                for (uint seed = 1; seed <= 40; ++seed)
                {
                    AreaLayout layout = Build(hardware, seed, 10);
                    int[] field = layout.Grid.DistanceField(layout.Start);
                    for (int y = 0; y < layout.Grid.Height; ++y)
                        for (int x = 0; x < layout.Grid.Width; ++x)
                        {
                            var cell = new AreaCell(x, y);
                            if (layout.Grid.IsWalkable(cell))
                                Assert.GreaterOrEqual(layout.Grid.DistanceAt(field, cell), 0, $"{hardware} {seed} {cell}");
                        }
                }
        }

        [Test]
        public void EveryHardwareGetsCoverInMostOfItsAreas()
        {
            foreach (HardwareId hardware in All)
            {
                int with = 0;
                for (uint seed = 1; seed <= 40; ++seed)
                    if (Build(hardware, seed, 10).Grid.WalkableCount < Build(hardware, seed, 9).Grid.WalkableCount) with++;
                Assert.GreaterOrEqual(with, 30, $"{hardware} was mostly left empty");
            }
        }
    }
}
