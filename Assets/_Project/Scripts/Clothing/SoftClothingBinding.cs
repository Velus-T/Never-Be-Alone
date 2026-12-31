using System;
using UnityEngine;
using NeverBeAlone.Items;

namespace NeverBeAlone.Clothing
{
    /// <summary>
    /// Binds a soft-clothing itemId to its EquippedMesh on the character skeleton.
    /// The world-space representation remains owned by the matching WorldItem instance.
    /// </summary>
    [Serializable]
    public class SoftClothingBinding
    {
        [SerializeField] private string itemId;
        [SerializeField] private EquipmentSlot slot = EquipmentSlot.Outerwear;
        [SerializeField] private GameObject equippedMeshObject;

        public string ItemId => itemId;
        public EquipmentSlot Slot => slot;
        public GameObject EquippedMeshObject => equippedMeshObject;

        public void SetEquippedVisible(bool visible)
        {
            if (equippedMeshObject != null)
            {
                equippedMeshObject.SetActive(visible);
            }
        }
    }
}
