using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NeonVoid.Combat;
using NeonVoid.Combat.AI;
using NeonVoid.Core;
using NeonVoid.Missions;
using NeonVoid.Missions.Generation;
using NeonVoid.Player;
using NeonVoid.Plugins;
using NeonVoid.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace NeonVoid.Tests.PlayModeTests
{
    /// <summary>
    /// Opt-in. A simple player drives the shipped loop scene through a virtual keyboard and
    /// mouse and writes down what happened. It measures pacing; it is not a claim about how a
    /// person plays. It only runs in a project copy whose company name is
    /// <see cref="IsolatedCompany"/>, so it cannot reach the saves of the real project.
    /// </summary>
    public sealed class AutoPlayTrialTests
    {
        public const string IsolatedCompany = "NeonVoidBot";
        private const int TickRate = 60;
        private const float BodyRadius = 0.45f;

        private Keyboard _keyboard;
        private Mouse _mouse;
        private Vector2 _aimScreen;
        private RenderTexture _worldTarget, _uiTarget;
        private string _output;
        private int _shots;
        private readonly List<string> _log = new List<string>();
        private readonly Dictionary<string, float> _taken = new Dictionary<string, float>();
        private float _dealt, _damageTaken, _lowest = 1f;
        private bool _bossBarNoted;
        private int _kills, _rewards, _casts, _playerId;

        [UnityTest, Timeout(600000)]
        public IEnumerator PlayOneArea()
        {
            if (Environment.GetEnvironmentVariable("NEON_VOID_AUTOPLAY") != "1")
                Assert.Ignore("Opt-in: set NEON_VOID_AUTOPLAY=1.");
            if (Application.companyName != IsolatedCompany)
                Assert.Ignore($"Runs only in a project copy with company name {IsolatedCompany}.");
            _output = Environment.GetEnvironmentVariable("NEON_VOID_AUTOPLAY_OUTPUT");
            Assert.IsNotEmpty(_output);
            Directory.CreateDirectory(_output);
            var hardware = (HardwareId)Enum.Parse(typeof(HardwareId),
                Environment.GetEnvironmentVariable("NEON_VOID_AUTOPLAY_AREA") ?? "Cpu", true);
            int limitSeconds = int.Parse(Environment.GetEnvironmentVariable("NEON_VOID_AUTOPLAY_SECONDS") ?? "600");
            int captureEvery = int.Parse(Environment.GetEnvironmentVariable("NEON_VOID_AUTOPLAY_CAPTURE") ?? "20");
            LogAssert.ignoreFailingMessages = true;

            var settings = InputSystem.settings;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            Time.captureDeltaTime = 1f / TickRate;
            _worldTarget = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            _uiTarget = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);

            yield return SceneManager.LoadSceneAsync("Prototype_Loop");
            // A fixed seed gives the same maps, difficulties and enemies, so two builds can be compared.
            string seed = Environment.GetEnvironmentVariable("NEON_VOID_AUTOPLAY_SEED");
            if (!string.IsNullOrEmpty(seed))
                typeof(MissionRunDirector).GetField("_sessionSeed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .SetValue(UnityEngine.Object.FindFirstObjectByType<MissionRunDirector>(), uint.Parse(seed));
            var document = UnityEngine.Object.FindFirstObjectByType<UIDocument>();
            PanelSettings panel = document.panelSettings;
            panel.targetTexture = _uiTarget;
            panel.clearColor = true;
            panel.colorClearValue = Color.clear;
            Camera camera = Camera.main;
            camera.targetTexture = _worldTarget;
            CombatActor.AnyDamageTaken += OnDamage;
            try
            {
                yield return Play(hardware, camera, limitSeconds, captureEvery);
            }
            finally
            {
                CombatActor.AnyDamageTaken -= OnDamage;
                panel.targetTexture = null;
                panel.clearColor = false;
                Time.captureDeltaTime = 0f;
                InputSystem.RemoveDevice(_keyboard);
                InputSystem.RemoveDevice(_mouse);
                File.WriteAllLines(Path.Combine(_output, $"{hardware}.log"), _log);
            }
        }

        private void OnDamage(CombatActor actor, DamageOutcome outcome)
        {
            if (actor.ActorId == _playerId)
            {
                if (outcome.Nullified) return;
                _damageTaken += outcome.HealthRemoved;
                string key = $"{outcome.HealthRemoved:0}";
                _taken[key] = _taken.TryGetValue(key, out float n) ? n + 1f : 1f;
            }
            else if (actor.TeamId != 0)
            {
                _dealt += outcome.HealthRemoved;
                if (outcome.Killed) _kills++;
            }
        }

        private void Say(string line) => _log.Add($"{Time.time,7:0.0}s {line}");

        private IEnumerator Play(HardwareId hardware, Camera camera, int limitSeconds, int captureEvery)
        {
            var hud = UnityEngine.Object.FindFirstObjectByType<HudController>();
            var hub = UnityEngine.Object.FindFirstObjectByType<HubRuntime>();
            var board = UnityEngine.Object.FindFirstObjectByType<MotherboardDirector>();
            var rewards = UnityEngine.Object.FindFirstObjectByType<RewardDirector>();
            var player = UnityEngine.Object.FindFirstObjectByType<PlayerSimulationDriver>().GetComponent<CombatActor>();
            _playerId = player.ActorId;
            _aimScreen = new Vector2(800f, 600f);
            for (int i = 0; i < 40; ++i) yield return null;
            yield return Shoot(camera, "00-start");
            if (hud.SessionMenuOpen) hud.EnterSession();
            for (int i = 0; i < 90; ++i) yield return null;
            yield return Shoot(camera, "01-hub");
            hub.TryUseTerminal(HubTerminalKind.Mission);
            for (int i = 0; i < 120; ++i) yield return null;
            Say($"after mission terminal: {hub.Flow.Phase}");
            yield return Shoot(camera, "02-board");
            if (!board.TryEnter(hardware)) { Say("entry refused"); Assert.Fail("entry refused"); }
            AreaBuildResult area = board.CurrentArea;
            if (Environment.GetEnvironmentVariable("NEON_VOID_AUTOPLAY_ARRIVALS") == "0")
            {
                foreach (AreaRoomGate gate in area.RoomGates) gate.CancelReserves();
                area.Runtime.Event?.Withdraw();
                Say("arrivals and event off");
            }
            Say($"entered {hardware} {area.Layout.ReceiptLine()} · HP {player.Health.Max:0} · {area.Runtime.Conditions.GateLine()} · boss {area.BossGate.Boss.Health.Max:0}");
            for (int i = 0; i < 30; ++i) yield return null;
            yield return Shoot(camera, "03-area");

            var nav = new AreaNavigation(area.Layout, area.Origin);
            var hostiles = new List<CombatActor>();
            var hazards = area.Root.GetComponentsInChildren<AreaHazard>(true);
            float began = Time.time, bossSeen = -1f, lastFight = began, longestQuiet = 0f, lastHealth = player.Health.Current;
            int frames = 0, objectives = -1, strafe = 1;
            string phase = string.Empty;
            var eventState = RoomEventState.Offered;
            var brain = area.Root.GetComponentInChildren<AreaBossBrain>(true);
            if (brain != null)
                brain.AttackResolved += t =>
                {
                    Vector3 p = player.transform.position;
                    if (t.Covers(new Vector2(p.x, p.z)))
                        Say($"boss hit by '{t.Pattern.Name}' {t.Pattern.TelegraphSeconds:0.00}s warning · range {t.Pattern.RangeUnits:0.0} · hp {player.Health.Current:0}");
                };
            bool dead = false;
            player.Died += _ => dead = true;
            Vector3 stuckAt = player.transform.position;
            int stuckFrames = 0;
            while (Time.time - began < limitSeconds)
            {
                frames++;
                                float health = player.Health.Max > 0f ? player.Health.Current / player.Health.Max : 0f;
                _lowest = Mathf.Min(_lowest, health);
                if (dead || !player.IsAlive || area.Root == null)
                {
                    Say($"DIED kills {_kills}");
                    for (int i = 0; i < 50; ++i) yield return null;
                    yield return Shoot(camera, "90-death");
                    break;
                }
                if (hud.RewardOpen)
                {
                    Release();
                    for (int i = 0; i < 25; ++i) yield return null;
                    if (_rewards < 2) yield return Shoot(camera, $"50-reward{_rewards}");
                    RewardResult picked = rewards.Session.Pick(0);
                    if (!picked.Ok) picked = rewards.Session.Pick(1);
                    _rewards++;
                    Say($"reward {_rewards}: {picked}");
                    if (!picked.Ok) rewards.Session.Dismiss();
                    for (int i = 0; i < 20; ++i) yield return null;
                    continue;
                }

                string now = hub.Flow.AreaPhase.ToString();
                if (now != phase) { Say($"phase {phase} -> {now} · kills {_kills} · hp {health:P0}"); phase = now; }
                if (area.Runtime.ObjectivesOutstanding != objectives)
                {
                    objectives = area.Runtime.ObjectivesOutstanding;
                    Say($"objectives left {objectives} · kills {_kills} · dealt {_dealt:0} · hp {health:P0}");
                }
                if (hub.Flow.AreaPhase == AreaProgressPhase.Purified)
                {
                    Say("PURIFIED");
                    yield return Shoot(camera, "95-purified");
                    break;
                }

                Vector3 at = player.transform.position;
                hostiles.Clear();
                CombatActor.CopyActiveHostiles(player.TeamId, hostiles);
                CombatActor target = null;
                float nearest = 11f;
                foreach (CombatActor h in hostiles)
                {
                    if (h == null || !h.IsAlive || !h.gameObject.activeInHierarchy) continue;
                    if (h.GetComponent<EnemyAgent>() == null && h != area.BossGate.Boss) continue;
                    float d = Vector3.Distance(at, h.transform.position);
                    if (d < nearest && nav.CanTraverse(at, h.transform.position - at, 0.1f)) { nearest = d; target = h; }
                }
                if (area.BossGate.IsOpen && !area.BossGate.IsDefeated && bossSeen < 0f)
                {
                    bossSeen = Time.time;
                    Say($"boss gate open · kills {_kills} · hp {health:P0}");
                }

                RoomEvent offer = area.Runtime.Event;
                if (offer != null && offer.State != eventState)
                {
                    eventState = offer.State;
                    Say($"event {offer.Spec.Name} {eventState} · hp {health:P0}");
                    if (eventState == RoomEventState.Running) yield return Shoot(camera, "40-event");
                }
                Vector3 goal = GoalOf(area, at, out CombatActor device);
                // Goes to the event when it is the nearer thing to do, and plays it once begun.
                if (offer != null && offer.State == RoomEventState.Offered && !area.BossGate.IsDefeated &&
                    (area.BossGate.IsOpen || Vector3.Distance(at, area.Runtime.EventPoints[0]) < Vector3.Distance(at, goal)))
                {
                    goal = area.Runtime.EventPoints[0];
                    device = null;
                }
                bool zoned = offer != null && offer.IsRunning && offer.UsesZone;
                Vector2 move;
                if (zoned)
                {
                    lastFight = Time.time;
                    Vector3 zone = area.Runtime.EventPoints[offer.ActivePoint];
                    move = Vector3.Distance(at, zone) < offer.Spec.RadiusUnits * 0.6f ? Vector2.zero : nav.Approach(at, zone, BodyRadius);
                }
                else if (target != null)
                {
                    lastFight = Time.time;
                    Vector3 to = target.transform.position - at; to.y = 0f;
                    Vector3 side = Vector3.Cross(Vector3.up, to.normalized) * strafe;
                    float want = target == area.BossGate.Boss ? 6.5f : 5f;
                    Vector3 desired = to.normalized * Mathf.Clamp(to.magnitude - want, -1f, 1f) + side * 0.8f;
                    if (!nav.CanOccupy(at + desired.normalized * 1.2f, BodyRadius)) { strafe = -strafe; desired = -side + to.normalized * 0.2f; }
                    if (!nav.CanOccupy(at + desired.normalized * 0.8f, BodyRadius))
                    {
                        Vector2 inward = nav.Approach(at, target.transform.position, BodyRadius);
                        desired = new Vector3(inward.x, 0f, inward.y);
                    }
                    move = new Vector2(desired.x, desired.z);
                }
                else
                {
                    longestQuiet = Mathf.Max(longestQuiet, Time.time - lastFight);
                    move = nav.Approach(at, goal, BodyRadius);
                    if (Vector3.Distance(at, goal) < (device != null ? 4f : 0.35f)) move = Vector2.zero;
                }
                foreach (AreaHazard hazard in hazards)
                {
                    if (hazard == null || hazard.Phase == AreaHazardPhase.Resting) continue;
                    Vector3 away = at - hazard.transform.position; away.y = 0f;
                    if (away.magnitude < 2.6f && nav.CanOccupy(at + away.normalized, BodyRadius))
                        move = new Vector2(away.x, away.z);
                }

                // Reads a warning the way a person does: a moment late, then the shortest way out.
                bool escaping = false;
                BossTelegraph warning = default, second = default;
                bool warned = brain != null && brain.isActiveAndEnabled && brain.TryGetTelegraph(out warning) && warning.Progress > 0.2f;
                bool also = brain != null && brain.isActiveAndEnabled && brain.TryGetGimmickTelegraph(out second) && second.Progress > 0.2f;
                bool Hurts(Vector3 p) => (warned && warning.Covers(new Vector2(p.x, p.z))) || (also && second.Covers(new Vector2(p.x, p.z)));
                if (Hurts(at))
                {
                    for (float reach = 1f; reach <= 9f && !escaping; reach += 1f)
                        for (int turn = 0; turn < 16 && !escaping; ++turn)
                        {
                            Vector3 step = Quaternion.Euler(0f, turn * 22.5f, 0f) * Vector3.forward * reach;
                            if (Hurts(at + step) || !nav.CanTraverse(at, step, BodyRadius)) continue;
                            move = new Vector2(step.x, step.z);
                            escaping = true;
                        }
                }

                // Already safe: wait there rather than walk back into the mark.
                if (!escaping && (warned || also) && move != Vector2.zero &&
                    Hurts(at + new Vector3(move.x, 0f, move.y).normalized * 0.7f))
                    move = Vector2.zero;

                CombatActor original = area.Runtime.EventOriginal;
                if (original != null && original.isActiveAndEnabled) target = original;
                CombatActor aimAt = target != null ? target : device;
                Vector3 aimWorld = aimAt != null ? aimAt.transform.position : at + new Vector3(move.x, 0f, move.y).normalized * 4f;
                // Someone who has just been hit gets out of the way about one time in two.
                bool dash = (player.Health.Current < lastHealth - 0.5f && frames % 2 == 0) || (target != null && nearest < 2.2f && frames % 40 == 0) || (escaping && frames % 20 == 0);
                lastHealth = player.Health.Current;
                if ((at - stuckAt).sqrMagnitude > 0.04f || move == Vector2.zero) { stuckAt = at; stuckFrames = 0; }
                else if (++stuckFrames == 600) Say($"STUCK at {at} going to {goal}");
                Drive(camera, move, aimWorld, dash, frames, fighting: aimAt != null);
                if (frames % (10 * TickRate) == 0)
                {
                    CombatActor boss = area.BossGate.Boss;
                    Say($"at {at.x:0.0},{at.z:0.0} · hp {player.Health.Current:0} · mp {player.Mana.Current:0} · near {(target != null ? $"{target.name} {nearest:0.0}u" : "none")} · goal {goal.x:0.0},{goal.z:0.0} · move {move.x:0.0},{move.y:0.0}" +
                        (bossSeen > 0f ? $" · boss {boss.Health.Current:0} at {boss.transform.position.x:0.0},{boss.transform.position.z:0.0}" : string.Empty));
                }
                if (frames % (captureEvery * TickRate) == 0) yield return Shoot(camera, $"10-{(int)(Time.time - began):000}s");
                if (bossSeen > 0f && !_bossBarNoted && Time.time - bossSeen > 3f)
                {
                    _bossBarNoted = true;
                    VisualElement bar = hud.GetComponent<UIDocument>().rootVisualElement.Q("bossPanel");
                    Say($"boss bar: classes {string.Join(" ", bar.GetClasses())} · {bar.worldBound} · opacity {bar.resolvedStyle.opacity} · translate {bar.resolvedStyle.translate} · up {hud.Last.BossUp}");
                }
                else if (bossSeen > 0f && frames % (captureEvery * 20) == 0) yield return Shoot(camera, $"20-boss-{(int)(Time.time - began):000}s");
                yield return null;
            }
            Release();
            var hits = new StringBuilder();
            foreach (var pair in _taken) hits.Append($"{pair.Key}x{pair.Value:0} ");
            Say($"SUMMARY {hardware} seconds {Time.time - began:0} · phase {hub.Flow.AreaPhase} · kills {_kills} · dealt {_dealt:0} · taken {_damageTaken:0} · lowest hp {_lowest:P0} · rewards {_rewards} · boss after {(bossSeen < 0f ? -1f : bossSeen - began):0} · longest quiet {longestQuiet:0} · hits {hits}");
            yield return null;
        }

        private static Vector3 GoalOf(AreaBuildResult area, Vector3 at, out CombatActor device)
        {
            device = null;
            AreaObjectiveDevice best = null;
            float nearest = float.MaxValue;
            int link = area.Runtime.ObjectiveChain != null ? area.Runtime.ObjectiveChain.Lit : 0;
            foreach (AreaObjectiveDevice d in area.Devices)
            {
                if (d == null || d.IsCompleted) continue;
                if (d.Kind == AreaObjectiveKind.Sequence && d.ChainIndex != link) continue;
                Vector3 p = d.Device != null ? d.Device.transform.position : d.Station.position;
                float distance = Vector3.Distance(at, p);
                if (distance < nearest) { nearest = distance; best = d; }
            }
            if (best != null)
            {
                device = best.Kind == AreaObjectiveKind.Destroy ? best.Device : null;
                return device != null ? device.transform.position : best.Station.position;
            }
            if (!area.BossGate.IsDefeated)
                return area.BossGate.Boss.transform.position;
            return area.PurificationConsole.position;
        }

        private void Drive(Camera camera, Vector2 move, Vector3 aim, bool dash, int frame, bool fighting)
        {
            Vector3 screen = camera.WorldToScreenPoint(new Vector3(aim.x, 0f, aim.z));
            _aimScreen = Vector2.Lerp(_aimScreen, new Vector2(Mathf.Clamp(screen.x, 0f, 1600f), Mathf.Clamp(screen.y, 0f, 900f)), 0.35f);
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = _aimScreen });
            var keys = new List<Key>();
            if (move.sqrMagnitude > 0.0001f)
            {
                move.Normalize();
                if (move.x > 0.38f) keys.Add(Key.D);
                if (move.x < -0.38f) keys.Add(Key.A);
                if (move.y > 0.38f) keys.Add(Key.W);
                if (move.y < -0.38f) keys.Add(Key.S);
            }
            if (dash) keys.Add(Key.Space);
            if (fighting && frame % 45 == 0) { keys.Add(Key.Q); _casts++; }
            if (fighting && frame % 45 == 15) keys.Add(Key.E);
            if (fighting && frame % 45 == 30) keys.Add(Key.R);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys.ToArray()));
        }

        private void Release()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
        }

        /// <summary>World and HUD go to separate targets and are put together here.</summary>
        private IEnumerator Shoot(Camera camera, string label)
        {
            if (_shots++ > 40) yield break;
            camera.Render();
            yield return null;
            Texture2D world = Read(_worldTarget), ui = Read(_uiTarget);
            Color32[] a = world.GetPixels32(), b = ui.GetPixels32();
            for (int i = 0; i < a.Length; ++i)
            {
                float k = 1f - b[i].a / 255f; // UI Toolkit writes premultiplied colour
                a[i] = new Color32((byte)Mathf.Min(255f, b[i].r + a[i].r * k), (byte)Mathf.Min(255f, b[i].g + a[i].g * k),
                    (byte)Mathf.Min(255f, b[i].b + a[i].b * k), 255);
            }
            world.SetPixels32(a);
            File.WriteAllBytes(Path.Combine(_output, $"{label}.jpg"), world.EncodeToJPG(88));
            UnityEngine.Object.Destroy(world);
            UnityEngine.Object.Destroy(ui);
        }

        private static Texture2D Read(RenderTexture target)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var texture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            return texture;
        }
    }
}
