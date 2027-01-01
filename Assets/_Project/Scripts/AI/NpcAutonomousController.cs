using System.Collections.Generic;
using UnityEngine;
using UniVRM10;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.Character;
using NeverBeAlone.Environment;
using NeverBeAlone.Items;
using NeverBeAlone.NPC;

namespace NeverBeAlone.AI
{
    /// <summary>
    /// Gives Anna lightweight, believable autonomous life while idle (zero GPU/LLM spam).
    /// Always routes physical actions through ActionExecutor's whitelist and immediately
    /// yields whenever the player sends a message or command.
    /// </summary>
    [DisallowMultipleComponent]
    public class NpcAutonomousController : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private LocalLlmClient llmClient;
        [SerializeField] private ActionExecutor actionExecutor;
        [SerializeField] private TargetRegistry targetRegistry;
        [SerializeField] private ItemRegistry itemRegistry;
        [SerializeField] private NpcHandController handController;
        [SerializeField] private CharacterExpressionController expressionController;

        [Header("Autonomy Settings")]
        [SerializeField] private bool enableAutonomy = true;
        [SerializeField] private Vector2 idleIntervalRange = new Vector2(8f, 15f);
        [SerializeField] private bool allowAutonomousMovement = true;
        [SerializeField] private bool allowAutonomousExpressions = true;
        [SerializeField] private bool allowAutonomousHatToggle = true;

        private float _nextDecisionTime;
        private string _lastTargetId = string.Empty;

        private void Awake()
        {
            ResolveDependencies();
            ScheduleNextDecision(6f);
        }

        private void OnEnable()
        {
            if (llmClient != null)
            {
                llmClient.OnReplyReceived += HandlePlayerActivity;
            }
        }

        private void OnDisable()
        {
            if (llmClient != null)
            {
                llmClient.OnReplyReceived -= HandlePlayerActivity;
            }
        }

        private void Update()
        {
            if (!enableAutonomy)
            {
                return;
            }

            // Always yield immediately while the player is chatting or an action sequence is running.
            if ((llmClient != null && llmClient.IsRequestInFlight) ||
                (actionExecutor != null && (actionExecutor.IsBusy || actionExecutor.QueuedCount > 0)))
            {
                ScheduleNextDecision();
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

        private void HandlePlayerActivity(string _)
        {
            // Give the player priority window after each reply before Anna wanders again.
            ScheduleNextDecision(idleIntervalRange.y);
        }

        private void PerformIdleBehavior()
        {
            float roll = Random.value;

            if (allowAutonomousHatToggle && roll < 0.25f && TryQueueAutonomousHatBehavior())
            {
                return;
            }

            if (allowAutonomousMovement && roll < 0.72f && TryQueueAutonomousWalk())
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

            // Prefer switching to a different spot so Anna doesn't pick the exact same spot twice.
            if (targets.Count > 1 && !string.IsNullOrEmpty(_lastTargetId))
            {
                targets.Remove(_lastTargetId);
            }

            string chosen = targets[Random.Range(0, targets.Count)];
            _lastTargetId = chosen;

            actionExecutor.EnqueueBatch(new[]
            {
                new ActionCommand { functionName = "move_to", targetId = chosen }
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

            // Never touch an item the player is currently holding.
            if (hat.State == ItemState.HeldByPlayer)
            {
                return false;
            }

            if (hat.State == ItemState.InWorld)
            {
                actionExecutor.EnqueueBatch(new[]
                {
                    new ActionCommand { functionName = "move_to", targetId = "table_main" },
                    new ActionCommand { functionName = "equip_item", itemId = "hat_01" }
                });
                _lastTargetId = "table_main";
                Debug.Log("[NpcAutonomy] Tự đi ra bàn đội mũ 'hat_01'.");
                return true;
            }

            if (hat.State == ItemState.Equipped)
            {
                actionExecutor.EnqueueBatch(new[]
                {
                    new ActionCommand { functionName = "unequip_item", slotOrItemId = "hat_01" },
                    new ActionCommand { functionName = "move_to", targetId = "table_main" },
                    new ActionCommand { functionName = "put_down", surfaceId = "table_main" }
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
                expressionController.SetExpression(ExpressionPreset.relaxed, 0.5f);
            }
            else if (moodRoll < 0.75f)
            {
                expressionController.SetExpression(ExpressionPreset.happy, 0.45f);
            }
            else
            {
                expressionController.SetExpression(ExpressionPreset.neutral, 0f);
            }
        }

        private void ScheduleNextDecision(float explicitDelay = -1f)
        {
            float delay = explicitDelay > 0f
                ? explicitDelay
                : Random.Range(Mathf.Max(3f, idleIntervalRange.x), Mathf.Max(idleIntervalRange.x + 1f, idleIntervalRange.y));
            _nextDecisionTime = Time.time + delay;
        }

        private void ResolveDependencies()
        {
            if (llmClient == null) llmClient = GetComponent<LocalLlmClient>();
            if (actionExecutor == null) actionExecutor = GetComponent<ActionExecutor>();
            if (targetRegistry == null) targetRegistry = GetComponent<TargetRegistry>();
            if (itemRegistry == null) itemRegistry = GetComponent<ItemRegistry>();
            if (handController == null) handController = FindFirstObjectByType<NpcHandController>();
            if (expressionController == null) expressionController = FindFirstObjectByType<CharacterExpressionController>();
        }
    }
}
