/*
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using UnityEngine;
using Cysharp.Threading.Tasks;
using static Codice.CM.WorkspaceServer.WorkspaceTreeDataStore;

namespace ChatdollKit.LLM
{
    public class LLMContentProcessor : MonoBehaviour
    {
        [Header("Response stream settings")]
        public List<string> SplitChars = new List<string>() { "。", "！", "？", ". ", "!", "?" };
        private List<string> splitCharsWithNewLine;
        public List<string> OptionalSplitChars = new List<string>() { "、", ", " };
        public string ThinkTag = "thinking";
        public string ActivityTag = "activity";
        public string FinalTag = "final";
        public int MaxLengthBeforeOptionalSplit = 0;

        [Header("Display timing settings")]
        public int InterSentenceDelayMs = 300;

        private Queue<LLMContentItem> llmContentQueue = new Queue<LLMContentItem>();
        public Action<LLMContentItem> HandleSplittedText;
        public Action<string, string> HandleActivityLog;
        public Func<LLMContentItem, CancellationToken, UniTask> ProcessContentItemAsync;
        public Func<LLMContentItem, CancellationToken, UniTask> ShowContentItemAsync;
        public bool IsParsing { get; protected set; } = false;

        [Header("Debug")]
        [SerializeField]
        private bool debugMode = false;

        public async UniTask ProcessContentStreamAsync(ILLMSession llmSession, CancellationToken token)
        {
            llmContentQueue.Clear();

            IsParsing = true;

            // Split current buffer with the marks that represents the end of a sentence
            splitCharsWithNewLine = new List<string>(SplitChars) { "\n" };

            try
            {
                var splitIndex = 0;
                var isFirstWord = true;
                var language = string.Empty;
                var isInsideThinkTag = false;
                var thinkStart = $"<{ThinkTag}>";
                var thinkEnd = $"</{ThinkTag}>";

                while (!token.IsCancellationRequested)
                {
                    // Split current buffer with the marks that represents the end of a sentence
                    var splittedBuffer = SplitString(llmSession.StreamBuffer);

                    if (llmSession.IsResponseDone && splitIndex == splittedBuffer.Count)
                    {
                        // Exit while loop when stream response ends and all sentences has been processed
                        if (debugMode)
                        {
                            Debug.Log($"Exit from content stream loop: splitted={string.Join(",", splittedBuffer)} / streamBuffer={llmSession.StreamBuffer}");
                        }
                        break;
                    }

                    // Process if the response is complete or if we have enough buffered chunks to process.
                    bool hasProcessableChunks = splittedBuffer.Count() > splitIndex + 1;
                    if (llmSession.IsResponseDone || hasProcessableChunks)
                    {
                        // Process each splitted unprocessed sentence
                        foreach (var text in splittedBuffer.Skip(splitIndex).Take(llmSession.IsResponseDone ? splittedBuffer.Count - splitIndex : 1))
                        {
                            splitIndex += 1;
                            if (!string.IsNullOrEmpty(text.Trim()))
                            {
                                if (debugMode)
                                {
                                    Debug.Log($"Content stream: {text} (splitted={string.Join(",", splittedBuffer)} / isFirst={isFirstWord})");
                                }

                                var processedText = string.Empty;

                                if (isInsideThinkTag)
                                {
                                    var endIndex = text.IndexOf(thinkEnd);
                                    if (endIndex != -1)
                                    {
                                        // Think tag is closed. Use the text after end tag.
                                        isInsideThinkTag = false;
                                        processedText = text.Substring(endIndex + thinkEnd.Length);
                                    }
                                    else
                                    {
                                        continue;   // Think tag is still open
                                    }
                                }
                                else
                                {
                                    var startIndex = text.IndexOf(thinkStart);
                                    if (startIndex != -1)
                                    {
                                        var endIndex = text.IndexOf(thinkEnd, startIndex);
                                        if (endIndex != -1)
                                        {
                                            // Think tag opened and also closed.
                                            var beforeTag = text.Substring(0, startIndex);
                                            var afterTag = text.Substring(endIndex + thinkEnd.Length);
                                            processedText = beforeTag + afterTag;
                                        }
                                        else
                                        {
                                            // Think tag opened but not closed.
                                            isInsideThinkTag = true;
                                            processedText = text.Substring(0, startIndex);
                                        }
                                    }
                                    else
                                    {
                                        processedText = text;
                                    }
                                }

                                processedText = ExtractAndDispatchActivityTags(processedText);
                                processedText = ExtractFinalText(processedText);

                                if (string.IsNullOrEmpty(processedText.Trim()))
                                {
                                    continue;
                                }

                                var match = Regex.Match(processedText, @"\[lang:([a-zA-Z-]+)\]");
                                if (match.Success)
                                {
                                    language = match.Groups[1].Value;
                                }

                                var contentItem = new LLMContentItem(processedText, isFirstWord, language);
                                HandleSplittedText?.Invoke(contentItem);
                                if (contentItem != null)
                                {
                                    if (ProcessContentItemAsync != null)
                                    {
                                        await ProcessContentItemAsync(contentItem, token);
                                    }
                                    llmContentQueue.Enqueue(contentItem);
                                }
                                isFirstWord = false;
                            }
                        }
                    }

                    // Wait for a bit before processing buffer next time
                    await UniTask.Delay(10, cancellationToken: token);
                }
            }
            catch (OperationCanceledException)
            {
                Debug.Log($"ParseAnimatedVoiceAsync was cancelled");
            }
            catch (Exception ex)
            {
                Debug.LogError($"Error at ParseAnimatedVoiceAsync: {ex.Message}\n{ex.StackTrace}");
            }
            finally
            {
                IsParsing = false;
            }
        }


        private string ExtractAndDispatchActivityTags(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text;
            }

            var pattern = $@"<{ActivityTag}(?:\s+type=""(?<type>[^""]+)"")?\s*>(?<content>.*?)</{ActivityTag}>";
            var matches = Regex.Matches(text, pattern, RegexOptions.Singleline);

            foreach (Match match in matches)
            {
                var type = match.Groups["type"].Success ? match.Groups["type"].Value : "general";
                var content = match.Groups["content"].Value?.Trim();

                if (!string.IsNullOrWhiteSpace(content))
                {
                    HandleActivityLog?.Invoke(type, content);
                }
            }

            return Regex.Replace(text, pattern, string.Empty, RegexOptions.Singleline);
        }

        private string ExtractFinalText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text;
            }

            var pattern = $@"<{FinalTag}>(?<content>.*?)</{FinalTag}>";
            var match = Regex.Match(text, pattern, RegexOptions.Singleline);

            if (match.Success)
            {
                return match.Groups["content"].Value?.Trim() ?? string.Empty;
            }

            return text;
        }

        private List<string> SplitString(string input)
        {
            var result = new List<string>();
            var tempBuffer = "";

            for (int i = 0; i < input.Length; i++)
            {
                tempBuffer += input[i];

                if (IsSplitChar(input[i].ToString()))
                {
                    // Check if the next character is also a split character
                    if (i + 1 < input.Length && IsSplitChar(input[i + 1].ToString()))
                    {
                        // Continue the buffer if the next character is also a split character
                        continue;
                    }
                    else
                    {
                        // Add to result if it's the end of the sequence of split characters
                        result.Add(tempBuffer);
                        tempBuffer = "";
                    }
                }
                else if (IsOptionalSplitChar(input[i].ToString()))
                {
                    if (tempBuffer.Length >= MaxLengthBeforeOptionalSplit)
                    {
                        result.Add(tempBuffer);
                        tempBuffer = "";
                    }
                }
            }

            if (!string.IsNullOrEmpty(tempBuffer))
            {
                result.Add(tempBuffer);
            }

            return result;
        }

        private bool IsSplitChar(string character)
        {
            foreach (var splitChar in splitCharsWithNewLine)
            {
                if (character == splitChar)
                {
                    return true;
                }
            }
            return false;
        }

        private bool IsOptionalSplitChar(string character)
        {
            foreach (var splitChar in OptionalSplitChars)
            {
                if (character == splitChar)
                {
                    return true;
                }
            }
            return false;
        }

        public virtual async UniTask ShowContentAsync(ILLMSession llmSession, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                // Performance ends when streaming response and parsing ends and all response animated voices are done
                if (llmSession.IsResponseDone && !IsParsing && llmContentQueue.Count == 0) break;

                if (llmContentQueue.Count > 0)
                {
                    // Retrive content from queue
                    var contentItem = llmContentQueue.Dequeue();

                    // Perform
                    if (ShowContentItemAsync != null)
                    {
                        await ShowContentItemAsync(contentItem, token);

                        if (InterSentenceDelayMs > 0)
                        {
                            await UniTask.Delay(InterSentenceDelayMs, cancellationToken: token);
                        }
                    }
                }
                else
                {
                    // Do nothing (just wait a bit) when no AnimatedVoice in the queue while receiving data
                    await UniTask.Delay(10, cancellationToken: token);
                }
            }
        }
    }

    public class LLMContentItem
    {
        public string Text { get; set; }
        public bool IsFirstItem { get; set; }
        public string Language { get; set; }
        public object Data { get; set; }

        public LLMContentItem(string text, bool isFirstItem, string language, object data = null)
        {
            Text = text;
            IsFirstItem = isFirstItem;
            Language = language;
            Data = data;
        }
    }
}
*/

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using UnityEngine;
using Cysharp.Threading.Tasks;

