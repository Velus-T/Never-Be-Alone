# Contributing to Never Be Alone

Thanks for your interest in improving **Never Be Alone**! Because this is a Unity 6 + offline AI project targeting modest laptop GPUs (`4 GB VRAM`), please follow the architecture and workflow rules below.

---

## Engineering Principles

1. **Modular OOP / SOLID:** Keep each C# script focused on a single responsibility. Never create god-classes (`NPCController`) or static global singletons.
2. **Strict AI Safety Boundary:** Never let LLM output directly reference or mutate arbitrary Unity GameObjects. All physical actions must go through `ActionExecutor` and `AiContractConstants`.
3. **VRAM Budget (`<= 4 GB`):** Do not add heavy GPU-bound side models. Auxiliary features (memory, SFX, future TTS/lip-sync) should stay CPU-friendly.
4. **SFW Scope:** All dialogue personas, interactions, and assets must remain strictly SFW.
5. **Preserve Debug Testers & Safeguards:** Keep existing `*DebugTester` scripts intact and preserve the `HeldByPlayer` hard-lock in `NpcHandController` / `ActionExecutor`.

---

## Git & Unity Hygiene

- **Always commit `.meta` files** alongside any added, moved, or renamed Unity assets.
- **Never commit** `Library/`, `Temp/`, `Logs/`, `UserSettings/`, or `.csproj`/`.sln` files (already excluded in `.gitignore`).
- **Commit Messages:** Use [Conventional Commits](https://www.conventionalcommits.org/):
  - `feat(phase9): add sit_on and stand_up actions with SeatSpot`
  - `fix(character): prevent opposing VRM expressions from blending simultaneously`
  - `docs: sync DEVELOPMENT_ROADMAP with Phase 9 progress`
- **Verify Before Opening a PR:** Clearly state what was **implemented**, **compiled in Unity 6**, and **tested in Play Mode**.

---

## Common Extension Workflows

### Adding a New VRM 1.0 Character Model
1. Copy the `.vrm` file into `Assets/_Project/Models/VRM/`.
2. Wait for UniVRM `0.131.5` to finish importing.
3. Select the `.vrm` asset in the Project window and run **`Never Be Alone → Swap Anna Model (Anna 1.vrm)`**.
4. Save `TestRoom.unity` (`Ctrl+S`) and verify `Humanoid (Script)` has zero missing bone warnings before testing in Play Mode.

### Adding New Mixamo Humanoid Animations
1. Download FBX (`Without Skin`, `30 fps`, `In Place` for locomotion) into `Assets/_Project/Animations/`.
2. Run **`Never Be Alone → Build Anna Animator Controller`** to auto-configure Humanoid rig, `Body Orientation`, `Feet` height baking, and controller transitions.
3. Save the scene and test transitions in Play Mode.
