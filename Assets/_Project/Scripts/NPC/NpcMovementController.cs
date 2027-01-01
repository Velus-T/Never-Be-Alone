using System;
using UnityEngine;
using UnityEngine.AI;
using NeverBeAlone.Environment;

namespace NeverBeAlone.NPC
{
    public enum MovementState
    {
        Idle,
        Moving,
        Arrived,
        Failed
    }

    /// <summary>
    /// Controls NPC NavMesh movement with explicit state tracking, gentle arrival detection,
    /// and critically-damped horizontal body orientation that coordinates smoothly with Animator cross-fades.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavMeshAgent))]
    public class NpcMovementController : MonoBehaviour
    {
        [SerializeField, Min(0.05f)] private float defaultStoppingDistance = 0.25f;
        [SerializeField, Min(1f)] private float movementTimeoutSeconds = 20f;
        [SerializeField, Min(60f)] private float idleTurnSpeedDegrees = 165f;
        [SerializeField, Range(0.08f, 0.5f)] private float idleTurnSmoothTime = 0.26f;

        private NavMeshAgent _agent;
        private MovementState _state = MovementState.Idle;
        private string _activeTargetId;
        private Vector3 _currentDestination;
        private float _moveElapsed;
        private NavMeshPath _validationPath;

        private bool _hasFacingTarget;
        private Vector3 _desiredFacingWorldPoint;
        private float _facingStartDelayTimer;
        private float _idleTurnVelocity;

        public MovementState State => _state;
        public string ActiveTargetId => _activeTargetId;
        public Vector3 CurrentDestination => _currentDestination;
        public bool IsMoving => _state == MovementState.Moving;

        public event Action<string> OnArrived;
        public event Action<string, string> OnMovementFailed;

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _agent.stoppingDistance = defaultStoppingDistance;
            _validationPath = new NavMeshPath();
        }

        private void Update()
        {
            if (_state != MovementState.Moving)
            {
                UpdateIdleFacing(Time.deltaTime);
                return;
            }

            _moveElapsed += Time.deltaTime;
            if (_moveElapsed >= movementTimeoutSeconds)
            {
                FailMovement("MOVEMENT_TIMEOUT", $"Di chuyển tới '{_activeTargetId}' quá thời gian cho phép.");
                return;
            }

            if (!_agent.isOnNavMesh)
            {
                FailMovement("OFF_NAVMESH", "NPC không nằm trên NavMesh hợp lệ.");
                return;
            }

            if (_agent.pathPending)
            {
                return;
            }

            if (_agent.pathStatus == NavMeshPathStatus.PathInvalid)
            {
                FailMovement("PATH_INVALID", $"Không tìm được đường tới '{_activeTargetId}'.");
                return;
            }

            if (_agent.remainingDistance <= _agent.stoppingDistance + 0.03f && _agent.velocity.sqrMagnitude < 0.035f)
            {
                string finishedTarget = _activeTargetId;
                _state = MovementState.Arrived;
                _agent.ResetPath();
                _facingStartDelayTimer = 0.08f;
                Debug.Log($"[NpcMovement] Đã đến '{finishedTarget}'.");
                OnArrived?.Invoke(finishedTarget);
            }
        }

        /// <summary>
        /// Smoothly rotates Anna on the horizontal XZ plane to face a target world position while stationary.
        /// </summary>
        public void FaceTowards(Vector3 worldPoint)
        {
            Vector3 flatDelta = worldPoint - transform.position;
            flatDelta.y = 0f;
            if (flatDelta.sqrMagnitude < 0.0025f)
            {
                return;
            }

            _desiredFacingWorldPoint = worldPoint;
            _hasFacingTarget = true;
        }

        public void ClearFacingTarget()
        {
            _hasFacingTarget = false;
            _idleTurnVelocity = 0f;
        }

        public bool MoveTo(InteractionTarget target)
        {
            if (target == null)
            {
                FailMovement("TARGET_NULL", "Target không tồn tại.");
                return false;
            }

            return MoveTo(target.StandPoint.position, target.TargetId, target.StoppingDistance);
        }

        public bool MoveTo(Vector3 destination, string targetId = "custom_position", float stoppingDistance = -1f)
        {
            if (_agent == null || !_agent.isOnNavMesh)
            {
                FailMovement("OFF_NAVMESH", "NPC chưa nằm trên NavMesh.");
                return false;
            }

            if (!NavMesh.SamplePosition(destination, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
            {
                FailMovement("DESTINATION_NOT_ON_NAVMESH", $"Điểm đích '{targetId}' không nằm gần NavMesh hợp lệ.");
                return false;
            }

            _agent.CalculatePath(hit.position, _validationPath);
            if (_validationPath.status != NavMeshPathStatus.PathComplete)
            {
                FailMovement("PATH_UNREACHABLE", $"Không thể đi tới '{targetId}' (trạng thái: {_validationPath.status}).");
                return false;
            }

            _hasFacingTarget = false;
            _idleTurnVelocity = 0f;
            _activeTargetId = targetId;
            _currentDestination = hit.position;
            _moveElapsed = 0f;
            _agent.stoppingDistance = stoppingDistance > 0f ? stoppingDistance : defaultStoppingDistance;
            _agent.SetDestination(hit.position);
            _state = MovementState.Moving;
            return true;
        }

        public void StopMovement()
        {
            if (_agent != null && _agent.isOnNavMesh)
            {
                _agent.ResetPath();
            }

            _state = MovementState.Idle;
            _activeTargetId = null;
            _moveElapsed = 0f;
            _hasFacingTarget = false;
            _idleTurnVelocity = 0f;
        }

        private void UpdateIdleFacing(float deltaTime)
        {
            if (!_hasFacingTarget)
            {
                _idleTurnVelocity = 0f;
                return;
            }

            if (_facingStartDelayTimer > 0f)
            {
                _facingStartDelayTimer -= deltaTime;
                return;
            }

            Vector3 flatDir = _desiredFacingWorldPoint - transform.position;
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude < 0.0025f)
            {
                _hasFacingTarget = false;
                _idleTurnVelocity = 0f;
                return;
            }

            float currentYaw = transform.eulerAngles.y;
            float targetYaw = Mathf.Atan2(flatDir.x, flatDir.z) * Mathf.Rad2Deg;
            float smoothedYaw = Mathf.SmoothDampAngle(
                currentYaw,
                targetYaw,
                ref _idleTurnVelocity,
                idleTurnSmoothTime,
                idleTurnSpeedDegrees,
                deltaTime);

            transform.rotation = Quaternion.Euler(0f, smoothedYaw, 0f);

            if (Mathf.Abs(Mathf.DeltaAngle(smoothedYaw, targetYaw)) <= 0.8f && Mathf.Abs(_idleTurnVelocity) < 4f)
            {
                transform.rotation = Quaternion.Euler(0f, targetYaw, 0f);
                _hasFacingTarget = false;
                _idleTurnVelocity = 0f;
            }
        }

        private void FailMovement(string errorCode, string message)
        {
            string failedTarget = _activeTargetId;
            if (_agent != null && _agent.isOnNavMesh)
            {
                _agent.ResetPath();
            }

            _state = MovementState.Failed;
            _hasFacingTarget = false;
            _idleTurnVelocity = 0f;
            Debug.LogWarning($"[NpcMovement] {errorCode}: {message}");
            OnMovementFailed?.Invoke(failedTarget, $"{errorCode}: {message}");
        }
    }
}
