using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace NeverBeAlone.AI
{
    public enum OllamaConnectionStatus
    {
        Checking,
        Ready,
        TemplateBroken,
        ModelMissing,
        Offline
    }

    /// <summary>
    /// Non-blocking startup and on-demand health checker for the local Ollama daemon (/api/tags + /api/show).
    /// Verifies daemon reachability, model installation, AND whether the model's Modelfile template
    /// properly includes ChatML system/messages blocks (catching broken '{{ .Prompt }}' community uploads).
    /// </summary>
    [DisallowMultipleComponent]
    public class OllamaHealthChecker : MonoBehaviour
    {
        [SerializeField] private LocalLlmClient llmClient;
        [SerializeField] private string tagsEndpointUrl = "http://localhost:11434/api/tags";
        [SerializeField] private string showEndpointUrl = "http://localhost:11434/api/show";
        [SerializeField, Min(2)] private int checkTimeoutSeconds = 4;
        [SerializeField] private bool autoFallbackFromBrokenTemplate = true;
        [SerializeField] private string preferredCompanionModel = "anna-qwen3-4b";

        private readonly List<string> _availableModels = new List<string>();
        private OllamaConnectionStatus _status = OllamaConnectionStatus.Checking;
        private string _statusMessage = "Đang kiểm tra Ollama...";
        private bool _isChecking;
        private bool _hasCompletedInitialCheck;

        public OllamaConnectionStatus Status => _status;
        public string StatusMessage => _statusMessage;
        public IReadOnlyList<string> AvailableModels => _availableModels;

        public event Action<OllamaConnectionStatus, string> OnStatusChanged;

        private void Awake()
        {
            if (llmClient == null)
            {
                llmClient = GetComponent<LocalLlmClient>();
            }
        }

        private void Start()
        {
            CheckHealth();
        }

        public async void CheckHealth()
        {
            await CheckHealthAsync();
        }

        public void MarkVerifiedOnline()
        {
            if (_status == OllamaConnectionStatus.Offline || _status == OllamaConnectionStatus.Checking)
            {
                SetStatus(OllamaConnectionStatus.Ready, "AI Sẵn sàng");
            }
        }

        public async Task CheckHealthAsync()
        {
            if (_isChecking)
            {
                return;
            }

            _isChecking = true;
            SetStatus(OllamaConnectionStatus.Checking, "Đang kiểm tra Ollama...");

            try
            {
                using (UnityWebRequest request = UnityWebRequest.Get(tagsEndpointUrl))
                {
                    request.timeout = checkTimeoutSeconds;
                    UnityWebRequestAsyncOperation op = request.SendWebRequest();
                    while (!op.isDone)
                    {
                        await Task.Yield();
                    }

                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        SetStatus(OllamaConnectionStatus.Offline, "Ollama chưa chạy (mở Ollama để chat)");
                        return;
                    }

                    string json = request.downloadHandler.text;
                    OllamaTagsResponse parsed = JsonUtility.FromJson<OllamaTagsResponse>(json);
                    _availableModels.Clear();

                    if (parsed?.models != null)
                    {
                        foreach (OllamaModelEntry entry in parsed.models)
                        {
                            if (entry != null && !string.IsNullOrWhiteSpace(entry.name))
                            {
                                _availableModels.Add(entry.name.Trim());
                            }
                        }
                    }
                }

                string configuredModel = llmClient != null ? llmClient.ModelName : string.Empty;

                // If preferred uncensored ChatML model (anna-qwen3-4b) is installed, auto-select it on startup
                // when the open scene still holds an older default model tag.
                if (llmClient != null &&
                    !string.IsNullOrWhiteSpace(preferredCompanionModel) &&
                    IsModelInstalled(preferredCompanionModel) &&
                    !string.Equals(NormalizeTag(configuredModel), NormalizeTag(preferredCompanionModel), StringComparison.OrdinalIgnoreCase) &&
                    (string.IsNullOrWhiteSpace(configuredModel) ||
                     configuredModel.IndexOf("abliterated", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     string.Equals(NormalizeTag(configuredModel), "qwen3:4b-instruct", StringComparison.OrdinalIgnoreCase)))
                {
                    // Only auto-upgrade on initial check so manual badge cycling still works freely.
                    if (!_hasCompletedInitialCheck)
                    {
                        llmClient.SetModelName(preferredCompanionModel);
                        configuredModel = llmClient.ModelName;
                    }
                }
                _hasCompletedInitialCheck = true;
                if (!string.IsNullOrWhiteSpace(configuredModel) && !IsModelInstalled(configuredModel))
                {
                    if (autoFallbackFromBrokenTemplate && TrySelectHealthyInstalledModel(out string fallbackInstalled))
                    {
                        llmClient.SetModelName(fallbackInstalled);
                        SetStatus(OllamaConnectionStatus.Ready, $"Đã tự chuyển sang '{ShortenModelName(fallbackInstalled)}'");
                        return;
                    }

                    SetStatus(OllamaConnectionStatus.ModelMissing, $"Thiếu model '{ShortenModelName(configuredModel)}'");
                    return;
                }

                if (!string.IsNullOrWhiteSpace(configuredModel))
                {
                    bool templateValid = await IsChatTemplateHealthyAsync(configuredModel);
                    if (!templateValid)
                    {
                        if (autoFallbackFromBrokenTemplate && TrySelectHealthyInstalledModel(out string healthyAlt, configuredModel))
                        {
                            Debug.LogWarning($"[OllamaHealth] Model '{configuredModel}' thiếu ChatML System Template. Tự chuyển sang '{healthyAlt}'.");
                            llmClient.SetModelName(healthyAlt);
                            SetStatus(OllamaConnectionStatus.Ready, $"Đã dùng '{ShortenModelName(healthyAlt)}' (chuẩn ChatML)");
                            return;
                        }

                        SetStatus(
                            OllamaConnectionStatus.TemplateBroken,
                            $"Model '{ShortenModelName(configuredModel)}' lỗi TEMPLATE (mất System Prompt)");
                        return;
                    }
                }

                SetStatus(OllamaConnectionStatus.Ready, "AI Sẵn sàng");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[OllamaHealth] Không kết nối được Ollama: {ex.Message}");
                SetStatus(OllamaConnectionStatus.Offline, "Ollama chưa bật");
            }
            finally
            {
                _isChecking = false;
            }
        }

        private async Task<bool> IsChatTemplateHealthyAsync(string modelTag)
        {
            try
            {
                string reqJson = "{\"name\":\"" + AiContractConstants.EscapeJsonString(modelTag) + "\"}";
                byte[] body = Encoding.UTF8.GetBytes(reqJson);

                using (UnityWebRequest req = new UnityWebRequest(showEndpointUrl, "POST"))
                {
                    req.uploadHandler = new UploadHandlerRaw(body);
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.timeout = checkTimeoutSeconds;

                    UnityWebRequestAsyncOperation op = req.SendWebRequest();
                    while (!op.isDone)
                    {
                        await Task.Yield();
                    }

                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        return true;
                    }

                    OllamaShowResponse show = JsonUtility.FromJson<OllamaShowResponse>(req.downloadHandler.text);
                    if (show == null || string.IsNullOrWhiteSpace(show.template))
                    {
                        return true;
                    }

                    string tpl = show.template.Trim();
                    // Broken community uploads use raw "{{ .Prompt }}" with neither Go (.Messages/.System) nor Jinja2 (messages/<|im_start|>).
                    bool hasChatStructure =
                        tpl.IndexOf(".Messages", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        tpl.IndexOf(".System", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        tpl.IndexOf("messages", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        tpl.IndexOf("<|im_start|>", StringComparison.OrdinalIgnoreCase) >= 0;

                    return hasChatStructure;
                }
            }
            catch
            {
                return true;
            }
        }

        private bool TrySelectHealthyInstalledModel(out string chosenModel, string excludeModel = "")
        {
            chosenModel = string.Empty;
            string excludedNorm = NormalizeTag(excludeModel);

            // Prefer anna-qwen3-4b first, then qwen3:4b-instruct, then any other available model.
            string[] preferredOrder = { "anna-qwen3-4b", "qwen3:4b-instruct" };
            foreach (string pref in preferredOrder)
            {
                foreach (string installed in _availableModels)
                {
                    string norm = NormalizeTag(installed);
                    if (!string.IsNullOrEmpty(excludedNorm) &&
                        string.Equals(norm, excludedNorm, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (string.Equals(norm, pref, StringComparison.OrdinalIgnoreCase))
                    {
                        chosenModel = installed;
                        return true;
                    }
                }
            }

            foreach (string installed in _availableModels)
            {
                string norm = NormalizeTag(installed);
                if (!string.IsNullOrEmpty(excludedNorm) &&
                    string.Equals(norm, excludedNorm, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                chosenModel = installed;
                return true;
            }

            return false;
        }

        private bool IsModelInstalled(string configured)
        {
            string target = NormalizeTag(configured);
            foreach (string installed in _availableModels)
            {
                if (string.Equals(NormalizeTag(installed), target, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(installed, configured, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static string NormalizeTag(string modelTag)
        {
            if (string.IsNullOrWhiteSpace(modelTag))
            {
                return string.Empty;
            }

            string trimmed = modelTag.Trim();
            if (trimmed.EndsWith(":latest", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed.Substring(0, trimmed.Length - ":latest".Length);
            }

            return trimmed;
        }

        public static string ShortenModelName(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName))
            {
                return "unknown";
            }

            string clean = NormalizeTag(fullName);
            int slash = clean.LastIndexOf('/');
            string shortName = slash >= 0 && slash < clean.Length - 1
                ? clean.Substring(slash + 1)
                : clean;

            if (shortName.Length > 24)
            {
                return shortName.Substring(0, 22) + "..";
            }

            return shortName;
        }

        private void SetStatus(OllamaConnectionStatus newStatus, string message)
        {
            _status = newStatus;
            _statusMessage = message;
            OnStatusChanged?.Invoke(_status, _statusMessage);
        }

        [Serializable]
        private class OllamaTagsResponse
        {
            public OllamaModelEntry[] models;
        }

        [Serializable]
        private class OllamaModelEntry
        {
            public string name;
        }

        [Serializable]
        private class OllamaShowResponse
        {
            public string template;
        }
    }
}
