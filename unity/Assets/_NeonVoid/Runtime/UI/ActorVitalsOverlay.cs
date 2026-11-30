using System.Collections.Generic;
using System.Globalization;
using NeonVoid.Combat.AI;
using NeonVoid.Core;
using NeonVoid.Combat;
using NeonVoid.Combat.Status;
using UnityEngine;
using UnityEngine.UIElements;

namespace NeonVoid.UI
{
    internal sealed class ActorVitalsOverlay
    {
        private readonly List<CombatActor> _actors = new List<CombatActor>();
        private readonly Dictionary<int, Plate> _plates = new Dictionary<int, Plate>();
        private readonly List<int> _removed = new List<int>();
        private VisualElement _layer;
        private long _revision = -1;
        private Camera _camera;
        private CombatActor _player;
        private readonly Dictionary<int, CharacterController> _bodies = new Dictionary<int, CharacterController>();

        public void Clear()
        {
            _layer?.Clear();
            _layer = null;
            _plates.Clear();
            _actors.Clear();
            _bodies.Clear();
            _revision = -1;
            _camera = null;
            _player = null;
        }

        public void Render(VisualElement layer, CombatActor player, bool covered)
        {
            // Unity's destroyed-object equality treats a retained destroyed reference as
            // null. Normalize it, then compare managed identity so an absent/replaced player
            // releases the old plates even when no further roster or camera work can run.
            if (player == null || !player.isActiveAndEnabled) player = null;
            if (_layer != layer || !ReferenceEquals(_player, player))
            {
                Clear();
                _layer = layer;
                _player = player;
            }

            // Maintain ownership even behind a modal or without a camera.
            if (player == null)
            {
                if (_layer != null) _layer.style.display = DisplayStyle.None;
                return;
            }
            if (_revision != CombatActor.ActiveRosterRevision)
            {
                _revision = CombatActor.ActiveRosterRevision;
                CombatActor.CopyActiveHostiles(player.TeamId, _actors);
                _actors.Add(player);
                _bodies.Clear();
                foreach (var actor in _actors)
                    if (actor != null) _bodies[actor.ActorId] = actor.GetComponent<CharacterController>();
            }
            _removed.Clear();
            foreach (var pair in _plates)
                if (!CombatActor.TryFindActive(pair.Key, out CombatActor actor) || !actor.IsAlive ||
                    actor.gameObject.scene != player.gameObject.scene ||
                    (actor != player && actor.TeamId == player.TeamId))
                    _removed.Add(pair.Key);
            foreach (int id in _removed)
            {
                _plates[id].Root.RemoveFromHierarchy();
                _plates.Remove(id);
            }

            if (_layer?.panel == null) return;
            bool visible = !covered && player.IsAlive;
            var display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (_layer.style.display.value != display) _layer.style.display = display;
            if (!visible) return;
            if (_camera == null || !_camera.isActiveAndEnabled) _camera = Camera.main;
            if (_camera == null)
            {
                foreach (var plate in _plates.Values) plate.SetVisible(false);
                return;
            }

            float now = Time.unscaledTime;
            int frame = Time.frameCount;
            Vector3 playerPosition = player.transform.position;
            foreach (CombatActor actor in _actors)
            {
                if (actor == null || !actor.IsAlive || actor.gameObject.scene != player.gameObject.scene) continue;
                bool isPlayer = actor == player;
                _bodies.TryGetValue(actor.ActorId, out CharacterController body);
                Vector3 position = actor.transform.position;
                float top = body != null && body.enabled ? body.bounds.max.y - position.y : 0f;
                Vector3 anchor = position + Vector3.up * Mathf.Max(isPlayer ? 1.5f : 1.26f, top + 0.35f);
                Vector3 screen = _camera.WorldToScreenPoint(anchor);
                if (screen.z <= 0f || !_camera.pixelRect.Contains(new Vector2(screen.x, screen.y))) continue;

                if (!_plates.TryGetValue(actor.ActorId, out Plate plate))
                {
                    plate = new Plate(isPlayer, actor.GetComponent<EnemyAgent>());
                    _plates.Add(actor.ActorId, plate);
                    _layer.Add(plate.Root);
                }

                if (!isPlayer && now >= plate.NextSightCheck)
                {
                    // Spread initial checks over the same 150 ms interval, without hiding
                    // the first result or consuming gameplay random numbers.
                    float interval = plate.NextSightCheck == 0f
                        ? 0.075f + (actor.ActorId % 7) * 0.0125f : 0.15f;
                    plate.NextSightCheck = now + interval;
                    plate.InSight = CombatPhysicsQuery.HasClearPath(playerPosition, position);
                }
                if (!isPlayer && !plate.InSight) continue;

                plate.Position(RuntimePanelUtils.ScreenToPanel(_layer.panel,
                    new Vector2(screen.x, Screen.height - screen.y)), _layer);
                plate.Refresh(actor, now);
            }

            foreach (Plate plate in _plates.Values) plate.SetVisible(plate.Frame == frame);
        }

