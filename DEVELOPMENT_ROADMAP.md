# Never Be Alone — Tài Liệu Phát Triển Chi Tiết & Lộ Trình

> **Cập nhật lần cuối:** 2027-01-01 (mốc commit công khai: `b1b8fcb` — đang triển khai Phase 9)
> **Mục đích tài liệu:** Tổng hợp hiện trạng, phân tích khoảng trống so với các game NPC tương tác / AI companion hiện đại (như *MiSide*, AI desktop companions), và chốt lộ trình triển khai rõ ràng để dễ **xem, chỉnh sửa và đánh dấu tiến độ**.

---

## 1. Tổng Quan Dự Án & Ràng Buộc Kỹ Thuật

- **Tên dự án:** *Never Be Alone* — Game 3D anime AI companion chạy offline-first trên Windows PC.
- **Engine & Packages:**
  - Unity `6000.7.1f1` (URP `17.7.0`, Input System `6.7.0`, uGUI `2.7.0`)
  - UniVRM `0.131.5` (`com.vrmc.gltf`, `com.vrmc.vrm`) — MToon10 Outline (RenderGraph compatible)
  - `com.unity.ai.navigation` (`NavMeshSurface`)
- **Phần cứng mục tiêu (đã kiểm chứng trên máy dev):**
  - RAM: `31.7 GB`
  - GPU: `NVIDIA GeForce RTX 3050 Laptop GPU` — **`4.0 GB VRAM`** (~`2.9 GB` trống khi Unity đang mở)
  - Ổ cứng: NVMe SSD (`C:`), thư mục project `E:\Never be Alone\My project`
- **Local AI hiện tại:**
  - Runtime: **Ollama** (`http://localhost:11434/api/chat` + health-check `/api/tags`)
  - Model: **`anna-qwen3-4b`** (dựa trên `qwen3:4b-instruct`, `~2.5 GB`, Q4_K_M, chạy mượt trong ngân sách `4 GB VRAM`)
  - Ràng buộc đầu ra: **Strict JSON Schema** (`AiContractConstants.DecisionJsonSchema`) bắt buộc `reply`, `emotion` (6 enum), `actions` (6 hàm whitelist MVP) + tùy chọn `memoryNote`, `playerName`

### Nguyên tắc kiến trúc bắt buộc
1. **Modular OOP / SOLID:** Mỗi script một trách nhiệm rõ ràng, không tạo god-class `NPCController`, không dùng static global singleton.
2. **AI không chạm trực tiếp GameObject tùy ý:** Mọi hành động vật lý bắt buộc đi qua `ActionExecutor` whitelist và kiểm tra state / tầm với.
3. **Offline-first & ngân sách VRAM chặt:** Không thêm model AI phụ chiếm VRAM GPU; ưu tiên chạy CPU cho TTS / Memory / Logic phụ.
4. **Kiểm thử bắt buộc & Git discipline:** Tách rõ *đã code / đã compile / đã test Play Mode*. Không tự ý push.
5. **Tôn trọng phạm vi SFW:** Tập trung vào tương tác đồng hành, cảm xúc, trang phục modular, sinh hoạt tự nhiên và nội thất phòng.

---

## 2. Hiện Trạng Đã Hoàn Thành (`b1b8fcb`)

