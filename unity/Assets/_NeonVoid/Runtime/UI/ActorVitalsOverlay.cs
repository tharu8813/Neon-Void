using System.Collections.Generic;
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
            _layer.style.display = covered ? DisplayStyle.None : DisplayStyle.Flex;
            if (covered || player == null) return;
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
                Vector3 anchor = actor.transform.position + Vector3.up * (isPlayer ? 1.5f : 1.26f);
                Vector3 screen = _camera.WorldToScreenPoint(anchor);
                if (screen.z <= 0f || !_camera.pixelRect.Contains(new Vector2(screen.x, screen.y))) continue;

                if (!_plates.TryGetValue(actor.ActorId, out Plate plate))
                {
                    plate = new Plate(isPlayer);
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
            private readonly VisualElement _health, _mana, _chips;
            private readonly Dictionary<StatusEffectId, Label> _active = new Dictionary<StatusEffectId, Label>();
            private readonly List<StatusEffectId> _expired = new List<StatusEffectId>();
            private float _nextStatusCheck;
            public float NextSightCheck;
            public bool InSight;
            public int Frame = -1;

            public Plate(bool player)
            {
                Root.AddToClassList("actor-vitals");
                Root.EnableInClassList("actor-vitals--player", player);
                _chips = new VisualElement { pickingMode = PickingMode.Ignore };
                _chips.AddToClassList("actor-vitals__chips");
                Root.Add(_chips);
                _health = AddBar(player ? "actor-vitals__hp--player" : "actor-vitals__hp");
                if (player) _mana = AddBar("actor-vitals__mp");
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
                if (_mana != null) _mana.style.width = Length.Percent(actor.Mana.Fraction * 100f);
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

                foreach (StatusInstance instance in status.Instances)
                {
                    StatusEffectId id = instance.Id;
                    if (!_active.TryGetValue(id, out Label chip))
                    {
                        chip = new Label { pickingMode = PickingMode.Ignore };
                        chip.AddToClassList("actor-vitals__chip");
                        chip.EnableInClassList("actor-vitals__chip--negative", (int)id >= 20);
                        _chips.Add(chip);
                        _active.Add(id, chip);
                    }

                    int count = status.StacksOf(id);
                    string text = HudCombatDetails.StatusName(id) + (count > 1 ? $" ×{count}" : "");
                    if (chip.text != text) chip.text = text;
                }
            }
        }
    }
}
