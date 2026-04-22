/*
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ChatdollKit.LLM.ChatGPT
{
    public class ChatGPTService : LLMServiceBase
    {
        [Header("API configuration")]
        public string ApiKey;
        public string Model = "gpt-5.1";
        public string ChatCompletionUrl;
        public bool IsAzure;
        public bool IsOpenAICompatibleAPI;
        public int MaxTokens = 0;
        public float Temperature = 0.5f;
        public string ReasoningEffort = "none";
        public string ReasoningSummary = "";
        public float FrequencyPenalty = 0.0f;
        public bool Logprobs = false;
        public int TopLogprobs = 0;
        public float PresencePenalty = 0.0f;
        public List<string> Stop;

        [Header("Responses API")]
        public bool EnableWebSearch = true;
        public bool EnableFileSearch = false;
        public List<string> FileSearchVectorStoreIds = new List<string>();
        public bool EnableCodeInterpreter = false;
        public bool StoreResponses = false;

        [Header("Network configuration")]
        [SerializeField]
        protected int responseTimeoutSec = 30;

        [SerializeField]
        protected float noDataResponseTimeoutSec = 5.0f;

        protected JsonSerializerSettings messageSerializationSettings = new JsonSerializerSettings
        {
            TypeNameHandling = TypeNameHandling.All
        };

        protected override void UpdateContext(LLMSession llmSession)
        {
            var lastUserMessage = llmSession.Contexts.LastOrDefault();
            if (lastUserMessage is ChatGPTUserMessage chatGPTUserMessage)
            {
                chatGPTUserMessage.content.RemoveAll(part => !(part is TextContentPart));
                context.Add(lastUserMessage);
            }
            else
            {
                var lastUser = llmSession.Contexts.LastOrDefault(x => x is ChatGPTUserMessage);
                if (lastUser is ChatGPTUserMessage lastChatGPTUser)
                {
                    lastChatGPTUser.content.RemoveAll(part => !(part is TextContentPart));
                    context.Add(lastUser);
                }
            }

            if (!string.IsNullOrEmpty(llmSession.StreamBuffer))
            {
                context.Add(new ChatGPTAssistantMessage(llmSession.StreamBuffer));
            }

            contextUpdatedAt = Time.time;
        }

#pragma warning disable CS1998
        public override async UniTask<List<ILLMMessage>> MakePromptAsync(
            string userId,
            string inputText,
            Dictionary<string, object> payloads,
            CancellationToken token = default)
        {
            var messages = new List<ILLMMessage>();

            if (!string.IsNullOrEmpty(SystemMessageContent))
            {
                messages.Add(new ChatGPTSystemMessage(SystemMessageContent));
            }

            messages.AddRange(GetContext(historyTurns * 2));

            if (((Dictionary<string, object>)payloads["RequestPayloads"]).ContainsKey("imageBytes"))
            {
                var imageBytes = (byte[])((Dictionary<string, object>)payloads["RequestPayloads"])["imageBytes"];
                messages.Add(new ChatGPTUserMessage(
                    inputText,
                    "data:image/jpeg;base64," + Convert.ToBase64String(imageBytes)));
            }
            else if (((Dictionary<string, object>)payloads["RequestPayloads"]).ContainsKey("imageUrl"))
            {
                var imageUrl = (string)((Dictionary<string, object>)payloads["RequestPayloads"])["imageUrl"];
                messages.Add(new ChatGPTUserMessage(inputText, imageUrl));
            }
            else
            {
                messages.Add(new ChatGPTUserMessage(inputText));
            }

            return messages;
        }
#pragma warning restore CS1998

        public override async UniTask<ILLMSession> GenerateContentAsync(
            List<ILLMMessage> messages,
            Dictionary<string, object> payloads,
            bool useFunctions = true,
            int retryCounter = 1,
            CancellationToken token = default)
        {
            var requestPayloads = (Dictionary<string, object>)payloads["RequestPayloads"];
            var customParameters = requestPayloads.ContainsKey(CustomParameterKey)
                ? (Dictionary<string, string>)requestPayloads[CustomParameterKey]
                : new Dictionary<string, string>();

            var customHeaders = requestPayloads.ContainsKey(CustomHeaderKey)
                ? (Dictionary<string, string>)requestPayloads[CustomHeaderKey]
                : new Dictionary<string, string>();

            var chatGPTSession = new ChatGPTSession
            {
                Contexts = messages,
                ContextId = contextId
            };

            chatGPTSession.StreamingTask =
                StartStreamingAsync(chatGPTSession, customParameters, customHeaders, useFunctions, token);

            await WaitForResponseType(chatGPTSession, token);

            if (chatGPTSession.ResponseType == ResponseType.Timeout)
            {
                if (retryCounter > 0)
                {
                    Debug.LogWarning("ChatGPT timed out with no response data. Retrying ...");
                    chatGPTSession = (ChatGPTSession)await GenerateContentAsync(
                        messages,
                        payloads,
                        useFunctions,
                        retryCounter - 1,
                        token);
                }
                else
                {
                    Debug.LogError("ChatGPT timed out with no response data.");
                    chatGPTSession.ResponseType = ResponseType.Error;
                    chatGPTSession.StreamBuffer = ErrorMessageContent;
                }
            }

            return chatGPTSession;
        }

        public virtual async UniTask StartStreamingAsync(
            ChatGPTSession chatGPTSession,
            Dictionary<string, string> customParameters,
            Dictionary<string, string> customHeaders,
            bool useFunctions = true,
            CancellationToken token = default)
        {
            chatGPTSession.CurrentStreamBuffer = string.Empty;
            chatGPTSession.FunctionName = null;
            chatGPTSession.FunctionArguments = null;
            chatGPTSession.ToolCallId = null;
            chatGPTSession.ErrorBody = null;

            var data = new Dictionary<string, object>
            {
                { "model", Model },
                { "input", BuildResponsesInput(chatGPTSession.Contexts) },
                { "stream", true },
                { "store", StoreResponses }
            };

            var instructions = ExtractSystemInstructions(chatGPTSession.Contexts);
            if (!string.IsNullOrEmpty(instructions))
            {
                data["instructions"] = instructions;
            }

            if (MaxTokens > 0)
            {
                data["max_output_tokens"] = MaxTokens;
            }

            var normalizedReasoningEffort = NormalizeReasoningEffort(Model, ReasoningEffort);
            if (!string.IsNullOrEmpty(normalizedReasoningEffort))
            {
                var reasoning = new Dictionary<string, object>
                {
                    { "effort", normalizedReasoningEffort }
                };

                if (!string.IsNullOrWhiteSpace(ReasoningSummary))
                {
                    reasoning["summary"] = ReasoningSummary.Trim();
                }

                data["reasoning"] = reasoning;
            }

            var tools = new List<Dictionary<string, object>>();

            if (EnableWebSearch)
            {
                tools.Add(new Dictionary<string, object>
                {
                    { "type", "web_search" }
                });
            }

            if (EnableFileSearch && FileSearchVectorStoreIds != null && FileSearchVectorStoreIds.Count > 0)
            {
                tools.Add(new Dictionary<string, object>
                {
                    { "type", "file_search" },
                    { "vector_store_ids", FileSearchVectorStoreIds }
                });
            }

            if (EnableCodeInterpreter)
            {
                tools.Add(new Dictionary<string, object>
                {
                    { "type", "code_interpreter" },
                    { "container", new Dictionary<string, object> { { "type", "auto" } } }
                });
            }

            // custom function tools は web_search が安定してから戻す
            // if (useFunctions && Tools.Count > 0)
            // {
            //     foreach (var tool in Tools)
            //     {
            //         tools.Add(ConvertTool(tool));
            //     }
            // }

            if (tools.Count > 0)
            {
                data["tools"] = tools;
                data["tool_choice"] = "auto";
            }

            foreach (var p in customParameters)
            {
                data[p.Key] = TryParseJsonValue(p.Value);
            }

            using var streamRequest = new UnityWebRequest(
                string.IsNullOrEmpty(ChatCompletionUrl)
                    ? "https://api.openai.com/v1/responses"
                    : ChatCompletionUrl,
                "POST"
            );

            streamRequest.timeout = responseTimeoutSec;

            if (IsAzure)
            {
                streamRequest.SetRequestHeader("api-key", ApiKey);
            }
            else
            {
                streamRequest.SetRequestHeader("Authorization", "Bearer " + ApiKey);
            }

            streamRequest.SetRequestHeader("Content-Type", "application/json");
            streamRequest.SetRequestHeader("Accept", "text/event-stream");

            foreach (var h in customHeaders)
            {
                streamRequest.SetRequestHeader(h.Key, h.Value);
            }

            if (DebugMode)
            {
                Debug.Log($"Request to ChatGPT Responses API: {JsonConvert.SerializeObject(data)}");
            }

            var bodyRaw = System.Text.Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(data));
            streamRequest.uploadHandler = new UploadHandlerRaw(bodyRaw);

            var downloadHandler = new ChatGPTResponsesStreamDownloadHandler
            {
                DebugMode = DebugMode
            };

            downloadHandler.OnAnyEvent = () =>
            {
                if (chatGPTSession.ResponseType == ResponseType.None)
                {
                    chatGPTSession.ResponseType = ResponseType.Content;
                }
            };

            downloadHandler.SetReceivedChunk = chunk =>
            {
                chatGPTSession.ResponseType = ResponseType.Content;
                chatGPTSession.CurrentStreamBuffer += chunk;
                chatGPTSession.StreamBuffer += chunk;
            };

            downloadHandler.SetToolCallInfo = (callId, name, argumentsDelta) =>
            {
                chatGPTSession.ResponseType = ResponseType.Content;

                if (!string.IsNullOrEmpty(callId))
                {
                    chatGPTSession.ToolCallId = callId;
                }

                if (!string.IsNullOrEmpty(name))
                {
                    chatGPTSession.FunctionName = name;
                    if (chatGPTSession.FunctionArguments == null)
                    {
                        chatGPTSession.FunctionArguments = string.Empty;
                    }
                }

                if (!string.IsNullOrEmpty(argumentsDelta))
                {
                    chatGPTSession.FunctionArguments += argumentsDelta;
                }
            };

            downloadHandler.SetWebSearchInfo = activity =>
            {
                PublishWebSearchActivity(activity);
            };

            downloadHandler.SetErrorBody = body =>
            {
                chatGPTSession.ErrorBody = body;
            };

            streamRequest.downloadHandler = downloadHandler;

            _ = streamRequest.SendWebRequest();

            var noDataResponseTimeoutsAt = DateTime.Now.AddMilliseconds(noDataResponseTimeoutSec * 1000);
            while (true)
            {
                if (streamRequest.result == UnityWebRequest.Result.Success)
                {
                    break;
                }
                else if (streamRequest.downloadedBytes == 0 && DateTime.Now > noDataResponseTimeoutsAt)
                {
                    streamRequest.Abort();
                    chatGPTSession.ResponseType = ResponseType.Timeout;
                    break;
                }
                else if (streamRequest.isDone)
                {
                    var errorBody = chatGPTSession.ErrorBody;
                    if (string.IsNullOrEmpty(errorBody))
                    {
                        errorBody = streamRequest.downloadHandler?.text;
                    }

                    Debug.LogError(
                        $"ChatGPT ends with error ({streamRequest.result}): {streamRequest.error}\n{errorBody}");

                    chatGPTSession.ResponseType = ResponseType.Error;
                    break;
                }
                else if (token.IsCancellationRequested)
                {
                    Debug.Log("Preprocessing response from ChatGPT canceled.");
                    chatGPTSession.ResponseType = ResponseType.Error;
                    streamRequest.Abort();
                    break;
                }

                await UniTask.Delay(10);
            }

            if (chatGPTSession.ResponseType != ResponseType.Error &&
                chatGPTSession.ResponseType != ResponseType.Timeout)
            {
                UpdateContext(chatGPTSession);
            }
            else
            {
                Debug.LogWarning(
                    $"Messages are not added to context because response type is not success: {chatGPTSession.ResponseType}");
            }

            if (chatGPTSession.ResponseType == ResponseType.Error)
            {
                var errorBody = chatGPTSession.ErrorBody;
                throw new Exception(
                    $"ChatGPT ends with error ({streamRequest.result}): {streamRequest.error}\n{errorBody}");
            }

            var extractedTags = ExtractTags(chatGPTSession.CurrentStreamBuffer);
            if (extractedTags.Count > 0 && HandleExtractedTags != null)
            {
                HandleExtractedTags(extractedTags, chatGPTSession);
            }

            if (!string.IsNullOrEmpty(chatGPTSession.ToolCallId))
            {
                foreach (var tool in gameObject.GetComponents<ITool>())
                {
                    var toolSpec = tool.GetToolSpec();
                    if (toolSpec.name == chatGPTSession.FunctionName)
                    {
                        Debug.Log($"Execute tool: {toolSpec.name}({chatGPTSession.FunctionArguments})");
                        var toolResponse = await tool.ExecuteAsync(chatGPTSession.FunctionArguments, token);

                        chatGPTSession.Contexts.Add(
                            new ChatGPTFunctionMessage(toolResponse.Body, chatGPTSession.ToolCallId));

                        chatGPTSession.ToolCallId = null;
                        chatGPTSession.FunctionName = null;
                        chatGPTSession.FunctionArguments = null;

                        await StartStreamingAsync(chatGPTSession, customParameters, customHeaders, false, token);
                        return;
                    }
                }
            }
            else if (CaptureImage != null && extractedTags.ContainsKey("vision") && chatGPTSession.IsVisionAvailable)
            {
                chatGPTSession.IsVisionAvailable = false;

                var imageSource = extractedTags["vision"];
                var imageBytes = await CaptureImage(imageSource);

                if (imageBytes != null)
                {
                    chatGPTSession.Contexts.Add(new ChatGPTAssistantMessage(chatGPTSession.StreamBuffer));
                    chatGPTSession.Contexts.Add(new ChatGPTUserMessage(new List<IContentPart>()
                    {
                        new ImageUrlContentPart("data:image/jpeg;base64," + Convert.ToBase64String(imageBytes)),
                        new TextContentPart($"This is the image you captured. (source: {imageSource})")
                    }));
                }
                else
                {
                    chatGPTSession.Contexts.Add(
                        new ChatGPTUserMessage("Please inform the user that an error occurred while capturing the image."));
                }

                await StartStreamingAsync(chatGPTSession, customParameters, customHeaders, useFunctions, token);
                return;
            }

            chatGPTSession.IsResponseDone = true;

            if (DebugMode)
            {
                Debug.Log($"Response from ChatGPT: {JsonConvert.SerializeObject(chatGPTSession.StreamBuffer)}");
            }
        }

        private static string NormalizeReasoningEffort(string model, string reasoningEffort)
        {
            if (string.IsNullOrWhiteSpace(reasoningEffort))
            {
                return null;
            }

            var normalized = reasoningEffort.Trim().ToLowerInvariant();

            if (model != null && model.StartsWith("gpt-5.1", StringComparison.OrdinalIgnoreCase))
            {
                switch (normalized)
                {
                    case "none":
                    case "low":
                    case "medium":
                    case "high":
                        return normalized;
                    default:
                        Debug.LogWarning($"Unsupported reasoning.effort for {model}: {reasoningEffort}. Fallback to none.");
                        return "none";
                }
            }

            switch (normalized)
            {
                case "none":
                case "minimal":
                case "low":
                case "medium":
                case "high":
                case "xhigh":
                    return normalized;
                default:
                    Debug.LogWarning($"Unsupported reasoning.effort: {reasoningEffort}. Skip reasoning parameter.");
                    return null;
            }
        }

        private async UniTask WaitForResponseType(ChatGPTSession chatGPTSession, CancellationToken token)
        {
            while (chatGPTSession.ResponseType == ResponseType.None && !token.IsCancellationRequested)
            {
                await UniTask.Delay(10, cancellationToken: token);
            }

            if (chatGPTSession.ResponseType == ResponseType.Error && DebugMode)
            {
                Debug.Log("Error response");
            }
        }

        private void PublishWebSearchActivity(WebSearchActivity activity)
        {
            if (activity == null)
            {
                return;
            }

            if (DebugMode)
            {
                Debug.Log($"Web search: action={activity.ActionType}, query={activity.Query}, queries={activity.Queries?.Count ?? 0}, url={activity.Url}");
            }

            var presenter = ChatdollKit.Dialog.AgentActivityLogPresenter.Instance;
            if (presenter == null)
            {
                return;
            }

            var normalizedAction = NormalizeWebSearchActionType(activity.ActionType);

            if (!string.IsNullOrWhiteSpace(activity.Query))
            {
                presenter.AppendSearchStartedLog(activity.Query);
            }

            if (activity.Queries != null && activity.Queries.Count > 0)
            {
                presenter.AppendSearchQueriesLog(activity.Queries);
            }

            if (!string.IsNullOrWhiteSpace(activity.Url))
            {
                switch (normalizedAction)
                {
                    case "open":
                    case "visit":
                    case "navigate":
                        presenter.AppendSearchActionLog("open", activity.Url);
                        presenter.AppendUrlLog(activity.Url);
                        break;
                    case "read":
                    case "scan":
                    case "find":
                    case "page":
                        presenter.AppendSearchActionLog("read", activity.Url);
                        presenter.AppendPageReadingLog(activity.Url);
                        break;
                    default:
                        presenter.AppendSearchActionLog(activity.ActionType, activity.Url);
                        presenter.AppendUrlLog(activity.Url);
                        break;
                }

                return;
            }

            if (!string.IsNullOrWhiteSpace(activity.ActionType))
            {
                var detail = !string.IsNullOrWhiteSpace(activity.Query)
                    ? activity.Query
                    : (activity.Queries != null && activity.Queries.Count > 0 ? string.Join(" / ", activity.Queries) : "詳細なし");
                presenter.AppendSearchActionLog(activity.ActionType, detail);
            }
        }

        private string NormalizeWebSearchActionType(string actionType)
        {
            if (string.IsNullOrWhiteSpace(actionType))
            {
                return string.Empty;
            }

            var normalized = actionType.Trim().ToLowerInvariant();
            if (normalized.Contains("open")) return "open";
            if (normalized.Contains("visit")) return "visit";
            if (normalized.Contains("navigate")) return "navigate";
            if (normalized.Contains("read")) return "read";
            if (normalized.Contains("scan")) return "scan";
            if (normalized.Contains("find")) return "find";
            if (normalized.Contains("page")) return "page";
            if (normalized.Contains("search")) return "search";
            return normalized;
        }

        protected virtual object BuildResponsesInput(List<ILLMMessage> contexts)
        {
            var items = new List<Dictionary<string, object>>();

            foreach (var contextItem in contexts)
            {
                switch (contextItem)
                {
                    case ChatGPTSystemMessage:
                        break;

                    case ChatGPTUserMessage userMessage:
                        items.Add(new Dictionary<string, object>
                        {
                            { "role", "user" },
                            { "content", ConvertUserContentParts(userMessage.content) }
                        });
                        break;

                    case ChatGPTAssistantMessage assistantMessage:
                        if (!string.IsNullOrEmpty(assistantMessage.content))
                        {
                            items.Add(new Dictionary<string, object>
                            {
                                { "role", "assistant" },
                                { "content", new List<Dictionary<string, object>>
                                    {
                                        new Dictionary<string, object>
                                        {
                                            { "type", "output_text" },
                                            { "text", assistantMessage.content }
                                        }
                                    }
                                }
                            });
                        }
                        break;

                    case ChatGPTFunctionMessage functionMessage:
                        if (!string.IsNullOrEmpty(functionMessage.tool_call_id))
                        {
                            items.Add(new Dictionary<string, object>
                            {
                                { "type", "function_call_output" },
                                { "call_id", functionMessage.tool_call_id },
                                { "output", functionMessage.content ?? string.Empty }
                            });
                        }
                        break;
                }
            }

            return items;
        }

        protected virtual List<Dictionary<string, object>> ConvertUserContentParts(List<IContentPart> parts)
        {
            var content = new List<Dictionary<string, object>>();
            if (parts == null)
            {
                return content;
            }

            foreach (var part in parts)
            {
                switch (part)
                {
                    case TextContentPart textPart:
                        content.Add(new Dictionary<string, object>
                        {
                            { "type", "input_text" },
                            { "text", textPart.text }
                        });
                        break;

                    case ImageUrlContentPart imagePart:
                        if (imagePart.image_url != null &&
                            imagePart.image_url.TryGetValue("url", out var imageUrl))
                        {
                            content.Add(new Dictionary<string, object>
                            {
                                { "type", "input_image" },
                                { "image_url", imageUrl }
                            });
                        }
                        break;
                }
            }

            return content;
        }

        protected virtual string ExtractSystemInstructions(List<ILLMMessage> contexts)
        {
            var systemMessages = contexts
                .OfType<ChatGPTSystemMessage>()
                .Select(x => x.content)
                .Where(x => !string.IsNullOrEmpty(x))
                .Distinct()
                .ToList();

            if (!string.IsNullOrEmpty(SystemMessageContent))
            {
                systemMessages.Insert(0, SystemMessageContent);
            }

            return systemMessages.Count == 0 ? null : string.Join("\n\n", systemMessages.Distinct());
        }

        protected virtual object TryParseJsonValue(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return value;
            }

            try
            {
                return JToken.Parse(value);
            }
            catch
            {
                return value;
            }
        }

        protected class ChatGPTResponsesStreamDownloadHandler : DownloadHandlerScript
        {
            public Action OnAnyEvent;
            public Action<string> SetReceivedChunk;
            public Action<string, string, string> SetToolCallInfo;
            public Action<WebSearchActivity> SetWebSearchInfo;
            public Action<string> SetErrorBody;
            public bool DebugMode = false;

            private string pending = string.Empty;
            private string currentEvent = string.Empty;
            private string currentFunctionCallId = string.Empty;
            private string currentFunctionName = string.Empty;

            protected override bool ReceiveData(byte[] data, int dataLength)
            {
                if (data == null || dataLength < 1) return false;

                pending += System.Text.Encoding.UTF8.GetString(data, 0, dataLength);
                if (DebugMode)
                {
                    Debug.Log($"Chunk from ChatGPT Responses API: {pending}");
                }

                var normalized = pending.Replace("\r\n", "\n");
                var events = normalized.Split(new[] { "\n\n" }, StringSplitOptions.None);

                if (!normalized.EndsWith("\n\n"))
                {
                    pending = events[events.Length - 1];
                    events = events.Take(events.Length - 1).ToArray();
                }
                else
                {
                    pending = string.Empty;
                }

                foreach (var evt in events)
                {
                    ProcessEvent(evt);
                }

                return true;
            }

            private void ProcessEvent(string evt)
            {
                if (string.IsNullOrWhiteSpace(evt))
                {
                    return;
                }

                currentEvent = string.Empty;
                var dataLines = new List<string>();

                foreach (var rawLine in evt.Split('\n'))
                {
                    var line = rawLine.TrimEnd();

                    if (line.StartsWith("event:"))
                    {
                        currentEvent = line.Substring(6).Trim();
                    }
                    else if (line.StartsWith("data:"))
                    {
                        dataLines.Add(line.Substring(5).TrimStart());
                    }
                }

                var dataText = string.Join("\n", dataLines);
                if (string.IsNullOrWhiteSpace(dataText) || dataText == "[DONE]")
                {
                    return;
                }

                JObject j;
                try
                {
                    j = JObject.Parse(dataText);
                }
                catch
                {
                    if (DebugMode)
                    {
                        Debug.LogWarning($"Failed to parse SSE data: {dataText}");
                    }
                    return;
                }

                OnAnyEvent?.Invoke();
                var type = (string)j["type"] ?? currentEvent;

                switch (type)
                {
                    case "response.output_text.delta":
                        var delta = (string)j["delta"];
                        if (!string.IsNullOrEmpty(delta))
                        {
                            SetReceivedChunk?.Invoke(delta);
                        }
                        break;

                    case "response.function_call_arguments.delta":
                        var argsDelta = (string)j["delta"];
                        SetToolCallInfo?.Invoke(currentFunctionCallId, currentFunctionName, argsDelta);
                        break;

                    case "response.output_item.added":
                    case "response.output_item.done":
                        HandleOutputItem(j["item"] as JObject);
                        break;

                    case "response.error":
                        SetErrorBody?.Invoke(dataText);
                        break;
                }
            }

            private void HandleOutputItem(JObject item)
            {
                if (item == null)
                {
                    return;
                }

                var itemType = (string)item["type"];
                switch (itemType)
                {
                    case "function_call":
                        currentFunctionCallId = (string)item["call_id"] ?? (string)item["id"];
                        currentFunctionName = (string)item["name"];
                        SetToolCallInfo?.Invoke(currentFunctionCallId, currentFunctionName, null);
                        break;

                    case "web_search_call":
                        var action = item["action"] as JObject;
                        if (action == null)
                        {
                            return;
                        }

                        var actionType = (string)action["type"];
                        var queries = action["queries"]?.ToObject<List<string>>();
                        var query = (string)action["query"];
                        var url = (string)action["url"];

                        SetWebSearchInfo?.Invoke(new WebSearchActivity()
                        {
                            ActionType = actionType,
                            Query = query,
                            Queries = queries,
                            Url = url
                        });
                        break;
                }
            }
        }
    }

    public class WebSearchActivity
    {
        public string ActionType { get; set; }
        public string Query { get; set; }
        public List<string> Queries { get; set; }
        public string Url { get; set; }
    }

    public class ChatGPTSession : LLMSession
    {
        public string ToolCallId { get; set; }
        public string ErrorBody { get; set; }
    }

    public class ChatGPTSystemMessage : ILLMMessage
    {
        public string role { get; } = "system";
        public string content { get; set; }

        public ChatGPTSystemMessage(string content = null)
        {
            this.content = content;
        }
    }

    public class ChatGPTUserMessage : ILLMMessage
    {
        public string role { get; } = "user";
        public List<IContentPart> content { get; set; }

        [JsonConstructor]
        public ChatGPTUserMessage(string role, List<IContentPart> content)
        {
            this.role = role;
            this.content = content;
        }

        public ChatGPTUserMessage(List<IContentPart> content = null)
        {
            this.content = content;
        }

        public ChatGPTUserMessage(string text)
        {
            content = new List<IContentPart>();
            content.Add(new TextContentPart(text));
        }

        public ChatGPTUserMessage(string text, string imageUrl)
        {
            content = new List<IContentPart>();
            if (!string.IsNullOrEmpty(text))
            {
                content.Add(new TextContentPart(text));
            }
            if (!string.IsNullOrEmpty(imageUrl))
            {
                content.Add(new ImageUrlContentPart(imageUrl));
            }
        }
    }

    public class ChatGPTAssistantMessage : ILLMMessage
    {
        public string role { get; } = "assistant";
        public string content { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<Dictionary<string, object>> tool_calls { get; set; }

        [JsonConstructor]
        public ChatGPTAssistantMessage(string role, string content)
        {
            this.role = role;
            this.content = content;
        }

        public ChatGPTAssistantMessage(
            string content = null,
            List<Dictionary<string, object>> tool_calls = null)
        {
            this.content = content;
            this.tool_calls = tool_calls;
        }
    }

    public class ChatGPTFunctionMessage : ILLMMessage
    {
        public string role { get; } = "tool";
        public string content { get; set; }
        public string tool_call_id { get; set; }

        [JsonConstructor]
        public ChatGPTFunctionMessage(string role, string content, string tool_call_id = null)
        {
            this.role = role;
            this.content = content;
            this.tool_call_id = tool_call_id;
        }

        public ChatGPTFunctionMessage(string content = null, string tool_call_id = null)
        {
            this.content = content;
            this.tool_call_id = tool_call_id;
        }
    }

    public interface IContentPart
    {
        string type { get; }
    }

    public class TextContentPart : IContentPart
    {
        public string type { get; } = "text";
        public string text { get; set; }

        public TextContentPart(string text)
        {
            this.text = text;
        }
    }

    public class ImageUrlContentPart : IContentPart
    {
        public string type { get; } = "image_url";
        public Dictionary<string, string> image_url { get; set; }

        public ImageUrlContentPart(string image_url)
        {
            this.image_url = new Dictionary<string, string>() { { "url", image_url } };
        }
    }

    public class ChatGPTFunction : LLMTool
    {
        public ChatGPTFunction(string name, string description) : base(name, description)
        {
            this.name = name;
            this.description = description;
            parameters = new ChatGPTFunctionParameters();
        }
    }

    public class ChatGPTFunctionParameters : LLMToolParameters
    {
    }
}
*/

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ChatdollKit.LLM.ChatGPT
{
    public class ChatGPTService : LLMServiceBase
    {
        [Header("API configuration")]
        public string ApiKey;
        public string Model = "gpt-5.1";
        public string ChatCompletionUrl;
        public bool IsAzure;
        public bool IsOpenAICompatibleAPI;
        public int MaxTokens = 0;
        public float Temperature = 0.5f;
        public string ReasoningEffort = "none";
        public float FrequencyPenalty = 0.0f;
        public bool Logprobs = false;
        public int TopLogprobs = 0;
        public float PresencePenalty = 0.0f;
        public List<string> Stop;

        [Header("Responses API")]
        public bool EnableWebSearch = true;
        public bool StoreResponses = false;

        [Header("Network configuration")]
        [SerializeField]
        protected int responseTimeoutSec = 30;

        [SerializeField]
        protected float noDataResponseTimeoutSec = 5.0f;

        protected JsonSerializerSettings messageSerializationSettings = new JsonSerializerSettings
        {
            TypeNameHandling = TypeNameHandling.All
        };

        protected override void UpdateContext(LLMSession llmSession)
        {
            var lastUserMessage = llmSession.Contexts.LastOrDefault();
            if (lastUserMessage is ChatGPTUserMessage chatGPTUserMessage)
            {
                chatGPTUserMessage.content.RemoveAll(part => !(part is TextContentPart));
                context.Add(lastUserMessage);
            }
            else
            {
                var lastUser = llmSession.Contexts.LastOrDefault(x => x is ChatGPTUserMessage);
                if (lastUser is ChatGPTUserMessage lastChatGPTUser)
                {
                    lastChatGPTUser.content.RemoveAll(part => !(part is TextContentPart));
                    context.Add(lastUser);
                }
            }

            if (!string.IsNullOrEmpty(llmSession.StreamBuffer))
            {
                context.Add(new ChatGPTAssistantMessage(llmSession.StreamBuffer));
            }

            contextUpdatedAt = Time.time;
        }

#pragma warning disable CS1998
        public override async UniTask<List<ILLMMessage>> MakePromptAsync(
            string userId,
            string inputText,
            Dictionary<string, object> payloads,
            CancellationToken token = default)
        {
            var messages = new List<ILLMMessage>();

            if (!string.IsNullOrEmpty(SystemMessageContent))
            {
                messages.Add(new ChatGPTSystemMessage(SystemMessageContent));
            }

            messages.AddRange(GetContext(historyTurns * 2));

            if (((Dictionary<string, object>)payloads["RequestPayloads"]).ContainsKey("imageBytes"))
            {
                var imageBytes = (byte[])((Dictionary<string, object>)payloads["RequestPayloads"])["imageBytes"];
                messages.Add(new ChatGPTUserMessage(
                    inputText,
                    "data:image/jpeg;base64," + Convert.ToBase64String(imageBytes)));
            }
            else if (((Dictionary<string, object>)payloads["RequestPayloads"]).ContainsKey("imageUrl"))
            {
                var imageUrl = (string)((Dictionary<string, object>)payloads["RequestPayloads"])["imageUrl"];
                messages.Add(new ChatGPTUserMessage(inputText, imageUrl));
            }
            else
            {
                messages.Add(new ChatGPTUserMessage(inputText));
            }

            return messages;
        }
#pragma warning restore CS1998

        public override async UniTask<ILLMSession> GenerateContentAsync(
            List<ILLMMessage> messages,
            Dictionary<string, object> payloads,
            bool useFunctions = true,
            int retryCounter = 1,
            CancellationToken token = default)
        {
            var requestPayloads = (Dictionary<string, object>)payloads["RequestPayloads"];
            var customParameters = requestPayloads.ContainsKey(CustomParameterKey)
                ? (Dictionary<string, string>)requestPayloads[CustomParameterKey]
                : new Dictionary<string, string>();

            var customHeaders = requestPayloads.ContainsKey(CustomHeaderKey)
                ? (Dictionary<string, string>)requestPayloads[CustomHeaderKey]
                : new Dictionary<string, string>();

            var chatGPTSession = new ChatGPTSession
            {
                Contexts = messages,
                ContextId = contextId
            };

            chatGPTSession.StreamingTask =
                StartStreamingAsync(chatGPTSession, customParameters, customHeaders, useFunctions, token);

            await WaitForResponseType(chatGPTSession, token);

            if (chatGPTSession.ResponseType == ResponseType.Timeout)
            {
                if (retryCounter > 0)
                {
                    Debug.LogWarning("ChatGPT timed out with no response data. Retrying ...");
                    chatGPTSession = (ChatGPTSession)await GenerateContentAsync(
                        messages,
                        payloads,
                        useFunctions,
                        retryCounter - 1,
                        token);
                }
                else
                {
                    Debug.LogError("ChatGPT timed out with no response data.");
                    chatGPTSession.ResponseType = ResponseType.Error;
                    chatGPTSession.StreamBuffer = ErrorMessageContent;
                }
            }

            return chatGPTSession;
        }

        public void ResetConversationContext()
        {
            ClearContext();
            contextUpdatedAt = Time.time;
        }

        public void AppendConversationContextMessage(string role, string text)
        {
            if (string.IsNullOrWhiteSpace(role) || string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            switch (role)
            {
                case "system":
                    context.Add(new ChatGPTSystemMessage(text));
                    break;

                case "user":
                    context.Add(new ChatGPTUserMessage(text));
                    break;

                case "assistant":
                    context.Add(new ChatGPTAssistantMessage(text));
                    break;
            }

            contextUpdatedAt = Time.time;
        }
        public virtual async UniTask StartStreamingAsync(
            ChatGPTSession chatGPTSession,
            Dictionary<string, string> customParameters,
            Dictionary<string, string> customHeaders,
            bool useFunctions = true,
            CancellationToken token = default)
        {
            chatGPTSession.CurrentStreamBuffer = string.Empty;
            chatGPTSession.FunctionName = null;
            chatGPTSession.FunctionArguments = null;
            chatGPTSession.ToolCallId = null;
            chatGPTSession.ErrorBody = null;

            var data = new Dictionary<string, object>
            {
                { "model", Model },
                { "input", BuildResponsesInput(chatGPTSession.Contexts) },
                { "stream", true },
                { "store", StoreResponses }
            };

            var instructions = ExtractSystemInstructions(chatGPTSession.Contexts);
            if (!string.IsNullOrEmpty(instructions))
            {
                data["instructions"] = instructions;
            }

            if (MaxTokens > 0)
            {
                data["max_output_tokens"] = MaxTokens;
            }

            var normalizedReasoningEffort = NormalizeReasoningEffort(Model, ReasoningEffort);
            if (!string.IsNullOrEmpty(normalizedReasoningEffort))
            {
                data["reasoning"] = new Dictionary<string, object>
                {
                    { "effort", normalizedReasoningEffort }
                };
            }

            var tools = new List<Dictionary<string, object>>();

            if (EnableWebSearch)
            {
                tools.Add(new Dictionary<string, object>
                {
                    { "type", "web_search" }
                });
            }

            // custom function tools は web_search が安定してから戻す
            // if (useFunctions && Tools.Count > 0)
            // {
            //     foreach (var tool in Tools)
            //     {
            //         tools.Add(ConvertTool(tool));
            //     }
            // }

            if (tools.Count > 0)
            {
                data["tools"] = tools;
                data["tool_choice"] = "auto";
            }

            foreach (var p in customParameters)
            {
                data[p.Key] = TryParseJsonValue(p.Value);
            }

            using var streamRequest = new UnityWebRequest(
                string.IsNullOrEmpty(ChatCompletionUrl)
                    ? "https://api.openai.com/v1/responses"
                    : ChatCompletionUrl,
                "POST"
            );

            streamRequest.timeout = responseTimeoutSec;

            if (IsAzure)
            {
                streamRequest.SetRequestHeader("api-key", ApiKey);
            }
            else
            {
                streamRequest.SetRequestHeader("Authorization", "Bearer " + ApiKey);
            }

            streamRequest.SetRequestHeader("Content-Type", "application/json");
            streamRequest.SetRequestHeader("Accept", "text/event-stream");

            foreach (var h in customHeaders)
            {
                streamRequest.SetRequestHeader(h.Key, h.Value);
            }

            if (DebugMode)
            {
                Debug.Log($"Request to ChatGPT Responses API: {JsonConvert.SerializeObject(data)}");
            }

            var bodyRaw = System.Text.Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(data));
            streamRequest.uploadHandler = new UploadHandlerRaw(bodyRaw);

            var downloadHandler = new ChatGPTResponsesStreamDownloadHandler
            {
                DebugMode = DebugMode
            };

            downloadHandler.OnAnyEvent = () =>
            {
                if (chatGPTSession.ResponseType == ResponseType.None)
                {
                    chatGPTSession.ResponseType = ResponseType.Content;
                }
            };

            downloadHandler.SetReceivedChunk = chunk =>
            {
                chatGPTSession.ResponseType = ResponseType.Content;
                chatGPTSession.CurrentStreamBuffer += chunk;
                chatGPTSession.StreamBuffer += chunk;
            };

            downloadHandler.SetToolCallInfo = (callId, name, argumentsDelta) =>
            {
                chatGPTSession.ResponseType = ResponseType.Content;

                if (!string.IsNullOrEmpty(callId))
                {
                    chatGPTSession.ToolCallId = callId;
                }

                if (!string.IsNullOrEmpty(name))
                {
                    chatGPTSession.FunctionName = name;
                    if (chatGPTSession.FunctionArguments == null)
                    {
                        chatGPTSession.FunctionArguments = string.Empty;
                    }
                }

                if (!string.IsNullOrEmpty(argumentsDelta))
                {
                    chatGPTSession.FunctionArguments += argumentsDelta;
                }
            };

            downloadHandler.SetWebSearchInfo = message =>
            {
                PublishWebSearchEvent(message);
            };

            downloadHandler.SetErrorBody = body =>
            {
                chatGPTSession.ErrorBody = body;
            };

            streamRequest.downloadHandler = downloadHandler;

            _ = streamRequest.SendWebRequest();

            var noDataResponseTimeoutsAt = DateTime.Now.AddMilliseconds(noDataResponseTimeoutSec * 1000);
            while (true)
            {
                if (streamRequest.result == UnityWebRequest.Result.Success)
                {
                    break;
                }
                else if (streamRequest.downloadedBytes == 0 && DateTime.Now > noDataResponseTimeoutsAt)
                {
                    streamRequest.Abort();
                    chatGPTSession.ResponseType = ResponseType.Timeout;
                    break;
                }
                else if (streamRequest.isDone)
                {
                    var errorBody = chatGPTSession.ErrorBody;
                    if (string.IsNullOrEmpty(errorBody))
                    {
                        errorBody = streamRequest.downloadHandler?.text;
                    }

                    Debug.LogError(
                        $"ChatGPT ends with error ({streamRequest.result}): {streamRequest.error}\n{errorBody}");

                    chatGPTSession.ResponseType = ResponseType.Error;
                    break;
                }
                else if (token.IsCancellationRequested)
                {
                    Debug.Log("Preprocessing response from ChatGPT canceled.");
                    chatGPTSession.ResponseType = ResponseType.Error;
                    streamRequest.Abort();
                    break;
                }

                await UniTask.Delay(10);
            }

            if (chatGPTSession.ResponseType != ResponseType.Error &&
                chatGPTSession.ResponseType != ResponseType.Timeout)
            {
                UpdateContext(chatGPTSession);
            }
            else
            {
                Debug.LogWarning(
                    $"Messages are not added to context because response type is not success: {chatGPTSession.ResponseType}");
            }

            if (chatGPTSession.ResponseType == ResponseType.Error)
            {
                var errorBody = chatGPTSession.ErrorBody;
                throw new Exception(
                    $"ChatGPT ends with error ({streamRequest.result}): {streamRequest.error}\n{errorBody}");
            }

            var extractedTags = ExtractTags(chatGPTSession.CurrentStreamBuffer);
            if (extractedTags.Count > 0 && HandleExtractedTags != null)
            {
                HandleExtractedTags(extractedTags, chatGPTSession);
            }

            if (!string.IsNullOrEmpty(chatGPTSession.ToolCallId))
            {
                foreach (var tool in gameObject.GetComponents<ITool>())
                {
                    var toolSpec = tool.GetToolSpec();
                    if (toolSpec.name == chatGPTSession.FunctionName)
                    {
                        Debug.Log($"Execute tool: {toolSpec.name}({chatGPTSession.FunctionArguments})");
                        var toolResponse = await tool.ExecuteAsync(chatGPTSession.FunctionArguments, token);

                        chatGPTSession.Contexts.Add(
                            new ChatGPTFunctionMessage(toolResponse.Body, chatGPTSession.ToolCallId));

                        chatGPTSession.ToolCallId = null;
                        chatGPTSession.FunctionName = null;
                        chatGPTSession.FunctionArguments = null;

                        await StartStreamingAsync(chatGPTSession, customParameters, customHeaders, false, token);
                        return;
                    }
                }
            }
            else if (CaptureImage != null && extractedTags.ContainsKey("vision") && chatGPTSession.IsVisionAvailable)
            {
                chatGPTSession.IsVisionAvailable = false;

                var imageSource = extractedTags["vision"];
                var imageBytes = await CaptureImage(imageSource);

                if (imageBytes != null)
                {
                    chatGPTSession.Contexts.Add(new ChatGPTAssistantMessage(chatGPTSession.StreamBuffer));
                    chatGPTSession.Contexts.Add(new ChatGPTUserMessage(new List<IContentPart>()
                    {
                        new ImageUrlContentPart("data:image/jpeg;base64," + Convert.ToBase64String(imageBytes)),
                        new TextContentPart($"This is the image you captured. (source: {imageSource})")
                    }));
                }
                else
                {
                    chatGPTSession.Contexts.Add(
                        new ChatGPTUserMessage("Please inform the user that an error occurred while capturing the image."));
                }

                await StartStreamingAsync(chatGPTSession, customParameters, customHeaders, useFunctions, token);
                return;
            }

            chatGPTSession.IsResponseDone = true;

            if (DebugMode)
            {
                Debug.Log($"Response from ChatGPT: {JsonConvert.SerializeObject(chatGPTSession.StreamBuffer)}");
            }
        }

        private static string NormalizeReasoningEffort(string model, string reasoningEffort)
        {
            if (string.IsNullOrWhiteSpace(reasoningEffort))
            {
                return null;
            }

            var normalized = reasoningEffort.Trim().ToLowerInvariant();

            if (model != null && model.StartsWith("gpt-5.1", StringComparison.OrdinalIgnoreCase))
            {
                switch (normalized)
                {
                    case "none":
                    case "low":
                    case "medium":
                    case "high":
                        return normalized;
                    default:
                        Debug.LogWarning($"Unsupported reasoning.effort for {model}: {reasoningEffort}. Fallback to none.");
                        return "none";
                }
            }

            switch (normalized)
            {
                case "none":
                case "minimal":
                case "low":
                case "medium":
                case "high":
                case "xhigh":
                    return normalized;
                default:
                    Debug.LogWarning($"Unsupported reasoning.effort: {reasoningEffort}. Skip reasoning parameter.");
                    return null;
            }
        }

        private async UniTask WaitForResponseType(ChatGPTSession chatGPTSession, CancellationToken token)
        {
            while (chatGPTSession.ResponseType == ResponseType.None && !token.IsCancellationRequested)
            {
                await UniTask.Delay(10, cancellationToken: token);
            }

            if (chatGPTSession.ResponseType == ResponseType.Error && DebugMode)
            {
                Debug.Log("Error response");
            }
        }

        private void PublishWebSearchEvent(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            global::ObservationHub.PublishWebSearchMessage(message);

            if (DebugMode)
            {
                Debug.Log($"Web search: {message}");
            }

            var presenter = ChatdollKit.Dialog.AgentActivityLogPresenter.Instance;
            if (presenter == null)
            {
                return;
            }

            if (message.StartsWith("search_started:", StringComparison.OrdinalIgnoreCase))
            {
                presenter.AppendSearchStartedLog(
                    message.Substring("search_started:".Length).Trim());
                return;
            }

            if (message.StartsWith("search_queries:", StringComparison.OrdinalIgnoreCase))
            {
                var raw = message.Substring("search_queries:".Length).Trim();
                var queries = raw
                    .Split(new[] { " || " }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Trim())
                    .Where(x => !string.IsNullOrEmpty(x))
                    .ToList();

                if (queries.Count > 0)
                {
                    presenter.AppendSearchQueriesLog(queries);
                }
                return;
            }

            if (message.StartsWith("search_action:", StringComparison.OrdinalIgnoreCase))
            {
                var raw = message.Substring("search_action:".Length);
                var sepIndex = raw.IndexOf('|');
                if (sepIndex >= 0)
                {
                    var action = raw.Substring(0, sepIndex).Trim();
                    var detail = raw.Substring(sepIndex + 1).Trim();
                    presenter.AppendSearchActionLog(action, detail);
                }
                else
                {
                    presenter.AppendLog(raw.Trim());
                }
                return;
            }

            if (message.StartsWith("page_open:", StringComparison.OrdinalIgnoreCase))
            {
                var url = message.Substring("page_open:".Length).Trim();
                presenter.AppendSearchActionLog("open", url);
                presenter.AppendUrlLog(url);
                return;
            }

            if (message.StartsWith("page_reading:", StringComparison.OrdinalIgnoreCase))
            {
                var url = message.Substring("page_reading:".Length).Trim();
                presenter.AppendSearchActionLog("read", url);
                presenter.AppendPageReadingLog(url);
                return;
            }

            if (message.StartsWith("search_results:", StringComparison.OrdinalIgnoreCase))
            {
                var detail = message.Substring("search_results:".Length).Trim();
                presenter.AppendLog($"検索結果取得: {detail}");
                return;
            }

            if (message.StartsWith("summary:", StringComparison.OrdinalIgnoreCase))
            {
                presenter.AppendLog(message.Substring("summary:".Length).Trim());
                return;
            }

            presenter.AppendLog(message);
        }


        protected virtual object BuildResponsesInput(List<ILLMMessage> contexts)
        {
            var items = new List<Dictionary<string, object>>();

            foreach (var contextItem in contexts)
            {
                switch (contextItem)
                {
                    case ChatGPTSystemMessage:
                        break;

                    case ChatGPTUserMessage userMessage:
                        items.Add(new Dictionary<string, object>
                        {
                            { "role", "user" },
                            { "content", ConvertUserContentParts(userMessage.content) }
                        });
                        break;

                    case ChatGPTAssistantMessage assistantMessage:
                        if (!string.IsNullOrEmpty(assistantMessage.content))
                        {
                            items.Add(new Dictionary<string, object>
                            {
                                { "role", "assistant" },
                                { "content", new List<Dictionary<string, object>>
                                    {
                                        new Dictionary<string, object>
                                        {
                                            { "type", "output_text" },
                                            { "text", assistantMessage.content }
                                        }
                                    }
                                }
                            });
                        }
                        break;

                    case ChatGPTFunctionMessage functionMessage:
                        if (!string.IsNullOrEmpty(functionMessage.tool_call_id))
                        {
                            items.Add(new Dictionary<string, object>
                            {
                                { "type", "function_call_output" },
                                { "call_id", functionMessage.tool_call_id },
                                { "output", functionMessage.content ?? string.Empty }
                            });
                        }
                        break;
                }
            }

            return items;
        }

        protected virtual List<Dictionary<string, object>> ConvertUserContentParts(List<IContentPart> parts)
        {
            var content = new List<Dictionary<string, object>>();
            if (parts == null)
            {
                return content;
            }

            foreach (var part in parts)
            {
                switch (part)
                {
                    case TextContentPart textPart:
                        content.Add(new Dictionary<string, object>
                        {
                            { "type", "input_text" },
                            { "text", textPart.text }
                        });
                        break;

                    case ImageUrlContentPart imagePart:
                        if (imagePart.image_url != null &&
                            imagePart.image_url.TryGetValue("url", out var imageUrl))
                        {
                            content.Add(new Dictionary<string, object>
                            {
                                { "type", "input_image" },
                                { "image_url", imageUrl }
                            });
                        }
                        break;
                }
            }

            return content;
        }

        protected virtual string ExtractSystemInstructions(List<ILLMMessage> contexts)
        {
            var systemMessages = contexts
                .OfType<ChatGPTSystemMessage>()
                .Select(x => x.content)
                .Where(x => !string.IsNullOrEmpty(x))
                .Distinct()
                .ToList();

            if (!string.IsNullOrEmpty(SystemMessageContent))
            {
                systemMessages.Insert(0, SystemMessageContent);
            }

            return systemMessages.Count == 0 ? null : string.Join("\n\n", systemMessages.Distinct());
        }

        protected virtual object TryParseJsonValue(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return value;
            }

            try
            {
                return JToken.Parse(value);
            }
            catch
            {
                return value;
            }
        }

        protected class ChatGPTResponsesStreamDownloadHandler : DownloadHandlerScript
        {
            public Action OnAnyEvent;
            public Action<string> SetReceivedChunk;
            public Action<string, string, string> SetToolCallInfo;
            public Action<string> SetWebSearchInfo;
            public Action<string> SetErrorBody;
            public bool DebugMode = false;

            private readonly Dictionary<string, WebSearchActionInfo> webSearchActions = new Dictionary<string, WebSearchActionInfo>();
            private string pending = string.Empty;
            private string currentEvent = string.Empty;
            private string currentFunctionCallId = string.Empty;
            private string currentFunctionName = string.Empty;

            protected override bool ReceiveData(byte[] data, int dataLength)
            {
                if (data == null || dataLength < 1) return false;

                pending += System.Text.Encoding.UTF8.GetString(data, 0, dataLength);
                if (DebugMode)
                {
                    Debug.Log($"Chunk from ChatGPT Responses API: {pending}");
                }

                var normalized = pending.Replace("\r\n", "\n");
                var events = normalized.Split(new[] { "\n\n" }, StringSplitOptions.None);

                if (!normalized.EndsWith("\n\n"))
                {
                    pending = events[events.Length - 1];
                    events = events.Take(events.Length - 1).ToArray();
                }
                else
                {
                    pending = string.Empty;
                }

                foreach (var evt in events)
                {
                    ProcessEvent(evt);
                }

                return true;
            }

            private void ProcessEvent(string evt)
            {
                if (string.IsNullOrWhiteSpace(evt))
                {
                    return;
                }

                currentEvent = string.Empty;
                var dataLines = new List<string>();

                foreach (var rawLine in evt.Split('\n'))
                {
                    var line = rawLine.TrimEnd();

                    if (line.StartsWith("event:"))
                    {
                        currentEvent = line.Substring(6).Trim();
                    }
                    else if (line.StartsWith("data:"))
                    {
                        dataLines.Add(line.Substring(5).TrimStart());
                    }
                }

                var dataText = string.Join("\n", dataLines);
                if (string.IsNullOrWhiteSpace(dataText) || dataText == "[DONE]")
                {
                    return;
                }

                JObject j;
                try
                {
                    j = JObject.Parse(dataText);
                }
                catch
                {
                    if (DebugMode)
                    {
                        Debug.LogWarning($"Failed to parse SSE data: {dataText}");
                    }
                    return;
                }

                OnAnyEvent?.Invoke();
                var type = (string)j["type"] ?? currentEvent;

                switch (type)
                {
                    case "response.output_text.delta":
                        var delta = (string)j["delta"];
                        if (!string.IsNullOrEmpty(delta))
                        {
                            SetReceivedChunk?.Invoke(delta);
                        }
                        break;

                    case "response.function_call_arguments.delta":
                        var argsDelta = (string)j["delta"];
                        SetToolCallInfo?.Invoke(currentFunctionCallId, currentFunctionName, argsDelta);
                        break;

                    case "response.reasoning_summary_text.delta":
                    case "response.reasoning_summary.delta":
                    case "response.reasoning.delta":
                        var summaryDelta = (string)j["delta"];
                        if (!string.IsNullOrWhiteSpace(summaryDelta))
                        {
                            global::ObservationHub.Publish(global::ObservationEvent.Create(
                                global::ObservationEvent.EventKind.ReasoningSummary,
                                summaryDelta,
                                "responses.reasoning"));
                        }
                        break;

                    case "response.output_item.added":
                    case "response.output_item.done":
                        HandleOutputItem(j["item"] as JObject);
                        break;

                    case "response.web_search_call.searching":
                    case "response.web_search_call.in_progress":
                    case "response.web_search_call.completed":
                    case "response.web_search_call.call_in_progress":
                        HandleWebSearchLifecycleEvent(type, j);
                        break;

                    case "response.error":
                        SetErrorBody?.Invoke(dataText);
                        break;
                }
            }

            private void HandleOutputItem(JObject item)
            {
                if (item == null)
                {
                    return;
                }

                var itemType = (string)item["type"];
                switch (itemType)
                {
                    case "function_call":
                        currentFunctionCallId = (string)item["call_id"] ?? (string)item["id"];
                        currentFunctionName = (string)item["name"];
                        SetToolCallInfo?.Invoke(currentFunctionCallId, currentFunctionName, null);
                        break;

                    case "web_search_call":
                        var action = item["action"] as JObject;
                        if (action == null)
                        {
                            return;
                        }

                        var itemId = (string)item["id"] ?? (string)item["item_id"];
                        var actionType = (string)action["type"];
                        var queries = action["queries"]?.ToObject<List<string>>();
                        var query = (string)action["query"];
                        var url = (string)action["url"];

                        var info = new WebSearchActionInfo
                        {
                            ItemId = itemId,
                            ActionType = actionType,
                            Query = query,
                            Queries = queries,
                            Url = url,
                        };

                        if (!string.IsNullOrEmpty(itemId))
                        {
                            webSearchActions[itemId] = info;
                        }

                        EmitWebSearchActionInfo(info, emitLifecycleDetail: false);
                        break;

                    case "file_search_call":
                        HandleFileSearchItem(item);
                        break;

                    case "code_interpreter_call":
                        HandleCodeInterpreterItem(item);
                        break;
                }
            }

            private void HandleFileSearchItem(JObject item)
            {
                if (item == null)
                {
                    return;
                }

                var query = (string)item["query"];
                if (string.IsNullOrWhiteSpace(query) && item["queries"] is JArray queries && queries.Count > 0)
                {
                    query = (string)queries[0];
                }
                var status = (string)item["status"];
                var detail = !string.IsNullOrWhiteSpace(query)
                    ? query
                    : (!string.IsNullOrWhiteSpace(status) ? status : "file_search");

                global::ObservationHub.Publish(global::ObservationEvent.Create(
                        global::ObservationEvent.EventKind.FileReferenced,
                        detail,
                        "responses.file_search")
                    .WithQuery(detail)
                    .WithRaw("file_search_call", item.ToString(Formatting.None)));
            }

            private void HandleCodeInterpreterItem(JObject item)
            {
                if (item == null)
                {
                    return;
                }

                var status = (string)item["status"];
                var detail = !string.IsNullOrWhiteSpace(status) ? status : "code_interpreter";

                global::ObservationHub.Publish(global::ObservationEvent.Create(
                        global::ObservationEvent.EventKind.Coding,
                        detail,
                        "responses.code_interpreter")
                    .WithRaw("code_interpreter_call", item.ToString(Formatting.None)));
            }

            private void HandleWebSearchLifecycleEvent(string eventType, JObject payload)
            {
                var itemId = (string)payload["item_id"] ?? (string)payload["id"];
                if (string.IsNullOrEmpty(itemId) || !webSearchActions.TryGetValue(itemId, out var info))
                {
                    return;
                }

                EmitWebSearchActionInfo(info, emitLifecycleDetail: true);

                if (eventType.EndsWith("completed", StringComparison.OrdinalIgnoreCase))
                {
                    var label = !string.IsNullOrWhiteSpace(info.Url)
                        ? info.Url
                        : !string.IsNullOrWhiteSpace(info.Query)
                            ? info.Query
                            : (info.Queries != null && info.Queries.Count > 0 ? string.Join(" / ", info.Queries) : info.ActionType);
                    SetWebSearchInfo?.Invoke($"search_results:{label}");
                }
            }

            private void EmitWebSearchActionInfo(WebSearchActionInfo info, bool emitLifecycleDetail)
            {
                if (info == null)
                {
                    return;
                }

                if (!info.EmittedSearchStarted)
                {
                    if (!string.IsNullOrWhiteSpace(info.Query))
                    {
                        SetWebSearchInfo?.Invoke($"search_started:{info.Query}");
                        info.EmittedSearchStarted = true;
                    }
                    else if (info.Queries != null && info.Queries.Count > 0)
                    {
                        SetWebSearchInfo?.Invoke($"search_queries:{string.Join(" || ", info.Queries)}");
                        info.EmittedSearchStarted = true;
                    }
                }

                if (!string.IsNullOrWhiteSpace(info.ActionType))
                {
                    if (!info.EmittedSearchAction)
                    {
                        var detail = !string.IsNullOrWhiteSpace(info.Url)
                            ? info.Url
                            : !string.IsNullOrWhiteSpace(info.Query)
                                ? info.Query
                                : (info.Queries != null && info.Queries.Count > 0 ? string.Join(" / ", info.Queries) : "詳細なし");
                        SetWebSearchInfo?.Invoke($"search_action:{info.ActionType}|{detail}");
                        info.EmittedSearchAction = true;
                    }
                }

                if (!string.IsNullOrWhiteSpace(info.Url))
                {
                    if (!info.EmittedPageOpen)
                    {
                        SetWebSearchInfo?.Invoke($"page_open:{info.Url}");
                        info.EmittedPageOpen = true;
                    }

                    if (emitLifecycleDetail && !info.EmittedPageReading)
                    {
                        SetWebSearchInfo?.Invoke($"page_reading:{info.Url}");
                        info.EmittedPageReading = true;
                    }
                }
                else if (emitLifecycleDetail)
                {
                    var detail = !string.IsNullOrWhiteSpace(info.Query)
                        ? info.Query
                        : (info.Queries != null && info.Queries.Count > 0 ? string.Join(" / ", info.Queries) : info.ActionType);
                    SetWebSearchInfo?.Invoke($"summary: 検索処理中: {detail}");
                }
            }

            private sealed class WebSearchActionInfo
            {
                public string ItemId;
                public string ActionType;
                public string Query;
                public List<string> Queries;
                public string Url;
                public bool EmittedSearchStarted;
                public bool EmittedSearchAction;
                public bool EmittedPageOpen;
                public bool EmittedPageReading;
            }
        }
    }

    public class ChatGPTSession : LLMSession
    {
        public string ToolCallId { get; set; }
        public string ErrorBody { get; set; }
    }

    public class ChatGPTSystemMessage : ILLMMessage
    {
        public string role { get; } = "system";
        public string content { get; set; }

        public ChatGPTSystemMessage(string content = null)
        {
            this.content = content;
        }
    }

    public class ChatGPTUserMessage : ILLMMessage
    {
        public string role { get; } = "user";
        public List<IContentPart> content { get; set; }

        [JsonConstructor]
        public ChatGPTUserMessage(string role, List<IContentPart> content)
        {
            this.role = role;
            this.content = content;
        }

        public ChatGPTUserMessage(List<IContentPart> content = null)
        {
            this.content = content;
        }

        public ChatGPTUserMessage(string text)
        {
            content = new List<IContentPart>();
            content.Add(new TextContentPart(text));
        }

        public ChatGPTUserMessage(string text, string imageUrl)
        {
            content = new List<IContentPart>();
            if (!string.IsNullOrEmpty(text))
            {
                content.Add(new TextContentPart(text));
            }
            if (!string.IsNullOrEmpty(imageUrl))
            {
                content.Add(new ImageUrlContentPart(imageUrl));
            }
        }
    }

    public class ChatGPTAssistantMessage : ILLMMessage
    {
        public string role { get; } = "assistant";
        public string content { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<Dictionary<string, object>> tool_calls { get; set; }

        [JsonConstructor]
        public ChatGPTAssistantMessage(string role, string content)
        {
            this.role = role;
            this.content = content;
        }

        public ChatGPTAssistantMessage(
            string content = null,
            List<Dictionary<string, object>> tool_calls = null)
        {
            this.content = content;
            this.tool_calls = tool_calls;
        }
    }

    public class ChatGPTFunctionMessage : ILLMMessage
    {
        public string role { get; } = "tool";
        public string content { get; set; }
        public string tool_call_id { get; set; }

        [JsonConstructor]
        public ChatGPTFunctionMessage(string role, string content, string tool_call_id = null)
        {
            this.role = role;
            this.content = content;
            this.tool_call_id = tool_call_id;
        }

        public ChatGPTFunctionMessage(string content = null, string tool_call_id = null)
        {
            this.content = content;
            this.tool_call_id = tool_call_id;
        }
    }

    public interface IContentPart
    {
        string type { get; }
    }

    public class TextContentPart : IContentPart
    {
        public string type { get; } = "text";
        public string text { get; set; }

        public TextContentPart(string text)
        {
            this.text = text;
        }
    }

    public class ImageUrlContentPart : IContentPart
    {
        public string type { get; } = "image_url";
        public Dictionary<string, string> image_url { get; set; }

        public ImageUrlContentPart(string image_url)
        {
            this.image_url = new Dictionary<string, string>() { { "url", image_url } };
        }
    }

    public class ChatGPTFunction : LLMTool
    {
        public ChatGPTFunction(string name, string description) : base(name, description)
        {
            this.name = name;
            this.description = description;
            parameters = new ChatGPTFunctionParameters();
        }
    }

    public class ChatGPTFunctionParameters : LLMToolParameters
    {
    }
}