| Phase | Nội dung chính | Trạng thái |
| --- | --- | --- |
| **Phase 1 — Foundation** | URP, UniVRM `0.131.5`, MToon Outline, AI Navigation, `TestRoom` (6×6m, bàn, NavMesh, ánh sáng) | Hoàn thành |
| **Phase 2 — Character** | Import VRM 1.0, `CharacterExpressionController` (5 tầng ưu tiên + auto-blink), `CharacterLookAtController`, `CharacterIdlePose`, 5 trigger hitbox (`Head`, `Left/RightShoulder`, `Left/RightHand`) | Hoàn thành |
| **Phase 3 — Gameplay** | `InteractionTarget`, `TargetRegistry`, `NpcMovementController` (xoay mượt `SmoothDampAngle`), `ItemDefinition`, `WorldItem`, `ItemRegistry`, `PlaceSurface`, `NpcHandController` (tầm với XZ `1.05m`) | Hoàn thành |
| **Phase 4 — Equipment** | `SoftClothingBinding`, `EquipmentManager` (`HardAccessory` & `SoftClothing`), `Def_Hat_01` đội/tháo/đặt lên bàn | Hoàn thành |
| **Phase 5 — Touch** | `InteractionEventData`, `DirectInteractionDetector` (Input System mouse raycast, `tap`/`swipe`, chặn UI), `CharacterTouchResponder` | Hoàn thành |
| **Phase 6 — Local AI & Logic** | Ollama `LocalLlmClient`, `PromptBuilder` động (kèm hỗ trợ file `anna_persona.local.txt` cục bộ ngoài Git), `ActionExecutor` (`EnqueueBatch`, Auto-Approach, khóa `HeldByPlayer`), `PlayerSurfacePlaceController`, `Def_Cup_01` | Hoàn thành |
| **Phase 7 — HUD, Emotion, Autonomy & Cleanup** | `ModernChatHUD` (uGUI streaming + thanh trạng thái live), `AiExpressionBridge`, Strict JSON Schema, `NpcAutonomousController`, xóa `SimpleChatUI`, hết warning `CS0618` | Hoàn thành |
| **Phase 8 — Dialogue Pipeline, Memory & Attention** | `DialogueOrchestrator`, `ContextualBarkBank`, `JsonReplyStreamExtractor`, `DialogueOutputValidator`, `PhysicalIntentClassifier`, `ConversationSessionStore`, `MemoryManager` (atomic JSON + affinity), `CharacterAttentionController`, `RoomCameraController`, `InteractionHoverDetector` | Hoàn thành |
| **Phase 9 — Humanoid Animation & VRM Swap** | 10 clip Mixamo Humanoid, `AnnaAnimatorController` (`Idle` ↔ `Walk` tách riêng + `WalkSpeedMultiplier` + `Bow` + `Bashful` + `Sit` chain), `CharacterAnimationDriver`, công cụ đổi model 1-click `AnnaModelSwapEditor` (`Anna 1.vrm`) | Đang hoàn thiện (còn `SeatSpot` + `sit_on`/`stand_up`) |

### Bản đồ Script hiện tại (`Assets/_Project/Scripts/` — 48 file C#)
- **AI & Dialogue (14):** `AiContractConstants.cs`, `LocalLlmClient.cs`, `OllamaHealthChecker.cs`, `PromptBuilder.cs`, `WorldEventFeed.cs`, `AiExpressionBridge.cs`, `NpcAutonomousController.cs`, `Contracts/DialogueModels.cs`, `Contracts/IDialogueHooks.cs`, `Dialogue/DialogueOrchestrator.cs`, `Dialogue/ContextualBarkBank.cs`, `Dialogue/JsonReplyStreamExtractor.cs`, `Validation/DialogueOutputValidator.cs`, `Validation/PhysicalIntentClassifier.cs`
- **ActionSystem (2):** `ActionModels.cs`, `ActionExecutor.cs`
- **Character (5):** `CharacterExpressionController.cs` *(5 tầng ưu tiên + sequential fade-out)*, `CharacterIdlePose.cs`, `CharacterLookAtController.cs`, `CharacterAttentionController.cs`, `CharacterAnimationDriver.cs`
- **Clothing / Equipment (3):** `SoftClothingBinding.cs`, `EquipmentManager.cs`, `EquipmentDebugTester.cs`
- **Environment (4):** `InteractionTarget.cs`, `PlaceSurface.cs`, `TargetRegistry.cs`, `RoomCameraController.cs`
- **Interaction (6):** `CharacterHitboxZone.cs`, `CharacterTouchResponder.cs`, `DirectInteractionDetector.cs`, `InteractionEventData.cs`, `InteractionHoverDetector.cs`, `PlayerSurfacePlaceController.cs`
- **Items (3):** `ItemDefinition.cs`, `ItemRegistry.cs`, `WorldItem.cs`
- **Memory (3):** `MemoryData.cs`, `MemoryManager.cs`, `ConversationSessionStore.cs`
- **NPC (4):** `NpcHandController.cs`, `NpcMovementController.cs`, `NpcHandDebugTester.cs`, `NpcMovementDebugTester.cs`
- **UI (1):** `ModernChatHUD.cs`
- **Editor (3):** `CharacterHitboxSetupEditor.cs`, `CharacterAnimatorSetupEditor.cs`, `AnnaModelSwapEditor.cs`