namespace ChatdollKit.LLM
{
    public class LLMContentProcessor : MonoBehaviour
    {
        [Header("Response stream settings")]
        public List<string> SplitChars = new List<string>() { "。", "！", "？", ". ", "!", "?" };
        private List<string> splitCharsWithNewLine;
        public List<string> OptionalSplitChars = new List<string>() { "、", ", " };
        public string ThinkTag = "thinking";
        public int MaxLengthBeforeOptionalSplit = 0;
        public int MaxLengthBeforeForcedSplit = 0;

        [Header("Display timing settings")]
        public int InterSentenceDelayMs = 300;

        [Header("Artifact filtering")]
        [SerializeField]
        private bool hideArtifactBlockFromConversation = true;

        [SerializeField]
        private string artifactStartTag = "[ARTIFACT";

        [SerializeField]
        private string artifactEndTag = "[/ARTIFACT]";

        private Queue<LLMContentItem> llmContentQueue = new Queue<LLMContentItem>();

        public Action<LLMContentItem> HandleSplittedText;
        public Action<string, string> HandleActivityLog;
        public Func<LLMContentItem, CancellationToken, UniTask> ProcessContentItemAsync;
        public Func<LLMContentItem, CancellationToken, UniTask> ShowContentItemAsync;

        public bool IsParsing { get; protected set; } = false;

