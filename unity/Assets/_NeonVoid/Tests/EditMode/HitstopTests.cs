using NeonVoid.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace NeonVoid.Tests
{
    /// <summary>
    /// The Python hitstop: it slows the clock, and it must always give the clock back -
    /// a timeScale left at 0.16 would be a game stuck in slow motion.
    /// </summary>
    public sealed class HitstopTests
    {
        private GameObject _host;
        private Hitstop _hitstop;

        [SetUp]
        public void SetUp()
        {
            Time.timeScale = 1f;
            PresentationOptions.Apply(new GraphicsOptions());
            _host = new GameObject("hitstop");
            _hitstop = _host.AddComponent<Hitstop>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_host);
            Time.timeScale = 1f;
            PresentationOptions.Apply(new GraphicsOptions());
        }

        [Test]
        public void AKillSlowsTheClockToThePythonScale()
        {
            _hitstop.Request(Hitstop.EnemyKilled);
            Assert.That(_hitstop.Active, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(0.16f).Within(1e-4f));
        }

        [Test]
        public void CancellingGivesTheClockBack()
        {
            _hitstop.Request(Hitstop.BossKilled);
            _hitstop.Cancel(); // what OnDisable calls
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(_hitstop.Active, Is.False);
        }

        [Test]
        public void ReducedMotionLeavesTheClockAlone()
        {
            PresentationOptions.Apply(new GraphicsOptions { reducedMotion = true });
            _hitstop.Request(Hitstop.BossKilled);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }

        [Test]
        public void ZeroOrNaNIsIgnored()
        {
            _hitstop.Request(0f);
            _hitstop.Request(float.NaN);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }
    }
}
