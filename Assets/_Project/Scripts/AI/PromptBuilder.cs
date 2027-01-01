using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.AI.Contracts;
using NeverBeAlone.Environment;
using NeverBeAlone.Items;
using NeverBeAlone.Memory;
using NeverBeAlone.NPC;

namespace NeverBeAlone.AI
{
    /// <summary>
    /// Token-budgeted prompt and message assembler optimized for 4B local models on 4 GB VRAM.
    /// Produces causal JSON few-shot priming, state-aware dynamic examples (hiding impossible HeldByPlayer examples),
    /// scored hybrid memory retrieval, and 100% JSON-consistent sliding conversation history.
    /// </summary>
    public class PromptBuilder : MonoBehaviour
    {
        private const string WarmProactivePersona =
            "Bạn là Anna, người bạn nữ đồng hành dịu dàng, tinh tế và luôn quan tâm đến anh. Xưng \"em\" gọi \"anh\", nói chuyện ngắn gọn, ấm áp, tự nhiên bằng tiếng Việt chuẩn xác.";

        [SerializeField] private TargetRegistry targetRegistry;
        [SerializeField] private ItemRegistry itemRegistry;
        [SerializeField] private ActionExecutor actionExecutor;
        [SerializeField] private NpcHandController handController;
        [SerializeField] private NpcMovementController movementController;
        [SerializeField] private MemoryManager memoryManager;
        [SerializeField] private WorldEventFeed eventFeed;

        [Header("Token Budget (4B Context Guard)")]
        [SerializeField, Range(1800, 6000)] private int maxSystemPromptCharacters = 3600;

        [Header("Persona (Public Default + Optional Local Override)")]
        [SerializeField] private string localPersonaFileName = "anna_persona.local.txt";

        [TextArea(2, 5)]
        [SerializeField] private string characterPersona =
            "Bạn là Anna, người bạn nữ đồng hành dịu dàng, tinh tế và luôn quan tâm đến anh. Xưng \"em\" gọi \"anh\", nói chuyện ngắn gọn, ấm áp, tự nhiên bằng tiếng Việt chuẩn xác.";

        private string _cachedLocalPersona;
        private DateTime _cachedLocalPersonaWriteUtc = DateTime.MinValue;

        private void Awake()
        {
            ResolveDependencies();
        }

        /// <summary>
        /// Assembles the complete Ollama message array: System Prompt + JSON Pronoun Priming + JSON Sliding History + Current Turn.
        /// </summary>
        public LocalLlmClient.OllamaMessageDto[] BuildChatMessages(
            DialogueStimulus stimulus,
            IReadOnlyList<DialogueTurnRecord> slidingTurns,
            bool enablePronounPriming)
        {
            ResolveDependencies();

            string systemPrompt = BuildSystemPrompt(
                fallbackActionSummary: string.Empty,
                fallbackTouchSummary: string.Empty,
                isProactive: stimulus.isProactive,
                currentUserText: stimulus.text);

            List<LocalLlmClient.OllamaMessageDto> messages = new List<LocalLlmClient.OllamaMessageDto>(12)
            {
                new LocalLlmClient.OllamaMessageDto { role = "system", content = systemPrompt }
            };

            if (enablePronounPriming)
            {
                string knownName = memoryManager != null && memoryManager.Data != null && !string.IsNullOrWhiteSpace(memoryManager.Data.playerName)
                    ? " " + memoryManager.Data.playerName
                    : string.Empty;

                string primingReply = $"Chào anh{knownName}! Em đang ở đây với anh nè.";
                string primingJson =
                    "{\"emotion\":\"happy\",\"reply\":\"" +
                    AiContractConstants.EscapeJsonString(primingReply) +
                    "\",\"toolCalls\":[],\"zMemoryNote\":\"\",\"zPlayerName\":\"\"}";

                messages.Add(new LocalLlmClient.OllamaMessageDto { role = "user", content = "Chào em" });
                messages.Add(new LocalLlmClient.OllamaMessageDto { role = "assistant", content = primingJson });
            }

            if (slidingTurns != null && slidingTurns.Count > 0)
            {
                int startIdx = stimulus.isProactive ? Mathf.Max(0, slidingTurns.Count - 2) : 0;
                for (int i = startIdx; i < slidingTurns.Count; i++)
                {
                    DialogueTurnRecord turn = slidingTurns[i];
                    if (turn == null || string.IsNullOrWhiteSpace(turn.reply))
                    {
                        continue;
                    }

                    // Keep unprompted proactive remarks clean from prior explicit turns
                    if (stimulus.isProactive &&
                        (MemoryManager.ContainsExplicitAdultKeywords(turn.userText) ||
                         MemoryManager.ContainsExplicitAdultKeywords(turn.reply)))
                    {
                        continue;
                    }

                    if (!turn.isProactive && !string.IsNullOrWhiteSpace(turn.userText))
                    {
                        messages.Add(new LocalLlmClient.OllamaMessageDto
                        {
                            role = "user",
                            content = turn.userText
                        });
                    }

                    messages.Add(new LocalLlmClient.OllamaMessageDto
                    {
                        role = "assistant",
                        content = turn.ToCompactAssistantJson()
                    });
                }
            }

            string finalUserContent = stimulus.isProactive
                ? BuildProactiveUserCue(stimulus.text)
                : stimulus.text;

            messages.Add(new LocalLlmClient.OllamaMessageDto
            {
                role = "user",
                content = finalUserContent
            });

            return messages.ToArray();
        }

