using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.AI.Contracts;
using NeverBeAlone.AI.Dialogue;
using NeverBeAlone.AI.Transport;
using NeverBeAlone.Interaction;
using NeverBeAlone.Memory;

namespace NeverBeAlone.AI
{
    /// <summary>
    /// Focused localhost Ollama HTTP/NDJSON streaming transport client (/api/chat).
    /// Losslessly decodes UTF-8 Vietnamese chunks via System.Text.Decoder, feeds JsonReplyStreamExtractor
    /// for sub-200ms early emotion & live reply streaming, and supports instant CancellationToken abort.
    /// Retains lightweight facade methods delegating to DialogueOrchestrator for full scene compatibility.
    /// </summary>
    [DisallowMultipleComponent]
    public class LocalLlmClient : MonoBehaviour
    {
        [Header("Ollama Settings")]
        [SerializeField] private string endpointUrl = "http://localhost:11434/api/chat";
        [SerializeField] private string modelName = "anna-qwen3-4b";
        [SerializeField, Min(5)] private int timeoutSeconds = 45;
        [SerializeField, Range(0f, 1.5f)] private float temperature = 0.30f;
        [SerializeField] private int contextWindowTokens = 4096;
        [SerializeField] private bool useStreaming = true;

        [Header("Legacy Inspector Wiring (Auto-bridged to DialogueOrchestrator)")]
        [SerializeField] private PromptBuilder promptBuilder;
        [SerializeField] private ActionExecutor actionExecutor;
        [SerializeField] private DirectInteractionDetector interactionDetector;
        [SerializeField] private PlayerSurfacePlaceController surfacePlaceController;
        [SerializeField] private MemoryManager memoryManager;
        [SerializeField] private WorldEventFeed eventFeed;
        [SerializeField] private OllamaHealthChecker healthChecker;
        [SerializeField] private DialogueOrchestrator orchestrator;

        [Header("Legacy Settings")]
        [SerializeField, Min(2)] private int maxHistoryMessages = 8;
        [SerializeField] private bool enablePronounPriming = true;

        private bool _isRequestInFlight;

        public bool IsRequestInFlight => _isRequestInFlight || (orchestrator != null && orchestrator.IsTurnActive);
        public string ModelName => modelName;
        public string EndpointUrl => endpointUrl;
        public float Temperature => temperature;
        public bool EnablePronounPriming => enablePronounPriming;
        public int MaxHistoryMessages => maxHistoryMessages;
        public WorldEventFeed EventFeed => eventFeed;
        public OllamaHealthChecker HealthChecker => healthChecker;
        public DialogueOrchestrator Orchestrator => orchestrator;

        public event Action<string> OnReplyReceived;
        public event Action<string> OnProactiveReplyReceived;
        public event Action<string> OnEmotionReceived;
        public event Action<string> OnError;

        private void Awake()
        {
            ResolveDependencies();
        }

        public void SetModelName(string newModelName)
        {
            if (!string.IsNullOrWhiteSpace(newModelName))
            {
                modelName = newModelName.Trim();
            }
        }

        /// <summary>
        /// Facade entry point preserved for callers sending player chat messages.
        /// </summary>
        public void SendPlayerMessage(string userText)
        {
            ResolveDependencies();
            if (orchestrator != null)
            {
                orchestrator.SubmitPlayerMessage(userText);
            }
        }

        /// <summary>
        /// Facade entry point preserved for callers requesting proactive remarks.
        /// </summary>
        public void SendProactiveCue(string situationDescription)
        {
            ResolveDependencies();
            if (orchestrator != null)
            {
                orchestrator.RequestProactiveTurn(DialogueStimulusKind.IdleCheckIn, situationDescription);
            }
        }

        internal void NotifyReplyCompleted(string reply, bool isProactive)
        {
            if (isProactive)
            {
                OnProactiveReplyReceived?.Invoke(reply);
            }

            OnReplyReceived?.Invoke(reply);
        }

        internal void NotifyEmotionCompleted(string emotion)
        {
            if (!string.IsNullOrWhiteSpace(emotion))
            {
                OnEmotionReceived?.Invoke(emotion);
            }
        }

        internal void NotifyError(string errorMessage)
        {
            if (!string.IsNullOrWhiteSpace(errorMessage))
            {
                OnError?.Invoke(errorMessage);
            }
        }

