using UnityEngine;

namespace NeverBeAlone.Items
{
    public enum ItemType
    {
        Prop,
        HardAccessory,
        SoftClothing
    }

    public enum EquipmentSlot
    {
        None,
        Head,
        Eyes,
        Ears,
        HairAccessory,
        Outerwear,
        Dress,
        Skirt,
        Shoes
    }

    public enum ItemState
    {
        InWorld,
        HeldByNpc,
        HeldByPlayer,
        Equipped
    }

    /// <summary>
    /// Static metadata definition for a real-world item, accessory, or clothing piece.
    /// Reusable across scenes without hardcoding item data inside NPC scripts.
    /// </summary>
    [CreateAssetMenu(fileName = "ItemDefinition", menuName = "Never Be Alone/Item Definition")]
    public class ItemDefinition : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private string itemId = "item_id";
        [SerializeField] private string displayName = "New Item";
        [SerializeField] private ItemType itemType = ItemType.Prop;
        [SerializeField] private EquipmentSlot equipmentSlot = EquipmentSlot.None;

        [Header("References")]
        [SerializeField] private GameObject worldPrefab;

        [Header("Equipment Offset (Hard Accessories)")]
        [SerializeField] private Vector3 equippedLocalPosition;
        [SerializeField] private Vector3 equippedLocalEulerAngles;

        [Header("AI Metadata (Optional)")]
        [TextArea(1, 3)]
        [SerializeField] private string appearance = string.Empty;
        [TextArea(1, 3)]
        [SerializeField] private string functionDescription = string.Empty;
        [SerializeField] private string defaultConditionStatus = "bình thường";
        [SerializeField, Range(0f, 1f)] private float defaultConditionLevel = 1f;

        public string ItemId => itemId;
        public string DisplayName => displayName;
        public ItemType Type => itemType;
        public EquipmentSlot Slot => equipmentSlot;
        public GameObject WorldPrefab => worldPrefab;
        public Vector3 EquippedLocalPosition => equippedLocalPosition;
        public Vector3 EquippedLocalEulerAngles => equippedLocalEulerAngles;
        public string Appearance => appearance;
        public string FunctionDescription => functionDescription;
        public string DefaultConditionStatus => defaultConditionStatus;
        public float DefaultConditionLevel => defaultConditionLevel;
    }
}
