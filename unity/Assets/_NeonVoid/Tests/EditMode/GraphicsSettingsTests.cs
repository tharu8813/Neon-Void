using NeonVoid.Combat.AI;
using NeonVoid.Missions;
using NeonVoid.Presentation;
using NeonVoid.Progression.Save;
using NeonVoid.UI;
using UnityEngine.UIElements;
using NUnit.Framework;
using UnityEngine;

namespace NeonVoid.Tests
{
    public sealed class GraphicsSettingsTests
    {
        [TearDown] public void Reset() => PresentationOptions.Apply(new GraphicsOptions());

        [Test]
        public void DisplayConfirmationUsesAnImmutablePreviewAndRejectsExpiredClicks()
        {
            var files=new FakeSaveFileSystem();
            var global=new GlobalSettingsStore(files,GlobalSettingsLayout.Under("C:/nv-display-confirm"));
            double now=10;
            var panel=new GraphicsSettingsPanel(()=>now);
            panel.Initialize(global);
            panel.Open(new VisualElement());
            var store=global.GraphicsStore();
            var requested=new GraphicsOptions {displayMode=1,resolution=2,largeText=true};
            Assert.IsTrue(panel.TryApply(requested));
            Assert.IsTrue(panel.Pending);
            Assert.IsTrue(PresentationOptions.LargeText);
            Assert.IsFalse(files.Exists(store.Path));
            requested.largeText=false;
            requested.resolution=4;
            now+=GraphicsSettingsPanel.ConfirmSeconds;
            Assert.IsFalse(panel.Confirm(),"deadline cannot be bypassed before Tick");
            Assert.IsFalse(panel.Pending);
            Assert.IsFalse(PresentationOptions.LargeText);
            Assert.IsFalse(files.Exists(store.Path));

            requested.largeText=true;
            requested.resolution=2;
            Assert.IsTrue(panel.TryApply(requested));
            requested.largeText=false;
            requested.resolution=4;
            now+=GraphicsSettingsPanel.ConfirmSeconds-0.01;
            Assert.IsTrue(panel.Confirm());
            Assert.IsTrue(store.Open());
            Assert.AreEqual(2,store.Current.resolution);
            Assert.IsTrue(store.Current.largeText);
            Assert.IsFalse(panel.Confirm());
            panel.Close();
        }

        [Test]
        public void DisplayPreviewRollsBackOnTimeoutRootReplacementCloseAndSaveFailure()
        {
            var files=new FakeSaveFileSystem();
            var global=new GlobalSettingsStore(files,GlobalSettingsLayout.Under("C:/nv-display-rollback"));
            double now=0;
            var panel=new GraphicsSettingsPanel(()=>now);
            panel.Initialize(global);
            var root=new VisualElement();
            panel.Open(root);
            Assert.IsTrue(panel.TryApply(new GraphicsOptions {highContrast=true}));
            var store=global.GraphicsStore();
            string original=files.ReadAllText(store.Path);
            var trial=new GraphicsOptions {displayMode=1,resolution=3,reducedMotion=true};
            Assert.IsTrue(panel.TryApply(trial));
            now+=GraphicsSettingsPanel.ConfirmSeconds;
            panel.Tick();
            Assert.IsFalse(panel.Pending);
            Assert.IsFalse(PresentationOptions.ReducedMotion);
            Assert.IsTrue(PresentationOptions.HighContrast);

            Assert.IsTrue(panel.TryApply(trial));
            var replacement=new VisualElement();
            panel.Open(replacement);
            Assert.AreEqual(0,root.childCount);
            Assert.IsFalse(panel.Pending);
            Assert.IsFalse(panel.Confirm());
            Assert.IsTrue(PresentationOptions.HighContrast);
            Assert.IsTrue(panel.TryApply(trial));
            panel.Close();
            Assert.AreEqual(0,replacement.childCount);
            Assert.IsFalse(panel.Pending);
            Assert.IsFalse(panel.TryApply(trial));
            Assert.IsFalse(PresentationOptions.ReducedMotion);

            panel.Open(replacement);
            Assert.IsTrue(panel.TryApply(trial));
            files.ReplaceFails=true;
            Assert.IsFalse(panel.Confirm());
            Assert.IsFalse(panel.Pending);
            Assert.IsTrue(PresentationOptions.HighContrast);
            Assert.IsFalse(PresentationOptions.ReducedMotion);
            Assert.AreEqual(original,files.ReadAllText(store.Path));
            files.ReplaceFails=false;
            panel.Close();
        }

        [Test]
        public void SettingsRoundTripIndependentlyAndInvalidValuesAreRejected()
        {
            var files=new FakeSaveFileSystem();
            var store=new GraphicsSettingsStore(files,"C:/nv-graphics-test");
            Assert.IsTrue(store.Open());
            var value=new GraphicsOptions {displayMode=2,resolution=3,fps=144,vsync=false,
                quality=0,effects=1,damageNumbers=false,reducedMotion=true};
            Assert.IsTrue(store.Save(value,out string why),why);
            var reopened=new GraphicsSettingsStore(files,"C:/nv-graphics-test");
            Assert.IsTrue(reopened.Open());
            Assert.AreEqual(144,reopened.Current.fps);
            Assert.IsFalse(reopened.Current.damageNumbers);
            Assert.IsTrue(reopened.Current.reducedMotion);
            Assert.AreEqual(3,reopened.Current.resolution);
            value.fps=123;
            Assert.IsFalse(store.Save(value,out _));
            Assert.AreEqual(144,store.Current.fps);
            Assert.IsFalse(files.Exists("C:/nv-graphics-test/global-settings.json"));
        }

