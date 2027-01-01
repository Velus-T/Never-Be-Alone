# Architecture — Never Be Alone

Never Be Alone follows strict **Modular OOP / SOLID** principles: every script owns a single responsibility, there is no monolithic `NPCController`, and there are no static global singletons. Dependencies are injected via Inspector fields with safe scene-level auto-resolution fallbacks.

---

## High-Level System Flow

```mermaid
flowchart TD
    Player[Player Input: Chat / Touch / Click Surface] --> HUD[ModernChatHUD]
    Player --> Touch[DirectInteractionDetector]
    Player --> Surface[PlayerSurfacePlaceController]

    Touch --> TouchResp[CharacterTouchResponder]
    Touch --> Anim[CharacterAnimationDriver]
    Touch --> Orch[DialogueOrchestrator]
    HUD --> Orch

    Orch --> Prompt[PromptBuilder]
    Memory[MemoryManager] --> Prompt
    Events[WorldEventFeed] --> Prompt
    Registries[ItemRegistry / TargetRegistry / NpcMovement] --> Prompt

    Prompt --> LLM[LocalLlmClient - Ollama NDJSON]
    LLM --> Stream[JsonReplyStreamExtractor]
    Stream --> HUD
    LLM --> Val[DialogueOutputValidator]

    Val --> ExprBridge[AiExpressionBridge]
    Val --> Memory
    Val --> Exec[ActionExecutor]
    Val --> Anim

    ExprBridge --> Expr[CharacterExpressionController]
    TouchResp --> Expr
    Exec --> Move[NpcMovementController]
    Exec --> Hand[NpcHandController]
    Exec --> Equip[EquipmentManager]
```

---

## Core Subsystems

### 1. Dialogue & Local LLM Pipeline (`Scripts/AI/`)
- **`DialogueOrchestrator`:** Coordinates player chat turns, proactive turns, streaming UI updates, validation, expression hooks, gesture hooks (`ICharacterGestureHook`), and speech hooks (`ISpeechSynthesisHook`).
- **`PromptBuilder`:** Dynamically composes the live system prompt from four grounded sources:
  1. Persona & strict SFW companion rules.
  2. Live room & posture state (items, surfaces, equipment, Anna's current location/posture via `NpcMovementController`).
  3. Recent room/touch events (`WorldEventFeed`).
  4. Persistent memory & affinity tier (`MemoryManager`).
  - Protects live room state and recent events from `maxSystemPromptCharacters` truncation so the model never hallucinates object states.
- **`LocalLlmClient` & `AiContractConstants`:** Sends requests to Ollama `/api/chat` with `DecisionJsonSchema` enforcing structured JSON (`emotion`, `reply`, `toolCalls`, optional `zMemoryNote`, `zPlayerName`).
- **`ContextualBarkBank`:** Zero-latency micro-utterances for touches and action completions without invoking the LLM.

### 2. Whitelisted Physical Action System (`Scripts/ActionSystem/`)
The AI is strictly sandboxed from arbitrary GameObjects. `ActionExecutor` only accepts 6 whitelisted functions:

| Function | Purpose | Key Safeguards |
| --- | --- | --- |
| `move_to` | Move Anna to a registered `InteractionTarget` | NavMesh path validation (`PathComplete`) |
| `pick_up` | Pick up a `WorldItem` into Anna's right hand | Auto-approach if needed, `1.05m` XZ reach check, hard-blocks `HeldByPlayer` |
| `put_down` | Place held item on a `PlaceSurface` | Verifies item is held and surface has valid placement point |
| `give_to_player` | Hand held item to player (`PlayerReceivePoint`) | Sets `ItemState.HeldByPlayer`, triggers bow gesture |
| `equip_item` | Equip `HardAccessory` or `SoftClothing` | Validates `ItemDefinition` equipment slot |
| `unequip_item` | Remove equipped item back to hand/surface | Prevents orphaned references |

### 3. Character Expression & Attention (`Scripts/Character/`)
- **`CharacterExpressionController`:** Manages VRM 1.0 `Vrm10Instance.Runtime.Expression` across **5 priority layers**:
  `BaseMood (0)` < `IdleAutonomy (1)` < `Thinking (2)` < `Dialogue (3)` < `TouchReaction (4)`.
  - Uses sequential fade-out before fade-in (`UpdateExpressionCrossFade`) so opposite VRM blendshapes (e.g., `surprised` vs `relaxed`) never distort the face simultaneously.
  - Runs independent auto-blink and a dedicated mouth/viseme channel (`aa`, `ih`, `ou`, `ee`, `oh`) ready for lip-sync.
- **`CharacterAttentionController`:** Drives a smoothed virtual LookAt proxy with micro-saccades, contextual focal points (player camera, target items, movement), and close-proximity reactions.

### 4. Humanoid Animation Pipeline (`Scripts/Character/`, `Scripts/Editor/`)
- **`CharacterAnimationDriver`:** Implements `ICharacterGestureHook`, translates `NavMeshAgent` speed into `Speed` + `WalkSpeedMultiplier`, drives `IsSitting` and `RightArmHold`, triggers greeting/giving `Bow`, and plays `Bashful` on head-pat (`Head` + `swipe`).
- **`CharacterAnimatorSetupEditor`:** One-click builder that configures Humanoid FBX clips (`Body Orientation` yaw alignment, `Feet` Y-height baking, `iKOnFeet = true`), creates dedicated `Idle` ↔ `Walk` states (avoiding Unity 1D BlendTree cycle time-warping between long Idle and short Walk clips), and wires the `Sit` chain and one-shot gestures.
- **`CharacterIdlePose`:** Procedural fallback that automatically yields whenever a real `RuntimeAnimatorController` is assigned.

### 5. Persistent Memory (`Scripts/Memory/`)
- **`MemoryManager` & `MemoryData`:** Persists player name, `affinity` (`0–100`), `currentMood`, interaction counters, and up to 25 short facts to `Application.persistentDataPath/anna_memory.json` using atomic `.tmp` writes and `.bak.json` recovery.
