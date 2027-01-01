using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.AI.Contracts;
using NeverBeAlone.Environment;
using NeverBeAlone.Equipment;
using NeverBeAlone.Items;
using NeverBeAlone.NPC;

namespace NeverBeAlone.AI.Validation
{
    /// <summary>
    /// Deterministic post-LLM guardrail pipeline:
    /// 1. Validates and repairs Vietnamese role pronouns ("em"/"anh") and vocative echo bugs.
    /// 2. Strips hallucinated physical actions when the player's turn was pure conversation.
    /// 3. Pre-validates ActionCommands against live registries, hand state, and HeldByPlayer locks.
    /// </summary>
    [DisallowMultipleComponent]
    public class DialogueOutputValidator : MonoBehaviour
    {
        [Header("Scene Dependencies (Auto-resolved if empty)")]
        [SerializeField] private ItemRegistry itemRegistry;
        [SerializeField] private TargetRegistry targetRegistry;
        [SerializeField] private ActionExecutor actionExecutor;
        [SerializeField] private NpcHandController handController;
        [SerializeField] private EquipmentManager equipmentManager;

        // Matches vocative echo bugs where a 4B model calls the male player "em ơi" or "bé ơi"
        private static readonly Regex VocativeEchoRegex = new Regex(
            @"\b(bé ơi|em ơi)\b(?=\s*[!.,?~…]*\s*$|\s*[!.,?~…])",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Matches sentence-initial first-person "Tôi " slip
        private static readonly Regex FirstPersonToiRegex = new Regex(
            @"(^|[.!?]\s+)Tôi\s+",
            RegexOptions.Compiled);

        // Matches imperative comfort phrases where a 4B model accidentally addresses the male player as "em"
        private static readonly Regex ListenerImperativeEmRegex = new Regex(
            @"(^|[,.;!?]\s+)([Ee]m)\s+(cứ thoải mái|cứ yên tâm|cứ nghỉ|đừng lo|đừng buồn|nghỉ ngơi đi|uống đi)",
            RegexOptions.Compiled);

        private void Awake()
        {
            ResolveDependencies();
        }

        public ValidatedDialogueDecision Validate(
            DialogueStimulus stimulus,
            CausalLlmPayload rawPayload,
            out bool suggestRetryForRoleDrift)
        {
            ResolveDependencies();
            suggestRetryForRoleDrift = false;

            ValidatedDialogueDecision result = new ValidatedDialogueDecision();
            if (rawPayload == null)
            {
                return result;
            }

            result.emotion = AiContractConstants.NormalizeEmotion(rawPayload.emotion);
            string rawReply = rawPayload.reply != null ? rawPayload.reply.Trim() : string.Empty;

            result.reply = SanitizeReplyPronouns(rawReply, stimulus.text, out bool repaired, out bool severeDrift);
            result.wasPronounRepaired = repaired;
            suggestRetryForRoleDrift = severeDrift;

            if (!stimulus.isProactive)
            {
                result.memoryNote = rawPayload.GetEffectiveMemoryNote().Trim();
                result.playerName = rawPayload.GetEffectivePlayerName().Trim();
            }

            ActionCommand[] candidateActions = rawPayload.GetEffectiveActions();
            if (candidateActions == null || candidateActions.Length == 0)
            {
                result.approvedActions = Array.Empty<ActionCommand>();
                return result;
            }

            PhysicalIntentKind intent = PhysicalIntentClassifier.Classify(
                stimulus,
                itemRegistry,
                targetRegistry,
                actionExecutor);

            // Gate 1: Pure conversation or proactive remarks must never execute hallucinated physical actions.
            if (intent == PhysicalIntentKind.PureDialogue)
            {
                result.approvedActions = Array.Empty<ActionCommand>();
                result.wasActionFiltered = true;
                result.filterReason = "Loại bỏ hành động ảo giác trong lượt trò chuyện thuần túy.";
                Debug.Log($"[DialogueGuard] {result.filterReason}");
                return result;
            }

            // Gate 2 & 3: World-state simulation & HeldByPlayer boundary protection.
            result.approvedActions = FilterAgainstWorldState(
                candidateActions,
                intent,
                ref result.reply,
                out bool anyFiltered,
                out string filterNote);

            result.wasActionFiltered = anyFiltered;
            result.filterReason = filterNote;
            return result;
        }

        /// <summary>
        /// Repairs common small-model Vietnamese pronoun slips and flags severe role inversion.
        /// </summary>
        public static string SanitizeReplyPronouns(
            string reply,
            string userText,
            out bool wasRepaired,
            out bool hasSevereRoleInversion)
        {
            wasRepaired = false;
            hasSevereRoleInversion = false;

            if (string.IsNullOrWhiteSpace(reply))
            {
                return string.Empty;
            }

            string cleaned = reply.Trim();

            // 1. Replace formal "Tôi " at sentence start with "Em "
            if (FirstPersonToiRegex.IsMatch(cleaned))
            {
                cleaned = FirstPersonToiRegex.Replace(cleaned, "$1Em ");
                wasRepaired = true;
            }

            // 2. Fix vocative echo (e.g. player says "... bé ơi", model echoes "... bé ơi!" or "Anh ... em ơi!")
            if (VocativeEchoRegex.IsMatch(cleaned))
            {
                cleaned = VocativeEchoRegex.Replace(cleaned, "anh ơi");
                wasRepaired = true;
            }

            // 2b. Fix listener-directed imperative phrases ("em cứ thoải mái nhé" -> "anh cứ thoải mái nhé")
            if (ListenerImperativeEmRegex.IsMatch(cleaned))
            {
                cleaned = ListenerImperativeEmRegex.Replace(cleaned, m =>
                {
                    string prefix = m.Groups[1].Value;
                    bool upper = char.IsUpper(m.Groups[2].Value[0]);
                    string replacementPronoun = upper ? "Anh" : "anh";
                    return $"{prefix}{replacementPronoun} {m.Groups[3].Value}";
                });
                wasRepaired = true;
            }

            // 3. Fix verbatim parroting of user's opening "Anh <adj> quá" when Anna accidentally speaks as "Anh"
            string lower = cleaned.ToLowerInvariant();
            if ((lower.StartsWith("anh sẽ ") || lower.StartsWith("anh đang ở đây với em") || lower.StartsWith("anh thương em")) &&
                !lower.Contains("em "))
            {
                hasSevereRoleInversion = true;
            }

            return cleaned;
        }

        private ActionCommand[] FilterAgainstWorldState(
            ActionCommand[] rawCommands,
            PhysicalIntentKind intent,
            ref string replyText,
            out bool anyFiltered,
            out string filterReason)
        {
            anyFiltered = false;
            filterReason = string.Empty;

            List<ActionCommand> valid = new List<ActionCommand>(rawCommands.Length);

            // Track simulated hand state across chained commands (e.g. pick_up -> give_to_player)
            string simulatedHeldItemId = handController != null && handController.IsHoldingItem
                ? handController.HeldItem.ItemId
                : null;

            string defaultSurfaceId = ResolveDefaultSurfaceId();

            for (int i = 0; i < rawCommands.Length; i++)
            {
                ActionCommand src = rawCommands[i];
                if (src == null || string.IsNullOrWhiteSpace(src.functionName))
                {
                    anyFiltered = true;
                    continue;
                }

                string fn = src.functionName.Trim().ToLowerInvariant();
                if (!AiContractConstants.IsAllowedFunction(fn))
                {
                    anyFiltered = true;
                    filterReason = $"Hàm '{fn}' ngoài whitelist.";
                    continue;
                }

                ActionCommand normalized = new ActionCommand(
                    src.actionId,
                    fn,
                    src.targetId != null ? src.targetId.Trim() : string.Empty,
                    src.itemId != null ? src.itemId.Trim() : string.Empty,
                    src.surfaceId != null ? src.surfaceId.Trim() : string.Empty,
                    src.slotOrItemId != null ? src.slotOrItemId.Trim() : string.Empty);

                switch (fn)
                {
                    case AiContractConstants.FnMoveTo:
                        if (string.IsNullOrWhiteSpace(normalized.targetId) ||
                            (targetRegistry != null && !targetRegistry.TryGetTarget(normalized.targetId, out _)))
                        {
                            anyFiltered = true;
                            filterReason = $"Loại bỏ move_to với targetId không tồn tại '{normalized.targetId}'.";
                            continue;
                        }
                        valid.Add(normalized);
                        break;

                    case AiContractConstants.FnPickUp:
                        // Repair small-model parameter slip (putting itemId inside targetId)
                        if (string.IsNullOrWhiteSpace(normalized.itemId) && !string.IsNullOrWhiteSpace(normalized.targetId))
                        {
                            normalized.itemId = normalized.targetId;
                        }

                        if (itemRegistry == null || !itemRegistry.TryGetItem(normalized.itemId, out WorldItem pickItem))
                        {
                            anyFiltered = true;
                            filterReason = $"Loại bỏ pick_up với itemId không tồn tại '{normalized.itemId}'.";
                            continue;
                        }

                        if (pickItem.State == ItemState.HeldByPlayer)
                        {
                            anyFiltered = true;
                            filterReason = $"Chặn tương tác với '{pickItem.ItemId}' đang HeldByPlayer.";
                            if (intent == PhysicalIntentKind.ActionRequest)
                            {
                                replyText = $"{pickItem.DisplayName} đang ở trên tay anh rồi mà, anh click lên mặt bàn đặt xuống trước giúp em nhé~";
                            }
                            // Abort rest of chain that depended on picking this item up
                            return valid.ToArray();
                        }

                        if (!string.IsNullOrEmpty(simulatedHeldItemId) &&
                            !string.Equals(simulatedHeldItemId, pickItem.ItemId, StringComparison.OrdinalIgnoreCase))
                        {
                            anyFiltered = true;
                            filterReason = $"Tay NPC đang bận cầm '{simulatedHeldItemId}'.";
                            return valid.ToArray();
                        }

                        simulatedHeldItemId = pickItem.ItemId;
                        valid.Add(normalized);
                        break;

                    case AiContractConstants.FnPutDown:
                        if (string.IsNullOrWhiteSpace(normalized.surfaceId))
                        {
                            normalized.surfaceId = !string.IsNullOrWhiteSpace(normalized.targetId)
                                ? normalized.targetId
                                : defaultSurfaceId;
                        }

                        if (string.IsNullOrEmpty(simulatedHeldItemId))
                        {
                            anyFiltered = true;
                            filterReason = "Loại bỏ put_down khi tay NPC đang trống.";
                            continue;
                        }

                        if (!IsValidSurface(normalized.surfaceId))
                        {
                            anyFiltered = true;
                            filterReason = $"Loại bỏ put_down với surfaceId không hợp lệ '{normalized.surfaceId}'.";
                            continue;
                        }

                        simulatedHeldItemId = null;
                        valid.Add(normalized);
                        break;

                    case AiContractConstants.FnGiveToPlayer:
                        if (string.IsNullOrEmpty(simulatedHeldItemId))
                        {
                            anyFiltered = true;
                            filterReason = "Loại bỏ give_to_player khi tay NPC chưa cầm đồ.";
                            continue;
                        }

                        if (string.IsNullOrWhiteSpace(normalized.itemId))
                        {
                            normalized.itemId = simulatedHeldItemId;
                        }

                        simulatedHeldItemId = null;
                        valid.Add(normalized);
                        break;

                    case AiContractConstants.FnEquipItem:
                        if (string.IsNullOrWhiteSpace(normalized.itemId) && !string.IsNullOrWhiteSpace(normalized.slotOrItemId))
                        {
                            normalized.itemId = normalized.slotOrItemId;
                        }

                        if (itemRegistry == null || !itemRegistry.TryGetItem(normalized.itemId, out WorldItem equipItem))
                        {
                            anyFiltered = true;
                            filterReason = $"Loại bỏ equip_item với itemId không tồn tại '{normalized.itemId}'.";
                            continue;
                        }

                        if (equipItem.State == ItemState.HeldByPlayer)
                        {
                            anyFiltered = true;
                            filterReason = $"Chặn equip_item với '{equipItem.ItemId}' đang HeldByPlayer.";
                            if (intent == PhysicalIntentKind.ActionRequest)
                            {
                                replyText = $"{equipItem.DisplayName} đang ở trên tay anh rồi, anh đặt xuống bàn để em lấy đội nhé~";
                            }
                            return valid.ToArray();
                        }

                        if (equipItem.ItemType == ItemType.Prop || equipItem.Slot == EquipmentSlot.None)
                        {
                            anyFiltered = true;
                            filterReason = $"'{equipItem.ItemId}' là Prop, không thể equip_item.";
                            continue;
                        }

                        if (equipItem.State == ItemState.Equipped)
                        {
                            anyFiltered = true;
                            filterReason = $"'{equipItem.ItemId}' đã được trang bị sẵn.";
                            continue;
                        }

                        if (string.Equals(simulatedHeldItemId, equipItem.ItemId, StringComparison.OrdinalIgnoreCase))
                        {
                            simulatedHeldItemId = null;
                        }

                        valid.Add(normalized);
                        break;

                    case AiContractConstants.FnUnequipItem:
                        if (string.IsNullOrWhiteSpace(normalized.slotOrItemId) && !string.IsNullOrWhiteSpace(normalized.itemId))
                        {
                            normalized.slotOrItemId = normalized.itemId;
                        }

                        if (!string.IsNullOrEmpty(simulatedHeldItemId))
                        {
                            anyFiltered = true;
                            filterReason = "Loại bỏ unequip_item vì tay NPC đang bận cầm đồ.";
                            continue;
                        }

                        if (!TryFindCurrentlyEquippedId(normalized.slotOrItemId, out string equippedItemId))
                        {
                            anyFiltered = true;
                            filterReason = $"Loại bỏ unequip_item vì '{normalized.slotOrItemId}' chưa được trang bị.";
                            continue;
                        }

                        simulatedHeldItemId = equippedItemId;
                        valid.Add(normalized);
                        break;
                }
            }

            return valid.ToArray();
        }

        private bool IsValidSurface(string surfaceId)
        {
            if (string.IsNullOrWhiteSpace(surfaceId) || actionExecutor == null)
            {
                return false;
            }

            foreach (string id in actionExecutor.GetAllSurfaceIds())
            {
                if (string.Equals(id, surfaceId, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private string ResolveDefaultSurfaceId()
        {
            if (actionExecutor != null)
            {
                foreach (string id in actionExecutor.GetAllSurfaceIds())
                {
                    return id;
                }
            }

            return "table_main";
        }

        private bool TryFindCurrentlyEquippedId(string slotOrItemId, out string equippedItemId)
        {
            equippedItemId = null;
            if (string.IsNullOrWhiteSpace(slotOrItemId) || itemRegistry == null)
            {
                return false;
            }

            if (itemRegistry.TryGetItem(slotOrItemId, out WorldItem byId) && byId.State == ItemState.Equipped)
            {
                equippedItemId = byId.ItemId;
                return true;
            }

            if (Enum.TryParse(slotOrItemId, true, out EquipmentSlot slot) &&
                equipmentManager != null &&
                equipmentManager.TryGetEquipped(slot, out WorldItem bySlot) &&
                bySlot != null)
            {
                equippedItemId = bySlot.ItemId;
                return true;
            }

            return false;
        }

        private void ResolveDependencies()
        {
            if (itemRegistry == null) itemRegistry = GetComponent<ItemRegistry>();
            if (targetRegistry == null) targetRegistry = GetComponent<TargetRegistry>();
            if (actionExecutor == null) actionExecutor = GetComponent<ActionExecutor>();
            if (handController == null) handController = FindAnyObjectByType<NpcHandController>();
            if (equipmentManager == null) equipmentManager = FindAnyObjectByType<EquipmentManager>();
        }
    }
}
