using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.AI;
using NeverBeAlone.AI.Contracts;
using NeverBeAlone.AI.Dialogue;
using NeverBeAlone.Interaction;
using NeverBeAlone.NPC;

namespace NeverBeAlone.Character
{
    /// <summary>
    /// Modular Humanoid Animator driver for Anna (Single Responsibility: translates movement,
    /// predictive arrival deceleration, hand-hold state, touch reactions, and AI dialogue hooks
    /// into smooth Animator parameters while preventing gesture-vs-walk transition snaps).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public class CharacterAnimationDriver : MonoBehaviour, ICharacterGestureHook
    {
        public const string ParamSpeed = "Speed";
        public const string ParamWalkSpeedMultiplier = "WalkSpeedMultiplier";
        public const string ParamIsSitting = "IsSitting";
        public const string ParamIsHoldingItem = "IsHoldingItem";
        public const string ParamUseAltIdle = "UseAltIdle";
        public const string ParamTrigShy = "TrigShy";
        public const string ParamTrigBow = "TrigBow";
        public const string ParamTrigWave = "TrigWave";
        public const string ParamTrigHappy = "TrigHappy";
        public const string ParamTrigTalk = "TrigTalk";
        public const string HoldLayerName = "RightArmHold";

        private static readonly int HashSpeed = Animator.StringToHash(ParamSpeed);
        private static readonly int HashWalkSpeedMultiplier = Animator.StringToHash(ParamWalkSpeedMultiplier);
        private static readonly int HashIsSitting = Animator.StringToHash(ParamIsSitting);
        private static readonly int HashIsHoldingItem = Animator.StringToHash(ParamIsHoldingItem);
        private static readonly int HashUseAltIdle = Animator.StringToHash(ParamUseAltIdle);
        private static readonly int HashTrigShy = Animator.StringToHash(ParamTrigShy);
        private static readonly int HashTrigBow = Animator.StringToHash(ParamTrigBow);
        private static readonly int HashTrigWave = Animator.StringToHash(ParamTrigWave);
        private static readonly int HashTrigHappy = Animator.StringToHash(ParamTrigHappy);
        private static readonly int HashTrigTalk = Animator.StringToHash(ParamTrigTalk);

        private static readonly int[] AllGestureTriggerHashes =
        {
            HashTrigShy,
            HashTrigBow,
            HashTrigWave,
            HashTrigHappy,
            HashTrigTalk
        };

        [Header("Dependencies (Auto-resolved if empty)")]
        [SerializeField] private NavMeshAgent navAgent;
        [SerializeField] private NpcMovementController movementController;
        [SerializeField] private NpcHandController handController;
        [SerializeField] private DirectInteractionDetector interactionDetector;
        [SerializeField] private DialogueOrchestrator dialogueOrchestrator;
        [SerializeField] private ActionExecutor actionExecutor;

        [Header("Locomotion & NavAgent Smoothing")]
        [SerializeField] private bool enforceSmoothAgentTuning = true;
        [SerializeField, Min(0.2f)] private float walkReferenceSpeed = 1.20f;
        [SerializeField, Min(0.5f)] private float smoothAgentAcceleration = 3.2f;
        [SerializeField, Min(60f)] private float smoothAgentAngularSpeed = 210f;
        [SerializeField, Range(0.05f, 0.5f)] private float accelDampTime = 0.14f;
        [SerializeField, Range(0.05f, 0.6f)] private float decelDampTime = 0.18f;
        [SerializeField, Range(0.15f, 0.8f)] private float predictiveBrakingDistance = 0.42f;
        [SerializeField, Min(1f)] private float holdLayerBlendSpeed = 5f;

        [Header("Idle Pose Variation")]
        [SerializeField] private bool enableAltIdleVariation = true;
        [SerializeField] private Vector2 defaultIdleHoldRange = new Vector2(14f, 22f);
        [SerializeField] private Vector2 altIdleHoldRange = new Vector2(6f, 11f);

        [Header("Gesture & Greeting")]
        [SerializeField, Min(0.5f)] private float gestureCooldownSeconds = 3.2f;
        [SerializeField] private bool playWelcomeBowOnStart = true;
        [SerializeField, Min(0.1f)] private float welcomeBowDelaySeconds = 0.7f;

        private static readonly string[] GreetingPhrases =
        {
            "chào anh",
            "chào buổi",
            "mừng anh",
            "rất vui được gặp",
            "tạm biệt",
            "chúc anh ngủ ngon",
            "ngủ ngon nhé"
        };

        private Animator _animator;
        private readonly HashSet<int> _availableParamHashes = new HashSet<int>();
        private int _holdLayerIndex = -1;
        private float _currentHoldWeight;
        private float _smoothedSpeed;
        private float _speedVelocity;
        private float _smoothedWalkMult = 1f;
        private float _walkMultVelocity;
        private float _lastGestureTime = -999f;
        private float _lastMoveEndTime = -999f;
        private bool _wasMovingLastFrame;
        private bool _isSitting;
        private bool _useAltIdle;
        private float _idleSwitchTimer = 16f;
        private RuntimeAnimatorController _cachedController;

        public bool IsSitting => _isSitting;
        public bool HasValidController => _animator != null && _animator.runtimeAnimatorController != null;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            if (_animator != null)
            {
                _animator.applyRootMotion = false;
                _animator.stabilizeFeet = true;
            }

            ResolveDependencies();
            ApplySmoothNavAgentSettingsIfEnabled();
            CacheAnimatorSchema();
        }

