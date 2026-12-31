using UnityEngine;
using UniVRM10;

namespace NeverBeAlone.Character
{
    /// <summary>
    /// Manages VRM 1.0 facial expressions and natural automatic blinking.
    /// Keeps expression logic decoupled from AI and interaction modules.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Vrm10Instance))]
    public class CharacterExpressionController : MonoBehaviour
    {
        [Header("Auto Blink")]
        [SerializeField] private bool enableAutoBlink = true;
        [SerializeField] private Vector2 blinkIntervalRange = new Vector2(2.5f, 5.5f);
        [SerializeField] private float blinkCloseDuration = 0.08f;
        [SerializeField] private float blinkOpenDuration = 0.12f;

        [Header("Expression Transition")]
        [SerializeField] private float blendSpeed = 8f;

        private Vrm10Instance _vrmInstance;
        private ExpressionKey _currentExpressionKey = ExpressionKey.Neutral;
        private float _targetExpressionWeight;
        private float _currentExpressionWeight;

        private float _blinkTimer;
        private float _blinkPhaseTimer;
        private BlinkState _blinkState = BlinkState.Open;

        private enum BlinkState
        {
            Open,
            Closing,
            Opening
        }

        private void Awake()
        {
            _vrmInstance = GetComponent<Vrm10Instance>();
            ScheduleNextBlink();
        }

        private void Update()
        {
            if (_vrmInstance == null || _vrmInstance.Runtime == null)
            {
                return;
            }

            UpdateExpressionBlend(Time.deltaTime);
            UpdateAutoBlink(Time.deltaTime);
        }

        /// <summary>
        /// Sets a facial expression smoothly. Pass ExpressionPreset.neutral to return to default.
        /// </summary>
        public void SetExpression(ExpressionPreset preset, float weight = 1f)
        {
            if (_vrmInstance == null || _vrmInstance.Runtime == null)
            {
                return;
            }

            ExpressionKey newKey = ExpressionKey.CreateFromPreset(preset);
            if (!newKey.Equals(_currentExpressionKey))
            {
                _vrmInstance.Runtime.Expression.SetWeight(_currentExpressionKey, 0f);
                _currentExpressionKey = newKey;
                _currentExpressionWeight = 0f;
            }

            _targetExpressionWeight = Mathf.Clamp01(weight);
        }

        public void ClearExpressions()
        {
            if (_vrmInstance == null || _vrmInstance.Runtime == null)
            {
                return;
            }

            _vrmInstance.Runtime.Expression.SetWeight(_currentExpressionKey, 0f);
            _currentExpressionKey = ExpressionKey.Neutral;
            _currentExpressionWeight = 0f;
            _targetExpressionWeight = 0f;
        }

        public void SetAutoBlink(bool enabled)
        {
            enableAutoBlink = enabled;
            if (!enabled && _vrmInstance != null && _vrmInstance.Runtime != null)
            {
                _blinkState = BlinkState.Open;
                _vrmInstance.Runtime.Expression.SetWeight(ExpressionKey.Blink, 0f);
            }
        }

        private void UpdateExpressionBlend(float deltaTime)
        {
            if (Mathf.Approximately(_currentExpressionWeight, _targetExpressionWeight))
            {
                return;
            }

            _currentExpressionWeight = Mathf.MoveTowards(
                _currentExpressionWeight,
                _targetExpressionWeight,
                blendSpeed * deltaTime
            );

            _vrmInstance.Runtime.Expression.SetWeight(_currentExpressionKey, _currentExpressionWeight);
        }

        private void UpdateAutoBlink(float deltaTime)
        {
            if (!enableAutoBlink)
            {
                return;
            }

            // Pause auto-blink while a strong eye-affecting expression is active.
            if (_currentExpressionWeight > 0.5f &&
                (_currentExpressionKey.Preset == ExpressionPreset.happy ||
                 _currentExpressionKey.Preset == ExpressionPreset.relaxed ||
                 _currentExpressionKey.Preset == ExpressionPreset.surprised))
            {
                _vrmInstance.Runtime.Expression.SetWeight(ExpressionKey.Blink, 0f);
                _blinkState = BlinkState.Open;
                return;
            }

            float blinkWeight = 0f;

            switch (_blinkState)
            {
                case BlinkState.Open:
                    _blinkTimer -= deltaTime;
                    if (_blinkTimer <= 0f)
                    {
                        _blinkState = BlinkState.Closing;
                        _blinkPhaseTimer = 0f;
                    }
                    break;

                case BlinkState.Closing:
                    _blinkPhaseTimer += deltaTime;
                    blinkWeight = Mathf.Clamp01(_blinkPhaseTimer / Mathf.Max(0.01f, blinkCloseDuration));
                    if (_blinkPhaseTimer >= blinkCloseDuration)
                    {
                        _blinkState = BlinkState.Opening;
                        _blinkPhaseTimer = 0f;
                    }
                    break;

                case BlinkState.Opening:
                    _blinkPhaseTimer += deltaTime;
                    blinkWeight = 1f - Mathf.Clamp01(_blinkPhaseTimer / Mathf.Max(0.01f, blinkOpenDuration));
                    if (_blinkPhaseTimer >= blinkOpenDuration)
                    {
                        _blinkState = BlinkState.Open;
                        ScheduleNextBlink();
                    }
                    break;
            }

            _vrmInstance.Runtime.Expression.SetWeight(ExpressionKey.Blink, blinkWeight);
        }

        private void ScheduleNextBlink()
        {
            float min = Mathf.Max(0.5f, blinkIntervalRange.x);
            float max = Mathf.Max(min, blinkIntervalRange.y);
            _blinkTimer = Random.Range(min, max);
        }
    }
}