---

## 3. Phân Tích Khoảng Trống (So Với MiSide & AI Companion Hiện Đại)

| Trụ cột | Hiện trạng | Khoảng trống cần bù | Mức tác động |
| --- | --- | --- | --- |
| **1. Trí nhớ & Quan hệ** | `_history` tối đa 8 tin nhắn; tắt game quên sạch | Chưa lưu JSON dài hạn, chưa có tên người chơi, sở thích, `affinity` / `mood` ảnh hưởng giọng điệu & hành vi | Rất cao |
| **2. Animation & Ngôn ngữ cơ thể** | `CharacterIdlePose` + bước đi procedural | Chưa có Animator Controller Humanoid (Idle thở tự nhiên, Walk, Wave, Sit, Hold/Offer, Shy/Sad/Happy, Turn) | Rất cao |
| **3. Âm thanh, Giọng nói & Lip-sync** | Chưa có âm thanh | Thiếu SFX (bước chân, đặt đồ, chạm), thiếu TTS offline chạy CPU, thiếu khẩu hình theo tiếng nói (VRM mouth blendshape) | Rất cao |
| **4. Chủ động & Cảm xúc sâu hơn** | `NpcAutonomousController` random nhẹ | Chưa có AI tự mở lời bắt chuyện khi im lặng lâu, chưa phản ứng theo ngữ cảnh (vừa bị chạm đầu, vừa được tặng mũ, trời tối/sáng...) | Cao |
| **5. Không gian phòng & Camera** | Phòng xám `TestRoom`, camera cố định | Thiếu phòng ấm cúng (giường, ghế, bàn học, đèn, cửa sổ), thiếu chu kỳ sáng/chiều/tối theo giờ thực, thiếu xoay/zoom camera hoặc first-person | Cao |
| **6. Đồ vật & Tương tác sâu** | 2 món (`cup_01`, `hat_01`), 1 bề mặt (`table_main`) | Chưa có ghế ngồi (`sit_on` / `stand_up`), chưa có bật/tắt đèn (`toggle_object`), chưa nhiều phụ kiện/quần áo thay đổi | Trung bình |
| **7. Trải nghiệm đóng gói (.exe)** | Chỉ chạy trong Unity Editor | Chưa có màn hình kiểm tra Ollama tự động, chưa có menu Settings (model, persona, âm lượng, bật/tắt autonomy), chưa test build Windows độc lập | Trung bình |

---

## 4. Lộ Trình Phát Triển Chi Tiết (Phase 8 → Phase 12)

> *Bạn có thể trực tiếp sửa thứ tự ưu tiên, thêm/bớt checkbox `[ ]`, hoặc ghi chú thay đổi ở mục 7.*