        private void Start()
        {
            if (playWelcomeBowOnStart && HasValidController)
            {
                Invoke(nameof(TriggerWelcomeBowIfIdle), welcomeBowDelaySeconds);
            }
        }

        private void OnEnable()
        {
            ResolveDependencies();
            if (interactionDetector != null)
            {
                interactionDetector.OnInteractionDetected += HandlePlayerTouch;
            }

            if (dialogueOrchestrator != null)
            {
                dialogueOrchestrator.OnTurnCompleted += HandleDialogueTurnCompleted;
            }
        }

        private void OnDisable()
        {
            CancelInvoke(nameof(TriggerWelcomeBowIfIdle));

            if (interactionDetector != null)
            {
                interactionDetector.OnInteractionDetected -= HandlePlayerTouch;
            }

            if (dialogueOrchestrator != null)
            {
                dialogueOrchestrator.OnTurnCompleted -= HandleDialogueTurnCompleted;
            }
        }

        private void Update()
        {
            if (_animator == null)
            {
                return;
            }

            if (_animator.runtimeAnimatorController != _cachedController)
            {
                CacheAnimatorSchema();
            }

            if (_cachedController == null)
            {
                return;
            }

            bool movingNow = IsNavigatingOrMoving();
            if (movingNow && !_wasMovingLastFrame)
            {
                // Clear any pending one-shot triggers the instant locomotion begins so transitions never clash.
                ResetAllGestureTriggers();
                SetAltIdle(false);
            }
            else if (!movingNow && _wasMovingLastFrame)
            {
                _lastMoveEndTime = Time.time;
                ScheduleNextIdleSwitch(useAlt: false);
            }
            _wasMovingLastFrame = movingNow;

            UpdateLocomotionParameter(Time.deltaTime);
            UpdateIdlePoseVariation(Time.deltaTime, movingNow);
            UpdateHoldingLayer(Time.deltaTime);
        }

        public void SetSitting(bool sitting)
        {
            _isSitting = sitting;
            if (sitting)
            {
                ResetAllGestureTriggers();
                SetAltIdle(false);
            }

            if (HasParameter(HashIsSitting))
            {
                _animator.SetBool(HashIsSitting, _isSitting);
            }
        }

        private void UpdateIdlePoseVariation(float deltaTime, bool movingNow)
        {
            if (!enableAltIdleVariation || !HasParameter(HashUseAltIdle) || _isSitting || movingNow)
            {
                return;
            }

            _idleSwitchTimer -= deltaTime;
            if (_idleSwitchTimer <= 0f)
            {
                SetAltIdle(!_useAltIdle);
                ScheduleNextIdleSwitch(_useAltIdle);
            }
        }

        private void SetAltIdle(bool useAlt)
        {
            if (_useAltIdle == useAlt)
            {
                return;
            }

            _useAltIdle = useAlt;
            if (HasParameter(HashUseAltIdle))
            {
                _animator.SetBool(HashUseAltIdle, _useAltIdle);
            }
        }

        private void ScheduleNextIdleSwitch(bool useAlt)
        {
            Vector2 range = useAlt ? altIdleHoldRange : defaultIdleHoldRange;
            float min = Mathf.Max(2f, range.x);
            float max = Mathf.Max(min, range.y);
            _idleSwitchTimer = Random.Range(min, max);
        }

        public void PlayGreetingBow()
        {
            TryFireGestureTrigger(HashTrigBow, fallbackHash: HashTrigWave);
        }

        public void PlayShyReaction()
        {
            TryFireGestureTrigger(HashTrigShy, fallbackHash: HashTrigHappy);
        }

