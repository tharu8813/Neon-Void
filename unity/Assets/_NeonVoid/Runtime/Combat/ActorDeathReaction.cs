using UnityEngine;

namespace NeonVoid.Combat
{
    /// <summary>
    /// What happens to a body in the scene when its actor dies: it stops taking part in
    /// physics, and it looks dead.
    /// <para>
    /// <b>Why the corpse stops colliding.</b> Until this existed a dead enemy kept its
    /// CharacterController, so it stayed a solid, invisible wall: the player could be cornered
    /// by something that could no longer be killed or pushed, and shots stopped on it. The
    /// rules said it was dead and the scene disagreed.
    /// </para>
    /// <para>
    /// <b>Why the body is not destroyed.</b> What a dead enemy leaves behind - a drop, a
    /// plugin card, nothing at all - is reward policy, and docs/04 puts rewards behind an
    /// approved save commit. Destroying the object here would quietly settle that question. The
    /// body is parked instead, which decides nothing.
    /// </para>
    /// </summary>
    [RequireComponent(typeof(CombatActor))]
    public sealed class ActorDeathReaction : MonoBehaviour
    {
        [Header("Corpse")]
        [Tooltip("[초안] how flat the body is squashed. Presentation only.")]
        [SerializeField, Range(0.05f, 1f)] private float corpseHeightScale = 0.25f;

        [Tooltip("Optional. Assigned instead of the living material, as a shared material " +
                 "so no per-corpse instance is allocated.")]
        [SerializeField] private Material corpseMaterial;

        private CombatActor _actor;
        private bool _reacted;
        private Vector3 _livingScale;
        private Material _livingMaterial;
        private bool _remembered;
        private Collider[] _parkedColliders;
        private bool[] _wasEnabled;

        private void Awake() => _actor = GetComponent<CombatActor>();

        private void OnEnable()
        {
            if (_actor == null)
                return;

            _actor.Died += OnDied;
            _actor.Revived += OnRevived;

            // A disabled reaction can miss a death or revive. Reconcile once when
            // it returns, including objects temporarily inactive during recovery.
            if (_actor.IsAlive)
                OnRevived(_actor);
            else
                OnDied(_actor);
        }

        private void OnDisable()
        {
            if (_actor == null)
                return;

            _actor.Died -= OnDied;
            _actor.Revived -= OnRevived;
        }

        private void OnDied(CombatActor actor)
        {
            // Died is documented as raised once, but a body may only be parked once in any
            // case: a second pass would squash an already squashed corpse.
            // A synchronous save acknowledgement can revive the actor before a later
            // Died subscriber runs. Never park a living actor on that stale notification.
            if (_reacted || actor.IsAlive)
                return;
            _reacted = true;

            Remember();
            StopTakingPartInPhysics();
            LookDead();
        }

        /// <summary>
        /// Puts the body back: physics on, the living shape and material returned.
        /// <para>
        /// The living scale and material are remembered when the body is parked rather than
        /// read at Awake, because whatever set them may have done so after Awake - a generated
        /// area sizes its bodies as it spawns them - and a revive that restored a prefab's
        /// scale would resurrect the player at the wrong size.
        /// </para>
        /// </summary>
        private void OnRevived(CombatActor actor)
        {
            if (!_reacted)
                return;

            // Restore the living transform before turning on collision.
            LookAliveAgain();
            TakePartInPhysicsAgain();
            _reacted = false;
            // The next life may have a different scale/material. Capture its own
            // living appearance on its next death, not the first life's snapshot.
            _remembered = false;
            _livingMaterial = null;
        }

        private void Remember()
        {
            if (_remembered)
                return;

            _livingScale = transform.localScale;

            var renderer = GetComponent<Renderer>();
            _livingMaterial = renderer != null ? renderer.sharedMaterial : null;
            _remembered = true;
        }

        private void TakePartInPhysicsAgain()
        {
            if (_parkedColliders == null) return;
            for (int i = 0; i < _parkedColliders.Length; ++i)
            {
                Collider collider = _parkedColliders[i];
                if (collider != null && !(collider is CharacterController))
                    collider.enabled = _wasEnabled[i];
            }
            for (int i = 0; i < _parkedColliders.Length; ++i)
            {
                Collider collider = _parkedColliders[i];
                if (collider != null && collider is CharacterController)
                    collider.enabled = _wasEnabled[i];
            }
            _parkedColliders = null;
            _wasEnabled = null;
        }

        private void LookAliveAgain()
        {
            if (!_remembered)
                return;

            Vector3 squashed = transform.localScale;
            Vector3 position = transform.position;
            position.y += _livingScale.y - squashed.y;
            transform.position = position;
            transform.localScale = _livingScale;

            // Null is also a legitimate original shared material.
            var renderer = GetComponent<Renderer>();
            if (renderer != null)
                renderer.sharedMaterial = _livingMaterial;
        }

        /// <summary>
        /// Disables the controller and every collider on the body. The CharacterController is a
        /// collider too, so leaving it enabled is what made corpses solid.
        /// </summary>
        private void StopTakingPartInPhysics()
        {
            _parkedColliders = GetComponentsInChildren<Collider>(includeInactive: true);
            _wasEnabled = new bool[_parkedColliders.Length];
            for (int i = 0; i < _parkedColliders.Length; ++i)
            {
                _wasEnabled[i] = _parkedColliders[i].enabled;
                _parkedColliders[i].enabled = false;
            }
        }

        private void LookDead()
        {
            Vector3 scale = transform.localScale;
            float livingHeight = scale.y;
            scale.y *= corpseHeightScale;
            transform.localScale = scale;

            // Squashing a centred primitive leaves it floating; drop it by what it lost.
            Vector3 position = transform.position;
            position.y -= livingHeight - scale.y;
            transform.position = position;

            if (corpseMaterial == null)
                return;

            var renderer = GetComponent<Renderer>();
            if (renderer != null)
                renderer.sharedMaterial = corpseMaterial;
        }
    }
}
