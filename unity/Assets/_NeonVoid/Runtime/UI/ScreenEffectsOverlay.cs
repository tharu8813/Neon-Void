using System.Collections.Generic;
using NeonVoid.Combat;
using NeonVoid.Missions;
using NeonVoid.Presentation;
using UnityEngine;
using UnityEngine.UIElements;

namespace NeonVoid.UI
{
    /// <summary>
    /// The Python reference's screen effects (view.py <c>_render_screen_fx</c>, game.py
    /// <c>screen_flash</c>/<c>screen_sweep</c>/<c>pop_text</c>, and the drifting scanline):
    /// a full-screen colour flash, a band sweeping down the screen, floating text over the
    /// world, and a faint scanline. Drawn under every HUD screen; presentation only.
    /// Flash, sweep and scanline are off while 동작 줄이기 is on; pop-up text stays (it is
    /// information) but does not rise.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScreenEffectsOverlay : MonoBehaviour
    {
        public static readonly Color Player = new Color(0x6f / 255f, 0xf2 / 255f, 1f);
        public static readonly Color Good = new Color(0x3f / 255f, 0xf5 / 255f, 0xa0 / 255f);
        public static readonly Color Bad = new Color(1f, 0x4d / 255f, 0x6d / 255f);
        public static readonly Color Gold = new Color(1f, 0xd1 / 255f, 0x66 / 255f);
        public static readonly Color Boss = new Color(1f, 0x5c / 255f, 0xf0 / 255f);

        private const int MaxPops = 40; // game.py: pop_text keeps at most 40

        [SerializeField] private UIDocument document;
        [SerializeField] private HudController hud;
        [SerializeField] private HubRuntime hub;

        private FxElement _fx;
        private VisualElement _popLayer;
        private readonly List<PopEntry> _pops = new List<PopEntry>(MaxPops);
        private readonly Stack<Label> _spare = new Stack<Label>();
        private CombatActor _player;
        private MissionFlow _flow;
        private bool _rewardWasOpen;
        private MissionFlowPhase? _lastPhase;
        private HardwareId _lastArea;
        private VisualElement _card;
        private Label _cardTitle, _cardDetail;
        private float _cardT, _cardDur = 1f;

        private struct PopEntry
        {
            public Label Label;
            public Vector3 World;
            public float Age;
            public float Life;
        }

        /// <summary>The destination title on screen, or empty. Read by tests.</summary>
        public string TransitionTitle => _cardT > 0f && _cardTitle != null ? _cardTitle.text : string.Empty;

        /// <summary>Seconds of flash left. Read by tests.</summary>
        public float FlashRemaining => _fx != null ? _fx.FlashT : 0f;

        public int ActivePops => _pops.Count;

        public void Configure(UIDocument target, HudController controller, HubRuntime hubRuntime)
        {
            document = target;
            hud = controller;
            hub = hubRuntime;
        }

        private void OnEnable()
        {
            if (document == null) document = GetComponent<UIDocument>();
            if (hud == null) hud = GetComponent<HudController>();
            if (hub == null) hub = FindFirstObjectByType<HubRuntime>();
            var driver = FindFirstObjectByType<NeonVoid.Player.PlayerSimulationDriver>();
            _player = driver != null ? driver.GetComponent<CombatActor>() : null;

            if (_player != null) _player.Died += OnPlayerDied;
            if (hub != null)
            {
                hub.MissionBegun += OnMissionBegun;
                hub.ReturnedToHub += OnReturnedToHub;
            }
        }

        private void OnDisable()
        {
            if (_player != null) _player.Died -= OnPlayerDied;
            if (hub != null)
            {
                hub.MissionBegun -= OnMissionBegun;
                hub.ReturnedToHub -= OnReturnedToHub;
            }
            if (_flow != null) _flow.AreaPurified -= OnPurified;
            _flow = null;
            _fx?.RemoveFromHierarchy();
            _popLayer?.RemoveFromHierarchy();
            _card?.RemoveFromHierarchy();
            _card = null;
            _fx = null;
            _popLayer = null;
            _lastPhase = null;
            _pops.Clear();
            _spare.Clear();
        }

        // --- what Python flashed for ------------------------------------------------------

        private void OnPlayerDied(CombatActor actor) => Flash(Bad, 0.38f);              // game.py: player death

        private void OnMissionBegun(RunIdentity identity)                                // game.py: run start
        {
            Flash(Player, 0.32f);
            Sweep(Player, 0.5f);
        }

        private void OnReturnedToHub(MissionPhase ended)
        {
            if (ended == MissionPhase.Completed)                                         // game.py: extraction
            {
                Flash(Good, 0.38f);
                Sweep(Good, 1.2f);
            }
            else
            {
                Sweep(Bad, 0.95f);                                                       // game.py: abandon
            }
        }

        private void OnPurified(HardwareId hardware)
        {
            Flash(Good, 0.2f);
            if (_player != null) Pop(_player.transform.position, "정화 완료", Good);
        }

        // --- moving between places ------------------------------------------------------------

        /// <summary>
        /// Watches where the flow says the player is, and plays the arrival when it changes.
        /// Keyed on the place rather than on <c>Teleported</c>, because a skill can teleport
        /// too and a blink is not a trip somewhere.
        /// </summary>
        private void TrackPlace()
        {
            MissionFlow flow = hub != null ? hub.Flow : null;
            if (flow == null) return;
            MissionFlowPhase phase = flow.Phase;
            HardwareId area = flow.CurrentArea;
            bool first = _lastPhase == null;
            bool changed = !first && (phase != _lastPhase.Value ||
                                      (phase == MissionFlowPhase.InArea && area != _lastArea));
            _lastPhase = phase;
            _lastArea = area;
            if (!changed && !first) return;

            switch (phase)
            {
                case MissionFlowPhase.Hub:
                    Arrive("DEFENDER HUB", "디펜더 허브 · 터미널에서 의뢰를 시작합니다", Player, !first);
                    break;
                case MissionFlowPhase.Motherboard:
                    Arrive("MOTHERBOARD", "하드웨어 선택 · 포털 위에 서서 진입합니다", Player, true);
                    break;
                case MissionFlowPhase.InArea:
                    Arrive($"{area.ToString().ToUpperInvariant()} 구역",
                        AreaWorldBuilder.BossNameFor(area) + " 감염 확인",
                        HardwarePortalVisual.ColorOf(area), true);
                    break;
            }
        }

        /// <summary>Warp cover that clears, plus the destination's name.</summary>
        public void Arrive(string title, string detail, Color color, bool warp)
        {
            if (_fx == null) return;
            bool reduced = PresentationOptions.ReducedMotion;
            if (warp)
            {
                _fx.CoverT = _fx.CoverDur = reduced ? 0.2f : 0.55f;
                _fx.CoverColor = color;
                if (!reduced) Sweep(color, 0.6f);
            }
            if (_cardTitle != null)
            {
                _cardTitle.text = title;
                _cardDetail.text = detail;
                _cardTitle.style.color = color;
                _cardT = _cardDur = 2.0f;
            }
        }

        private void StepCard(float dt)
        {
            if (_card == null) return;
            _cardT = Mathf.Max(0f, _cardT - dt);
            bool show = _cardT > 0f;
            _card.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;
            float age = _cardDur - _cardT;
            _card.style.opacity = age < 0.25f ? age / 0.25f : _cardT < 0.6f ? _cardT / 0.6f : 1f;
            float slide = PresentationOptions.ReducedMotion ? 0f : (1f - Mathf.Clamp01(age / 0.35f)) * 24f;
            _card.style.translate = new Translate(0, slide);
        }

        // --- API ----------------------------------------------------------------------------

        public void Flash(Color color, float seconds)
        {
            if (_fx == null || PresentationOptions.ReducedMotion) return;
            _fx.FlashT = _fx.FlashDur = Mathf.Max(0.01f, seconds);
            _fx.FlashColor = color;
        }

        public void Sweep(Color color, float seconds)
        {
            if (_fx == null || PresentationOptions.ReducedMotion) return;
            _fx.SweepT = _fx.SweepDur = Mathf.Max(0.01f, seconds);
            _fx.SweepColor = color;
        }

        /// <summary>Floating text over a world point (game.py <c>pop_text</c>: rises 46px/s for 0.7s).</summary>
        public void Pop(Vector3 world, string text, Color color, float seconds = 0.9f)
        {
            if (_popLayer == null || string.IsNullOrEmpty(text)) return;
            if (_pops.Count >= MaxPops)
            {
                Recycle(_pops[0].Label);
                _pops.RemoveAt(0);
            }

            Label label = _spare.Count > 0 ? _spare.Pop() : NewLabel();
            label.text = text;
            label.style.color = color;
            label.style.display = DisplayStyle.Flex;
            _popLayer.Add(label);
            _pops.Add(new PopEntry { Label = label, World = world, Age = 0f, Life = seconds });
        }

        private static Label NewLabel()
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.style.position = Position.Absolute;
            label.style.fontSize = 22;
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.unityTextOutlineWidth = 1f;
            label.style.unityTextOutlineColor = new Color(0f, 0f, 0f, 0.8f);
            return label;
        }