        public void OnDialogueGestureSuggested(string emotion, bool hasPhysicalActions)
        {
            if (!CanPlayStandingGesture() || hasPhysicalActions)
            {
                return;
            }

            string normalized = AiContractConstants.NormalizeEmotion(emotion);
            switch (normalized)
            {
                case AiContractConstants.EmotionHappy:
                    TryFireGestureTrigger(HashTrigHappy, fallbackHash: HashTrigWave);
                    break;
                case AiContractConstants.EmotionRelaxed:
                    TryFireGestureTrigger(HashTrigTalk);
                    break;
                case AiContractConstants.EmotionSurprised:
                    TryFireGestureTrigger(HashTrigWave, fallbackHash: HashTrigTalk);
                    break;
                default:
                    TryFireGestureTrigger(HashTrigTalk);
                    break;
            }
        }

        public void OnPhysicalActionOutcome(string functionName, bool succeeded)
        {
            if (!succeeded || !CanPlayStandingGesture())
            {
                return;
            }

            // Do not fire full-body bow if more queued actions are about to move Anna immediately.
            if (actionExecutor != null && (actionExecutor.IsBusy || actionExecutor.QueuedCount > 0))
            {
                return;
            }

            if (functionName == AiContractConstants.FnGiveToPlayer)
            {
                TryFireGestureTrigger(HashTrigBow, fallbackHash: HashTrigHappy);
            }
            else if (functionName == AiContractConstants.FnEquipItem)
            {
                TryFireGestureTrigger(HashTrigHappy);
            }
        }

        private void TriggerWelcomeBowIfIdle()
        {
            if (!CanPlayStandingGesture())
            {
                return;
            }

            PlayGreetingBow();
        }

        private void HandleDialogueTurnCompleted(string finalReply, string emotion, bool isProactive)
        {
            if (!CanPlayStandingGesture() || string.IsNullOrWhiteSpace(finalReply))
            {
                return;
            }

            // Skip greeting bow if ActionExecutor is about to walk Anna to a target on this same turn.
            if (actionExecutor != null && (actionExecutor.IsBusy || actionExecutor.QueuedCount > 0))
            {
                return;
            }

            string lower = finalReply.ToLowerInvariant();
            for (int i = 0; i < GreetingPhrases.Length; i++)
            {
                if (lower.Contains(GreetingPhrases[i]))
                {
                    PlayGreetingBow();
                    return;
                }
            }
        }

        private void HandlePlayerTouch(CharacterHitboxZone zone, PlayerInteractionEvent evt)
        {
            if (!CanPlayStandingGesture() || zone == null)
            {
                return;
            }

            bool isSwipe = evt.interactionType == "swipe";
            if (zone.Zone == TouchZone.Head && isSwipe)
            {
                TryFireGestureTrigger(HashTrigShy, fallbackHash: HashTrigHappy);
            }
        }

        private void UpdateLocomotionParameter(float deltaTime)
        {
            if (!HasParameter(HashSpeed))
            {
                return;
            }

            float worldSpeed = 0f;
            float targetNormalizedSpeed = 0f;

            if (!_isSitting && navAgent != null && navAgent.isOnNavMesh)
            {
                worldSpeed = navAgent.velocity.magnitude;
                float refSpeed = Mathf.Max(0.25f, walkReferenceSpeed);
                targetNormalizedSpeed = Mathf.Clamp01(worldSpeed / refSpeed);

                // Predictive arrival easing: smoothly ramp down Speed in the final 0.42m so Walk -> Idle
                // cross-fades naturally BEFORE NavMeshAgent snaps to rest.
                if (navAgent.hasPath && !navAgent.pathPending)
                {
                    float distPastStop = Mathf.Max(0f, navAgent.remainingDistance - navAgent.stoppingDistance);
                    if (distPastStop < predictiveBrakingDistance)
                    {
                        float brakeFactor = Mathf.Clamp01(distPastStop / Mathf.Max(0.08f, predictiveBrakingDistance));
                        targetNormalizedSpeed = Mathf.Min(targetNormalizedSpeed, brakeFactor);
                    }
                }
            }

            float smoothTime = targetNormalizedSpeed > _smoothedSpeed ? accelDampTime : decelDampTime;
            _smoothedSpeed = Mathf.SmoothDamp(_smoothedSpeed, targetNormalizedSpeed, ref _speedVelocity, smoothTime, Mathf.Infinity, deltaTime);
            if (_smoothedSpeed < 0.004f && targetNormalizedSpeed <= 0.001f)
            {
                _smoothedSpeed = 0f;
                _speedVelocity = 0f;
            }

            _animator.SetFloat(HashSpeed, _smoothedSpeed);

            if (HasParameter(HashWalkSpeedMultiplier))
            {
                float targetWalkMult = worldSpeed > 0.08f
                    ? Mathf.Clamp(worldSpeed / Mathf.Max(0.25f, walkReferenceSpeed), 0.78f, 1.18f)
                    : 0.88f;

                _smoothedWalkMult = Mathf.SmoothDamp(_smoothedWalkMult, targetWalkMult, ref _walkMultVelocity, 0.14f, Mathf.Infinity, deltaTime);
                _animator.SetFloat(HashWalkSpeedMultiplier, _smoothedWalkMult);
            }
        }