        [Test]
        public void FailedReplacementOrTornWritePreservesCommittedSettingsAndOtherBuses()
        {
            var files=new FakeSaveFileSystem();
            var global=new GlobalSettingsStore(files,GlobalSettingsLayout.Under("C:/nv-graphics-test"));
            global.Open();
            Assert.IsTrue(global.Save(out _));
            string keysAndAudio=files.ReadAllText(global.Layout.Path);
            var store=global.GraphicsStore();
            Assert.IsTrue(store.Save(new GraphicsOptions {fps=120},out _));
            string original=files.ReadAllText(store.Path);
            files.ReplaceFails=true;
            Assert.IsFalse(store.Save(new GraphicsOptions {fps=30},out _));
            files.ReplaceFails=false;
            files.TearWrites=true;
            Assert.IsFalse(store.Save(new GraphicsOptions {fps=144},out _));
            Assert.AreEqual(original,files.ReadAllText(store.Path));
            Assert.AreEqual(keysAndAudio,files.ReadAllText(global.Layout.Path));
            Assert.AreEqual(120,store.Current.fps);
            Assert.IsFalse(files.Exists(store.Path+".tmp"));
        }

        [Test]
        public void CorruptionIsNotRewrittenOnOpen()
        {
            var files=new FakeSaveFileSystem();
            var store=new GraphicsSettingsStore(files,"C:/nv-graphics-test");
            files.WriteAllText(store.Path,"broken");
            Assert.IsFalse(store.Open());
            Assert.AreEqual("broken",files.ReadAllText(store.Path));
            Assert.IsTrue(store.Current.Valid);
        }

        [Test]
        public void LowEffectsAreBoundedAndIndependentOfDamageNumbers()
        {
            var value=new GraphicsOptions {quality=0,effects=0,reducedMotion=true,damageNumbers=true};
            PresentationOptions.Apply(value);
            Assert.AreEqual(8,PresentationOptions.BurstLimit);
            Assert.IsFalse(PresentationOptions.Landmarks);
            Assert.IsFalse(PresentationOptions.Trails);
            Assert.IsFalse(PresentationOptions.HitRings);
            Assert.IsTrue(PresentationOptions.DamageNumbers);
            value.effects=2;
            Assert.AreEqual(8,PresentationOptions.BurstLimit,"application must copy the draft");
            PresentationOptions.Apply(value);
            Assert.AreEqual(8,PresentationOptions.BurstLimit);
            Assert.IsFalse(PresentationOptions.Trails);
            value.reducedMotion=false;
            PresentationOptions.Apply(value);
            Assert.AreEqual(24,PresentationOptions.BurstLimit);
            Assert.IsTrue(PresentationOptions.HitRings);
        }

        [Test]
        public void VerifiedVersionOneReadsWithoutRewritingAndExplicitApplyPersistsNewOptions()
        {
            var files = new FakeSaveFileSystem();
            var store = new GraphicsSettingsStore(files, "C:/nv-graphics-test");
            const string canonical = "{\"schema\":1,\"displayMode\":0,\"resolution\":0,\"fps\":144,\"vsync\":false,\"quality\":2,\"effects\":1,\"damageNumbers\":true,\"reducedMotion\":true,\"checksum\":\"\"}";
            string checksum = SaveChecksum.Of(canonical);
            string original = canonical.Replace("\"checksum\":\"\"", "\"checksum\":\"" + checksum + "\"");
            files.WriteAllText(store.Path, original);
            Assert.IsTrue(store.Open(), store.Detail);
            Assert.AreEqual(2, store.Current.schema);
            Assert.AreEqual(144, store.Current.fps);
            Assert.IsTrue(store.Current.reducedMotion);
            Assert.IsFalse(store.Current.largeText);
            Assert.IsFalse(store.Current.highContrast);
            Assert.AreEqual(original, files.ReadAllText(store.Path));
            Assert.IsNull(GraphicsSettingsStore.Parse(original.Replace("144", "120")));
            var next = store.Current.Copy();
            next.largeText = true;
            next.highContrast = true;
            Assert.IsTrue(store.Save(next, out string why), why);
            var reopened = new GraphicsSettingsStore(files, "C:/nv-graphics-test");
            Assert.IsTrue(reopened.Open());
            Assert.IsTrue(reopened.Current.largeText);
            Assert.IsTrue(reopened.Current.highContrast);
            Assert.AreEqual(144, reopened.Current.fps);
        }

