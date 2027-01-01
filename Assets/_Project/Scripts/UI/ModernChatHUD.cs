using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.AI;
using NeverBeAlone.AI.Dialogue;
using NeverBeAlone.Environment;
using NeverBeAlone.Interaction;
using NeverBeAlone.Items;
using NeverBeAlone.Memory;
using NeverBeAlone.NPC;

namespace NeverBeAlone.UI
{
    /// <summary>
    /// Modern dark-glass uGUI chat panel with real-time NDJSON streaming bubble updates,
    /// floating 0ms micro-bark subtitle pill, Ollama health/template badge, hybrid memory drawer,
    /// proactive speech toggle, camera controls, and MiSide-style world hover cues.
    /// </summary>
    [DisallowMultipleComponent]
    public class ModernChatHUD : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private LocalLlmClient llmClient;
        [SerializeField] private DialogueOrchestrator orchestrator;
        [SerializeField] private ActionExecutor actionExecutor;
        [SerializeField] private ItemRegistry itemRegistry;
        [SerializeField] private NpcHandController handController;
        [SerializeField] private MemoryManager memoryManager;
        [SerializeField] private NpcAutonomousController autonomousController;
        [SerializeField] private OllamaHealthChecker healthChecker;
        [SerializeField] private InteractionHoverDetector hoverDetector;
        [SerializeField] private RoomCameraController cameraController;

        [Header("Behavior")]
        [SerializeField] private int maxMessages = 35;
        [SerializeField] private bool showStatusStrip = true;
        [SerializeField, Min(1.5f)] private float barkSubtitleDuration = 3.0f;

        private readonly List<string> _entries = new List<string>();
        private int _streamingEntryIndex = -1;

        private Font _font;
        private Canvas _canvas;
        private GameObject _chatBodyRoot;
        private GameObject _memoryDrawerRoot;
        private GameObject _hoverPillRoot;
        private GameObject _barkSubtitleRoot;

        private Text _headerStatusText;
        private Text _healthBtnLabel;
        private Image _healthBtnImage;
        private Text _logText;
        private Text _toggleLabel;
        private Text _stateStripText;
        private Text _proactiveBtnLabel;
        private Text _memoryDrawerText;
        private Text _resetConfirmLabel;
        private Text _hoverPillText;
        private Text _barkSubtitleText;

        private InputField _inputField;
        private Button _sendButton;
        private Button _cancelButton;
        private ScrollRect _scrollRect;

        private bool _isCollapsed;
        private bool _isMemoryDrawerOpen;
        private bool _pendingMemoryResetConfirm;
        private float _resetConfirmExpireTime;
        private float _barkHideTime;
        private string _statusLine = "Sẵn sàng";
        private float _nextStatusRefreshTime;

        private static readonly Color PanelBg = new Color(0.08f, 0.09f, 0.13f, 0.86f);
        private static readonly Color HeaderBg = new Color(0.12f, 0.14f, 0.20f, 0.94f);
        private static readonly Color InputBg = new Color(0.05f, 0.06f, 0.09f, 0.94f);
        private static readonly Color AccentBlue = new Color(0.32f, 0.56f, 0.95f, 1f);
        private static readonly Color OkGreen = new Color(0.19f, 0.55f, 0.36f, 0.95f);
        private static readonly Color WarnAmber = new Color(0.72f, 0.49f, 0.16f, 0.95f);
        private static readonly Color DangerRed = new Color(0.76f, 0.27f, 0.30f, 0.95f);
        private static readonly Color NeutralBtn = new Color(0.22f, 0.25f, 0.32f, 0.95f);
        private static readonly Color TextPrimary = new Color(0.95f, 0.96f, 0.98f, 1f);
        private static readonly Color TextMuted = new Color(0.75f, 0.79f, 0.87f, 1f);