        private void UpdateHoldingLayer(float deltaTime)
        {
            bool isHolding = handController != null && handController.IsHoldingItem;
            if (HasParameter(HashIsHoldingItem))
            {
                _animator.SetBool(HashIsHoldingItem, isHolding);
            }

            if (_holdLayerIndex >= 0 && _holdLayerIndex < _animator.layerCount)
            {
                float targetWeight = isHolding ? 1f : 0f;
                _currentHoldWeight = Mathf.MoveTowards(_currentHoldWeight, targetWeight, deltaTime * holdLayerBlendSpeed);
                _animator.SetLayerWeight(_holdLayerIndex, _currentHoldWeight);
            }
        }

        private bool CanPlayStandingGesture()
        {
            if (!HasValidController || _isSitting || IsNavigatingOrMoving())
            {
                return false;
            }

            // Allow Walk -> Idle transition (0.35s) to settle before triggering a standing gesture.
            if (Time.time - _lastMoveEndTime < 0.35f)
            {
                return false;
            }

            return true;
        }

        private bool IsNavigatingOrMoving()
        {
            if (movementController != null && movementController.IsMoving)
            {
                return true;
            }

            if (navAgent == null || !navAgent.isOnNavMesh)
            {
                return false;
            }

            return navAgent.pathPending || navAgent.hasPath || navAgent.velocity.sqrMagnitude > 0.015f;
        }

        private void ResetAllGestureTriggers()
        {
            if (_animator == null)
            {
                return;
            }

            for (int i = 0; i < AllGestureTriggerHashes.Length; i++)
            {
                int hash = AllGestureTriggerHashes[i];
                if (HasParameter(hash))
                {
                    _animator.ResetTrigger(hash);
                }
            }
        }

        private bool TryFireGestureTrigger(int primaryHash, int fallbackHash = 0)
        {
            if (Time.time - _lastGestureTime < gestureCooldownSeconds)
            {
                return false;
            }

            // Avoid interrupting an already blending Base Layer transition with a redundant trigger.
            if (_animator.IsInTransition(0))
            {
                return false;
            }

            if (HasParameter(primaryHash))
            {
                ResetAllGestureTriggers();
                _animator.SetTrigger(primaryHash);
                _lastGestureTime = Time.time;
                return true;
            }

            if (fallbackHash != 0 && HasParameter(fallbackHash))
            {
                ResetAllGestureTriggers();
                _animator.SetTrigger(fallbackHash);
                _lastGestureTime = Time.time;
                return true;
            }

            return false;
        }

        private bool HasParameter(int hash)
        {
            return _availableParamHashes.Contains(hash);
        }

        private void ApplySmoothNavAgentSettingsIfEnabled()
        {
            if (!enforceSmoothAgentTuning || navAgent == null)
            {
                return;
            }

            navAgent.speed = walkReferenceSpeed;
            navAgent.acceleration = smoothAgentAcceleration;
            navAgent.angularSpeed = smoothAgentAngularSpeed;
            navAgent.autoBraking = true;
        }

        private void CacheAnimatorSchema()
        {
            _availableParamHashes.Clear();
            _holdLayerIndex = -1;
            _cachedController = _animator != null ? _animator.runtimeAnimatorController : null;

            if (_animator == null || _cachedController == null)
            {
                return;
            }

            foreach (AnimatorControllerParameter param in _animator.parameters)
            {
                _availableParamHashes.Add(param.nameHash);
            }

            for (int i = 0; i < _animator.layerCount; i++)
            {
                if (_animator.GetLayerName(i) == HoldLayerName)
                {
                    _holdLayerIndex = i;
                    break;
                }
            }
        }

        private void ResolveDependencies()
        {
            if (navAgent == null) navAgent = GetComponent<NavMeshAgent>();
            if (movementController == null) movementController = GetComponent<NpcMovementController>();
            if (handController == null) handController = GetComponent<NpcHandController>();
            if (interactionDetector == null) interactionDetector = FindAnyObjectByType<DirectInteractionDetector>();
            if (dialogueOrchestrator == null) dialogueOrchestrator = FindAnyObjectByType<DialogueOrchestrator>();
            if (actionExecutor == null) actionExecutor = FindAnyObjectByType<ActionExecutor>();
        }
    }
}
