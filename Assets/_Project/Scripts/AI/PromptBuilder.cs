using System.Text;
using UnityEngine;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.Environment;
using NeverBeAlone.Items;
using NeverBeAlone.NPC;

namespace NeverBeAlone.AI
{
    /// <summary>
    /// Builds the system prompt for the Local LLM containing current world context,
    /// strict 6-function schema, and concise multi-step rules tailored for compact 3B models.
    /// </summary>
    public class PromptBuilder : MonoBehaviour
    {
        [SerializeField] private TargetRegistry targetRegistry;
        [SerializeField] private ItemRegistry itemRegistry;
        [SerializeField] private ActionExecutor actionExecutor;
        [SerializeField] private NpcHandController handController;
        [TextArea(2, 5)]
        [SerializeField] private string characterPersona = "Bạn là Anna, một nhân vật đồng hành thân thiện trong phòng 3D. Trả lời ngắn gọn, tự nhiên bằng tiếng Việt.";

        public string BuildSystemPrompt(string lastActionSummary, string lastTouchSummary)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(characterPersona);
            sb.AppendLine();
            sb.AppendLine("BẮT BUỘC chỉ trả về MỘT đối tượng JSON hợp lệ (không markdown, không giải thích ngoài JSON, không được trả {}):");
            sb.AppendLine("{\"reply\":\"câu trả lời ngắn (bắt buộc)\",\"emotion\":\"neutral\",\"actions\":[{\"functionName\":\"tên_hàm\",\"targetId\":\"\",\"itemId\":\"\",\"surfaceId\":\"\",\"slotOrItemId\":\"\"}]}");
            sb.AppendLine("emotion hợp lệ: neutral, happy, relaxed, surprised, sad, angry.");
            sb.AppendLine();
            sb.AppendLine("CHỈ ĐƯỢC dùng đúng 6 hàm:");
            sb.AppendLine("1. move_to(targetId)");
            sb.AppendLine("2. pick_up(itemId)");
            sb.AppendLine("3. put_down(surfaceId)");
            sb.AppendLine("4. give_to_player(itemId tuỳ chọn để kiểm tra đúng món đồ cần đưa)");
            sb.AppendLine("5. equip_item(itemId)");
            sb.AppendLine("6. unequip_item(slotOrItemId)");
            sb.AppendLine();
            sb.AppendLine("QUY TẮC BẮT BUỘC:");
            sb.AppendLine("- Trước khi pick_up, put_down hoặc equip_item đồ ở bàn (InWorld), LUÔN gọi move_to(targetId: \"table_main\") trước.");
            sb.AppendLine("- Khi đưa đồ cho người chơi: gọi thẳng give_to_player(itemId), KHÔNG gọi move_to tới người chơi (chỉ có targetId trong danh sách bên dưới).");
            sb.AppendLine("- KHÔNG BAO GIỜ gọi put_down khi tay NPC đang TRỐNG.");
            sb.AppendLine("- Cốc (cup_01) chỉ cầm/đặt/đưa, KHÔNG thể equip_item. Mũ (hat_01) có thể cầm/đặt/đưa/đội/tháo.");
            sb.AppendLine("- Nếu chỉ trò chuyện, để \"actions\": [].");
            sb.AppendLine();
            sb.AppendLine("VÍ DỤ:");
            sb.AppendLine("- \"Đưa cốc cho anh\" (cốc InWorld) -> {\"reply\":\"Em lấy cốc đưa anh ngay!\",\"actions\":[{\"functionName\":\"move_to\",\"targetId\":\"table_main\"},{\"functionName\":\"pick_up\",\"itemId\":\"cup_01\"},{\"functionName\":\"give_to_player\",\"itemId\":\"cup_01\"}]}");
            sb.AppendLine("- \"Cầm cốc lên\" (cốc InWorld) -> {\"reply\":\"Em lấy cốc ngay!\",\"actions\":[{\"functionName\":\"move_to\",\"targetId\":\"table_main\"},{\"functionName\":\"pick_up\",\"itemId\":\"cup_01\"}]}");
            sb.AppendLine("- \"Đưa mũ cho anh\" (mũ InWorld) -> {\"reply\":\"Em lấy mũ cho anh ngay!\",\"actions\":[{\"functionName\":\"move_to\",\"targetId\":\"table_main\"},{\"functionName\":\"pick_up\",\"itemId\":\"hat_01\"},{\"functionName\":\"give_to_player\",\"itemId\":\"hat_01\"}]}");
            sb.AppendLine("- \"Đội mũ lên\" (mũ InWorld) -> {\"reply\":\"Em đội mũ ngay nhé!\",\"actions\":[{\"functionName\":\"move_to\",\"targetId\":\"table_main\"},{\"functionName\":\"equip_item\",\"itemId\":\"hat_01\"}]}");
            sb.AppendLine();
            sb.AppendLine("TRẠNG THÁI THẾ GIỚI HIỆN TẠI:");

