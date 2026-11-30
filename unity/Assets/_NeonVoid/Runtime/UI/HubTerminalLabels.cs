using NeonVoid.Missions;
using NeonVoid.Presentation;
using UnityEngine;
using UnityEngine.UIElements;

namespace NeonVoid.UI
{
    /// <summary>
    /// Names each hub terminal on screen, above where it stands, and marks the one in reach.
    /// The floor rings (<see cref="HubTerminalVisual"/>) say where; this says what.
    /// Shown only while the flow is in the hub, and never over a menu.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HubTerminalLabels : MonoBehaviour
    {
        [SerializeField] private UIDocument document;
        [SerializeField] private HubRuntime hub;
        [SerializeField] private HudController hud;

        private VisualElement _layer;
        private readonly Label[] _names = new Label[HubTerminals.Count];
        private readonly Label[] _states = new Label[HubTerminals.Count];
        private readonly VisualElement[] _tags = new VisualElement[HubTerminals.Count];

        /// <summary>Whether the label for <paramref name="kind"/> is showing. Read by tests.</summary>
        public bool IsShowing(HubTerminalKind kind) =>
            _tags[(int)kind] != null && _tags[(int)kind].style.display == DisplayStyle.Flex;

        public void Configure(UIDocument target, HubRuntime hubRuntime, HudController controller)
        {
            document = target;
            hub = hubRuntime;
            hud = controller;
        }

        private void OnEnable()
        {
            if (document == null) document = GetComponent<UIDocument>();
            if (hud == null) hud = GetComponent<HudController>();
            if (hub == null) hub = FindFirstObjectByType<HubRuntime>();
        }

        private void OnDisable()
        {
            _layer?.RemoveFromHierarchy();
            _layer = null;
        }

        private void EnsureLayer(VisualElement root)
        {
            if (_layer != null && _layer.parent == root)
                return;
            _layer?.RemoveFromHierarchy();
            _layer = new VisualElement { name = "hubTerminalLabels", pickingMode = PickingMode.Ignore };
            _layer.style.position = Position.Absolute;
            _layer.style.left = 0; _layer.style.top = 0; _layer.style.right = 0; _layer.style.bottom = 0;
            // Behind every screen: inserted first, so modals added by the UXML draw over it.
            root.Insert(0, _layer);

            for (int i = 0; i < HubTerminals.All.Length; ++i)
            {
                HubTerminalKind kind = HubTerminals.All[i];
                Color color = HubTerminalVisual.ColorOf(kind);

                var tag = new VisualElement { pickingMode = PickingMode.Ignore };
                tag.style.position = Position.Absolute;
                tag.style.alignItems = Align.Center;
                tag.style.paddingLeft = 10; tag.style.paddingRight = 10;
                tag.style.paddingTop = 4; tag.style.paddingBottom = 4;
                tag.style.backgroundColor = new Color(0.04f, 0.07f, 0.13f, 0.82f);
                tag.style.borderBottomWidth = 2;
                tag.style.borderBottomColor = color;

                var name = new Label(HubTerminals.NameOf(kind)) { pickingMode = PickingMode.Ignore };
                name.style.fontSize = 15;
                name.style.unityFontStyleAndWeight = FontStyle.Bold;
                name.style.color = color;
                var state = new Label(string.Empty) { pickingMode = PickingMode.Ignore };
                state.style.fontSize = 12;
                state.style.color = new Color(0.9f, 0.95f, 1f);

                tag.Add(name);
                tag.Add(state);
                _layer.Add(tag);
                _tags[i] = tag;
                _names[i] = name;
                _states[i] = state;
            }
        }

        private void LateUpdate()
        {
            VisualElement root = document != null ? document.rootVisualElement : null;
            Camera cam = Camera.main;
            if (root == null || root.panel == null || hub == null || cam == null)
                return;
            EnsureLayer(root);

            bool inHub = hub.Flow != null && hub.Flow.Phase == MissionFlowPhase.Hub;
            bool covered = hud != null && hud.CursorMode == NeonCursorMode.Menu;

            for (int i = 0; i < HubTerminals.All.Length; ++i)
            {
                HubTerminalKind kind = HubTerminals.All[i];
                Transform terminal = hub.Terminal(kind);
                VisualElement tag = _tags[i];
                bool show = inHub && !covered && terminal != null;
                if (!show)
                {
                    tag.style.display = DisplayStyle.None;
                    continue;
                }

                // Placed just beyond the console, toward the top of the screen.
                Vector3 world = terminal.position + new Vector3(0f, 0.6f, 1.6f);
                Vector2 at = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, world, cam);
                tag.style.display = DisplayStyle.Flex;
                float width = tag.resolvedStyle.width > 0f ? tag.resolvedStyle.width : 140f;
                float height = tag.resolvedStyle.height > 0f ? tag.resolvedStyle.height : 40f;
                tag.style.left = at.x - width * 0.5f;
                tag.style.top = at.y - height;

                bool reach = hub.IsInReach(kind);
                _states[i].text = reach ? "▶ 상호작용 가능" : "가까이 이동";
                tag.style.backgroundColor = reach
                    ? new Color(0.09f, 0.17f, 0.27f, 0.95f)
                    : new Color(0.04f, 0.07f, 0.13f, 0.82f);
                tag.style.scale = reach ? new Scale(new Vector3(1.08f, 1.08f, 1f)) : new Scale(Vector3.one);
            }
        }
    }
}
