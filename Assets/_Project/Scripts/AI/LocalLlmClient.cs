using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.Interaction;

namespace NeverBeAlone.AI
{
    /// <summary>
    /// Async localhost client connecting Unity to Ollama (/api/chat) without blocking the Main Thread.
    /// Parses strict JSON responses and routes valid commands to ActionExecutor.
    /// </summary>
    [DisallowMultipleComponent]
    public class LocalLlmClient : MonoBehaviour
    {
        [Header("Ollama Settings")]
        [SerializeField] private string endpointUrl = "http://localhost:11434/api/chat";
        [SerializeField] private string modelName = "richardyoung/qwen2.5-3b-instruct-abliterated";
        [SerializeField, Min(5)] private int timeoutSeconds = 45;
        [SerializeField, Range(0f, 1.5f)] private float temperature = 0.4f;

        [Header("Dependencies")]
        [SerializeField] private PromptBuilder promptBuilder;
        [SerializeField] private ActionExecutor actionExecutor;
        [SerializeField] private DirectInteractionDetector interactionDetector;
        [SerializeField] private PlayerSurfacePlaceController surfacePlaceController;

        [Header("Memory")]
        [SerializeField, Min(2)] private int maxHistoryMessages = 8;

        private readonly List<OllamaMessage> _history = new List<OllamaMessage>();
        private string _lastActionSummary = string.Empty;
        private string _lastTouchSummary = string.Empty;
        private bool _isRequestInFlight;

        public bool IsRequestInFlight => _isRequestInFlight;
        public string ModelName => modelName;

        public event Action<string> OnReplyReceived;
        public event Action<string> OnEmotionReceived;
        public event Action<string> OnError;

