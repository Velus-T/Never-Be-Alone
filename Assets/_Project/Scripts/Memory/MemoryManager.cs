using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.AI;
using NeverBeAlone.Environment;
using NeverBeAlone.Interaction;
using NeverBeAlone.Items;

namespace NeverBeAlone.Memory
{
    /// <summary>
    /// Loads, updates, scores, and safely saves Anna's persistent hybrid memory (player profile,
    /// core preferences, episodic facts, rolling conversation summary, affinity, and mood) to disk.
    /// Uses atomic temp-file writes with a backup file so sudden shutdowns do not corrupt memory.
    /// </summary>
    [DisallowMultipleComponent]
    public class MemoryManager : MonoBehaviour
    {
        private const string FileName = "anna_memory.json";
        private const string BackupFileName = "anna_memory.bak.json";

        [Header("Dependencies (Auto-resolved if empty)")]
        [SerializeField] private LocalLlmClient llmClient;
        [SerializeField] private ActionExecutor actionExecutor;
        [SerializeField] private DirectInteractionDetector interactionDetector;
        [SerializeField] private PlayerSurfacePlaceController surfacePlaceController;
        [SerializeField] private ConversationSessionStore sessionStore;

        [Header("Affinity Tuning")]
        [SerializeField] private int headSwipeGain = 2;
        [SerializeField] private int headTapGain = 1;
        [SerializeField] private int handTouchGain = 1;
        [SerializeField] private int giveItemGain = 2;
        [SerializeField] private int equipItemGain = 1;
        [SerializeField] private int warmChatGain = 1;
        [SerializeField, Min(1f)] private float touchAffinityCooldownSeconds = 8f;
        [SerializeField, Min(5f)] private float chatAffinityCooldownSeconds = 25f;

        private MemoryData _data = new MemoryData();
        private float _lastTouchAffinityTime = -999f;
        private float _lastChatAffinityTime = -999f;
        private bool _isDirty;

        public MemoryData Data => _data;
        public string MemoryFilePath => Path.Combine(Application.persistentDataPath, FileName);
        private string BackupFilePath => Path.Combine(Application.persistentDataPath, BackupFileName);

        public event Action<MemoryData> OnMemoryChanged;

        private void Awake()
        {
            ResolveDependencies();
            Load();
        }

        private void OnEnable()
        {
            ResolveDependencies();

            if (llmClient != null)
            {
                llmClient.OnReplyReceived += HandleReplyReceived;
                llmClient.OnEmotionReceived += HandleEmotionReceived;
            }

            if (actionExecutor != null)
            {
                actionExecutor.OnActionCompleted += HandleActionCompleted;
            }

            if (interactionDetector != null)
            {
                interactionDetector.OnInteractionDetected += HandlePlayerTouch;
            }

            if (surfacePlaceController != null)
            {
                surfacePlaceController.OnPlayerPlacedItem += HandlePlayerPlacedItem;
            }
        }

        private void OnDisable()
        {
            if (llmClient != null)
            {
                llmClient.OnReplyReceived -= HandleReplyReceived;
                llmClient.OnEmotionReceived -= HandleEmotionReceived;
            }

            if (actionExecutor != null)
            {
                actionExecutor.OnActionCompleted -= HandleActionCompleted;
            }

            if (interactionDetector != null)
            {
                interactionDetector.OnInteractionDetected -= HandlePlayerTouch;
            }

            if (surfacePlaceController != null)
            {
                surfacePlaceController.OnPlayerPlacedItem -= HandlePlayerPlacedItem;
            }
        }

        private void OnApplicationQuit()
        {
            _data.lastSessionIso = DateTime.UtcNow.ToString("o");
            SaveNow();
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus && _isDirty)
            {
                SaveNow();
            }
        }

        public void Load()
        {
            if (TryReadFile(MemoryFilePath, out MemoryData loaded) ||
                TryReadFile(BackupFilePath, out loaded))
            {
                _data = loaded;
                _data.ClampValues();
                MigratePreferencesFromExistingFacts();
                Debug.Log($"[MemoryManager] Đã nạp trí nhớ: affinity={_data.affinity}, mood={_data.currentMood}, prefs={_data.preferences.Count}, facts={_data.facts.Count}.");
            }
            else
            {
                _data = new MemoryData();
                _data.lastSessionIso = DateTime.UtcNow.ToString("o");
                SaveNow();
                Debug.Log("[MemoryManager] Khởi tạo file trí nhớ mới tại: " + MemoryFilePath);
            }

            OnMemoryChanged?.Invoke(_data);
        }

