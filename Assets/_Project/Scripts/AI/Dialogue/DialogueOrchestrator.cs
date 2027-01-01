using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.AI.Contracts;
using NeverBeAlone.AI.Validation;
using NeverBeAlone.Character;
using NeverBeAlone.Environment;
using NeverBeAlone.Interaction;
using NeverBeAlone.Items;
using NeverBeAlone.Memory;

namespace NeverBeAlone.AI.Dialogue
{
    /// <summary>
    /// Central multi-channel dialogue coordinator (SOLID Single Responsibility: turn lifecycle & routing).
    /// Connects Player Chat, Touch Micro-Barks, Proactive Cues, Streaming Transport, Output Guardrails,
    /// Expression/Attention controllers, ActionExecutor, Session/Long-Term Memory, and Phase 9/10 Hooks.
    /// </summary>
    [DisallowMultipleComponent]
    public class DialogueOrchestrator : MonoBehaviour
    {
        [Header("Core Dependencies (Auto-resolved if empty)")]
        [SerializeField] private LocalLlmClient llmClient;
        [SerializeField] private PromptBuilder promptBuilder;
        [SerializeField] private ConversationSessionStore sessionStore;
        [SerializeField] private DialogueOutputValidator outputValidator;
        [SerializeField] private MemoryManager memoryManager;
        [SerializeField] private WorldEventFeed eventFeed;
        [SerializeField] private ActionExecutor actionExecutor;
        [SerializeField] private AiExpressionBridge expressionBridge;
        [SerializeField] private DirectInteractionDetector interactionDetector;
        [SerializeField] private PlayerSurfacePlaceController surfacePlaceController;
        [SerializeField] private OllamaHealthChecker healthChecker;

        [Header("Character Presence")]
        [SerializeField] private CharacterAttentionController attentionController;

        [Header("Micro-Bark Tuning")]
        [SerializeField] private bool enableTouchMicroBarks = true;
        [SerializeField, Min(1.5f)] private float touchBarkCooldownSeconds = 4.2f;

        private readonly ContextualBarkBank _barkBank = new ContextualBarkBank();
        private CancellationTokenSource _activeTurnCts;
        private bool _isTurnActive;
        private bool _activeTurnIsProactive;
        private bool _lastActionChainFromPlayer;

        private ISpeechSynthesisHook[] _speechHooks = Array.Empty<ISpeechSynthesisHook>();
        private ICharacterGestureHook[] _gestureHooks = Array.Empty<ICharacterGestureHook>();

        public bool IsTurnActive => _isTurnActive;
        public bool IsProactiveTurnActive => _isTurnActive && _activeTurnIsProactive;

        public event Action<bool> OnTurnThinkingStarted; // isProactive
        public event Action<string, bool> OnTurnStreamProgress; // (partialReply, isProactive)
        public event Action<string, string, bool> OnTurnCompleted; // (finalReply, emotion, isProactive)
        public event Action OnTurnCancelled;
        public event Action<string, string> OnMicroBarkEmitted; // (barkText, emotion)

        private void Awake()
        {
            ResolveDependencies();
        }

        private void OnEnable()
        {
            ResolveDependencies();

            if (interactionDetector != null)
            {
                interactionDetector.OnInteractionDetected += HandleDirectTouch;
            }

            if (actionExecutor != null)
            {
                actionExecutor.OnActionCompleted += HandleActionCompleted;
            }
        }

        private void OnDisable()
        {
            if (interactionDetector != null)
            {
                interactionDetector.OnInteractionDetected -= HandleDirectTouch;
            }

            if (actionExecutor != null)
            {
                actionExecutor.OnActionCompleted -= HandleActionCompleted;
            }

            CancelActiveTurn();
        }

        /// <summary>
        /// Submits a player chat turn. Immediately preempts any ongoing proactive speech or autonomous physical actions.
        /// </summary>
        public async void SubmitPlayerMessage(string userText)
        {
            if (string.IsNullOrWhiteSpace(userText))
            {
                return;
            }

            // If a proactive turn is currently streaming, preempt it immediately for the player!
            if (_isTurnActive)
            {
                if (_activeTurnIsProactive)
                {
                    CancelActiveTurn();
                }
                else
                {
                    if (llmClient != null)
                    {
                        llmClient.NotifyError("Anna đang trả lời câu trước, chờ em một nhịp nhé.");
                    }
                    return;
                }
            }

            if (actionExecutor != null && actionExecutor.IsBusy && !_lastActionChainFromPlayer)
            {
                actionExecutor.CancelAll();
            }

            if (eventFeed != null)
            {
                eventFeed.MarkDialogueActivity();
            }

            DialogueStimulus stimulus = DialogueStimulus.Player(userText.Trim());
            await RunTurnPipelineAsync(stimulus);
        }