        /// <summary>
        /// Executes a single Ollama /api/chat completion using NDJSON streaming (or non-streaming fallback),
        /// emitting early emotion, live reply progress, and clause events on the Unity Main Thread.
        /// </summary>
        public async Task<CausalLlmPayload> StreamChatCompletionAsync(
            OllamaMessageDto[] messages,
            float overrideTemperature,
            Action<string> onEarlyEmotion,
            Action<string, string> onReplyProgress,
            Action<string> onSpeechClause,
            CancellationToken cancellationToken)
        {
            if (messages == null || messages.Length == 0)
            {
                throw new ArgumentException("Danh sách messages gửi Ollama bị rỗng.");
            }

            _isRequestInFlight = true;
            try
            {
                OllamaChatRequest payload = new OllamaChatRequest
                {
                    model = modelName,
                    messages = messages,
                    stream = useStreaming,
                    format = "json",
                    options = new OllamaOptions
                    {
                        temperature = overrideTemperature >= 0f ? overrideTemperature : temperature,
                        top_p = 0.85f,
                        top_k = 30,
                        repeat_penalty = 1.08f,
                        num_ctx = Mathf.Clamp(contextWindowTokens, 2048, 8192)
                    }
                };

                string bodyJson = JsonUtility.ToJson(payload)
                    .Replace("\"format\":\"json\"", "\"format\":" + AiContractConstants.DecisionJsonSchema);
                byte[] bodyBytes = Encoding.UTF8.GetBytes(bodyJson);

                JsonReplyStreamExtractor extractor = new JsonReplyStreamExtractor();
                if (onEarlyEmotion != null) extractor.OnEarlyEmotionDetected += onEarlyEmotion;
                if (onReplyProgress != null) extractor.OnReplyProgress += onReplyProgress;
                if (onSpeechClause != null) extractor.OnSpeechClauseReady += onSpeechClause;

                using (UnityWebRequest request = new UnityWebRequest(endpointUrl, "POST"))
                {
                    request.uploadHandler = new UploadHandlerRaw(bodyBytes);
                    request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
                    request.timeout = timeoutSeconds;

                    if (useStreaming)
                    {
                        NdjsonStreamingDownloadHandler streamHandler = new NdjsonStreamingDownloadHandler(ndjsonLine =>
                        {
                            if (string.IsNullOrWhiteSpace(ndjsonLine))
                            {
                                return;
                            }

                            OllamaChatResponse chunkResp = JsonUtility.FromJson<OllamaChatResponse>(ndjsonLine);
                            string tokenDelta = chunkResp?.message?.content;
                            if (!string.IsNullOrEmpty(tokenDelta))
                            {
                                extractor.FeedTokenChunk(tokenDelta);
                            }
                        });
                        request.downloadHandler = streamHandler;

                        UnityWebRequestAsyncOperation op = request.SendWebRequest();
                        while (!op.isDone)
                        {
                            if (cancellationToken.IsCancellationRequested)
                            {
                                request.Abort();
                                cancellationToken.ThrowIfCancellationRequested();
                            }

                            streamHandler.DrainLinesOnMainThread();
                            await Task.Yield();
                        }

                        streamHandler.FlushFinalAndDrainOnMainThread();
                    }
                    else
                    {
                        request.downloadHandler = new DownloadHandlerBuffer();
                        UnityWebRequestAsyncOperation op = request.SendWebRequest();
                        while (!op.isDone)
                        {
                            if (cancellationToken.IsCancellationRequested)
                            {
                                request.Abort();
                                cancellationToken.ThrowIfCancellationRequested();
                            }

                            await Task.Yield();
                        }

                        if (request.result == UnityWebRequest.Result.Success)
                        {
                            OllamaChatResponse fullResp = JsonUtility.FromJson<OllamaChatResponse>(request.downloadHandler.text);
                            string content = fullResp?.message?.content;
                            if (!string.IsNullOrEmpty(content))
                            {
                                extractor.FeedTokenChunk(content);
                            }
                        }
                    }

                    cancellationToken.ThrowIfCancellationRequested();

                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        throw new Exception(string.IsNullOrEmpty(request.error)
                            ? "Không kết nối được localhost:11434"
                            : request.error);
                    }

                    extractor.FlushRemainingClause();
                    string rawContent = extractor.AccumulatedRawJson;
                    Debug.Log($"[LocalLlmClient] Streamed JSON: {rawContent}");

                    if (healthChecker != null)
                    {
                        healthChecker.MarkVerifiedOnline();
                    }

                    return ParseCausalPayload(rawContent, extractor.CurrentReplyText, extractor.DetectedEmotion);
                }
            }
            finally
            {
                _isRequestInFlight = false;
            }
        }

