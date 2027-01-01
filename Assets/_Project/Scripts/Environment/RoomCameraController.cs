using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using NeverBeAlone.Character;

namespace NeverBeAlone.Environment
{
    /// <summary>
    /// Smooth MiSide-inspired camera controller supporting Right-Mouse orbit, Middle-Mouse pan,
    /// Scroll-Wheel zoom (close-up portrait to full-room view), room boundary clamping, and 1-click reset.
    /// Never conflicts with chat typing, UI scrolling, or the 3 existing debug tester hotkeys.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public class RoomCameraController : MonoBehaviour
    {
        [Header("Orbit & Pan Sensitivity")]
        [SerializeField, Min(0.02f)] private float orbitSensitivity = 0.22f;
        [SerializeField, Min(0.0005f)] private float panSensitivity = 0.0032f;
        [SerializeField, Min(0.05f)] private float zoomStepPerNotch = 0.28f;
        [SerializeField, Range(0.03f, 0.35f)] private float smoothTime = 0.10f;

        [Header("Zoom & Pitch Limits")]
        [SerializeField] private Vector2 distanceLimits = new Vector2(1.05f, 4.35f);
        [SerializeField] private Vector2 pitchLimits = new Vector2(-18f, 42f);

        [Header("Safe Room Bounds (6x6m Room Envelope)")]
        [SerializeField] private Vector3 roomMinBounds = new Vector3(-2.72f, 0.50f, -2.72f);
        [SerializeField] private Vector3 roomMaxBounds = new Vector3(2.72f, 2.65f, 3.85f);

        [Header("Character Focus Assist")]
        [SerializeField] private Transform characterTarget;
        [SerializeField] private float characterFocusHeightOffset = 1.22f;

        private Vector3 _defaultFocusPoint;
        private float _defaultYaw;
        private float _defaultPitch;
        private float _defaultDistance;

        private Vector3 _targetFocusPoint;
        private Vector3 _currentFocusPoint;
        private Vector3 _focusVelocity;

        private float _targetYaw;
        private float _targetPitch;
        private float _targetDistance;

        private float _currentYaw;
        private float _currentPitch;
        private float _currentDistance;

        private float _yawVelocity;
        private float _pitchVelocity;
        private float _distanceVelocity;

        private bool _isOrbitDragging;
        private bool _isPanDragging;

        private void Awake()
        {
            if (characterTarget == null)
            {
                CharacterExpressionController expr = FindAnyObjectByType<CharacterExpressionController>();
                if (expr != null)
                {
                    characterTarget = expr.transform;
                }
            }

            CaptureInitialPoseZeroJump();
        }

        private void LateUpdate()
        {
            HandleMouseInput();
            HandleKeyboardShortcut();
            ApplySmoothedCameraTransform();
        }

        /// <summary>
        /// Smoothly restores the camera back to the exact initial TestRoom framing.
        /// </summary>
        public void ResetView()
        {
            _targetFocusPoint = _defaultFocusPoint;
            _targetYaw = _defaultYaw;
            _targetPitch = _defaultPitch;
            _targetDistance = _defaultDistance;
        }

        /// <summary>
        /// Smoothly centers the camera orbit pivot onto Anna's current position for a portrait view.
        /// </summary>
        public void FocusOnCharacter(float preferredDistance = 1.85f)
        {
            if (characterTarget == null)
            {
                ResetView();
                return;
            }

            _targetFocusPoint = characterTarget.position + Vector3.up * characterFocusHeightOffset;
            _targetDistance = Mathf.Clamp(preferredDistance, distanceLimits.x, distanceLimits.y);
        }

        private void CaptureInitialPoseZeroJump()
        {
            float initialDist = 3.5f;
            if (characterTarget != null)
            {
                Vector3 charFocus = characterTarget.position + Vector3.up * characterFocusHeightOffset;
                float measured = Vector3.Distance(transform.position, charFocus);
                initialDist = Mathf.Clamp(measured, distanceLimits.x, distanceLimits.y);
            }

            Vector3 euler = transform.rotation.eulerAngles;
            _defaultYaw = euler.y;
            _defaultPitch = NormalizePitch(euler.x);
            _defaultDistance = initialDist;
            _defaultFocusPoint = transform.position + transform.forward * _defaultDistance;

            _targetYaw = _currentYaw = _defaultYaw;
            _targetPitch = _currentPitch = _defaultPitch;
            _targetDistance = _currentDistance = _defaultDistance;
            _targetFocusPoint = _currentFocusPoint = _defaultFocusPoint;
        }

        private void HandleMouseInput()
        {
            if (Mouse.current == null)
            {
                return;
            }

            bool pointerOverUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

            if (Mouse.current.rightButton.wasPressedThisFrame && !pointerOverUi)
            {
                _isOrbitDragging = true;
            }
            else if (Mouse.current.rightButton.wasReleasedThisFrame)
            {
                _isOrbitDragging = false;
            }

            if (Mouse.current.middleButton.wasPressedThisFrame && !pointerOverUi)
            {
                _isPanDragging = true;
            }
            else if (Mouse.current.middleButton.wasReleasedThisFrame)
            {
                _isPanDragging = false;
            }

            Vector2 delta = Mouse.current.delta.ReadValue();

            if (_isOrbitDragging && Mouse.current.rightButton.isPressed)
            {
                _targetYaw += delta.x * orbitSensitivity;
                _targetPitch = Mathf.Clamp(_targetPitch - delta.y * orbitSensitivity, pitchLimits.x, pitchLimits.y);
            }

            if (_isPanDragging && Mouse.current.middleButton.isPressed)
            {
                float distanceScale = Mathf.Lerp(0.5f, 1.35f, Mathf.InverseLerp(distanceLimits.x, distanceLimits.y, _currentDistance));
                Vector3 panOffset = (-transform.right * delta.x - transform.up * delta.y) * (panSensitivity * distanceScale);
                _targetFocusPoint = ClampToRoom(_targetFocusPoint + panOffset, 0.2f);
            }

            if (!pointerOverUi)
            {
                float scrollY = Mouse.current.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                {
                    float notches = Mathf.Clamp(scrollY / 120f, -3f, 3f);
                    if (Mathf.Abs(scrollY) < 20f)
                    {
                        notches = Mathf.Sign(scrollY);
                    }

                    _targetDistance = Mathf.Clamp(
                        _targetDistance - notches * zoomStepPerNotch,
                        distanceLimits.x,
                        distanceLimits.y);
                }
            }
        }

        private void HandleKeyboardShortcut()
        {
            if (Keyboard.current == null || IsTypingInUi())
            {
                return;
            }

            // F focuses on Anna; Home resets to default room camera framing (never touches 1/2/Space/E/Q/G/R/T).
            if (Keyboard.current.fKey.wasPressedThisFrame)
            {
                FocusOnCharacter(1.85f);
            }
            else if (Keyboard.current.homeKey.wasPressedThisFrame)
            {
                ResetView();
            }
        }

        private void ApplySmoothedCameraTransform()
        {
            _currentYaw = Mathf.SmoothDampAngle(_currentYaw, _targetYaw, ref _yawVelocity, smoothTime);
            _currentPitch = Mathf.SmoothDampAngle(_currentPitch, _targetPitch, ref _pitchVelocity, smoothTime);
            _currentDistance = Mathf.SmoothDamp(_currentDistance, _targetDistance, ref _distanceVelocity, smoothTime);
            _currentFocusPoint = Vector3.SmoothDamp(_currentFocusPoint, _targetFocusPoint, ref _focusVelocity, smoothTime);

            Quaternion rot = Quaternion.Euler(_currentPitch, _currentYaw, 0f);
            Vector3 desiredPos = _currentFocusPoint - (rot * Vector3.forward * _currentDistance);
            Vector3 clampedPos = ClampToRoom(desiredPos, 0f);

            transform.SetPositionAndRotation(clampedPos, rot);
        }

        private Vector3 ClampToRoom(Vector3 point, float margin)
        {
            return new Vector3(
                Mathf.Clamp(point.x, roomMinBounds.x + margin, roomMaxBounds.x - margin),
                Mathf.Clamp(point.y, roomMinBounds.y + margin, roomMaxBounds.y - margin),
                Mathf.Clamp(point.z, roomMinBounds.z + margin, roomMaxBounds.z - margin));
        }

        private static float NormalizePitch(float rawAngle)
        {
            while (rawAngle > 180f) rawAngle -= 360f;
            while (rawAngle < -180f) rawAngle += 360f;
            return rawAngle;
        }

        private static bool IsTypingInUi()
        {
            if (GUIUtility.keyboardControl != 0)
            {
                return true;
            }

            if (EventSystem.current == null || EventSystem.current.currentSelectedGameObject == null)
            {
                return false;
            }

            InputField input = EventSystem.current.currentSelectedGameObject.GetComponent<InputField>();
            return input != null && input.isFocused;
        }
    }
}
