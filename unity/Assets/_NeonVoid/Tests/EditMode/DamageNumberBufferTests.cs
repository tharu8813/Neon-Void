using NeonVoid.Combat;
using NeonVoid.UI;
using NUnit.Framework;
using UnityEngine;

namespace NeonVoid.Tests
{
    public sealed class DamageNumberBufferTests
    {
        private static DamageOutcome Hit(float amount, DamageType type = DamageType.Physical,
            bool critical = false, bool nullified = false, bool killed = false) =>
            new DamageOutcome(new DamageResolution(100f, 1f, 100f, critical, type),
                amount, killed, nullified, default);

        [Test]
        public void SameActorTypeAndCritMergeActualHealthLoss()
        {
            var b = new DamageNumberBuffer();
            Assert.IsTrue(b.Add(1, Vector3.zero, Hit(2.5f), 0f));
            b.Add(1, Vector3.one, Hit(4f), 0.1f);
            Assert.AreEqual(6.5d, b.At(0).Total);
            Assert.AreEqual(2, b.At(0).Hits);
            Assert.AreEqual(Vector3.one, b.At(0).Position);
            Assert.AreEqual("6.5 AD x2", DamageNumberBuffer.Format(b.At(0)));
            b.Add(1, Vector3.zero, Hit(3f, critical: true), 0.1f);
            b.Add(1, Vector3.zero, Hit(3f, DamageType.Magic), 0.1f);
            b.Add(2, Vector3.zero, Hit(3f), 0.1f);
            Assert.AreEqual("CRIT 3 AD", DamageNumberBuffer.Format(b.At(1)));
            Assert.AreEqual("3 AP", DamageNumberBuffer.Format(b.At(2)));
            Assert.AreEqual(2, b.At(3).ActorId);
        }

        [Test]
        public void IgnoresZeroAndNullifiedButKeepsLethalDamage()
        {
            var b = new DamageNumberBuffer();
            Assert.IsFalse(b.Add(1, Vector3.zero, Hit(0f), 0f));
            Assert.IsFalse(b.Add(1, Vector3.zero, Hit(5f, nullified: true), 0f));
            Assert.IsFalse(b.Add(1, Vector3.zero, Hit(float.NaN), 0f));
            Assert.IsFalse(b.At(0).Active);
            Assert.IsTrue(b.Add(1, Vector3.zero, Hit(0.005f, DamageType.True, killed: true), 0f));
            Assert.AreEqual("<0.01 TRUE", DamageNumberBuffer.Format(b.At(0)));
        }

        [Test]
        public void FullyAbsorbedHitsShowShieldDamageSeparatelyFromHealthLoss()
        {
            var buffer = new DamageNumberBuffer();
            var shieldHit = new DamageOutcome(new DamageResolution(8f, 1f, 8f, false, DamageType.Physical),
                0f, false, false, default, shieldAbsorbed: 8f);
            Assert.IsTrue(buffer.Add(1, Vector3.zero, shieldHit, 0f));
            Assert.IsTrue(buffer.Add(1, Vector3.zero, Hit(3f), 0.1f));
            Assert.AreEqual("8 보호막", DamageNumberBuffer.Format(buffer.At(0)));
            Assert.AreEqual("3 AD", DamageNumberBuffer.Format(buffer.At(1)));
        }

        [Test]
        public void MixedShieldAndHealthHitReportsBothActualAmounts()
        {
            var b = new DamageNumberBuffer();
            var mixed = new DamageOutcome(new DamageResolution(100f, 1f, 100f, true, DamageType.Magic),
                7f, false, false, default, shieldAbsorbed: 3f);
            Assert.IsTrue(b.Add(1, Vector3.zero, mixed, 0f));
            Assert.AreEqual("CRIT 7 AP", DamageNumberBuffer.Format(b.At(0)));
            Assert.AreEqual("3 보호막", DamageNumberBuffer.Format(b.At(1)));
            Assert.AreEqual(2, b.ActiveCount);
        }

        [Test]
        public void HealingMergesSeparatelyAndNeverCancelsDamage()
        {
            var b = new DamageNumberBuffer();
            Assert.IsFalse(b.AddHealing(1, Vector3.zero, 0f, 0f));
            Assert.IsFalse(b.AddHealing(1, Vector3.zero, float.PositiveInfinity, 0f));
            b.Add(1, Vector3.zero, Hit(4f), 0f);
            b.AddHealing(1, Vector3.zero, 2f, 0f);
            b.AddHealing(1, Vector3.one, 1.5f, 0.1f);
            Assert.AreEqual("4 AD", DamageNumberBuffer.Format(b.At(0)));
            Assert.AreEqual("+3.5 HP x2", DamageNumberBuffer.Format(b.At(1)));
            Assert.AreEqual(2, b.ActiveCount);
        }

        [Test]
        public void MergeWindowIsFixedAndSlotsExpire()
        {
            var b = new DamageNumberBuffer();
            b.Add(1, Vector3.zero, Hit(1f), 0f);
            b.Add(1, Vector3.zero, Hit(1f), 0.1f);
            b.Add(1, Vector3.zero, Hit(1f), 0.2f);
            Assert.AreEqual(2, b.At(0).Hits);
            Assert.AreEqual(1, b.At(1).Hits);
            b.Expire(0.81f);
            Assert.IsFalse(b.At(0).Active);
            Assert.IsTrue(b.At(1).Active);
            b.Clear();
            Assert.IsFalse(b.At(1).Active);
        }

        [Test]
        public void ActiveCountTracksMergeExpiryReplacementAndClear()
        {
            var b = new DamageNumberBuffer();
            Assert.AreEqual(0, b.ActiveCount);
            b.Add(1, Vector3.zero, Hit(1), 0f);
            b.Add(1, Vector3.zero, Hit(2), 0.1f);
            Assert.AreEqual(1, b.ActiveCount);
            b.Add(2, Vector3.zero, Hit(1), 0.81f); // replace expired slot without increment
            Assert.AreEqual(1, b.ActiveCount);
            for (int i = 0; i < DamageNumberBuffer.Capacity + 3; i++)
                b.Add(i + 10, Vector3.zero, Hit(1), 0.82f);
            Assert.AreEqual(DamageNumberBuffer.Capacity, b.ActiveCount);
            b.Expire(2f);
            Assert.AreEqual(0, b.ActiveCount);
            b.Add(3, Vector3.zero, Hit(1), 2f);
            b.Clear();
            b.Clear();
            Assert.AreEqual(0, b.ActiveCount);
            Assert.IsFalse(b.At(0).Active);
        }

        [Test]
        public void CapacityReplacesOldestWithoutGrowing()
        {
            var b = new DamageNumberBuffer();
            for (int i = 0; i < DamageNumberBuffer.Capacity; i++)
                b.Add(i + 1, Vector3.zero, Hit(1f), i * 0.001f);
            b.Add(999, Vector3.zero, Hit(1f), 0.1f);
            Assert.AreEqual(999, b.At(0).ActorId);
            Assert.AreEqual(2, b.At(1).ActorId);
        }
    }
}
