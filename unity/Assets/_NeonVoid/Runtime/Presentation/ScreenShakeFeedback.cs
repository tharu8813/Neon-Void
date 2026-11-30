using System.Collections.Generic;
using NeonVoid.Combat;
using NeonVoid.Combat.AI;
using NeonVoid.Player;
using NeonVoid.Plugins;
using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// Which combat events shake the camera, and how hard. The strengths are the Python
    /// reference's own (game.py), in its pixels; <see cref="ScreenShake"/> converts them.
    /// </summary>
    public static class ShakeStrength
    {
        public const float PlayerHitLanded = 1.6f;  // game.py: hit_enemy
        public const float Dash = 2.2f;             // game.py: dash
        public const float Explosion = 3.2f;        // game.py: explode
        public const float EnemyKilled = 5f;        // game.py: kill (non-boss)
        public const float PlayerHurt = 12f;        // game.py: hurt_player
        public const float BossPhase = 15f;         // game.py: boss phase change
        public const float PlayerDied = 22f;        // game.py: player death
        public const float BossKilled = 26f;        // game.py: boss kill
    }

    /// <summary>
    /// Listens to what already happened in combat and kicks <see cref="ScreenShake"/>. Reads
    /// resolved outcomes only; nothing here can change one.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScreenShakeFeedback : MonoBehaviour
    {
        [Tooltip("The shake to kick. The main camera's when left empty.")]
        [SerializeField] private ScreenShake shake;

        [Tooltip("The vaccine. Found from the player driver when left empty.")]
        [SerializeField] private CombatActor player;

        private PlayerSimulationDriver _driver;
        private Hitstop _hitstop;
        private NeonVoid.UI.ScreenEffectsOverlay _overlay;

        // Found on first use: the HUD that owns it may wake after this does.
        private NeonVoid.UI.ScreenEffectsOverlay Overlay =>
            _overlay != null ? _overlay : (_overlay = FindFirstObjectByType<NeonVoid.UI.ScreenEffectsOverlay>());
        private PluginProcDirector _procs;
        private readonly Dictionary<AreaBossBrain, System.Action<BossPhase>> _bosses =
            new Dictionary<AreaBossBrain, System.Action<BossPhase>>();

        public int TrackedBossCount => _bosses.Count;

        public void Configure(ScreenShake target, CombatActor vaccine)
        {
            shake = target;
            player = vaccine;
        }

        private void OnEnable()
        {
            if (shake == null)
                shake = ScreenShake.Main;
            _driver = FindFirstObjectByType<PlayerSimulationDriver>();
            if (player == null && _driver != null)
                player = _driver.GetComponent<CombatActor>();
            if (_procs == null && player != null)
                _procs = player.GetComponent<PluginProcDirector>();

            if (_driver != null) _driver.DashStarted += OnDash;
            if (player != null)
            {
                player.DamageTaken += OnPlayerHurt;
                player.HitLanded += OnHit;
                player.Died += OnPlayerDied;
            }
            if (_procs != null) _procs.ProcSound += OnProc;
            CombatActor.AnyDamageTaken += OnAnyDamage;
            _hitstop = GetComponent<Hitstop>();
        }

        private void OnDisable()
        {
            if (_driver != null) _driver.DashStarted -= OnDash;
            if (player != null)
            {
                player.DamageTaken -= OnPlayerHurt;
                player.HitLanded -= OnHit;
                player.Died -= OnPlayerDied;
            }
            if (_procs != null) _procs.ProcSound -= OnProc;
            CombatActor.AnyDamageTaken -= OnAnyDamage;

            foreach (var entry in _bosses)
            {
                if (entry.Key == null) continue;
                entry.Key.PhaseChanged -= entry.Value;
                entry.Key.Deactivated -= ForgetBoss;
            }
            _bosses.Clear();
        }

        private void Kick(float strength)
        {
            if (shake == null)
                shake = ScreenShake.Main;
            if (shake != null)
                shake.Kick(strength);
        }

        private void OnDash(PlayerMotionState state) => Kick(ShakeStrength.Dash);

        private void OnHit(HitReport hit)
        {
            if (hit.Landed)
                Kick(ShakeStrength.PlayerHitLanded);
        }

        private void OnPlayerHurt(CombatActor actor, DamageOutcome outcome)
        {
            if (outcome.HealthRemoved > 0f && !outcome.Killed)
            {
                Kick(ShakeStrength.PlayerHurt);
                if (_hitstop != null) _hitstop.Request(Hitstop.PlayerHurt);
            }
        }

        private void OnPlayerDied(CombatActor actor) => Kick(ShakeStrength.PlayerDied);

        private void OnProc(AudioCue cue)
        {
            if (cue == AudioCue.Explosion)
                Kick(ShakeStrength.Explosion);
        }

        private bool IsLocalHostile(CombatActor actor) =>
            player != null && actor != null && actor != player &&
            player.IsHostileTo(actor) && actor.gameObject.scene == player.gameObject.scene;

        private void WatchBoss(AreaBossBrain boss)
        {
            if (boss == null || !boss.isActiveAndEnabled || _bosses.ContainsKey(boss)) return;
            System.Action<BossPhase> handler = phase => OnBossPhase(boss, phase);
            _bosses.Add(boss, handler);
            boss.PhaseChanged += handler;
            boss.Deactivated += ForgetBoss;
        }

        private void ForgetBoss(AreaBossBrain boss)
        {
            if (ReferenceEquals(boss, null) || !_bosses.TryGetValue(boss, out var handler)) return;
            _bosses.Remove(boss);
            boss.PhaseChanged -= handler;
            boss.Deactivated -= ForgetBoss;
        }

        private void OnAnyDamage(CombatActor actor, DamageOutcome outcome)
        {
            if (actor == null || actor == player || outcome.HealthRemoved <= 0f)
                return;

            AreaBossBrain boss = actor.GetComponent<AreaBossBrain>();
            if (!IsLocalHostile(actor))
            {
                ForgetBoss(boss);
                return;
            }

            if (!outcome.Killed)
            {
                WatchBoss(boss);
                return;
            }

            ForgetBoss(boss);
            // A confirmed hostile defeat in the player's scene, not an awarded kill/XP.
            CombatBurstVisual.Defeat(player, actor.transform.position, boss != null);

            Kick(boss != null ? ShakeStrength.BossKilled : ShakeStrength.EnemyKilled);
            if (_hitstop != null) _hitstop.Request(boss != null ? Hitstop.BossKilled : Hitstop.EnemyKilled);
            if (boss != null && Overlay != null)                                   // game.py: "BOSS DOWN"
            {
                Overlay.Pop(actor.transform.position, "BOSS DOWN", NeonVoid.UI.ScreenEffectsOverlay.Gold, 1.4f);
                Overlay.Flash(NeonVoid.UI.ScreenEffectsOverlay.Gold, 0.25f);
            }
        }

        private void OnBossPhase(AreaBossBrain boss, BossPhase phase)
        {
            if (boss == null || !boss.isActiveAndEnabled || !IsLocalHostile(boss.Boss) ||
                !boss.Boss.IsAlive)
            {
                ForgetBoss(boss);
                return;
            }
            Kick(ShakeStrength.BossPhase);
            if (phase == BossPhase.Overclocked && Overlay != null)
                Overlay.Pop(boss.transform.position, "OVERCLOCK", NeonVoid.UI.ScreenEffectsOverlay.Boss, 1.2f);
        }
    }
}
