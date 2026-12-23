using System.Collections.Generic;
using NeonVoid.Presentation;
using UnityEngine;
using UnityEngine.UIElements;

namespace NeonVoid.UI
{
    /// <summary>
    /// Everything on the HUD that moves. It only watches what the controller has already decided
    /// (which panels carry the hidden class, what a bar's value is) and never changes either, so
    /// a screen is open and clickable on the frame it opens and closed on the frame it closes.
    /// While 동작 줄이기 is on nothing moves and every element keeps its resting style.
    /// </summary>
    public sealed class HudMotion
    {
        private const string Hidden = "hidden";
        private const string MotionClass = "motion";
        private const float ScreenSeconds = 0.20f;
        private const float PanelSeconds = 0.26f;
        private const float CardSeconds = 0.32f;
        private const float CardStagger = 0.07f;
        private const float PopSeconds = 0.24f;
        private const float GhostHoldSeconds = 0.35f;
        private const float GhostPerSecond = 0.55f;
        private const float LowHealth = 0.30f;

        private sealed class Reveal
        {
            public VisualElement Watch, Move;
            public Vector2 From;
            public float Scale = 1f, Seconds, T = 1f;
            public bool Fade, Shown;
        }

        private sealed class Ghost
        {
            public ProgressBar Bar;
            public VisualElement Trail;
            public float Value = -1f, Hold;
        }

        private sealed class Pop
        {
            public VisualElement Element;
            public float T = 1f, Amount;
        }

        private sealed class Card
        {
            public VisualElement Element;
            public float T;
        }

        private VisualElement _root, _vitals, _rewardSlots, _boss;
        private readonly List<Reveal> _reveals = new List<Reveal>();
        private readonly List<Ghost> _ghosts = new List<Ghost>();
        private readonly List<Pop> _pops = new List<Pop>();
        private readonly List<Card> _cards = new List<Card>();
        private readonly VisualElement[] _skills = new VisualElement[HudSnapshot.SkillSlots];
        private readonly VisualElement[] _shades = new VisualElement[HudSnapshot.SkillSlots];
        private readonly ProgressBar[] _skillBars = new ProgressBar[HudSnapshot.SkillSlots];
        private readonly bool[] _ready = new bool[HudSnapshot.SkillSlots];
        private Label _objectives, _level;
        private string _objectivesText, _levelText;
        private VisualElement _firstCard;
        private float _health = -1f, _shake, _clock;

        /// <summary>True while any panel is still arriving. Read by tests.</summary>
        public bool IsAnimating
        {
            get
            {
                foreach (Reveal reveal in _reveals) if (reveal.Shown && reveal.T < 1f) return true;
                return _cards.Count > 0;
            }
        }

        private void Bind(VisualElement root)
        {
            _root = root;
            _reveals.Clear(); _ghosts.Clear(); _pops.Clear(); _cards.Clear();
            _firstCard = null;
            _health = -1f;
            Screen("sessionMenu", ".session-card");
            Screen("settingsScreen", "settingsCard");
            Screen("skillScreen", "skillCard");
            Screen("growthScreen", "growthPanel");
            Screen("rewardScreen", "rewardCard");
            Screen("extractScreen", "extractCard");
            Screen("databaseScreen", "databaseCard");
            Screen("deathScreen", "deathCard");
            Panel("boardPanel", new Vector2(-40f, 0f));
            Panel("missionPanel", new Vector2(40f, 0f));
            Panel("areaPanel", new Vector2(40f, 0f));
            Panel("onboardingPanel", new Vector2(-40f, 0f));
            Panel("promptPanel", new Vector2(0f, 18f));
            Panel("bossPanel", new Vector2(0f, -46f));

            _vitals = root.Q("vitalsPanel");
            _boss = root.Q("bossPanel");
            _rewardSlots = root.Q("rewardSlots");
            _objectives = root.Q<Label>("areaObjectives");
            _level = root.Q<Label>("missionLevel");
            _objectivesText = _objectives?.text;
            _levelText = _level?.text;
            Trail(root.Q<ProgressBar>("healthBar"));
            Trail(root.Q<ProgressBar>("bossHealthBar"));
            for (int i = 0; i < _skills.Length; ++i)
            {
                _skills[i] = root.Q("skillSlot" + i);
                _shades[i] = root.Q("skillShade" + i);
                _skillBars[i] = root.Q<ProgressBar>("skillBar" + i);
                _ready[i] = _skills[i] != null && _skills[i].ClassListContains("skill--ready");
            }
        }

