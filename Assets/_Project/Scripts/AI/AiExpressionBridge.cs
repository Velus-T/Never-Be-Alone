using UnityEngine;
using UniVRM10;
using NeverBeAlone.Character;
using NeverBeAlone.Memory;

namespace NeverBeAlone.AI
{
    /// <summary>
    /// Bridges dialogue lifecycle states (Thinking, Early Streaming Emotion, Final Speech Hold)
    /// and MemoryManager's persistent mood/affinity to CharacterExpressionController priority layers.
    /// Keeps AI orchestration decoupled from VRM expression blending.
    /// </summary>
    [DisallowMultipleComponent]
    public class AiExpressionBridge : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private LocalLlmClient llmClient;
        [SerializeField] private CharacterExpressionController expressionController;
        [SerializeField] private MemoryManager memoryManager;

        [Header("Settings")]
        [SerializeField, Range(0.2f, 1f)] private float expressionWeight = 0.85f;
        [SerializeField, Min(1f)] private float minHoldDurationSeconds = 3.6f;
        [SerializeField, Range(0f, 0.45f)] private float baseMoodMaxWeight = 0.24f;
        [SerializeField, Range(0.08f, 0.45f)] private float thinkingAttentionWeight = 0.22f;

        private void Awake()
        {
            if (llmClient == null) llmClient = GetComponent<LocalLlmClient>();
            if (memoryManager == null) memoryManager = GetComponent<MemoryManager>();
            if (expressionController == null) expressionController = FindAnyObjectByType<CharacterExpressionController>();
        }

        private void Start()
        {
            ApplyBaselineMoodFromMemory();
        }

        private void OnEnable()
        {
            if (llmClient != null)
            {
                llmClient.OnEmotionReceived += HandleEmotionReceived;
            }

            if (memoryManager != null)
            {
                memoryManager.OnMemoryChanged += HandleMemoryChanged;
            }
        }

        private void OnDisable()
        {
            if (llmClient != null)
            {
                llmClient.OnEmotionReceived -= HandleEmotionReceived;
            }

            if (memoryManager != null)
            {
                memoryManager.OnMemoryChanged -= HandleMemoryChanged;
            }
        }

        public void SetThinkingState(bool isThinking)
        {
            if (expressionController == null)
            {
                return;
            }

            if (isThinking)
            {
                expressionController.SetLayeredExpression(
                    ExpressionLayer.Thinking,
                    ExpressionPreset.relaxed,
                    thinkingAttentionWeight,
                    12f);
            }
            else
            {
                expressionController.ClearLayer(ExpressionLayer.Thinking);
            }
        }

        public void ApplyStreamingEmotion(string rawEmotion)
        {
            if (expressionController == null)
            {
                return;
            }

            expressionController.ClearLayer(ExpressionLayer.Thinking);
            if (!AiContractConstants.TryParseEmotionPreset(rawEmotion, out ExpressionPreset preset) ||
                preset == ExpressionPreset.neutral)
            {
                expressionController.ClearLayer(ExpressionLayer.Dialogue);
                return;
            }

            // Hold continuously while speech is streaming (extended lease refreshed on completion)
            expressionController.SetLayeredExpression(ExpressionLayer.Dialogue, preset, expressionWeight, 15f);
        }

        public void FinalizeDialogueEmotion(string rawEmotion, int spokenCharCount)
        {
            if (expressionController == null)
            {
                return;
            }

            expressionController.ClearLayer(ExpressionLayer.Thinking);
            if (!AiContractConstants.TryParseEmotionPreset(rawEmotion, out ExpressionPreset preset) ||
                preset == ExpressionPreset.neutral)
            {
                expressionController.ClearLayer(ExpressionLayer.Dialogue);
                return;
            }

            // Scale post-stream hold naturally with sentence length (~18 chars/sec reading pace, clamped 3.6s..7.5s)
            float naturalHold = Mathf.Clamp(minHoldDurationSeconds + spokenCharCount * 0.035f, minHoldDurationSeconds, 7.5f);
            expressionController.SetLayeredExpression(ExpressionLayer.Dialogue, preset, expressionWeight, naturalHold);
            Debug.Log($"[AiExpression] Biểu cảm hội thoại: {preset} ({expressionWeight:F2}, giữ {naturalHold:F1}s)");
        }

        private void HandleEmotionReceived(string rawEmotion)
        {
            FinalizeDialogueEmotion(rawEmotion, 40);
        }

        private void HandleMemoryChanged(MemoryData _)
        {
            ApplyBaselineMoodFromMemory();
        }

        private void ApplyBaselineMoodFromMemory()
        {
            if (expressionController == null || memoryManager == null || memoryManager.Data == null || baseMoodMaxWeight <= 0.01f)
            {
                return;
            }

            MemoryData data = memoryManager.Data;
            if (!AiContractConstants.TryParseEmotionPreset(data.currentMood, out ExpressionPreset moodPreset))
            {
                moodPreset = ExpressionPreset.neutral;
            }

            if (moodPreset == ExpressionPreset.neutral && data.affinity >= 60)
            {
                float warmWeight = Mathf.Lerp(0.10f, baseMoodMaxWeight, Mathf.InverseLerp(60f, 100f, data.affinity));
                expressionController.SetLayeredExpression(ExpressionLayer.BaseMood, ExpressionPreset.relaxed, warmWeight, 0f);
                return;
            }

            if (moodPreset == ExpressionPreset.happy || moodPreset == ExpressionPreset.relaxed)
            {
                float subtleWeight = Mathf.Lerp(0.12f, baseMoodMaxWeight, Mathf.InverseLerp(20f, 100f, data.affinity));
                expressionController.SetLayeredExpression(ExpressionLayer.BaseMood, moodPreset, subtleWeight, 0f);
            }
            else if (moodPreset == ExpressionPreset.sad)
            {
                expressionController.SetLayeredExpression(ExpressionLayer.BaseMood, ExpressionPreset.sad, 0.16f, 0f);
            }
            else
            {
                expressionController.ClearLayer(ExpressionLayer.BaseMood);
            }
        }
    }
}
