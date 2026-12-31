using System.Text;
using UnityEngine;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.Environment;
using NeverBeAlone.Items;
using NeverBeAlone.NPC;

namespace NeverBeAlone.AI
{
    /// <summary>
    /// Builds the system prompt for the Local LLM containing current world context
    /// and the strict JSON schema for the 6 whitelisted MVP functions.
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
            sb.AppendLine("BẮT BUỘC chỉ trả về MỘT đối tượng JSON hợp lệ theo đúng cấu trúc sau (không thêm markdown hay văn bản ngoài JSON):");
            sb.AppendLine("{");
            sb.AppendLine("  \"reply\": \"câu trả lời tự nhiên cho người chơi\",");
            sb.AppendLine("  \"actions\": [");
            sb.AppendLine("    { \"functionName\": \"tên_hàm\", \"targetId\": \"\", \"itemId\": \"\", \"surfaceId\": \"\", \"slotOrItemId\": \"\" }");
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("CHỈ ĐƯỢC dùng đúng 6 hàm sau trong mảng actions (nếu chỉ trò chuyện thì để actions là []):");
            sb.AppendLine("1. move_to (dùng targetId)");
            sb.AppendLine("2. pick_up (dùng itemId — nếu đồ ở xa hãy move_to trước rồi mới pick_up)");
            sb.AppendLine("3. put_down (dùng surfaceId)");
            sb.AppendLine("4. give_to_player (không cần tham số)");
            sb.AppendLine("5. equip_item (dùng itemId)");
            sb.AppendLine("6. unequip_item (dùng slotOrItemId)");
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

            if (itemRegistry != null)
            {
                sb.Append("- itemId hiện có: ");
                foreach (string id in itemRegistry.GetAllItemIds())
                {
                    if (itemRegistry.TryGetItem(id, out WorldItem item))
                    {
                        sb.Append($"{id} ({item.ItemType}, {item.State}); ");
                    }
                }
                sb.AppendLine();
            }

            string held = handController != null && handController.IsHoldingItem
                ? handController.HeldItem.ItemId
                : "không có";
            sb.AppendLine($"- Đang cầm trên tay: {held}");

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
    }
}
