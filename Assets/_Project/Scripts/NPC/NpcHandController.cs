using UnityEngine;
using NeverBeAlone.Items;
using NeverBeAlone.Environment;

namespace NeverBeAlone.NPC
{
    /// <summary>
    /// Manages picking up, holding, putting down, and giving real WorldItem instances
    /// using the character's right-hand Humanoid bone.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public class NpcHandController : MonoBehaviour
    {
        [Header("Hand Setup")]
        [SerializeField] private Transform customHoldAnchor;
        [SerializeField] private Vector3 defaultHoldLocalPosition = new Vector3(0f, 0.06f, 0.02f);
        [SerializeField, Min(0.2f)] private float maxPickupRange = 1.05f;
        [SerializeField] private string holderId = "npc_anna";

        private Transform _holdAnchor;
        private WorldItem _heldItem;

        public WorldItem HeldItem => _heldItem;
        public bool IsHoldingItem => _heldItem != null;
        public Transform HoldAnchor => _holdAnchor;
        public float MaxPickupRange => maxPickupRange;

        private void Awake()
        {
            InitializeHoldAnchor();
        }

        public bool IsWithinReachXZ(Vector3 worldPosition, out float distance)
        {
            Vector2 npcPosXZ = new Vector2(transform.position.x, transform.position.z);
            Vector2 targetPosXZ = new Vector2(worldPosition.x, worldPosition.z);
            distance = Vector2.Distance(npcPosXZ, targetPosXZ);
            return distance <= maxPickupRange;
        }

        public bool TryPickUp(WorldItem item, out string errorCode, out string errorMessage)
        {
            if (item == null)
            {
                errorCode = "ITEM_NOT_FOUND";
                errorMessage = "Vật phẩm không tồn tại.";
                return false;
            }

            if (_heldItem != null)
            {
                errorCode = "HANDS_FULL";
                errorMessage = $"NPC đang cầm '{_heldItem.ItemId}'.";
                return false;
            }

            if (!item.CanBePickedUp)
            {
                errorCode = "ITEM_UNAVAILABLE";
                errorMessage = item.State == ItemState.HeldByPlayer
                    ? $"Vật phẩm '{item.ItemId}' đang ở tay người chơi, NPC không thể tự ý lấy."
                    : $"Vật phẩm '{item.ItemId}' không thể nhặt (trạng thái hiện tại: {item.State}).";
                return false;
            }

            if (!IsWithinReachXZ(item.transform.position, out float distance))
            {
                errorCode = "ITEM_OUT_OF_REACH";
                errorMessage = $"Vật phẩm '{item.ItemId}' nằm ngoài tầm với ({distance:F2}m > {maxPickupRange:F2}m).";
                return false;
            }

            EnsureHoldAnchor();
            item.SetHeldByNpc(_holdAnchor, holderId);
            _heldItem = item;

            errorCode = string.Empty;
            errorMessage = string.Empty;
            Debug.Log($"[NpcHand] Đã nhặt '{item.ItemId}'.");
            return true;
        }

        public bool TryPutDown(PlaceSurface surface, out string errorCode, out string errorMessage)
        {
            if (_heldItem == null)
            {
                errorCode = "NO_HELD_ITEM";
                errorMessage = "NPC hiện không cầm vật phẩm nào.";
                return false;
            }

            if (surface == null)
            {
                errorCode = "SURFACE_NOT_FOUND";
                errorMessage = "Bề mặt đặt đồ không tồn tại.";
                return false;
            }

            if (!IsWithinReachXZ(surface.PlacePoint.position, out float distance))
            {
                errorCode = "SURFACE_OUT_OF_REACH";
                errorMessage = $"Bề mặt '{surface.SurfaceId}' nằm ngoài tầm với ({distance:F2}m > {maxPickupRange:F2}m). Hãy move_to trước.";
                return false;
            }

            WorldItem item = _heldItem;
            _heldItem = null;

            item.PlaceInWorld(surface.PlacePoint.position, surface.PlacePoint.rotation, surface.SurfaceId);

            errorCode = string.Empty;
            errorMessage = string.Empty;
            Debug.Log($"[NpcHand] Đã đặt '{item.ItemId}' lên '{surface.SurfaceId}'.");
            return true;
        }

        public bool TryGiveToPlayer(Transform playerReceiveAnchor, out string errorCode, out string errorMessage, string expectedItemId = null)
        {
            if (_heldItem == null)
            {
                errorCode = "NO_HELD_ITEM";
                errorMessage = "NPC hiện không cầm vật phẩm nào.";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(expectedItemId) &&
                !string.Equals(_heldItem.ItemId, expectedItemId.Trim(), System.StringComparison.OrdinalIgnoreCase))
            {
                errorCode = "WRONG_HELD_ITEM";
                errorMessage = $"NPC đang cầm '{_heldItem.ItemId}', không phải '{expectedItemId}'.";
                return false;
            }

            WorldItem item = _heldItem;
            _heldItem = null;

            item.SetHeldByPlayer(playerReceiveAnchor, "player");

            errorCode = string.Empty;
            errorMessage = string.Empty;
            Debug.Log($"[NpcHand] Đã đưa '{item.ItemId}' cho người chơi.");
            return true;
        }

        /// <summary>
        /// Assigns an already-instantiated item directly into the NPC hand (used by soft-clothing unequip).
        /// </summary>
        public bool TryReceiveIntoHand(WorldItem item)
        {
            if (item == null || _heldItem != null)
            {
                return false;
            }

            EnsureHoldAnchor();
            item.SetHeldByNpc(_holdAnchor, holderId);
            _heldItem = item;
            return true;
        }

        /// <summary>
        /// Clears the hand reference without altering the item's transform or physics
        /// (used when EquipmentManager moves a held item directly to Equipped state).
        /// </summary>
        public void ReleaseHeldItemReference()
        {
            _heldItem = null;
        }

        private void EnsureHoldAnchor()
        {
            if (_holdAnchor == null)
            {
                InitializeHoldAnchor();
            }
        }

        private void InitializeHoldAnchor()
        {
            if (customHoldAnchor != null)
            {
                _holdAnchor = customHoldAnchor;
                return;
            }

            Animator animator = GetComponent<Animator>();
            Transform rightHand = animator != null && animator.isHuman
                ? animator.GetBoneTransform(HumanBodyBones.RightHand)
                : null;

            if (rightHand == null)
            {
                _holdAnchor = transform;
                return;
            }

            Transform existing = rightHand.Find("HoldAnchor_RightHand");
            if (existing != null)
            {
                _holdAnchor = existing;
                return;
            }

            GameObject anchorGo = new GameObject("HoldAnchor_RightHand");
            anchorGo.transform.SetParent(rightHand, false);
            anchorGo.transform.localPosition = defaultHoldLocalPosition;
            anchorGo.transform.localRotation = Quaternion.identity;
            _holdAnchor = anchorGo.transform;
        }
    }
}