        private void Screen(string screen, string card)
        {
            VisualElement watch = _root.Q(screen);
            if (watch == null) return;
            VisualElement move = card[0] == '.' ? watch.Q(className: card.Substring(1)) : watch.Q(card);
            _reveals.Add(new Reveal { Watch = watch, Move = watch, Fade = true, Seconds = ScreenSeconds, Shown = !watch.ClassListContains(Hidden) });
            if (move != null)
                _reveals.Add(new Reveal { Watch = watch, Move = move, From = new Vector2(0f, 26f), Scale = 0.965f, Seconds = PanelSeconds, Shown = !watch.ClassListContains(Hidden) });
        }

        private void Panel(string name, Vector2 from)
        {
            VisualElement panel = _root.Q(name);
            if (panel != null)
                _reveals.Add(new Reveal { Watch = panel, Move = panel, From = from, Fade = true, Seconds = PanelSeconds, Shown = !panel.ClassListContains(Hidden) });
        }

        /// <summary>A pale copy of the bar that lags behind it, so the size of a hit can be seen.</summary>
        private void Trail(ProgressBar bar)
        {
            VisualElement background = bar?.Q(className: "unity-progress-bar__background");
            if (background == null) return;
            VisualElement trail = background.Q("trail");
            if (trail == null)
            {
                trail = new VisualElement { name = "trail", pickingMode = PickingMode.Ignore };
                trail.AddToClassList("bar__trail");
                background.Insert(0, trail);
            }
            _ghosts.Add(new Ghost { Bar = bar, Trail = trail });
        }

        public void Tick(VisualElement root, float deltaSeconds)
        {
            if (root == null) return;
            if (_root != root) Bind(root);
            bool still = PresentationOptions.ReducedMotion;
            if (root.ClassListContains(MotionClass) == still) root.EnableInClassList(MotionClass, !still);
            float dt = Mathf.Clamp(deltaSeconds, 0f, 0.05f);
            _clock += dt;

            foreach (Reveal reveal in _reveals) Step(reveal, dt, still);
            foreach (Ghost ghost in _ghosts) Step(ghost, dt, still);
            StepCards(dt, still);
            StepSkills(still);
            Watch(_objectives, ref _objectivesText, 0.35f, still);
            Watch(_level, ref _levelText, 0.45f, still);
            for (int i = _pops.Count - 1; i >= 0; --i)
            {
                Pop pop = _pops[i];
                pop.T = still ? 1f : Mathf.Min(1f, pop.T + dt / PopSeconds);
                float k = 1f + pop.Amount * Mathf.Sin(pop.T * Mathf.PI) * (1f - pop.T * 0.4f);
                if (pop.T >= 1f) { pop.Element.style.scale = StyleKeyword.Null; _pops.RemoveAt(i); }
                else pop.Element.style.scale = new Scale(new Vector2(k, k));
            }
            StepVitals(dt, still);
        }

        private static float Out(float t) { float u = 1f - t; return 1f - u * u * u; }

        private static void Rest(VisualElement element, bool fade)
        {
            element.style.translate = StyleKeyword.Null;
            element.style.scale = StyleKeyword.Null;
            if (fade) element.style.opacity = StyleKeyword.Null;
        }

        private static void Step(Reveal reveal, float dt, bool still)
        {
            bool shown = !reveal.Watch.ClassListContains(Hidden);
            if (shown != reveal.Shown)
            {
                reveal.Shown = shown;
                reveal.T = shown && !still ? 0f : 1f;
                if (reveal.T >= 1f) Rest(reveal.Move, reveal.Fade);
            }
            if (!shown || reveal.T >= 1f) return;
            reveal.T = still ? 1f : Mathf.Min(1f, reveal.T + dt / reveal.Seconds);
            if (reveal.T >= 1f) { Rest(reveal.Move, reveal.Fade); return; }
            float k = Out(reveal.T);
            if (reveal.From != Vector2.zero)
                reveal.Move.style.translate = new Translate(reveal.From.x * (1f - k), reveal.From.y * (1f - k));
            if (reveal.Scale != 1f)
            {
                float s = Mathf.Lerp(reveal.Scale, 1f, k);
                reveal.Move.style.scale = new Scale(new Vector2(s, s));
            }
            if (reveal.Fade) reveal.Move.style.opacity = k;
        }