        private void Recycle(Label label)
        {
            label.RemoveFromHierarchy();
            label.style.display = DisplayStyle.None;
            _spare.Push(label);
        }

        // --- per frame ------------------------------------------------------------------------

        private void LateUpdate()
        {
            VisualElement root = document != null ? document.rootVisualElement : null;
            if (root == null || root.panel == null) return;
            EnsureLayers(root);
            TrackFlow();
            TrackPlace();

            bool rewardOpen = hud != null && hud.RewardOpen;
            if (rewardOpen && !_rewardWasOpen) Flash(Gold, 0.16f);                       // game.py: open_upgrade
            else if (!rewardOpen && _rewardWasOpen) Flash(Player, 0.17f);                // game.py: pick
            _rewardWasOpen = rewardOpen;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            _fx.Step(dt);
            StepPops(root, dt);
            StepCard(dt);
        }

        private void TrackFlow()
        {
            MissionFlow flow = hub != null ? hub.Flow : null;
            if (flow == _flow) return;
            if (_flow != null) _flow.AreaPurified -= OnPurified;
            _flow = flow;
            if (_flow != null) _flow.AreaPurified += OnPurified;
        }

        private void EnsureLayers(VisualElement root)
        {
            if (_fx != null && _fx.parent == root) return;
            _fx?.RemoveFromHierarchy();
            _popLayer?.RemoveFromHierarchy();
            _fx = new FxElement();
            _popLayer = new VisualElement { name = "popTextLayer", pickingMode = PickingMode.Ignore };
            _popLayer.style.position = Position.Absolute;
            _popLayer.style.left = 0; _popLayer.style.top = 0; _popLayer.style.right = 0; _popLayer.style.bottom = 0;
            // Under the HUD screens, over the world.
            root.Insert(0, _popLayer);
            root.Insert(0, _fx);

            _card = new VisualElement { name = "placeCard", pickingMode = PickingMode.Ignore };
            _card.style.position = Position.Absolute;
            _card.style.left = 0;
            _card.style.right = 0;
            _card.style.top = new Length(28, LengthUnit.Percent);
            _card.style.alignItems = Align.Center;
            _cardTitle = new Label { pickingMode = PickingMode.Ignore };
            _cardTitle.style.fontSize = 46;
            _cardTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            _cardTitle.style.letterSpacing = 10;
            _cardTitle.style.unityTextOutlineWidth = 1f;
            _cardTitle.style.unityTextOutlineColor = new Color(0f, 0f, 0f, 0.7f);
            _cardDetail = new Label { pickingMode = PickingMode.Ignore };
            _cardDetail.style.fontSize = 16;
            _cardDetail.style.color = new Color(0.85f, 0.92f, 1f);
            _card.Add(_cardTitle);
            _card.Add(_cardDetail);
            _card.style.display = DisplayStyle.None;
            root.Insert(2, _card);
        }

