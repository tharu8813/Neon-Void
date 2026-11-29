using NeonVoid.Presentation;
using NeonVoid.Progression.Save;
using NUnit.Framework;

namespace NeonVoid.Tests
{
    public sealed class GraphicsSettingsTests
    {
        [TearDown] public void Reset() => PresentationOptions.Apply(new GraphicsOptions());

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
