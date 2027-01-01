using System;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.AI.Contracts;
using NeverBeAlone.Environment;
using NeverBeAlone.Items;

namespace NeverBeAlone.AI.Validation
{
    /// <summary>
    /// Fast, zero-VRAM Vietnamese intent classifier that distinguishes pure conversation/emotional turns
    /// from physical room navigation or item-handling requests. Prevents 4B models from executing
    /// hallucinated actions during pure chat or intimate dialogue.
    /// </summary>
    public static class PhysicalIntentClassifier
    {
        private static readonly string[] ActionVerbs =
        {
            "đưa", "lấy", "cầm", "nhặt", "mang", "rót", "cho anh xin",
            "đặt", "để ", "bỏ ", "cất", "hạ ", "trả ",
            "đội", "mặc", "tháo", "cởi", "gỡ",
            "đi ", "ra bàn", "ra giữa", "lại đây", "tới ", "đến ", "về chỗ", "bước", "di chuyển",
            "move_to", "pick_up", "put_down", "give_to_player", "equip_item", "unequip_item"
        };

        private static readonly string[] RoomAndItemNouns =
        {
            "cốc", "ly ", "cái ly", "tách", "nước",
            "mũ", "nón", "phụ kiện",
            "bàn", "giữa phòng", "table_main", "room_center", "cup_01", "hat_01"
        };

        public static PhysicalIntentKind Classify(
            DialogueStimulus stimulus,
            ItemRegistry itemRegistry,
            TargetRegistry targetRegistry,
            ActionExecutor actionExecutor)
        {
            if (stimulus.isProactive || string.IsNullOrWhiteSpace(stimulus.text))
            {
                return PhysicalIntentKind.PureDialogue;
            }

            string padded = " " + stimulus.text.Trim().ToLowerInvariant() + " ";

            bool hasVerb = ContainsAny(padded, ActionVerbs);
            bool hasObjectOrPlace = ContainsAny(padded, RoomAndItemNouns) ||
                                    MatchesRegisteredEntities(padded, itemRegistry, targetRegistry, actionExecutor);

            if (hasVerb && hasObjectOrPlace)
            {
                return PhysicalIntentKind.ActionRequest;
            }

            // Short imperative movement commands like "đi ra kia", "lại đây với anh", "cất đi", "bỏ xuống"
            if (hasVerb && (padded.Contains(" xuống") || padded.Contains(" lên") || padded.Contains(" ra ") || padded.Contains(" lại ")))
            {
                return PhysicalIntentKind.ActionRequest;
            }

            if (hasObjectOrPlace)
            {
                return PhysicalIntentKind.AmbiguousReference;
            }

            return PhysicalIntentKind.PureDialogue;
        }

        private static bool ContainsAny(string paddedLower, string[] patterns)
        {
            for (int i = 0; i < patterns.Length; i++)
            {
                if (paddedLower.IndexOf(patterns[i], StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool MatchesRegisteredEntities(
            string paddedLower,
            ItemRegistry itemRegistry,
            TargetRegistry targetRegistry,
            ActionExecutor actionExecutor)
        {
            if (itemRegistry != null)
            {
                foreach (string id in itemRegistry.GetAllItemIds())
                {
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    if (paddedLower.IndexOf(id.ToLowerInvariant(), StringComparison.Ordinal) >= 0)
                    {
                        return true;
                    }

                    if (itemRegistry.TryGetItem(id, out WorldItem item) &&
                        !string.IsNullOrWhiteSpace(item.DisplayName) &&
                        paddedLower.IndexOf(item.DisplayName.ToLowerInvariant(), StringComparison.Ordinal) >= 0)
                    {
                        return true;
                    }
                }
            }

            if (targetRegistry != null)
            {
                foreach (string targetId in targetRegistry.GetAllTargetIds())
                {
                    if (!string.IsNullOrWhiteSpace(targetId) &&
                        paddedLower.IndexOf(targetId.ToLowerInvariant(), StringComparison.Ordinal) >= 0)
                    {
                        return true;
                    }
                }
            }

            if (actionExecutor != null)
            {
                foreach (string surfaceId in actionExecutor.GetAllSurfaceIds())
                {
                    if (!string.IsNullOrWhiteSpace(surfaceId) &&
                        paddedLower.IndexOf(surfaceId.ToLowerInvariant(), StringComparison.Ordinal) >= 0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
