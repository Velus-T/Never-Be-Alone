using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.AI;
using NeverBeAlone.Items;
using NeverBeAlone.NPC;

namespace NeverBeAlone.UI
{
    /// <summary>
    /// Lightweight, modern dark-glass uGUI chat panel and live world-state HUD.
    /// Builds its Canvas automatically at runtime so no manual scene UI wiring is needed.
    /// </summary>
    [DisallowMultipleComponent]
    public class ModernChatHUD : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private LocalLlmClient llmClient;
        [SerializeField] private ActionExecutor actionExecutor;
        [SerializeField] private ItemRegistry itemRegistry;
        [SerializeField] private NpcHandController handController;

        [Header("Behavior")]
        [SerializeField] private int maxMessages = 30;
        [SerializeField] private bool showStatusStrip = true;
        [SerializeField] private bool disableLegacySimpleChatOnStart = true;

        private readonly List<string> _entries = new List<string>();
        private Font _font;
        private Canvas _canvas;
        private GameObject _chatBodyRoot;
        private Text _headerStatusText;
        private Text _logText;
        private Text _toggleLabel;
        private Text _stateStripText;
        private InputField _inputField;
        private Button _sendButton;
        private Button _cancelButton;
        private ScrollRect _scrollRect;
        private bool _isCollapsed;
        private string _statusLine = "Sẵn sàng";
        private float _nextStatusRefreshTime;

        private static readonly Color PanelBg = new Color(0.08f, 0.09f, 0.13f, 0.84f);
        private static readonly Color HeaderBg = new Color(0.12f, 0.14f, 0.20f, 0.92f);
        private static readonly Color InputBg = new Color(0.05f, 0.06f, 0.09f, 0.92f);
        private static readonly Color AccentBlue = new Color(0.32f, 0.56f, 0.95f, 1f);
        private static readonly Color DangerRed = new Color(0.76f, 0.27f, 0.30f, 0.95f);
        private static readonly Color NeutralBtn = new Color(0.24f, 0.27f, 0.34f, 0.95f);
        private static readonly Color TextPrimary = new Color(0.95f, 0.96f, 0.98f, 1f);
        private static readonly Color TextMuted = new Color(0.74f, 0.78f, 0.86f, 1f);

        private void Awake()
        {
            ResolveDependencies();

            if (disableLegacySimpleChatOnStart)
            {
                SimpleChatUI legacy = GetComponent<SimpleChatUI>();
                if (legacy != null)
                {
                    legacy.enabled = false;
                }
            }

            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            EnsureEventSystem();
            BuildCanvas();
            RefreshHeader();
            RefreshStatusStrip();
        }

        private void OnEnable()
        {
            if (llmClient != null)
            {
                llmClient.OnReplyReceived += HandleReply;
                llmClient.OnError += HandleError;
            }

            if (actionExecutor != null)
            {
                actionExecutor.OnActionCompleted += HandleActionCompleted;
            }
        }

        private void OnDisable()
        {
            if (llmClient != null)
            {
                llmClient.OnReplyReceived -= HandleReply;
                llmClient.OnError -= HandleError;
            }

            if (actionExecutor != null)
            {
                actionExecutor.OnActionCompleted -= HandleActionCompleted;
            }
        }

        private void Update()
        {
            if (Time.unscaledTime >= _nextStatusRefreshTime)
            {
                _nextStatusRefreshTime = Time.unscaledTime + 0.25f;
                RefreshHeader();
                if (showStatusStrip && _stateStripText != null)
                {
                    RefreshStatusStrip();
                }
            }
        }

        private void ResolveDependencies()
        {
            if (llmClient == null) llmClient = GetComponent<LocalLlmClient>();
            if (actionExecutor == null) actionExecutor = GetComponent<ActionExecutor>();
            if (itemRegistry == null) itemRegistry = GetComponent<ItemRegistry>();
            if (handController == null) handController = FindFirstObjectByType<NpcHandController>();
        }

