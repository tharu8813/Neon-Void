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

        public void Clear()
        {
            _layer?.Clear();
            _layer = null;
            _plates.Clear();
            _actors.Clear();
            _revision = -1;
            _camera = null;
        }

        public void Render(VisualElement layer, CombatActor player, bool covered)
        {
            if (_layer != layer)
            {
                Clear();
                _layer = layer;
            }
            if (_layer?.panel == null) return;
            _layer.style.display = covered || player == null || !player.IsAlive ? DisplayStyle.None : DisplayStyle.Flex;
            if (covered || player == null || !player.IsAlive) return;
            if (_camera == null || !_camera.isActiveAndEnabled) _camera = Camera.main;
            if (_camera == null) return;

            if (_revision != CombatActor.ActiveRosterRevision)
            {
                _revision = CombatActor.ActiveRosterRevision;
                CombatActor.CopyActiveHostiles(player.TeamId, _actors);
                _actors.Add(player);
            }

            foreach (CombatActor actor in _actors)
            {
                if (actor == null || !actor.IsAlive || actor.gameObject.scene != player.gameObject.scene) continue;
                bool isPlayer = actor == player;
                var body = actor.GetComponent<CharacterController>();
                float top = body != null && body.enabled ? body.bounds.max.y - actor.transform.position.y : 0f;
                Vector3 anchor = actor.transform.position + Vector3.up *
                    Mathf.Max(isPlayer ? 1.5f : 1.26f, top + 0.35f);
                Vector3 screen = _camera.WorldToScreenPoint(anchor);
                if (screen.z <= 0f || !_camera.pixelRect.Contains(new Vector2(screen.x, screen.y))) continue;

                if (!_plates.TryGetValue(actor.ActorId, out Plate plate))
                {
                    plate = new Plate(isPlayer, actor.GetComponent<EnemyAgent>());
                    _plates.Add(actor.ActorId, plate);
                    _layer.Add(plate.Root);
                }

                float now = Time.unscaledTime;
                if (!isPlayer && now >= plate.NextSightCheck)
                {
                    plate.NextSightCheck = now + 0.15f;
                    plate.InSight = CombatPhysicsQuery.HasClearPath(player.transform.position, actor.transform.position);
                }
                if (!isPlayer && !plate.InSight) continue;

                plate.Position(RuntimePanelUtils.CameraTransformWorldToPanel(_layer.panel, anchor, _camera), _layer);
                plate.Refresh(actor, now);
            }

            _removed.Clear();
            foreach (KeyValuePair<int, Plate> pair in _plates)
            {
                Plate plate = pair.Value;
                plate.Root.style.display = plate.Frame == Time.frameCount ? DisplayStyle.Flex : DisplayStyle.None;
                if (!CombatActor.TryFindActive(pair.Key, out CombatActor actor) || !actor.IsAlive)
                    _removed.Add(pair.Key);
            }
            foreach (int id in _removed)
            {
                _plates[id].Root.RemoveFromHierarchy();
                _plates.Remove(id);
            }
        }

        private sealed class Plate
        {
            public readonly VisualElement Root = new VisualElement { pickingMode = PickingMode.Ignore };
            private const int MaxVisibleChips = 4;
            private readonly VisualElement _health, _mana, _shield, _chips;
            private readonly Label _overflow, _healthText, _manaText;
            private readonly EnemyAgent _agent;
            private readonly List<StatusEffectId> _ordered = new List<StatusEffectId>();
            private readonly Dictionary<StatusEffectId, Label> _active = new Dictionary<StatusEffectId, Label>();
            private readonly List<StatusEffectId> _expired = new List<StatusEffectId>();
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
                Root.style.left = local.x - 64f;
                Root.style.top = local.y;
            }

            public void Refresh(CombatActor actor, float now)
            {
                _health.style.width = Length.Percent(actor.Health.Fraction * 100f);
                float shield = actor.Shields.Total;
                _shield.parent.style.display = shield > 0f ? DisplayStyle.Flex : DisplayStyle.None;
                _shield.style.width = Length.Percent(actor.Health.Max > 0f ?
                    Mathf.Clamp01(shield / actor.Health.Max) * 100f : 0f);
                Root.EnableInClassList("actor-vitals--warning", _agent != null && _agent.isActiveAndEnabled &&
                    (_agent.AttackWarning || _agent.LastIntent.ChargePhase == EnemyChargePhase.Telegraph));
                if (_mana != null)
                {
                    _mana.style.width = Length.Percent(actor.Mana.Fraction * 100f);
                    SetText(_healthText, $"HP {Mathf.CeilToInt(actor.Health.Current)}/{Mathf.CeilToInt(actor.Health.Max)}");
                    SetText(_manaText, $"MP {Mathf.CeilToInt(actor.Mana.Current)}/{Mathf.CeilToInt(actor.Mana.Max)}");
                }
                if (now < _nextStatusCheck || actor.Status == null) return;
                _nextStatusCheck = now + 0.12f;

                StatusContainer status = actor.Status;
                _expired.Clear();
                foreach (StatusEffectId id in _active.Keys)
                    if (!status.Has(id)) _expired.Add(id);
                foreach (StatusEffectId id in _expired)
                {
                    _active[id].RemoveFromHierarchy();
                    _active.Remove(id);
                }

                _ordered.Clear();
                foreach (StatusInstance instance in status.Instances)
                    if (!_ordered.Contains(instance.Id)) _ordered.Add(instance.Id);
                _ordered.Sort(CompareStatus);
                int shown = Mathf.Min(MaxVisibleChips, _ordered.Count);
                for (int i = 0; i < shown; i++)
                {
                    StatusEffectId id = _ordered[i];
                    if (!_active.TryGetValue(id, out Label chip))
                    {
                        chip = new Label { pickingMode = PickingMode.Ignore };
                        chip.AddToClassList("actor-vitals__chip");
                        chip.EnableInClassList("actor-vitals__chip--negative", (int)id >= 20);
                        chip.EnableInClassList("actor-vitals__chip--control", StatusCatalog.IsControlEffect(id));
                        _chips.Add(chip);
                        _active.Add(id, chip);
                    }

                    chip.style.display = DisplayStyle.Flex;
                    chip.BringToFront();
                    int count = status.StacksOf(id);
                    int ticks = status.RemainingTicksOf(id);
                    string time = (ticks / (float)DesignConstants.SimulationTicksPerSecond)
                        .ToString("0.0", CultureInfo.InvariantCulture);
                    SetText(chip, HudCombatDetails.StatusName(id) + (count > 1 ? $" ×{count}" : "") + " " + time + "s");
                }
                for (int i = shown; i < _ordered.Count; i++)
                    if (_active.TryGetValue(_ordered[i], out Label hidden)) hidden.style.display = DisplayStyle.None;
                _overflow.style.display = _ordered.Count > shown ? DisplayStyle.Flex : DisplayStyle.None;
                SetText(_overflow, "+" + (_ordered.Count - shown));
                _overflow.BringToFront();
            }

            private static void SetText(Label label, string text)
            {
                if (label.text != text) label.text = text;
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