        private sealed class Plate
        {
            public readonly VisualElement Root = new VisualElement { pickingMode = PickingMode.Ignore };
            private const int MaxVisibleChips = 4;
            private readonly VisualElement _health, _mana, _shield, _chips;
            private readonly Label _overflow, _healthText, _manaText;
            private readonly EnemyAgent _agent;
            private readonly List<StatusEffectId> _ordered = new List<StatusEffectId>();
            private StatusContainer _orderedStatus;
            private long _orderedRevision = -1;
            private Vector2 _lastPosition = new Vector2(float.NaN, float.NaN);
            private readonly Label[] _slots = new Label[MaxVisibleChips];
            private readonly StatusEffectId[] _slotIds = new StatusEffectId[MaxVisibleChips];
            private readonly int[] _slotStacks = new int[MaxVisibleChips];
            private readonly int[] _slotTenths = new int[MaxVisibleChips];
            private int _overflowCount = -1;
            private int _hp = -1, _maxHp = -1, _mp = -1, _maxMp = -1;
            private float _hpFraction = -1f, _mpFraction = -1f, _shieldFraction = -1f;
            private bool _shieldVisible, _warning, _visible = true;
            private float _nextStatusCheck;
            public float NextSightCheck;
            public bool InSight;
            public int Frame = -1;

            public Plate(bool player, EnemyAgent agent)
            {
                _agent = agent;
                Root.AddToClassList("actor-vitals");
                Root.EnableInClassList("actor-vitals--player", player);
                _chips = new VisualElement { pickingMode = PickingMode.Ignore };
                _chips.AddToClassList("actor-vitals__chips");
                Root.Add(_chips);
                _overflow = new Label { pickingMode = PickingMode.Ignore };
                for (int i = 0; i < MaxVisibleChips; i++)
                {
                    var chip = new Label { pickingMode = PickingMode.Ignore };
                    chip.AddToClassList("actor-vitals__chip");
                    chip.style.display = DisplayStyle.None;
                    _slots[i] = chip;
                    _chips.Add(chip);
                }
                _overflow.AddToClassList("actor-vitals__chip");
                _overflow.style.display = DisplayStyle.None;
                _chips.Add(_overflow);
                _health = AddBar(player ? "actor-vitals__hp--player" : "actor-vitals__hp");
                _shield = AddBar("actor-vitals__shield");
                _shield.parent.style.display = DisplayStyle.None;
                if (player)
                {
                    _healthText = new Label { pickingMode = PickingMode.Ignore };
                    _healthText.AddToClassList("actor-vitals__amount");
                    Root.Add(_healthText);
                    _mana = AddBar("actor-vitals__mp");
                    _manaText = new Label { pickingMode = PickingMode.Ignore };
                    _manaText.AddToClassList("actor-vitals__amount");
                    Root.Add(_manaText);
                }
            }

            private VisualElement AddBar(string colorClass)
            {
                var track = new VisualElement { pickingMode = PickingMode.Ignore };
                track.AddToClassList("actor-vitals__track");
                var fill = new VisualElement { pickingMode = PickingMode.Ignore };
                fill.AddToClassList("actor-vitals__fill");
                fill.AddToClassList(colorClass);
                track.Add(fill);
                Root.Add(track);
                return fill;
            }

            public void Position(Vector2 panelPosition, VisualElement layer)
            {
                Frame = Time.frameCount;
                Vector2 local = layer.WorldToLocal(panelPosition);
                if (!float.IsNaN(Root.resolvedStyle.height))
                    local.y -= Root.resolvedStyle.height;
                if (_lastPosition.x != local.x)
                    Root.style.left = local.x - 64f;
                if (_lastPosition.y != local.y)
                    Root.style.top = local.y;
                _lastPosition = local;
            }

            public void SetVisible(bool visible)
            {
                if (_visible == visible) return;
                _visible = visible;
                Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }

            private static void Fill(VisualElement bar, float value, ref float previous)
            {
                if (previous == value) return;
                previous = value;
                bar.style.width = Length.Percent(value * 100f);
            }

