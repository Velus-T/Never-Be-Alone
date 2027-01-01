using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UniVRM10;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.AI.Contracts;
using NeverBeAlone.AI.Dialogue;
using NeverBeAlone.Character;
using NeverBeAlone.Environment;
using NeverBeAlone.Items;
using NeverBeAlone.Memory;
using NeverBeAlone.NPC;

namespace NeverBeAlone.AI
{
    /// <summary>
    /// Gives Anna lightweight, believable autonomous life while idle (physical micro-routines)
    /// plus optional MiSide-style proactive remarks routed cleanly through DialogueOrchestrator.
    /// Always routes physical actions through ActionExecutor's whitelist and immediately yields to player input.
    /// </summary>
    [DisallowMultipleComponent]
    public class NpcAutonomousController : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private LocalLlmClient llmClient;
        [SerializeField] private DialogueOrchestrator orchestrator;
        [SerializeField] private ActionExecutor actionExecutor;
        [SerializeField] private TargetRegistry targetRegistry;
        [SerializeField] private ItemRegistry itemRegistry;
        [SerializeField] private NpcHandController handController;
        [SerializeField] private CharacterExpressionController expressionController;
        [SerializeField] private WorldEventFeed eventFeed;
        [SerializeField] private MemoryManager memoryManager;

        [Header("Physical Autonomy Settings")]
        [SerializeField] private bool enableAutonomy = true;
        [SerializeField] private Vector2 idleIntervalRange = new Vector2(9f, 16f);
        [SerializeField] private bool allowAutonomousMovement = true;
        [SerializeField] private bool allowAutonomousExpressions = true;
        [SerializeField] private bool allowAutonomousHatToggle = true;

        [Header("Proactive Companion Speech (MiSide-style)")]
        [SerializeField] private bool enableProactiveSpeech = true;
        [SerializeField, Min(25f)] private float reactiveSpeechCooldownSeconds = 55f;
        [SerializeField, Min(60f)] private float idleCheckInIntervalSeconds = 135f;

        private float _nextDecisionTime;
        private float _lastProactiveSpeechTime = -999f;
        private float _nextIdleCheckInTime;
        private string _lastTargetId = string.Empty;

        public bool IsAutonomyEnabled => enableAutonomy;
        public bool IsProactiveSpeechEnabled => enableProactiveSpeech;

        private void Awake()
        {
            ResolveDependencies();
            EnsureCharacterAttentionAttached();
            ScheduleNextDecision(6f);
            _nextIdleCheckInTime = Time.unscaledTime + idleCheckInIntervalSeconds;
        }

        private void OnEnable()
        {
            ResolveDependencies();

            if (llmClient != null)
            {
                llmClient.OnReplyReceived += HandleDialogueCompleted;
            }

            if (eventFeed != null)
            {
                eventFeed.OnProactiveCueSuggested += HandleReactiveCue;
            }
        }

        private void OnDisable()
        {
            if (llmClient != null)
            {
                llmClient.OnReplyReceived -= HandleDialogueCompleted;
            }

            if (eventFeed != null)
            {
                eventFeed.OnProactiveCueSuggested -= HandleReactiveCue;
            }
        }

        private void Update()
        {
            bool busyWithDialogueOrActions =
                (orchestrator != null && orchestrator.IsTurnActive) ||
                (llmClient != null && llmClient.IsRequestInFlight) ||
                (actionExecutor != null && (actionExecutor.IsBusy || actionExecutor.QueuedCount > 0));

            if (busyWithDialogueOrActions)
            {
                ScheduleNextDecision();
                return;
            }

            if (enableProactiveSpeech && Time.unscaledTime >= _nextIdleCheckInTime)
            {
                TryTriggerIdleCheckIn();
            }

            if (!enableAutonomy)
            {
                return;
            }

            if (Time.time >= _nextDecisionTime)
            {
                PerformIdleBehavior();
                ScheduleNextDecision();
            }
        }

        public void SetAutonomyEnabled(bool enabled)
        {
            enableAutonomy = enabled;
            if (enabled)
            {
                ScheduleNextDecision();
            }
        }

