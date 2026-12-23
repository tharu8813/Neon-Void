using NeonVoid.Player;
using NeonVoid.Presentation;
using NeonVoid.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace NeonVoid.Tests.EditMode
{
    public sealed class PresentationReworkTests
    {
        [Test]
        public void ATiltedCameraStillLooksAtItsFocus()
        {
            foreach (float pitch in new[] { 45f, 62f, 90f })
            {
                var focus = new Vector2(12f, -7f);
                Vector3 at = LookaheadCameraMath.CameraPositionFor(focus, 30f, pitch);
                Vector3 forward = Quaternion.Euler(pitch, 0f, 0f) * Vector3.forward;
                Vector3 floor = at + forward * (at.y / -forward.y);
                Assert.AreEqual(focus.x, floor.x, 1e-3f);
                Assert.AreEqual(focus.y, floor.z, 1e-3f);
            }
        }

        [Test]
        public void ATiltSeesFurtherAlongTheFloorAndNeverSideways()
        {
            var corner = new Vector2(1f, 1f);
            Vector2 flat = LookaheadCameraMath.ViewportToWorldOffsetXZ(corner, 9.6f, 16f / 9f);
            Vector2 tilted = LookaheadCameraMath.ViewportToWorldOffsetXZ(corner, 9.6f, 16f / 9f, 62f);
            Assert.AreEqual(flat.x, tilted.x, 1e-4f);
            Assert.AreEqual(flat.y / Mathf.Sin(62f * Mathf.Deg2Rad), tilted.y, 1e-3f);
        }

        [Test]
        public void AModelIsBuiltOnceAndShared()
        {
            int built = 0;
            ModelSpec Build()
            {
                built++;
                var spec = new ModelSpec();
                spec.Parts.Add(new ModelPart { Mesh = new Mesh() });
                return spec;
            }
            string key = "test/" + System.Guid.NewGuid().ToString("N");
            Assert.AreSame(ModelSpec.Cached(key, Build), ModelSpec.Cached(key, Build));
            Assert.AreEqual(1, built);
        }

        [Test]
        public void PanelMotionSurvivesAHudWithNoneOfItsPanels()
        {
            var motion = new HudMotion();
            Assert.DoesNotThrow(() => { motion.Tick(new VisualElement(), 0.1f); motion.Tick(new VisualElement(), 0.1f); });
            Assert.IsFalse(motion.IsAnimating);
        }
    }
}
