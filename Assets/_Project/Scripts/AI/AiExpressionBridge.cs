using UnityEngine;
using UniVRM10;
using NeverBeAlone.Character;

namespace NeverBeAlone.AI
{
    /// <summary>
    /// Bridges LocalLlmClient's emotion tags (neutral/happy/relaxed/surprised/sad/angry)
    /// to CharacterExpressionController and relaxes back to neutral automatically.
    /// Keeps AI networking decoupled from VRM expression blending.
    /// </summary>
    [DisallowMultipleComponent]
    public class AiExpressionBridge : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private LocalLlmClient llmClient;
        [SerializeField] private CharacterExpressionController expressionController;

        [Header("Settings")]
        [SerializeField, Range(0.2f, 1f)] private float expressionWeight = 0.85f;
        [SerializeField, Min(1f)] private float holdDurationSeconds = 4.5f;

        private float _resetTimer;
        private bool _hasActiveEmotion;

        private void Awake()
        {
            if (llmClient == null)
            {
                llmClient = GetComponent<LocalLlmClient>();
            }

            if (expressionController == null)
            {
                expressionController = FindFirstObjectByType<CharacterExpressionController>();
            }
        }

        private void OnEnable()
        {
            if (llmClient != null)
            {
                llmClient.OnEmotionReceived += HandleEmotionReceived;
            }
        }

        private void OnDisable()
        {
            if (llmClient != null)
            {
                llmClient.OnEmotionReceived -= HandleEmotionReceived;
            }
        }

        private void Update()
        {
            if (!_hasActiveEmotion || expressionController == null)
            {
                return;
            }

            _resetTimer -= Time.deltaTime;
            if (_resetTimer <= 0f)
            {
                _hasActiveEmotion = false;
                expressionController.SetExpression(ExpressionPreset.neutral, 0f);
            }
        }

        private void HandleEmotionReceived(string rawEmotion)
        {
            if (expressionController == null || string.IsNullOrWhiteSpace(rawEmotion))
            {
                return;
            }

            string key = rawEmotion.Trim().ToLowerInvariant();
            if (!TryMapEmotion(key, out ExpressionPreset preset))
            {
                return;
            }

            if (preset == ExpressionPreset.neutral)
            {
                _hasActiveEmotion = false;
                expressionController.SetExpression(ExpressionPreset.neutral, 0f);
                return;
            }

            expressionController.SetExpression(preset, expressionWeight);
            _resetTimer = holdDurationSeconds;
            _hasActiveEmotion = true;
            Debug.Log($"[AiExpression] Biểu cảm: {preset} ({expressionWeight:F2})");
        }

        private static bool TryMapEmotion(string emotion, out ExpressionPreset preset)
        {
            switch (emotion)
            {
                case "neutral":
                case "normal":
                    preset = ExpressionPreset.neutral;
                    return true;
                case "happy":
                case "joy":
                case "smile":
                    preset = ExpressionPreset.happy;
                    return true;
                case "relaxed":
                case "calm":
                    preset = ExpressionPreset.relaxed;
                    return true;
                case "surprised":
                case "surprise":
                    preset = ExpressionPreset.surprised;
                    return true;
                case "sad":
                case "sorrow":
                    preset = ExpressionPreset.sad;
                    return true;
                case "angry":
                case "mad":
                    preset = ExpressionPreset.angry;
                    return true;
                default:
                    preset = ExpressionPreset.neutral;
                    return false;
            }
        }
    }
}
