using System.Collections;
using System.Collections.Generic;
using NeonVoid.Core;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using NeonVoid.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NeonVoid.Tests.PlayModeTests
{
    /// <summary>일시정지 stops the ticks without owing any; the camera stays inside the place it is in.</summary>
    public sealed class PauseAndBoundsPlayModeTests
    {
        private PrototypeArena _arena;
        private readonly object _owner = new object();

        [TearDown]
        public void TearDown()
        {
            _arena?.Dispose();
            _arena = null;
        }

        [UnityTest]
        public IEnumerator APausedRunnerRunsNoTicksAndOwesNoneAfterwards()
        {
            _arena = PrototypeArena.Build();
            yield return _arena.Tick(2);

            _arena.Runner.SetPaused(_owner, true);
            Assert.IsTrue(_arena.Runner.IsPaused);
            long before = _arena.Runner.TickIndex;
            for (int i = 0; i < 10; ++i) yield return null;
            Assert.AreEqual(before, _arena.Runner.TickIndex, "the world moved while paused");

            _arena.Runner.SetPaused(_owner, false);
            yield return null;
            long after = _arena.Runner.TickIndex;
            Assert.LessOrEqual(after - before, 2, "resuming caught up the paused frames");
            Assert.Greater(after, before, "resuming did not start ticking again");
        }

        private sealed class PauseProbe : ISimulationTickReceiver
        {
            public int TickOrder { get; set; }
            public System.Action<long> Callback;
            public void OnSimulationTick(long tickIndex) => Callback?.Invoke(tickIndex);
        }

        [UnityTest]
        public IEnumerator PauseDuringCatchUpFinishesCurrentTickAndCancelsUnstartedTail()
        {
            _arena = PrototypeArena.Build();
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            yield return _arena.Tick(2);
            var runner = _arena.Runner;
            var early = new List<long>();
            var late = new List<long>();
            var first = new PauseProbe
            {
                TickOrder = -1,
                Callback = tick =>
                {
                    early.Add(tick);
                    if (early.Count == 1) runner.SetPaused(_owner, true);
                }
            };
            var last = new PauseProbe { TickOrder = int.MaxValue, Callback = tick => late.Add(tick) };
            float previous = Time.captureDeltaTime;
            long before = runner.TickIndex;
            runner.Register(first);
            runner.Register(last);
            try
            {
                Time.captureDeltaTime = (float)(SimulationClock.TickDeltaSeconds * 4.25);
                yield return null;
                yield return null;
                Assert.IsTrue(runner.IsPaused);
                CollectionAssert.AreEqual(new[] { before + 1 }, early);
                CollectionAssert.AreEqual(early, late, "the current tick must finish");
                Assert.AreEqual(before + 1, runner.TickIndex);

                Time.captureDeltaTime = (float)SimulationClock.TickDeltaSeconds;
                yield return null; // settle the frame delta while still paused
                runner.SetPaused(_owner, false);
                yield return null;
                CollectionAssert.AreEqual(new[] { before + 1, before + 2 }, early);
                CollectionAssert.AreEqual(early, late);
                Assert.AreEqual(before + 2, runner.TickIndex, "cancelled ticks must not be owed or skipped");
            }
            finally
            {
                Time.captureDeltaTime = previous;
                runner.SetPaused(_owner, false);
                runner.Unregister(first);
                runner.Unregister(last);
            }
        }

        [UnityTest]
        public IEnumerator ModalTransitionInvalidatesConsumedAndPendingButtonsWithoutRelatchingSameFrame()
        {
            _arena = PrototypeArena.Build();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var asset = ScriptableObject.CreateInstance<InputActionAsset>();
            var map = new InputActionMap("Gameplay");
            map.AddAction("Dash", InputActionType.Button, "<Keyboard>/space");
            map.AddAction("Skill1", InputActionType.Button, "<Keyboard>/q");
            map.AddAction("Interact", InputActionType.Button, "<Keyboard>/f");
            asset.AddActionMap(map);
            map.devices = new UnityEngine.InputSystem.InputDevice[] { keyboard };
            var host = _arena.Track(new GameObject("Input router fixture"));
            host.SetActive(false);
            var router = host.AddComponent<PlayerInputRouter>();
            typeof(PlayerInputRouter).GetField("actions",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(router, asset);
            host.SetActive(true);
            // A batchmode editor never has focus, and by default the Input System then keeps
            // keyboard events away from the game. Route them here for this test only.
            var settings = InputSystem.settings;
            var previousBackground = settings.backgroundBehavior;
            var previousEditorInput = settings.editorInputBehaviorInPlayMode;
            try
            {
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode =
                    InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space, Key.Q, Key.F));
                InputSystem.Update();
                router.SampleFrame();
                var pressed = router.ConsumeCommandForTick(Vector2.zero);
                Assert.IsTrue(pressed.DashPressed && pressed.Skill1Pressed && pressed.InteractPressed);

                // Polling twice in one frame cannot replay the already consumed edges.
                router.SampleFrame();
                Assert.IsFalse(router.ConsumeCommandForTick(Vector2.zero).Skill1Pressed);

                // Fresh input is latched in another frame, then invalidated before later
                // simulation consumers read the command or the UI releases ownership.
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space, Key.Q, Key.F));
                InputSystem.Update();
                router.SampleFrame();
                pressed = router.ConsumeCommandForTick(Vector2.zero);
                Assert.IsTrue(pressed.InteractPressed);
                router.CombatInputSuspended = true;
                Assert.IsFalse(router.LastConsumedCommand.InteractPressed);
                router.CombatInputSuspended = false;
                router.SampleFrame();
                var idle = router.ConsumeCommandForTick(Vector2.zero);
                Assert.IsFalse(idle.DashPressed || idle.Skill1Pressed || idle.InteractPressed);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Q));
                InputSystem.Update();
                router.SampleFrame();
                Assert.IsTrue(router.ConsumeCommandForTick(Vector2.zero).Skill1Pressed);
                router.enabled = false;
                Assert.IsFalse(router.IsReady);
                Assert.IsFalse(router.LastConsumedCommand.Skill1Pressed);
                router.enabled = true;
                router.SampleFrame();
                Assert.IsFalse(router.ConsumeCommandForTick(Vector2.zero).Skill1Pressed);
            }
            finally
            {
                settings.backgroundBehavior = previousBackground;
                settings.editorInputBehaviorInPlayMode = previousEditorInput;
                host.SetActive(false);
                InputSystem.RemoveDevice(keyboard);
                Object.Destroy(asset);
            }
        }

        [UnityTest]
        public IEnumerator BankedDashCannotCrossModalOrInputLifecycleBoundary()
        {
            _arena = PrototypeArena.Build();
            _arena.WithoutPlugins();
            var asset = ScriptableObject.CreateInstance<InputActionAsset>();
            var map = asset.AddActionMap("Gameplay");
            map.AddAction("Dash", InputActionType.Button, "<Keyboard>/space");
            var host = _arena.Track(new GameObject("Banked dash input fixture"));
            host.SetActive(false);
            var router = host.AddComponent<PlayerInputRouter>();
            const System.Reflection.BindingFlags fields =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(PlayerInputRouter).GetField("actions", fields).SetValue(router, asset);
            typeof(PlayerSimulationDriver).GetField("inputRouter", fields).SetValue(_arena.Driver, router);
            host.SetActive(true);
            try
            {
                yield return _arena.Tick(1);
                var driver = _arena.Driver;
                Assert.IsTrue(router.IsReady);
                int starts = 0;
                driver.DashStarted += state => starts++;

                // Opening and closing without an intervening simulation tick.
                driver.RequestDash(Vector2.right);
                router.CombatInputSuspended = true;
                router.CombatInputSuspended = false;
                yield return _arena.Tick(2);
                Assert.AreEqual(0, starts);

                router.CombatInputSuspended = true;
                driver.RequestDash(Vector2.right);
                router.CombatInputSuspended = false;
                yield return _arena.Tick(2);
                Assert.AreEqual(0, starts);

                driver.RequestDash(Vector2.right);
                router.enabled = false;
                router.enabled = true;
                yield return _arena.Tick(2);
                Assert.AreEqual(0, starts);
                Assert.AreEqual(0, driver.State.DashCooldownTicksRemaining);

                driver.RequestDash(Vector2.right);
                yield return _arena.Tick(2);
                Assert.AreEqual(1, starts, "fresh requests still use the ordinary dash rules");
                Assert.IsTrue(driver.IsDashing);
            }
            finally
            {
                host.SetActive(false);
                Object.Destroy(asset);
            }
        }

        [UnityTest]
        public IEnumerator TwoOwnersMustBothReleaseThePause()
        {
            _arena = PrototypeArena.Build();
            yield return _arena.Tick(1);
            var other = new object();
            _arena.Runner.SetPaused(_owner, true);
            _arena.Runner.SetPaused(other, true);
            _arena.Runner.SetPaused(_owner, false);
            Assert.IsTrue(_arena.Runner.IsPaused);
            _arena.Runner.SetPaused(other, false);
            Assert.IsFalse(_arena.Runner.IsPaused);
        }

        [UnityTest]
        public IEnumerator DestroyedPauseOwnerDoesNotFreezeLaterTicksOrReleaseOtherOwners()
        {
            _arena = PrototypeArena.Build();
            yield return _arena.Tick(1);
            var transient = _arena.Track(new GameObject("temporary pause owner"));
            var runner = _arena.Runner;
            runner.SetPaused(_owner, true);
            runner.SetPaused(transient, true);
            long before = runner.TickIndex;
            Object.Destroy(transient);
            yield return null;
            Assert.IsTrue(transient == null);
            Assert.IsTrue(runner.IsPaused, "the surviving CLR owner must still hold the pause");
            Assert.AreEqual(before, runner.TickIndex);
            runner.SetPaused(_owner, false);
            Assert.IsFalse(runner.IsPaused, "a destroyed Unity owner must not retain the pause");
            runner.SetPaused(transient, true);
            Assert.IsFalse(runner.IsPaused, "a destroyed owner cannot acquire a new pause");
            yield return _arena.Tick(2);
            Assert.Greater(runner.TickIndex, before);
        }

        [UnityTest]
        public IEnumerator TheCameraFocusStaysInsideThePlaceThePlayerIsIn()
        {
            var host = new GameObject("place owner");
            var target = new GameObject("target");
            var camObject = new GameObject("cam");
            try
            {
                CameraPlaceBounds.Set(host, Rect.MinMaxRect(-5f, -5f, 5f, 5f));
                target.transform.position = new Vector3(4.9f, 0f, 0f);
                Camera cam = camObject.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 11f;
                var follow = camObject.AddComponent<TopDownLookaheadCamera>();
                follow.SetTarget(target.transform);
                follow.SetBounds(new Vector2(-4000f, -4000f), new Vector2(4000f, 4000f));
                for (int i = 0; i < 60; ++i) yield return null;

                Assert.AreEqual(new Vector2(-5f, -5f), follow.CurrentBoundsMinXZ, "the place was not used");
                Assert.LessOrEqual(camObject.transform.position.x, 5.01f, "the camera left the place");

                // Outside every place the serialized rectangle applies, as before.
                target.transform.position = new Vector3(200f, 0f, 0f);
                yield return null;
                Assert.AreEqual(new Vector2(-4000f, -4000f), follow.CurrentBoundsMinXZ);
            }
            finally
            {
                CameraPlaceBounds.Remove(host);
                Object.Destroy(host);
                Object.Destroy(target);
                Object.Destroy(camObject);
            }
        }
    }
}