        public void SetProactiveSpeechEnabled(bool enabled)
        {
            enableProactiveSpeech = enabled;
            if (enabled)
            {
                _nextIdleCheckInTime = Time.unscaledTime + idleCheckInIntervalSeconds;
            }
        }

        private void HandleDialogueCompleted(string _)
        {
            ScheduleNextDecision(idleIntervalRange.y);
            _nextIdleCheckInTime = Time.unscaledTime + idleCheckInIntervalSeconds;
        }

        private void HandleReactiveCue(string cueDescription)
        {
            if (!enableProactiveSpeech || IsBusyOrTyping())
            {
                return;
            }

            if (Time.unscaledTime - _lastProactiveSpeechTime < reactiveSpeechCooldownSeconds)
            {
                return;
            }

            _lastProactiveSpeechTime = Time.unscaledTime;
            _nextIdleCheckInTime = Time.unscaledTime + idleCheckInIntervalSeconds;
            Debug.Log($"[NpcAutonomy] Chủ động phản hồi sự kiện: {cueDescription}");

            DialogueStimulusKind kind = cueDescription.Contains("đặt")
                ? DialogueStimulusKind.ItemReturned
                : DialogueStimulusKind.TouchStreak;

            if (orchestrator != null)
            {
                orchestrator.RequestProactiveTurn(kind, cueDescription);
            }
            else if (llmClient != null)
            {
                llmClient.SendProactiveCue(cueDescription);
            }
        }

        private void TryTriggerIdleCheckIn()
        {
            _nextIdleCheckInTime = Time.unscaledTime + idleCheckInIntervalSeconds;

            if (IsBusyOrTyping())
            {
                return;
            }

            if (Time.unscaledTime - _lastProactiveSpeechTime < reactiveSpeechCooldownSeconds)
            {
                return;
            }

            if (eventFeed != null && eventFeed.SecondsSinceLastActivity < idleCheckInIntervalSeconds * 0.75f)
            {
                return;
            }

            _lastProactiveSpeechTime = Time.unscaledTime;
            string timeLabel = PromptBuilder.GetCurrentTimeOfDayDescription();
            string tier = memoryManager != null ? memoryManager.GetAffinityTierLabel() : "thân thiện";
            string cue = $"Anh đã im lặng một lúc lâu vào {timeLabel} (mức quan hệ: {tier}). Em muốn nhẹ nhàng bắt chuyện hoặc hỏi thăm anh.";

            Debug.Log("[NpcAutonomy] Chủ động bắt chuyện khi im lặng lâu.");
            if (orchestrator != null)
            {
                orchestrator.RequestProactiveTurn(DialogueStimulusKind.IdleCheckIn, cue);
            }
            else if (llmClient != null)
            {
                llmClient.SendProactiveCue(cue);
            }
        }

        private bool IsBusyOrTyping()
        {
            if (orchestrator != null && orchestrator.IsTurnActive)
            {
                return true;
            }

            if (llmClient != null && llmClient.IsRequestInFlight)
            {
                return true;
            }

            return IsPlayerTyping();
        }

        private static bool IsPlayerTyping()
        {
            if (GUIUtility.keyboardControl != 0)
            {
                return true;
            }

            if (EventSystem.current == null || EventSystem.current.currentSelectedGameObject == null)
            {
                return false;
            }

            InputField activeInput = EventSystem.current.currentSelectedGameObject.GetComponent<InputField>();
            return activeInput != null && activeInput.isFocused;
        }

        private void PerformIdleBehavior()
        {
            float roll = Random.value;

            if (allowAutonomousHatToggle && roll < 0.22f && TryQueueAutonomousHatBehavior())
            {
                return;
            }

            if (allowAutonomousMovement && roll < 0.68f && TryQueueAutonomousWalk())
            {
                return;
            }

            if (allowAutonomousExpressions && expressionController != null)
            {
                TriggerSubtleMood();
            }
        }