        private void Awake()
        {
            ResolveDependencies();

            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            EnsureEventSystem();
            BuildCanvas();
            RefreshHeader();
            RefreshStatusStrip();
            RefreshHealthBadge();
            RefreshProactiveButton();
        }

        private void OnEnable()
        {
            ResolveDependencies();

            if (orchestrator != null)
            {
                orchestrator.OnTurnThinkingStarted += HandleTurnThinkingStarted;
                orchestrator.OnTurnStreamProgress += HandleTurnStreamProgress;
                orchestrator.OnTurnCompleted += HandleTurnCompleted;
                orchestrator.OnTurnCancelled += HandleTurnCancelled;
                orchestrator.OnMicroBarkEmitted += HandleMicroBarkEmitted;
            }
            else if (llmClient != null)
            {
                llmClient.OnReplyReceived += HandleLegacyReply;
            }

            if (llmClient != null)
            {
                llmClient.OnError += HandleError;
            }

            if (actionExecutor != null)
            {
                actionExecutor.OnActionCompleted += HandleActionCompleted;
            }

            if (healthChecker != null)
            {
                healthChecker.OnStatusChanged += HandleHealthStatusChanged;
            }

            if (hoverDetector != null)
            {
                hoverDetector.OnHoverHintChanged += HandleHoverHintChanged;
            }

            if (memoryManager != null)
            {
                memoryManager.OnMemoryChanged += HandleMemoryChanged;
            }
        }

        private void OnDisable()
        {
            if (orchestrator != null)
            {
                orchestrator.OnTurnThinkingStarted -= HandleTurnThinkingStarted;
                orchestrator.OnTurnStreamProgress -= HandleTurnStreamProgress;
                orchestrator.OnTurnCompleted -= HandleTurnCompleted;
                orchestrator.OnTurnCancelled -= HandleTurnCancelled;
                orchestrator.OnMicroBarkEmitted -= HandleMicroBarkEmitted;
            }
            else if (llmClient != null)
            {
                llmClient.OnReplyReceived -= HandleLegacyReply;
            }

            if (llmClient != null)
            {
                llmClient.OnError -= HandleError;
            }

            if (actionExecutor != null)
            {
                actionExecutor.OnActionCompleted -= HandleActionCompleted;
            }

            if (healthChecker != null)
            {
                healthChecker.OnStatusChanged -= HandleHealthStatusChanged;
            }

            if (hoverDetector != null)
            {
                hoverDetector.OnHoverHintChanged -= HandleHoverHintChanged;
            }

            if (memoryManager != null)
            {
                memoryManager.OnMemoryChanged -= HandleMemoryChanged;
            }
        }

        private void Update()
        {
            if (_pendingMemoryResetConfirm && Time.unscaledTime >= _resetConfirmExpireTime)
            {
                CancelPendingResetConfirm();
            }

            if (_barkSubtitleRoot != null && _barkSubtitleRoot.activeSelf && Time.unscaledTime >= _barkHideTime)
            {
                _barkSubtitleRoot.SetActive(false);
            }

            if (Time.unscaledTime >= _nextStatusRefreshTime)
            {
                _nextStatusRefreshTime = Time.unscaledTime + 0.20f;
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
            if (orchestrator == null)
            {
                orchestrator = GetComponent<DialogueOrchestrator>();
                if (orchestrator == null && llmClient != null)
                {
                    orchestrator = llmClient.Orchestrator;
                }
            }

            if (actionExecutor == null) actionExecutor = GetComponent<ActionExecutor>();
            if (itemRegistry == null) itemRegistry = GetComponent<ItemRegistry>();
            if (handController == null) handController = FindAnyObjectByType<NpcHandController>();
            if (memoryManager == null) memoryManager = GetComponent<MemoryManager>();
            if (autonomousController == null) autonomousController = GetComponent<NpcAutonomousController>();

            if (healthChecker == null)
            {
                healthChecker = GetComponent<OllamaHealthChecker>();
                if (healthChecker == null && llmClient != null)
                {
                    healthChecker = llmClient.HealthChecker;
                }
            }

            if (hoverDetector == null)
            {
                hoverDetector = GetComponent<InteractionHoverDetector>();
                if (hoverDetector == null)
                {
                    hoverDetector = gameObject.AddComponent<InteractionHoverDetector>();
                }
            }

            if (cameraController == null && Camera.main != null)
            {
                cameraController = Camera.main.GetComponent<RoomCameraController>();
                if (cameraController == null)
                {
                    cameraController = Camera.main.gameObject.AddComponent<RoomCameraController>();
                }
            }
        }

        private void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null)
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

