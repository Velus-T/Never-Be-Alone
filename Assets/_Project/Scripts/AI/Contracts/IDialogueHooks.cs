namespace NeverBeAlone.AI.Contracts
{
    /// <summary>
    /// Extension hook for Phase 10 offline CPU TTS (e.g., Piper) and VRM Lip-sync.
    /// Allows clause-by-clause speech synthesis to start while the LLM is still streaming.
    /// </summary>
    public interface ISpeechSynthesisHook
    {
        void OnSpeechTurnStarted(string turnId, bool isProactive);
        void OnSpeechClauseReady(string turnId, string clauseText, string emotion);
        void OnSpeechTurnCompleted(string turnId, string fullText, string emotion);
        void CancelActiveSpeech();
    }

    /// <summary>
    /// Extension hook for Phase 9 Humanoid Animator Controller upper-body/reaction triggers.
    /// </summary>
    public interface ICharacterGestureHook
    {
        void OnDialogueGestureSuggested(string emotion, bool hasPhysicalActions);
        void OnPhysicalActionOutcome(string functionName, bool succeeded);
    }
}
