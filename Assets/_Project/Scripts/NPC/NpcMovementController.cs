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
    /// Controls NPC NavMesh movement with explicit state tracking and completion/failure events.
    /// Ready to be driven by direct gameplay scripts now and ActionExecutor in Phase 6.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavMeshAgent))]
    public class NpcMovementController : MonoBehaviour
    {
        [SerializeField, Min(0.05f)] private float defaultStoppingDistance = 0.25f;
        [SerializeField, Min(1f)] private float movementTimeoutSeconds = 20f;

        private NavMeshAgent _agent;
        private MovementState _state = MovementState.Idle;
        private string _activeTargetId;
        private float _moveElapsed;
        private NavMeshPath _validationPath;

        public MovementState State => _state;
        public string ActiveTargetId => _activeTargetId;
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

            if (_agent.remainingDistance <= _agent.stoppingDistance && _agent.velocity.sqrMagnitude < 0.01f)
            {
                string finishedTarget = _activeTargetId;
                _state = MovementState.Arrived;
                _agent.ResetPath();
                Debug.Log($"[NpcMovement] Đã đến '{finishedTarget}'.");
                OnArrived?.Invoke(finishedTarget);
            }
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

            _activeTargetId = targetId;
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
        }

        private void FailMovement(string errorCode, string message)
        {
            string failedTarget = _activeTargetId;
            if (_agent != null && _agent.isOnNavMesh)
            {
                _agent.ResetPath();
            }

            _state = MovementState.Failed;
            Debug.LogWarning($"[NpcMovement] {errorCode}: {message}");
            OnMovementFailed?.Invoke(failedTarget, $"{errorCode}: {message}");
        }
    }
}