        public string BuildSystemPrompt(
            string fallbackActionSummary = "",
            string fallbackTouchSummary = "",
            bool isProactive = false,
            string currentUserText = "")
        {
            ResolveDependencies();

            StringBuilder sb = new StringBuilder(2400);
            sb.AppendLine(isProactive ? WarmProactivePersona : ResolveActivePersona());
            sb.AppendLine("QUY TẮC XƯNG HÔ & NHẬP VAI BẮT BUỘC:");
            sb.AppendLine("- Em là Anna (nữ, luôn tự xưng \"em\"); người chơi là nam (luôn gọi là \"anh\", tuyệt đối KHÔNG gọi anh là \"em ơi\" hay \"bé ơi\", KHÔNG nhại lại câu cảm thán của anh).");
            sb.AppendLine($"- Thời gian hiện tại: {GetCurrentTimeOfDayDescription()}.");
            if (!isProactive)
            {
                sb.AppendLine("- Phản hồi đúng sắc thái câu anh vừa nói: ấm áp, dịu dàng, tự nhiên và tôn trọng ngữ cảnh sinh hoạt hiện tại.");
            }
            sb.AppendLine();

            AppendMemoryBlock(sb, currentUserText, excludeExplicitAdult: isProactive);

            sb.AppendLine("ĐỊNH DẠNG ĐẦU RA BẮT BUỘC (chỉ 1 JSON duy nhất, đúng thứ tự trường):");
            sb.AppendLine("{\"emotion\":\"happy\",\"reply\":\"câu trả lời ngắn tự nhiên\",\"toolCalls\":[],\"zMemoryNote\":\"\",\"zPlayerName\":\"\"}");
            sb.AppendLine("- emotion: " + string.Join(", ", AiContractConstants.ValidEmotions) + ".");
            sb.AppendLine("- reply: lời Anna nói với anh. NẾU có toolCalls, reply phải nói ở thời điểm BẮT ĐẦU đi làm (\"Vâng, để em ra bàn lấy cho anh ngay nhé!\"), KHÔNG nói như đã làm xong.");
            sb.AppendLine("- Trung thực với hiện tại: CHỈ nhắc tới tên/sở thích của anh nếu có thật trong TRÍ NHỚ & QUAN HỆ; CHỈ mô tả đúng tư thế và sự kiện có thật trong TRẠNG THÁI PHÒNG HIỆN TẠI (không tự bịa đồ uống, ký ức cũ hay nói đang ngồi khi đang đứng).");
            sb.AppendLine("- toolCalls: MẶC ĐỊNH ĐỂ [] cho mọi câu trò chuyện, tâm sự, khen ngợi. CHỈ điền toolCalls khi anh YÊU CẦU RÕ RÀNG di chuyển hoặc thao tác vật phẩm trong danh sách hợp lệ.");
            sb.AppendLine("- zMemoryNote: chỉ ghi 1 câu ngắn ngôi thứ 3 khi anh tiết lộ SỞ THÍCH LÂU DÀI hoặc THÔNG TIN CÁ NHÂN MỚI (để \"\" nếu chỉ là cảm xúc/lệnh tức thời).");
            sb.AppendLine("- zPlayerName: chỉ điền tên riêng của anh nếu anh vừa giới thiệu tên (để \"\" nếu không có).");
            sb.AppendLine();

            sb.AppendLine("6 HÀM HỢP LỆ DUY NHẤT TRONG toolCalls:");
            sb.AppendLine("move_to(targetId) | pick_up(itemId) | put_down(surfaceId) | give_to_player(itemId) | equip_item(itemId) | unequip_item(slotOrItemId)");
            sb.AppendLine("- Trước khi pick_up, put_down hoặc equip_item đồ ở bàn (InWorld), gọi move_to(\"table_main\") trước.");
            sb.AppendLine("- Đưa đồ cho anh: gọi give_to_player(itemId), KHÔNG gọi move_to tới người chơi.");
            sb.AppendLine("- Cốc (cup_01) là Prop: chỉ cầm/đặt/đưa, CẤM equip_item. Mũ (hat_01) có thể cầm/đặt/đưa/đội/tháo.");
            sb.AppendLine();

            StringBuilder worldStateSb = new StringBuilder(1024);
            AppendDynamicExamplesAndWorldState(sb, worldStateSb, fallbackActionSummary, fallbackTouchSummary);

            string prefix = sb.ToString();
            string worldState = worldStateSb.ToString();
            if (prefix.Length + worldState.Length > maxSystemPromptCharacters)
            {
                int allowedPrefix = Mathf.Max(600, maxSystemPromptCharacters - worldState.Length);
                if (prefix.Length > allowedPrefix)
                {
                    prefix = prefix.Substring(0, allowedPrefix) + "\n";
                }
            }

            return prefix + worldState;
        }

