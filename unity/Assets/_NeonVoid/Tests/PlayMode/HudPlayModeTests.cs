#if UNITY_EDITOR
using System.Collections;
using NeonVoid.Combat;
using NeonVoid.Combat.Skills;
using NeonVoid.Combat.Status;
using NeonVoid.UI;
using NeonVoid.Presentation;
using NeonVoid.Missions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace NeonVoid.Tests.PlayModeTests
{
    /// <summary>
    /// The HUD drawing the real panel from the real simulation.
    /// <para>
    /// HudSnapshotTests covers what the numbers mean; this covers the half that type cannot:
    /// that the values are actually written onto the elements of NeonVoidHud.uxml, on the
    /// simulation tick, without anybody pressing anything.
    /// </para>
    /// <para>
    /// Editor-only because it loads the project's own UXML and PanelSettings through
    /// AssetDatabase. Building the panel in code instead would test a panel this game does not
    /// ship - and the thing most likely to break is a renamed element in the UXML, which only
    /// the real file can catch.
    /// </para>
    /// </summary>
    public sealed class HudPlayModeTests
    {
        private const string UxmlPath = "Assets/_NeonVoid/Runtime/UI/NeonVoidHud.uxml";
        private const string PanelPath = "Assets/_NeonVoid/UI/NeonVoidPanelSettings.asset";

        private PrototypeArena _arena;
        private GameObject _hudObject;
        private HudController _hud;

        [TearDown]
        public void TearDown()
        {
            if (_hudObject != null)
                Object.Destroy(_hudObject);
            _hudObject = null;
            _hud = null;

            _arena?.Dispose();
            _arena = null;
        }

        private IEnumerator ArenaWithTheHud(params Vector3[] enemies)
        {
            _arena = PrototypeArena.Build(enemies);
            yield return _arena.Tick(1);

            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UxmlPath);
            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelPath);
            Assert.IsNotNull(uxml, $"the HUD document is missing at {UxmlPath}");
            Assert.IsNotNull(panel, $"the HUD panel settings are missing at {PanelPath}");

            _hudObject = new GameObject("HUD");
            _hudObject.SetActive(false);

            UIDocument document = _hudObject.AddComponent<UIDocument>();
            document.panelSettings = panel;
            document.visualTreeAsset = uxml;

            _hud = _hudObject.AddComponent<HudController>();
            _hud.Configure(_arena.Player);
            _hudObject.SetActive(true);

            yield return _arena.Tick(2);
        }

        private VisualElement Root => _hudObject.GetComponent<UIDocument>().rootVisualElement;

        private T Element<T>(string name) where T : VisualElement
        {
            var found = Root.Q<T>(name);
            Assert.IsNotNull(found, $"the HUD has no {typeof(T).Name} named '{name}'");
            return found;
        }

        [UnityTest]
        public IEnumerator RemovedDynamicControlsCannotActOnRebuiltHud()
        {
            yield return ArenaWithTheHud();
            var method = typeof(HudController).GetMethod("CanUseDynamicControl",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(method);
            bool Allowed(Button button) => (bool)method.Invoke(_hud, new object[] { button });
            _hud.OpenSkillScreen();
            _hud.Redraw();
            var old = Element<Button>("skillSelect0");
            Assert.IsTrue(Allowed(old));
            _hud.ChooseSkillSlot(1);
            var current = Element<Button>("skillSelect0");
            Assert.AreNotSame(old, current);
            Assert.IsFalse(Allowed(old));
            Assert.IsTrue(Allowed(current));
            current.SetEnabled(false);
            Assert.IsFalse(Allowed(current));
            current.SetEnabled(true);
            _hud.CloseSkillScreen();
            Assert.IsFalse(Allowed(current));
            _hud.OpenSkillScreen();
            _hud.Redraw();
            current = Element<Button>("skillSelect0");
            Assert.IsTrue(Allowed(current));
            var asset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UxmlPath);
            Root.Clear();
            asset.CloneTree(Root);
            Assert.IsFalse(Allowed(current), "old tree rejected even before the next Bind");
            _hud.Redraw();
            current = Element<Button>("skillSelect0");
            Assert.IsTrue(Allowed(current));
            _hud.enabled = false;
            Assert.IsFalse(Allowed(current));
        }

        [UnityTest]
        public IEnumerator RecreatedHudSubtreeRebindsWithoutDuplicatingMinimapOrDrawingIntoOldTree()
        {
            yield return ArenaWithTheHud();
            var oldHud = Element<VisualElement>("hud");
            var oldHealth = Element<ProgressBar>("healthBar");
            float original = oldHealth.value;
            var asset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UxmlPath);
            Assert.IsNotNull(asset);

            Root.Clear();
            asset.CloneTree(Root);
            var nextHud = Element<VisualElement>("hud");
            Assert.AreNotSame(oldHud, nextHud);
            _arena.Player.ReceiveDamage(new DamageRequest { Flat = 10f, Type = DamageType.True },
                CombatStats.StartingVaccine());
            yield return _arena.Tick(2);
            var newHealth = Element<ProgressBar>("healthBar");
            Assert.AreNotSame(oldHealth, newHealth);
            Assert.AreEqual(original, oldHealth.value, 0.001f);
            Assert.Less(newHealth.value, original);
            Assert.AreEqual(_hud.Last.HealthFraction, newHealth.value, 0.001f);
            Assert.AreEqual(1, nextHud.Query<AreaMinimap>().ToList().Count);
            Assert.AreEqual(0, oldHud.Query<AreaMinimap>().ToList().Count);

            for (int i = 0; i < 3; i++)
            {
                _hud.enabled = false;
                _hud.enabled = true;
                yield return _arena.Tick(1);
                Assert.AreEqual(1, nextHud.Query<AreaMinimap>().ToList().Count);
                Assert.AreEqual(_hud.Last.HealthFraction, newHealth.value, 0.001f);
            }
        }

        [UnityTest]
        public IEnumerator SettingsOwnsPauseImmediatelyAndReleasesOnlyItsOwnToken()
        {
            yield return ArenaWithTheHud();
            var runner = _arena.Runner;
            var other = new object();
            try
            {
                _hud.OpenSettings();
                Assert.IsTrue(_hud.SettingsOpen);
                Assert.IsTrue(runner.IsPaused, "opening settings must not wait for LateUpdate");
                long before = runner.TickIndex;
                yield return null;
                Assert.AreEqual(before, runner.TickIndex);
                runner.SetPaused(other, true);
                _hud.CloseSettings();
                Assert.IsFalse(_hud.SettingsOpen);
                Assert.IsTrue(runner.IsPaused, "closing settings released another owner");
                runner.SetPaused(other, false);
                Assert.IsFalse(runner.IsPaused, "closing settings must release its token immediately");
                _hud.OpenSettings();
                _hud.enabled = false;
                Assert.IsFalse(_hud.SettingsOpen);
                Assert.IsFalse(runner.IsPaused);
                _hud.enabled = true;
                Assert.IsFalse(runner.IsPaused, "disabled settings unexpectedly reopened");
            }
            finally
            {
                runner.SetPaused(other, false);
                _hud.CloseSettings();
            }
        }

        [UnityTest]
        public IEnumerator AccessibilityClassesFollowPresentationWithoutReplacingHud()
        {
            yield return ArenaWithTheHud();
            var hud = Element<VisualElement>("hud");
            try
            {
                PresentationOptions.Apply(new GraphicsOptions {largeText=true,highContrast=true,reducedMotion=true});
                yield return _arena.Tick(2);
                Assert.AreSame(hud, Element<VisualElement>("hud"));
                Assert.IsTrue(hud.ClassListContains("accessibility-large-text"));
                Assert.IsTrue(hud.ClassListContains("accessibility-high-contrast"));
                Assert.AreEqual(PickingMode.Ignore, Element<VisualElement>("onboardingPanel").pickingMode);
                PresentationOptions.Apply(new GraphicsOptions());
                yield return _arena.Tick(2);
                Assert.IsFalse(hud.ClassListContains("accessibility-large-text"));
                Assert.IsFalse(hud.ClassListContains("accessibility-high-contrast"));
            }
            finally { PresentationOptions.Apply(new GraphicsOptions()); }
        }

        [UnityTest]
        public IEnumerator OnboardingPanelIsPassiveAndCanBeDisabled()
        {
            yield return ArenaWithTheHud();
            var panel = Element<VisualElement>("onboardingPanel");
            Assert.AreEqual(PickingMode.Ignore, panel.pickingMode);
            Assert.AreEqual(PickingMode.Ignore, Element<Label>("onboardingDetail").pickingMode);
            Assert.IsNotNull(Element<Button>("sessionGuide"));
            Assert.IsNotNull(Element<Label>("sessionControls"));
            _hud.SetOnboardingEnabled(false);
            yield return _arena.Tick(1);
            Assert.IsTrue(panel.ClassListContains("hidden"));
            _hud.SetOnboardingEnabled(true);
            yield return _arena.Tick(1);
            Assert.IsTrue(_hud.OnboardingEnabled);
            // The arena may use a test-only flow, so compare against the observed state.
            var flow = _arena.Mission.Flow;
            var expected = OnboardingHint.From(flow?.Phase, flow?.AreaPhase ?? AreaProgressPhase.None,
                flow?.PurifiedCount ?? 0, flow?.CanExtract ?? false, true,
                _hud.SessionMenuOpen || _hud.SettingsOpen || _hud.SkillScreenOpen ||
                _hud.DatabaseOpen || _hud.RewardOpen || _hud.ExtractOpen || _hud.Death.Shown ||
                _hud.Growth.Shown || _hud.Prompt.HasSubject || !_arena.Player.IsAlive, "F");
            Assert.AreEqual(!expected.Visible, panel.ClassListContains("hidden"));
            if (expected.Visible) Assert.AreEqual(expected.Title, Element<Label>("onboardingTitle").text);
        }

        [UnityTest]
        public IEnumerator CombatNumbersUseActualDamageAndIgnorePointerPicking()
        {
            yield return ArenaWithTheHud();
            var cameraObject = _arena.Track(new GameObject("Damage number test camera"));
            cameraObject.tag = "MainCamera";
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.transform.position = new Vector3(0f, 12f, -5f);
            camera.transform.LookAt(_arena.Player.transform.position);
            yield return _arena.Tick(2);

            var layer = Element<VisualElement>("combatDamageLayer");
            Assert.AreEqual(PickingMode.Ignore, layer.pickingMode);
            var request = new DamageRequest { Flat = 3f, Type = DamageType.True };
            var one = _arena.Player.ReceiveDamage(request, CombatStats.StartingVaccine());
            var two = _arena.Player.ReceiveDamage(request, CombatStats.StartingVaccine());
            Assert.Greater(one.HealthRemoved + two.HealthRemoved, 0f);
            yield return _arena.Tick(2);

            var number = layer.Q<Label>(className: "combat-damage-number");
            Assert.IsNotNull(number);
            StringAssert.Contains("TRUE x2", number.text);
            Assert.AreEqual(PickingMode.Ignore, number.pickingMode);
            try
            {
                PresentationOptions.Apply(new GraphicsOptions {damageNumbers=false});
                yield return _arena.Tick(2);
                Assert.AreSame(number, layer.Q<Label>(className: "combat-damage-number"));
                Assert.AreEqual(DisplayStyle.None, number.style.display.value);
                _arena.Player.ReceiveDamage(request, CombatStats.StartingVaccine());
                PresentationOptions.Apply(new GraphicsOptions());
                yield return _arena.Tick(2);
                Assert.AreEqual(DisplayStyle.None, number.style.display.value);
                _arena.Player.ReceiveDamage(request, CombatStats.StartingVaccine());
                yield return _arena.Tick(2);
                Assert.AreSame(number, layer.Q<Label>(className: "combat-damage-number"));
                Assert.AreEqual(DisplayStyle.Flex, number.style.display.value);
                StringAssert.DoesNotContain("x2", number.text);
            }
            finally { PresentationOptions.Apply(new GraphicsOptions()); }
            _hud.enabled = false;
            Assert.AreEqual(0, layer.childCount);
        }

        [UnityTest]
        public IEnumerator OverheadPlatesReuseStatusSlotsAndRetireActorsUnderModal()
        {
            yield return ArenaWithTheHud(new Vector3(2f, 1f, 2f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            var host = _arena.Track(new GameObject("Vitals test camera"));
            host.tag = "MainCamera";
            var camera = host.AddComponent<Camera>();
            camera.transform.position = new Vector3(0f, 12f, -5f);
            camera.transform.LookAt(_arena.Player.transform.position);
            camera.orthographic = true;
            camera.orthographicSize = 8f;
            yield return _arena.Tick(2);
            var layer = Element<VisualElement>("actorVitalsLayer");
            var plate = layer.Q<VisualElement>(className: "actor-vitals--player");
            Assert.IsNotNull(plate);
            Assert.AreEqual(2, layer.childCount);
            var chips = plate.Q<VisualElement>(className: "actor-vitals__chips");
            Assert.AreEqual(5, chips.childCount, "four fixed status slots and one overflow");
            var first = (Label)chips[0];
            _arena.Player.ApplyStatus(StatusEffectId.Empower, 0.1f, durationTicksOverride: 600);
            Assert.IsTrue(_arena.Player.Status.Has(StatusEffectId.Empower));
            yield return _arena.Tick(2);
            Assert.AreSame(first, chips[0]);
            Assert.AreEqual(DisplayStyle.Flex, first.style.display.value);
            _arena.Player.Status.Remove(StatusEffectId.Empower);
            _arena.Player.ApplyStatus(StatusEffectId.Regeneration, 1f, durationTicksOverride: 600);
            Assert.IsTrue(_arena.Player.Status.Has(StatusEffectId.Regeneration));
            yield return _arena.Tick(2);
            Assert.AreSame(first, chips[0]);
            Assert.AreEqual(DisplayStyle.Flex, first.style.display.value);
            Assert.AreEqual(5, chips.childCount);

            _hud.OpenSettings();
            yield return null;
            _arena.Enemies[0].gameObject.SetActive(false);
            yield return null;
            yield return null;
            Assert.AreEqual(DisplayStyle.None, layer.style.display.value);
            Assert.AreEqual(1, layer.childCount, "a retired actor must not survive in a covered overlay");
            _hud.CloseSettings();
            yield return null;
            yield return null;
            Assert.AreSame(plate, layer.Q<VisualElement>(className: "actor-vitals--player"));
            _hud.enabled = false;
            Assert.AreEqual(0, layer.childCount);
        }

        [UnityTest]
        public IEnumerator CombatDetailsShowSkillRestrictionsAndDashState()
        {
            yield return ArenaWithTheHud();
            var skill=PrototypeArena.SkillFrom("skill.hud_test",new SkillDefinition
            {
                SkillId=1234, ManaCost=0f, BaseCooldownTicks=120
            },new SkillShape{Kind=SkillEffectKind.SelfHeal},SkillStatusEffect.None);
            _arena.Caster.Equip(0,skill);
            _hud.Redraw();
            Assert.AreEqual("준비",Element<Label>("skillState0").text);
            Assert.AreEqual(skill.DisplayName,Element<Label>("skillName0").text);
            // PrototypeArena.Build begins a mission on Awake, and the mission card shows exactly
            // while a mission runs (HudCombatDetails: Visible(_mission, run.IsRunning)).
            Assert.IsTrue(_arena.Mission.Flow.Run.IsRunning, "the arena's mission should be running");
            Assert.IsFalse(Element<VisualElement>("missionPanel").ClassListContains("hidden"),
                "the mission card is hidden while a mission runs");

            _arena.Player.ApplyStatus(StatusEffectId.Silence,1f);
            _hud.Redraw();
            Assert.AreEqual("제한",Element<Label>("skillState0").text);
            Assert.IsFalse(Element<VisualElement>("skillSlot0").ClassListContains("skill--ready"));
            var chips=Element<VisualElement>("statusList");
            bool found=false;
            foreach(var child in chips.Children())
                if(child is Label label && !label.ClassListContains("hidden") && label.text.StartsWith("제한"))
                    found=true;
            Assert.IsTrue(found);
            _arena.Player.Status.Remove(StatusEffectId.Silence);
            _arena.Driver.RequestDash(Vector2.right);
            yield return _arena.Tick(2);
            Assert.Less(Element<ProgressBar>("dashBar").value,1f);
            Assert.AreEqual(PickingMode.Ignore,Element<ProgressBar>("dashBar").pickingMode);
        }

        [UnityTest]
        public IEnumerator TheHealthBarShowsTheVaccinesOwnHealth()
        {
            yield return ArenaWithTheHud();

            ProgressBar health = Element<ProgressBar>("healthBar");
            Assert.AreEqual(1f, health.value, 0.001f, "a full vaccine did not read as full");

            _arena.Player.ReceiveDamage(
                new DamageRequest { Flat = _arena.Player.Health.Max * 0.4f, Type = DamageType.True },
                CombatStats.StartingVaccine());
            yield return _arena.Tick(2);

            Assert.AreEqual(0.6f, health.value, 0.01f, "the bar did not follow the health down");
            Assert.AreEqual(
                HudSnapshot.Pool(_arena.Player.Health.Current, _arena.Player.Health.Max), health.title,
                "the bar's own label disagrees with the health it is drawing");
        }

        [UnityTest]
        public IEnumerator TheShieldPipAppearsOnlyWhileThereIsAShield()
        {
            yield return ArenaWithTheHud();

            VisualElement row = Element<VisualElement>("shieldRow");
            Assert.IsTrue(row.ClassListContains("hidden"), "an empty 보호막 was on screen");

            _arena.Player.Shields.Grant("test", 40f, 0L, 0);
            yield return _arena.Tick(2);

            Assert.IsFalse(row.ClassListContains("hidden"), "a 보호막 was raised and nothing showed");
            Assert.AreEqual("40", Element<Label>("shieldValue").text);

            _arena.Player.Shields.Clear();
            yield return _arena.Tick(2);

            Assert.IsTrue(row.ClassListContains("hidden"), "the pip outlived the 보호막");
        }

        [UnityTest]
        public IEnumerator TheAreaPanelIsHiddenOutsideAnArea()
        {
            // The arena is not a hardware area, so everything about one must stay off screen -
            // a panel reading "0 / 0" in the hub would be worse than no panel.
            yield return ArenaWithTheHud();

            Assert.IsTrue(Element<VisualElement>("areaPanel").ClassListContains("hidden"));
            Assert.IsTrue(Element<VisualElement>("bossPanel").ClassListContains("hidden"));
            Assert.IsFalse(_hud.Last.InArea);
        }

        [UnityTest]
        public IEnumerator TheHudRedrawsOnTheTickWithNobodyAskingIt()
        {
            // It is a tick receiver, not something a caller remembers to refresh. A HUD that
            // only updated when something happened to call it would be right in every test
            // that called it and stale in the game.
            yield return ArenaWithTheHud();

            float before = _hud.Last.Health;
            Assert.Greater(before, 0f, "the snapshot was never taken at all");

            _arena.Player.ReceiveDamage(
                new DamageRequest { Flat = 10f, Type = DamageType.True },
                CombatStats.StartingVaccine());

            // Nothing in this test calls Redraw. Only the ticks do.
            yield return _arena.Tick(2);

            Assert.Less(_hud.Last.Health, before, "the snapshot never refreshed on a tick");
            Assert.AreEqual(
                _hud.Last.HealthFraction, Element<ProgressBar>("healthBar").value, 0.001f,
                "the snapshot refreshed and the panel did not");
        }

        [UnityTest]
        public IEnumerator EverySkillSlotTheDocumentPromisesIsThere()
        {
            // [확정] docs/03 section 6: 3슬롯. A renamed or missing element in the UXML is the
            // most likely way this HUD breaks, and nothing else would catch it.
            yield return ArenaWithTheHud();

            for (int i = 0; i < HudSnapshot.SkillSlots; ++i)
            {
                Assert.IsNotNull(Root.Q<VisualElement>($"skillSlot{i}"), $"slot {i} is missing");
                Assert.IsNotNull(Root.Q<ProgressBar>($"skillBar{i}"), $"slot {i} has no bar");
                Assert.IsTrue(
                    Root.Q<VisualElement>($"skillSlot{i}").ClassListContains("skill--empty"),
                    $"slot {i} holds no skill and did not read as empty");
            }
        }
    }
}
#endif
