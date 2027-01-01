using UnityEngine;
using UniVRM10;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.AI;
using NeverBeAlone.NPC;

namespace NeverBeAlone.Character
{
    /// <summary>
    /// MiSide-inspired contextual gaze, subtle eye micro-saccades, and personal-space presence controller.
    /// Smoothly glides a virtual LookAt proxy between the player camera, active items/surfaces, and movement targets.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterLookAtController))]
    public class CharacterAttentionController : MonoBehaviour
    {
        [Header("Dependencies (Auto-resolved if empty)")]
        [SerializeField] private CharacterLookAtController lookAtController;
        [SerializeField] private CharacterExpressionController expressionController;
        [SerializeField] private NpcMovementController movementController;
        [SerializeField] private ActionExecutor actionExecutor;
        [SerializeField] private LocalLlmClient llmClient;

        [Header("Gaze Smoothing & Micro-Life")]
        [SerializeField, Range(0.05f, 0.6f)] private float gazeSmoothTime = 0.16f;
        [SerializeField, Range(0f, 0.12f)] private float microSaccadeRadius = 0.045f;
        [SerializeField] private Vector2 saccadeIntervalRange = new Vector2(2.2f, 4.6f);

        [Header("Personal Space Presence")]
        [SerializeField, Min(0.6f)] private float closeProximityDistance = 1.45f;
        [SerializeField, Range(0f, 0.7f)] private float closeProximitySmileWeight = 0.48f;

        private Transform _gazeProxy;
        private Transform _headBone;
        private Vector3 _gazeVelocity;

        private Vector3 _saccadeOffset;
        private float _nextSaccadeTime;

        private bool _hasTaskFocalPoint;
        private Vector3 _taskFocalPoint;
        private float _taskFocusExpireTime;

        private float _forcedPlayerFocusExpireTime;
        private bool _wasInCloseProximity;

        private void Awake()
        {
            ResolveDependencies();
            CreateGazeProxy();
        }

        private void Start()
        {
            if (lookAtController != null && _gazeProxy != null)
            {
                lookAtController.SetLookAtTarget(_gazeProxy);
            }
        }

        private void OnEnable()
        {
            ResolveDependencies();

            if (actionExecutor != null)
            {
                actionExecutor.OnActionStarted += HandleActionStarted;
            }

            if (llmClient != null)
            {
                llmClient.OnReplyReceived += HandleReplyReceived;
            }
        }

        private void OnDisable()
        {
            if (actionExecutor != null)
            {
                actionExecutor.OnActionStarted -= HandleActionStarted;
            }

            if (llmClient != null)
            {
                llmClient.OnReplyReceived -= HandleReplyReceived;
            }
        }

        private void OnDestroy()
        {
            if (_gazeProxy != null)
            {
                Destroy(_gazeProxy.gameObject);
            }
        }

        private void LateUpdate()
        {
            if (_gazeProxy == null)
            {
                return;
            }

            UpdateMicroSaccade();
            Vector3 desiredPoint = ComputeDesiredGazePoint();
            _gazeProxy.position = Vector3.SmoothDamp(
                _gazeProxy.position,
                desiredPoint,
                ref _gazeVelocity,
                gazeSmoothTime);

            UpdatePersonalSpaceReaction();
        }

        /// <summary>
        /// Directs Anna's gaze (and optionally her body facing while idle) toward the player camera.
        /// </summary>
        public void FocusOnPlayer(float durationSeconds = 3.5f, bool turnBodySubtly = false)
        {
            _hasTaskFocalPoint = false;
            _forcedPlayerFocusExpireTime = Time.time + Mathf.Max(0.5f, durationSeconds);

            if (turnBodySubtly &&
                movementController != null &&
                !movementController.IsMoving &&
                Camera.main != null)
            {
                Vector3 toCam = Camera.main.transform.position - transform.position;
                toCam.y = 0f;
                if (toCam.sqrMagnitude > 0.01f && Vector3.Angle(transform.forward, toCam) > 28f)
                {
                    movementController.FaceTowards(Camera.main.transform.position);
                }
            }
        }

        public void FocusOnWorldPoint(Vector3 worldPoint, float durationSeconds = 1.8f)
        {
            _taskFocalPoint = worldPoint;
            _taskFocusExpireTime = Time.time + Mathf.Max(0.3f, durationSeconds);
            _hasTaskFocalPoint = true;
        }

