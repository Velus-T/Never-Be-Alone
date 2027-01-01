using System;
using System.Collections.Generic;
using UnityEngine;
using NeverBeAlone.Environment;
using NeverBeAlone.Equipment;
using NeverBeAlone.Items;
using NeverBeAlone.NPC;

namespace NeverBeAlone.ActionSystem
{
    /// <summary>
    /// Central coordinator that validates, queues, executes, and reports results for the
    /// 6 whitelisted MVP functions: move_to, pick_up, put_down, give_to_player, equip_item, unequip_item.
    /// </summary>
    [DisallowMultipleComponent]
    public class ActionExecutor : MonoBehaviour
    {
        [Header("Scene Dependencies")]
        [SerializeField] private TargetRegistry targetRegistry;
        [SerializeField] private ItemRegistry itemRegistry;
        [SerializeField] private NpcMovementController movementController;
        [SerializeField] private NpcHandController handController;
        [SerializeField] private EquipmentManager equipmentManager;
        [SerializeField] private Transform playerReceiveAnchor;

        [Header("Execution Settings")]
        [SerializeField, Min(1f)] private float actionTimeoutSeconds = 22f;

        private readonly Queue<ActionCommand> _queue = new Queue<ActionCommand>();
        private readonly Dictionary<string, PlaceSurface> _surfaceById = new Dictionary<string, PlaceSurface>();

        private ActionCommand _activeCommand;
        private ActionStatus _activeStatus = ActionStatus.Pending;
        private float _activeStartTime;
        private bool _waitingForMovement;

        public ActionStatus ActiveStatus => _activeStatus;
        public bool IsBusy => _activeCommand != null;
        public int QueuedCount => _queue.Count;

        public event Action<ActionResult> OnActionCompleted;

        private void Awake()
        {
            RebuildSurfaceIndex();
        }

        private void OnEnable()
        {
            if (movementController != null)
            {
                movementController.OnArrived += HandleMovementArrived;
                movementController.OnMovementFailed += HandleMovementFailed;
            }
        }

        private void OnDisable()
        {
            if (movementController != null)
            {
                movementController.OnArrived -= HandleMovementArrived;
                movementController.OnMovementFailed -= HandleMovementFailed;
            }
        }

        private void Update()
        {
            if (_activeCommand == null)
            {
                TryStartNextCommand();
                return;
            }

            if (_waitingForMovement && (Time.time - _activeStartTime) >= actionTimeoutSeconds)
            {
                if (movementController != null)
                {
                    movementController.StopMovement();
                }

                FinishActive(ActionStatus.Failed, "", "ACTION_TIMEOUT", $"Hành động '{_activeCommand.functionName}' quá thời gian.");
            }
        }

        public void RebuildSurfaceIndex()
        {
            _surfaceById.Clear();
            PlaceSurface[] surfaces = FindObjectsByType<PlaceSurface>();
            foreach (PlaceSurface surface in surfaces)
            {
                if (surface == null || string.IsNullOrWhiteSpace(surface.SurfaceId))
                {
                    continue;
                }

                _surfaceById[surface.SurfaceId] = surface;
            }
        }

        public IReadOnlyCollection<string> GetAllSurfaceIds()
        {
            if (_surfaceById.Count == 0)
            {
                RebuildSurfaceIndex();
            }

            return _surfaceById.Keys;
        }

        public void Enqueue(ActionCommand command)
        {
            if (command == null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(command.actionId))
            {
                command.actionId = $"action_{Guid.NewGuid().ToString("N").Substring(0, 6)}";
            }

            _queue.Enqueue(command);
            if (_activeCommand == null)
            {
                TryStartNextCommand();
            }
        }

        /// <summary>
        /// Enqueues all commands from a single LLM decision before starting execution,
        /// so a synchronous failure on step 1 cleanly cancels the remaining chained steps.
        /// </summary>
        public void EnqueueBatch(IEnumerable<ActionCommand> commands)
        {
            if (commands == null)
            {
                return;
            }

            foreach (ActionCommand command in commands)
            {
                if (command == null || string.IsNullOrWhiteSpace(command.functionName))
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(command.actionId))
                {
                    command.actionId = $"action_{Guid.NewGuid().ToString("N").Substring(0, 6)}";
                }

                _queue.Enqueue(command);
            }

            if (_activeCommand == null)
            {
                TryStartNextCommand();
            }
        }