        /// <summary>
        /// Requests a non-intrusive proactive remark (e.g. head-pat streak, item placed back, or idle check-in).
        /// Quietly ignored if Anna is already speaking, busy, or if Ollama is offline.
        /// </summary>
        public async void RequestProactiveTurn(DialogueStimulusKind kind, string cueDescription)
        {
            if (_isTurnActive || string.IsNullOrWhiteSpace(cueDescription))
            {
                return;
            }

            if (healthChecker != null &&
                (healthChecker.Status == OllamaConnectionStatus.Offline ||
                 healthChecker.Status == OllamaConnectionStatus.ModelMissing))
            {
                return;
            }

            DialogueStimulus stimulus = DialogueStimulus.Proactive(kind, cueDescription);
            await RunTurnPipelineAsync(stimulus);
        }

        public void CancelActiveTurn()
        {
            if (_activeTurnCts != null)
            {
                if (!_activeTurnCts.IsCancellationRequested)
                {
                    _activeTurnCts.Cancel();
                }
                _activeTurnCts.Dispose();
                _activeTurnCts = null;
            }

            for (int i = 0; i < _speechHooks.Length; i++)
            {
                _speechHooks[i]?.CancelActiveSpeech();
            }

            if (_isTurnActive)
            {
                _isTurnActive = false;
                if (expressionBridge != null)
                {
                    expressionBridge.SetThinkingState(false);
                }
                OnTurnCancelled?.Invoke();
            }
        }

