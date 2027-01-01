using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using NeverBeAlone.Environment;
using NeverBeAlone.Items;

namespace NeverBeAlone.Interaction
{
    /// <summary>
    /// Allows the player to click directly on a PlaceSurface (e.g. Surface_Table)
    /// to return a HeldByPlayer item back into the world (InWorld).
    /// Separate from DirectInteractionDetector so character hitbox detection stays untouched.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerSurfacePlaceController : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private ItemRegistry itemRegistry;
        [SerializeField, Min(1f)] private float maxRayDistance = 15f;
        [SerializeField] private LayerMask surfaceLayerMask = ~0;

        public event Action<WorldItem, PlaceSurface> OnPlayerPlacedItem;

        private void Awake()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }
        }

        private void Update()
        {
            if (Mouse.current == null || targetCamera == null || itemRegistry == null)
            {
                return;
            }

            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                TryPlaceHeldItemOnClickedSurface();
            }
        }

        private void TryPlaceHeldItemOnClickedSurface()
        {
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                return;
            }

            WorldItem heldItem = FindPlayerHeldItem();
            if (heldItem == null)
            {
                return;
            }

            // Avoid reacting to clicks inside the bottom-left SimpleChatUI overlay region.
            Vector2 pointerPos = Mouse.current.position.ReadValue();
            if (pointerPos.x <= Mathf.Min(572f, Screen.width - 12f) && pointerPos.y <= 210f)
            {
                return;
            }

            Ray ray = targetCamera.ScreenPointToRay(pointerPos);
            // Ignore trigger colliders so character hitboxes never block surface clicks.
            if (!Physics.Raycast(ray, out RaycastHit hit, maxRayDistance, surfaceLayerMask, QueryTriggerInteraction.Ignore))
            {
                return;
            }

            PlaceSurface surface = hit.collider.GetComponentInParent<PlaceSurface>();
            if (surface == null)
            {
                return;
            }

            heldItem.PlaceInWorld(surface.PlacePoint.position, surface.PlacePoint.rotation, surface.SurfaceId);
            Debug.Log($"[PlayerPlace] Người chơi đã đặt '{heldItem.ItemId}' lại lên '{surface.SurfaceId}'.");
            OnPlayerPlacedItem?.Invoke(heldItem, surface);
        }

        private WorldItem FindPlayerHeldItem()
        {
            foreach (string id in itemRegistry.GetAllItemIds())
            {
                if (itemRegistry.TryGetItem(id, out WorldItem item) && item.State == ItemState.HeldByPlayer)
                {
                    return item;
                }
            }

            return null;
        }
    }
}