        private bool TryQueueAutonomousWalk()
        {
            if (actionExecutor == null || targetRegistry == null)
            {
                return false;
            }

            List<string> targets = new List<string>(targetRegistry.GetAllTargetIds());
            if (targets.Count == 0)
            {
                return false;
            }

            if (targets.Count > 1 && !string.IsNullOrEmpty(_lastTargetId))
            {
                targets.Remove(_lastTargetId);
            }

            string chosen = targets[Random.Range(0, targets.Count)];
            _lastTargetId = chosen;

            actionExecutor.EnqueueBatch(new[]
            {
                new ActionCommand { functionName = AiContractConstants.FnMoveTo, targetId = chosen }
            });

            Debug.Log($"[NpcAutonomy] Tự đi dạo tới '{chosen}'.");
            return true;
        }

        private bool TryQueueAutonomousHatBehavior()
        {
            if (actionExecutor == null || itemRegistry == null || handController == null)
            {
                return false;
            }

            if (handController.IsHoldingItem)
            {
                return false;
            }

            if (!itemRegistry.TryGetItem("hat_01", out WorldItem hat))
            {
                return false;
            }

            if (hat.State == ItemState.HeldByPlayer)
            {
                return false;
            }

            if (hat.State == ItemState.InWorld)
            {
                actionExecutor.EnqueueBatch(new[]
                {
                    new ActionCommand { functionName = AiContractConstants.FnMoveTo, targetId = "table_main" },
                    new ActionCommand { functionName = AiContractConstants.FnEquipItem, itemId = "hat_01" }
                });
                _lastTargetId = "table_main";
                Debug.Log("[NpcAutonomy] Tự đi ra bàn đội mũ 'hat_01'.");
                return true;
            }

            if (hat.State == ItemState.Equipped)
            {
                actionExecutor.EnqueueBatch(new[]
                {
                    new ActionCommand { functionName = AiContractConstants.FnUnequipItem, slotOrItemId = "hat_01" },
                    new ActionCommand { functionName = AiContractConstants.FnMoveTo, targetId = "table_main" },
                    new ActionCommand { functionName = AiContractConstants.FnPutDown, surfaceId = "table_main" }
                });
                _lastTargetId = "table_main";
                Debug.Log("[NpcAutonomy] Tự tháo mũ 'hat_01' đặt lại bàn.");
                return true;
            }

            return false;
        }

        private void TriggerSubtleMood()
        {
            float moodRoll = Random.value;
            if (moodRoll < 0.45f)
            {
                expressionController.SetLayeredExpression(ExpressionLayer.IdleAutonomy, ExpressionPreset.relaxed, 0.48f, 4.2f);
            }
            else if (moodRoll < 0.80f)
            {
                expressionController.SetLayeredExpression(ExpressionLayer.IdleAutonomy, ExpressionPreset.happy, 0.42f, 4.0f);
            }
            else
            {
                expressionController.ClearLayer(ExpressionLayer.IdleAutonomy);
            }
        }

        private void ScheduleNextDecision(float explicitDelay = -1f)
        {
            float delay = explicitDelay > 0f
                ? explicitDelay
                : Random.Range(Mathf.Max(3f, idleIntervalRange.x), Mathf.Max(idleIntervalRange.x + 1f, idleIntervalRange.y));
            _nextDecisionTime = Time.time + delay;
        }

        private void EnsureCharacterAttentionAttached()
        {
            if (expressionController == null)
            {
                return;
            }

            if (expressionController.GetComponent<CharacterAttentionController>() == null)
            {
                expressionController.gameObject.AddComponent<CharacterAttentionController>();
            }
        }

        private void ResolveDependencies()
        {
            if (llmClient == null) llmClient = GetComponent<LocalLlmClient>();
            if (orchestrator == null) orchestrator = GetComponent<DialogueOrchestrator>();
            if (actionExecutor == null) actionExecutor = GetComponent<ActionExecutor>();
            if (targetRegistry == null) targetRegistry = GetComponent<TargetRegistry>();
            if (itemRegistry == null) itemRegistry = GetComponent<ItemRegistry>();
            if (memoryManager == null) memoryManager = GetComponent<MemoryManager>();
            if (eventFeed == null)
            {
                eventFeed = GetComponent<WorldEventFeed>();
                if (eventFeed == null && llmClient != null)
                {
                    eventFeed = llmClient.EventFeed;
                }
            }
            if (handController == null) handController = FindAnyObjectByType<NpcHandController>();
            if (expressionController == null) expressionController = FindAnyObjectByType<CharacterExpressionController>();
        }
    }
}