        [Header("Debug")]
        [SerializeField]
        private bool debugMode = false;

        public async UniTask ProcessContentStreamAsync(ILLMSession llmSession, CancellationToken token)
        {
            llmContentQueue.Clear();

            IsParsing = true;

            splitCharsWithNewLine = new List<string>(SplitChars) { "\n" };

            try
            {
                var splitIndex = 0;
                var isFirstWord = true;
                var language = string.Empty;
                var isInsideThinkTag = false;
                var isInsideArtifactBlock = false;

                var thinkStart = $"<{ThinkTag}>";
                var thinkEnd = $"</{ThinkTag}>";

                while (!token.IsCancellationRequested)
                {
                    var splittedBuffer = SplitString(llmSession.StreamBuffer);

                    if (llmSession.IsResponseDone && splitIndex == splittedBuffer.Count)
                    {
                        if (debugMode)
                        {
                            Debug.Log($"Exit from content stream loop: splitted={string.Join(",", splittedBuffer)} / streamBuffer={llmSession.StreamBuffer}");
                        }
                        break;
                    }

                    bool hasProcessableChunks = splittedBuffer.Count() > splitIndex + 1;
                    if (llmSession.IsResponseDone || hasProcessableChunks)
                    {
                        foreach (var text in splittedBuffer.Skip(splitIndex).Take(llmSession.IsResponseDone ? splittedBuffer.Count - splitIndex : 1))
                        {
                            splitIndex += 1;

                            if (string.IsNullOrEmpty(text.Trim()))
                            {
                                continue;
                            }

                            if (debugMode)
                            {
                                Debug.Log($"Content stream raw: {text} (splitted={string.Join(",", splittedBuffer)} / isFirst={isFirstWord})");
                            }

                            var processedText = text;

                            processedText = RemoveThinkTagText(processedText, ref isInsideThinkTag, thinkStart, thinkEnd);

                            if (string.IsNullOrEmpty(processedText.Trim()))
                            {
                                continue;
                            }

                            if (hideArtifactBlockFromConversation)
                            {
                                processedText = RemoveArtifactText(processedText, ref isInsideArtifactBlock);

                                if (debugMode)
                                {
                                    Debug.Log($"Content stream artifact-filtered: [{processedText}] / insideArtifact={isInsideArtifactBlock}");
                                }

                                if (string.IsNullOrWhiteSpace(processedText))
                                {
                                    continue;
                                }
                            }

                            var match = Regex.Match(processedText, @"\[lang:([a-zA-Z-]+)\]");
                            if (match.Success)
                            {
                                language = match.Groups[1].Value;
                            }

                            var contentItem = new LLMContentItem(processedText, isFirstWord, language);
                            HandleSplittedText?.Invoke(contentItem);

                            if (contentItem != null)
                            {
                                if (ProcessContentItemAsync != null)
                                {
                                    await ProcessContentItemAsync(contentItem, token);
                                }

                                llmContentQueue.Enqueue(contentItem);
                            }

                            isFirstWord = false;
                        }
                    }

                    await UniTask.Delay(10, cancellationToken: token);
                }
            }
            catch (OperationCanceledException)
            {
                Debug.Log("ParseAnimatedVoiceAsync was cancelled");
            }
            catch (Exception ex)
            {
                Debug.LogError($"Error at ParseAnimatedVoiceAsync: {ex.Message}\n{ex.StackTrace}");
            }
            finally
            {
                IsParsing = false;
            }
        }

