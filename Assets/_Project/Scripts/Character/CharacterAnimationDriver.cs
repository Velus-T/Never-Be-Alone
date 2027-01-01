using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using NeverBeAlone.AI;
using NeverBeAlone.AI.Contracts;
using NeverBeAlone.AI.Dialogue;
using NeverBeAlone.Interaction;
using NeverBeAlone.NPC;

namespace NeverBeAlone.Character
{
    /// <summary>
    /// Modular Humanoid Animator driver for Anna (Single Responsibility: translates movement,
    /// hand-hold state, touch reactions, and AI dialogue hooks into Animator parameters).
    /// Gracefully skips any trigger/layer not present in the assigned AnimatorController.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public class CharacterAnimationDriver : MonoBehaviour, ICharacterGestureHook
    {
        public const string ParamSpeed = "Speed";
        public const string ParamWalkSpeedMultiplier = "WalkSpeedMultiplier";
        public const string ParamIsSitting = "IsSitting";
        public const string ParamIsHoldingItem = "IsHoldingItem";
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
        private static readonly int HashTrigShy = Animator.StringToHash(ParamTrigShy);
        private static readonly int HashTrigBow = Animator.StringToHash(ParamTrigBow);
        private static readonly int HashTrigWave = Animator.StringToHash(ParamTrigWave);
        private static readonly int HashTrigHappy = Animator.StringToHash(ParamTrigHappy);
        private static readonly int HashTrigTalk = Animator.StringToHash(ParamTrigTalk);

        [Header("Dependencies (Auto-resolved if empty)")]
        [SerializeField] private NavMeshAgent navAgent;
        [SerializeField] private NpcHandController handController;
        [SerializeField] private DirectInteractionDetector interactionDetector;
        [SerializeField] private DialogueOrchestrator dialogueOrchestrator;

        [Header("Locomotion Tuning")]
        [SerializeField, Min(0.2f)] private float walkReferenceSpeed = 1.25f;
        [SerializeField, Range(0.05f, 0.5f)] private float accelDampTime = 0.10f;
        [SerializeField, Range(0.05f, 0.6f)] private float decelDampTime = 0.14f;
        [SerializeField, Min(1f)] private float holdLayerBlendSpeed = 6f;

        [Header("Gesture & Greeting")]
        [SerializeField, Min(0.5f)] private float gestureCooldownSeconds = 2.8f;
        [SerializeField] private bool playWelcomeBowOnStart = true;
        [SerializeField, Min(0.1f)] private float welcomeBowDelaySeconds = 0.6f;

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
        private float _lastGestureTime = -999f;
        private bool _isSitting;
        private RuntimeAnimatorController _cachedController;

        public bool IsSitting => _isSitting;
        public bool HasValidController => _animator != null && _animator.runtimeAnimatorController != null;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            if (_animator != null)
            {
                _animator.applyRootMotion = false;
            }

            ResolveDependencies();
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

            UpdateLocomotionParameter();
            UpdateHoldingLayer(Time.deltaTime);
        }

        public void SetSitting(bool sitting)
        {
            _isSitting = sitting;
            if (HasParameter(HashIsSitting))
            {
                _animator.SetBool(HashIsSitting, _isSitting);
            }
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
            if (!HasValidController || hasPhysicalActions || _isSitting || IsCurrentlyMoving())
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
            if (!HasValidController || !succeeded || _isSitting || IsCurrentlyMoving())
            {
                return;
            }

            if (functionName == AiContractConstants.FnGiveToPlayer)
            {
                TryFireGestureTrigger(HashTrigBow, fallbackHash: HashTrigHappy);
            }
            else if (functionName == AiContractConstants.FnEquipItem)
            {
                TryFireGestureTrigger(HashTrigHappy, fallbackHash: HashTrigShy);
            }
        }

        private void TriggerWelcomeBowIfIdle()
        {
            if (!HasValidController || _isSitting || IsCurrentlyMoving())
            {
                return;
            }

            PlayGreetingBow();
        }

        private void HandleDialogueTurnCompleted(string finalReply, string emotion, bool isProactive)
        {
            if (!HasValidController || _isSitting || IsCurrentlyMoving() || string.IsNullOrWhiteSpace(finalReply))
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
            if (!HasValidController || zone == null || _isSitting || IsCurrentlyMoving())
            {
                return;
            }

            bool isSwipe = evt.interactionType == "swipe";

            // Only play full-body Bashful on head-pat (swipe), not on shoulder or casual taps
            if (zone.Zone == TouchZone.Head && isSwipe)
            {
                TryFireGestureTrigger(HashTrigShy, fallbackHash: HashTrigHappy);
            }
        }

        private void UpdateLocomotionParameter()
        {
            if (!HasParameter(HashSpeed))
            {
                return;
            }

            float worldSpeed = 0f;
            float targetSpeed = 0f;
            if (!_isSitting && navAgent != null && navAgent.isOnNavMesh)
            {
                worldSpeed = navAgent.velocity.magnitude;
                float refSpeed = navAgent.speed > 0.1f ? navAgent.speed : walkReferenceSpeed;
                targetSpeed = Mathf.Clamp01(worldSpeed / refSpeed);
            }

            float currentSpeed = _animator.GetFloat(HashSpeed);
            float damp = targetSpeed > currentSpeed ? accelDampTime : decelDampTime;
            _animator.SetFloat(HashSpeed, targetSpeed, damp, Time.deltaTime);

            if (HasParameter(HashWalkSpeedMultiplier))
            {
                float walkMult = worldSpeed > 0.05f
                    ? Mathf.Clamp(worldSpeed / Mathf.Max(0.2f, walkReferenceSpeed), 0.72f, 1.25f)
                    : 1f;
                _animator.SetFloat(HashWalkSpeedMultiplier, walkMult, 0.15f, Time.deltaTime);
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

        private bool IsCurrentlyMoving()
        {
            return navAgent != null && navAgent.isOnNavMesh && navAgent.velocity.sqrMagnitude > 0.02f;
        }

        private bool TryFireGestureTrigger(int primaryHash, int fallbackHash = 0)
        {
            if (Time.time - _lastGestureTime < gestureCooldownSeconds)
            {
                return false;
            }

            if (HasParameter(primaryHash))
            {
                _animator.SetTrigger(primaryHash);
                _lastGestureTime = Time.time;
                return true;
            }

            if (fallbackHash != 0 && HasParameter(fallbackHash))
            {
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
            if (handController == null) handController = GetComponent<NpcHandController>();
            if (interactionDetector == null) interactionDetector = FindAnyObjectByType<DirectInteractionDetector>();
            if (dialogueOrchestrator == null) dialogueOrchestrator = FindAnyObjectByType<DialogueOrchestrator>();
        }
    }
}