            BuildMemoryDrawer(canvasGo.transform);
            BuildBarkSubtitlePill(canvasGo.transform);
            BuildHoverPill(canvasGo.transform);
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
            rt.sizeDelta = new Vector2(392f, 142f);

            VerticalLayoutGroup vlg = strip.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(12, 12, 8, 8);
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            _stateStripText = CreateText("StateText", strip.transform, string.Empty, 12, TextMuted, TextAnchor.UpperLeft);
            _stateStripText.supportRichText = true;
            LayoutElement textLe = _stateStripText.gameObject.AddComponent<LayoutElement>();
            textLe.flexibleHeight = 1f;
            textLe.minHeight = 86f;

            GameObject toolbar = new GameObject("QuickControls", typeof(RectTransform));
            toolbar.transform.SetParent(strip.transform, false);
            LayoutElement toolbarLe = toolbar.AddComponent<LayoutElement>();
            toolbarLe.minHeight = 26f;
            toolbarLe.preferredHeight = 26f;
            toolbarLe.flexibleHeight = 0f;

            HorizontalLayoutGroup hlg = toolbar.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            Button proactiveBtn = CreateButton("ProactiveBtn", toolbar.transform, "Chủ động: Bật", NeutralBtn, 122f, ToggleProactiveSpeech, 11);
            _proactiveBtnLabel = proactiveBtn.GetComponentInChildren<Text>();