        [Test]
        public void AccessibilityChangesCopyAndReducedMotionKeepsDamageTextAvailable()
        {
            var options = new GraphicsOptions {largeText=true,highContrast=true,reducedMotion=true};
            PresentationOptions.Apply(options);
            options.largeText = false;
            Assert.IsTrue(PresentationOptions.LargeText);
            Assert.IsTrue(PresentationOptions.HighContrast);
            Assert.AreEqual(0f, PresentationOptions.DamageNumberRise);
            Assert.IsFalse(PresentationOptions.HitRings);
            Assert.AreEqual(8, PresentationOptions.BurstLimit);
            Assert.IsTrue(PresentationOptions.DamageNumbers);
            PresentationOptions.Apply(new GraphicsOptions());
            Assert.IsFalse(PresentationOptions.LargeText);
            Assert.IsFalse(PresentationOptions.HighContrast);
            Assert.AreEqual(40f, PresentationOptions.DamageNumberRise);
        }

        [Test]
        public void WarningGeometryUsesFullSingleShotRangeAndEveryGpuFanDirection()
        {
            var host = new GameObject("Warning geometry fixture");
            try
            {
                var line = host.AddComponent<LineRenderer>();
                Vector3 at = new Vector3(3f, 0.1f, 4f);
                Vector3 forward = Vector3.right;
                var single = EnemyArchetypeCatalog.Ranged();
                EnemyCombatFeedback.WriteWarning(line, at, forward, 0.7f, single, false, 0f, false);
                Assert.AreEqual(5, line.positionCount);
                Assert.AreEqual(at, line.GetPosition(0));
                Assert.Less(Vector3.Distance(at + forward * single.Brain.AttackRange, line.GetPosition(1)), 0.001f);
                Assert.AreEqual(line.GetPosition(1), line.GetPosition(3));

                for (int stage = 0; stage <= 2; stage += 2)
                {
                    var fan = EnemyArchetypeCatalog.ForHardware(HardwareId.Gpu, EnemyArchetypeId.Ranged, stage);
                    EnemyCombatFeedback.WriteWarning(line, at, forward, 0.7f, fan, false, 0.5f, false);
                    Assert.AreEqual(fan.EffectiveProjectileCount * 2 + 1, line.positionCount);
                    for (int i = 0; i < fan.EffectiveProjectileCount; i++)
                    {
                        Vector3 expected = at + Quaternion.Euler(0f, fan.ProjectileAngleAt(i), 0f) *
                            forward * fan.Brain.AttackRange;
                        Assert.Less(Vector3.Distance(expected, line.GetPosition(i * 2 + 1)), 0.001f);
                        Assert.AreEqual(at, line.GetPosition(i * 2 + 2));
                    }
                }
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void WarningContactArcAndChargeChevronRetainTheirShapeInHighContrast()
        {
            var host = new GameObject("Warning contrast fixture");
            try
            {
                var line = host.AddComponent<LineRenderer>();
                Vector3 at = Vector3.zero;
                Vector3 forward = Vector3.forward;
                var guardian = EnemyArchetypeCatalog.ForHardware(HardwareId.Hdd, EnemyArchetypeId.Guardian, 0);
                EnemyCombatFeedback.WriteWarning(line, at, forward, 0.7f, guardian, false, 0f, false);
                Assert.AreEqual(19, line.positionCount);
                Assert.AreEqual(at, line.GetPosition(0));
                Assert.AreEqual(at, line.GetPosition(18));
                Vector3 left = Quaternion.Euler(0f, -guardian.EffectiveContactHalfAngle, 0f) *
                    forward * guardian.Brain.AttackRange;
                Assert.Less(Vector3.Distance(left, line.GetPosition(1)), 0.001f);
                float width = line.widthMultiplier;
                EnemyCombatFeedback.WriteWarning(line, at, forward, 0.7f, guardian, false, 0f, true);
                Assert.Greater(line.widthMultiplier, width);
                Assert.AreEqual(1f, line.startColor.a, 0.001f);
                Assert.Less(Vector3.Distance(left, line.GetPosition(1)), 0.001f);
                float highStart = line.widthMultiplier;
                EnemyCombatFeedback.WriteWarning(line, at, forward, 0.7f, guardian, false, 1f, true);
                Assert.Greater(line.widthMultiplier, highStart);

                var charger = EnemyArchetypeCatalog.Charger();
                EnemyCombatFeedback.WriteWarning(line, at, forward, 0.7f, charger, true, 0.5f, true);
                Assert.AreEqual(3, line.positionCount);
                Vector3 middle = (line.GetPosition(0) + line.GetPosition(2)) * 0.5f;
                Assert.Greater(Vector3.Dot((line.GetPosition(1) - middle).normalized, forward), 0.99f);
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void DisplayOptionsRejectInconsistentModeAndRetainCurrentSize()
        {
            var value=new GraphicsOptions {resolution=1};
            Assert.IsFalse(value.Valid);
            value.displayMode=1;
            Assert.IsTrue(value.Valid);
            Assert.AreEqual(1280,GraphicsOptions.Size(1,1920,1080).x);
            Assert.AreEqual(900,GraphicsOptions.Size(0,1600,900).y);
        }
    }
}
