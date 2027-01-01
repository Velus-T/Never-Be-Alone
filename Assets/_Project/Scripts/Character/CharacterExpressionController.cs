using System.Collections.Generic;
using UnityEngine;
using UniVRM10;

namespace NeverBeAlone.Character
{
    /// <summary>
    /// Priority layers for facial expression arbitration so touch reactions, AI dialogue emotions,
    /// thinking attentiveness, autonomous micro-moods, and persistent relationship mood never clash.
    /// </summary>
    public enum ExpressionLayer
    {
        BaseMood = 0,
        IdleAutonomy = 1,
        Thinking = 2,
        Dialogue = 3,
        TouchReaction = 4
    }

    /// <summary>
    /// Manages VRM 1.0 facial expressions with 5-layer priority arbitration, smooth cross-fading,
    /// natural automatic blinking, AND an independent Mouth/Viseme channel ready for Phase 10 Lip-sync.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Vrm10Instance))]
    public class CharacterExpressionController : MonoBehaviour
    {
        [Header("Auto Blink")]
        [SerializeField] private bool enableAutoBlink = true;
        [SerializeField] private Vector2 blinkIntervalRange = new Vector2(2.4f, 5.4f);
        [SerializeField] private float blinkCloseDuration = 0.08f;
        [SerializeField] private float blinkOpenDuration = 0.12f;

        [Header("Expression Transition")]
        [SerializeField, Min(1f)] private float blendInSpeed = 8.5f;
        [SerializeField, Min(1f)] private float blendOutSpeed = 14f;

        private struct LayerRequest
        {
            public bool active;
            public ExpressionPreset preset;
            public float weight;
            public bool hasExpiry;
            public float expireTime;
        }

        private static readonly ExpressionPreset[] ManagedEmotionPresets =
        {
            ExpressionPreset.happy,
            ExpressionPreset.relaxed,
            ExpressionPreset.surprised,
            ExpressionPreset.sad,
            ExpressionPreset.angry
        };

        private static readonly ExpressionPreset[] ManagedMouthPresets =
        {
            ExpressionPreset.aa,
            ExpressionPreset.ih,
            ExpressionPreset.ou,
            ExpressionPreset.ee,
            ExpressionPreset.oh
        };

        private Vrm10Instance _vrmInstance;
        private readonly LayerRequest[] _layers = new LayerRequest[5];
        private readonly Dictionary<ExpressionPreset, ExpressionKey> _keyCache = new Dictionary<ExpressionPreset, ExpressionKey>();
        private readonly Dictionary<ExpressionPreset, float> _currentWeights = new Dictionary<ExpressionPreset, float>();
        private readonly Dictionary<ExpressionPreset, float> _mouthWeights = new Dictionary<ExpressionPreset, float>();

        private ExpressionPreset _resolvedPreset = ExpressionPreset.neutral;
        private float _resolvedTargetWeight;

        private float _blinkTimer;
        private float _blinkPhaseTimer;
        private BlinkState _blinkState = BlinkState.Open;

        public ExpressionPreset ActivePreset => _resolvedPreset;
        public float ActiveTargetWeight => _resolvedTargetWeight;

        private enum BlinkState
        {
            Open,
            Closing,
            Opening
        }

        private void Awake()
        {
            _vrmInstance = GetComponent<Vrm10Instance>();
            foreach (ExpressionPreset preset in ManagedEmotionPresets)
            {
                _keyCache[preset] = ExpressionKey.CreateFromPreset(preset);
                _currentWeights[preset] = 0f;
            }

            foreach (ExpressionPreset mouth in ManagedMouthPresets)
            {
                _keyCache[mouth] = ExpressionKey.CreateFromPreset(mouth);
                _mouthWeights[mouth] = 0f;
            }

            ScheduleNextBlink();
        }

        private void Update()
        {
            if (_vrmInstance == null || _vrmInstance.Runtime == null)
            {
                return;
            }

            ExpireTimedLayers(Time.time);
            ResolveHighestPriorityLayer();
            UpdateExpressionCrossFade(Time.deltaTime);
            UpdateAutoBlink(Time.deltaTime);
        }

        /// <summary>
        /// Sets an expression on a specific priority layer with an optional auto-expiry duration.
        /// Pass durationSeconds &lt;= 0 for a persistent layer until explicitly cleared or replaced.
        /// </summary>
        public void SetLayeredExpression(
            ExpressionLayer layer,
            ExpressionPreset preset,
            float weight = 1f,
            float durationSeconds = 0f)
        {
            int index = Mathf.Clamp((int)layer, 0, _layers.Length - 1);
            float clampedWeight = Mathf.Clamp01(weight);

            if (preset == ExpressionPreset.neutral || clampedWeight <= 0.001f)
            {
                _layers[index] = default;
                ResolveHighestPriorityLayer();
                return;
            }

            _layers[index] = new LayerRequest
            {
                active = true,
                preset = preset,
                weight = clampedWeight,
                hasExpiry = durationSeconds > 0f,
                expireTime = durationSeconds > 0f ? Time.time + durationSeconds : 0f
            };

            ResolveHighestPriorityLayer();
        }

