using System.Collections.Generic;
using NeonVoid.Missions;
using NeonVoid.Missions.Generation;
using NUnit.Framework;

namespace NeonVoid.Tests.EditMode
{
    public sealed class AreaReinforcementTests
    {
        private static AreaLayout Build(HardwareId hardware, uint seed, int version = AreaSpec.CurrentGeneratorVersion)
        {
            var spec = new AreaSpec(hardware, seed, 3, 100, generatorVersion: version);
            Assert.IsTrue(AreaGenerator.TryGenerate(spec, out AreaLayout layout, out string failure), failure);
            return layout;
        }

        [Test]
        public void TheMapOfASeedIsTheOneV10Built()
        {
            foreach (HardwareId hardware in HardwareIds.All)
                for (uint seed = 1; seed <= 20; ++seed)
                {
                    AreaLayout before = Build(hardware, seed, 10), after = Build(hardware, seed);
                    Assert.AreEqual(0, before.Reinforcements.Count);
                    Assert.AreEqual(0, before.EventCells.Count);
                    Assert.AreEqual(before.EffectiveSeed, after.EffectiveSeed);
                    Assert.AreEqual(before.Grid.WalkableCount, after.Grid.WalkableCount);
                    Assert.AreEqual(before.Enemies.Count, after.Enemies.Count);
                    for (int i = 0; i < before.Enemies.Count; ++i)
                        Assert.AreEqual(before.Enemies[i].Cell, after.Enemies[i].Cell);
                    CollectionAssert.AreEqual(before.Hazards, after.Hazards);
                    Assert.AreEqual(before.SupplyCell, after.SupplyCell);
                    Assert.AreEqual(before.ChallengeCell, after.ChallengeCell);
                }
        }

        [Test]
        public void ArrivalsRepeatForASeedAndStandOnOpenFloorInTheirOwnRoom()
        {
            foreach (HardwareId hardware in HardwareIds.All)
                for (uint seed = 1; seed <= 30; ++seed)
                {
                    AreaLayout layout = Build(hardware, seed), again = Build(hardware, seed);
                    int[] walk = layout.Grid.DistanceField(layout.Start);
                    Assert.Greater(layout.Reinforcements.Count, 0, $"{hardware} {seed}");
                    var used = new HashSet<(int, int, AreaCell)>();
                    for (int i = 0; i < layout.Reinforcements.Count; ++i)
                    {
                        AreaReinforcementSpawn spawn = layout.Reinforcements[i];
                        Assert.AreEqual(spawn.ToString(), again.Reinforcements[i].ToString());
                        Assert.IsTrue(layout.Rooms[spawn.RoomIndex].Contains(spawn.Cell));
                        Assert.GreaterOrEqual(layout.Grid.DistanceAt(walk, spawn.Cell), AreaLayoutValidator.DraftMinStartToEnemyCells);
                        Assert.IsTrue(used.Add((spawn.RoomIndex, spawn.Wave, spawn.Cell)), "two arrivals on one spot");
                        Assert.IsFalse(layout.Rooms[spawn.RoomIndex].Contains(layout.Boss), "a boss fights alone");
                    }
                }
        }

        [Test]
        public void EverySsdChainCanBeWalkedInsideItsWindow()
        {
            int tooFarForTheDraft = 0;
            for (uint seed = 1; seed <= 60; ++seed)
            {
                AreaLayout layout = Build(HardwareId.Ssd, seed);
                float walk = AreaObjectives.ChainWalkTicks(layout);
                int dwell = AreaObjectives.ChainLengthFor(HardwareId.Ssd, layout.Objectives.Count) *
                    AreaObjectives.ChainNodeTicksFor(HardwareId.Ssd);
                Assert.GreaterOrEqual(AreaObjectives.ChainWindowTicksFor(layout), walk + dwell, $"seed {seed}");
                if (walk + dwell > AreaObjectives.DraftSsdChainWindowTicks) tooFarForTheDraft++;
            }
            TestContext.WriteLine($"chains a flat ten seconds could not hold {tooFarForTheDraft}/60");
            Assert.Greater(tooFarForTheDraft, 0, "no map tested the rule");
        }

        [Test]
        public void TheRoomNearestTheEntranceIsSentOneWave()
        {
            foreach (HardwareId hardware in HardwareIds.All)
                for (uint seed = 1; seed <= 20; ++seed)
                {
                    AreaLayout layout = Build(hardware, seed);
                    int[] walk = layout.Grid.DistanceField(layout.Start);
                    int opening = -1, nearest = int.MaxValue, waves = 0, most = 0;
                    foreach (AreaEnemySpawn enemy in layout.Enemies)
                        if (layout.Grid.DistanceAt(walk, enemy.Cell) < nearest)
                        {
                            nearest = layout.Grid.DistanceAt(walk, enemy.Cell);
                            opening = enemy.RoomIndex;
                        }
                    foreach (AreaReinforcementSpawn spawn in layout.Reinforcements)
                    {
                        if (spawn.RoomIndex == opening) waves = System.Math.Max(waves, spawn.Wave + 1);
                        most = System.Math.Max(most, spawn.Wave + 1);
                    }
                    Assert.LessOrEqual(waves, AreaReinforcements.DraftOpeningRoomWaves, $"{hardware} {seed}");
                    Assert.AreEqual(AreaReinforcements.RhythmFor(hardware).Waves, most, $"{hardware} {seed}");
                }
        }

