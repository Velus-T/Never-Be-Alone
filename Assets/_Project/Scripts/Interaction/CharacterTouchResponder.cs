using UnityEngine;
using UniVRM10;
using NeverBeAlone.Character;

namespace NeverBeAlone.Interaction
{
    /// <summary>
    /// Handles immediate visual feedback (TouchReaction expression layer + LookAt) for direct player touch events
    /// without invoking the LLM on every tap or swipe. Automatically yields back to underlying dialogue/base mood.
    /// </summary>
    [DisallowMultipleComponent]
    public class CharacterTouchResponder : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private DirectInteractionDetector detector;
        [SerializeField] private CharacterExpressionController expressionController;
        [SerializeField] private CharacterLookAtController lookAtController;

        [Header("Reaction Durations (Seconds)")]
        [SerializeField, Min(0.2f)] private float defaultReactionDuration = 1.8f;
        [SerializeField, Min(0.2f)] private float headPatReactionDuration = 2.5f;

        private CharacterAttentionController _attentionController;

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

            _attentionController = GetComponent<CharacterAttentionController>();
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

        public void HandleInteraction(CharacterHitboxZone zone, PlayerInteractionEvent evt)
        {
            if (zone == null || zone.CharacterRoot != transform)
            {
                return;
            }

            if (_attentionController == null)
            {
                _attentionController = GetComponent<CharacterAttentionController>();
            }

            if (_attentionController != null)
            {
                _attentionController.FocusOnPlayer(3.5f, turnBodySubtly: true);
            }
            else if (lookAtController != null)
            {
                lookAtController.ResetToDefaultTarget();
            }

            if (expressionController == null)
            {
                return;
            }

            bool isSwipe = evt.interactionType == "swipe";
            float weightBoost = Mathf.Lerp(0.8f, 0.96f, evt.intensity);

            switch (zone.Zone)
            {
                case TouchZone.Head:
                    expressionController.SetLayeredExpression(
                        ExpressionLayer.TouchReaction,
                        isSwipe ? ExpressionPreset.relaxed : ExpressionPreset.happy,
                        weightBoost,
                        isSwipe ? headPatReactionDuration : defaultReactionDuration);
                    break;

                case TouchZone.LeftShoulder:
                case TouchZone.RightShoulder:
                    expressionController.SetLayeredExpression(
                        ExpressionLayer.TouchReaction,
                        ExpressionPreset.surprised,
                        0.85f,
                        defaultReactionDuration);
                    break;

                case TouchZone.LeftHand:
                case TouchZone.RightHand:
                    expressionController.SetLayeredExpression(
                        ExpressionLayer.TouchReaction,
                        isSwipe ? ExpressionPreset.relaxed : ExpressionPreset.happy,
                        0.82f,
                        defaultReactionDuration);
                    break;

                default:
                    expressionController.SetLayeredExpression(
                        ExpressionLayer.TouchReaction,
                        ExpressionPreset.surprised,
                        0.72f,
                        defaultReactionDuration);
                    break;
            }
        }
    }
}
