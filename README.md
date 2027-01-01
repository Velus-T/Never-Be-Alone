# Never Be Alone

**Never Be Alone** is an offline-first 3D anime AI companion game built in **Unity 6** for Windows PC. It pairs a **VRM 1.0** character (**Anna**) with a local **Ollama** LLM, strict causal JSON action execution, persistent memory & affinity, Humanoid animations, and direct spatial interaction inside a 3D room—running comfortably within a **4 GB VRAM** laptop GPU budget.

> **Scope & Safety:** Strictly SFW — focused on warm companionship, natural expressions, everyday room interactions, modular clothing/accessories, and offline privacy.

---

## Key Features

- **Offline-First Local AI Dialogue (Ollama):**
  - Streaming NDJSON responses via `http://localhost:11434/api/chat` (`anna-qwen3-4b` / `qwen3:4b-instruct`).
  - Strict causal JSON Schema (`AiContractConstants.DecisionJsonSchema`) separating `emotion`, `reply`, whitelisted `toolCalls`, and optional memory notes.
  - Zero-latency contextual micro-barks (`ContextualBarkBank`) for immediate reactions without waiting for the LLM.
- **Safe, Whitelisted Physical Actions (`ActionExecutor`):**
  - AI cannot manipulate arbitrary scene objects; all physical actions go through 6 validated MVP functions: `move_to`, `pick_up`, `put_down`, `give_to_player`, `equip_item`, and `unequip_item`.
  - Enforces spatial reach checks (`1.05m` XZ), NavMesh path validation, and a hard lock on `HeldByPlayer` items.
- **VRM 1.0 Expressive Character & Attention:**
  - 5-layer priority facial expression controller (`BaseMood`, `IdleAutonomy`, `Thinking`, `Dialogue`, `TouchReaction`) with sequential cross-fade, auto-blink, and an independent viseme channel ready for lip-sync.
  - Contextual gaze tracking (`CharacterAttentionController`) with micro-saccades, smooth body turning, and close-proximity reactions.
  - 5 interactive touch zones (`Head`, `LeftShoulder`, `RightShoulder`, `LeftHand`, `RightHand`) supporting `tap` and `swipe` gestures.
- **Humanoid Animation Pipeline:**
  - Dedicated `Idle` ↔ `Walk` states with dynamic `WalkSpeedMultiplier`, Foot IK, `Body Orientation` alignment, greeting/giving `Bow`, head-pat `Bashful`, and a `Sit` state chain (`StandToSit` → `SitIdle` → `SitToStand`).
- **Persistent Memory & Affinity:**
  - Atomic JSON persistence (`anna_memory.json` with `.tmp` + `.bak.json` safety) tracking player name, affinity (`0–100`), mood, and remembered facts across sessions.