        private void StepPops(VisualElement root, float dt)
        {
            Camera cam = Camera.main;
            float rise = PresentationOptions.ReducedMotion ? 0f : 46f;
            for (int i = _pops.Count - 1; i >= 0; --i)
            {
                PopEntry pop = _pops[i];
                pop.Age += dt;
                if (pop.Age >= pop.Life || cam == null)
                {
                    Recycle(pop.Label);
                    _pops.RemoveAt(i);
                    continue;
                }
                _pops[i] = pop;

                Vector2 at = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, pop.World, cam);
                float k = pop.Age / pop.Life;
                float width = pop.Label.resolvedStyle.width > 0f ? pop.Label.resolvedStyle.width : 80f;
                pop.Label.style.left = at.x - width * 0.5f;
                pop.Label.style.top = at.y - 48f - rise * pop.Age;
                pop.Label.style.opacity = k < 0.6f ? 1f : 1f - (k - 0.6f) / 0.4f;
                float pulse = PresentationOptions.ReducedMotion ? 1f : 1f + 0.25f * Mathf.Max(0f, 1f - pop.Age * 8f);
                pop.Label.style.scale = new Scale(new Vector3(pulse, pulse, 1f));
            }
        }

        private static void Fill(Painter2D p, Rect rect, Color color)
        {
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(new Vector2(rect.xMin, rect.yMin));
            p.LineTo(new Vector2(rect.xMax, rect.yMin));
            p.LineTo(new Vector2(rect.xMax, rect.yMax));
            p.LineTo(new Vector2(rect.xMin, rect.yMax));
            p.ClosePath();
            p.Fill();
        }

        /// <summary>Flash, sweep, arrival cover and the drifting scanline, in one painter.</summary>
        private sealed class FxElement : VisualElement
        {
            public float FlashT, FlashDur = 1f, SweepT, SweepDur = 1f, CoverT, CoverDur = 1f;
            public Color FlashColor, SweepColor, CoverColor;
            private float _time;

            public FxElement()
            {
                name = "screenFx";
                pickingMode = PickingMode.Ignore;
                style.position = Position.Absolute;
                style.left = 0; style.top = 0; style.right = 0; style.bottom = 0;
                generateVisualContent += Draw;
            }

            public void Step(float dt)
            {
                if (PresentationOptions.ReducedMotion)
                {
                    FlashT = SweepT = 0f;
                }
                else
                {
                    _time += dt;
                }
                CoverT = Mathf.Max(0f, CoverT - dt);
                FlashT = Mathf.Max(0f, FlashT - dt);
                SweepT = Mathf.Max(0f, SweepT - dt);
                MarkDirtyRepaint();
            }

            private void Draw(MeshGenerationContext context)
            {
                Rect r = contentRect;
                if (r.width <= 0f || r.height <= 0f) return;
                Painter2D p = context.painter2D;

                // Arrival cover: dark, tinted, clearing out. With motion it is broken into
                // horizontal glitch bands that slide apart as it clears.
                if (CoverT > 0f)
                {
                    float k = CoverT / CoverDur;
                    Color dark = Color.Lerp(new Color(0.01f, 0.02f, 0.05f), CoverColor, 0.18f);
                    if (PresentationOptions.ReducedMotion)
                    {
                        dark.a = k;
                        Fill(p, new Rect(0f, 0f, r.width, r.height), dark);
                    }
                    else
                    {
                        const int bands = 14;
                        float h = r.height / bands;
                        dark.a = Mathf.Clamp01(k * 1.3f);
                        for (int i = 0; i < bands; ++i)
                        {
                            float jitter = Mathf.Sin(i * 12.9898f) * 0.5f + 0.5f;
                            float open = Mathf.Clamp01((1f - k) * 1.6f - jitter * 0.6f);
                            float dir = (i & 1) == 0 ? 1f : -1f;
                            Fill(p, new Rect(dir * open * r.width, i * h, r.width, h + 1f), dark);
                        }
                        Color edge = CoverColor;
                        edge.a = 0.5f * k;
                        p.strokeColor = edge;
                        p.lineWidth = 2f;
                        float y = (1f - k) * r.height;
                        p.BeginPath(); p.MoveTo(new Vector2(0f, y)); p.LineTo(new Vector2(r.width, y)); p.Stroke();
                    }
                }

                if (PresentationOptions.ReducedMotion) return;

                // Scanline (view.py: y = (t * 34) % H, colour #0c2131).
                float sy = (_time * 34f * (r.height / 720f)) % r.height;
                p.strokeColor = new Color(0.30f, 0.62f, 0.85f, 0.10f);
                p.lineWidth = 2f;
                p.BeginPath(); p.MoveTo(new Vector2(0f, sy)); p.LineTo(new Vector2(r.width, sy)); p.Stroke();

                if (FlashT > 0f)
                {
                    // Python stippled at 25% then 12%; a fading alpha is the same read.
                    Color c = FlashColor;
                    c.a = 0.28f * (FlashT / FlashDur);
                    p.fillColor = c;
                    p.BeginPath();
                    p.MoveTo(new Vector2(0f, 0f)); p.LineTo(new Vector2(r.width, 0f));
                    p.LineTo(new Vector2(r.width, r.height)); p.LineTo(new Vector2(0f, r.height));
                    p.ClosePath(); p.Fill();
                }

                if (SweepT > 0f)
                {
                    float progress = 1f - SweepT / SweepDur;
                    float y = -40f + progress * (r.height + 80f);
                    Color band = SweepColor; band.a = 0.10f;
                    p.fillColor = band;
                    p.BeginPath();
                    p.MoveTo(new Vector2(0f, y - 20f)); p.LineTo(new Vector2(r.width, y - 20f));
                    p.LineTo(new Vector2(r.width, y + 20f)); p.LineTo(new Vector2(0f, y + 20f));
                    p.ClosePath(); p.Fill();
                    Color line = SweepColor; line.a = 0.6f;
                    p.strokeColor = line;
                    p.lineWidth = 2f;
                    p.BeginPath(); p.MoveTo(new Vector2(0f, y)); p.LineTo(new Vector2(r.width, y)); p.Stroke();
                }
            }
        }
    }
}
