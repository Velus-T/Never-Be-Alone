using System;
using UnityEngine;

namespace NeverBeAlone.Interaction
{
    public enum InteractionType
    {
        Tap,
        Swipe
    }

    /// <summary>
    /// Structured event payload emitted when the player taps or swipes a character hitbox.
    /// Ready to be summarized or routed to the AI context manager in Phase 6.
    /// </summary>
    [Serializable]
    public struct PlayerInteractionEvent
    {
        public string eventType;
        public string targetZone;
        public string interactionType;
        public float intensity;

        public PlayerInteractionEvent(TouchZone zone, InteractionType type, float normalizedIntensity)
        {
            eventType = "player_touch";
            targetZone = zone.ToString().ToLowerInvariant();
            interactionType = type.ToString().ToLowerInvariant();
            intensity = Mathf.Clamp01(normalizedIntensity);
        }

        public string ToJson()
        {
            return JsonUtility.ToJson(this);
        }
    }
}