        private void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() != null)
            {
                return;
            }

            GameObject esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>();
        }

        private void BuildCanvas()
        {
            GameObject canvasGo = new GameObject("ModernChatHUD_Canvas");
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 50;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            if (showStatusStrip)
            {
                BuildStatusStrip(canvasGo.transform);
            }

            BuildChatPanel(canvasGo.transform);
        }

        private void BuildStatusStrip(Transform parent)
        {
            GameObject strip = CreatePanel("StatusStrip", parent, PanelBg);
            RectTransform rt = strip.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(16f, -16f);
            rt.sizeDelta = new Vector2(360f, 76f);

            VerticalLayoutGroup vlg = strip.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(12, 12, 8, 8);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;

            _stateStripText = CreateText("StateText", strip.transform, string.Empty, 13, TextMuted, TextAnchor.MiddleLeft);
            _stateStripText.supportRichText = true;
        }

        private void BuildChatPanel(Transform parent)
        {
            GameObject root = CreatePanel("ChatPanel", parent, PanelBg);
            RectTransform rootRt = root.GetComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0f, 0f);
            rootRt.anchorMax = new Vector2(0f, 0f);
            rootRt.pivot = new Vector2(0f, 0f);
            rootRt.anchoredPosition = new Vector2(16f, 16f);
            rootRt.sizeDelta = new Vector2(460f, 236f);

            VerticalLayoutGroup rootLayout = root.AddComponent<VerticalLayoutGroup>();
            rootLayout.childControlWidth = true;
            rootLayout.childControlHeight = true;
            rootLayout.childForceExpandWidth = true;
            rootLayout.childForceExpandHeight = false;
            rootLayout.spacing = 0f;

            // Header (fixed 38px height)
            GameObject header = CreatePanel("Header", root.transform, HeaderBg);
            LayoutElement headerLe = header.AddComponent<LayoutElement>();
            headerLe.minHeight = 38f;
            headerLe.preferredHeight = 38f;
            headerLe.flexibleHeight = 0f;

            HorizontalLayoutGroup headerLayout = header.AddComponent<HorizontalLayoutGroup>();
            headerLayout.padding = new RectOffset(12, 8, 6, 6);
            headerLayout.spacing = 6f;
            headerLayout.childAlignment = TextAnchor.MiddleLeft;
            headerLayout.childControlWidth = true;
            headerLayout.childControlHeight = true;
            headerLayout.childForceExpandWidth = false;
            headerLayout.childForceExpandHeight = true;

            _headerStatusText = CreateText("Title", header.transform, "Anna", 14, TextPrimary, TextAnchor.MiddleLeft);
            _headerStatusText.fontStyle = FontStyle.Bold;
            LayoutElement titleLe = _headerStatusText.gameObject.AddComponent<LayoutElement>();
            titleLe.flexibleWidth = 1f;

            _cancelButton = CreateButton("CancelBtn", header.transform, "Hủy", DangerRed, 52f, () =>
            {
                if (actionExecutor != null)
                {
                    actionExecutor.CancelAll();
                }
            });

            Button toggleBtn = CreateButton("ToggleBtn", header.transform, "–", NeutralBtn, 32f, ToggleCollapse);
            _toggleLabel = toggleBtn.GetComponentInChildren<Text>();

            // Body container fills remaining height
            _chatBodyRoot = new GameObject("Body", typeof(RectTransform));
            _chatBodyRoot.transform.SetParent(root.transform, false);
            LayoutElement bodyLe = _chatBodyRoot.AddComponent<LayoutElement>();
            bodyLe.flexibleHeight = 1f;

            VerticalLayoutGroup bodyLayout = _chatBodyRoot.AddComponent<VerticalLayoutGroup>();
            bodyLayout.padding = new RectOffset(10, 10, 8, 10);
            bodyLayout.spacing = 8f;
            bodyLayout.childControlWidth = true;
            bodyLayout.childControlHeight = true;
            bodyLayout.childForceExpandWidth = true;
            bodyLayout.childForceExpandHeight = false;

            // Scroll view
            GameObject scrollGo = new GameObject("ScrollView", typeof(RectTransform), typeof(Image), typeof(Mask), typeof(ScrollRect));
            scrollGo.transform.SetParent(_chatBodyRoot.transform, false);
            scrollGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.25f);
            scrollGo.GetComponent<Mask>().showMaskGraphic = true;
            LayoutElement scrollLe = scrollGo.AddComponent<LayoutElement>();
            scrollLe.flexibleHeight = 1f;
            scrollLe.minHeight = 96f;

            _scrollRect = scrollGo.GetComponent<ScrollRect>();
            _scrollRect.horizontal = false;
            _scrollRect.vertical = true;
            _scrollRect.movementType = ScrollRect.MovementType.Clamped;
            _scrollRect.scrollSensitivity = 24f;

            GameObject contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(scrollGo.transform, false);
            RectTransform contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = new Vector2(0f, 0f);

            VerticalLayoutGroup contentLayout = contentGo.AddComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset(8, 8, 6, 6);
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;

            ContentSizeFitter contentFitter = contentGo.AddComponent<ContentSizeFitter>();
            contentFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _logText = CreateText("LogText", contentGo.transform, string.Empty, 13, TextPrimary, TextAnchor.UpperLeft);
            _logText.supportRichText = true;
            _logText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _logText.verticalOverflow = VerticalWrapMode.Overflow;

            _scrollRect.viewport = scrollGo.GetComponent<RectTransform>();
            _scrollRect.content = contentRt;

            // Input row (fixed 36px height)
            GameObject inputRow = new GameObject("InputRow", typeof(RectTransform));
            inputRow.transform.SetParent(_chatBodyRoot.transform, false);
            LayoutElement rowLe = inputRow.AddComponent<LayoutElement>();
            rowLe.minHeight = 36f;
            rowLe.preferredHeight = 36f;
            rowLe.flexibleHeight = 0f;

            HorizontalLayoutGroup rowLayout = inputRow.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 6f;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = false;
            rowLayout.childForceExpandHeight = true;

            _inputField = CreateInputField("ChatInput", inputRow.transform, "Nhập lời nhắn cho Anna...");
            LayoutElement inputLe = _inputField.gameObject.AddComponent<LayoutElement>();
            inputLe.flexibleWidth = 1f;
            _inputField.onSubmit.AddListener(_ => SendCurrentInput());

            _sendButton = CreateButton("SendBtn", inputRow.transform, "Gửi", AccentBlue, 64f, SendCurrentInput);
        }

        private void ToggleCollapse()
        {
            _isCollapsed = !_isCollapsed;
            if (_chatBodyRoot != null)
            {
                _chatBodyRoot.SetActive(!_isCollapsed);
                RectTransform rootRt = _chatBodyRoot.transform.parent as RectTransform;
                if (rootRt != null)
                {
                    rootRt.sizeDelta = _isCollapsed ? new Vector2(460f, 38f) : new Vector2(460f, 236f);
                }
            }

            if (_toggleLabel != null)
            {
                _toggleLabel.text = _isCollapsed ? "+" : "–";
            }
        }

        private void SendCurrentInput()
        {
            if (_inputField == null)
            {
                return;
            }

            string message = _inputField.text.Trim();
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            _inputField.text = string.Empty;
            AddEntry($"<color=#9EC5FF><b>Bạn:</b></color> {message}");

            if (llmClient != null)
            {
                _statusLine = "Đang gửi...";
                RefreshHeader();
                llmClient.SendPlayerMessage(message);
            }
            else
            {
                AddEntry("<color=#FF8B8B>[Lỗi]</color> Chưa gắn LocalLlmClient.");
            }

            _inputField.ActivateInputField();
        }

        private void HandleReply(string reply)
        {
            _statusLine = "Sẵn sàng";
            RefreshHeader();
            AddEntry($"<color=#FFD27D><b>Anna:</b></color> {reply}");
        }

        private void HandleError(string error)
        {
            _statusLine = "Lỗi";
            RefreshHeader();
            AddEntry($"<color=#FF8B8B>[Hệ thống]</color> {error}");
        }

        private void HandleActionCompleted(ActionResult result)
        {
            bool ok = result.status == ActionStatus.Completed.ToString();
            string tagColor = ok ? "#7BE495" : "#FF9F80";
            string tag = ok ? "OK" : result.errorCode;
            string detail = string.IsNullOrEmpty(result.result) ? result.message : result.result;
            AddEntry($"<color={tagColor}>[{tag}]</color> <color=#B8C0D0>{result.functionName}: {detail}</color>");
        }

        private void AddEntry(string richLine)
        {
            _entries.Add(richLine);
            while (_entries.Count > maxMessages)
            {
                _entries.RemoveAt(0);
            }

            if (_logText != null)
            {
                _logText.text = string.Join("\n", _entries);
            }

            Canvas.ForceUpdateCanvases();
            if (_scrollRect != null)
            {
                _scrollRect.verticalNormalizedPosition = 0f;
            }
        }

        private void RefreshHeader()
        {
            if (_headerStatusText == null)
            {
                return;
            }

            bool thinking = llmClient != null && llmClient.IsRequestInFlight;
            string status = thinking ? "Đang suy nghĩ..." : _statusLine;
            _headerStatusText.text = $"Anna  <size=12><color=#B8C0D0>• {status}</color></size>";

            if (_sendButton != null)
            {
                _sendButton.interactable = !thinking;
            }

            if (_cancelButton != null)
            {
                _cancelButton.interactable = actionExecutor != null && (actionExecutor.IsBusy || actionExecutor.QueuedCount > 0);
            }
        }

        private void RefreshStatusStrip()
        {
            if (_stateStripText == null)
            {
                return;
            }

            string npcHeld = handController != null && handController.IsHoldingItem
                ? handController.HeldItem.DisplayName
                : "Trống";

            List<string> equipped = new List<string>();
            List<string> playerHeld = new List<string>();
            if (itemRegistry != null)
            {
                foreach (string id in itemRegistry.GetAllItemIds())
                {
                    if (!itemRegistry.TryGetItem(id, out WorldItem item))
                    {
                        continue;
                    }

                    if (item.State == ItemState.Equipped) equipped.Add(item.DisplayName);
                    else if (item.State == ItemState.HeldByPlayer) playerHeld.Add(item.DisplayName);
                }
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"<b>Tay Anna:</b> {npcHeld}");
            sb.AppendLine($"<b>Đang mặc/đội:</b> {(equipped.Count > 0 ? string.Join(", ", equipped) : "Không có")}");
            if (playerHeld.Count > 0)
            {
                sb.Append($"<b>Tay bạn:</b> <color=#FFD27D>{string.Join(", ", playerHeld)}</color> <i>(click bàn để đặt lại)</i>");
            }
            else
            {
                sb.Append("<b>Tay bạn:</b> Trống");
            }

            _stateStripText.text = sb.ToString();
        }

        private GameObject CreatePanel(string name, Transform parent, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            return go;
        }

        private Text CreateText(string name, Transform parent, string text, int size, Color color, TextAnchor alignment)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            Text t = go.GetComponent<Text>();
            t.font = _font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = alignment;
            t.raycastTarget = false;
            return t;
        }

        private Button CreateButton(string name, Transform parent, string label, Color bg, float width, UnityEngine.Events.UnityAction onClick)
        {
            GameObject go = CreatePanel(name, parent, bg);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.minWidth = width;

            Button btn = go.AddComponent<Button>();
            btn.onClick.AddListener(onClick);

            Text txt = CreateText("Label", go.transform, label, 13, TextPrimary, TextAnchor.MiddleCenter);
            RectTransform trt = txt.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
            return btn;
        }

        private InputField CreateInputField(string name, Transform parent, string placeholder)
        {
            GameObject go = CreatePanel(name, parent, InputBg);
            InputField field = go.AddComponent<InputField>();

            Text ph = CreateText("Placeholder", go.transform, placeholder, 13, new Color(0.55f, 0.59f, 0.68f, 0.8f), TextAnchor.MiddleLeft);
            ph.fontStyle = FontStyle.Italic;
            RectTransform phRt = ph.GetComponent<RectTransform>();
            phRt.anchorMin = Vector2.zero;
            phRt.anchorMax = Vector2.one;
            phRt.offsetMin = new Vector2(10f, 2f);
            phRt.offsetMax = new Vector2(-10f, -2f);

            Text text = CreateText("Text", go.transform, string.Empty, 13, TextPrimary, TextAnchor.MiddleLeft);
            RectTransform textRt = text.GetComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(10f, 2f);
            textRt.offsetMax = new Vector2(-10f, -2f);

            field.textComponent = text;
            field.placeholder = ph;
            return field;
        }
    }
}