        public void CancelAll()
        {
            while (_queue.Count > 0)
            {
                ActionCommand dropped = _queue.Dequeue();
                EmitResult(ActionResult.Create(dropped, ActionStatus.Cancelled, "", "CANCELLED", "Hành động đã bị hủy khỏi hàng đợi."));
            }

            if (_activeCommand != null)
            {
                if (_waitingForMovement && movementController != null)
                {
                    movementController.StopMovement();
                }

                FinishActive(ActionStatus.Cancelled, "", "CANCELLED", "Hành động đang chạy đã bị hủy.");
            }
        }

        private void TryStartNextCommand()
        {
            if (_queue.Count == 0)
            {
                return;
            }

            _activeCommand = _queue.Dequeue();
            _activeStatus = ActionStatus.Validating;
            _activeStartTime = Time.time;
            _waitingForMovement = false;

            string fn = _activeCommand.functionName != null
                ? _activeCommand.functionName.Trim().ToLowerInvariant()
                : string.Empty;

            switch (fn)
            {
                case "move_to":
                    ExecuteMoveTo(_activeCommand);
                    break;
                case "pick_up":
                    ExecutePickUp(_activeCommand);
                    break;
                case "put_down":
                    ExecutePutDown(_activeCommand);
                    break;
                case "give_to_player":
                    ExecuteGiveToPlayer(_activeCommand);
                    break;
                case "equip_item":
                    ExecuteEquipItem(_activeCommand);
                    break;
                case "unequip_item":
                    ExecuteUnequipItem(_activeCommand);
                    break;
                default:
                    FinishActive(ActionStatus.Failed, "", "FUNCTION_NOT_ALLOWED", $"Hàm '{fn}' không nằm trong whitelist MVP.");
                    break;
            }
        }

        private void ExecuteMoveTo(ActionCommand cmd)
        {
            if (targetRegistry == null || movementController == null)
            {
                FinishActive(ActionStatus.Failed, "", "SYSTEM_MISSING", "Thiếu TargetRegistry hoặc NpcMovementController.");
                return;
            }

            if (!targetRegistry.TryGetTarget(cmd.targetId, out InteractionTarget target))
            {
                FinishActive(ActionStatus.Failed, "", "TARGET_NOT_FOUND", $"Không tìm thấy target '{cmd.targetId}'.");
                return;
            }

            _activeStatus = ActionStatus.Running;
            _waitingForMovement = true;
            if (!movementController.MoveTo(target))
            {
                _waitingForMovement = false;
                FinishActive(ActionStatus.Failed, "", "MOVE_START_FAILED", $"Không thể bắt đầu di chuyển tới '{cmd.targetId}'.");
            }
        }

        private void ExecutePickUp(ActionCommand cmd)
        {
            if (itemRegistry == null || handController == null)
            {
                FinishActive(ActionStatus.Failed, "", "SYSTEM_MISSING", "Thiếu ItemRegistry hoặc NpcHandController.");
                return;
            }

            if (!itemRegistry.TryGetItem(cmd.itemId, out WorldItem item))
            {
                FinishActive(ActionStatus.Failed, "", "ITEM_NOT_FOUND", $"Không tìm thấy vật phẩm '{cmd.itemId}'.");
                return;
            }

            // Idempotent guard: if Anna is already holding the exact requested item, let chained actions proceed (e.g. give_to_player).
            if (handController.HeldItem == item)
            {
                FinishActive(ActionStatus.Completed, $"Đã đang cầm '{item.ItemId}'.");
                return;
            }

            _activeStatus = ActionStatus.Running;
            if (handController.TryPickUp(item, out string errorCode, out string errorMessage))
            {
                FinishActive(ActionStatus.Completed, $"Đã nhặt '{item.ItemId}'.");
            }
            else
            {
                FinishActive(ActionStatus.Failed, "", errorCode, errorMessage);
            }
        }

        private void ExecutePutDown(ActionCommand cmd)
        {
            if (handController == null)
            {
                FinishActive(ActionStatus.Failed, "", "SYSTEM_MISSING", "Thiếu NpcHandController.");
                return;
            }

            if (string.IsNullOrWhiteSpace(cmd.surfaceId) || !_surfaceById.TryGetValue(cmd.surfaceId, out PlaceSurface surface))
            {
                RebuildSurfaceIndex();
                if (string.IsNullOrWhiteSpace(cmd.surfaceId) || !_surfaceById.TryGetValue(cmd.surfaceId, out surface))
                {
                    FinishActive(ActionStatus.Failed, "", "SURFACE_NOT_FOUND", $"Không tìm thấy bề mặt '{cmd.surfaceId}'.");
                    return;
                }
            }

            _activeStatus = ActionStatus.Running;
            if (handController.TryPutDown(surface, out string errorCode, out string errorMessage))
            {
                FinishActive(ActionStatus.Completed, $"Đã đặt đồ lên '{surface.SurfaceId}'.");
            }
            else
            {
                FinishActive(ActionStatus.Failed, "", errorCode, errorMessage);
            }
        }

