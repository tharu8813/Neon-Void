using System;
using System.Collections;
using System.IO;
using NeonVoid.Combat;
using NeonVoid.Player;
using NeonVoid.Presentation;
using NeonVoid.Progression.Save;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace NeonVoid.Tests.PlayModeTests
{
    /// <summary>
    /// Sound in a running scene: the pool, the volumes, and the one cue that must always land.
    /// <para>
    /// [초안] docs/05 section 6 asks for 동시 발음 제한과 오디오 풀 검증 and for the four
    /// volumes to be separate and remembered. The rules are tested without Unity in
    /// <c>AudioMixTests</c>; what needs a scene is that they reach real AudioSources and a real
    /// settings file.
    /// </para>
    /// </summary>
    public sealed class GameAudioPlayModeTests
    {
        private string _root;
        private PrototypeArena _arena;
        private GameObject _audioObject;
        private GameObject _bindingObject;
        private InputActionAsset _asset;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "neonvoid-audio-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown()
        {
            if (_audioObject != null)
                UnityEngine.Object.Destroy(_audioObject);
            if (_bindingObject != null)
                UnityEngine.Object.Destroy(_bindingObject);
            if (_asset != null)
                UnityEngine.Object.Destroy(_asset);

            _audioObject = null;
            _bindingObject = null;
            _asset = null;

            _arena?.Dispose();
            _arena = null;

            if (_root != null && Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }

        /// <summary>
        /// A binding director over a throwaway settings file, because that is where 음량 is
        /// kept. docs/04 section 4 fails a test that reaches the player's own.
        /// </summary>
        private InputBindingDirector Settings()
        {
            _asset = ScriptableObject.CreateInstance<InputActionAsset>();
            InputActionMap map = _asset.AddActionMap(KeyBindings.MapName);
            map.AddAction("Dash", InputActionType.Button, "<Keyboard>/space");

            var store = new GlobalSettingsStore(
                new DiskSaveFileSystem(), GlobalSettingsLayout.Under(_root));
            store.Open();

            _bindingObject = new GameObject("Input Binding Director");
            _bindingObject.SetActive(false);
            var director = _bindingObject.AddComponent<InputBindingDirector>();
            director.Configure(_asset);
            director.UseSettings(store);
            _bindingObject.SetActive(true);
            return director;
        }

        private GameAudio Audio(InputBindingDirector settings, CombatActor vaccine)
        {
            _audioObject = new GameObject("Game Audio");
            _audioObject.SetActive(false);
            var audio = _audioObject.AddComponent<GameAudio>();
            audio.Configure(settings, vaccine);
            _audioObject.SetActive(true);
            return audio;
        }

        // --- the pool -----------------------------------------------------------------------

        [UnityTest]
        public IEnumerator ThePoolIsBuiltOnceAndDoesNotGrow()
        {
            GameAudio audio = Audio(Settings(), null);
            int voices = audio.Voices;

            Assert.Greater(voices, 0);

            for (int i = 0; i < 200; ++i)
                audio.Play(AudioCue.UiClick);

            yield return null;

            Assert.AreEqual(voices, audio.Voices, "the pool grew under load");
            Assert.AreEqual(voices, _audioObject.transform.childCount, "a source escaped the pool");
        }

        [UnityTest]
        public IEnumerator OneCueFiredEveryFrameIsNotPlayedEveryFrame()
        {
            // 동시 발음 제한. A hundred copies of one click is a buzz, not a loud click.
            GameAudio audio = Audio(Settings(), null);

            for (int i = 0; i < 50; ++i)
                audio.Play(AudioCue.Hit);

            yield return null;

            Assert.AreEqual(50, audio.Requested);
            Assert.AreEqual(1, audio.Played, "the interval let a cue through more than once in a tick");
        }

        [UnityTest]
        public IEnumerator AmbienceSwitchesWithoutAllocatingAnotherSourceAndObeysVolume()
        {
            _audioObject=new GameObject("Ambience fixture");
            using(var ambience=new HardwareAmbience(_audioObject))
            {
                ambience.Update(AmbientZone.Cpu,1f,HardwareAmbience.FadeSeconds);
                ambience.Update(AmbientZone.Cpu,1f,HardwareAmbience.FadeSeconds);
                var source=_audioObject.GetComponentInChildren<AudioSource>();
                Assert.AreEqual(AmbientZone.Cpu,ambience.Current);
                Assert.IsTrue(source.loop);
                Assert.AreEqual(HardwareAmbience.Gain,source.volume,0.0001f);
                var cpu=source.clip;
                ambience.SetVolume(0f);
                Assert.AreEqual(0f,source.volume);
                ambience.Update(AmbientZone.Gpu,1f,HardwareAmbience.FadeSeconds*0.5f);
                Assert.AreEqual(AmbientZone.Cpu,ambience.Current);
                ambience.Update(AmbientZone.Gpu,1f,HardwareAmbience.FadeSeconds);
                Assert.AreEqual(AmbientZone.Gpu,ambience.Current);
                Assert.AreNotSame(cpu,source.clip);
                Assert.AreEqual(0f,source.volume);
                ambience.Update(AmbientZone.Gpu,1f,HardwareAmbience.FadeSeconds);
                Assert.AreEqual(HardwareAmbience.Gain,source.volume,0.0001f);
                ambience.Update(AmbientZone.Cpu,1f,HardwareAmbience.FadeSeconds);
                Assert.AreSame(cpu,source.clip);
                Assert.AreEqual(1,_audioObject.GetComponentsInChildren<AudioSource>().Length);
                ambience.Stop();
                Assert.AreEqual(AmbientZone.Silent,ambience.Current);
                Assert.IsFalse(source.isPlaying);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ExistingVoicesRespondImmediatelyToMixAndDisable()
        {
            GameAudio audio=Audio(Settings(),null);
            var claim=audio.Play(AudioCue.UiConfirm);
            Assert.IsTrue(claim.Ok);
            var source=_audioObject.transform.GetChild(claim.Voice).GetComponent<AudioSource>();
            Assert.Greater(source.volume,0f);
            audio.ApplyMix(audio.Mix.WithMuted(AudioBus.Ui,true));
            Assert.AreEqual(0f,source.volume);
            audio.ApplyMix(audio.Mix.WithMuted(AudioBus.Ui,false));
            Assert.Greater(source.volume,0f);
            audio.enabled=false;
            Assert.IsFalse(source.isPlaying);
            Assert.IsFalse(audio.Play(AudioCue.UiConfirm).Ok);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ActualLandedHitsUseTheNewFeedbackWithoutGrowingThePool()
        {
            _arena=PrototypeArena.Build();
            GameAudio audio=Audio(Settings(),_arena.Player);
            yield return _arena.Tick(1);
            int before=audio.Played;
            _arena.Player.NotifyHitLanded(new HitReport(_arena.Player.ActorId,999,
                HitOrigin.Projectile,DamageType.Physical,healthRemoved:2f,isCritical:true));
            Assert.AreEqual(before+1,audio.Played);
            var source=_audioObject.transform.GetChild(audio.LastClaim.Voice).GetComponent<AudioSource>();
            StringAssert.Contains("CriticalHit",source.clip.name);
            _arena.Player.NotifyHitLanded(new HitReport(_arena.Player.ActorId,999,
                HitOrigin.Projectile,DamageType.Physical,healthRemoved:0f));
            Assert.AreEqual(before+1,audio.Played);
            // Count the voice pool only: the hardware ambience adds its own music source as a
            // child, which is not a voice and was what made this read 17.
            int voices=0;
            foreach(Transform child in _audioObject.transform)
                if(child.name.StartsWith("Voice ")) voices++;
            Assert.AreEqual(audio.Voices,voices,"a landed hit grew the voice pool");
            var sources = _audioObject.GetComponentsInChildren<AudioSource>(true);
            Assert.AreEqual(audio.Voices + 1, sources.Length);
            int ambienceSources = 0;
            foreach (var voice in sources)
                if (voice.loop) ambienceSources++;
            Assert.AreEqual(1, ambienceSources, "only hardware ambience may loop");
        }

        // --- the volumes --------------------------------------------------------------------

        [UnityTest]
        public IEnumerator AMutedBusClaimsNoVoiceAtAll()
        {
            // Silent has to mean "did not play", not "played at zero": a muted bus that still
            // took voices would starve one that is audible.
            GameAudio audio = Audio(Settings(), null);
            audio.ApplyMix(audio.Mix.WithMuted(AudioBus.Ui, true));

            audio.Play(AudioCue.UiClick);
            yield return null;

            Assert.AreEqual(0, audio.Played);
            Assert.IsFalse(audio.LastClaim.Ok);

            // And the bus that is not muted still sounds.
            Assert.IsTrue(audio.Play(AudioCue.PlayerHurt).Ok);
        }

        [UnityTest]
        public IEnumerator MutingMasterSilencesEveryBus()
        {
            GameAudio audio = Audio(Settings(), null);
            audio.ApplyMix(audio.Mix.WithMuted(AudioBus.Master, true));

            audio.Play(AudioCue.UiClick);
            audio.Play(AudioCue.PlayerHurt);
            audio.Play(AudioCue.BossWarning);
            yield return null;

            Assert.AreEqual(0, audio.Played);
        }

        [UnityTest]
        public IEnumerator AVolumeIsWrittenDownAndComesBack()
        {
            // [초안] docs/05 section 6: 음소거 저장/복구, and the volumes with it.
            InputBindingDirector settings = Settings();
            GameAudio audio = Audio(settings, null);

            Assert.IsTrue(
                audio.SetMix(
                    audio.Mix.WithPercent(AudioBus.Effects, 20).WithMuted(AudioBus.Music, true),
                    out string detail),
                detail);
            yield return null;

            var reopened = new GlobalSettingsStore(
                new DiskSaveFileSystem(), GlobalSettingsLayout.Under(_root));
            Assert.AreEqual(GlobalSettingsVerdict.Loaded, reopened.Open());

            AudioMix back = reopened.Document.Mix();
            Assert.AreEqual(20, back.PercentOf(AudioBus.Effects));
            Assert.IsTrue(back.MusicMuted);
            Assert.IsFalse(back.EffectsMuted);
        }

        [UnityTest]
        public IEnumerator DraggingASliderDoesNotWriteAFilePerStep()
        {
            // ApplyMix is what a slider sends; a file transaction per step would be a hundred
            // for one drag.
            InputBindingDirector settings = Settings();
            GameAudio audio = Audio(settings, null);

            Assert.IsTrue(audio.SetMix(audio.Mix.WithPercent(AudioBus.Ui, 50), out string detail), detail);
            int revision = settings.Settings.Document.revision;

            for (int percent = 50; percent >= 0; --percent)
                audio.ApplyMix(audio.Mix.WithPercent(AudioBus.Ui, percent));

            yield return null;
            Assert.AreEqual(revision, settings.Settings.Document.revision, "a drag wrote the file");

            Assert.IsTrue(audio.PersistMix(out detail), detail);
            Assert.AreEqual(revision + 1, settings.Settings.Document.revision);
            Assert.AreEqual(0, settings.Settings.Document.Mix().PercentOf(AudioBus.Ui));
        }

        [UnityTest]
        public IEnumerator FailedAudioSaveRemainsRetryableWithoutChangingCommittedDocument()
        {
            InputBindingDirector settings = Settings();
            GameAudio audio = Audio(settings, null);
            Assert.IsTrue(audio.SetMix(audio.Mix.WithPercent(AudioBus.Ui, 50), out string detail), detail);
            var store = settings.Settings;
            int revision = store.Document.revision;

            // A directory at the temp filename prevents writing, without touching any real player files.
            Directory.CreateDirectory(store.Layout.TempPath);
            try
            {
                audio.ApplyMix(audio.Mix.WithPercent(AudioBus.Ui, 17));
                Assert.IsFalse(audio.PersistMix(out detail));
                Assert.IsNotEmpty(detail);
                Assert.AreEqual(17, audio.Mix.PercentOf(AudioBus.Ui), "live preview remains audible");
                Assert.AreEqual(50, store.Document.Mix().PercentOf(AudioBus.Ui));
                Assert.AreEqual(revision, store.Document.revision);
            }
            finally { Directory.Delete(store.Layout.TempPath); }
            Assert.IsTrue(audio.PersistMix(out detail), detail);
            Assert.AreEqual(revision + 1, store.Document.revision);
            var reopened = new GlobalSettingsStore(new DiskSaveFileSystem(), store.Layout);
            Assert.AreEqual(GlobalSettingsVerdict.Loaded, reopened.Open());
            Assert.AreEqual(17, reopened.Document.Mix().PercentOf(AudioBus.Ui));
            yield return null;
        }

        [UnityTest]
        public IEnumerator PersistingAnUnchangedMixWritesNothing()
        {
            InputBindingDirector settings = Settings();
            GameAudio audio = Audio(settings, null);

            int revision = settings.Settings.Document.revision;
            Assert.IsTrue(audio.PersistMix(out string detail), detail);

            Assert.AreEqual(revision, settings.Settings.Document.revision, "closing 설정 bumped the file");
            yield return null;
        }

        [UnityTest]
        public IEnumerator TheVolumeFromTheFileIsInForceBeforeAnythingPlays()
        {
            InputBindingDirector settings = Settings();
            settings.Settings.Document.SetMix(AudioMix.Default.WithPercent(AudioBus.Effects, 7));
            settings.Settings.Save(out _);

            GameAudio audio = Audio(settings, null);
            yield return null;

            Assert.AreEqual(7, audio.Mix.PercentOf(AudioBus.Effects));
        }

        // --- it reads results, it does not make them -----------------------------------------

        [UnityTest]
        public IEnumerator BeingHitSoundsAndTheSoundChangesNothing()
        {
            // docs/05 section 5 forbids the effects layer from touching HP or rewards. The
            // audio subscribes to a resolved outcome and plays it.
            _arena = PrototypeArena.Build();
            GameAudio audio = Audio(Settings(), _arena.Player);
            yield return _arena.Tick(1);

            float healthBefore = _arena.Player.Health.Current;
            int playedBefore = audio.Played;

            _arena.Player.ReceiveDamage(
                new DamageRequest { Flat = 10f, Type = DamageType.True }, CombatStats.StartingVaccine());
            yield return _arena.Tick(1);

            Assert.AreEqual(playedBefore + 1, audio.Played, "being hit made no sound");
            Assert.AreEqual(
                healthBefore - 10f, _arena.Player.Health.Current, 0.001f,
                "the audio layer changed the damage");
        }

        [UnityTest]
        public IEnumerator PlayerShieldImpactAndMixedDamageSelectDifferentCues()
        {
            _arena = PrototypeArena.Build();
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            GameAudio audio = Audio(Settings(), _arena.Player);
            yield return _arena.Tick(1);
            int before = audio.Played;
            float hp = _arena.Player.Health.Current;
            _arena.Player.Shields.Grant("audio-shield", 5f, _arena.Runner.TickIndex, 120);
            var hit = new DamageRequest { Flat = 3f, Type = DamageType.True };
            DamageOutcome absorbed = _arena.Player.ReceiveDamage(hit, CombatStats.StartingVaccine());
            Assert.AreEqual(0f, absorbed.HealthRemoved);
            Assert.AreEqual(hp, _arena.Player.Health.Current);
            Assert.AreEqual(before + 1, audio.Played);
            var shieldVoice = _audioObject.transform.GetChild(audio.LastClaim.Voice).GetComponent<AudioSource>();
            StringAssert.Contains("ShieldImpact", shieldVoice.clip.name);

            DamageOutcome mixed = _arena.Player.ReceiveDamage(hit, CombatStats.StartingVaccine());
            Assert.AreEqual(2f, mixed.ShieldAbsorbed, 0.001f);
            Assert.AreEqual(1f, mixed.HealthRemoved, 0.001f);
            Assert.AreEqual(before + 2, audio.Played);
            var hurtVoice = _audioObject.transform.GetChild(audio.LastClaim.Voice).GetComponent<AudioSource>();
            StringAssert.Contains("PlayerHurt", hurtVoice.clip.name);
            Assert.AreEqual(hp - 1f, _arena.Player.Health.Current, 0.001f);

            audio.ApplyMix(audio.Mix.WithMuted(AudioBus.Effects, true));
            _arena.Player.Shields.Grant("muted-shield", 5f, _arena.Runner.TickIndex, 120);
            _arena.Player.ReceiveDamage(hit, CombatStats.StartingVaccine());
            Assert.AreEqual(before + 2, audio.Played);
            Assert.IsFalse(audio.LastClaim.Ok);
        }

        [UnityTest]
        public IEnumerator OutgoingImpactTypesUseDistinctClipsWithinExistingPool()
        {
            _arena = PrototypeArena.Build();
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            GameAudio audio = Audio(Settings(), _arena.Player);
            yield return _arena.Tick(1);
            int before = audio.Played;
            int voices = audio.Voices;
            var types = new[] { DamageType.Physical, DamageType.Magic, DamageType.True };
            var names = new[] { "Prototype_Hit", "Prototype_MagicHit", "Prototype_TrueHit" };
            for (int i = 0; i < types.Length; i++)
            {
                _arena.Player.NotifyHitLanded(new HitReport(_arena.Player.ActorId, 999,
                    HitOrigin.Projectile, types[i], healthRemoved: 1f));
                Assert.IsTrue(audio.LastClaim.Ok);
                var source = _audioObject.transform.GetChild(audio.LastClaim.Voice).GetComponent<AudioSource>();
                Assert.AreEqual(names[i], source.clip.name);
            }
            Assert.AreEqual(before + 3, audio.Played);
            Assert.AreEqual(voices, audio.Voices);
            _arena.Player.NotifyHitLanded(new HitReport(_arena.Player.ActorId, 999,
                HitOrigin.Projectile, DamageType.Magic, healthRemoved: 1f));
            Assert.AreEqual(before + 3, audio.Played, "same-cue limiter must still apply");
        }

        [UnityTest]
        public IEnumerator HostileDefeatsUseDistinctAudioAndBoundedWorldRings()
        {
            _arena = PrototypeArena.Build(new Vector3(12f, 0.7f, 0f), new Vector3(16f, 0.7f, 0f),
                new Vector3(20f, 0.7f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            GameAudio audio = Audio(Settings(), _arena.Player);
            var feedbackHost = _arena.Track(new GameObject("Defeat feedback fixture"));
            feedbackHost.SetActive(false);
            var feedback = feedbackHost.AddComponent<ScreenShakeFeedback>();
            feedback.Configure(null, _arena.Player);
            feedbackHost.SetActive(true);
            var enemy = _arena.Enemies[0];
            var boss = _arena.Enemies[1];
            var ally = _arena.Enemies[2];
            boss.gameObject.AddComponent<NeonVoid.Combat.AI.AreaBossBrain>().enabled = false;
            ally.Configure(PrototypeArena.PlayerTeam, PrototypeArena.EnemyStats());
            yield return _arena.Tick(1);

            var hit = new DamageRequest { Flat = 1f, Type = DamageType.True };
            int before = audio.Requested;
            enemy.ReceiveDamage(hit, _arena.Player.Stats);
            Assert.AreEqual(before, audio.Requested);
            Assert.IsNull(_arena.Player.GetComponent<CombatBurstVisual>());

            hit.Flat = 100000f;
            enemy.ReceiveDamage(hit, _arena.Player.Stats);
            Assert.AreEqual(before + 1, audio.Requested);
            Assert.IsTrue(audio.LastClaim.Ok);
            Assert.AreEqual("Prototype_EnemyDefeat", _audioObject.transform.GetChild(audio.LastClaim.Voice)
                .GetComponent<AudioSource>().clip.name);
            var pool = _arena.Player.GetComponent<CombatBurstVisual>();
            Assert.IsNotNull(pool);
            Assert.AreEqual(CombatBurstKind.EnemyDefeat, pool.LastKind);
            Assert.AreEqual(1, pool.EmittedCount);
            enemy.ReceiveDamage(hit, _arena.Player.Stats);
            Assert.AreEqual(before + 1, audio.Requested);
            Assert.AreEqual(1, pool.EmittedCount);

            boss.ReceiveDamage(hit, _arena.Player.Stats);
            Assert.AreEqual(before + 2, audio.Requested);
            Assert.IsTrue(audio.LastClaim.Ok);
            Assert.AreEqual("Prototype_BossDefeat", _audioObject.transform.GetChild(audio.LastClaim.Voice)
                .GetComponent<AudioSource>().clip.name);
            Assert.AreEqual(CombatBurstKind.BossDefeat, pool.LastKind);
            Assert.AreEqual(3, pool.EmittedCount);
            ally.ReceiveDamage(hit, _arena.Player.Stats);
            Assert.AreEqual(before + 2, audio.Requested);
            Assert.AreEqual(3, pool.EmittedCount);
            Assert.LessOrEqual(pool.AllocatedCount, CombatBurstVisual.Capacity);
            foreach (var line in pool.GetComponentsInChildren<LineRenderer>())
                Assert.IsEmpty(line.GetComponentsInChildren<Collider>());
            yield return _arena.Tick(60);
            foreach (var line in pool.GetComponentsInChildren<LineRenderer>())
                Assert.IsFalse(line.enabled);
        }

        [UnityTest]
        public IEnumerator AHitWithNeitherHealthLossNorShieldAbsorptionMakesNoSound()
        {
            // Zero damage is neither a health loss nor an absorbed impact.
            _arena = PrototypeArena.Build();
            GameAudio audio = Audio(Settings(), _arena.Player);
            yield return _arena.Tick(1);

            int playedBefore = audio.Played;

            _arena.Player.ReceiveDamage(
                new DamageRequest { Flat = 0f, Type = DamageType.True }, CombatStats.StartingVaccine());
            yield return _arena.Tick(1);

            Assert.AreEqual(playedBefore, audio.Played);
        }
    
        // --- the cues the game fires ---------------------------------------------------------

        [UnityTest]
        public IEnumerator ADashSoundsOnceWhenItStartsAndNotWhileItRuns()
        {
            // The rising edge. A dash lasts several ticks, and a sound per tick of it would be
            // the buzz the per-cue interval exists to stop - but the interval should not be
            // what is doing the work here.
            _arena = PrototypeArena.Build();
            GameAudio audio = Audio(Settings(), _arena.Player);
            yield return _arena.Tick(1);

            int dashes = 0;
            _arena.Driver.DashStarted += _ => ++dashes;

            int playedBefore = audio.Played;
            _arena.Driver.RequestDash(new Vector2(1f, 0f));
            yield return _arena.Tick(20);

            Assert.AreEqual(1, dashes, "the dash was reported more than once");
            Assert.AreEqual(playedBefore + 1, audio.Played, "the dash made no sound, or too many");
        }

        [UnityTest]
        public IEnumerator ABossWarningSoundsAndTheTelegraphDoesNotDependOnIt()
        {
            // [초안] docs/05 section 6: 위험 공격은 음향 없이도 피할 수 있어야 한다. The sound
            // is a second channel; the telegraph is the one that must always be there.
            _arena = PrototypeArena.Build();

            CombatStats playerStats = PrototypeArena.PlayerStats();
            playerStats.MaxHealth = 1_000_000f;
            _arena.Player.Configure(PrototypeArena.PlayerTeam, playerStats);

            GameObject bossObject = _arena.Track(GameObject.CreatePrimitive(PrimitiveType.Capsule));
            bossObject.transform.position = _arena.PlayerObject.transform.position + new Vector3(0f, 0f, 4f);

            CombatStats bossStats = CombatStats.StartingVaccine();
            bossStats.MaxHealth = 500_000f;
            var boss = bossObject.AddComponent<CombatActor>();
            boss.Configure(PrototypeArena.EnemyTeam, bossStats);

            var brain = bossObject.AddComponent<NeonVoid.Combat.AI.AreaBossBrain>();
            brain.Configure(boss, _arena.Player);
            brain.UseCycle(NeonVoid.Combat.AI.BossCatalog.CoreWatcher());
            brain.RefreshHostiles();

            GameAudio audio = Audio(Settings(), _arena.Player);

            // 효과음 off before the boss ever acts: the telegraph still has to appear.
            audio.ApplyMix(audio.Mix.WithMuted(AudioBus.Effects, true));

            var warning = bossObject.AddComponent<NeonVoid.Presentation.BossWarningSound>();
            warning.Configure(audio);

            int playedBefore = audio.Played;
            bool telegraphed = false;
            for (int i = 0; i < 400 && !telegraphed; ++i)
            {
                yield return _arena.Tick(1);
                telegraphed = brain.TryGetTelegraph(out _);
            }

            Assert.IsTrue(telegraphed, "the boss never telegraphed, so this proves nothing");
            Assert.GreaterOrEqual(warning.Warnings, 1, "the warning never reached the sound");
            Assert.AreEqual(playedBefore, audio.Played, "a muted 효과음 still played the warning");

            // Unmuted, the same warning sounds.
            audio.ApplyMix(audio.Mix.WithMuted(AudioBus.Effects, false));
            Assert.IsTrue(audio.Play(AudioCue.BossWarning).Ok);
        }

        [UnityTest]
        public IEnumerator AMissingAudioDoesNotStopTheBossFromWarning()
        {
            // The component must survive having nothing to play into: a scene with no GameAudio
            // is every test fixture in this project.
            _arena = PrototypeArena.Build();

            GameObject bossObject = _arena.Track(GameObject.CreatePrimitive(PrimitiveType.Capsule));
            bossObject.transform.position = _arena.PlayerObject.transform.position + new Vector3(0f, 0f, 4f);

            CombatStats bossStats = CombatStats.StartingVaccine();
            bossStats.MaxHealth = 500_000f;
            var boss = bossObject.AddComponent<CombatActor>();
            boss.Configure(PrototypeArena.EnemyTeam, bossStats);

            var brain = bossObject.AddComponent<NeonVoid.Combat.AI.AreaBossBrain>();
            brain.Configure(boss, _arena.Player);
            brain.UseCycle(NeonVoid.Combat.AI.BossCatalog.CoreWatcher());
            brain.RefreshHostiles();

            var warning = bossObject.AddComponent<NeonVoid.Presentation.BossWarningSound>();
            warning.Configure(null);

            bool telegraphed = false;
            for (int i = 0; i < 400 && !telegraphed; ++i)
            {
                yield return _arena.Tick(1);
                telegraphed = brain.TryGetTelegraph(out _);
            }

            Assert.IsTrue(telegraphed);
            Assert.GreaterOrEqual(warning.Warnings, 1);
        }
    }
}
