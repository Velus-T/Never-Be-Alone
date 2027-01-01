using System;
using System.Globalization;
using System.Text;

namespace NeverBeAlone.AI.Transport
{
    /// <summary>
    /// Zero-dependency incremental scanner for causal JSON streams:
    /// {"emotion":"happy","reply":"Vâng, để em...","toolCalls":[...]}
    /// Extracts "emotion" as soon as its string closes (~100ms) and streams unescaped "reply" text
    /// token-by-token (plus clause boundaries for Phase 10 TTS) without waiting for toolCalls/zMemoryNote.
    /// </summary>
    public class JsonReplyStreamExtractor
    {
        private readonly StringBuilder _rawJson = new StringBuilder(512);
        private readonly StringBuilder _decodedReply = new StringBuilder(256);
        private readonly StringBuilder _pendingClause = new StringBuilder(128);

        private bool _emotionEmitted;
        private string _detectedEmotion = string.Empty;

        private bool _insideReplyValue;
        private bool _replyCompleted;
        private int _replyScanCursor;

        public string AccumulatedRawJson => _rawJson.ToString();
        public string CurrentReplyText => _decodedReply.ToString();
        public string DetectedEmotion => _detectedEmotion;

        public event Action<string> OnEarlyEmotionDetected;
        public event Action<string, string> OnReplyProgress; // (deltaText, fullReplySoFar)
        public event Action<string> OnSpeechClauseReady;

        public void Reset()
        {
            _rawJson.Clear();
            _decodedReply.Clear();
            _pendingClause.Clear();
            _emotionEmitted = false;
            _detectedEmotion = string.Empty;
            _insideReplyValue = false;
            _replyCompleted = false;
            _replyScanCursor = 0;
        }

        public void FeedTokenChunk(string tokenDelta)
        {
            if (string.IsNullOrEmpty(tokenDelta))
            {
                return;
            }

            _rawJson.Append(tokenDelta);
            string snapshot = _rawJson.ToString();

            if (!_emotionEmitted)
            {
                TryExtractEarlyEmotion(snapshot);
            }

            if (!_replyCompleted)
            {
                ExtractIncrementalReply(snapshot);
            }
        }

        public void FlushRemainingClause()
        {
            string leftover = _pendingClause.ToString().Trim();
            if (!string.IsNullOrEmpty(leftover))
            {
                _pendingClause.Clear();
                OnSpeechClauseReady?.Invoke(leftover);
            }
        }

        private void TryExtractEarlyEmotion(string json)
        {
            int keyIdx = json.IndexOf("\"emotion\"", StringComparison.Ordinal);
            if (keyIdx < 0)
            {
                return;
            }

            int colonIdx = json.IndexOf(':', keyIdx + 9);
            if (colonIdx < 0)
            {
                return;
            }

            int firstQuote = json.IndexOf('"', colonIdx + 1);
            if (firstQuote < 0)
            {
                return;
            }

            int secondQuote = json.IndexOf('"', firstQuote + 1);
            if (secondQuote < 0)
            {
                return;
            }

            _detectedEmotion = json.Substring(firstQuote + 1, secondQuote - firstQuote - 1).Trim();
            _emotionEmitted = true;
            if (!string.IsNullOrEmpty(_detectedEmotion))
            {
                OnEarlyEmotionDetected?.Invoke(_detectedEmotion);
            }
        }

        private void ExtractIncrementalReply(string json)
        {
            if (!_insideReplyValue)
            {
                int keyIdx = json.IndexOf("\"reply\"", StringComparison.Ordinal);
                if (keyIdx < 0)
                {
                    return;
                }

                int colonIdx = json.IndexOf(':', keyIdx + 7);
                if (colonIdx < 0)
                {
                    return;
                }

                int openQuote = json.IndexOf('"', colonIdx + 1);
                if (openQuote < 0)
                {
                    return;
                }

                _insideReplyValue = true;
                _replyScanCursor = openQuote + 1;
            }

            StringBuilder deltaBuilder = null;

            while (_replyScanCursor < json.Length)
            {
                char c = json[_replyScanCursor];

                if (c == '"')
                {
                    _replyCompleted = true;
                    _replyScanCursor++;
                    break;
                }

                if (c == '\\')
                {
                    // Wait for next chunk if escape sequence is incomplete at buffer tail
                    if (_replyScanCursor + 1 >= json.Length)
                    {
                        break;
                    }

                    char esc = json[_replyScanCursor + 1];
                    if (esc == 'u')
                    {
                        if (_replyScanCursor + 5 >= json.Length)
                        {
                            break;
                        }

                        string hex = json.Substring(_replyScanCursor + 2, 4);
                        if (ushort.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort codePoint))
                        {
                            AppendReplyChar((char)codePoint, ref deltaBuilder);
                        }
                        _replyScanCursor += 6;
                        continue;
                    }

                    char decodedEsc;
                    switch (esc)
                    {
                        case '"': decodedEsc = '"'; break;
                        case '\\': decodedEsc = '\\'; break;
                        case '/': decodedEsc = '/'; break;
                        case 'n': decodedEsc = '\n'; break;
                        case 'r': decodedEsc = '\r'; break;
                        case 't': decodedEsc = '\t'; break;
                        default: decodedEsc = esc; break;
                    }

                    if (decodedEsc != '\r')
                    {
                        AppendReplyChar(decodedEsc, ref deltaBuilder);
                    }
                    _replyScanCursor += 2;
                    continue;
                }

                AppendReplyChar(c, ref deltaBuilder);
                _replyScanCursor++;
            }

            if (deltaBuilder != null && deltaBuilder.Length > 0)
            {
                OnReplyProgress?.Invoke(deltaBuilder.ToString(), _decodedReply.ToString());
            }

            if (_replyCompleted)
            {
                FlushRemainingClause();
            }
        }

        private void AppendReplyChar(char ch, ref StringBuilder deltaBuilder)
        {
            if (deltaBuilder == null)
            {
                deltaBuilder = new StringBuilder(32);
            }

            deltaBuilder.Append(ch);
            _decodedReply.Append(ch);
            _pendingClause.Append(ch);

            bool hardStop = ch == '.' || ch == '!' || ch == '?' || ch == '~' || ch == '\n';
            bool softCommaStop = (ch == ',' || ch == ';') && _pendingClause.Length >= 26;

            if ((hardStop && _pendingClause.Length >= 4) || softCommaStop)
            {
                string clause = _pendingClause.ToString().Trim();
                _pendingClause.Clear();
                if (!string.IsNullOrEmpty(clause))
                {
                    OnSpeechClauseReady?.Invoke(clause);
                }
            }
        }
    }
}
