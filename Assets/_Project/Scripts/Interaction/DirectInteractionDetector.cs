using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace NeverBeAlone.Interaction
{
    /// <summary>
    /// Detects mouse tap and swipe gestures over CharacterHitboxZone trigger colliders
    /// using Unity Input System. Skips clicks over UI elements.
    /// </summary>
    [DisallowMultipleComponent]
    public class DirectInteractionDetector : MonoBehaviour
    {
        [Header("Detection Settings")]
        [SerializeField] private Camera targetCamera;
        [SerializeField, Min(1f)] private float maxRayDistance = 15f;
        [SerializeField, Min(5f)] private float swipeThresholdPixels = 35f;
        [SerializeField, Min(40f)] private float maxIntensityDistancePixels = 220f;
        [SerializeField] private LayerMask hitboxLayerMask = ~0;

        private CharacterHitboxZone _activeZone;
        private Vector2 _pressPosition;
        private float _totalDragPixels;
        private Vector2 _lastPosition;
        private bool _isTracking;

        public event Action<CharacterHitboxZone, PlayerInteractionEvent> OnInteractionDetected;

        private void Awake()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }
        }

        private void Update()
        {
            if (Mouse.current == null || targetCamera == null)
            {
                return;
            }

            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                BeginPointerCheck();
            }
            else if (_isTracking && Mouse.current.leftButton.isPressed)
            {
                UpdateDrag();
            }
            else if (_isTracking && Mouse.current.leftButton.wasReleasedThisFrame)
            {
                CompleteInteraction();
            }
        }

        private void BeginPointerCheck()
        {
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                return;
            }

            Vector2 pointerPos = Mouse.current.position.ReadValue();
            Ray ray = targetCamera.ScreenPointToRay(pointerPos);

            if (!Physics.Raycast(ray, out RaycastHit hit, maxRayDistance, hitboxLayerMask, QueryTriggerInteraction.Collide))
            {
                return;
            }

            CharacterHitboxZone hitbox = hit.collider.GetComponent<CharacterHitboxZone>();
            if (hitbox == null)
            {
                return;
            }

            _activeZone = hitbox;
            _pressPosition = pointerPos;
            _lastPosition = pointerPos;
            _totalDragPixels = 0f;
            _isTracking = true;
        }

        private void UpdateDrag()
        {
            Vector2 currentPos = Mouse.current.position.ReadValue();
            _totalDragPixels += Vector2.Distance(currentPos, _lastPosition);
            _lastPosition = currentPos;
        }

        private void CompleteInteraction()
        {
            _isTracking = false;
            if (_activeZone == null)
            {
                return;
            }

            float directDistance = Vector2.Distance(_lastPosition, _pressPosition);
            float gestureDistance = Mathf.Max(_totalDragPixels, directDistance);

            bool isSwipe = gestureDistance >= swipeThresholdPixels;
            InteractionType type = isSwipe ? InteractionType.Swipe : InteractionType.Tap;
            float intensity = isSwipe
                ? Mathf.Clamp(gestureDistance / maxIntensityDistancePixels, 0.4f, 1f)
                : 0.5f;

            PlayerInteractionEvent evt = new PlayerInteractionEvent(_activeZone.Zone, type, intensity);
            CharacterHitboxZone zone = _activeZone;
            _activeZone = null;

            Debug.Log($"[Interaction] {evt.ToJson()}");
            OnInteractionDetected?.Invoke(zone, evt);
        }
    }
}