        private async Task RunTurnPipelineAsync(DialogueStimulus stimulus)
        {
            ResolveDependencies();
            if (llmClient == null || promptBuilder == null)
            {
                return;
            }

            _activeTurnCts = new CancellationTokenSource();
            CancellationToken ct = _activeTurnCts.Token;
            _isTurnActive = true;
            _activeTurnIsProactive = stimulus.isProactive;

            string turnId = Guid.NewGuid().ToString("N").Substring(0, 8);
            string earlyDetectedEmotion = AiContractConstants.EmotionNeutral;

            try
            {
                // Phase 0ms: Immediate visual acknowledgment
                if (expressionBridge != null)
                {
                    expressionBridge.SetThinkingState(true);
                }

                if (attentionController != null)
                {
                    attentionController.FocusOnPlayer(4.0f, turnBodySubtly: true);
                }

                OnTurnThinkingStarted?.Invoke(stimulus.isProactive);
                for (int i = 0; i < _speechHooks.Length; i++)
                {
                    _speechHooks[i]?.OnSpeechTurnStarted(turnId, stimulus.isProactive);
                }

                LocalLlmClient.OllamaMessageDto[] messages = promptBuilder.BuildChatMessages(
                    stimulus,
                    sessionStore != null ? sessionStore.Turns : null,
                    llmClient.EnablePronounPriming);

                CausalLlmPayload rawPayload = await llmClient.StreamChatCompletionAsync(
                    messages,
                    overrideTemperature: -1f,
                    onEarlyEmotion: emo =>
                    {
                        if (ct.IsCancellationRequested) return;
                        earlyDetectedEmotion = AiContractConstants.NormalizeEmotion(emo);
                        if (expressionBridge != null)
                        {
                            expressionBridge.ApplyStreamingEmotion(earlyDetectedEmotion);
                        }
                    },
                    onReplyProgress: (_, partialReply) =>
                    {
                        if (ct.IsCancellationRequested) return;
                        OnTurnStreamProgress?.Invoke(partialReply, stimulus.isProactive);
                    },
                    onSpeechClause: clause =>
                    {
                        if (ct.IsCancellationRequested) return;
                        for (int i = 0; i < _speechHooks.Length; i++)
                        {
                            _speechHooks[i]?.OnSpeechClauseReady(turnId, clause, earlyDetectedEmotion);
                        }
                    },
                    cancellationToken: ct);

                ct.ThrowIfCancellationRequested();

                // Retry once at low temperature if reply came back empty or had severe pronoun role inversion
                bool needsRetry = string.IsNullOrWhiteSpace(rawPayload?.reply);
                ValidatedDialogueDecision decision = null;

                if (!needsRetry && outputValidator != null)
                {
                    decision = outputValidator.Validate(stimulus, rawPayload, out bool severeRoleDrift);
                    needsRetry = severeRoleDrift || string.IsNullOrWhiteSpace(decision.reply);
                }

                if (needsRetry && !stimulus.isProactive)
                {
                    Debug.LogWarning("[DialogueOrchestrator] Phát hiện JSON rỗng hoặc lệch vai xưng hô, tự gọi lại ở temperature=0.15.");
                    rawPayload = await llmClient.StreamChatCompletionAsync(
                        messages,
                        overrideTemperature: 0.15f,
                        onEarlyEmotion: null,
                        onReplyProgress: (_, partialReply) =>
                        {
                            if (!ct.IsCancellationRequested)
                            {
                                OnTurnStreamProgress?.Invoke(partialReply, false);
                            }
                        },
                        onSpeechClause: null,
                        cancellationToken: ct);

                    ct.ThrowIfCancellationRequested();
                    decision = outputValidator != null
                        ? outputValidator.Validate(stimulus, rawPayload, out _)
                        : BuildFallbackDecision(rawPayload);
                }
                else if (decision == null)
                {
                    decision = BuildFallbackDecision(rawPayload);
                }

                if (string.IsNullOrWhiteSpace(decision.reply))
                {
                    if (!stimulus.isProactive)
                    {
                        llmClient.NotifyError("Anna chưa trả lời kịp, anh nhắn lại giúp em nhé.");
                    }
                    OnTurnCancelled?.Invoke();
                    return;
                }

                // 1. Record structured JSON history
                if (sessionStore != null)
                {
                    sessionStore.RecordExchange(
                        stimulus.text,
                        decision.emotion,
                        decision.reply,
                        decision.approvedActions,
                        stimulus.isProactive);
                }

                // 2. Finalize presentation, expression lease, and speech/gesture hooks
                if (expressionBridge != null)
                {
                    expressionBridge.FinalizeDialogueEmotion(decision.emotion, decision.reply.Length);
                }

                OnTurnCompleted?.Invoke(decision.reply, decision.emotion, stimulus.isProactive);
                llmClient.NotifyReplyCompleted(decision.reply, stimulus.isProactive);
                llmClient.NotifyEmotionCompleted(decision.emotion);

                for (int i = 0; i < _speechHooks.Length; i++)
                {
                    _speechHooks[i]?.OnSpeechTurnCompleted(turnId, decision.reply, decision.emotion);
                }

                bool hasActions = decision.approvedActions != null && decision.approvedActions.Length > 0;
                for (int i = 0; i < _gestureHooks.Length; i++)
                {
                    _gestureHooks[i]?.OnDialogueGestureSuggested(decision.emotion, hasActions);
                }

                // 3. Persist extracted long-term memory facts & playerName
                if (!stimulus.isProactive && memoryManager != null)
                {
                    if (!string.IsNullOrWhiteSpace(decision.playerName))
                    {
                        memoryManager.SetPlayerName(decision.playerName);
                    }

                    if (!string.IsNullOrWhiteSpace(decision.memoryNote))
                    {
                        memoryManager.AddFact(decision.memoryNote);
                    }
                }

                // 4. Dispatch validated physical actions
                if (hasActions && actionExecutor != null)
                {
                    if (!stimulus.isProactive)
                    {
                        actionExecutor.CancelAll();
                        _lastActionChainFromPlayer = true;
                        actionExecutor.EnqueueBatch(decision.approvedActions);
                    }
                    else if (!actionExecutor.IsBusy)
                    {
                        _lastActionChainFromPlayer = false;
                        actionExecutor.EnqueueBatch(decision.approvedActions);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                Debug.Log("[DialogueOrchestrator] Lượt hội thoại đã được cắt ngang bởi tương tác mới.");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DialogueOrchestrator] Lỗi thực thi lượt hội thoại: {ex.Message}");
                OnTurnCancelled?.Invoke();
                if (!stimulus.isProactive && llmClient != null)
                {
                    llmClient.NotifyError($"Lỗi kết nối Ollama: {ex.Message}");
                }
            }
            finally
            {
                if (expressionBridge != null)
                {
                    expressionBridge.SetThinkingState(false);
                }
                _isTurnActive = false;
            }
        }

        private void HandleDirectTouch(CharacterHitboxZone zone, PlayerInteractionEvent evt)
        {
            if (!enableTouchMicroBarks || _isTurnActive || zone == null)
            {
                return;
            }

            int affinity = memoryManager != null && memoryManager.Data != null ? memoryManager.Data.affinity : 20;
            bool isSwipe = evt.interactionType == "swipe";

            if (_barkBank.TryGetTouchBark(
                zone.Zone,
                isSwipe,
                affinity,
                touchBarkCooldownSeconds,
                out string barkText,
                out string emotion))
            {
                OnMicroBarkEmitted?.Invoke(barkText, emotion);
            }
        }

        private void HandleActionCompleted(ActionResult result)
        {
            if (result == null)
            {
                return;
            }

            bool ok = result.status == ActionStatus.Completed.ToString();
            for (int i = 0; i < _gestureHooks.Length; i++)
            {
                _gestureHooks[i]?.OnPhysicalActionOutcome(result.functionName, ok);
            }

            bool queueFinished = actionExecutor == null || (!actionExecutor.IsBusy && actionExecutor.QueuedCount == 0);

            if (!_isTurnActive &&
                _barkBank.TryGetActionOutcomeBark(result, _lastActionChainFromPlayer, out string bark, out string emotion))
            {
                if (attentionController != null && result.functionName == AiContractConstants.FnGiveToPlayer)
                {
                    attentionController.FocusOnPlayer(3.5f, turnBodySubtly: true);
                }

                OnMicroBarkEmitted?.Invoke(bark, emotion);
            }

            if (queueFinished)
            {
                _lastActionChainFromPlayer = false;
            }
        }

        private static ValidatedDialogueDecision BuildFallbackDecision(CausalLlmPayload raw)
        {
            if (raw == null)
            {
                return new ValidatedDialogueDecision();
            }

            return new ValidatedDialogueDecision
            {
                reply = raw.reply != null ? raw.reply.Trim() : string.Empty,
                emotion = AiContractConstants.NormalizeEmotion(raw.emotion),
                memoryNote = raw.GetEffectiveMemoryNote(),
                playerName = raw.GetEffectivePlayerName(),
                approvedActions = raw.GetEffectiveActions()
            };
        }

        private void ResolveDependencies()
        {
            if (llmClient == null) llmClient = GetComponent<LocalLlmClient>();
            if (promptBuilder == null) promptBuilder = GetComponent<PromptBuilder>();
            if (memoryManager == null) memoryManager = GetComponent<MemoryManager>();
            if (eventFeed == null) eventFeed = GetComponent<WorldEventFeed>();
            if (actionExecutor == null) actionExecutor = GetComponent<ActionExecutor>();
            if (expressionBridge == null) expressionBridge = GetComponent<AiExpressionBridge>();
            if (interactionDetector == null) interactionDetector = GetComponent<DirectInteractionDetector>();
            if (surfacePlaceController == null) surfacePlaceController = GetComponent<PlayerSurfacePlaceController>();
            if (healthChecker == null) healthChecker = GetComponent<OllamaHealthChecker>();

            if (sessionStore == null)
            {
                sessionStore = GetComponent<ConversationSessionStore>();
                if (sessionStore == null) sessionStore = gameObject.AddComponent<ConversationSessionStore>();
            }

            if (outputValidator == null)
            {
                outputValidator = GetComponent<DialogueOutputValidator>();
                if (outputValidator == null) outputValidator = gameObject.AddComponent<DialogueOutputValidator>();
            }

            if (attentionController == null)
            {
                attentionController = FindAnyObjectByType<CharacterAttentionController>();
            }

            if (_speechHooks == null || _speechHooks.Length == 0)
            {
                _speechHooks = FindSceneHooks<ISpeechSynthesisHook>();
            }

            if (_gestureHooks == null || _gestureHooks.Length == 0)
            {
                _gestureHooks = FindSceneHooks<ICharacterGestureHook>();
            }
        }

        private static T[] FindSceneHooks<T>() where T : class
        {
            MonoBehaviour[] allBehaviours = FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None);
            System.Collections.Generic.List<T> found = new System.Collections.Generic.List<T>(4);
            for (int i = 0; i < allBehaviours.Length; i++)
            {
                if (allBehaviours[i] is T hook)
                {
                    found.Add(hook);
                }
            }

            return found.ToArray();
        }
    }
}
