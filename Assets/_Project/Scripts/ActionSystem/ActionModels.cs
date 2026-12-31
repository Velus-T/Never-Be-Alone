using System;
using UnityEngine;

namespace NeverBeAlone.ActionSystem
{
    public enum ActionStatus
    {
        Pending,
        Validating,
        Running,
        Completed,
        Failed,
        Cancelled
    }

    /// <summary>
    /// Normalized command object produced after parsing a JSON function call from the LLM.
    /// </summary>
    [Serializable]
    public class ActionCommand
    {
        public string actionId;
        public string functionName;
        public string targetId;
        public string itemId;
        public string surfaceId;
        public string slotOrItemId;

        public ActionCommand()
        {
        }

        public ActionCommand(
            string actionId,
            string functionName,
            string targetId = null,
            string itemId = null,
            string surfaceId = null,
            string slotOrItemId = null)
        {
            this.actionId = string.IsNullOrWhiteSpace(actionId)
                ? $"action_{Guid.NewGuid().ToString("N").Substring(0, 6)}"
                : actionId;
            this.functionName = functionName;
            this.targetId = targetId;
            this.itemId = itemId;
            this.surfaceId = surfaceId;
            this.slotOrItemId = slotOrItemId;
        }
    }

    /// <summary>
    /// Structured result returned to the AI context after an action finishes, fails, or is cancelled.
    /// </summary>
    [Serializable]
    public class ActionResult
    {
        public string actionId;
        public string functionName;
        public string status;
        public string result;
        public string errorCode;
        public string message;
        public float executionDuration;

        public static ActionResult Create(
            ActionCommand command,
            ActionStatus status,
            string result = "",
            string errorCode = "",
            string message = "",
            float durationSeconds = 0f)
        {
            return new ActionResult
            {
                actionId = command != null ? command.actionId : string.Empty,
                functionName = command != null ? command.functionName : string.Empty,
                status = status.ToString(),
                result = result ?? string.Empty,
                errorCode = errorCode ?? string.Empty,
                message = message ?? string.Empty,
                executionDuration = durationSeconds
            };
        }

        public string ToJson()
        {
            return JsonUtility.ToJson(this);
        }
    }
}
