using NeonVoid.Combat;
using NeonVoid.Presentation;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace NeonVoid.UI
{
    /// <summary>One non-interactive, reusable label per buffer slot. No scene actor polling.</summary>
    public sealed class CombatDamageOverlay
    {
        private readonly DamageNumberBuffer _buffer = new DamageNumberBuffer();
        private readonly Label[] _labels = new Label[DamageNumberBuffer.Capacity];
        private readonly double[] _displayedTotals = new double[DamageNumberBuffer.Capacity];
        private readonly int[] _displayedHits = new int[DamageNumberBuffer.Capacity];
        private readonly float[] _displayedStarts = new float[DamageNumberBuffer.Capacity];
        private readonly DamageType[] _displayedTypes = new DamageType[DamageNumberBuffer.Capacity];
        private readonly bool[] _displayedCrits = new bool[DamageNumberBuffer.Capacity];
        private readonly bool[] _displayedShields = new bool[DamageNumberBuffer.Capacity];
        private readonly bool[] _displayedHealing = new bool[DamageNumberBuffer.Capacity];
        private VisualElement _layer, _root;
        private readonly bool[] _visible = new bool[DamageNumberBuffer.Capacity];
        private int _visibleCount;
        private Camera _camera;
        private Scene _scene;

        public void Enable(Scene scene)
        {
            Disable();
            _scene = scene;
            CombatActor.AnyDamageTaken += OnDamage;
            CombatActor.AnyHealthRestored += OnHeal;
        }

        public void Disable()
        {
            CombatActor.AnyDamageTaken -= OnDamage;
            CombatActor.AnyHealthRestored -= OnHeal;
            _buffer.Clear();
            ReleaseLabels();
            _camera = null;
            _root = null;
        }

        private void OnDamage(CombatActor actor, DamageOutcome outcome)
        {
            if (!PresentationOptions.DamageNumbers || actor == null || actor.gameObject.scene != _scene) return;
            // Capture position before the death reaction squashes the actor. A lethal
            // hit is still real damage and its label does not require a live target.
            _buffer.Add(actor.ActorId, actor.transform.position + Vector3.up * 1.57f,
                outcome, Time.unscaledTime);
        }

        private void OnHeal(CombatActor actor, float restored)
        {
            if (!PresentationOptions.DamageNumbers || actor == null || actor.gameObject.scene != _scene) return;
            _buffer.AddHealing(actor.ActorId, actor.transform.position + Vector3.up * 1.57f,
                restored, Time.unscaledTime);
        }

        private void ReleaseLabels()
        {
            for (int i = 0; i < _labels.Length; i++)
            {
                if (_labels[i] != null) _labels[i].RemoveFromHierarchy();
                _labels[i] = null;
                _displayedHits[i] = 0;
                _visible[i] = false;
            }
            _visibleCount = 0;
            _layer = null;
        }

        public void Render(VisualElement root, bool covered = false)
        {
            // Rebind on root replacement or a detached layer. Keep pooled labels across
            // option toggles, but never keep references to a replaced visual tree.
            if (_root != root || (_layer != null && _layer.panel == null))
            {
                ReleaseLabels();
                _root = root;
            }
            if (covered || !PresentationOptions.DamageNumbers)
            {
                _buffer.Clear();
                HideAll();
                return;
            }
            float now = Time.unscaledTime;
            _buffer.Expire(now);
            if (_buffer.ActiveCount == 0)
            {
                HideAll();
                return;
            }
            if (_layer == null) _layer = root?.Q<VisualElement>("combatDamageLayer");
            if (_layer == null || _layer.panel == null) return;
            if (_camera == null || !_camera.isActiveAndEnabled) _camera = Camera.main;

            for (int i = 0; i < _labels.Length; i++)
            {
                var entry = _buffer.At(i);
                if (!entry.Active || _camera == null || !_camera.isActiveAndEnabled)
                {
                    Hide(i);
                    continue;
                }

                Vector3 screen = _camera.WorldToScreenPoint(entry.Position);
                if (screen.z <= 0f || !_camera.pixelRect.Contains(new Vector2(screen.x, screen.y)))
                {
                    Hide(i);
                    continue;
                }

                Vector2 panel = RuntimePanelUtils.ScreenToPanel(_layer.panel,
                    new Vector2(screen.x, Screen.height - screen.y));
                Vector2 local = _layer.WorldToLocal(panel);
                float progress = Mathf.Clamp01((now - entry.StartedAt) / DamageNumberBuffer.LifetimeSeconds);
                if (_labels[i] == null)
                {
                    var label = new Label { pickingMode = PickingMode.Ignore };
                    label.AddToClassList("combat-damage-number");
                    _layer.Add(label);
                    _labels[i] = label;
                }
                var current = _labels[i];
                if (_displayedHits[i] != entry.Hits || _displayedTotals[i] != entry.Total ||
                    _displayedStarts[i] != entry.StartedAt || _displayedTypes[i] != entry.Type ||
                    _displayedCrits[i] != entry.Critical || _displayedShields[i] != entry.ShieldOnly ||
                    _displayedHealing[i] != entry.Healing)
                {
                    current.text = DamageNumberBuffer.Format(entry);
                    current.EnableInClassList("combat-damage-number--crit", entry.Critical);
                    current.style.color = entry.Healing ? new Color(0.42f, 1f, 0.63f) :
                        entry.ShieldOnly ? new Color(0.42f, 0.89f, 1f) :
                        entry.Critical ? new Color(1f, 0.85f, 0.38f) :
                        entry.Type == DamageType.Magic ? new Color(0.68f, 0.85f, 1f) :
                        entry.Type == DamageType.True ? Color.white : new Color(1f, 0.73f, 0.61f);
                    _displayedHits[i] = entry.Hits;
                    _displayedTotals[i] = entry.Total;
                    _displayedStarts[i] = entry.StartedAt;
                    _displayedTypes[i] = entry.Type;
                    _displayedCrits[i] = entry.Critical;
                    _displayedShields[i] = entry.ShieldOnly;
                    _displayedHealing[i] = entry.Healing;
                }

                // Slot-based staggering reduces overlaps without nondeterministic RNG.
                current.style.left = local.x - 82f + (i % 3 - 1) * 19f;
                current.style.top = local.y - 32f - progress * PresentationOptions.DamageNumberRise - (i % 4) * 12f;
                current.style.opacity = PresentationOptions.ReducedMotion ? 1f :
                    1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, progress));
                if (!_visible[i])
                {
                    current.style.display = DisplayStyle.Flex;
                    _visible[i] = true;
                    _visibleCount++;
                }
            }
        }

        private void HideAll()
        {
            if (_visibleCount == 0) return;
            for (int i = 0; i < _labels.Length; i++) Hide(i);
        }

        private void Hide(int index)
        {
            if (!_visible[index]) return;
            if (_labels[index] != null) _labels[index].style.display = DisplayStyle.None;
            _visible[index] = false;
            _visibleCount--;
        }
    }
}
