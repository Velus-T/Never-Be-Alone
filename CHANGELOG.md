# Changelog

All notable changes to **Never Be Alone** are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

---

## [Unreleased] — Phase 9: Humanoid Animation & VRM Model Pipeline

### Added
- Imported 10 Mixamo Humanoid `.fbx` animation clips (`Idle`, `Catwalk Walk Forward/Start/Stop/Turn`, `Bashful`, `Quick Formal Bow`, `Stand To Sit`, `Female Sitting Pose`, `Sit To Stand`).
- `CharacterAnimationDriver.cs` implementing `ICharacterGestureHook` with dynamic `WalkSpeedMultiplier`, greeting/giving `Bow`, head-pat `Bashful`, and `IsSitting` / `RightArmHold` support.
- `CharacterAnimatorSetupEditor.cs` (`Never Be Alone → Build Anna Animator Controller`) with automatic Humanoid rig setup, `Body Orientation` yaw alignment, `Feet` Y-height baking, dedicated `Idle` ↔ `Walk` transitions, and `NavMeshAgent` locomotion tuning.
- `AnnaModelSwapEditor.cs` (`Never Be Alone → Swap Anna Model (Anna 1.vrm)`) for one-click VRM 1.0 model swapping while preserving gameplay components, scene references, AnimatorController, and 5 touch hitboxes.
- Added `Anna 1.vrm` character model.
- Added GitHub repository documentation (`README.md`, `ARCHITECTURE.md`, `CONTRIBUTING.md`, `CHANGELOG.md`, `LICENSE`, and `.github/` templates).

### Changed
- `CharacterExpressionController.cs`: Switched to sequential fade-out before fade-in so opposing VRM blendshapes no longer distort the face during rapid transitions.
- `CharacterTouchResponder.cs` & `ContextualBarkBank.cs`: Softened shoulder-touch reaction from harsh `surprised` (`0.85f`) to a natural gentle smile (`happy` / `relaxed`).
- `NpcMovementController.cs`: Upgraded stationary facing rotation to `Mathf.SmoothDampAngle` for smooth ease-in/ease-out turns.
- `DialogueOrchestrator.cs`: Updated `FindSceneHooks<T>()` so scene-wide `ICharacterGestureHook` and `ISpeechSynthesisHook` components are discovered cleanly.

---

## [Phase 8] — `7777911`

### Added
- Full dialogue orchestration pipeline: `DialogueOrchestrator`, `DialogueModels`, `IDialogueHooks`, `ContextualBarkBank`, `JsonReplyStreamExtractor`, `DialogueOutputValidator`, `PhysicalIntentClassifier`, `ConversationSessionStore`.
- Persistent memory & affinity system (`MemoryData`, `MemoryManager`) with atomic `.tmp` + `.bak.json` saves.
- MiSide-inspired gaze & interaction polish: `CharacterAttentionController`, `RoomCameraController`, `InteractionHoverDetector`, `WorldEventFeed`, `OllamaHealthChecker`.
- Streaming HUD upgrades, Ollama status badge, Memory Viewer with 2-step reset, and Autonomy toggle in `ModernChatHUD`.

### Fixed
- Removed hardcoded example prompt leakage from `PromptBuilder.cs`, added live Anna posture/location summary, and protected room state + recent events from system prompt truncation.

---

## [Phases 1–7] — `c5d277e` → `c16d8ba`

- **Phase 7 (`1da3766` → `c16d8ba`):** `ModernChatHUD` uGUI overlay, `AiExpressionBridge`, strict JSON Schema, `NpcAutonomousController`, removed legacy `SimpleChatUI`, cleared `CS0618` warnings.
- **Phase 6 (`448a190` → `060650a`):** Local Ollama `LocalLlmClient`, dynamic `PromptBuilder`, `ActionExecutor` batching & `HeldByPlayer` hard-lock, `PlayerSurfacePlaceController`, `Def_Cup_01`.
- **Phase 5 (`3f8f56b`):** Input System raycast touch detection (`DirectInteractionDetector`, `CharacterTouchResponder`, `tap`/`swipe`).
- **Phase 4 (`b7f3f15`):** Modular equipment system (`EquipmentManager`, `SoftClothingBinding`, `Def_Hat_01`).
- **Phase 3 (`b029e8d`):** NavMesh movement (`NpcMovementController`), item & surface registries, `NpcHandController`.
- **Phase 2 (`31d431d`):** `Anna.vrm` integration, `CharacterExpressionController`, `CharacterLookAtController`, `CharacterIdlePose`, 5 touch hitboxes.
- **Phase 1 (`c5d277e`):** Unity 6 URP, UniVRM `0.131.5`, MToon10 Outline, AI Navigation, `TestRoom` 6×6m scene.