            CreateButton("MemoryBtn", toolbar.transform, "Ký ức", NeutralBtn, 72f, ToggleMemoryDrawer, 11);
            CreateButton("FocusCamBtn", toolbar.transform, "Cận cảnh (F)", NeutralBtn, 90f, () =>
            {
                if (cameraController != null) cameraController.FocusOnCharacter(1.85f);
            }, 11);
            CreateButton("ResetCamBtn", toolbar.transform, "Góc gốc", NeutralBtn, 66f, () =>
            {
                if (cameraController != null) cameraController.ResetView();
            }, 11);
        }

        private void BuildMemoryDrawer(Transform parent)
        {
            _memoryDrawerRoot = CreatePanel("MemoryDrawer", parent, PanelBg);
            RectTransform rt = _memoryDrawerRoot.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(418f, -16f);
            rt.sizeDelta = new Vector2(390f, 276f);

            VerticalLayoutGroup vlg = _memoryDrawerRoot.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(12, 12, 10, 10);
            vlg.spacing = 8f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            GameObject headerRow = new GameObject("DrawerHeader", typeof(RectTransform));
            headerRow.transform.SetParent(_memoryDrawerRoot.transform, false);
            LayoutElement hrLe = headerRow.AddComponent<LayoutElement>();
            hrLe.minHeight = 26f;
            hrLe.preferredHeight = 26f;

            HorizontalLayoutGroup hrLayout = headerRow.AddComponent<HorizontalLayoutGroup>();
            hrLayout.spacing = 6f;
            hrLayout.childControlWidth = true;
            hrLayout.childControlHeight = true;
            hrLayout.childForceExpandWidth = false;

            Text title = CreateText("Title", headerRow.transform, "Ký ức & Quan hệ của Anna", 13, TextPrimary, TextAnchor.MiddleLeft);
            title.fontStyle = FontStyle.Bold;
            title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            Button resetBtn = CreateButton("ResetMemBtn", headerRow.transform, "Xóa nhớ", DangerRed, 88f, HandleMemoryResetClicked, 11);
            _resetConfirmLabel = resetBtn.GetComponentInChildren<Text>();

            CreateButton("CloseMemBtn", headerRow.transform, "×", NeutralBtn, 26f, ToggleMemoryDrawer, 13);

            _memoryDrawerText = CreateText("MemoryBody", _memoryDrawerRoot.transform, string.Empty, 12, TextMuted, TextAnchor.UpperLeft);
            _memoryDrawerText.supportRichText = true;
            _memoryDrawerText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _memoryDrawerText.verticalOverflow = VerticalWrapMode.Truncate;
            LayoutElement bodyLe = _memoryDrawerText.gameObject.AddComponent<LayoutElement>();
            bodyLe.flexibleHeight = 1f;

            _memoryDrawerRoot.SetActive(false);
        }

        private void BuildBarkSubtitlePill(Transform parent)
        {
            _barkSubtitleRoot = CreatePanel("AnnaVoiceSubtitlePill", parent, new Color(0.10f, 0.11f, 0.17f, 0.90f));
            RectTransform rt = _barkSubtitleRoot.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(180f, 64f);
            rt.sizeDelta = new Vector2(420f, 38f);

            _barkSubtitleRoot.GetComponent<Image>().raycastTarget = false;

            _barkSubtitleText = CreateText("SubtitleText", _barkSubtitleRoot.transform, string.Empty, 13, TextPrimary, TextAnchor.MiddleCenter);
            _barkSubtitleText.supportRichText = true;
            RectTransform trt = _barkSubtitleText.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(14f, 2f);
            trt.offsetMax = new Vector2(-14f, -2f);

            _barkSubtitleRoot.SetActive(false);
        }

        private void BuildHoverPill(Transform parent)
        {
            _hoverPillRoot = CreatePanel("InteractionHoverPill", parent, new Color(0.07f, 0.09f, 0.14f, 0.88f));
            RectTransform rt = _hoverPillRoot.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(180f, 22f);
            rt.sizeDelta = new Vector2(400f, 34f);

            _hoverPillRoot.GetComponent<Image>().raycastTarget = false;

            _hoverPillText = CreateText("HoverText", _hoverPillRoot.transform, string.Empty, 13, new Color(1f, 0.88f, 0.58f, 1f), TextAnchor.MiddleCenter);
            _hoverPillText.fontStyle = FontStyle.Bold;
            RectTransform trt = _hoverPillText.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(12f, 2f);
            trt.offsetMax = new Vector2(-12f, -2f);

            _hoverPillRoot.SetActive(false);
        }

        private void BuildChatPanel(Transform parent)
        {
            GameObject root = CreatePanel("ChatPanel", parent, PanelBg);
            RectTransform rootRt = root.GetComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0f, 0f);
            rootRt.anchorMax = new Vector2(0f, 0f);
            rootRt.pivot = new Vector2(0f, 0f);
            rootRt.anchoredPosition = new Vector2(16f, 16f);
            rootRt.sizeDelta = new Vector2(476f, 242f);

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

            Button healthBtn = CreateButton("HealthBadgeBtn", header.transform, "● Đang kiểm tra", NeutralBtn, 134f, HandleHealthBadgeClicked, 11);
            _healthBtnLabel = healthBtn.GetComponentInChildren<Text>();
            _healthBtnImage = healthBtn.GetComponent<Image>();

            _cancelButton = CreateButton("CancelBtn", header.transform, "Hủy", DangerRed, 48f, () =>
            {
                if (orchestrator != null && orchestrator.IsTurnActive)
                {
                    orchestrator.CancelActiveTurn();
                }

                if (actionExecutor != null)
                {
                    actionExecutor.CancelAll();
                }
            }, 12);

            Button toggleBtn = CreateButton("ToggleBtn", header.transform, "–", NeutralBtn, 30f, ToggleCollapse, 13);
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

            _sendButton = CreateButton("SendBtn", inputRow.transform, "Gửi", AccentBlue, 64f, SendCurrentInput, 13);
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
                    rootRt.sizeDelta = _isCollapsed ? new Vector2(476f, 38f) : new Vector2(476f, 242f);
                }
            }

            if (_toggleLabel != null)
            {
                _toggleLabel.text = _isCollapsed ? "+" : "–";
            }
        }

        private void ToggleProactiveSpeech()
        {
            if (autonomousController == null)
            {
                return;
            }

            autonomousController.SetProactiveSpeechEnabled(!autonomousController.IsProactiveSpeechEnabled);
            RefreshProactiveButton();
        }

        private void ToggleMemoryDrawer()
        {
            if (_memoryDrawerRoot == null)
            {
                return;
            }

            _isMemoryDrawerOpen = !_isMemoryDrawerOpen;
            CancelPendingResetConfirm();
            _memoryDrawerRoot.SetActive(_isMemoryDrawerOpen);

            if (_isMemoryDrawerOpen)
            {
                RefreshMemoryDrawer();
            }
        }

        private void HandleMemoryResetClicked()
        {
            if (memoryManager == null)
            {
                return;
            }

            if (!_pendingMemoryResetConfirm)
            {
                _pendingMemoryResetConfirm = true;
                _resetConfirmExpireTime = Time.unscaledTime + 4f;
                if (_resetConfirmLabel != null)
                {
                    _resetConfirmLabel.text = "Chắc chắn?";
                }
                return;
            }

            CancelPendingResetConfirm();
            memoryManager.ResetMemory();
            AddEntry("<color=#B8C0D0>[Hệ thống] Đã đặt lại toàn bộ ký ức và điểm thân thiết của Anna.</color>");
            RefreshMemoryDrawer();
        }

        private void CancelPendingResetConfirm()
        {
            _pendingMemoryResetConfirm = false;
            if (_resetConfirmLabel != null)
            {
                _resetConfirmLabel.text = "Xóa nhớ";
            }
        }

        private void HandleHealthBadgeClicked()
        {
            if (healthChecker == null)
            {
                return;
            }

            if (healthChecker.Status == OllamaConnectionStatus.Ready &&
                llmClient != null &&
                !llmClient.IsRequestInFlight &&
                healthChecker.AvailableModels.Count > 1)
            {
                IReadOnlyList<string> models = healthChecker.AvailableModels;
                int currentIdx = -1;
                for (int i = 0; i < models.Count; i++)
                {
                    if (models[i].StartsWith(llmClient.ModelName, System.StringComparison.OrdinalIgnoreCase) ||
                        llmClient.ModelName.StartsWith(models[i], System.StringComparison.OrdinalIgnoreCase))
                    {
                        currentIdx = i;
                        break;
                    }
                }

                string nextModel = models[(currentIdx + 1) % models.Count];
                llmClient.SetModelName(nextModel);
                AddEntry($"<color=#9EC5FF>[AI]</color> Đang kiểm tra & chuyển model: <b>{nextModel}</b>");
                healthChecker.CheckHealth();
                return;
            }

            healthChecker.CheckHealth();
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
            FinalizeAnyPendingStreamSlot();
            AddEntry($"<color=#9EC5FF><b>Bạn:</b></color> {message}");

            if (orchestrator != null)
            {
                _statusLine = "Đang nghĩ...";
                RefreshHeader();
                orchestrator.SubmitPlayerMessage(message);
            }
            else if (llmClient != null)
            {
                _statusLine = "Đang gửi...";
                RefreshHeader();
                llmClient.SendPlayerMessage(message);
            }
            else
            {
                AddEntry("<color=#FF8B8B>[Lỗi]</color> Chưa gắn DialogueOrchestrator / LocalLlmClient.");
            }

            _inputField.ActivateInputField();
        }

        private void HandleTurnThinkingStarted(bool isProactive)
        {
            _statusLine = "Đang nghĩ...";
            RefreshHeader();

            if (!isProactive)
            {
                FinalizeAnyPendingStreamSlot();
                _entries.Add("<color=#FFD27D><b>Anna:</b></color> <color=#95A0B5><i>Đang nghĩ...</i></color>");
                _streamingEntryIndex = _entries.Count - 1;
                TrimAndRenderLog();
            }
        }

        private void HandleTurnStreamProgress(string partialReply, bool isProactive)
        {
            if (string.IsNullOrEmpty(partialReply))
            {
                return;
            }

            _statusLine = "Đang nói...";
            string line = $"<color=#FFD27D><b>Anna:</b></color> {partialReply}<color=#9EC5FF>▍</color>";

            if (_streamingEntryIndex >= 0 && _streamingEntryIndex < _entries.Count)
            {
                _entries[_streamingEntryIndex] = line;
            }
            else
            {
                _entries.Add(line);
                _streamingEntryIndex = _entries.Count - 1;
            }

            TrimAndRenderLog();
        }

        private void HandleTurnCompleted(string finalReply, string _, bool __)
        {
            _statusLine = "Sẵn sàng";
            RefreshHeader();

            string finalLine = $"<color=#FFD27D><b>Anna:</b></color> {finalReply}";
            if (_streamingEntryIndex >= 0 && _streamingEntryIndex < _entries.Count)
            {
                _entries[_streamingEntryIndex] = finalLine;
                _streamingEntryIndex = -1;
                TrimAndRenderLog();
            }
            else
            {
                AddEntry(finalLine);
            }
        }

        private void HandleTurnCancelled()
        {
            _statusLine = "Sẵn sàng";
            RefreshHeader();

            if (_streamingEntryIndex >= 0 && _streamingEntryIndex < _entries.Count)
            {
                if (_entries[_streamingEntryIndex].Contains("<i>Đang nghĩ...</i>"))
                {
                    _entries.RemoveAt(_streamingEntryIndex);
                }
                else
                {
                    _entries[_streamingEntryIndex] = _entries[_streamingEntryIndex].Replace("<color=#9EC5FF>▍</color>", " <i>(đã ngắt)</i>");
                }
                _streamingEntryIndex = -1;
                TrimAndRenderLog();
            }
        }

        private void HandleMicroBarkEmitted(string barkText, string _)
        {
            if (string.IsNullOrWhiteSpace(barkText) || _barkSubtitleRoot == null || _barkSubtitleText == null)
            {
                return;
            }

            _barkSubtitleText.text = $"<color=#FFD27D><b>Anna:</b></color> <i>{barkText}</i>";
            _barkSubtitleRoot.SetActive(true);
            _barkHideTime = Time.unscaledTime + barkSubtitleDuration;
        }

        private void HandleLegacyReply(string reply)
        {
            _statusLine = "Sẵn sàng";
            RefreshHeader();
            AddEntry($"<color=#FFD27D><b>Anna:</b></color> {reply}");
        }

        private void HandleError(string error)
        {
            _statusLine = "Lỗi";
            HandleTurnCancelled();
            AddEntry($"<color=#FF8B8B>[Hệ thống]</color> {error}");
            if (healthChecker != null)
            {
                healthChecker.CheckHealth();
            }
        }

        private void HandleActionCompleted(ActionResult result)
        {
            bool ok = result.status == ActionStatus.Completed.ToString();
            string tagColor = ok ? "#7BE495" : "#FF9F80";
            string tag = ok ? "OK" : result.errorCode;
            string detail = string.IsNullOrEmpty(result.result) ? result.message : result.result;
            AddEntry($"<color={tagColor}>[{tag}]</color> <color=#B8C0D0>{result.functionName}: {detail}</color>");
        }

        private void HandleHealthStatusChanged(OllamaConnectionStatus status, string message)
        {
            RefreshHealthBadge();
            if (status == OllamaConnectionStatus.Offline ||
                status == OllamaConnectionStatus.ModelMissing ||
                status == OllamaConnectionStatus.TemplateBroken)
            {
                AddEntry($"<color=#FFBE76>[Ollama]</color> {message} (bấm nút góc phải khung chat để thử lại).");
            }
        }

        private void HandleHoverHintChanged(string hint)
        {
            if (_hoverPillRoot == null || _hoverPillText == null)
            {
                return;
            }

            bool hasHint = !string.IsNullOrWhiteSpace(hint);
            _hoverPillRoot.SetActive(hasHint);
            if (hasHint)
            {
                _hoverPillText.text = hint;
            }
        }

        private void HandleMemoryChanged(MemoryData _)
        {
            RefreshStatusStrip();
            if (_isMemoryDrawerOpen)
            {
                RefreshMemoryDrawer();
            }
        }

        private void FinalizeAnyPendingStreamSlot()
        {
            if (_streamingEntryIndex >= 0 && _streamingEntryIndex < _entries.Count)
            {
                _entries[_streamingEntryIndex] = _entries[_streamingEntryIndex].Replace("<color=#9EC5FF>▍</color>", string.Empty);
            }
            _streamingEntryIndex = -1;
        }

        private void AddEntry(string richLine)
        {
            _entries.Add(richLine);
            TrimAndRenderLog();
        }

        private void TrimAndRenderLog()
        {
            while (_entries.Count > maxMessages)
            {
                _entries.RemoveAt(0);
                if (_streamingEntryIndex >= 0)
                {
                    _streamingEntryIndex--;
                }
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

            bool activePlayerTurn = orchestrator != null
                ? (orchestrator.IsTurnActive && !orchestrator.IsProactiveTurnActive)
                : (llmClient != null && llmClient.IsRequestInFlight);

            string status = activePlayerTurn ? _statusLine : (_statusLine == "Đang nghĩ..." || _statusLine == "Đang nói..." ? "Sẵn sàng" : _statusLine);
            _headerStatusText.text = $"Anna  <size=12><color=#B8C0D0>• {status}</color></size>";

            if (_sendButton != null)
            {
                _sendButton.interactable = !activePlayerTurn;
            }

            if (_cancelButton != null)
            {
                bool canCancelStream = orchestrator != null && orchestrator.IsTurnActive;
                bool canCancelActions = actionExecutor != null && (actionExecutor.IsBusy || actionExecutor.QueuedCount > 0);
                _cancelButton.interactable = canCancelStream || canCancelActions;
            }
        }

        private void RefreshHealthBadge()
        {
            if (_healthBtnLabel == null || _healthBtnImage == null)
            {
                return;
            }

            if (healthChecker == null)
            {
                _healthBtnLabel.text = "● Local AI";
                _healthBtnImage.color = NeutralBtn;
                return;
            }

            switch (healthChecker.Status)
            {
                case OllamaConnectionStatus.Ready:
                    string shortModel = llmClient != null
                        ? OllamaHealthChecker.ShortenModelName(llmClient.ModelName)
                        : "AI Sẵn sàng";
                    _healthBtnLabel.text = $"● {shortModel}";
                    _healthBtnImage.color = OkGreen;
                    break;
                case OllamaConnectionStatus.TemplateBroken:
                    _healthBtnLabel.text = "● Lỗi Template ↻";
                    _healthBtnImage.color = WarnAmber;
                    break;
                case OllamaConnectionStatus.ModelMissing:
                    _healthBtnLabel.text = "● Thiếu model";
                    _healthBtnImage.color = WarnAmber;
                    break;
                case OllamaConnectionStatus.Offline:
                    _healthBtnLabel.text = "● Ollama tắt ↻";
                    _healthBtnImage.color = DangerRed;
                    break;
                default:
                    _healthBtnLabel.text = "● Kiểm tra...";
                    _healthBtnImage.color = NeutralBtn;
                    break;
            }
        }

        private void RefreshProactiveButton()
        {
            if (_proactiveBtnLabel == null)
            {
                return;
            }

            bool on = autonomousController == null || autonomousController.IsProactiveSpeechEnabled;
            _proactiveBtnLabel.text = on ? "Chủ động: Bật" : "Chủ động: Tắt";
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
            sb.AppendLine($"<b>Tay Anna:</b> {npcHeld}   •   <b>Đang đội/mặc:</b> {(equipped.Count > 0 ? string.Join(", ", equipped) : "Không")}");
            if (playerHeld.Count > 0)
            {
                sb.AppendLine($"<b>Tay bạn:</b> <color=#FFD27D>{string.Join(", ", playerHeld)}</color> <i>(click bàn để đặt lại)</i>");
            }
            else
            {
                sb.AppendLine("<b>Tay bạn:</b> Trống   •   <color=#95A0B5><i>Chuột phải: Xoay • Lăn: Zoom</i></color>");
            }

            if (memoryManager != null && memoryManager.Data != null)
            {
                MemoryData mem = memoryManager.Data;
                string nameTag = !string.IsNullOrWhiteSpace(mem.playerName) ? $" • Anh <b>{mem.playerName}</b>" : string.Empty;
                sb.Append($"<b>Thân thiết:</b> <color=#FFD27D>{mem.affinity}/100</color> ({memoryManager.GetAffinityTierLabel()}){nameTag} • Ký ức: {mem.facts.Count}");
            }
            else
            {
                sb.Append("<b>Thân thiết:</b> Chưa gắn MemoryManager");
            }

            _stateStripText.text = sb.ToString();
        }

        private void RefreshMemoryDrawer()
        {
            if (_memoryDrawerText == null)
            {
                return;
            }

            if (memoryManager == null || memoryManager.Data == null)
            {
                _memoryDrawerText.text = "Chưa kết nối MemoryManager.";
                return;
            }

            MemoryData mem = memoryManager.Data;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"<b>Tên người chơi:</b> {(string.IsNullOrWhiteSpace(mem.playerName) ? "<i>Chưa giới thiệu</i>" : mem.playerName)}");
            sb.AppendLine($"<b>Độ thân thiết:</b> {mem.affinity}/100 ({memoryManager.GetAffinityTierLabel()}) • <b>Tâm trạng:</b> {mem.currentMood}");
            sb.AppendLine($"<b>Tương tác:</b> {mem.totalConversations} câu trò chuyện • {mem.totalTouches} lần chạm");

            if (!string.IsNullOrWhiteSpace(mem.recentSummary))
            {
                sb.AppendLine($"<b>Mạch chuyện vừa qua:</b> <i>{mem.recentSummary}</i>");
            }

            sb.AppendLine();
            sb.AppendLine("<b>Ghi nhớ & Sở thích dài hạn:</b>");

            if (mem.facts == null || mem.facts.Count == 0)
            {
                sb.AppendLine("<i>Chưa có ghi nhớ nào (hãy chia sẻ tên hoặc sở thích với Anna).</i>");
            }
            else
            {
                int start = Mathf.Max(0, mem.facts.Count - 7);
                for (int i = mem.facts.Count - 1; i >= start; i--)
                {
                    sb.AppendLine($"• {mem.facts[i]}");
                }
            }

            _memoryDrawerText.text = sb.ToString();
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

        private Button CreateButton(
            string name,
            Transform parent,
            string label,
            Color bg,
            float width,
            UnityEngine.Events.UnityAction onClick,
            int fontSize = 13)
        {
            GameObject go = CreatePanel(name, parent, bg);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.minWidth = width;

            Button btn = go.AddComponent<Button>();
            btn.onClick.AddListener(onClick);

            Text txt = CreateText("Label", go.transform, label, fontSize, TextPrimary, TextAnchor.MiddleCenter);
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