### Phase 8 — Trí Nhớ Dài Hạn, Điểm Thân Thiết & Persona (0% VRAM)
- **Mục tiêu:** Anna *nhớ* bạn qua nhiều lần mở game, có cảm xúc & mức độ thân thiết tích lũy thật, bớt cảm giác "chatbot reset mỗi phiên".
- **Thiết kế đề xuất:**
  - `Scripts/Memory/MemoryData.cs` — `[Serializable]` schema lưu ra `Application.persistentDataPath/anna_memory.json`:
    - `playerName`, `lastSessionIso`
    - `affinity` (`0..100`), `currentMood` (`neutral/happy/relaxed/sad/angry/surprised`)
    - `facts`: danh sách tối đa 25 ghi nhớ ngắn (sở thích, lời hứa, thói quen)
    - `recentSummary`: tóm tắt ngắn phiên gần nhất
  - `Scripts/Memory/MemoryManager.cs` — Load/Save an toàn (atomic write, backup nếu file lỗi), cập nhật `affinity` từ:
    - Chạm nhẹ/xoa đầu (`CharacterTouchResponder`)
    - Trò chuyện tích cực / tiêu cực (`LocalLlmClient`)
    - Hoàn thành hành động tặng/đưa đồ (`ActionExecutor`)
  - Tích hợp `PromptBuilder.cs`:
    - Inject khối **`TRÍ NHỚ & QUAN HỆ`**: tên người chơi, mức `affinity` (ánh xạ giọng điệu: *mới quen → thân thiết → gắn bó*), `mood` hiện tại, và top `facts` liên quan.
    - Nâng cấp `characterPersona` mặc định (giữ vai SFW, ấm áp, tự nhiên).
  - Thêm nút **Xem / Xóa trí nhớ** đơn giản trong UI.
- **Checklist (Đã code & compile — chờ chốt test Play Mode):**
  - [x] Tạo `MemoryData.cs` & `MemoryManager.cs` (atomic `.tmp` + `.bak.json`, cập nhật `facts`, `playerName`, thống kê tương tác)
  - [x] Gắn sự kiện từ `CharacterTouchResponder`, `ActionExecutor`, `PlayerSurfacePlaceController` & `LocalLlmClient` cập nhật `affinity`/`mood`
  - [x] Đưa `facts` + `affinity` (kèm hướng dẫn sắc thái quan hệ) + `playerName` + giờ thực + `WorldEventFeed` vào `PromptBuilder.cs`
  - [x] Cho phép AI lưu `memoryNote` (bao gồm cả sở thích cá nhân/riêng tư) và `playerName` qua JSON (giữ nguyên whitelist 6 hàm hành động)
  - [x] Bổ sung ngăn **Ký ức & Xóa nhớ 2 bước**, badge kiểm tra Ollama, công tắc **Chủ động** và hệ thống Core kiểu *MiSide* (`CharacterAttentionController`, `RoomCameraController`, `InteractionHoverDetector`, `ActionExecutor` Auto-Approach, 4 tầng ưu tiên `CharacterExpressionController`)
  - [x] Test tắt Play Mode → bật lại xác nhận trọn vòng với `anna-qwen3-4b`
- **Tiêu chí hoàn thành:** Tắt mở game lại Anna vẫn nhớ tên bạn, thái độ thay đổi rõ khi `affinity` thấp vs cao, file JSON không bị hỏng nếu tắt đột ngột.

---

### Phase 9 — Animation Humanoid Thật & Tương Tác Ghế Ngồi
- **Mục tiêu:** Loại bỏ cảm giác "búp bê trượt", giúp Anna có dáng đi, cử chỉ tay, vẫy chào và biết ngồi xuống ghế.
- **Thiết kế đề xuất:**
  - Chuẩn bị bộ animation Humanoid sạch (ví dụ từ Mixamo, không dính bản quyền):
    - `Idle_Breathing`, `Idle_LookAround`, `Walk_Normal`
    - `Wave_Hello`, `Hold_Item_RightHand`, `Offer_Item`
    - `Sit_Idle`, `Sit_To_Stand`, `Stand_To_Sit`
    - `React_Happy`, `React_Shy` / `React_Surprised`
  - Tạo `AnnaAnimatorController.controller` (BlendTree `Speed` cho Idle/Walk + layer tay phải cho `HoldItem` + bool `IsSitting` + trigger cử chỉ).
  - Thay phần walk procedural trong `CharacterIdlePose.cs` bằng driver cập nhật tham số Animator từ `NavMeshAgent.velocity.magnitude`.
  - Mở rộng `ActionExecutor` whitelist có kiểm soát (từ 6 → 8 hàm nếu bạn đồng ý):
    - `sit_on(seat_id)`
    - `stand_up()`
  - Thêm `SeatSpot.cs` (gắn vào ghế trong phòng, định nghĩa `seatId`, `sitPoint`, `standExitPoint`).
  - Cập nhật `NpcAutonomousController.cs`: khi rảnh biết tự đi ra ghế ngồi nghỉ, thi thoảng đứng dậy đi dạo.