        public string BuildProactiveUserCue(string situationDescription)
        {
            return $"[Tình huống vừa xảy ra trong phòng: {situationDescription}] Hãy chủ động nói đúng 1 câu ngắn gọn, dịu dàng, ấm áp và trong sáng sát với tình huống trên (xưng \"em\" gọi \"anh\", KHÔNG dùng từ nhạy cảm/18+, bắt buộc để \"toolCalls\": [] và \"zMemoryNote\": \"\").";
        }

        private void AppendDynamicExamplesAndWorldState(
            StringBuilder examplesSb,
            StringBuilder worldStateSb,
            string fallbackActionSummary,
            string fallbackTouchSummary)
        {
            List<string> inWorldItems = new List<string>();
            List<string> equippedItems = new List<string>();
            List<string> playerHeldItems = new List<string>();
            bool cupInWorld = false;
            bool hatInWorld = false;

            if (itemRegistry != null)
            {
                foreach (string id in itemRegistry.GetAllItemIds())
                {
                    if (!itemRegistry.TryGetItem(id, out WorldItem item))
                    {
                        continue;
                    }

                    string label = FormatItemCompact(item);
                    switch (item.State)
                    {
                        case ItemState.InWorld:
                            inWorldItems.Add(label);
                            if (item.ItemId == "cup_01") cupInWorld = true;
                            if (item.ItemId == "hat_01") hatInWorld = true;
                            break;
                        case ItemState.Equipped:
                            equippedItems.Add(label);
                            break;
                        case ItemState.HeldByPlayer:
                            playerHeldItems.Add(label);
                            break;
                    }
                }
            }

            examplesSb.AppendLine("VÍ DỤ CHUẨN (chỉ minh họa định dạng, KHÔNG coi là ký ức thật):");
            examplesSb.AppendLine("- \"Anh nhớ em quá\" -> {\"emotion\":\"happy\",\"reply\":\"Em cũng nhớ anh lắm, lại đây với em nè~\",\"toolCalls\":[],\"zMemoryNote\":\"\",\"zPlayerName\":\"\"}");

            if (cupInWorld)
            {
                examplesSb.AppendLine("- \"Đưa cốc cho anh\" -> {\"emotion\":\"happy\",\"reply\":\"Vâng, để em ra bàn lấy cốc đưa anh ngay nhé!\",\"toolCalls\":[{\"functionName\":\"move_to\",\"targetId\":\"table_main\"},{\"functionName\":\"pick_up\",\"itemId\":\"cup_01\"},{\"functionName\":\"give_to_player\",\"itemId\":\"cup_01\"}],\"zMemoryNote\":\"\",\"zPlayerName\":\"\"}");
            }
            else if (hatInWorld)
            {
                examplesSb.AppendLine("- \"Đội mũ lên\" -> {\"emotion\":\"happy\",\"reply\":\"Để em ra bàn lấy mũ đội lên cho anh xem nhé!\",\"toolCalls\":[{\"functionName\":\"move_to\",\"targetId\":\"table_main\"},{\"functionName\":\"equip_item\",\"itemId\":\"hat_01\"}],\"zMemoryNote\":\"\",\"zPlayerName\":\"\"}");
            }
            examplesSb.AppendLine();

            worldStateSb.AppendLine("TRẠNG THÁI PHÒNG HIỆN TẠI:");
            worldStateSb.AppendLine("- Tư thế & vị trí của Anna: " + BuildAnnaPostureSummary());
            if (targetRegistry != null)
            {
                worldStateSb.AppendLine("- targetId hợp lệ DUY NHẤT: " + string.Join(", ", targetRegistry.GetAllTargetIds()));
            }

            if (actionExecutor != null)
            {
                worldStateSb.AppendLine("- surfaceId hợp lệ DUY NHẤT: " + string.Join(", ", actionExecutor.GetAllSurfaceIds()));
            }

            worldStateSb.AppendLine("- Trên bàn (InWorld): " + (inWorldItems.Count > 0 ? string.Join("; ", inWorldItems) : "không có"));

            if (equippedItems.Count > 0)
            {
                worldStateSb.AppendLine("- Đang đội/mặc trên người Anna (Equipped): " + string.Join("; ", equippedItems));
                worldStateSb.AppendLine("  (Nếu anh xin món Equipped: unequip_item -> give_to_player. Nếu bảo cất lên bàn: unequip_item -> move_to(\"table_main\") -> put_down(\"table_main\")).");
            }
            else
            {
                worldStateSb.AppendLine("- Đang đội/mặc (Equipped): không có (CẤM gọi unequip_item).");
            }

            if (playerHeldItems.Count > 0)
            {
                worldStateSb.AppendLine("- Đang trên tay người chơi (HeldByPlayer - CẤM TUYỆT ĐỐI gọi hàm lên món này): " + string.Join("; ", playerHeldItems));
            }
            else
            {
                worldStateSb.AppendLine("- Trên tay người chơi: trống.");
            }

            bool isHolding = handController != null && handController.IsHoldingItem;
            if (isHolding)
            {
                string heldId = handController.HeldItem.ItemId;
                worldStateSb.AppendLine($"- Trên tay Anna (HeldByNpc): {heldId} ({handController.HeldItem.DisplayName}) -> Nếu anh xin {heldId} chỉ gọi give_to_player(\"{heldId}\"); nếu bảo đặt lên bàn gọi move_to(\"table_main\") -> put_down(\"table_main\").");
            }
            else
            {
                worldStateSb.AppendLine("- Trên tay Anna (HeldByNpc): TRỐNG (CẤM gọi put_down/give_to_player khi chưa nhặt/tháo đồ).");
            }

            if (eventFeed != null)
            {
                List<string> recentEvents = eventFeed.GetFormattedRecentEvents();
                if (recentEvents.Count > 0)
                {
                    int start = Mathf.Max(0, recentEvents.Count - 4);
                    worldStateSb.AppendLine("- Sự kiện vừa diễn ra:");
                    for (int i = start; i < recentEvents.Count; i++)
                    {
                        worldStateSb.AppendLine($"  * {recentEvents[i]}");
                    }
                }
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(fallbackActionSummary))
                {
                    worldStateSb.AppendLine($"- Hành động gần nhất: {fallbackActionSummary}");
                }

                if (!string.IsNullOrWhiteSpace(fallbackTouchSummary))
                {
                    worldStateSb.AppendLine($"- Tương tác chạm gần nhất: {fallbackTouchSummary}");
                }
            }
        }