        public void ClearLayer(ExpressionLayer layer)
        {
            int index = Mathf.Clamp((int)layer, 0, _layers.Length - 1);
            _layers[index] = default;
            ResolveHighestPriorityLayer();
        }

        /// <summary>
        /// Backward-compatible entry point (defaults to Dialogue priority layer).
        /// </summary>
        public void SetExpression(ExpressionPreset preset, float weight = 1f)
        {
            SetLayeredExpression(ExpressionLayer.Dialogue, preset, weight, 0f);
        }

        /// <summary>
        /// Independent Mouth/Viseme channel for Phase 10 VRM Lip-sync (does not disturb eye/brow emotion layers).
        /// </summary>
        public void SetMouthVisemeWeight(ExpressionPreset vowelPreset, float weight)
        {
            if (_vrmInstance == null || _vrmInstance.Runtime == null || !_mouthWeights.ContainsKey(vowelPreset))
            {
                return;
            }

            float clamped = Mathf.Clamp01(weight);
            _mouthWeights[vowelPreset] = clamped;
            _vrmInstance.Runtime.Expression.SetWeight(_keyCache[vowelPreset], clamped);
        }

        public void ClearMouthVisemes()
        {
            if (_vrmInstance == null || _vrmInstance.Runtime == null)
            {
                return;
            }

            foreach (ExpressionPreset mouth in ManagedMouthPresets)
            {
                _mouthWeights[mouth] = 0f;
                _vrmInstance.Runtime.Expression.SetWeight(_keyCache[mouth], 0f);
            }
        }

        public void ClearExpressions()
        {
            for (int i = 0; i < _layers.Length; i++)
            {
                _layers[i] = default;
            }

            _resolvedPreset = ExpressionPreset.neutral;
            _resolvedTargetWeight = 0f;

            if (_vrmInstance == null || _vrmInstance.Runtime == null)
            {
                return;
            }

            foreach (ExpressionPreset preset in ManagedEmotionPresets)
            {
                _currentWeights[preset] = 0f;
                _vrmInstance.Runtime.Expression.SetWeight(_keyCache[preset], 0f);
            }

            ClearMouthVisemes();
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

        private void ExpireTimedLayers(float now)
        {
            for (int i = 0; i < _layers.Length; i++)
            {
                if (_layers[i].active && _layers[i].hasExpiry && now >= _layers[i].expireTime)
                {
                    _layers[i] = default;
                }
            }
        }

        private void ResolveHighestPriorityLayer()
        {
            for (int i = _layers.Length - 1; i >= 0; i--)
            {
                if (_layers[i].active && _layers[i].preset != ExpressionPreset.neutral && _layers[i].weight > 0.001f)
                {
                    _resolvedPreset = _layers[i].preset;
                    _resolvedTargetWeight = _layers[i].weight;
                    return;
                }
            }

            _resolvedPreset = ExpressionPreset.neutral;
            _resolvedTargetWeight = 0f;
        }

        private void UpdateExpressionCrossFade(float deltaTime)
        {
            // Fade out non-target expressions first so two opposite VRM blendshapes never distort the face together.
            bool otherExpressionActive = false;
            foreach (ExpressionPreset preset in ManagedEmotionPresets)
            {
                if (preset == _resolvedPreset)
                {
                    continue;
                }

                float current = _currentWeights[preset];
                if (current > 0.001f)
                {
                    float next = Mathf.MoveTowards(current, 0f, blendOutSpeed * deltaTime);
                    _currentWeights[preset] = next;
                    _vrmInstance.Runtime.Expression.SetWeight(_keyCache[preset], next);
                    if (next > 0.12f)
                    {
                        otherExpressionActive = true;
                    }
                }
            }

            if (_resolvedPreset == ExpressionPreset.neutral || otherExpressionActive)
            {
                return;
            }

            float targetCurrent = _currentWeights[_resolvedPreset];
            if (!Mathf.Approximately(targetCurrent, _resolvedTargetWeight))
            {
                float speed = _resolvedTargetWeight > targetCurrent ? blendInSpeed : blendOutSpeed;
                float next = Mathf.MoveTowards(targetCurrent, _resolvedTargetWeight, speed * deltaTime);
                _currentWeights[_resolvedPreset] = next;
                _vrmInstance.Runtime.Expression.SetWeight(_keyCache[_resolvedPreset], next);
            }
        }

        private void UpdateAutoBlink(float deltaTime)
        {
            if (!enableAutoBlink)
            {
                return;
            }

            float eyeBlockingWeight =
                Mathf.Max(
                    _currentWeights[ExpressionPreset.happy],
                    Mathf.Max(_currentWeights[ExpressionPreset.relaxed], _currentWeights[ExpressionPreset.surprised]));

            if (eyeBlockingWeight > 0.48f)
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
