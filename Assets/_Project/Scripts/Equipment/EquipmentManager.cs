using System;
using System.Collections.Generic;
using UnityEngine;
using NeverBeAlone.Clothing;
using NeverBeAlone.Items;
using NeverBeAlone.NPC;

namespace NeverBeAlone.Equipment
{
    /// <summary>
    /// Manages equipping and unequipping both hard accessories (single WorldItem moved to bone)
    /// and soft clothing (WorldItem toggled against an EquippedMesh bound by itemId).
    /// Prevents slot conflicts, item loss, and duplicate itemIds.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public class EquipmentManager : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private NpcHandController handController;
        [SerializeField] private string holderId = "npc_anna";

        [Header("Soft Clothing Bindings")]
        [SerializeField] private List<SoftClothingBinding> softClothingBindings = new List<SoftClothingBinding>();

        private Animator _animator;
        private readonly Dictionary<EquipmentSlot, WorldItem> _equippedBySlot = new Dictionary<EquipmentSlot, WorldItem>();
        private readonly Dictionary<string, SoftClothingBinding> _bindingByItemId = new Dictionary<string, SoftClothingBinding>();

        public event Action<WorldItem> OnItemEquipped;
        public event Action<WorldItem> OnItemUnequipped;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            if (handController == null)
            {
                handController = GetComponent<NpcHandController>();
            }

