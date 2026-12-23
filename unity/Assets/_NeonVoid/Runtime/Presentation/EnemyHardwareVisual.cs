using NeonVoid.Combat.AI;
using NeonVoid.Missions;
using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// Dresses the hardware area's generated enemies, its boss and its machines. The builder
    /// decides what a body is; this decides only what it looks like.
    /// </summary>
    public sealed class EnemyHardwareVisual : MonoBehaviour
    {
        /// <summary>[초안] generated enemies stand with their centre this far above the floor.</summary>
        public const float EnemyCentreUnits = 0.72f;
        private const float EnemyScale = 1.12f;
        private const float EliteScale = 1.34f;
        private const float BossScale = 1.22f;

        private HardwareId _hardware;

        public void Configure(HardwareId hardware) => _hardware = hardware;

        public NeonModelAnimator Build(Transform body, EnemyArchetypeId role, bool elite)
        {
            ModelSpec spec = EnemyModels.For(_hardware, role, elite);
            NeonModelAnimator model = NeonModelAnimator.Attach(body.gameObject, spec,
                elite ? EliteScale : EnemyScale, -EnemyCentreUnits);
            NeonVfx.AddGlow(body, spec.GroundGlowRadius, elite ? EnemyModels.EliteGold : spec.Signal);
            return model;
        }

        public NeonModelAnimator BuildBoss(GameObject body, float centreAboveFloor)
        {
            ModelSpec spec = BossModels.For(_hardware);
            NeonModelAnimator model = NeonModelAnimator.Attach(body, spec, BossScale, -centreAboveFloor);
            NeonVfx.AddGlow(body.transform, spec.GroundGlowRadius, spec.Signal);
            return model;
        }

        public NeonModelAnimator BuildDevice(GameObject body, float centreAboveFloor)
        {
            ModelSpec spec = StationModels.Device(_hardware);
            NeonModelAnimator model = NeonModelAnimator.Attach(body, spec, 1f, -centreAboveFloor);
            NeonVfx.AddGlow(body.transform, spec.GroundGlowRadius, spec.Signal);
            return model;
        }
    }
}