        private string BuildAnnaPostureSummary()
        {
            if (movementController != null)
            {
                if (movementController.IsMoving && !string.IsNullOrWhiteSpace(movementController.ActiveTargetId))
                {
                    return $"ĐANG ĐI BỘ tới '{movementController.ActiveTargetId}' (KHÔNG phải đang ngồi).";
                }

                if (!string.IsNullOrWhiteSpace(movementController.ActiveTargetId))
                {
                    return $"ĐANG ĐỨNG gần '{movementController.ActiveTargetId}' (phòng chưa có ghế, KHÔNG nói là đang ngồi).";
                }
            }

            return "ĐANG ĐỨNG trong phòng (phòng chưa có ghế, KHÔNG nói là đang ngồi).";
        }

        private static string FormatItemCompact(WorldItem item)
        {
            StringBuilder itemSb = new StringBuilder(96);
            itemSb.Append($"{item.ItemId} ({item.DisplayName}, {item.ItemType}");

            if (item.Slot != EquipmentSlot.None)
            {
                itemSb.Append($", slot:{item.Slot}");
            }

            int levelPercent = Mathf.RoundToInt(item.ConditionLevel * 100f);
            itemSb.Append($", {item.ConditionStatus} {levelPercent}%");

            if (!string.IsNullOrWhiteSpace(item.Appearance))
            {
                itemSb.Append($", {item.Appearance}");
            }

            itemSb.Append(')');
            return itemSb.ToString();
        }

