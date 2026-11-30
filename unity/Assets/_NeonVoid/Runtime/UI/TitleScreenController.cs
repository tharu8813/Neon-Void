using System;
using NeonVoid.Progression.Save;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace NeonVoid.UI
{
    /// <summary>
    /// 메인 화면 → 게임 시작 → 세이브 파일 선택 → 게임 시작.
    /// <para>
    /// The slots are read with <see cref="SaveSlotCatalog.Peek"/>, which never writes: looking at
    /// the title leaves every file as it was. Choosing a slot only records the choice
    /// (<see cref="SaveSlotSelection"/>) and loads the loop scene, whose
    /// <see cref="VaccineSaveDirector"/> opens it with the rules it always had - slot creation,
    /// backup recovery and the next-generation policy are not decided here.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UIDocument))]
    public sealed class TitleScreenController : MonoBehaviour
    {
        [SerializeField] private StyleSheet styleSheet;

        [Tooltip(
            "Must match the loop scene's VaccineSaveDirector.writeToRealSaveDirectory, so the slots " +
            "listed are the ones that scene will open. Off (샌드박스) by default, as there (D-020).")]
        [SerializeField] private bool writeToRealSaveDirectory = false;

        [SerializeField] private string loopScene = TitleScenes.Loop;

        private UIDocument _document;
        private VisualElement _main, _slots, _cardRow;
        private Label _status;
        private Button _startButton;
        private bool _loading;
        private string _deleteSlot;
        private VisualElement _deleteDialog;
        private Label _deleteMessage;
        private Button _cancelDelete;
        private ISaveFileSystem _files = new DiskSaveFileSystem();
        private string _rootOverride;

        /// <summary>Explicit storage for isolated sessions and tests; set before opening slots.</summary>
        public void UseStorage(ISaveFileSystem files, string root)
        {
            if (files == null) throw new ArgumentNullException(nameof(files));
            if (string.IsNullOrWhiteSpace(root)) throw new ArgumentException("A save root is required.", nameof(root));
            if (SlotsOpen || _loading) throw new InvalidOperationException("Cannot change storage while choosing a slot.");
            _files = files;
            _rootOverride = root;
        }

        private string SaveRoot() => _rootOverride ?? VaccineSaveDirector.RootFor(writeToRealSaveDirectory);

        /// <summary>Which screen is showing. Read by tests.</summary>
        public bool SlotsOpen => _slots != null && _slots.style.display == DisplayStyle.Flex;

        public bool WritesRealSave => writeToRealSaveDirectory;

        private void OnEnable()
        {
            _document = GetComponent<UIDocument>();
            Build();
            ShowMain();
        }

        private void Build()
        {
            VisualElement root = _document.rootVisualElement;
            if (root == null)
                return;
            root.Clear();
            if (styleSheet != null && !root.styleSheets.Contains(styleSheet))
                root.styleSheets.Add(styleSheet);
            root.AddToClassList("title-root");

            root.Add(new TitleBackdrop());

            _main = new VisualElement { name = "titleMain" };
            _main.AddToClassList("title-main");
            var brand = new Label("NEON VOID") { name = "titleBrand" };
            brand.AddToClassList("title-brand");
            var subtitle = new Label("DEFENDER PROTOCOL · 백신 접속 대기");
            subtitle.AddToClassList("title-subtitle");
            _main.Add(brand);
            _main.Add(subtitle);

            _startButton = MenuButton("titleStart", "게임 시작", ShowSlots, primary: true);
            _main.Add(_startButton);
            _main.Add(MenuButton("titleQuit", "게임 종료", Quit, primary: false));
            var hint = new Label("Enter 시작 · Esc 뒤로");
            hint.AddToClassList("title-hint");
            _main.Add(hint);
            root.Add(_main);

            _slots = new VisualElement { name = "titleSlots" };
            _slots.AddToClassList("title-slots");
            var header = new Label("세이브 파일 선택");
            header.AddToClassList("title-section");
            _slots.Add(header);
            var mode = new Label(writeToRealSaveDirectory
                ? "실제 저장 · 사망 시 복제가 소모됩니다"
                : "샌드박스 저장 · 실제 백신과 분리된 연습용 슬롯");
            mode.AddToClassList("title-mode");
            _slots.Add(mode);
            _cardRow = new VisualElement { name = "titleCards" };
            _cardRow.AddToClassList("title-cards");
            _slots.Add(_cardRow);
            var slotHint = new Label("1–3 시작 · Shift + 1–3 삭제 확인 · Esc 뒤로");
            slotHint.AddToClassList("title-hint");
            _slots.Add(slotHint);
            _status = new Label(string.Empty) { name = "titleStatus" };
            _status.AddToClassList("title-status");
            _slots.Add(_status);
            _slots.Add(MenuButton("titleBack", "뒤로", ShowMain, primary: false));
            root.Add(_slots);

            _deleteDialog = new VisualElement { name = "titleDeleteDialog" };
            _deleteDialog.AddToClassList("title-confirm");
            var panel = new VisualElement();
            panel.AddToClassList("title-confirm__panel");
            _deleteMessage = new Label();
            _deleteMessage.AddToClassList("title-confirm__message");
            panel.Add(_deleteMessage);
            _cancelDelete = MenuButton("titleCancelDelete", "취소", CancelDelete, primary: true);
            panel.Add(_cancelDelete);
            var confirm = MenuButton("titleConfirmDelete", "영구 삭제", ConfirmDelete, primary: false);
            confirm.AddToClassList("title-delete");
            panel.Add(confirm);
            _deleteDialog.Add(panel);
            root.Add(_deleteDialog);
        }

        private static Button MenuButton(string name, string text, Action onClick, bool primary)
        {
            var button = new Button(onClick) { name = name, text = text };
            button.AddToClassList(primary ? "title-button--primary" : "title-button");
            return button;
        }

        public void ShowMain()
        {
            if (_main == null) return;
            CancelDelete();
            _main.style.display = DisplayStyle.Flex;
            _slots.style.display = DisplayStyle.None;
            _startButton?.Focus();
        }

        public void ShowSlots()
        {
            if (_slots == null) return;
            _main.style.display = DisplayStyle.None;
            _slots.style.display = DisplayStyle.Flex;
            _status.text = string.Empty;
            RefreshCards();
        }

        private void RefreshCards()
        {
            _cardRow.Clear();
            string root;
            try
            {
                root = SaveRoot();
            }
            catch (Exception e)
            {
                _status.text = "저장 경로를 사용할 수 없습니다: " + e.Message;
                return;
            }

            for (int i = 0; i < SaveSlotCatalog.SlotIds.Length; ++i)
            {
                string slot = SaveSlotCatalog.SlotIds[i];
                SaveSlotPeek peek = SaveSlotCatalog.Peek(_files, root, slot);
                _cardRow.Add(CardFor(SaveSlotCard.From(peek), slot, i, peek.CanDelete));
            }
        }

        private VisualElement CardFor(SaveSlotCard card, string slot, int index, bool canDelete)
        {
            var button = new Button(() => Choose(slot, card.CanStart)) { name = "titleSlot" + (index + 1) };
            button.AddToClassList("title-card");
            button.AddToClassList("title-card--" + card.State.ToString().ToLowerInvariant());
            button.SetEnabled(card.CanStart);

            void Line(string text, string cls)
            {
                if (string.IsNullOrEmpty(text)) return;
                var label = new Label(text) { pickingMode = PickingMode.Ignore };
                label.AddToClassList(cls);
                button.Add(label);
            }

            Line(card.Header, "title-card__header");
            Line(card.Title, "title-card__title");
            Line(card.Line1, "title-card__line");
            Line(card.Line2, "title-card__line");
            Line(card.Line3, "title-card__line");
            var spacer = new VisualElement { pickingMode = PickingMode.Ignore };
            spacer.style.flexGrow = 1;
            button.Add(spacer);
            Line(card.Action, "title-card__action");
            var column = new VisualElement();
            column.AddToClassList("title-card-column");
            column.Add(button);
            var delete = MenuButton("titleDelete" + (index + 1),
                canDelete ? "파일 삭제" : "삭제할 파일 없음", () => AskDelete(slot), primary: false);
            delete.AddToClassList("title-delete");
            delete.SetEnabled(canDelete);
            column.Add(delete);
            return column;
        }

        private void AskDelete(string slot)
        {
            if (_loading || !SlotsOpen || _deleteSlot != null || !SaveSlotCatalog.IsOffered(slot)) return;
            var delete = _cardRow.Q<Button>("titleDelete" + SaveSlotCatalog.NumberOf(slot));
            if (delete == null || !delete.enabledSelf) return;
            _deleteSlot = slot;
            _deleteMessage.text = $"FILE {SaveSlotCatalog.NumberOf(slot)}을(를) 삭제할까요?\n백신의 성장, 스킬, 플러그인과 복구용 백업이 삭제됩니다.";
            _slots.SetEnabled(false);
            _deleteDialog.style.display = DisplayStyle.Flex;
            _cancelDelete.Focus();
        }

        private void CancelDelete()
        {
            string slot = _deleteSlot;
            _deleteSlot = null;
            if (_deleteDialog != null) _deleteDialog.style.display = DisplayStyle.None;
            _slots?.SetEnabled(true);
            if (slot != null)
                _cardRow.Q<Button>("titleDelete" + SaveSlotCatalog.NumberOf(slot))?.Focus();
        }

        private void ConfirmDelete()
        {
            string slot = _deleteSlot;
            if (_loading || !SaveSlotCatalog.IsOffered(slot)) return;

            CancelDelete();
            try
            {
                SaveSlotCatalog.Delete(_files, SaveRoot(), slot);
                if (SaveSlotSelection.ChosenSlotId == slot) SaveSlotSelection.Clear();
                _status.text = $"FILE {SaveSlotCatalog.NumberOf(slot)}을(를) 삭제했습니다.";
            }
            catch (Exception error)
            {
                _status.text = "삭제 실패 · " + error.Message;
            }
            RefreshCards();
            _cardRow.Q<Button>("titleSlot" + SaveSlotCatalog.NumberOf(slot))?.Focus();
        }

        /// <summary>Picks a slot and loads the loop scene. Public so a test can drive it without a pointer.</summary>
        public bool Choose(string slot, bool canStart)
        {
            if (_loading || _deleteSlot != null || !canStart || !SaveSlotCatalog.IsOffered(slot))
                return false;
            if (!TitleScenes.CanLoad(loopScene))
            {
                _status.text = $"'{loopScene}' 씬이 빌드 목록에 없습니다.";
                return false;
            }

            SaveSlotSelection.Choose(slot);
            _loading = true;
            _status.text = $"FILE {SaveSlotCatalog.NumberOf(slot)} 접속 중…";
            SceneManager.LoadScene(loopScene);
            return true;
        }

        // Application.Quit is ignored in the editor; the runtime assembly may not reference UnityEditor.
        private static void Quit() => Application.Quit();

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || _loading)
                return;

            if (_deleteSlot != null)
            {
                if (keyboard.escapeKey.wasPressedThisFrame) CancelDelete();
                return;
            }

            if (SlotsOpen)
            {
                if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    ShowMain();
                    return;
                }
                bool deleting = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
                for (int i = 0; i < SaveSlotCatalog.SlotIds.Length && i < 9; ++i)
                {
                    var key = keyboard[Key.Digit1 + i];
                    if (key.wasPressedThisFrame)
                    {
                        if (deleting)
                            AskDelete(SaveSlotCatalog.SlotIds[i]);
                        else
                        {
                            var card = _cardRow.Q<Button>("titleSlot" + (i + 1));
                            if (card != null && card.enabledSelf)
                                Choose(SaveSlotCatalog.SlotIds[i], true);
                        }
                        return;
                    }
                }
            }
            else if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
            {
                ShowSlots();
            }
        }

        /// <summary>An animated neon grid behind the menu, in the spirit of the Python title.</summary>
        private sealed class TitleBackdrop : VisualElement
        {
            private float _t;

            public TitleBackdrop()
            {
                name = "titleBackdrop";
                pickingMode = PickingMode.Ignore;
                style.position = Position.Absolute;
                style.left = 0; style.top = 0; style.right = 0; style.bottom = 0;
                generateVisualContent += Draw;
                schedule.Execute(() =>
                {
                    if (!NeonVoid.Presentation.PresentationOptions.ReducedMotion)
                        _t += 1f / 30f;
                    MarkDirtyRepaint();
                }).Every(33);
            }

            private void Draw(MeshGenerationContext context)
            {
                Rect r = contentRect;
                if (r.width <= 0f || r.height <= 0f) return;
                Painter2D p = context.painter2D;
                const float step = 64f;
                float shift = (_t * 18f) % step;

                p.lineWidth = 1f;
                p.strokeColor = new Color(0.16f, 0.36f, 0.46f, 0.35f);
                for (float x = -step + shift; x < r.width + step; x += step)
                {
                    p.BeginPath(); p.MoveTo(new Vector2(x, 0f)); p.LineTo(new Vector2(x, r.height)); p.Stroke();
                }
                for (float y = -step + shift; y < r.height + step; y += step)
                {
                    p.BeginPath(); p.MoveTo(new Vector2(0f, y)); p.LineTo(new Vector2(r.width, y)); p.Stroke();
                }

                // A sweeping scanline, as the Python HUD had.
                float sweep = (_t * 120f) % (r.height + 200f) - 100f;
                p.strokeColor = new Color(0.49f, 0.92f, 1f, 0.18f);
                p.lineWidth = 2f;
                p.BeginPath(); p.MoveTo(new Vector2(0f, sweep)); p.LineTo(new Vector2(r.width, sweep)); p.Stroke();

                // Slow pulsing core ring behind the brand.
                Vector2 c = new Vector2(r.width * 0.5f, r.height * 0.42f);
                float pulse = 0.5f + 0.5f * Mathf.Sin(_t * 1.6f);
                p.strokeColor = new Color(0.49f, 0.92f, 1f, 0.10f + 0.10f * pulse);
                p.lineWidth = 3f;
                p.BeginPath(); p.Arc(c, 220f + pulse * 14f, 0f, 360f); p.Stroke();
                p.strokeColor = new Color(1f, 0.36f, 0.62f, 0.10f + 0.08f * (1f - pulse));
                p.lineWidth = 2f;
                float a0 = _t * 40f;
                p.BeginPath(); p.Arc(c, 260f, a0, a0 + 90f); p.Stroke();
                p.BeginPath(); p.Arc(c, 260f, a0 + 180f, a0 + 270f); p.Stroke();
            }
        }
    }
}
