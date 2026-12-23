using System;
using System.Collections.Generic;
using NeonVoid.Combat.AI;
using NeonVoid.Core;

namespace NeonVoid.Missions.Generation
{
    /// <summary>One enemy that arrives after the fight in its room has started.</summary>
    public readonly struct AreaReinforcementSpawn
    {
        public readonly AreaCell Cell;
        public readonly EnemyArchetypeId Archetype;
        public readonly int RoomIndex;

        /// <summary>Which arrival it belongs to, from 0.</summary>
        public readonly int Wave;

        public AreaReinforcementSpawn(AreaCell cell, EnemyArchetypeId archetype, int roomIndex, int wave)
        {
            Cell = cell;
            Archetype = archetype;
            RoomIndex = roomIndex;
            Wave = wave;
        }

        public override string ToString() => $"{Archetype} wave {Wave} at {Cell} in room {RoomIndex}";
    }

    /// <summary>[초안] how one hardware's rooms refill.</summary>
    public readonly struct ReinforcementRhythm
    {
        public readonly int Waves;

        /// <summary>Wave size as a percentage of the ordinary enemies the room starts with.</summary>
        public readonly int SizePercent;

        /// <summary>Ticks the floor is marked before anything stands there.</summary>
        public readonly int WarningTicks;

        /// <summary>The next wave is called when this many or fewer are still standing.</summary>
        public readonly int CallAtAlive;

        public ReinforcementRhythm(int waves, int sizePercent, int warningTicks, int callAtAlive)
        {
            Waves = waves;
            SizePercent = sizePercent;
            WarningTicks = warningTicks;
            CallAtAlive = callAtAlive;
        }
    }

    /// <summary>
    /// The arrivals and the room event of an area (generator v11). docs/01 section 7 budgets
    /// 5.5 minutes of ordinary fighting and forbids reaching it by raising health, so the time
    /// comes from more fights rather than longer ones: a wave is only called when the last one is
    /// nearly down, which keeps the number fought at once where G3 put it.
    /// <para>
    /// Placed after everything else and from its own random stream, so a seed's floor, enemies,
    /// hazards and stations are the ones v10 built.
    /// </para>
    /// </summary>
    public static class AreaReinforcements
    {
        public const int FirstGeneratorVersion = 11;

        /// <summary>[초안] the smallest wave. One enemy arriving alone is not a fight.</summary>
        public const int DraftMinimumWave = 2;

        /// <summary>Points a hardware's event uses: its start, and the nodes or sectors around it.</summary>
        public static int EventPointsFor(HardwareId hardware) =>
            hardware == HardwareId.Ssd || hardware == HardwareId.Hdd ? 3 : 1;

        /// <summary>Whether a hardware's event is about standing somewhere, not about the arrivals.</summary>
        public static bool EventHoldsGround(HardwareId hardware) =>
            hardware != HardwareId.Gpu && hardware != HardwareId.Ram;

        /// <summary>[초안] waves in the room nearest the entrance, fought before the first card.</summary>
        public const int DraftOpeningRoomWaves = 1;

        /// <summary>[초안] cells between two points of one event.</summary>
        public const int DraftEventSpacingCells = 3;

        public static ReinforcementRhythm RhythmFor(HardwareId hardware) => hardware switch
        {
            HardwareId.Cpu => new ReinforcementRhythm(2, 100, 72, 1), // a scheduler: steady batches
            HardwareId.Gpu => new ReinforcementRhythm(2, 100, 84, 1), // ranged, so a longer look first
            HardwareId.Ram => new ReinforcementRhythm(2, 100, 72, 0), // a page is swapped in once one is free
            HardwareId.Ssd => new ReinforcementRhythm(3, 50, 54, 0),  // short bursts, quickly
            HardwareId.Hdd => new ReinforcementRhythm(2, 75, 96, 1),  // few, heavy and slow to arrive
            _ => throw new ArgumentOutOfRangeException(nameof(hardware), hardware, "Not a hardware area."),
        };

        public static int WaveSize(HardwareId hardware, int ordinaryEnemies) =>
            ordinaryEnemies < 1 ? 0 : Math.Max(DraftMinimumWave,
                (ordinaryEnemies * RhythmFor(hardware).SizePercent + 50) / 100);