- **Modern uGUI HUD (`ModernChatHUD`):**
  - Streaming chat overlay, live status bar (Anna's hand, equipped item, affinity, memory count), Ollama health badge, Memory Viewer with 2-step reset, Autonomy toggle, and camera presets.

---

## Tech Stack & Requirements

| Component | Version / Requirement |
| --- | --- |
| **OS** | Windows 10 / 11 (64-bit) |
| **Engine** | Unity `6000.7.1f1` (URP `17.7.0`, Input System `6.7.0`, uGUI `2.7.0`) |
| **Character Standard** | UniVRM `0.131.5` (`com.vrmc.gltf`, `com.vrmc.vrm`, MToon10) |
| **Navigation** | `com.unity.ai.navigation` (`NavMeshSurface`) |
| **Local LLM Runtime** | Ollama (`http://localhost:11434`) |
| **Tested Dev Hardware** | RTX 3050 Laptop GPU (`4 GB VRAM`), 32 GB RAM, NVMe SSD |

---

## Quick Start

### 1. Clone & Open in Unity
```bash
git clone https://github.com/Velus-T/Never-Be-Alone.git
```
Open the cloned folder in **Unity Hub** using **Unity `6000.7.1f1`**, then open:
```text
Assets/_Project/Scenes/TestRoom.unity
```

### 2. Start Local Ollama
Make sure Ollama is installed and running locally on `http://localhost:11434`, and ensure your configured model (default: `anna-qwen3-4b`, or update `modelName` on `LocalLlmClient` / `OllamaHealthChecker` in `RoomSystems`) is available:
```bash
ollama list
ollama serve
```

### 3. Play & Interact
Press **Play** in Unity Editor:
- **Chat:** Type in the bottom chat box to talk or ask Anna to move, pick up the cup (`cup_01`), put it on the table, give it to you, or equip/unequip her hat (`hat_01`).
- **Direct Touch:** Left-click (`tap`) or drag (`swipe`) on Anna's head, shoulders, or hands.
- **Place Held Item:** When holding an item Anna gave you, click the table surface to place it back down.
- **Camera:** Right-click drag to orbit, scroll wheel to zoom, or use HUD camera buttons (`Cận cảnh [F]` / `Góc gốc`).

---

## Built-in Unity Editor Tools

Available under the **`Never Be Alone`** top menu bar in Unity Editor:
- **`Never Be Alone → Build Anna Animator Controller`** — Auto-configures Mixamo Humanoid `.fbx` clips in `Assets/_Project/Animations/`, builds `AnnaAnimatorController.controller`, tunes Anna's `NavMeshAgent`, and attaches `CharacterAnimationDriver`.
- **`Never Be Alone → Setup Character Hitboxes`** — Generates the 5 interactive sphere trigger hitboxes on the selected Humanoid character's bones.
- **`Never Be Alone → Swap Anna Model (Anna 1.vrm)`** — One-click VRM model swapper (uses the currently selected `.vrm` asset in Project, or defaults to `Assets/_Project/Models/VRM/Anna 1.vrm`) while preserving all `NeverBeAlone.*` components, `NavMeshAgent`, scene references, AnimatorController, and hitboxes.

---

## Project Structure

```text
Assets/_Project/
├── Animations/          # Mixamo Humanoid FBX clips & AnnaAnimatorController
├── Models/VRM/          # VRM 1.0 character models (Anna.vrm, Anna 1.vrm)
├── Scenes/              # TestRoom.unity
└── Scripts/             # 48 modular C# scripts (SOLID, zero static singletons)
    ├── AI/              # LocalLlmClient, PromptBuilder, AiExpressionBridge, Dialogue/
    ├── ActionSystem/    # ActionExecutor, ActionModels
    ├── Character/       # Expression, LookAt, Attention, AnimationDriver, IdlePose
    ├── Clothing/        # EquipmentManager, SoftClothingBinding
    ├── Editor/          # Animator builder, Hitbox setup, VRM model swapper
    ├── Environment/     # InteractionTarget, PlaceSurface, TargetRegistry, RoomCamera
    ├── Interaction/     # DirectInteractionDetector, HoverDetector, TouchResponder
    ├── Items/           # ItemDefinition, ItemRegistry, WorldItem
    ├── Memory/          # MemoryData, MemoryManager
    ├── NPC/             # NpcMovementController, NpcHandController
    └── UI/              # ModernChatHUD
```

---

## Documentation

- [ARCHITECTURE.md](ARCHITECTURE.md) — System design, data flow, AI safety contracts, and component boundaries.
- [DEVELOPMENT_ROADMAP.md](DEVELOPMENT_ROADMAP.md) — Detailed Phase 1–12 roadmap and progress checklist.
- [CHANGELOG.md](CHANGELOG.md) — Milestone commit history and current unreleased work.
- [CONTRIBUTING.md](CONTRIBUTING.md) — Coding rules, Git workflow, and how to extend items/animations/models.

---

## License & Third-Party Assets

- Project source code is licensed under the [MIT License](LICENSE).
- Third-party VRM character models (`Assets/_Project/Models/VRM/`) and Mixamo animations (`Assets/_Project/Animations/`) remain subject to their respective original creators' licenses and terms of use.
