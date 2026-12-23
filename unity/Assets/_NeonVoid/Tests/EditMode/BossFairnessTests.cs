using System;
using System.Text;
using NeonVoid.Combat.AI;
using NeonVoid.Core;
using NeonVoid.Missions;
using NeonVoid.Missions.Generation;
using NeonVoid.Player;
using NUnit.Framework;
using UnityEngine;

namespace NeonVoid.Tests.EditMode
{
    /// <summary>
    /// docs/01 section 3: a boss attack must be one the player can read and leave. Checked against
    /// the rooms the generator really builds, because a safe spot beyond the wall is not a safe spot.
    /// </summary>
    public sealed class BossFairnessTests
    {
        private const float ReactionSeconds = 0.3f;

        private static readonly (HardwareId hardware, Func<BossPatternCycle> boss)[] Bosses =
        {
            (HardwareId.Cpu, BossCatalog.CoreWatcher),
            (HardwareId.Gpu, AreaBossCatalog.RenderObserver),
            (HardwareId.Ram, AreaBossCatalog.MemoryLich),
            (HardwareId.Ssd, AreaBossCatalog.StreamInterceptor),
            (HardwareId.Hdd, AreaBossCatalog.SectorColossus),
        };

        [Test]
        public void EveryAttackCanBeLeftOnFootWithOneDashFromAnywhereInItsRoom()
        {
            var report = new StringBuilder();
            foreach (var (hardware, boss) in Bosses)
            {
                BossPatternCycle cycle = boss();
                for (int i = 0; i <= cycle.PatternCount; ++i)
                {
                    bool gimmick = i == cycle.PatternCount;
                    BossPattern pattern = gimmick ? cycle.Gimmick : cycle.PatternAt(i);
                    float warning = pattern.TelegraphSeconds * (gimmick ? 1f : cycle.PhaseProfile.WarningPercent / 100f);
                    int stuck = 0, asked = 0;
                    for (uint seed = 1; seed <= 12; ++seed)
                        Measure(hardware, seed, pattern, warning, ref stuck, ref asked);
                    TestContext.WriteLine($"{hardware} {pattern.Name}: {stuck}/{asked} positions with no way out in {warning:0.00}s");
                    if (stuck > 0) report.AppendLine($"{hardware} {pattern.Name}: {stuck}/{asked}");
                }
            }
            Assert.AreEqual(string.Empty, report.ToString());
        }

        private static void Measure(HardwareId hardware, uint seed, in BossPattern pattern, float warning, ref int stuck, ref int asked)
        {
            Assert.IsTrue(AreaGenerator.TryGenerate(new AreaSpec(hardware, seed, 3, 100), out AreaLayout layout, out string failure), failure);
            PlayerMotionConfig motion = PlayerMotionConfig.Draft();
            float dash = (motion.DashSpeedUnitsPerSecond - motion.MoveSpeedUnitsPerSecond) *
                         motion.DashDurationTicks / DesignConstants.SimulationTicksPerSecond;
            float reach = (warning - ReactionSeconds) * motion.MoveSpeedUnitsPerSecond + dash;
            AreaRoom room = default;
            foreach (AreaRoom candidate in layout.Rooms)
                if (candidate.Centre.Equals(layout.Boss)) room = candidate;
            Vector2 At(float x, float y) => new Vector2(x, y) * AreaGenerator.DraftCellSizeUnits;
            Vector2 bossAt = At(layout.Boss.X, layout.Boss.Y);

            // Half-cell steps across the floor the player's body can stand on.
            for (float y = room.MinY; y <= room.MaxY; y += 1f)
                for (float x = room.MinX; x <= room.MaxX; x += 1f)
                {
                    Vector2 player = At(x, y);
                    if ((player - bossAt).magnitude < 1.8f) continue;
                    asked++;
                    Vector2 origin = pattern.TargetGround ? player : bossAt, facing = (player - bossAt).normalized;
                    bool safe = false;
                    for (float ty = room.MinY; ty <= room.MaxY && !safe; ty += 0.25f)
                        for (float tx = room.MinX; tx <= room.MaxX && !safe; tx += 0.25f)
                        {
                            Vector2 to = At(tx, ty);
                            safe = (to - player).magnitude <= reach && !pattern.Covers(origin, facing, to);
                        }
                    if (!safe) stuck++;
                }
        }
    }
}