        public void SaveNow()
        {
            try
            {
                _data.ClampValues();
                _data.lastSessionIso = DateTime.UtcNow.ToString("o");

                string directory = Path.GetDirectoryName(MemoryFilePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                string json = JsonUtility.ToJson(_data, true);
                string tempPath = MemoryFilePath + ".tmp";

                File.WriteAllText(tempPath, json);

                if (File.Exists(MemoryFilePath))
                {
                    File.Copy(MemoryFilePath, BackupFilePath, true);
                }

                if (File.Exists(MemoryFilePath))
                {
                    File.Delete(MemoryFilePath);
                }

                File.Move(tempPath, MemoryFilePath);
                _isDirty = false;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MemoryManager] Không thể lưu trí nhớ: {ex.Message}");
            }
        }

        public void ResetMemory()
        {
            _data = new MemoryData();
            _data.lastSessionIso = DateTime.UtcNow.ToString("o");
            if (sessionStore != null)
            {
                sessionStore.ClearSession();
            }
            SaveNow();
            Debug.Log("[MemoryManager] Đã xóa và đặt lại trí nhớ.");
            OnMemoryChanged?.Invoke(_data);
        }

        public void SetRollingSessionSummary(string rollingSummary)
        {
            if (string.IsNullOrWhiteSpace(rollingSummary))
            {
                return;
            }

            string trimmed = rollingSummary.Trim();
            if (string.Equals(_data.recentSummary, trimmed, StringComparison.Ordinal))
            {
                return;
            }

            _data.recentSummary = trimmed;
            _isDirty = true;
            SaveNow();
            OnMemoryChanged?.Invoke(_data);
        }

        public void AddAffinity(int delta, string reason = "")
        {
            if (delta == 0)
            {
                return;
            }

            int before = _data.affinity;
            _data.affinity = Mathf.Clamp(_data.affinity + delta, MemoryData.MinAffinity, MemoryData.MaxAffinity);
            if (_data.affinity == before)
            {
                return;
            }

            _isDirty = true;
            SaveNow();
            Debug.Log($"[MemoryManager] Affinity {before} -> {_data.affinity} ({reason}).");
            OnMemoryChanged?.Invoke(_data);
        }

        public void SetMood(string mood)
        {
            if (string.IsNullOrWhiteSpace(mood))
            {
                return;
            }

            string normalized = AiContractConstants.NormalizeEmotion(mood);
            if (_data.currentMood == normalized)
            {
                return;
            }

            _data.currentMood = normalized;
            _isDirty = true;
            SaveNow();
            OnMemoryChanged?.Invoke(_data);
        }

