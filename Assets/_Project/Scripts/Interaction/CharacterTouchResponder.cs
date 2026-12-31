using UnityEngine;
using UniVRM10;
using NeverBeAlone.Character;

namespace NeverBeAlone.Interaction
{
    /// <summary>
    /// Handles immediate visual feedback (BlendShape + LookAt) for direct player touch events
    /// without invoking the LLM on every tap or swipe.
    /// </summary>
    [DisallowMultipleComponent]
    public class CharacterTouchResponder : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private DirectInteractionDetector detector;
        [SerializeField] private CharacterExpressionController expressionController;
        [SerializeField] private CharacterLookAtController lookAtController;

        [Header("Reaction Durations (Seconds)")]
        [SerializeField, Min(0.2f)] private float defaultReactionDuration = 1.6f;
        [SerializeField, Min(0.2f)] private float headPatReactionDuration = 2.2f;

        private float _resetTimer;
        private bool _isReacting;

        private void Awake()
        {
            if (expressionController == null)
            {
                expressionController = GetComponent<CharacterExpressionController>();
            }

            if (lookAtController == null)
            {
                lookAtController = GetComponent<CharacterLookAtController>();
            }
        }

        private void OnEnable()
        {
            if (detector != null)
            {
                detector.OnInteractionDetected += HandleInteraction;
            }
        }

        private void OnDisable()
        {
            if (detector != null)
            {
                detector.OnInteractionDetected -= HandleInteraction;
            }
        }

        private void Update()
        {
            if (!_isReacting)
            {
                return;
            }

            _resetTimer -= Time.deltaTime;
            if (_resetTimer <= 0f)
            {
                _isReacting = false;
                if (expressionController != null)
                {
                    expressionController.SetExpression(ExpressionPreset.neutral, 0f);
                }
            }
        }

        public void HandleInteraction(CharacterHitboxZone zone, PlayerInteractionEvent evt)
        {
            if (zone == null || zone.CharacterRoot != transform)
            {
                return;
            }

            if (lookAtController != null)
            {
                lookAtController.ResetToDefaultTarget();
            }

            if (expressionController == null)
            {
                return;
            }

            bool isSwipe = evt.interactionType == "swipe";
            switch (zone.Zone)
            {
                case TouchZone.Head:
                    expressionController.SetExpression(isSwipe ? ExpressionPreset.relaxed : ExpressionPreset.happy, 0.9f);
                    StartResetTimer(isSwipe ? headPatReactionDuration : defaultReactionDuration);
                    break;

                case TouchZone.LeftShoulder:
                case TouchZone.RightShoulder:
                    expressionController.SetExpression(ExpressionPreset.surprised, 0.85f);
                    StartResetTimer(defaultReactionDuration);
                    break;

                case TouchZone.LeftHand:
                case TouchZone.RightHand:
                    expressionController.SetExpression(ExpressionPreset.happy, 0.75f);
                    StartResetTimer(defaultReactionDuration);
                    break;

                default:
                    expressionController.SetExpression(ExpressionPreset.surprised, 0.7f);
                    StartResetTimer(defaultReactionDuration);
                    break;
            }
        }

        private void StartResetTimer(float duration)
        {
            _resetTimer = duration;
            _isReacting = true;
        }
    }
}
