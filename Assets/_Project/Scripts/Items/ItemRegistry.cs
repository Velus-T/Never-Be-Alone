using System.Collections.Generic;
using UnityEngine;

namespace NeverBeAlone.Items
{
    /// <summary>
    /// Scene-scoped registry mapping unique itemId values to live WorldItem instances.
    /// </summary>
    [DisallowMultipleComponent]
    public class ItemRegistry : MonoBehaviour
    {
        [SerializeField] private bool autoCollectInAwake = true;

        private readonly Dictionary<string, WorldItem> _items = new Dictionary<string, WorldItem>();

        private void Awake()
        {
            if (autoCollectInAwake)
            {
                RebuildRegistry();
            }
        }

        public void RebuildRegistry()
        {
            _items.Clear();
            WorldItem[] found = FindObjectsByType<WorldItem>(FindObjectsSortMode.None);
            foreach (WorldItem item in found)
            {
                Register(item);
            }
        }

        public bool Register(WorldItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.ItemId))
            {
                Debug.LogWarning("[ItemRegistry] Bỏ qua WorldItem null hoặc itemId rỗng.");
                return false;
            }

            if (_items.TryGetValue(item.ItemId, out WorldItem existing) && existing != item)
            {
                Debug.LogWarning($"[ItemRegistry] Trùng itemId '{item.ItemId}' giữa '{existing.name}' và '{item.name}'.");
                return false;
            }

            _items[item.ItemId] = item;
            return true;
        }

        public void Unregister(WorldItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.ItemId))
            {
                return;
            }

            if (_items.TryGetValue(item.ItemId, out WorldItem existing) && existing == item)
            {
                _items.Remove(item.ItemId);
            }
        }

        public bool TryGetItem(string itemId, out WorldItem item)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                item = null;
                return false;
            }

            return _items.TryGetValue(itemId, out item);
        }

        public IReadOnlyCollection<string> GetAllItemIds()
        {
            return _items.Keys;
        }
    }
}
