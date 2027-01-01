using System;
using System.Collections.Generic;
using System.Text;
using UniVRM10;

namespace NeverBeAlone.AI
{
    /// <summary>
    /// Single source of truth for LLM emotion tags, whitelisted MVP action names,
    /// and the causal Ollama JSON schema (emotion -> reply -> toolCalls -> zMemoryNote -> zPlayerName).
    /// Alphabetical key ordering ensures Ollama's Go JSON-schema compiler generates emotion and reply BEFORE toolCalls.
    /// </summary>
    public static class AiContractConstants
    {
        public const string EmotionNeutral = "neutral";
        public const string EmotionHappy = "happy";
        public const string EmotionRelaxed = "relaxed";
        public const string EmotionSurprised = "surprised";
        public const string EmotionSad = "sad";
        public const string EmotionAngry = "angry";

        public const string FnMoveTo = "move_to";
        public const string FnPickUp = "pick_up";
        public const string FnPutDown = "put_down";
        public const string FnGiveToPlayer = "give_to_player";
        public const string FnEquipItem = "equip_item";
        public const string FnUnequipItem = "unequip_item";

        public static readonly string[] ValidEmotions =
        {
            EmotionNeutral,
            EmotionHappy,
            EmotionRelaxed,
            EmotionSurprised,
            EmotionSad,
            EmotionAngry
        };

        public static readonly string[] AllowedFunctions =
        {
            FnMoveTo,
            FnPickUp,
            FnPutDown,
            FnGiveToPlayer,
            FnEquipItem,
            FnUnequipItem
        };

        private static readonly HashSet<string> AllowedFunctionSet = new HashSet<string>(
            AllowedFunctions,
            StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Causal alphabetical schema:
        /// 1. emotion (e) -> immediate pre-speech VRM expression
        /// 2. reply (r) -> live text streaming & speech synthesis
        /// 3. toolCalls (t) -> physical action array grounded in what Anna just said
        /// 4. zMemoryNote (z) -> optional durable player preference/fact
        /// 5. zPlayerName (z) -> optional extracted player name
        /// </summary>
        public const string DecisionJsonSchema =
            "{\"type\":\"object\",\"required\":[\"emotion\",\"reply\",\"toolCalls\"],\"properties\":{" +
            "\"emotion\":{\"type\":\"string\",\"enum\":[\"neutral\",\"happy\",\"relaxed\",\"surprised\",\"sad\",\"angry\"]}," +
            "\"reply\":{\"type\":\"string\",\"minLength\":1}," +
            "\"toolCalls\":{\"type\":\"array\",\"items\":{\"type\":\"object\",\"required\":[\"functionName\"],\"properties\":{" +
            "\"functionName\":{\"type\":\"string\",\"enum\":[\"move_to\",\"pick_up\",\"put_down\",\"give_to_player\",\"equip_item\",\"unequip_item\"]}," +
            "\"targetId\":{\"type\":\"string\"}," +
            "\"itemId\":{\"type\":\"string\"}," +
            "\"surfaceId\":{\"type\":\"string\"}," +
            "\"slotOrItemId\":{\"type\":\"string\"}" +
            "}}}," +
            "\"zMemoryNote\":{\"type\":\"string\"}," +
            "\"zPlayerName\":{\"type\":\"string\"}" +
            "}}";

        public static bool IsAllowedFunction(string functionName)
        {
            return !string.IsNullOrWhiteSpace(functionName) &&
                   AllowedFunctionSet.Contains(functionName.Trim());
        }

        public static string NormalizeEmotion(string rawEmotion)
        {
            if (!TryParseEmotionPreset(rawEmotion, out ExpressionPreset preset))
            {
                return EmotionNeutral;
            }

            switch (preset)
            {
                case ExpressionPreset.happy: return EmotionHappy;
                case ExpressionPreset.relaxed: return EmotionRelaxed;
                case ExpressionPreset.surprised: return EmotionSurprised;
                case ExpressionPreset.sad: return EmotionSad;
                case ExpressionPreset.angry: return EmotionAngry;
                default: return EmotionNeutral;
            }
        }

        public static bool TryParseEmotionPreset(string rawEmotion, out ExpressionPreset preset)
        {
            if (string.IsNullOrWhiteSpace(rawEmotion))
            {
                preset = ExpressionPreset.neutral;
                return false;
            }

            switch (rawEmotion.Trim().ToLowerInvariant())
            {
                case "neutral":
                case "normal":
                    preset = ExpressionPreset.neutral;
                    return true;
                case "happy":
                case "joy":
                case "smile":
                    preset = ExpressionPreset.happy;
                    return true;
                case "relaxed":
                case "calm":
                case "shy":
                    preset = ExpressionPreset.relaxed;
                    return true;
                case "surprised":
                case "surprise":
                    preset = ExpressionPreset.surprised;
                    return true;
                case "sad":
                case "sorrow":
                    preset = ExpressionPreset.sad;
                    return true;
                case "angry":
                case "mad":
                    preset = ExpressionPreset.angry;
                    return true;
                default:
                    preset = ExpressionPreset.neutral;
                    return false;
            }
        }

        public static string EscapeJsonString(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            StringBuilder sb = new StringBuilder(value.Length + 8);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32)
                        {
                            sb.Append(' ');
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }

            return sb.ToString();
        }
    }
}
