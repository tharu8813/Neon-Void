using System;
using System.Collections.Generic;
using NeonVoid.Combat;
using NeonVoid.Combat.AI;
using UnityEngine;

namespace NeonVoid.Missions
{
    /// <summary>One enemy a room holds, and whether it counts as a 정예.</summary>
    public readonly struct AreaRoomOccupant
    {
        public readonly CombatActor Actor;
        public readonly EnemyAgent Agent;

        public readonly bool IsElite;

        public AreaRoomOccupant(CombatActor actor, bool isElite)
        {
            Actor = actor;
            Agent = actor != null ? actor.GetComponent<EnemyAgent>() : null;
            IsElite = isElite;
        }
    }

    /// <summary>
    /// Keeps the room's enemies visible and hittable from the start. AI wakes when the player
    /// approaches in sight, enters, or lands a hit. Woken rooms keep their combat state.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AreaRoomGate : MonoBehaviour
    {
        private readonly List<AreaRoomOccupant> _occupants = new List<AreaRoomOccupant>();

        private Vector3 _centre;
        private float _halfWidthX;
        private float _halfWidthZ;
        private bool _subscribed;

        /// <summary>Raised once per enemy, when it dies. The area runtime pays for it.</summary>
        public event Action<AreaRoomGate, bool> EnemyKilled;

        /// <summary>Whether the room's AI has woken.</summary>
        public bool IsOpen { get; private set; }

        /// <summary>Enemies the room was built with.</summary>
        public int HeldCount => _occupants.Count;

        /// <summary>
        /// One of the room's occupants. Read-only: what a gate holds is decided when the area
        /// is built, and a room that could gain an occupant afterwards would have a count the
        /// 의뢰 XP budget never saw.
        /// </summary>
        public AreaRoomOccupant OccupantAt(int index) => _occupants[index];

        /// <summary>Enemies still standing.</summary>
        public int AliveCount
        {
            get
            {
                int alive = 0;
                for (int i = 0; i < _occupants.Count; ++i)
                {
                    if (_occupants[i].Actor != null && _occupants[i].Actor.IsAlive)
                        ++alive;
                }

                return alive;
            }
        }

        /// <summary>
        /// Names the room's footprint, on the XZ plane, and what it holds.
        /// <para>
        /// A footprint in world units rather than a cell rectangle, so neither this nor
        /// <see cref="HardwareAreaRuntime"/> has to know the layout's cell size or where the area
        /// was built - the builder knows both and does the conversion once.
        /// </para>
        /// Call it while this object is still deactivated.
        /// </summary>
        public void Configure(Vector3 centre, float halfWidthX, float halfWidthZ, IList<AreaRoomOccupant> occupants)
        {
            if (halfWidthX <= 0f || halfWidthZ <= 0f)
                throw new ArgumentOutOfRangeException(nameof(halfWidthX), "A room has a footprint.");

            _centre = centre;
            _halfWidthX = halfWidthX;
            _halfWidthZ = halfWidthZ;

            _occupants.Clear();
            if (occupants == null)
                return;

            for (int i = 0; i < occupants.Count; ++i)
            {
                if (occupants[i].Actor != null)
                    _occupants.Add(occupants[i]);
            }
        }

        private void Awake()
        {
            foreach (AreaRoomOccupant occupant in _occupants)
            {
                occupant.Actor.Died += OnOccupantDied;
                occupant.Actor.DamageTaken += OnOccupantDamaged;
            }

            _subscribed = true;
            Close();
        }

        private void OnDestroy()
        {
            if (!_subscribed)
                return;

            for (int i = 0; i < _occupants.Count; ++i)
            {
                CombatActor actor = _occupants[i].Actor;
                if (actor == null) continue;
                actor.Died -= OnOccupantDied;
                actor.DamageTaken -= OnOccupantDamaged;
            }

            _subscribed = false;
        }

        /// <summary>Whether a world position is inside this room, measured on the XZ plane.</summary>
        public bool Contains(Vector3 position) =>
            Mathf.Abs(position.x - _centre.x) <= _halfWidthX
            && Mathf.Abs(position.z - _centre.z) <= _halfWidthZ;

        /// <summary>True when an occupant is within sight and reaction distance.</summary>
        public bool CanWakeFrom(Vector3 position, float reach)
        {
            float dx = Mathf.Max(0f, Mathf.Abs(position.x - _centre.x) - _halfWidthX);
            float dz = Mathf.Max(0f, Mathf.Abs(position.z - _centre.z) - _halfWidthZ);
            if (dx * dx + dz * dz > reach * reach) return false;

            foreach (AreaRoomOccupant occupant in _occupants)
            {
                if (occupant.Actor == null || !occupant.Actor.IsAlive) continue;
                Vector3 target = occupant.Actor.transform.position;
                if ((target - position).sqrMagnitude <= reach * reach &&
                    CombatPhysicsQuery.HasClearPath(position, target))
                    return true;
            }
            return false;
        }

        public void Open()
        {
            if (IsOpen)
                return;

            IsOpen = true;
            foreach (AreaRoomOccupant occupant in _occupants)
                if (occupant.Agent != null && occupant.Actor.IsAlive)
                    occupant.Agent.enabled = true;

            if (_occupants.Count > 0)
                Debug.Log($"{name}: {_occupants.Count} enemy/enemies activated.", this);
        }

        private void Close()
        {
            IsOpen = false;
            foreach (AreaRoomOccupant occupant in _occupants)
                if (occupant.Agent != null)
                    occupant.Agent.enabled = false;
        }

        private void OnOccupantDamaged(CombatActor actor, DamageOutcome outcome)
        {
            if (!outcome.Nullified)
                Open();
        }

        private void OnOccupantDied(CombatActor actor)
        {
            for (int i = 0; i < _occupants.Count; ++i)
            {
                if (_occupants[i].Actor != actor)
                    continue;

                EnemyKilled?.Invoke(this, _occupants[i].IsElite);
                return;
            }
        }

        public override string ToString() =>
            $"{name} {(IsOpen ? "open" : "held")} {AliveCount}/{_occupants.Count} alive";
    }
}
