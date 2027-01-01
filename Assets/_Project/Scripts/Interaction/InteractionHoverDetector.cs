using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using NeverBeAlone.Environment;
using NeverBeAlone.Items;

namespace NeverBeAlone.Interaction
{
    /// <summary>
    /// Lightweight cursor hover inspector (MiSide-style contextual interaction cues).
    /// Polls at 20 Hz without Physics allocations and emits clean Vietnamese hints when hovering
    /// Anna's hitboxes, world items, or placement surfaces while holding an item.
    /// </summary>
    [DisallowMultipleComponent]
    public class InteractionHoverDetector : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private ItemRegistry itemRegistry;
        [SerializeField, Min(1f)] private float maxRayDistance = 12f;
        [SerializeField, Range(0.02f, 0.2f)] private float pollIntervalSeconds = 0.05f;

        private float _nextPollTime;
        private string _currentHint = string.Empty;

        public string CurrentHint => _currentHint;
        public event Action<string> OnHoverHintChanged;

        private void Awake()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }

            if (itemRegistry == null)
            {
                itemRegistry = GetComponent<ItemRegistry>();
            }
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextPollTime)
            {
                return;
            }

            _nextPollTime = Time.unscaledTime + pollIntervalSeconds;
            string nextHint = ComputeHoverHint();
            if (!string.Equals(_currentHint, nextHint, StringComparison.Ordinal))
            {
                _currentHint = nextHint;
                OnHoverHintChanged?.Invoke(_currentHint);
            }
        }

        private string ComputeHoverHint()
        {
            if (Mouse.current == null || targetCamera == null)
            {
                return string.Empty;
            }

            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                return string.Empty;
            }

            Vector2 pointerPos = Mouse.current.position.ReadValue();
            if (pointerPos.x < 0f || pointerPos.y < 0f || pointerPos.x > Screen.width || pointerPos.y > Screen.height)
            {
                return string.Empty;
            }

            Ray ray = targetCamera.ScreenPointToRay(pointerPos);

            // 1. Check solid world objects first when player holds an item so surface placement hints are crystal clear.
            WorldItem playerHeld = FindPlayerHeldItem();
            if (playerHeld != null &&
                Physics.Raycast(ray, out RaycastHit solidHit, maxRayDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                PlaceSurface surface = solidHit.collider.GetComponentInParent<PlaceSurface>();
                if (surface != null)
                {
                    return $"Click trái: Đặt {playerHeld.DisplayName} lại lên {surface.DisplayName}";
                }
            }

            // 2. Check character trigger hitboxes.
            if (Physics.Raycast(ray, out RaycastHit triggerHit, maxRayDistance, ~0, QueryTriggerInteraction.Collide))
            {
                CharacterHitboxZone hitbox = triggerHit.collider.GetComponent<CharacterHitboxZone>();
                if (hitbox != null)
                {
                    return FormatHitboxHint(hitbox.Zone);
                }
            }

            // 3. Check in-world items on surfaces.
            if (Physics.Raycast(ray, out RaycastHit worldHit, maxRayDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                WorldItem item = worldHit.collider.GetComponentInParent<WorldItem>();
                if (item != null && item.State == ItemState.InWorld)
                {
                    return $"{item.DisplayName} ({item.ConditionStatus}) • Nhắn Anna lấy giúp";
                }
            }

            return string.Empty;
        }

        private WorldItem FindPlayerHeldItem()
        {
            if (itemRegistry == null)
            {
                return null;
            }

            foreach (string id in itemRegistry.GetAllItemIds())
            {
                if (itemRegistry.TryGetItem(id, out WorldItem item) && item.State == ItemState.HeldByPlayer)
                {
                    return item;
                }
            }

            return null;
        }

        private static string FormatHitboxHint(TouchZone zone)
        {
            switch (zone)
            {
                case TouchZone.Head:
                    return "Chạm hoặc giữ kéo chuột trái để xoa đầu Anna";
                case TouchZone.LeftHand:
                case TouchZone.RightHand:
                    return "Chạm / nắm tay Anna";
                case TouchZone.LeftShoulder:
                case TouchZone.RightShoulder:
                    return "Chạm nhẹ vai Anna";
                default:
                    return "Tương tác với Anna";
            }
        }
    }
}