        private static void Step(Ghost ghost, float dt, bool still)
        {
            float value = ghost.Bar.value;
            if (ghost.Value < 0f || value >= ghost.Value || still) { ghost.Value = value; ghost.Hold = GhostHoldSeconds; }
            else if (ghost.Hold > 0f) ghost.Hold -= dt;
            else ghost.Value = Mathf.Max(value, ghost.Value - GhostPerSecond * dt);
            if (ghost.Value <= value + 0.0005f) ghost.Hold = GhostHoldSeconds;
            ghost.Trail.style.width = Length.Percent(Mathf.Clamp01(ghost.Value) * 100f);
        }

        private void StepCards(float dt, bool still)
        {
            if (_rewardSlots == null) return;
            VisualElement first = _rewardSlots.childCount > 0 ? _rewardSlots[0] : null;
            if (first != _firstCard)
            {
                _firstCard = first;
                _cards.Clear();
                if (!still)
                    for (int i = 0; i < _rewardSlots.childCount; ++i)
                        _cards.Add(new Card { Element = _rewardSlots[i], T = -i * CardStagger / CardSeconds });
            }
            for (int i = _cards.Count - 1; i >= 0; --i)
            {
                Card card = _cards[i];
                card.T = still ? 1f : card.T + dt / CardSeconds;
                if (card.T >= 1f) { Rest(card.Element, true); _cards.RemoveAt(i); continue; }
                float k = Out(Mathf.Clamp01(card.T));
                card.Element.style.opacity = k;
                card.Element.style.translate = new Translate(0f, 54f * (1f - k));
                card.Element.style.scale = new Scale(new Vector2(0.92f + 0.08f * k, 0.92f + 0.08f * k));
            }
        }

        private void StepSkills(bool still)
        {
            for (int i = 0; i < _skills.Length; ++i)
            {
                if (_skills[i] == null) continue;
                bool ready = _skills[i].ClassListContains("skill--ready");
                if (ready != _ready[i])
                {
                    _ready[i] = ready;
                    Kick(_skills[i], ready ? 0.12f : -0.08f, still);
                }
                if (_shades[i] != null && _skillBars[i] != null)
                    _shades[i].style.height = Length.Percent(Mathf.Clamp01(1f - _skillBars[i].value) * 100f);
            }
        }

        private void Watch(Label label, ref string last, float amount, bool still)
        {
            if (label == null || label.text == last) return;
            last = label.text;
            Kick(label, amount, still);
        }

        private void Kick(VisualElement element, float amount, bool still)
        {
            if (still) return;
            foreach (Pop pop in _pops)
                if (pop.Element == element) { pop.T = 0f; pop.Amount = amount; return; }
            _pops.Add(new Pop { Element = element, T = 0f, Amount = amount });
        }

        private void StepVitals(float dt, bool still)
        {
            if (_vitals == null || _ghosts.Count == 0) return;
            float value = _ghosts[0].Bar.value;
            if (_health >= 0f && value < _health - 0.004f) _shake = Mathf.Clamp01(_shake + 0.35f + (_health - value) * 2f);
            _health = value;
            bool low = value > 0f && value < LowHealth;
            if (_vitals.ClassListContains("vitals--low") != low) _vitals.EnableInClassList("vitals--low", low);
            _shake = Mathf.Max(0f, _shake - dt / 0.28f);
            if (still || _shake <= 0f) { _vitals.style.translate = StyleKeyword.Null; return; }
            _vitals.style.translate = new Translate(Mathf.Sin(_clock * 74f) * 7f * _shake, Mathf.Cos(_clock * 61f) * 3f * _shake);
        }
    }
}
