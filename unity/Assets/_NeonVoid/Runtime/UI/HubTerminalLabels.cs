using NeonVoid.Missions;
using NeonVoid.Presentation;
using UnityEngine;
using UnityEngine.UIElements;

namespace NeonVoid.UI
{
    /// <summary>
    /// Names the places the player walks to, on screen above where they stand: the four hub
    /// terminals while in the hub, and the five hardware portals (with this mission's 난이도 and
    /// 환경) while on the motherboard. The floor beacons say where; this says what. Never drawn
    /// over a menu.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HubTerminalLabels : MonoBehaviour
    {
        [SerializeField] private UIDocument document;
        [SerializeField] private HubRuntime hub;
        [SerializeField] private HudController hud;
        [SerializeField] private MotherboardDirector motherboard;

        private VisualElement _layer;
        private readonly Tag[] _terminals = new Tag[HubTerminals.Count];
        private readonly Tag[] _portals = new Tag[5];

        private sealed class Tag
        {
            public VisualElement Root;
            public Label Title, Detail;
        }

        /// <summary>Whether the label for <paramref name="kind"/> is showing. Read by tests.</summary>
        public bool IsShowing(HubTerminalKind kind) =>
            _terminals[(int)kind] != null && _terminals[(int)kind].Root.style.display == DisplayStyle.Flex;

        public bool IsShowing(HardwareId hardware)
        {
            int i = System.Array.IndexOf(HardwareIds.All, hardware);
            return i >= 0 && _portals[i] != null && _portals[i].Root.style.display == DisplayStyle.Flex;
        }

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
            if (motherboard == null) motherboard = FindFirstObjectByType<MotherboardDirector>();
        }

        private void OnDisable()
        {
            _layer?.RemoveFromHierarchy();
            _layer = null;
        }

        private static Tag NewTag(VisualElement layer)
        {
            var root = new VisualElement { pickingMode = PickingMode.Ignore };
            root.style.position = Position.Absolute;
            root.style.alignItems = Align.Center;
            root.style.paddingLeft = 10; root.style.paddingRight = 10;
            root.style.paddingTop = 4; root.style.paddingBottom = 4;
            root.style.borderBottomWidth = 2;
            var title = new Label { pickingMode = PickingMode.Ignore };
            title.style.fontSize = 15;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            var detail = new Label { pickingMode = PickingMode.Ignore };
            detail.style.fontSize = 12;
            detail.style.color = new Color(0.9f, 0.95f, 1f);
            root.Add(title);
            root.Add(detail);
            layer.Add(root);
            return new Tag { Root = root, Title = title, Detail = detail };
        }

        private void EnsureLayer(VisualElement root)
        {
            if (_layer != null && _layer.parent == root)
                return;
            _layer?.RemoveFromHierarchy();
            _layer = new VisualElement { name = "worldPlaceLabels", pickingMode = PickingMode.Ignore };
            _layer.style.position = Position.Absolute;
            _layer.style.left = 0; _layer.style.top = 0; _layer.style.right = 0; _layer.style.bottom = 0;
            // Behind every screen: inserted first, so modals added by the UXML draw over it.
            root.Insert(0, _layer);
            for (int i = 0; i < _terminals.Length; ++i) _terminals[i] = NewTag(_layer);
            for (int i = 0; i < _portals.Length; ++i) _portals[i] = NewTag(_layer);
        }

        private void LateUpdate()
        {
            VisualElement root = document != null ? document.rootVisualElement : null;
            Camera cam = Camera.main;
            if (root == null || root.panel == null || cam == null)
                return;
            EnsureLayer(root);

            MissionFlow flow = hub != null ? hub.Flow : motherboard != null ? motherboard.Flow : null;
            bool covered = hud != null && hud.CursorMode == NeonCursorMode.Menu;
            bool inHub = !covered && flow != null && flow.Phase == MissionFlowPhase.Hub;
            bool onBoard = !covered && flow != null && flow.Phase == MissionFlowPhase.Motherboard;

            for (int i = 0; i < HubTerminals.All.Length; ++i)
            {
                HubTerminalKind kind = HubTerminals.All[i];
                Transform at = inHub && hub != null ? hub.Terminal(kind) : null;
                if (at == null) { Hide(_terminals[i]); continue; }
                bool reach = hub.IsInReach(kind);
                Place(root, cam, _terminals[i], at.position + new Vector3(0f, 0.6f, 1.6f),
                    HubTerminals.NameOf(kind), reach ? "▶ 상호작용 가능" : "가까이 이동",
                    HubTerminalVisual.ColorOf(kind), reach, false);
            }

            for (int i = 0; i < HardwareIds.All.Length && i < _portals.Length; ++i)
            {
                HardwareId hardware = HardwareIds.All[i];
                Transform at = onBoard && motherboard != null ? motherboard.Portal(hardware) : null;
                if (at == null) { Hide(_portals[i]); continue; }

                bool purified = flow.IsPurified(hardware);
                DwellGate gate = motherboard.PortalDwell(hardware);
                bool standing = gate != null && gate.IsOccupied && !purified;
                AreaConditions c = motherboard.Board.For(hardware);
                string env = c.Environment == EnvironmentKind.Mutation
                    ? $"{c.Environment} Lv.{c.MutationLevel}" : c.Environment.ToString();
                string detail = purified ? "정화 완료"
                    : standing ? $"진입 중 {Mathf.RoundToInt(gate.Progress * 100f)}%"
                    : $"{c.Difficulty} · {env}";
                Place(root, cam, _portals[i], at.position + new Vector3(0f, 0.6f, 2.0f),
                    $"{hardware.ToString().ToUpperInvariant()} 포털", detail,
                    HardwarePortalVisual.ColorOf(hardware), standing, purified);
            }
        }

        private static void Hide(Tag tag)
        {
            if (tag.Root.style.display != DisplayStyle.None)
                tag.Root.style.display = DisplayStyle.None;
        }

        private static void Place(VisualElement root, Camera cam, Tag tag, Vector3 world, string title,
            string detail, Color color, bool highlight, bool dim)
        {
            Vector2 at = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, world, cam);
            tag.Root.style.display = DisplayStyle.Flex;
            float width = tag.Root.resolvedStyle.width > 0f ? tag.Root.resolvedStyle.width : 140f;
            float height = tag.Root.resolvedStyle.height > 0f ? tag.Root.resolvedStyle.height : 40f;
            tag.Root.style.left = at.x - width * 0.5f;
            tag.Root.style.top = at.y - height;
            if (tag.Title.text != title) tag.Title.text = title;
            if (tag.Detail.text != detail) tag.Detail.text = detail;
            tag.Title.style.color = dim ? new Color(0.55f, 0.6f, 0.68f) : color;
            tag.Root.style.borderBottomColor = dim ? new Color(0.35f, 0.38f, 0.45f) : color;
            tag.Root.style.backgroundColor = highlight
                ? new Color(0.09f, 0.17f, 0.27f, 0.95f)
                : new Color(0.04f, 0.07f, 0.13f, dim ? 0.6f : 0.82f);
            tag.Root.style.scale = highlight ? new Scale(new Vector3(1.08f, 1.08f, 1f)) : new Scale(Vector3.one);
        }
    }
}
