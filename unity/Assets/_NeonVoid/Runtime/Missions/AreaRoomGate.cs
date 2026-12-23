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

    /// <summary>One enemy waiting to arrive, and which arrival it belongs to.</summary>
    public readonly struct AreaRoomReserve
    {
        public readonly CombatActor Actor;
        public readonly EnemyAgent Agent;
        public readonly int Wave;

        public AreaRoomReserve(CombatActor actor, int wave)
        {
            Actor = actor;
            Agent = actor != null ? actor.GetComponent<EnemyAgent>() : null;
            Wave = wave;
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

        // --- arrivals ----------------------------------------------------------------------------

        /// <summary>[초안] an arrival never lands closer to the player than this if it can help it.</summary>
        public const float DraftArrivalClearanceUnits = 4f;

        /// <summary>[초안] how far outside the room the player may stand and still be fought for.</summary>
        public const float DraftArrivalReachUnits = 6f;

        private readonly List<AreaRoomReserve> _reserves = new List<AreaRoomReserve>();
        private readonly List<Vector3> _landing = new List<Vector3>();
        private int _waves, _warningTicks, _callAtAlive, _nextWave, _warningLeft;
        private bool _held, _cancelled;

        /// <summary>The floor was marked: where, and for how many ticks.</summary>
        public event Action<IReadOnlyList<Vector3>, int> ArrivalWarned;

        /// <summary>They are standing there now.</summary>
        public event Action<IReadOnlyList<Vector3>> Arrived;

        /// <summary>An arrival died. It pays no 의뢰 XP: the budget is the enemies the room began with.</summary>
        public event Action<AreaRoomGate, CombatActor> ReserveKilled;

        public int ReserveCount => _reserves.Count;
        public AreaRoomReserve ReserveAt(int index) => _reserves[index];
        public int WavesCalled => _nextWave;
        public bool IsWarning => _warningLeft > 0;
        public float WarningProgress => _warningTicks > 0 ? 1f - (float)_warningLeft / _warningTicks : 0f;

        /// <summary>Arrivals not yet killed, those still to come included.</summary>
        public int ReservesLeft
        {
            get
            {
                int left = 0;
                for (int i = 0; i < _reserves.Count; ++i)
                    if (_reserves[i].Wave < _nextWave ? IsStanding(_reserves[i]) || Landing(i) : !_cancelled) left++;
                return left;
            }
        }

        private bool Landing(int index) => _warningLeft > 0 && _reserves[index].Wave == _nextWave - 1;

        private static bool IsStanding(in AreaRoomReserve reserve) =>
            reserve.Actor != null && reserve.Actor.gameObject.activeSelf && reserve.Actor.IsAlive;

        /// <summary>Hands the room its arrivals. Call while this object is still deactivated.</summary>
        /// <param name="held">Wait for <see cref="ReleaseReserves"/>, as a room event asks.</param>
        public void ConfigureReserves(IList<AreaRoomReserve> reserves, int warningTicks, int callAtAlive, bool held)
        {
            _reserves.Clear();
            _waves = 0;
            foreach (AreaRoomReserve reserve in reserves)
            {
                if (reserve.Actor == null) continue;
                _reserves.Add(reserve);
                _waves = Mathf.Max(_waves, reserve.Wave + 1);
            }
            _warningTicks = Mathf.Max(1, warningTicks);
            _callAtAlive = Mathf.Max(0, callAtAlive);
            _held = held;
        }

        /// <summary>Starts the arrivals of a held room at once.</summary>
        public void ReleaseReserves(Vector3 player)
        {
            if (!_held) return;
            _held = false;
            Open();
            CallWave(player);
        }

        /// <summary>Nothing more will come. What has already landed stays.</summary>
        public void CancelReserves() => _cancelled = true;

        /// <summary>One simulation tick of the arrivals.</summary>
        public void TickReserves(Vector3 player)
        {
            if (_warningLeft > 0)
            {
                if (--_warningLeft == 0) Land();
                return;
            }
            if (!IsOpen || _held || _cancelled || _nextWave >= _waves) return;
            float dx = Mathf.Max(0f, Mathf.Abs(player.x - _centre.x) - _halfWidthX);
            float dz = Mathf.Max(0f, Mathf.Abs(player.z - _centre.z) - _halfWidthZ);
            if (dx * dx + dz * dz > DraftArrivalReachUnits * DraftArrivalReachUnits) return;

            int standing = 0;
            for (int i = 0; i < _occupants.Count; ++i)
                if (_occupants[i].Actor != null && _occupants[i].Actor.IsAlive)
                {
                    // A 정예 is a fight of its own. A wave on top of one is what killed new players.
                    if (_occupants[i].IsElite) return;
                    standing++;
                }
            for (int i = 0; i < _reserves.Count; ++i)
                if (IsStanding(_reserves[i])) standing++;
            if (standing <= _callAtAlive) CallWave(player);
        }

        private void CallWave(Vector3 player)
        {
            if (_nextWave >= _waves || _cancelled) return;
            int wave = _nextWave++;
            _landing.Clear();
            for (int i = 0; i < _reserves.Count; ++i)
            {
                if (_reserves[i].Wave != wave) continue;
                Vector3 at = _reserves[i].Actor.transform.position;
                if (Flat(at, player) < DraftArrivalClearanceUnits || IsTaken(at)) at = FarthestSpot(at, player);
                _landing.Add(at);
            }
            _warningLeft = _warningTicks;
            ArrivalWarned?.Invoke(_landing, _warningTicks);
        }

        /// <summary>Any arrival's spot in this room is a checked cell, so the swap stays on the floor.</summary>
        private Vector3 FarthestSpot(Vector3 own, Vector3 player)
        {
            Vector3 best = own;
            float farthest = IsTaken(own) ? -1f : Flat(own, player);
            for (int i = 0; i < _reserves.Count; ++i)
            {
                // One that has already landed has walked off its spot, so it names none.
                if (_reserves[i].Wave < _nextWave - 1) continue;
                Vector3 spot = _reserves[i].Actor.transform.position;
                float distance = Flat(spot, player);
                if (distance <= farthest || IsTaken(spot)) continue;
                farthest = distance;
                best = new Vector3(spot.x, own.y, spot.z);
            }
            return best;
        }

        private bool IsTaken(Vector3 at)
        {
            foreach (Vector3 spot in _landing)
                if (Flat(spot, at) < 1f) return true;
            return false;
        }

        private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        private void Land()
        {
            int next = 0;
            for (int i = 0; i < _reserves.Count; ++i)
            {
                if (_reserves[i].Wave != _nextWave - 1) continue;
                CombatActor actor = _reserves[i].Actor;
                actor.transform.position = _landing[next++];
                actor.gameObject.SetActive(true);
                if (_reserves[i].Agent != null) _reserves[i].Agent.enabled = true;
            }
            Arrived?.Invoke(_landing);
        }

        private void OnReserveDied(CombatActor actor) => ReserveKilled?.Invoke(this, actor);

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

        /// <summary>Enemies still to be beaten here. A held event's arrivals are not: nobody has to call them.</summary>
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

                return _held ? alive : alive + ReservesLeft;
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

            foreach (AreaRoomReserve reserve in _reserves)
                reserve.Actor.Died += OnReserveDied;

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

            for (int i = 0; i < _reserves.Count; ++i)
                if (_reserves[i].Actor != null) _reserves[i].Actor.Died -= OnReserveDied;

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
