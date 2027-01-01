using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeverBeAlone.Memory
{
    /// <summary>
    /// Serializable long-term memory and relationship snapshot persisted locally as JSON.
    /// Zero VRAM usage; backward-compatible with existing anna_memory.json files.
    /// </summary>
    [Serializable]
    public class MemoryData
    {
        public string playerName = string.Empty;
        public string lastSessionIso = string.Empty;
        [Range(0, 100)] public int affinity = 20;
        public string currentMood = "neutral";
        public int totalConversations;
        public int totalTouches;
        public List<string> preferences = new List<string>();
        public List<string> facts = new List<string>();
        public string recentSummary = string.Empty;

        public const int MaxPreferences = 8;
        public const int MaxFacts = 25;
        public const int MinAffinity = 0;
        public const int MaxAffinity = 100;

        public void ClampValues()
        {
            affinity = Mathf.Clamp(affinity, MinAffinity, MaxAffinity);
            totalConversations = Mathf.Max(0, totalConversations);
            totalTouches = Mathf.Max(0, totalTouches);

            if (preferences == null)
            {
                preferences = new List<string>();
            }

            if (facts == null)
            {
                facts = new List<string>();
            }

            if (string.IsNullOrWhiteSpace(currentMood))
            {
                currentMood = "neutral";
            }

            if (playerName == null)
            {
                playerName = string.Empty;
            }

            if (recentSummary == null)
            {
                recentSummary = string.Empty;
            }

            while (preferences.Count > MaxPreferences)
            {
                preferences.RemoveAt(0);
            }

            while (facts.Count > MaxFacts)
            {
                facts.RemoveAt(0);
            }
        }
    }
}