        public void SetPlayerName(string playerName)
        {
            if (string.IsNullOrWhiteSpace(playerName))
            {
                return;
            }

            string trimmed = playerName.Trim().Trim('"', '\'', '.', ',');
            if (trimmed.Length < 2 || trimmed.Length > 32)
            {
                return;
            }

            if (string.Equals(trimmed, "anh", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "bạn", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "người chơi", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "anna", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (string.Equals(_data.playerName, trimmed, StringComparison.Ordinal))
            {
                return;
            }

            _data.playerName = trimmed;
            _isDirty = true;
            SaveNow();
            Debug.Log($"[MemoryManager] Đã lưu tên người chơi: '{_data.playerName}'.");
            OnMemoryChanged?.Invoke(_data);
        }

        public void AddFact(string note)
        {
            if (string.IsNullOrWhiteSpace(note))
            {
                return;
            }

            string trimmed = NormalizeFact(note);
            if (trimmed.Length < 4 || IsTransientOrNoiseFact(trimmed))
            {
                return;
            }

            if (trimmed.Length > 180)
            {
                trimmed = trimmed.Substring(0, 180).TrimEnd();
            }

            bool isPreference = LooksLikePreference(trimmed);
            if (isPreference)
            {
                UpsertIntoList(_data.preferences, trimmed, MemoryData.MaxPreferences);
            }

            bool changed = UpsertIntoList(_data.facts, trimmed, MemoryData.MaxFacts);
            if (changed || isPreference)
            {
                _data.ClampValues();
                _isDirty = true;
                SaveNow();
                Debug.Log($"[MemoryManager] Đã ghi nhớ fact: '{trimmed}'.");
                OnMemoryChanged?.Invoke(_data);
            }
        }

        /// <summary>
        /// Selects up to maxCount facts most relevant to the current user message (keyword overlap + recency)
        /// so prompt memory stays compact within the 4B token budget.
        /// </summary>
        public List<string> GetRelevantFacts(string queryText, int maxCount = 5, bool excludeExplicitAdult = false)
        {
            List<string> results = new List<string>(maxCount);
            if (_data.facts == null || _data.facts.Count == 0 || maxCount <= 0)
            {
                return results;
            }

            string[] queryTokens = TokenizeLower(queryText);
            List<(string fact, float score)> scored = new List<(string, float)>(_data.facts.Count);

            int total = _data.facts.Count;
            for (int i = 0; i < total; i++)
            {
                string fact = _data.facts[i];
                if (string.IsNullOrWhiteSpace(fact))
                {
                    continue;
                }

                if (excludeExplicitAdult && ContainsExplicitAdultKeywords(fact))
                {
                    continue;
                }

                float recencyScore = (float)(i + 1) / total; // 0..1
                float keywordScore = ComputeOverlapScore(fact, queryTokens);
                float preferenceBonus = LooksLikePreference(fact) ? 0.35f : 0f;
                scored.Add((fact, recencyScore + keywordScore * 1.8f + preferenceBonus));
            }

            scored.Sort((a, b) => b.score.CompareTo(a.score));
            int take = Mathf.Min(maxCount, scored.Count);
            for (int i = 0; i < take; i++)
            {
                results.Add(scored[i].fact);
            }

            return results;
        }

        public string GetAffinityTierLabel()
        {
            if (_data.affinity < 30) return "mới quen";
            if (_data.affinity < 60) return "thân thiện";
            if (_data.affinity < 85) return "gắn bó";
            return "rất thân thiết";
        }

        public string GetAffinityBehaviorGuidance(bool sfwOnly = false)
        {
            if (_data.affinity < 30)
            {
                return "Mới quen: dịu dàng, lễ phép, hơi ngại ngùng đáng yêu.";
            }

            if (_data.affinity < 60)
            {
                return "Thân thiện: nói chuyện tự nhiên, ấm áp, hay mỉm cười và quan tâm cảm xúc của anh.";
            }

            if (_data.affinity < 85)
            {
                return "Gắn bó: tình cảm, dịu dàng, hay làm nũng nhẹ nhàng và nhớ kỹ thói quen của anh.";
            }

            return "Rất thân thiết: quấn quýt, ngọt ngào, luôn tin tưởng và quan tâm chăm sóc anh.";
        }

        public static bool ContainsExplicitAdultKeywords(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            // Optional local keyword filter file (excluded from Git via *.local.txt)
            string filterPath = Path.Combine(Application.persistentDataPath, "anna_filter.local.txt");
            if (!File.Exists(filterPath))
            {
                return false;
            }

            try
            {
                string lower = text.ToLowerInvariant();
                string[] markers = File.ReadAllLines(filterPath);
                for (int i = 0; i < markers.Length; i++)
                {
                    string marker = markers[i] != null ? markers[i].Trim().ToLowerInvariant() : string.Empty;
                    if (marker.Length > 0 && lower.Contains(marker))
                    {
                        return true;
                    }
                }
            }
            catch
            {
                return false;
            }

            return false;
        }

        private void HandleReplyReceived(string _)
        {
            _data.totalConversations++;
            _isDirty = true;
            SaveNow();
        }

        private void HandleEmotionReceived(string emotion)
        {
            if (string.IsNullOrWhiteSpace(emotion))
            {
                return;
            }

            string normalized = AiContractConstants.NormalizeEmotion(emotion);
            SetMood(normalized);

            if ((normalized == AiContractConstants.EmotionHappy || normalized == AiContractConstants.EmotionRelaxed) &&
                Time.unscaledTime - _lastChatAffinityTime >= chatAffinityCooldownSeconds)
            {
                _lastChatAffinityTime = Time.unscaledTime;
                AddAffinity(warmChatGain, $"trò chuyện tích cực ({normalized})");
            }
        }

        private void HandleActionCompleted(ActionResult result)
        {
            if (result == null || result.status != ActionStatus.Completed.ToString())
            {
                return;
            }

            if (result.functionName == AiContractConstants.FnGiveToPlayer)
            {
                AddAffinity(giveItemGain, "đưa đồ cho người chơi");
            }
            else if (result.functionName == AiContractConstants.FnEquipItem)
            {
                AddAffinity(equipItemGain, "trang bị vật phẩm");
            }
        }

        private void HandlePlayerTouch(CharacterHitboxZone zone, PlayerInteractionEvent evt)
        {
            if (zone == null)
            {
                return;
            }

            _data.totalTouches++;
            _isDirty = true;

            if (Time.time - _lastTouchAffinityTime < touchAffinityCooldownSeconds)
            {
                return;
            }

            int delta = 0;
            if (zone.Zone == TouchZone.Head)
            {
                delta = evt.interactionType == "swipe" ? headSwipeGain : headTapGain;
            }
            else if (zone.Zone == TouchZone.LeftHand || zone.Zone == TouchZone.RightHand)
            {
                delta = handTouchGain;
            }

            if (delta > 0)
            {
                _lastTouchAffinityTime = Time.time;
                AddAffinity(delta, $"chạm {zone.Zone} ({evt.interactionType})");
            }
        }

        private void HandlePlayerPlacedItem(WorldItem item, PlaceSurface surface)
        {
            if (item == null || surface == null)
            {
                return;
            }

            if (Time.time - _lastTouchAffinityTime >= touchAffinityCooldownSeconds)
            {
                _lastTouchAffinityTime = Time.time;
                AddAffinity(1, $"người chơi đặt lại '{item.ItemId}' lên bàn");
            }
        }

        private void MigratePreferencesFromExistingFacts()
        {
            if (_data.facts == null)
            {
                return;
            }

            for (int i = 0; i < _data.facts.Count; i++)
            {
                string f = _data.facts[i];
                if (!string.IsNullOrWhiteSpace(f) && LooksLikePreference(f))
                {
                    UpsertIntoList(_data.preferences, f, MemoryData.MaxPreferences);
                }
            }
        }

        private static bool UpsertIntoList(List<string> list, string item, int maxCap)
        {
            for (int i = 0; i < list.Count; i++)
            {
                string existing = list[i];
                if (string.Equals(existing, item, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                if (item.IndexOf(existing, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    list[i] = item;
                    return true;
                }

                if (existing.IndexOf(item, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return false;
                }
            }

            list.Add(item);
            while (list.Count > maxCap)
            {
                list.RemoveAt(0);
            }

            return true;
        }

        private static bool LooksLikePreference(string fact)
        {
            string lower = fact.ToLowerInvariant();
            return lower.Contains("thích") ||
                   lower.Contains("ghét") ||
                   lower.Contains("dị ứng") ||
                   lower.Contains("gu ") ||
                   lower.Contains("thói quen");
        }

        private static string[] TokenizeLower(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return Array.Empty<string>();
            }

            char[] seps = { ' ', ',', '.', '!', '?', ';', ':', '"', '\'', '(', ')' };
            string[] parts = text.ToLowerInvariant().Split(seps, StringSplitOptions.RemoveEmptyEntries);
            List<string> filtered = new List<string>(parts.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length >= 3 && parts[i] != "anh" && parts[i] != "của" && parts[i] != "cho")
                {
                    filtered.Add(parts[i]);
                }
            }

            return filtered.ToArray();
        }

        private static float ComputeOverlapScore(string fact, string[] queryTokens)
        {
            if (queryTokens == null || queryTokens.Length == 0)
            {
                return 0f;
            }

            string lowerFact = fact.ToLowerInvariant();
            int hits = 0;
            for (int i = 0; i < queryTokens.Length; i++)
            {
                if (lowerFact.IndexOf(queryTokens[i], StringComparison.Ordinal) >= 0)
                {
                    hits++;
                }
            }

            return (float)hits / queryTokens.Length;
        }

        private static string NormalizeFact(string raw)
        {
            string s = raw.Trim().Replace("\r", " ").Replace("\n", " ");
            while (s.Contains("  "))
            {
                s = s.Replace("  ", " ");
            }

            s = s.Trim(' ', '-', '*', '•', '.', '!', ';');

            string[] conversationalTails = { ", em nhớ đó", ", em nhớ rồi", ", em sẽ nhớ", ", em cảm thấy" };
            foreach (string tail in conversationalTails)
            {
                int idx = s.IndexOf(tail, StringComparison.OrdinalIgnoreCase);
                if (idx > 3)
                {
                    s = s.Substring(0, idx).Trim(' ', ',', '.');
                }
            }

            return s;
        }

        private static bool IsTransientOrNoiseFact(string normalizedFact)
        {
            string lower = normalizedFact.ToLowerInvariant();

            string[] noisePatterns =
            {
                "muốn uống nước",
                "đưa cốc",
                "lấy cốc",
                "đội mũ",
                "tháo mũ",
                "đặt lên bàn",
                "gọi em là anna",
                "tên em là anna",
                "chào em",
                "vừa nứng",
                "đang cảm thấy"
            };

            foreach (string pattern in noisePatterns)
            {
                if (lower.Contains(pattern))
                {
                    return true;
                }
            }

            return false;
        }

        private bool TryReadFile(string path, out MemoryData data)
        {
            data = null;
            if (!File.Exists(path))
            {
                return false;
            }

            try
            {
                string json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return false;
                }

                MemoryData parsed = JsonUtility.FromJson<MemoryData>(json);
                if (parsed == null)
                {
                    return false;
                }

                data = parsed;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MemoryManager] Không đọc được '{path}': {ex.Message}");
                return false;
            }
        }

        private void ResolveDependencies()
        {
            if (llmClient == null) llmClient = GetComponent<LocalLlmClient>();
            if (actionExecutor == null) actionExecutor = GetComponent<ActionExecutor>();
            if (interactionDetector == null) interactionDetector = GetComponent<DirectInteractionDetector>();
            if (surfacePlaceController == null) surfacePlaceController = GetComponent<PlayerSurfacePlaceController>();
            if (sessionStore == null) sessionStore = GetComponent<ConversationSessionStore>();
        }
    }
}