- **Checklist:**
  - [x] Import 10 clip Mixamo Humanoid & cấu hình `Body Orientation` + `Feet` height baking
  - [x] Dựng `AnnaAnimatorController` (tách `Idle` ↔ `Walk` + `WalkSpeedMultiplier` + `Bow` + `Bashful` + `Sit` chain)
  - [x] Viết `CharacterAnimationDriver.cs` + công cụ 1-click `CharacterAnimatorSetupEditor.cs` & `AnnaModelSwapEditor.cs` (`Anna 1.vrm`)
  - [ ] Thêm `SeatSpot.cs` + 1 ghế mẫu trong `TestRoom`
  - [ ] Mở rộng `ActionModels`, `ActionExecutor`, `LocalLlmClient` schema, `PromptBuilder` cho `sit_on`/`stand_up`
  - [ ] Test chuỗi: *đang ngồi → bảo đưa cốc → tự đứng dậy → đi bàn → nhặt cốc → đưa cho anh*
- **Tiêu chí hoàn thành:** Chuyển động chân/tay/tóc SpringBone mượt, không xuyên ghế, lệnh người chơi luôn ngắt được trạng thái ngồi đúng cách.

---

### Phase 10 — Âm Thanh (SFX), Giọng Nói Offline (TTS) & Lip-sync
- **Mục tiêu:** Đưa độ nhập vai lên hẳn một bậc bằng âm thanh và khẩu hình nói chuyện — **chạy hoàn toàn trên CPU** để không chiếm VRAM của Ollama.
- **Thiết kế đề xuất:**
  - **SFX cơ bản (`AudioManager` / `CharacterAudioBridge.cs`):**
    - Tiếng bước chân đồng bộ nhịp đi
    - Tiếng đặt/nhặt cốc (`cup_01`) và đồ vật
    - Âm thanh chạm/tương tác nhẹ và nhạc nền ambient phòng (bật/tắt được)
  - **TTS offline (chọn 1 sau khi benchmark CPU trên máy bạn):**
    - Phương án A (nhẹ nhất, offline): **Piper TTS** (binary CLI chạy local, rất nhanh trên CPU, ít tốn RAM)
    - Phương án B (tiếng Việt tự nhiên hơn, kiểm tra lại giấy phép/tài nguyên): **VieNeu / Kokoro / model TTS Việt nhẹ**
  - **Lip-sync (`VrmLipSyncController.cs`):**
    - Đọc biên độ RMS thời gian thực từ `AudioSource` đang phát lời thoại TTS → blend mượt `ExpressionPreset.aa` / `oh` trên `Vrm10Instance`.
- **Checklist:**
  - [ ] Thêm `AudioSource` SFX cho bước chân, nhặt/đặt đồ, thông báo UI
  - [ ] Thử nghiệm 1 engine TTS tiếng Việt offline trên CPU (đo latency < 1.5s/câu)
  - [ ] Tạo `LocalTtsClient.cs` gọi bất đồng bộ, phát audio không block Main Thread
  - [ ] Tạo `VrmLipSyncController.cs` đồng bộ miệng Anna theo tiếng nói
  - [ ] Thêm thanh trượt âm lượng & công tắc tắt giọng nói trong Settings
- **Tiêu chí hoàn thành:** Anna nói khớp câu chat, miệng mở/đóng theo âm lượng thật, tốc độ Ollama không bị chậm đi.

---

