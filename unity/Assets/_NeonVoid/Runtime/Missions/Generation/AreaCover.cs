using System.Collections.Generic;

namespace NeonVoid.Missions.Generation
{
    /// <summary>
    /// Solid blocks inside the rooms, in a different arrangement per hardware. Without them every
    /// room was an empty rectangle, so a fight in the CPU and a fight in the HDD asked the player
    /// to do the same thing.
    /// <para>
    /// Pure and drawn from no random stream: the arrangement follows from the rooms and from what
    /// already stands in them, so adding it (generator v10) moved no enemy, hazard or objective of
    /// the same seed. A block is only placed where every cell around it is open, which is what
    /// keeps the floor connected however many are placed: the way round is always there.
    /// </para>
    /// </summary>
    public static class AreaCover
    {
        /// <summary>[초안] cells kept open round anything the player has to stand at or avoid.</summary>
        public const int ClearOfFixturesCells = 2;

        /// <summary>[초안] cells kept open round an enemy's spawn.</summary>
        public const int ClearOfSpawnsCells = 1;

        /// <summary>[초안] at most this share of a room becomes cover.</summary>
        public const int MaxRoomPercent = 16;

        /// <summary>The blocks a hardware uses, in cells: width, depth, and the gap between them.</summary>
        public static (int width, int depth, int gapX, int gapY) PatternFor(HardwareId hardware, in AreaRoom room)
        {
            bool wide = room.MaxX - room.MinX >= room.MaxY - room.MinY;
            switch (hardware)
            {
                case HardwareId.Cpu: return (1, 2, 1, 1);                       // heatsink fins: lanes between them
                case HardwareId.Gpu: return (1, 1, 2, 1);                       // pixels: a loose field to weave through
                case HardwareId.Ram: return (2, 1, 1, 1);                       // memory pages: short ranks
                case HardwareId.Ssd: return wide ? (3, 1, 1, 1) : (1, 3, 1, 1); // rails: long cover along the room
                default: return (2, 2, 2, 2);                                   // platters: one mass to circle
            }
        }

        /// <summary>Closes the cover cells in <paramref name="grid"/> and returns them.</summary>
        public static List<AreaCell> Place(AreaGrid grid, IReadOnlyList<AreaRoom> rooms, HardwareId hardware,
            int bossRoom, ICollection<AreaCell> fixtures, ICollection<AreaCell> spawns)
        {
            var placed = new List<AreaCell>();
            for (int i = 0; i < rooms.Count; ++i)
            {
                // The entrance stays open to read, and a boss needs its floor for its patterns.
                if (i == 0 || i == bossRoom) continue;
                AreaRoom room = rooms[i];
                var (width, depth, gapX, gapY) = PatternFor(hardware, room);
                int sideX = room.MaxX - room.MinX + 1, sideY = room.MaxY - room.MinY + 1;
                int budget = sideX * sideY * MaxRoomPercent / 100;
                List<AreaCell> best = Arrange(grid, room, hardware, width, depth, gapX, gapY, budget, fixtures, spawns);
                if (best.Count == 0)
                {
                    // A crowded room still gets something to stand behind.
                    width = depth = 1;
                    best = Arrange(grid, room, hardware, 1, 1, gapX, gapY, budget, fixtures, spawns);
                }
                foreach (AreaCell corner in best)
                    for (int dy = 0; dy < depth; ++dy)
                        for (int dx = 0; dx < width; ++dx)
                        {
                            var cell = new AreaCell(corner.X + dx, corner.Y + dy);
                            grid.Fill(cell);
                            placed.Add(cell);
                        }
            }
            return placed;
        }

        /// <summary>
        /// Centred would read best, but the devices and the enemies are already standing there, so
        /// the whole pattern slides to where the most of it fits.
        /// </summary>
        private static List<AreaCell> Arrange(AreaGrid grid, in AreaRoom room, HardwareId hardware, int width, int depth,
            int gapX, int gapY, int budget, ICollection<AreaCell> fixtures, ICollection<AreaCell> spawns)
        {
            int stepX = width + gapX, stepY = depth + gapY;
            var best = new List<AreaCell>();
            for (int offsetY = 0; offsetY < stepY; ++offsetY)
                for (int offsetX = 0; offsetX < stepX; ++offsetX)
                {
                    var corners = new List<AreaCell>();
                    for (int row = 0; room.MinY + 1 + offsetY + row * stepY + depth <= room.MaxY; ++row)
                        for (int column = 0; room.MinX + 1 + offsetX + column * stepX + width <= room.MaxX; ++column)
                        {
                            // The pixel field is a checkerboard; everything else is ranks.
                            if (hardware == HardwareId.Gpu && ((row + column) & 1) == 1) continue;
                            if ((corners.Count + 1) * width * depth > budget) continue;
                            int x = room.MinX + 1 + offsetX + column * stepX, y = room.MinY + 1 + offsetY + row * stepY;
                            if (Fits(grid, x, y, width, depth, fixtures, spawns)) corners.Add(new AreaCell(x, y));
                        }
                    if (corners.Count > best.Count) best = corners;
                }
            return best;
        }

        private static bool Fits(AreaGrid grid, int x, int y, int width, int depth,
            ICollection<AreaCell> fixtures, ICollection<AreaCell> spawns)
        {
            for (int dy = -1; dy <= depth; ++dy)
                for (int dx = -1; dx <= width; ++dx)
                    if (!grid.IsWalkable(new AreaCell(x + dx, y + dy))) return false;
            return Clear(x, y, width, depth, fixtures, ClearOfFixturesCells) &&
                   Clear(x, y, width, depth, spawns, ClearOfSpawnsCells);
        }

        private static bool Clear(int x, int y, int width, int depth, ICollection<AreaCell> of, int cells)
        {
            foreach (AreaCell cell in of)
                if (cell.X >= x - cells && cell.X < x + width + cells &&
                    cell.Y >= y - cells && cell.Y < y + depth + cells) return false;
            return true;
        }
    }
}