        private string RemoveThinkTagText(string text, ref bool isInsideThinkTag, string thinkStart, string thinkEnd)
        {
            var processedText = string.Empty;

            if (isInsideThinkTag)
            {
                var endIndex = text.IndexOf(thinkEnd, StringComparison.OrdinalIgnoreCase);
                if (endIndex != -1)
                {
                    isInsideThinkTag = false;
                    processedText = text.Substring(endIndex + thinkEnd.Length);
                }
                else
                {
                    return string.Empty;
                }
            }
            else
            {
                var startIndex = text.IndexOf(thinkStart, StringComparison.OrdinalIgnoreCase);
                if (startIndex != -1)
                {
                    var endIndex = text.IndexOf(thinkEnd, startIndex, StringComparison.OrdinalIgnoreCase);
                    if (endIndex != -1)
                    {
                        var beforeTag = text.Substring(0, startIndex);
                        var afterTag = text.Substring(endIndex + thinkEnd.Length);
                        processedText = beforeTag + afterTag;
                    }
                    else
                    {
                        isInsideThinkTag = true;
                        processedText = text.Substring(0, startIndex);
                    }
                }
                else
                {
                    processedText = text;
                }
            }

            return processedText;
        }

        private string RemoveArtifactText(string text, ref bool isInsideArtifactBlock)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            var remaining = text;
            var output = string.Empty;

