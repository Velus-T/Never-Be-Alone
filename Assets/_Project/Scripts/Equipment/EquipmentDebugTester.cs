using UnityEngine;
using UnityEngine.InputSystem;
using NeverBeAlone.Items;

namespace NeverBeAlone.Equipment
{
    /// <summary>
    /// Simple Play Mode test helper for Equip (R) and Unequip (T) using Unity Input System.
    /// </summary>
    public class EquipmentDebugTester : MonoBehaviour
    {
        [SerializeField] private ItemRegistry itemRegistry;
        [SerializeField] private EquipmentManager equipmentManager;
        [SerializeField] private string testItemId = "hat_01";

        private void Update()
        {
            if (Keyboard.current == null || itemRegistry == null || equipmentManager == null)
            {
                return;
            }

            if (GUIUtility.keyboardControl != 0)
            {
                return;
            }

            if (Keyboard.current.rKey.wasPressedThisFrame)
            {
                if (!itemRegistry.TryGetItem(testItemId, out WorldItem item))
                {
                    Debug.LogWarning($"[EquipmentTest] Không tìm thấy itemId '{testItemId}'.");
                    return;
                }

                if (!equipmentManager.TryEquip(item, out string errorCode, out string errorMessage))
                {
                    Debug.LogWarning($"[EquipmentTest] Equip thất bại — {errorCode}: {errorMessage}");
                }
            }
            else if (Keyboard.current.tKey.wasPressedThisFrame)
            {
                if (!equipmentManager.TryUnequipBySlotOrId(testItemId, out string errorCode, out string errorMessage))
                {
                    Debug.LogWarning($"[EquipmentTest] Unequip thất bại — {errorCode}: {errorMessage}");
                }
            }
        }
    }
}