        private static CausalLlmPayload ParseCausalPayload(string rawJson, string fallbackReply, string fallbackEmotion)
        {
            if (string.IsNullOrWhiteSpace(rawJson))
            {
                return new CausalLlmPayload
                {
                    reply = fallbackReply ?? string.Empty,
                    emotion = fallbackEmotion ?? AiContractConstants.EmotionNeutral
                };
            }

            try
            {
                string cleaned = ExtractJsonObject(rawJson);
                CausalLlmPayload parsed = JsonUtility.FromJson<CausalLlmPayload>(cleaned);
                if (parsed != null)
                {
                    if (string.IsNullOrWhiteSpace(parsed.reply) && !string.IsNullOrWhiteSpace(fallbackReply))
                    {
                        parsed.reply = fallbackReply;
                    }

                    if (string.IsNullOrWhiteSpace(parsed.emotion) && !string.IsNullOrWhiteSpace(fallbackEmotion))
                    {
                        parsed.emotion = fallbackEmotion;
                    }

                    return parsed;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LocalLlmClient] ParseCausalPayload fallback: {ex.Message}");
            }

            return new CausalLlmPayload
            {
                reply = !string.IsNullOrWhiteSpace(fallbackReply) ? fallbackReply : rawJson,
                emotion = !string.IsNullOrWhiteSpace(fallbackEmotion) ? fallbackEmotion : AiContractConstants.EmotionNeutral
            };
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

        private void ResolveDependencies()
        {
            if (promptBuilder == null) promptBuilder = GetComponent<PromptBuilder>();
            if (actionExecutor == null) actionExecutor = GetComponent<ActionExecutor>();
            if (interactionDetector == null) interactionDetector = GetComponent<DirectInteractionDetector>();
            if (surfacePlaceController == null) surfacePlaceController = GetComponent<PlayerSurfacePlaceController>();
            if (memoryManager == null) memoryManager = GetComponent<MemoryManager>();

            if (eventFeed == null)
            {
                eventFeed = GetComponent<WorldEventFeed>();
                if (eventFeed == null) eventFeed = gameObject.AddComponent<WorldEventFeed>();
            }

            if (healthChecker == null)
            {
                healthChecker = GetComponent<OllamaHealthChecker>();
                if (healthChecker == null) healthChecker = gameObject.AddComponent<OllamaHealthChecker>();
            }

            if (orchestrator == null)
            {
                orchestrator = GetComponent<DialogueOrchestrator>();
                if (orchestrator == null) orchestrator = gameObject.AddComponent<DialogueOrchestrator>();
            }
        }

        /// <summary>
        /// Thread-safe UTF-8 stateful NDJSON download handler.
        /// Buffers split multi-byte UTF-8 sequences across TCP packets using System.Text.Decoder
        /// and marshals complete newline-delimited JSON objects cleanly onto the Main Thread.
        /// </summary>
        private sealed class NdjsonStreamingDownloadHandler : DownloadHandlerScript
        {
            private readonly Action<string> _onLineMainThread;
            private readonly Decoder _utf8Decoder = Encoding.UTF8.GetDecoder();
            private readonly StringBuilder _lineBuffer = new StringBuilder(512);
            private readonly System.Collections.Generic.Queue<string> _completedLines =
                new System.Collections.Generic.Queue<string>();
            private readonly object _lock = new object();
            private char[] _charScratch = new char[2048];

            public NdjsonStreamingDownloadHandler(Action<string> onLineMainThread)
                : base(new byte[4096])
            {
                _onLineMainThread = onLineMainThread;
            }

            protected override bool ReceiveData(byte[] data, int dataLength)
            {
                if (data == null || dataLength <= 0)
                {
                    return true;
                }

                lock (_lock)
                {
                    int maxChars = Encoding.UTF8.GetMaxCharCount(dataLength) + 4;
                    if (_charScratch.Length < maxChars)
                    {
                        _charScratch = new char[maxChars];
                    }

                    int charCount = _utf8Decoder.GetChars(data, 0, dataLength, _charScratch, 0, flush: false);
                    AppendCharsLocked(_charScratch, charCount);
                }

                return true;
            }

            public void DrainLinesOnMainThread()
            {
                while (true)
                {
                    string nextLine = null;
                    lock (_lock)
                    {
                        if (_completedLines.Count > 0)
                        {
                            nextLine = _completedLines.Dequeue();
                        }
                    }

                    if (nextLine == null)
                    {
                        break;
                    }

                    _onLineMainThread?.Invoke(nextLine);
                }
            }

            public void FlushFinalAndDrainOnMainThread()
            {
                lock (_lock)
                {
                    int flushed = _utf8Decoder.GetChars(Array.Empty<byte>(), 0, 0, _charScratch, 0, flush: true);
                    if (flushed > 0)
                    {
                        AppendCharsLocked(_charScratch, flushed);
                    }

                    if (_lineBuffer.Length > 0)
                    {
                        string tail = _lineBuffer.ToString().Trim();
                        _lineBuffer.Clear();
                        if (!string.IsNullOrEmpty(tail))
                        {
                            _completedLines.Enqueue(tail);
                        }
                    }
                }

                DrainLinesOnMainThread();
            }

            private void AppendCharsLocked(char[] chars, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    char c = chars[i];
                    if (c == '\n')
                    {
                        string line = _lineBuffer.ToString().Trim();
                        _lineBuffer.Clear();
                        if (!string.IsNullOrEmpty(line))
                        {
                            _completedLines.Enqueue(line);
                        }
                    }
                    else if (c != '\r')
                    {
                        _lineBuffer.Append(c);
                    }
                }
            }
        }

        [Serializable]
        public class OllamaMessageDto
        {
            public string role;
            public string content;
        }

        [Serializable]
        private class OllamaChatRequest
        {
            public string model;
            public OllamaMessageDto[] messages;
            public bool stream;
            public string format;
            public OllamaOptions options;
        }

        [Serializable]
        private class OllamaOptions
        {
            public float temperature;
            public float top_p;
            public int top_k;
            public float repeat_penalty;
            public int num_ctx;
        }

        [Serializable]
        private class OllamaChatResponse
        {
            public OllamaMessageDto message;
            public bool done;
        }
    }
}
