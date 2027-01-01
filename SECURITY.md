# Security Policy — Never Be Alone

## Supported Versions

Security fixes are applied to the active `main` branch of this repository.

| Branch / Release | Supported |
| --- | --- |
| `main` (Unity `6000.7.1f1`) | Yes |
| Older snapshots | No |

---

## Security & Privacy Architecture

**Never Be Alone** is designed around an **offline-first, least-privilege** model:

1. **Local-Only AI Inference:**
   - The LLM client (`LocalLlmClient`) communicates exclusively with local Ollama at `http://localhost:11434/api/chat` and `/api/tags`.
   - No chat transcripts, player names, or memory files are sent to external cloud APIs by default.
2. **Strict AI Action Sandbox (`ActionExecutor`):**
   - LLM output is validated against `AiContractConstants.DecisionJsonSchema`.
   - The AI cannot directly invoke arbitrary Unity methods, reflection, shell commands, or arbitrary `GameObject` mutations. Only explicitly whitelisted gameplay actions (`move_to`, `pick_up`, `put_down`, `give_to_player`, `equip_item`, `unequip_item`) are executed after spatial and state validation (including the `HeldByPlayer` hard-lock).
3. **Local Memory Privacy:**
   - Persistent memory (`anna_memory.json` and `.bak.json`) is stored strictly inside Unity's local `Application.persistentDataPath` on the user's machine and is explicitly excluded from Git via `.gitignore`.
   - Users can inspect or clear all stored memory at any time via the 2-step reset in `ModernChatHUD`.
4. **No Secrets in Source Control:**
   - Environment files (`.env*`), private keys (`*.pem`, `*.key`, `*.pfx`), credentials, and user memory dumps are blocked by `.gitignore` and verified by automated CI checks (`.github/workflows/repo-security-check.yml`).

---

## Reporting a Vulnerability

Please **do not** open public GitHub Issues for security vulnerabilities (such as prompt-injection action bypasses, arbitrary file read/write, unsafe deserialization, or leaked credentials).

Instead, report privately via **GitHub Security Advisories** (`Security → Advisories → Report a vulnerability` on the repository) with:
- A clear description of the issue and potential impact.
- Exact steps to reproduce (scene state, prompt/input, Unity Console output).
- Any suggested fix or mitigation if known.

Reports are reviewed as promptly as possible, and verified issues will be patched on `main` before public disclosure.