### Phase 11 — Không Gian Phòng Ấm Cúng, Chu Kỳ Thời Gian & Camera (Phong Cách MiSide)
- **Mục tiêu:** Nâng từ "phòng test xám" lên căn phòng có cảm xúc và góc nhìn linh hoạt hơn.
- **Thiết kế đề xuất:**
  - **Nội thất phòng (`Bedroom.unity` hoặc nâng cấp `TestRoom.unity`):**
    - Giường, bàn học + đèn bàn (có thể `toggle_object`), ghế, kệ sách, cửa sổ, thảm, ánh sáng mềm.
    - Giữ **NavMesh baked sạch** và vùng đi lại thoáng để không kẹt NPC.
  - **Chu kỳ ánh sáng theo giờ thật (`RoomTimeOfDayLighting.cs`):**
    - Đổi màu/cường độ `Directional Light`, skybox/fog, và đèn bàn theo giờ máy tính (sáng / chiều / tối / đêm) — gửi luôn buổi hiện tại vào `PromptBuilder` để Anna chào đúng buổi (*"Chào buổi sáng anh"* / *"Khuya rồi anh nghỉ sớm nhé"*).
  - **Camera nâng cấp (`RoomCameraController.cs`):**
    - Chế độ 1: Orbit / Zoom mượt quanh phòng (mặc định an toàn).
    - Chế độ 2 (tùy chọn): Góc nhìn người thứ nhất (First-Person `WASD` + chuột) đi lại gần Anna kiểu *MiSide*, kết hợp tự nhiên với `DirectInteractionDetector` và `PlayerSurfacePlaceController`.
  - **Đồ vật & Trang phục bổ sung:**
    - Thêm 2–3 `ItemDefinition` mới (ví dụ: sách, đèn bàn, kính mắt / phụ kiện tóc).
    - Hoàn thiện 1 bộ `SoftClothing` đầu tiên (kiểm chứng `EquipmentManager` + `SoftClothingBinding` với model tùy chỉnh từ Blender nếu bạn làm).
- **Checklist:**
  - [ ] Hoàn thiện layout phòng ấm cúng + bake lại NavMesh
  - [ ] Thêm `RoomTimeOfDayLighting.cs` + đưa buổi trong ngày vào `PromptBuilder`
  - [ ] Thêm `RoomCameraController.cs` (chặn xung đột khi đang gõ ô chat)
  - [ ] Bổ sung thêm 2–3 đồ vật tương tác mới có đủ metadata AI
  - [ ] *(Tùy chọn)* Thay `Anna.vrm` bằng nhân vật/trang phục custom từ Blender
- **Tiêu chí hoàn thành:** FPS ổn định trên RTX 3050 (~60 FPS @ 1080p), không kẹt đường NavMesh, ánh sáng & góc nhìn tự nhiên.

---

### Phase 12 — Chủ Động Bắt Chuyện, Cài Đặt UI & Đóng Gói Windows (`.exe`)
- **Mục tiêu:** Trở thành một bản chơi được trọn vẹn ngoài Unity Editor.
- **Thiết kế đề xuất:**
  - **Chủ động bắt chuyện (`ProactiveDialogueTrigger` trong `NpcAutonomousController`):**
    - Khi người chơi im lặng quá lâu (tùy chỉnh `3–5 phút`, tắt được), Anna có thể tự nói 1 câu ngắn đúng ngữ cảnh (buổi tối, vừa ngồi ghế, mới được tặng đồ...).
  - **Bảng Settings gọn trong `ModernChatHUD`:**
    - Chọn model Ollama, chỉnh `Temperature`, chỉnh `Character Persona`, bật/tắt Autonomy, bật/tắt TTS, chỉnh âm lượng, xem/xóa trí nhớ.
  - **Kiểm tra Ollama Health-check lúc khởi động:**
    - Ping `http://localhost:11434/api/tags` khi mở game; nếu Ollama chưa bật hoặc thiếu model thì hiện thẻ hướng dẫn 1 dòng ngay trong HUD thay vì lỗi timeout.
  - **Build Windows x64 (`.exe`) & Regression test:**
    - Tắt hoặc ẩn 3 `*DebugTester` trong build chính (`#if UNITY_EDITOR` hoặc remove khỏi prefab production).
    - Test chạy độc lập bản `.exe` cùng Ollama trên máy RTX 3050.