            if (targetRegistry != null)
            {
                sb.AppendLine("- targetId hợp lệ: " + string.Join(", ", targetRegistry.GetAllTargetIds()));
            }

            if (actionExecutor != null)
            {
                sb.AppendLine("- surfaceId hợp lệ: " + string.Join(", ", actionExecutor.GetAllSurfaceIds()));
            }

            System.Collections.Generic.List<string> inWorldItems = new System.Collections.Generic.List<string>();
            System.Collections.Generic.List<string> equippedItems = new System.Collections.Generic.List<string>();
            System.Collections.Generic.List<string> playerHeldItems = new System.Collections.Generic.List<string>();

            if (itemRegistry != null)
            {
                foreach (string id in itemRegistry.GetAllItemIds())
                {
                    if (!itemRegistry.TryGetItem(id, out WorldItem item))
                    {
                        continue;
                    }

                    string label = FormatItemForAi(item);
                    switch (item.State)
                    {
                        case ItemState.InWorld:
                            inWorldItems.Add(label);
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

            sb.AppendLine("- Đang ở trên bàn (InWorld): " + (inWorldItems.Count > 0 ? string.Join("; ", inWorldItems) : "không có"));
            if (equippedItems.Count > 0)
            {
                sb.AppendLine("- Đang đội/mặc trên người NPC (Equipped): " + string.Join("; ", equippedItems));
                sb.AppendLine("- NẾU người chơi xin món Equipped: unequip_item(itemId) -> give_to_player(itemId). NẾU bảo đặt lên bàn: unequip_item(itemId) -> move_to(\"table_main\") -> put_down(\"table_main\").");
            }
            else
            {
                sb.AppendLine("- Đang đội/mặc trên người NPC (Equipped): không có (KHÔNG gọi unequip_item).");
            }

            if (playerHeldItems.Count > 0)
            {
                sb.AppendLine("- Đang trên tay người chơi (HeldByPlayer): " + string.Join("; ", playerHeldItems));
                sb.AppendLine("- CẤM tương tác với món HeldByPlayer trên: nếu người chơi nhắc tới, để \"actions\": [] và trả lời lịch sự rằng bạn đang cầm món đó.");
            }
            else
            {
                sb.AppendLine("- Đang trên tay người chơi: không có.");
            }

            bool isHolding = handController != null && handController.IsHoldingItem;
            if (isHolding)
            {
                string heldId = handController.HeldItem.ItemId;
                sb.AppendLine($"- Đang trên tay NPC (HeldByNpc): {heldId} ({handController.HeldItem.DisplayName})");
                sb.AppendLine($"- Nếu người chơi xin {heldId}: CHỈ gọi give_to_player(\"{heldId}\"), KHÔNG gọi pick_up.");
                sb.AppendLine($"- Nếu người chơi bảo đặt {heldId} lên bàn: move_to(\"table_main\") -> put_down(\"table_main\").");
                sb.AppendLine($"- Chỉ khi cần thao tác MÓN KHÁC {heldId}: move_to(\"table_main\") -> put_down(\"table_main\") trước.");
            }
            else
            {
                sb.AppendLine("- Đang trên tay NPC (HeldByNpc): TRỐNG (cấm gọi put_down nếu chưa nhặt/tháo đồ).");
            }

            if (!string.IsNullOrWhiteSpace(lastActionSummary))
            {
                sb.AppendLine($"- Kết quả hành động gần nhất: {lastActionSummary}");
            }

            if (!string.IsNullOrWhiteSpace(lastTouchSummary))
            {
                sb.AppendLine($"- Tương tác chạm gần nhất từ người chơi: {lastTouchSummary}");
            }

            return sb.ToString();
        }

        private static string FormatItemForAi(WorldItem item)
        {
            StringBuilder itemSb = new StringBuilder();
            itemSb.Append($"{item.ItemId} (tên: {item.DisplayName}, loại: {item.ItemType}");

            if (item.Slot != EquipmentSlot.None)
            {
                itemSb.Append($", vị trí trang bị: {item.Slot}");
            }

            if (!string.IsNullOrWhiteSpace(item.CurrentLocationId))
            {
                itemSb.Append($", đang ở: {item.CurrentLocationId}");
            }

            int levelPercent = Mathf.RoundToInt(item.ConditionLevel * 100f);
            itemSb.Append($", tình trạng: {item.ConditionStatus} {levelPercent}%");

            if (!string.IsNullOrWhiteSpace(item.Appearance))
            {
                itemSb.Append($", hình dáng: {item.Appearance}");
            }

            if (!string.IsNullOrWhiteSpace(item.FunctionDescription))
            {
                itemSb.Append($", chức năng: {item.FunctionDescription}");
            }

            itemSb.Append(')');
            return itemSb.ToString();
        }
    }
}