            public void Refresh(CombatActor actor, float now)
            {
                Fill(_health, actor.Health.Fraction, ref _hpFraction);
                float shield = actor.Shields.Total;
                if (_shieldVisible != (shield > 0f))
                {
                    _shieldVisible = shield > 0f;
                    _shield.parent.style.display = _shieldVisible ? DisplayStyle.Flex : DisplayStyle.None;
                }
                Fill(_shield, actor.Health.Max > 0f ? Mathf.Clamp01(shield / actor.Health.Max) : 0f,
                    ref _shieldFraction);
                bool warning = _agent != null && _agent.isActiveAndEnabled &&
                    (_agent.AttackWarning || _agent.LastIntent.ChargePhase == EnemyChargePhase.Telegraph);
                if (_warning != warning)
                {
                    _warning = warning;
                    Root.EnableInClassList("actor-vitals--warning", warning);
                }
                if (_mana != null)
                {
                    Fill(_mana, actor.Mana.Fraction, ref _mpFraction);
                    Amount(_healthText, "HP", actor.Health.Current, actor.Health.Max, ref _hp, ref _maxHp);
                    Amount(_manaText, "MP", actor.Mana.Current, actor.Mana.Max, ref _mp, ref _maxMp);
                }
                StatusContainer status = actor.Status;
                // Timer-only ticks do not change membership or priority. Continue
                // reading live durations below, including refreshes of an existing effect.
                long revision = status != null ? status.Revision : -1;
                bool changed = !ReferenceEquals(_orderedStatus, status) || _orderedRevision != revision;
                if (!changed && now < _nextStatusCheck) return;
                _nextStatusCheck = now + 0.12f;
                if (changed)
                {
                    _orderedStatus = status;
                    _orderedRevision = revision;
                    _ordered.Clear();
                    if (status != null)
                    {
                        var instances = status.Instances;
                        for (int i = 0; i < instances.Count; i++)
                            if (!_ordered.Contains(instances[i].Id)) _ordered.Add(instances[i].Id);
                        _ordered.Sort(CompareStatus);
                    }
                }
                int shown = Mathf.Min(MaxVisibleChips, _ordered.Count);
                for (int i = 0; i < MaxVisibleChips; i++)
                {
                    var chip = _slots[i];
                    if (i >= shown)
                    {
                        if (_slotStacks[i] != 0)
                        {
                            _slotStacks[i] = 0;
                            chip.style.display = DisplayStyle.None;
                        }
                        continue;
                    }

                    var id = _ordered[i];
                    int count = status.StacksOf(id);
                    int tenths = Mathf.RoundToInt(status.RemainingTicksOf(id) *
                        (10f / DesignConstants.SimulationTicksPerSecond));
                    if (_slotStacks[i] == 0 || _slotIds[i] != id)
                    {
                        chip.style.display = DisplayStyle.Flex;
                        chip.EnableInClassList("actor-vitals__chip--negative", (int)id >= 20);
                        chip.EnableInClassList("actor-vitals__chip--control", StatusCatalog.IsControlEffect(id));
                    }
                    if (_slotIds[i] != id || _slotStacks[i] != count || _slotTenths[i] != tenths)
                    {
                        chip.text = HudCombatDetails.StatusName(id) + (count > 1 ? $" ×{count}" : "") +
                            " " + (tenths / 10f).ToString("0.0", CultureInfo.InvariantCulture) + "s";
                        _slotIds[i] = id;
                        _slotStacks[i] = count;
                        _slotTenths[i] = tenths;
                    }
                }
                int overflow = _ordered.Count - shown;
                if (_overflowCount != overflow)
                {
                    _overflowCount = overflow;
                    _overflow.style.display = overflow > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                    _overflow.text = "+" + overflow;
                }
            }

            private static void Amount(Label label, string unit, float current, float max, ref int last, ref int lastMax)
            {
                int value = Mathf.CeilToInt(current), maximum = Mathf.CeilToInt(max);
                if (last == value && lastMax == maximum) return;
                last = value;
                lastMax = maximum;
                label.text = $"{unit} {value}/{maximum}";
            }

            private static int CompareStatus(StatusEffectId a, StatusEffectId b)
            {
                int Priority(StatusEffectId id) => StatusCatalog.IsControlEffect(id) ? 0 : (int)id >= 20 ? 1 : 2;
                int order = Priority(a).CompareTo(Priority(b));
                return order != 0 ? order : ((int)a).CompareTo((int)b);
            }
        }
    }
}