            RebuildBindingIndex();
        }

        public void RebuildBindingIndex()
        {
            _bindingByItemId.Clear();
            foreach (SoftClothingBinding binding in softClothingBindings)
            {
                if (binding == null || string.IsNullOrWhiteSpace(binding.ItemId))
                {
                    continue;
                }

                if (_bindingByItemId.ContainsKey(binding.ItemId))
                {
                    Debug.LogWarning($"[EquipmentManager] Trùng SoftClothingBinding cho itemId '{binding.ItemId}'.");
                    continue;
                }

                _bindingByItemId[binding.ItemId] = binding;
            }
        }

        public bool IsSlotOccupied(EquipmentSlot slot)
        {
            return _equippedBySlot.ContainsKey(slot);
        }

        public bool TryGetEquipped(EquipmentSlot slot, out WorldItem item)
        {
            return _equippedBySlot.TryGetValue(slot, out item);
        }

        public bool TryEquip(WorldItem item, out string errorCode, out string errorMessage)
        {
            if (item == null)
            {
                errorCode = "ITEM_NOT_FOUND";
                errorMessage = "Vật phẩm không tồn tại.";
                return false;
            }

            if (item.ItemType == ItemType.Prop || item.Slot == EquipmentSlot.None)
            {
                errorCode = "ITEM_NOT_EQUIPPABLE";
                errorMessage = $"Vật phẩm '{item.ItemId}' không thể trang bị.";
                return false;
            }

            if (item.State == ItemState.Equipped)
            {
                errorCode = "ITEM_ALREADY_EQUIPPED";
                errorMessage = $"Vật phẩm '{item.ItemId}' đang được trang bị rồi.";
                return false;
            }

            if (item.State != ItemState.InWorld && item.State != ItemState.HeldByNpc)
            {
                errorCode = "ITEM_UNAVAILABLE";
                errorMessage = item.State == ItemState.HeldByPlayer
                    ? $"Vật phẩm '{item.ItemId}' đang ở tay người chơi, NPC không thể tự ý trang bị."
                    : $"Vật phẩm '{item.ItemId}' không sẵn sàng để trang bị (trạng thái: {item.State}).";
                return false;
            }

            if (item.State == ItemState.InWorld &&
                handController != null &&
                !handController.IsWithinReachXZ(item.transform.position, out float distance))
            {
                errorCode = "ITEM_OUT_OF_REACH";
                errorMessage = $"Vật phẩm '{item.ItemId}' nằm ngoài tầm với ({distance:F2}m > {handController.MaxPickupRange:F2}m). Hãy move_to trước.";
                return false;
            }

            if (_equippedBySlot.TryGetValue(item.Slot, out WorldItem existing))
            {
                errorCode = "SLOT_OCCUPIED";
                errorMessage = $"Slot '{item.Slot}' đang có vật phẩm '{existing.ItemId}'.";
                return false;
            }

            if (item.ItemType == ItemType.HardAccessory)
            {
                return EquipHardAccessory(item, out errorCode, out errorMessage);
            }

            return EquipSoftClothing(item, out errorCode, out errorMessage);
        }

        public bool TryUnequipBySlotOrId(string slotOrItemId, out string errorCode, out string errorMessage)
        {
            if (string.IsNullOrWhiteSpace(slotOrItemId))
            {
                errorCode = "INVALID_ARGUMENT";
                errorMessage = "Thiếu slot hoặc itemId cần tháo.";
                return false;
            }

            if (handController == null)
            {
                errorCode = "HAND_CONTROLLER_MISSING";
                errorMessage = "Chưa gắn NpcHandController cho EquipmentManager.";
                return false;
            }

            if (handController.IsHoldingItem)
            {
                errorCode = "HANDS_FULL";
                errorMessage = $"Tay NPC đang bận cầm '{handController.HeldItem.ItemId}', không thể tháo đồ.";
                return false;
            }

            if (!TryResolveEquippedItem(slotOrItemId, out EquipmentSlot slot, out WorldItem item))
            {
                errorCode = "ITEM_NOT_EQUIPPED";
                errorMessage = $"Không tìm thấy vật phẩm đang trang bị cho '{slotOrItemId}'.";
                return false;
            }

            if (item.ItemType == ItemType.SoftClothing)
            {
                if (_bindingByItemId.TryGetValue(item.ItemId, out SoftClothingBinding binding))
                {
                    binding.SetEquippedVisible(false);
                }

                // Re-enable the exact same world representation before transferring to hand.
                item.gameObject.SetActive(true);
            }

            _equippedBySlot.Remove(slot);

            if (!handController.TryReceiveIntoHand(item))
            {
                // Roll back state cleanly if hand transfer unexpectedly fails.
                _equippedBySlot[slot] = item;
                if (item.ItemType == ItemType.SoftClothing && _bindingByItemId.TryGetValue(item.ItemId, out SoftClothingBinding rollbackBinding))
                {
                    rollbackBinding.SetEquippedVisible(true);
                    item.gameObject.SetActive(false);
                }

                errorCode = "HAND_TRANSFER_FAILED";
                errorMessage = $"Không thể chuyển '{item.ItemId}' sang tay NPC.";
                return false;
            }

            errorCode = string.Empty;
            errorMessage = string.Empty;
            Debug.Log($"[EquipmentManager] Đã tháo '{item.ItemId}' (slot: {slot}) vào tay NPC.");
            OnItemUnequipped?.Invoke(item);
            return true;
        }

        private bool EquipHardAccessory(WorldItem item, out string errorCode, out string errorMessage)
        {
            Transform targetBone = ResolveBoneForSlot(item.Slot);
            if (targetBone == null)
            {
                errorCode = "BONE_NOT_FOUND";
                errorMessage = $"Không tìm thấy xương phù hợp cho slot '{item.Slot}'.";
                return false;
            }

            ReleaseFromHandIfHeld(item);

            Vector3 localPos = item.Definition != null ? item.Definition.EquippedLocalPosition : Vector3.zero;
            Vector3 localEuler = item.Definition != null ? item.Definition.EquippedLocalEulerAngles : Vector3.zero;
            item.SetEquipped(targetBone, localPos, localEuler, holderId);

            _equippedBySlot[item.Slot] = item;
            errorCode = string.Empty;
            errorMessage = string.Empty;
            Debug.Log($"[EquipmentManager] Đã trang bị phụ kiện cứng '{item.ItemId}' vào slot '{item.Slot}'.");
            OnItemEquipped?.Invoke(item);
            return true;
        }

        private bool EquipSoftClothing(WorldItem item, out string errorCode, out string errorMessage)
        {
            if (!_bindingByItemId.TryGetValue(item.ItemId, out SoftClothingBinding binding) || binding.EquippedMeshObject == null)
            {
                errorCode = "CLOTHING_BINDING_MISSING";
                errorMessage = $"Chưa cấu hình EquippedMesh cho trang phục mềm '{item.ItemId}'.";
                return false;
            }

            ReleaseFromHandIfHeld(item);

            // Preserve the single WorldItem instance (inactive) while displaying EquippedMesh on the skeleton.
            item.SetEquipped(transform, Vector3.zero, Vector3.zero, holderId);
            item.gameObject.SetActive(false);
            binding.SetEquippedVisible(true);

            _equippedBySlot[item.Slot] = item;
            errorCode = string.Empty;
            errorMessage = string.Empty;
            Debug.Log($"[EquipmentManager] Đã mặc trang phục '{item.ItemId}' vào slot '{item.Slot}'.");
            OnItemEquipped?.Invoke(item);
            return true;
        }

        private void ReleaseFromHandIfHeld(WorldItem item)
        {
            if (handController != null && handController.HeldItem == item)
            {
                handController.ReleaseHeldItemReference();
            }
        }

        private bool TryResolveEquippedItem(string slotOrItemId, out EquipmentSlot matchedSlot, out WorldItem matchedItem)
        {
            foreach (KeyValuePair<EquipmentSlot, WorldItem> pair in _equippedBySlot)
            {
                if (string.Equals(pair.Value.ItemId, slotOrItemId, StringComparison.OrdinalIgnoreCase))
                {
                    matchedSlot = pair.Key;
                    matchedItem = pair.Value;
                    return true;
                }
            }

            if (Enum.TryParse(slotOrItemId, true, out EquipmentSlot parsedSlot) &&
                _equippedBySlot.TryGetValue(parsedSlot, out WorldItem slotItem))
            {
                matchedSlot = parsedSlot;
                matchedItem = slotItem;
                return true;
            }

            matchedSlot = EquipmentSlot.None;
            matchedItem = null;
            return false;
        }

        private Transform ResolveBoneForSlot(EquipmentSlot slot)
        {
            if (_animator == null || !_animator.isHuman)
            {
                return null;
            }

            switch (slot)
            {
                case EquipmentSlot.Head:
                case EquipmentSlot.Eyes:
                case EquipmentSlot.Ears:
                case EquipmentSlot.HairAccessory:
                    return _animator.GetBoneTransform(HumanBodyBones.Head);
                case EquipmentSlot.Outerwear:
                case EquipmentSlot.Dress:
                    return _animator.GetBoneTransform(HumanBodyBones.UpperChest)
                           ?? _animator.GetBoneTransform(HumanBodyBones.Chest);
                case EquipmentSlot.Skirt:
                    return _animator.GetBoneTransform(HumanBodyBones.Hips);
                default:
                    return _animator.GetBoneTransform(HumanBodyBones.Head);
            }
        }
    }
}
