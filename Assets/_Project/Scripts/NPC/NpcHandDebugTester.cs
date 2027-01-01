using UnityEngine;
using UnityEngine.InputSystem;
using NeverBeAlone.Environment;
using NeverBeAlone.Items;

namespace NeverBeAlone.NPC
{
    /// <summary>
    /// Simple Play Mode test helper for PickUp (E), PutDown (Q), and GiveToPlayer (G)
    /// using Unity Input System. Safe to remove once ActionExecutor is connected.
    /// </summary>
    public class NpcHandDebugTester : MonoBehaviour
    {
        [SerializeField] private ItemRegistry itemRegistry;
        [SerializeField] private NpcHandController handController;
        [SerializeField] private PlaceSurface targetSurface;
        [SerializeField] private Transform playerReceiveAnchor;
        [SerializeField] private string testItemId = "cup_01";

        private void Update()
        {
            if (Keyboard.current == null || handController == null || itemRegistry == null)
            {
                return;
            }

            if (GUIUtility.keyboardControl != 0)
            {
                return;
            }

            if (Keyboard.current.eKey.wasPressedThisFrame)
            {
                TryPickUpTestItem();
            }
            else if (Keyboard.current.qKey.wasPressedThisFrame)
            {
                TryPutDownTestItem();
            }
            else if (Keyboard.current.gKey.wasPressedThisFrame)
            {
                TryGiveTestItem();
            }
        }

        private void TryPickUpTestItem()
        {
            if (!itemRegistry.TryGetItem(testItemId, out WorldItem item))
            {
                Debug.LogWarning($"[NpcHandTest] Không tìm thấy itemId '{testItemId}' trong ItemRegistry.");
                return;
            }

            if (!handController.TryPickUp(item, out string errorCode, out string errorMessage))
            {
                Debug.LogWarning($"[NpcHandTest] PickUp thất bại — {errorCode}: {errorMessage}");
            }
        }

        private void TryPutDownTestItem()
        {
            if (!handController.TryPutDown(targetSurface, out string errorCode, out string errorMessage))
            {
                Debug.LogWarning($"[NpcHandTest] PutDown thất bại — {errorCode}: {errorMessage}");
            }
        }

        private void TryGiveTestItem()
        {
            if (!handController.TryGiveToPlayer(playerReceiveAnchor, out string errorCode, out string errorMessage))
            {
                Debug.LogWarning($"[NpcHandTest] GiveToPlayer thất bại — {errorCode}: {errorMessage}");
            }
        }
    }
}
