using UnityEngine;
using UnityEngine.InputSystem;
using NeverBeAlone.Environment;

namespace NeverBeAlone.NPC
{
    /// <summary>
    /// Simple Play Mode test helper using Unity Input System (keys 1 / 2 / Space).
    /// Safe to remove once full gameplay/AI command routing is connected.
    /// </summary>
    public class NpcMovementDebugTester : MonoBehaviour
    {
        [SerializeField] private TargetRegistry targetRegistry;
        [SerializeField] private NpcMovementController movementController;
        [SerializeField] private string firstTargetId = "table_main";
        [SerializeField] private string secondTargetId = "room_center";

        private void Update()
        {
            if (Keyboard.current == null || targetRegistry == null || movementController == null)
            {
                return;
            }

            if (GUIUtility.keyboardControl != 0)
            {
                return;
            }

            if (Keyboard.current.digit1Key.wasPressedThisFrame)
            {
                TryMoveTo(firstTargetId);
            }
            else if (Keyboard.current.digit2Key.wasPressedThisFrame)
            {
                TryMoveTo(secondTargetId);
            }
            else if (Keyboard.current.spaceKey.wasPressedThisFrame)
            {
                movementController.StopMovement();
                Debug.Log("[NpcMovementTest] Đã dừng di chuyển.");
            }
        }

        private void TryMoveTo(string targetId)
        {
            if (targetRegistry.TryGetTarget(targetId, out InteractionTarget target))
            {
                movementController.MoveTo(target);
            }
            else
            {
                Debug.LogWarning($"[NpcMovementTest] Không tìm thấy targetId '{targetId}' trong TargetRegistry.");
            }
        }
    }
}
