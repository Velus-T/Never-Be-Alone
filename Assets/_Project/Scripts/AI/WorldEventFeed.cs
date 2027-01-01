using System;
using System.Collections.Generic;
using UnityEngine;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.Environment;
using NeverBeAlone.Interaction;
using NeverBeAlone.Items;

namespace NeverBeAlone.AI
{
    /// <summary>
    /// Maintains a short, expiring timeline of live physical events in the room (touches, actions, item returns)
    /// so the LLM perceives recent context with accurate relative timestamps and detects MiSide-style reactive cues.
    /// </summary>
    [DisallowMultipleComponent]
    public class WorldEventFeed : MonoBehaviour
    {
        [Header("Dependencies (Auto-resolved if empty)")]
        [SerializeField] private ActionExecutor actionExecutor;
        [SerializeField] private DirectInteractionDetector interactionDetector;
        [SerializeField] private PlayerSurfacePlaceController surfacePlaceController;

        [Header("Timeline Settings")]
        [SerializeField, Range(3, 12)] private int maxEvents = 6;
        [SerializeField, Min(30f)] private float eventExpirySeconds = 180f;
        [SerializeField, Min(3f)] private float touchStreakWindowSeconds = 14f;
        [SerializeField, Min(2)] private int headPatStreakThreshold = 3;

        private struct TimestampedEvent
        {
            public float time;
            public string description;
        }

        private readonly List<TimestampedEvent> _events = new List<TimestampedEvent>();
        private float _lastActivityTime;
        private float _lastHeadTouchTime = -999f;
        private int _consecutiveHeadTouches;

        public float SecondsSinceLastActivity => Mathf.Max(0f, Time.unscaledTime - _lastActivityTime);

        /// <summary>
        /// Emits a concise contextual cue when a notable physical interaction warrants an optional proactive remark.
        /// </summary>
        public event Action<string> OnProactiveCueSuggested;

        private void Awake()
        {
            _lastActivityTime = Time.unscaledTime;
            ResolveDependencies();
        }

        private void OnEnable()
        {
            ResolveDependencies();

            if (actionExecutor != null)
            {
                actionExecutor.OnActionCompleted += HandleActionCompleted;
            }

            if (interactionDetector != null)
            {
                interactionDetector.OnInteractionDetected += HandlePlayerTouch;
            }

            if (surfacePlaceController != null)
            {
                surfacePlaceController.OnPlayerPlacedItem += HandlePlayerPlacedItem;
            }
        }

        private void OnDisable()
        {
            if (actionExecutor != null)
            {
                actionExecutor.OnActionCompleted -= HandleActionCompleted;
            }

            if (interactionDetector != null)
            {
                interactionDetector.OnInteractionDetected -= HandlePlayerTouch;
            }

            if (surfacePlaceController != null)
            {
                surfacePlaceController.OnPlayerPlacedItem -= HandlePlayerPlacedItem;
            }
        }

        public void MarkDialogueActivity()
        {
            _lastActivityTime = Time.unscaledTime;
            _consecutiveHeadTouches = 0;
        }

        public void RecordCustomEvent(string description)
        {
            if (string.IsNullOrWhiteSpace(description))
            {
                return;
            }

            PruneExpired();
            _events.Add(new TimestampedEvent
            {
                time = Time.unscaledTime,
                description = description.Trim()
            });

            while (_events.Count > maxEvents)
            {
                _events.RemoveAt(0);
            }
        }

        public List<string> GetFormattedRecentEvents()
        {
            PruneExpired();
            List<string> result = new List<string>(_events.Count);
            float now = Time.unscaledTime;

            for (int i = 0; i < _events.Count; i++)
            {
                float age = Mathf.Max(0f, now - _events[i].time);
                result.Add($"[{FormatRelativeAge(age)}] {_events[i].description}");
            }

            return result;
        }

        private void HandleActionCompleted(ActionResult result)
        {
            if (result == null || result.status == ActionStatus.Cancelled.ToString())
            {
                return;
            }

            string line = result.status == ActionStatus.Completed.ToString()
                ? $"Anna hoàn thành {result.functionName}: {result.result}"
                : $"Anna thất bại khi {result.functionName} ({result.errorCode}): {result.message}";

            RecordCustomEvent(line);
        }

        private void HandlePlayerTouch(CharacterHitboxZone zone, PlayerInteractionEvent evt)
        {
            if (zone == null)
            {
                return;
            }

            _lastActivityTime = Time.unscaledTime;
            string gestureVi = evt.interactionType == "swipe" ? "vuốt/xoa" : "chạm nhẹ";
            string zoneVi = TranslateZone(zone.Zone);
            RecordCustomEvent($"Anh vừa {gestureVi} vào {zoneVi} của Anna.");

            if (zone.Zone == TouchZone.Head)
            {
                if (Time.unscaledTime - _lastHeadTouchTime <= touchStreakWindowSeconds)
                {
                    _consecutiveHeadTouches++;
                }
                else
                {
                    _consecutiveHeadTouches = 1;
                }

                _lastHeadTouchTime = Time.unscaledTime;

                if (_consecutiveHeadTouches >= headPatStreakThreshold)
                {
                    _consecutiveHeadTouches = 0;
                    OnProactiveCueSuggested?.Invoke("Anh vừa xoa đầu em nhiều lần liên tiếp rất âu yếm.");
                }
            }
            else
            {
                _consecutiveHeadTouches = 0;
            }
        }

        private void HandlePlayerPlacedItem(WorldItem item, PlaceSurface surface)
        {
            if (item == null || surface == null)
            {
                return;
            }

            _lastActivityTime = Time.unscaledTime;
            string line = $"Anh vừa đặt '{item.ItemId}' ({item.DisplayName}) lại lên '{surface.SurfaceId}'.";
            RecordCustomEvent(line);
            OnProactiveCueSuggested?.Invoke($"Anh vừa đặt '{item.DisplayName}' ({item.ItemId}) lại lên bàn '{surface.DisplayName}'.");
        }

        private void PruneExpired()
        {
            float cutoff = Time.unscaledTime - eventExpirySeconds;
            for (int i = _events.Count - 1; i >= 0; i--)
            {
                if (_events[i].time < cutoff)
                {
                    _events.RemoveAt(i);
                }
            }
        }

        private static string FormatRelativeAge(float seconds)
        {
            if (seconds < 6f) return "vừa xong";
            if (seconds < 60f) return $"{Mathf.RoundToInt(seconds)} giây trước";
            int mins = Mathf.Max(1, Mathf.RoundToInt(seconds / 60f));
            return $"{mins} phút trước";
        }

        private static string TranslateZone(TouchZone zone)
        {
            switch (zone)
            {
                case TouchZone.Head: return "đầu";
                case TouchZone.LeftShoulder: return "vai trái";
                case TouchZone.RightShoulder: return "vai phải";
                case TouchZone.LeftHand: return "tay trái";
                case TouchZone.RightHand: return "tay phải";
                default: return "người";
            }
        }

        private void ResolveDependencies()
        {
            if (actionExecutor == null) actionExecutor = GetComponent<ActionExecutor>();
            if (interactionDetector == null) interactionDetector = GetComponent<DirectInteractionDetector>();
            if (surfacePlaceController == null) surfacePlaceController = GetComponent<PlayerSurfacePlaceController>();
        }
    }
}