        /// <summary>The arrivals of every room that starts with ordinary enemies.</summary>
        public static List<AreaReinforcementSpawn> Place(uint seed, AreaGrid grid, IReadOnlyList<AreaRoom> rooms,
            int[] distancesFromStart, HardwareId hardware, IReadOnlyList<AreaEnemySpawn> enemies,
            ICollection<AreaCell> fixtures, ICollection<AreaCell> hazards)
        {
            var rng = new DeterministicRng(seed ^ 0x3E1F0CE5u);
            EnemyArchetypeId[] mix = AreaGenerator.DraftArchetypeMixFor(hardware);
            ReinforcementRhythm rhythm = RhythmFor(hardware);
            var placed = new List<AreaReinforcementSpawn>();
            // By where its enemies stand: a room's centre may be a block of cover.
            int opening = -1, nearest = int.MaxValue;
            foreach (AreaEnemySpawn enemy in enemies)
            {
                int steps = grid.DistanceAt(distancesFromStart, enemy.Cell);
                if (steps >= nearest) continue;
                nearest = steps;
                opening = enemy.RoomIndex;
            }
            for (int room = 0; room < rooms.Count; ++room)
            {
                int ordinary = 0;
                foreach (AreaEnemySpawn enemy in enemies)
                    if (enemy.RoomIndex == room && !enemy.IsElite) ordinary++;
                int size = WaveSize(hardware, ordinary);
                if (size == 0) continue;

                List<AreaCell> cells = OpenCells(grid, rooms[room], distancesFromStart, fixtures, hazards,
                    AreaHazards.DraftSafeCellsFromSpawns);
                if (cells.Count == 0) continue;
                int waves = room == opening ? Math.Min(DraftOpeningRoomWaves, rhythm.Waves) : rhythm.Waves;
                for (int wave = 0; wave < waves; ++wave)
                {
                    Shuffle(cells, rng);
                    // Waves may reuse a cell: the one before has long left it.
                    for (int i = 0; i < size && i < cells.Count; ++i)
                        placed.Add(new AreaReinforcementSpawn(cells[i],
                            i == 0 ? mix[0] : mix[rng.NextInt(0, mix.Length)], room, wave));
                }
            }
            return placed;
        }

        /// <summary>
        /// Where this area's room event stands, or an empty list. Only a room that is not needed
        /// to finish the area: an event is an offer. A room with nothing else in it comes first,
        /// then the supply room, never the elite challenge's.
        /// </summary>
        public static List<AreaCell> PlaceEvent(uint seed, AreaGrid grid, IReadOnlyList<AreaRoom> rooms,
            int[] distancesFromStart, HardwareId hardware, int bossRoom, ICollection<int> objectiveRooms,
            AreaCell? supply, AreaCell? challenge, IReadOnlyList<AreaReinforcementSpawn> arrivals,
            ICollection<AreaCell> fixtures, ICollection<AreaCell> hazards)
        {
            var rng = new DeterministicRng(seed ^ 0xE7E27001u);
            for (int pass = 0; pass < 2; ++pass)
                for (int room = 1; room < rooms.Count; ++room)
                {
                    if (room == bossRoom || objectiveRooms.Contains(room)) continue;
                    if (challenge.HasValue && rooms[room].Contains(challenge.Value)) continue;
                    if (supply.HasValue && rooms[room].Contains(supply.Value) != (pass == 1)) continue;
                    bool contested = false;
                    foreach (AreaReinforcementSpawn arrival in arrivals)
                        if (arrival.RoomIndex == room) { contested = true; break; }
                    if (!contested) continue;

                    // Ground that has to be held stays out of a hazard's whole reach. A pad that is
                    // only stood on to accept needs no more room than a spawn does.
                    int clearance = EventHoldsGround(hardware)
                        ? AreaHazards.CellsFromFixturesFor(AreaHazards.For(hardware), AreaGenerator.DraftCellSizeUnits)
                        : AreaHazards.DraftSafeCellsFromSpawns;
                    List<AreaCell> cells = OpenCells(grid, rooms[room], distancesFromStart, fixtures, hazards, clearance);
                    Shuffle(cells, rng);
                    List<AreaCell> points = Spread(cells, EventPointsFor(hardware));
                    if (points != null) return points;
                }
            return new List<AreaCell>();
        }

        private static List<AreaCell> Spread(List<AreaCell> cells, int wanted)
        {
            foreach (AreaCell first in cells)
            {
                var points = new List<AreaCell> { first };
                if (wanted == 1) return points;
                foreach (AreaCell cell in cells)
                {
                    bool clear = true;
                    foreach (AreaCell other in points)
                        if (cell.ManhattanTo(other) < DraftEventSpacingCells) { clear = false; break; }
                    if (clear) points.Add(cell);
                    if (points.Count == wanted) return points;
                }
            }
            return null;
        }

        private static List<AreaCell> OpenCells(AreaGrid grid, in AreaRoom room, int[] distances,
            ICollection<AreaCell> fixtures, ICollection<AreaCell> hazards, int hazardClearance)
        {
            var cells = new List<AreaCell>();
            for (int y = room.MinY; y <= room.MaxY; ++y)
                for (int x = room.MinX; x <= room.MaxX; ++x)
                {
                    var cell = new AreaCell(x, y);
                    if (!grid.IsWalkable(cell) || fixtures.Contains(cell)) continue;
                    int steps = grid.DistanceAt(distances, cell);
                    if (steps == AreaGrid.Unreachable || steps < AreaLayoutValidator.DraftMinStartToEnemyCells) continue;
                    bool clear = true;
                    foreach (AreaCell hazard in hazards)
                        if (Math.Max(Math.Abs(hazard.X - x), Math.Abs(hazard.Y - y)) <= hazardClearance)
                        {
                            clear = false;
                            break;
                        }
                    if (clear) cells.Add(cell);
                }
            return cells;
        }

        private static void Shuffle(List<AreaCell> items, DeterministicRng rng)
        {
            for (int i = items.Count - 1; i > 0; --i)
            {
                int j = rng.NextInt(0, i + 1);
                (items[i], items[j]) = (items[j], items[i]);
            }
        }
    }
}
