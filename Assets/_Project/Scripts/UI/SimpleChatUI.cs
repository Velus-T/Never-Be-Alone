using System.Collections.Generic;
using UnityEngine;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.AI;

namespace NeverBeAlone.UI
{
    /// <summary>
    /// Minimal IMGUI text chat overlay for MVP testing without manual Canvas setup.
    /// Will be replaced by a styled uGUI chat panel during Phase 7 polish.
    /// </summary>
    public class SimpleChatUI : MonoBehaviour
    {
        [SerializeField] private LocalLlmClient llmClient;
        [SerializeField] private ActionExecutor actionExecutor;
        [SerializeField] private int maxVisibleLines = 6;

        private readonly List<string> _logLines = new List<string>();
        private string _inputText = string.Empty;
        private Vector2 _scrollPos;
        private string _statusLine = "Sẵn sàng";

        private void OnEnable()
        {
            if (llmClient != null)
            {
                llmClient.OnReplyReceived += HandleReply;
                llmClient.OnError += HandleError;
            }

            if (actionExecutor != null)
            {
                actionExecutor.OnActionCompleted += HandleActionCompleted;
            }
        }

        private void OnDisable()
        {
            if (llmClient != null)
            {
                llmClient.OnReplyReceived -= HandleReply;
                llmClient.OnError -= HandleError;
            }

            if (actionExecutor != null)
            {
                actionExecutor.OnActionCompleted -= HandleActionCompleted;
            }
        }

        private void OnGUI()
        {
            float width = Mathf.Min(560f, Screen.width - 24f);
            float height = 190f;
            float x = 12f;
            float y = Screen.height - height - 12f;

            GUILayout.BeginArea(new Rect(x, y, width, height), GUI.skin.box);

            GUILayout.BeginHorizontal();
            string busyTag = llmClient != null && llmClient.IsRequestInFlight ? " [Đang suy nghĩ...]" : string.Empty;
            GUILayout.Label($"Chat với Anna ({_statusLine}){busyTag}");
            if (GUILayout.Button("Hủy lệnh", GUILayout.Width(76f)) && actionExecutor != null)
            {
                actionExecutor.CancelAll();
            }
            GUILayout.EndHorizontal();

            _scrollPos = GUILayout.BeginScrollView(_scrollPos, GUILayout.Height(115f));
            foreach (string line in _logLines)
            {
                GUILayout.Label(line);
            }
            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("ChatInputField");
            _inputText = GUILayout.TextField(_inputText, GUILayout.ExpandWidth(true));

            bool sendClicked = GUILayout.Button("Gửi", GUILayout.Width(60f));
            bool enterPressed = Event.current.type == EventType.KeyDown
                                && Event.current.keyCode == KeyCode.Return
                                && GUI.GetNameOfFocusedControl() == "ChatInputField";

            if ((sendClicked || enterPressed) && !string.IsNullOrWhiteSpace(_inputText))
            {
                SendCurrentInput();
                if (enterPressed)
                {
                    Event.current.Use();
                }
            }
            GUILayout.EndHorizontal();

            GUILayout.EndArea();
        }

        private void SendCurrentInput()
        {
            string message = _inputText.Trim();
            _inputText = string.Empty;
            AddLine($"Bạn: {message}");

            if (llmClient != null)
            {
                _statusLine = "Đang gửi...";
                llmClient.SendPlayerMessage(message);
            }
            else
            {
                AddLine("[Lỗi] Chưa gắn LocalLlmClient.");
            }
        }

        private void HandleReply(string reply)
        {
            _statusLine = "Sẵn sàng";
            AddLine($"Anna: {reply}");
        }

        private void HandleError(string error)
        {
            _statusLine = "Lỗi";
            AddLine($"[Hệ thống] {error}");
        }

        private void HandleActionCompleted(ActionResult result)
        {
            string tag = result.status == ActionStatus.Completed.ToString() ? "OK" : result.errorCode;
            AddLine($"[{tag}] {result.functionName}: {(string.IsNullOrEmpty(result.result) ? result.message : result.result)}");
        }

        private void AddLine(string line)
        {
            _logLines.Add(line);
            while (_logLines.Count > maxVisibleLines)
            {
                _logLines.RemoveAt(0);
            }
            _scrollPos.y = float.MaxValue;
        }
    }
}