        private void OnEnable()
        {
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

        public async void SendPlayerMessage(string userText)
        {
            if (string.IsNullOrWhiteSpace(userText))
            {
                return;
            }

            if (_isRequestInFlight)
            {
                OnError?.Invoke("Anna đang suy nghĩ câu trước, chờ chút nhé.");
                return;
            }

            _isRequestInFlight = true;
            try
            {
                string responseJson = await SendChatRequestAsync(userText.Trim());
                if (string.IsNullOrWhiteSpace(responseJson))
                {
                    OnError?.Invoke("Không nhận được phản hồi từ Local LLM (kiểm tra Ollama đang chạy chưa).");
                    return;
                }

                OllamaChatResponse ollamaResp = JsonUtility.FromJson<OllamaChatResponse>(responseJson);
                string assistantContent = ollamaResp?.message?.content;
                if (string.IsNullOrWhiteSpace(assistantContent))
                {
                    OnError?.Invoke("Phản hồi từ Ollama bị rỗng.");
                    return;
                }

                Debug.Log($"[LocalLlmClient] Raw JSON: {assistantContent}");

                LlmDecisionPayload decision = ParseDecision(assistantContent);
                string replyText = decision.reply != null ? decision.reply.Trim() : string.Empty;
                if (string.IsNullOrWhiteSpace(replyText))
                {
                    Debug.LogWarning($"[LocalLlmClient] JSON thiếu 'reply', tự thử lại với temperature thấp: {assistantContent}");
                    string retryJson = await SendChatRequestAsync(userText.Trim(), 0.15f);
                    if (!string.IsNullOrWhiteSpace(retryJson))
                    {
                        OllamaChatResponse retryResp = JsonUtility.FromJson<OllamaChatResponse>(retryJson);
                        string retryContent = retryResp?.message?.content;
                        if (!string.IsNullOrWhiteSpace(retryContent))
                        {
                            Debug.Log($"[LocalLlmClient] Retry Raw JSON: {retryContent}");
                            decision = ParseDecision(retryContent);
                            replyText = decision.reply != null ? decision.reply.Trim() : string.Empty;
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(replyText))
                {
                    OnError?.Invoke("Anna chưa trả lời kịp (JSON rỗng), anh gửi lại nhé.");
                    return;
                }

                AppendHistory("user", userText.Trim());
                AppendHistory("assistant", replyText);

                OnReplyReceived?.Invoke(replyText);
                if (!string.IsNullOrWhiteSpace(decision.emotion))
                {
                    OnEmotionReceived?.Invoke(decision.emotion);
                }

                if (decision.actions != null && decision.actions.Length > 0 && actionExecutor != null)
                {
                    // Player commands always preempt any ongoing idle/autonomous actions.
                    actionExecutor.CancelAll();
                    actionExecutor.EnqueueBatch(decision.actions);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LocalLlmClient] Lỗi gọi Ollama: {ex.Message}");
                OnError?.Invoke($"Lỗi kết nối Ollama: {ex.Message}");
            }
            finally
            {
                _isRequestInFlight = false;
            }
        }

        private const string DecisionJsonSchema =
            "{\"type\":\"object\",\"required\":[\"reply\",\"emotion\",\"actions\"],\"properties\":{" +
            "\"reply\":{\"type\":\"string\",\"minLength\":1}," +
            "\"emotion\":{\"type\":\"string\",\"enum\":[\"neutral\",\"happy\",\"relaxed\",\"surprised\",\"sad\",\"angry\"]}," +
            "\"actions\":{\"type\":\"array\",\"items\":{\"type\":\"object\",\"required\":[\"functionName\"],\"properties\":{" +
            "\"functionName\":{\"type\":\"string\",\"enum\":[\"move_to\",\"pick_up\",\"put_down\",\"give_to_player\",\"equip_item\",\"unequip_item\"]}," +
            "\"targetId\":{\"type\":\"string\"}," +
            "\"itemId\":{\"type\":\"string\"}," +
            "\"surfaceId\":{\"type\":\"string\"}," +
            "\"slotOrItemId\":{\"type\":\"string\"}" +
            "}}}}}";

        private async Task<string> SendChatRequestAsync(string userText, float overrideTemperature = -1f)
        {
            List<OllamaMessage> messages = new List<OllamaMessage>();

            string systemPrompt = promptBuilder != null
                ? promptBuilder.BuildSystemPrompt(_lastActionSummary, _lastTouchSummary)
                : "Trả lời ngắn gọn bằng JSON {\"reply\":\"...\",\"emotion\":\"neutral\",\"actions\":[]}.";

            messages.Add(new OllamaMessage { role = "system", content = systemPrompt });
            messages.AddRange(_history);
            messages.Add(new OllamaMessage { role = "user", content = userText });

            OllamaChatRequest payload = new OllamaChatRequest
            {
                model = modelName,
                messages = messages.ToArray(),
                stream = false,
                format = "json",
                options = new OllamaOptions { temperature = overrideTemperature >= 0f ? overrideTemperature : temperature }
            };

            string bodyJson = JsonUtility.ToJson(payload)
                .Replace("\"format\":\"json\"", "\"format\":" + DecisionJsonSchema);
            byte[] bodyBytes = Encoding.UTF8.GetBytes(bodyJson);

            using (UnityWebRequest request = new UnityWebRequest(endpointUrl, "POST"))
            {
                request.uploadHandler = new UploadHandlerRaw(bodyBytes);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.timeout = timeoutSeconds;

                UnityWebRequestAsyncOperation op = request.SendWebRequest();
                while (!op.isDone)
                {
                    await Task.Yield();
                }

                if (request.result != UnityWebRequest.Result.Success)
                {
                    throw new Exception(string.IsNullOrEmpty(request.error) ? "Không kết nối được localhost:11434" : request.error);
                }

                return request.downloadHandler.text;
            }
        }

        private static LlmDecisionPayload ParseDecision(string rawContent)
        {
            try
            {
                string cleaned = ExtractJsonObject(rawContent);
                LlmDecisionPayload parsed = JsonUtility.FromJson<LlmDecisionPayload>(cleaned);
                return parsed ?? new LlmDecisionPayload { reply = rawContent };
            }
            catch
            {
                return new LlmDecisionPayload { reply = rawContent };
            }
        }

        private static string ExtractJsonObject(string input)
        {
            int start = input.IndexOf('{');
            int end = input.LastIndexOf('}');
            if (start >= 0 && end > start)
            {
                return input.Substring(start, end - start + 1);
            }
            return input;
        }

        private void AppendHistory(string role, string content)
        {
            _history.Add(new OllamaMessage { role = role, content = content });
            while (_history.Count > maxHistoryMessages)
            {
                _history.RemoveAt(0);
            }
        }

        private void HandleActionCompleted(ActionResult result)
        {
            _lastActionSummary = result.status == ActionStatus.Completed.ToString()
                ? $"{result.functionName} thành công: {result.result}"
                : $"{result.functionName} thất bại ({result.errorCode}): {result.message}";
        }

        private void HandlePlayerTouch(CharacterHitboxZone zone, PlayerInteractionEvent evt)
        {
            _lastTouchSummary = $"Người chơi vừa {evt.interactionType} vào {evt.targetZone} (mức độ {evt.intensity:F2}).";
        }

        private void HandlePlayerPlacedItem(NeverBeAlone.Items.WorldItem item, NeverBeAlone.Environment.PlaceSurface surface)
        {
            if (item == null || surface == null)
            {
                return;
            }

            _lastActionSummary = $"Người chơi vừa tự đặt '{item.ItemId}' ({item.DisplayName}) lại lên '{surface.SurfaceId}'.";
        }

        [Serializable]
        private class OllamaChatRequest
        {
            public string model;
            public OllamaMessage[] messages;
            public bool stream;
            public string format;
            public OllamaOptions options;
        }

        [Serializable]
        private class OllamaOptions
        {
            public float temperature;
        }

        [Serializable]
        private class OllamaMessage
        {
            public string role;
            public string content;
        }

        [Serializable]
        private class OllamaChatResponse
        {
            public OllamaMessage message;
        }

        [Serializable]
        private class LlmDecisionPayload
        {
            public string reply;
            public string emotion;
            public ActionCommand[] actions;
        }
    }
}
