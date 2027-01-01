using System;
using System.Text;
using NeverBeAlone.ActionSystem;

namespace NeverBeAlone.AI.Contracts
{
    public enum DialogueStimulusKind
    {
        PlayerChat,
        TouchStreak,
        ItemReturned,
        ActionOutcome,
        IdleCheckIn
    }

    public enum PhysicalIntentKind
    {
        PureDialogue,
        AmbiguousReference,
        ActionRequest
    }

    [Serializable]
    public struct DialogueStimulus
    {
        public DialogueStimulusKind kind;
        public string text;
        public bool isProactive;

        public static DialogueStimulus Player(string userMessage)
        {
            return new DialogueStimulus
            {
                kind = DialogueStimulusKind.PlayerChat,
                text = userMessage != null ? userMessage.Trim() : string.Empty,
                isProactive = false
            };
        }

        public static DialogueStimulus Proactive(DialogueStimulusKind stimulusKind, string cueDescription)
        {
            return new DialogueStimulus
            {
                kind = stimulusKind,
                text = cueDescription != null ? cueDescription.Trim() : string.Empty,
                isProactive = true
            };
        }
    }

    /// <summary>
    /// Raw DTO deserialized from Ollama's JSON output.
    /// Uses alphabetical causal field names (emotion -> reply -> toolCalls -> zMemoryNote -> zPlayerName)
    /// while retaining legacy fallback fields (actions, memoryNote, playerName) for full compatibility.
    /// </summary>
    [Serializable]
    public class CausalLlmPayload
    {
        public string emotion;
        public string reply;
        public ActionCommand[] toolCalls;
        public string zMemoryNote;
        public string zPlayerName;

        // Legacy fallback fields
        public ActionCommand[] actions;
        public string memoryNote;
        public string playerName;

        public ActionCommand[] GetEffectiveActions()
        {
            if (toolCalls != null && toolCalls.Length > 0)
            {
                return toolCalls;
            }

            return actions ?? Array.Empty<ActionCommand>();
        }

        public string GetEffectiveMemoryNote()
        {
            return !string.IsNullOrWhiteSpace(zMemoryNote) ? zMemoryNote : (memoryNote ?? string.Empty);
        }

        public string GetEffectivePlayerName()
        {
            return !string.IsNullOrWhiteSpace(zPlayerName) ? zPlayerName : (playerName ?? string.Empty);
        }
    }

    /// <summary>
    /// Validated, guardrail-approved decision ready for HUD, MemoryManager, and ActionExecutor.
    /// </summary>
    public class ValidatedDialogueDecision
    {
        public string reply = string.Empty;
        public string emotion = AiContractConstants.EmotionNeutral;
        public string memoryNote = string.Empty;
        public string playerName = string.Empty;
        public ActionCommand[] approvedActions = Array.Empty<ActionCommand>();
        public bool wasActionFiltered;
        public string filterReason = string.Empty;
        public bool wasPronounRepaired;
    }

    /// <summary>
    /// Single structured user/assistant exchange stored in short-term sliding memory.
    /// Assistant turns serialize back to compact causal JSON so prompt history matches output grammar 1:1.
    /// </summary>
    [Serializable]
    public class DialogueTurnRecord
    {
        public string userText;
        public string emotion;
        public string reply;
        public ActionCommand[] toolCalls;
        public bool isProactive;

        public int EstimatedCharCost =>
            (userText != null ? userText.Length : 0) +
            (reply != null ? reply.Length : 0) + 64;

        public string ToCompactAssistantJson()
        {
            StringBuilder sb = new StringBuilder(160);
            sb.Append("{\"emotion\":\"");
            sb.Append(AiContractConstants.EscapeJsonString(string.IsNullOrWhiteSpace(emotion) ? "neutral" : emotion));
            sb.Append("\",\"reply\":\"");
            sb.Append(AiContractConstants.EscapeJsonString(reply ?? string.Empty));
            sb.Append("\",\"toolCalls\":[");

            if (toolCalls != null && toolCalls.Length > 0)
            {
                bool first = true;
                for (int i = 0; i < toolCalls.Length; i++)
                {
                    ActionCommand cmd = toolCalls[i];
                    if (cmd == null || string.IsNullOrWhiteSpace(cmd.functionName))
                    {
                        continue;
                    }

                    if (!first) sb.Append(',');
                    first = false;

                    sb.Append("{\"functionName\":\"");
                    sb.Append(AiContractConstants.EscapeJsonString(cmd.functionName));
                    sb.Append('"');

                    if (!string.IsNullOrWhiteSpace(cmd.targetId))
                    {
                        sb.Append(",\"targetId\":\"");
                        sb.Append(AiContractConstants.EscapeJsonString(cmd.targetId));
                        sb.Append('"');
                    }

                    if (!string.IsNullOrWhiteSpace(cmd.itemId))
                    {
                        sb.Append(",\"itemId\":\"");
                        sb.Append(AiContractConstants.EscapeJsonString(cmd.itemId));
                        sb.Append('"');
                    }

                    if (!string.IsNullOrWhiteSpace(cmd.surfaceId))
                    {
                        sb.Append(",\"surfaceId\":\"");
                        sb.Append(AiContractConstants.EscapeJsonString(cmd.surfaceId));
                        sb.Append('"');
                    }

                    if (!string.IsNullOrWhiteSpace(cmd.slotOrItemId))
                    {
                        sb.Append(",\"slotOrItemId\":\"");
                        sb.Append(AiContractConstants.EscapeJsonString(cmd.slotOrItemId));
                        sb.Append('"');
                    }

                    sb.Append('}');
                }
            }

            sb.Append("],\"zMemoryNote\":\"\",\"zPlayerName\":\"\"}");
            return sb.ToString();
        }
    }
}