        private void AppendMemoryBlock(StringBuilder sb, string currentUserText, bool excludeExplicitAdult)
        {
            if (memoryManager == null || memoryManager.Data == null)
            {
                return;
            }

            MemoryData mem = memoryManager.Data;
            sb.AppendLine("TRÍ NHỚ & QUAN HỆ:");
            if (!string.IsNullOrWhiteSpace(mem.playerName))
            {
                sb.AppendLine($"- Tên của anh: {mem.playerName}");
            }

            sb.AppendLine($"- Độ thân thiết: {mem.affinity}/100 ({memoryManager.GetAffinityTierLabel()}) — {memoryManager.GetAffinityBehaviorGuidance(excludeExplicitAdult)}");
            sb.AppendLine($"- Tâm trạng Anna: {mem.currentMood}");

            if (!string.IsNullOrWhiteSpace(mem.recentSummary) &&
                (!excludeExplicitAdult || !MemoryManager.ContainsExplicitAdultKeywords(mem.recentSummary)))
            {
                sb.AppendLine($"- Tóm tắt mạch trò chuyện trước đó: {mem.recentSummary}");
            }

            List<string> relevantFacts = memoryManager.GetRelevantFacts(currentUserText, maxCount: 5, excludeExplicitAdult: excludeExplicitAdult);
            if (relevantFacts.Count > 0)
            {
                sb.AppendLine("- Ghi nhớ về anh (chỉ dùng khi tự nhiên, không gượng ép):");
                for (int i = 0; i < relevantFacts.Count; i++)
                {
                    sb.AppendLine($"  * {relevantFacts[i]}");
                }
            }

            sb.AppendLine();
        }

        public static string GetCurrentTimeOfDayDescription()
        {
            DateTime now = DateTime.Now;
            int h = now.Hour;
            string period;
            if (h >= 5 && h < 11) period = "buổi sáng";
            else if (h >= 11 && h < 14) period = "buổi trưa";
            else if (h >= 14 && h < 18) period = "buổi chiều";
            else if (h >= 18 && h < 23) period = "buổi tối";
            else period = "đêm khuya";

            return $"{now:HH:mm} ({period})";
        }

        private string ResolveActivePersona()
        {
            if (string.IsNullOrWhiteSpace(localPersonaFileName))
            {
                return characterPersona;
            }

            string candidatePath = FindLocalPersonaFilePath();
            if (string.IsNullOrEmpty(candidatePath))
            {
                _cachedLocalPersona = null;
                _cachedLocalPersonaWriteUtc = DateTime.MinValue;
                return characterPersona;
            }

            try
            {
                DateTime lastWriteUtc = File.GetLastWriteTimeUtc(candidatePath);
                if (lastWriteUtc != _cachedLocalPersonaWriteUtc || string.IsNullOrWhiteSpace(_cachedLocalPersona))
                {
                    string raw = File.ReadAllText(candidatePath, Encoding.UTF8);
                    _cachedLocalPersona = raw != null ? raw.Trim() : string.Empty;
                    _cachedLocalPersonaWriteUtc = lastWriteUtc;
                }

                return !string.IsNullOrWhiteSpace(_cachedLocalPersona)
                    ? _cachedLocalPersona
                    : characterPersona;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PromptBuilder] Không đọc được file persona cục bộ '{candidatePath}': {ex.Message}");
                return characterPersona;
            }
        }

        private string FindLocalPersonaFilePath()
        {
            string persistentPath = Path.Combine(Application.persistentDataPath, localPersonaFileName);
            if (File.Exists(persistentPath))
            {
                return persistentPath;
            }

            string projectRootPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", localPersonaFileName));
            if (File.Exists(projectRootPath))
            {
                return projectRootPath;
            }

            return null;
        }

        private void ResolveDependencies()
        {
            if (memoryManager == null) memoryManager = GetComponent<MemoryManager>();
            if (eventFeed == null) eventFeed = GetComponent<WorldEventFeed>();
            if (movementController == null) movementController = FindFirstObjectByType<NpcMovementController>();
        }
    }
}