        [Test]
        public void EventsStandInOptionalRoomsAndMostAreasHaveOne()
        {
            foreach (HardwareId hardware in HardwareIds.All)
            {
                int offered = 0;
                for (uint seed = 1; seed <= 40; ++seed)
                {
                    AreaLayout layout = Build(hardware, seed);
                    if (layout.EventCells.Count == 0) continue;
                    offered++;
                    Assert.AreEqual(AreaReinforcements.EventPointsFor(hardware), layout.EventCells.Count);
                    int home = -1;
                    for (int i = 0; i < layout.Rooms.Count; ++i)
                        if (layout.Rooms[i].Contains(layout.EventCells[0])) home = i;
                    foreach (AreaCell cell in layout.EventCells)
                    {
                        Assert.IsTrue(layout.Rooms[home].Contains(cell));
                        Assert.IsTrue(layout.Grid.IsWalkable(cell));
                    }
                    foreach (AreaCell objective in layout.Objectives)
                        Assert.IsFalse(layout.Rooms[home].Contains(objective), "an event must stay optional");
                    if (layout.ChallengeCell.HasValue)
                        Assert.IsFalse(layout.Rooms[home].Contains(layout.ChallengeCell.Value));
                }
                // [초안] CPU is the floor: its heat vents need the most clearance and its rooms are the smallest.
                TestContext.WriteLine($"{hardware} events {offered}/40");
                Assert.GreaterOrEqual(offered, 24, $"{hardware}: {offered} of 40 areas offered an event");
            }
        }
    }

    public sealed class RoomEventTests
    {
        private const float Near = 0f, Far = 99f;

        private static RoomEvent Started(HardwareId hardware)
        {
            var room = new RoomEvent(RoomEventSpec.For(hardware), 3);
            for (int i = 0; i < RoomEvent.DraftStartTicks - 1; ++i) Assert.IsFalse(room.TickOffer(Near));
            Assert.IsTrue(room.TickOffer(Near));
            Assert.IsTrue(room.IsRunning);
            return room;
        }

        [Test]
        public void EveryHardwareAsksForSomethingElse()
        {
            var kinds = new HashSet<RoomEventKind>();
            foreach (HardwareId hardware in HardwareIds.All)
            {
                RoomEventSpec spec = RoomEventSpec.For(hardware);
                Assert.IsTrue(kinds.Add(spec.Kind));
                Assert.AreEqual(new RoomEvent(spec, 1).UsesZone, AreaReinforcements.EventHoldsGround(hardware));
            }
        }

        [Test]
        public void DoingNothingLosesEveryEventAtItsLimit()
        {
            foreach (HardwareId hardware in HardwareIds.All)
            {
                RoomEvent room = Started(hardware);
                int ticks = 1;
                while (!room.Tick(Far, 3)) ticks++;
                Assert.AreEqual(RoomEventState.Lost, room.State);
                Assert.AreEqual(room.Spec.LimitTicks, ticks);
            }
        }

        [Test]
        public void ZonesCountOnlyTimeInsideAndKeepIt()
        {
            RoomEvent room = Started(HardwareId.Cpu);
            for (int i = 0; i < 300; ++i) room.Tick(Near, 3);
            for (int i = 0; i < 60; ++i) room.Tick(Far, 3);
            Assert.AreEqual(300, room.Done);
            for (int i = 0; i < 299; ++i) Assert.IsFalse(room.Tick(Near, 3));
            Assert.IsTrue(room.Tick(Near, 3));
            Assert.AreEqual(RoomEventState.Won, room.State);
        }

        [Test]
        public void TheSectorMovesAndTheRelayGoesRoundTwice()
        {
            RoomEvent sector = Started(HardwareId.Hdd);
            Assert.AreEqual(0, sector.ActivePoint);
            for (int i = 0; i < sector.Spec.MoveTicks; ++i) sector.Tick(Far, 3);
            Assert.AreEqual(1, sector.ActivePoint);

            RoomEvent relay = Started(HardwareId.Ssd);
            var order = new List<int>();
            while (relay.IsRunning) { order.Add(relay.ActivePoint); relay.Tick(Near, 3); }
            CollectionAssert.AreEqual(new[] { 1, 2, 0, 1, 2 }, order);
            Assert.AreEqual(RoomEventState.Won, relay.State);
        }

        [Test]
        public void ThePurgeNeedsEveryArrivalAndTheOriginalMustFallEarly()
        {
            RoomEvent purge = Started(HardwareId.Gpu);
            Assert.IsFalse(purge.Tick(Far, 1));
            Assert.IsTrue(purge.Tick(Far, 0));
            Assert.AreEqual(RoomEventState.Won, purge.State);

            RoomEvent lucky = Started(HardwareId.Ram);
            Assert.IsFalse(lucky.NotifyKill(false));
            Assert.IsTrue(lucky.NotifyKill(true));
            Assert.AreEqual(RoomEventState.Won, lucky.State);

            RoomEvent careless = Started(HardwareId.Ram);
            careless.NotifyKill(false);
            Assert.IsTrue(careless.NotifyKill(false));
            Assert.AreEqual(RoomEventState.Lost, careless.State);
        }
    }
}