            while (!string.IsNullOrEmpty(remaining))
            {
                if (isInsideArtifactBlock)
                {
                    var artifactEndIndex = remaining.IndexOf(artifactEndTag, StringComparison.OrdinalIgnoreCase);
                    if (artifactEndIndex == -1)
                    {
                        return output;
                    }

                    remaining = remaining.Substring(artifactEndIndex + artifactEndTag.Length);
                    isInsideArtifactBlock = false;
                    continue;
                }
                else
                {
                    var artifactStartIndex = remaining.IndexOf(artifactStartTag, StringComparison.OrdinalIgnoreCase);
                    if (artifactStartIndex == -1)
                    {
                        output += remaining;
                        break;
                    }

                    output += remaining.Substring(0, artifactStartIndex);

                    var artifactEndIndex = remaining.IndexOf(artifactEndTag, artifactStartIndex, StringComparison.OrdinalIgnoreCase);
                    if (artifactEndIndex == -1)
                    {
                        isInsideArtifactBlock = true;
                        break;
                    }

                    remaining = remaining.Substring(artifactEndIndex + artifactEndTag.Length);
                }
            }

            return output.Trim();
        }

        private List<string> SplitString(string input)
        {
            var result = new List<string>();
            var tempBuffer = "";

            for (int i = 0; i < input.Length; i++)
            {
                tempBuffer += input[i];

                if (IsSplitChar(input[i].ToString()))
                {
                    if (i + 1 < input.Length && IsSplitChar(input[i + 1].ToString()))
                    {
                        continue;
                    }
                    else
                    {
                        result.Add(tempBuffer);
                        tempBuffer = "";
                    }
                }
                else if (IsOptionalSplitChar(input[i].ToString()))
                {
                    if (tempBuffer.Length >= MaxLengthBeforeOptionalSplit)
                    {
                        result.Add(tempBuffer);
                        tempBuffer = "";
                    }
                }
                else if (ShouldForceSplit(tempBuffer, input, i))
                {
                    result.Add(tempBuffer);
                    tempBuffer = "";
                }
            }

            if (!string.IsNullOrEmpty(tempBuffer))
            {
                result.Add(tempBuffer);
            }

            return result;
        }

        private bool ShouldForceSplit(string tempBuffer, string input, int currentIndex)
        {
            if (MaxLengthBeforeForcedSplit <= 0 || tempBuffer.Length < MaxLengthBeforeForcedSplit)
            {
                return false;
            }

            var current = input[currentIndex];
            if (char.IsWhiteSpace(current))
            {
                return true;
            }

            if (current == '、' || current == ',' || current == ';' || current == '；' || current == ':' || current == '：')
            {
                return true;
            }

            if (currentIndex + 1 >= input.Length)
            {
                return true;
            }

            return tempBuffer.Length >= MaxLengthBeforeForcedSplit * 2;
        }

        private bool IsSplitChar(string character)
        {
            foreach (var splitChar in splitCharsWithNewLine)
            {
                if (character == splitChar)
                {
                    return true;
                }
            }
            return false;
        }

        private bool IsOptionalSplitChar(string character)
        {
            foreach (var splitChar in OptionalSplitChars)
            {
                if (character == splitChar)
                {
                    return true;
                }
            }
            return false;
        }

        public virtual async UniTask ShowContentAsync(ILLMSession llmSession, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                if (llmSession.IsResponseDone && !IsParsing && llmContentQueue.Count == 0)
                {
                    break;
                }

                if (llmContentQueue.Count > 0)
                {
                    var contentItem = llmContentQueue.Dequeue();

                    if (ShowContentItemAsync != null)
                    {
                        await ShowContentItemAsync(contentItem, token);

                        if (InterSentenceDelayMs > 0)
                        {
                            await UniTask.Delay(InterSentenceDelayMs, cancellationToken: token);
                        }
                    }
                }
                else
                {
                    await UniTask.Delay(10, cancellationToken: token);
                }
            }
        }
    }

    public class LLMContentItem
    {
        public string Text { get; set; }
        public bool IsFirstItem { get; set; }
        public string Language { get; set; }
        public object Data { get; set; }

        public LLMContentItem(string text, bool isFirstItem, string language, object data = null)
        {
            Text = text;
            IsFirstItem = isFirstItem;
            Language = language;
            Data = data;
        }
    }
}
