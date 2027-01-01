using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.AI.Contracts;

namespace NeverBeAlone.Memory
{
    /// <summary>
    /// Manages the short-term JSON-formatted sliding conversation window within a strict character/token budget,
    /// and rolls evicted exchanges into a concise rolling summary stored in MemoryManager.
    /// </summary>
    [DisallowMultipleComponent]
    public class ConversationSessionStore : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private MemoryManager memoryManager;

        [Header("Sliding Window Budget (4B Context Tuning)")]
        [SerializeField, Range(2, 8)] private int maxSlidingTurns = 4;
        [SerializeField, Range(600, 3200)] private int maxWindowCharacters = 1600;
        [SerializeField, Range(120, 420)] private int maxSummaryCharacters = 260;

        private readonly List<DialogueTurnRecord> _turns = new List<DialogueTurnRecord>();
        private readonly List<string> _evictedDigestLines = new List<string>();

        public IReadOnlyList<DialogueTurnRecord> Turns => _turns;

        private void Awake()
        {
            if (memoryManager == null)
            {
                memoryManager = GetComponent<MemoryManager>();
            }
        }

        public void RecordExchange(
            string userText,
            string emotion,
            string reply,
            ActionCommand[] approvedActions,
            bool isProactive)
        {
            if (string.IsNullOrWhiteSpace(reply))
            {
                return;
            }

            DialogueTurnRecord record = new DialogueTurnRecord
            {
                userText = isProactive ? string.Empty : (userText != null ? userText.Trim() : string.Empty),
                emotion = string.IsNullOrWhiteSpace(emotion) ? "neutral" : emotion.Trim(),
                reply = reply.Trim(),
                toolCalls = approvedActions ?? Array.Empty<ActionCommand>(),
                isProactive = isProactive
            };

            _turns.Add(record);
            EnforceWindowBudget();
        }

        public void ClearSession()
        {
            _turns.Clear();
            _evictedDigestLines.Clear();
        }

        private void EnforceWindowBudget()
        {
            bool evictedAny = false;

            while (_turns.Count > maxSlidingTurns || CalculateTotalChars() > maxWindowCharacters)
            {
                if (_turns.Count <= 1)
                {
                    break;
                }

                DialogueTurnRecord oldest = _turns[0];
                _turns.RemoveAt(0);
                AppendToRollingDigest(oldest);
                evictedAny = true;
            }

            if (evictedAny && memoryManager != null)
            {
                memoryManager.SetRollingSessionSummary(BuildCompactSummaryString());
            }
        }

        private int CalculateTotalChars()
        {
            int sum = 0;
            for (int i = 0; i < _turns.Count; i++)
            {
                sum += _turns[i].EstimatedCharCost;
            }

            return sum;
        }

        private void AppendToRollingDigest(DialogueTurnRecord turn)
        {
            string snippet;
            if (!turn.isProactive && !string.IsNullOrWhiteSpace(turn.userText))
            {
                string u = Truncate(turn.userText, 48);
                string a = Truncate(turn.reply, 56);
                snippet = $"Anh nói \"{u}\" → Anna đáp \"{a}\"";
            }
            else
            {
                snippet = $"Anna chủ động nói \"{Truncate(turn.reply, 64)}\"";
            }

            if (turn.toolCalls != null && turn.toolCalls.Length > 0)
            {
                ActionCommand lastCmd = turn.toolCalls[turn.toolCalls.Length - 1];
                if (lastCmd != null && !string.IsNullOrWhiteSpace(lastCmd.functionName))
                {
                    snippet += $" ({lastCmd.functionName})";
                }
            }

            _evictedDigestLines.Add(snippet);
            while (_evictedDigestLines.Count > 3)
            {
                _evictedDigestLines.RemoveAt(0);
            }
        }

        private string BuildCompactSummaryString()
        {
            if (_evictedDigestLines.Count == 0)
            {
                return string.Empty;
            }

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < _evictedDigestLines.Count; i++)
            {
                if (i > 0) sb.Append("; ");
                sb.Append(_evictedDigestLines[i]);
            }

            string combined = sb.ToString();
            if (combined.Length > maxSummaryCharacters)
            {
                combined = "..." + combined.Substring(combined.Length - maxSummaryCharacters);
            }

            return combined;
        }

        private static string Truncate(string input, int maxLen)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                return string.Empty;
            }

            string clean = input.Trim().Replace("\r", " ").Replace("\n", " ");
            return clean.Length <= maxLen ? clean : clean.Substring(0, maxLen - 1).TrimEnd() + "…";
        }
    }
}