        private void HandleActionStarted(ActionCommand cmd, Vector3? focalPoint)
        {
            if (cmd == null)
            {
                return;
            }

            if (cmd.functionName == AiContractConstants.FnGiveToPlayer)
            {
                FocusOnPlayer(4.0f, turnBodySubtly: true);
                return;
            }

            if (focalPoint.HasValue)
            {
                Vector3 elevated = focalPoint.Value;
                if (elevated.y < 0.35f)
                {
                    elevated.y = 1.05f;
                }
                FocusOnWorldPoint(elevated, 2.0f);
            }
        }

        private void HandleReplyReceived(string _)
        {
            FocusOnPlayer(4.5f, turnBodySubtly: true);
        }

        private Vector3 ComputeDesiredGazePoint()
        {
            Vector3 playerEyePos = Camera.main != null
                ? Camera.main.transform.position
                : transform.position + transform.forward * 2f + Vector3.up * 1.35f;

            if (Time.time < _forcedPlayerFocusExpireTime)
            {
                return playerEyePos + _saccadeOffset * 0.5f;
            }

            if (_hasTaskFocalPoint)
            {
                if (Time.time < _taskFocusExpireTime)
                {
                    return _taskFocalPoint;
                }

                _hasTaskFocalPoint = false;
            }

            if (movementController != null && movementController.IsMoving)
            {
                Vector3 walkFocus = movementController.CurrentDestination;
                walkFocus.y = GetHeadHeight();
                return Vector3.Lerp(walkFocus, playerEyePos, 0.35f);
            }

            return playerEyePos + _saccadeOffset;
        }

        private void UpdateMicroSaccade()
        {
            if (Time.time < _nextSaccadeTime)
            {
                return;
            }

            _nextSaccadeTime = Time.time + Random.Range(
                Mathf.Max(0.8f, saccadeIntervalRange.x),
                Mathf.Max(saccadeIntervalRange.x + 0.5f, saccadeIntervalRange.y));

            // Half the time lock direct eye contact, half the time make a subtle organic glance.
            if (Random.value < 0.52f)
            {
                _saccadeOffset = Vector3.zero;
            }
            else
            {
                Vector2 circle = Random.insideUnitCircle * microSaccadeRadius;
                _saccadeOffset = new Vector3(circle.x, circle.y * 0.65f, 0f);
            }
        }

        private void UpdatePersonalSpaceReaction()
        {
            if (Camera.main == null || expressionController == null)
            {
                return;
            }

            Vector3 anchorPos = _headBone != null ? _headBone.position : (transform.position + Vector3.up * 1.35f);
            float dist = Vector3.Distance(Camera.main.transform.position, anchorPos);
            bool isClose = dist <= closeProximityDistance;

            if (isClose && !_wasInCloseProximity)
            {
                _wasInCloseProximity = true;
                expressionController.SetLayeredExpression(
                    ExpressionLayer.IdleAutonomy,
                    ExpressionPreset.relaxed,
                    closeProximitySmileWeight,
                    3.2f);
            }
            else if (!isClose && _wasInCloseProximity && dist > closeProximityDistance + 0.25f)
            {
                _wasInCloseProximity = false;
            }
        }

        private float GetHeadHeight()
        {
            return _headBone != null ? _headBone.position.y : (transform.position.y + 1.35f);
        }

        private void CreateGazeProxy()
        {
            GameObject proxyGo = new GameObject("Anna_GazeFocusProxy");
            _gazeProxy = proxyGo.transform;
            _gazeProxy.position = Camera.main != null
                ? Camera.main.transform.position
                : transform.position + transform.forward * 2f + Vector3.up * 1.3f;
        }

        private void ResolveDependencies()
        {
            if (lookAtController == null) lookAtController = GetComponent<CharacterLookAtController>();
            if (expressionController == null) expressionController = GetComponent<CharacterExpressionController>();
            if (movementController == null) movementController = GetComponent<NpcMovementController>();
            if (actionExecutor == null) actionExecutor = FindAnyObjectByType<ActionExecutor>();
            if (llmClient == null) llmClient = FindAnyObjectByType<LocalLlmClient>();

            Animator animator = GetComponent<Animator>();
            if (animator != null && animator.isHuman)
            {
                _headBone = animator.GetBoneTransform(HumanBodyBones.Head);
            }
        }
    }
}