        private void ExecuteGiveToPlayer(ActionCommand cmd)
        {
            if (handController == null)
            {
                FinishActive(ActionStatus.Failed, "", "SYSTEM_MISSING", "Thiếu NpcHandController.");
                return;
            }

            _activeStatus = ActionStatus.Running;
            if (handController.TryGiveToPlayer(playerReceiveAnchor, out string errorCode, out string errorMessage, cmd.itemId))
            {
                FinishActive(ActionStatus.Completed, "Đã đưa vật phẩm cho người chơi.");
            }
            else
            {
                FinishActive(ActionStatus.Failed, "", errorCode, errorMessage);
            }
        }

        private void ExecuteEquipItem(ActionCommand cmd)
        {
            if (itemRegistry == null || equipmentManager == null)
            {
                FinishActive(ActionStatus.Failed, "", "SYSTEM_MISSING", "Thiếu ItemRegistry hoặc EquipmentManager.");
                return;
            }

            if (!itemRegistry.TryGetItem(cmd.itemId, out WorldItem item))
            {
                FinishActive(ActionStatus.Failed, "", "ITEM_NOT_FOUND", $"Không tìm thấy vật phẩm '{cmd.itemId}'.");
                return;
            }

            _activeStatus = ActionStatus.Running;
            if (equipmentManager.TryEquip(item, out string errorCode, out string errorMessage))
            {
                FinishActive(ActionStatus.Completed, $"Đã trang bị '{item.ItemId}'.");
            }
            else
            {
                FinishActive(ActionStatus.Failed, "", errorCode, errorMessage);
            }
        }

        private void ExecuteUnequipItem(ActionCommand cmd)
        {
            if (equipmentManager == null)
            {
                FinishActive(ActionStatus.Failed, "", "SYSTEM_MISSING", "Thiếu EquipmentManager.");
                return;
            }

            _activeStatus = ActionStatus.Running;
            if (equipmentManager.TryUnequipBySlotOrId(cmd.slotOrItemId, out string errorCode, out string errorMessage))
            {
                FinishActive(ActionStatus.Completed, $"Đã tháo '{cmd.slotOrItemId}' vào tay NPC.");
            }
            else
            {
                FinishActive(ActionStatus.Failed, "", errorCode, errorMessage);
            }
        }

        private void HandleMovementArrived(string targetId)
        {
            if (!_waitingForMovement || _activeCommand == null)
            {
                return;
            }

            _waitingForMovement = false;
            FinishActive(ActionStatus.Completed, $"Đã di chuyển tới '{targetId}'.");
        }

        private void HandleMovementFailed(string targetId, string reason)
        {
            if (!_waitingForMovement || _activeCommand == null)
            {
                return;
            }

            _waitingForMovement = false;
            FinishActive(ActionStatus.Failed, "", "MOVEMENT_FAILED", reason);
        }

        private void FinishActive(ActionStatus status, string result, string errorCode = "", string message = "")
        {
            ActionCommand finished = _activeCommand;
            float duration = Time.time - _activeStartTime;

            _activeCommand = null;
            _activeStatus = status;
            _waitingForMovement = false;

            ActionResult payload = ActionResult.Create(finished, status, result, errorCode, message, duration);
            EmitResult(payload);

            // Prevent subsequent chained steps (e.g. put_down / give_to_player) from running on the wrong item after a failure.
            if (status == ActionStatus.Failed && _queue.Count > 0)
            {
                string failedFn = finished != null ? finished.functionName : "unknown";
                string cancelReason = $"Hủy do bước trước '{failedFn}' thất bại ({errorCode}).";
                while (_queue.Count > 0)
                {
                    ActionCommand dropped = _queue.Dequeue();
                    EmitResult(ActionResult.Create(dropped, ActionStatus.Cancelled, "", "PREVIOUS_ACTION_FAILED", cancelReason));
                }
                return;
            }

            TryStartNextCommand();
        }

        private void EmitResult(ActionResult payload)
        {
            Debug.Log($"[ActionExecutor] {payload.ToJson()}");
            OnActionCompleted?.Invoke(payload);
        }
    }
}