- **Checklist:**
  - [ ] Thêm Ollama health-check khi khởi động game
  - [ ] Thêm panel Settings & lưu cấu hình người dùng (`settings.json`)
  - [ ] Thêm tính năng chủ động mở lời (tùy chọn bật/tắt, cooldown hợp lý)
  - [ ] Ẩn 3 `*DebugTester` khỏi bản build release
  - [ ] Build Windows `.exe` và chạy full regression test (chat, cảm xúc, đi lại, ngồi, cốc, mũ, lưu trí nhớ, tắt/mở lại)
- **Tiêu chí hoàn thành:** Double-click file `.exe` chơi được trọn vòng, có hướng dẫn rõ nếu quên mở Ollama, giữ ổn định VRAM & FPS.

---

## 5. Ngân Sách Hiệu Năng Tham Khảo (RTX 3050 Laptop 4GB VRAM)

| Thành phần | Tài nguyên chính | Ghi chú tối ưu |
| --- | --- | --- |
| **Unity 6 + URP + Anna VRM** | ~1.0–1.2 GB VRAM | Giữ `Hard Shadows` hoặc 1 Directional Light chính; tránh quá nhiều Post-Processing nặng |
| **Ollama `qwen2.5-3b` (Q4_K_M)** | ~1.9–2.2 GB VRAM | Vừa khít phần VRAM còn lại; tránh mở song song model LLM lớn hơn 4B trên GPU |
| **Animator / NavMesh / Physics** | CPU (rất nhẹ) | Ưu tiên animation Humanoid nén gọn |
| **TTS offline (Piper / CPU)** | CPU + RAM (32GB dư nhiều) | Tuyệt đối không đẩy TTS lên GPU để tránh tranh VRAM với Ollama |
| **Memory JSON (`MemoryManager`)** | 0% VRAM, <1 MB ổ cứng | Ghi file không đồng bộ hoặc atomic write sau mỗi sự kiện quan trọng |

---

## 6. Rủi Ro Chính & Hướng Xử Lý

1. **Model 3B quên bước khi chuỗi lệnh > 3 action:** Giữ strict JSON Schema, dùng prompt động theo trạng thái hiện tại, và `ActionExecutor.EnqueueBatch` tự hủy nếu bước trước lỗi.
2. **Tràn VRAM (OOM) làm Ollama crash/chậm khi nâng cấp đồ họa phòng:** Luôn theo dõi VRAM trong Task Manager mỗi khi thêm texture 2K/4K, reflection probe, hoặc bóng đèn realtime.
3. **Thay đổi nhân vật Blender làm lệch hitbox / bone offset:** Giữ cấu trúc Humanoid chuẩn và tái dùng `CharacterHitboxSetupEditor` (`Never Be Alone → Setup Character Hitboxes`), kiểm tra lại `Def_Hat_01` offset.
4. **Mất đồng bộ trạng thái giữa Unity và AI:** Mọi thông tin mới (ghế ngồi, buổi trong ngày, trí nhớ, `mood`) đều đọc live trực tiếp từ component sở hữu khi `PromptBuilder.BuildSystemPrompt` chạy.

---

## 7. Ghi Chú Chỉnh Sửa Của Bạn

> *(Bạn có thể ghi trực tiếp các yêu cầu thêm/bớt, đổi thứ tự Phase, chọn model TTS, hoặc mô tả phong cách phòng & tính cách Anna ngay bên dưới)*

- **Ưu tiên Phase tiếp theo muốn làm trước:** Phase 8 (`Memory + Affinity`) / Phase 9 (`Animation + Ghế ngồi`) / Khác: ...
- **Phong cách phòng mong muốn:** ...
- **Tính cách Anna mong muốn (persona SFW):** ...
- **Tính năng muốn thêm / bỏ:** ...
