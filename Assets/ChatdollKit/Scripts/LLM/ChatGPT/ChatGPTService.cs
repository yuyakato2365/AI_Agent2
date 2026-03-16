/*
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json;

namespace ChatdollKit.LLM.ChatGPT
{
    public class ChatGPTService : LLMServiceBase
    {
        [Header("API configuration")]
        public string ApiKey;
        public string Model = "gpt-4o-mini";
        public string ChatCompletionUrl;
        public bool IsAzure;
        public bool IsOpenAICompatibleAPI;
        public int MaxTokens = 0;
        public float Temperature = 0.5f;
        public string ReasoningEffort;
        public float FrequencyPenalty = 0.0f;
        public bool Logprobs = false;  // Not available on gpt-4v
        public int TopLogprobs = 0;    // Set true to Logprobs to use TopLogprobs
        public float PresencePenalty = 0.0f;
        public List<string> Stop;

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
            // User message
            var lastUserMessage = llmSession.Contexts.Last();
            if (lastUserMessage is ChatGPTUserMessage chatGPTUserMessage)
            {
                // Remove non-text content to keep context light
                chatGPTUserMessage.content.RemoveAll(part => !(part is TextContentPart));
            }
            context.Add(lastUserMessage);

            // Assistant message
            var assistantMessage = new ChatGPTAssistantMessage();
            if (!string.IsNullOrEmpty(llmSession.StreamBuffer))
            {
                assistantMessage.content = llmSession.StreamBuffer;
            }
            if (!string.IsNullOrEmpty(((ChatGPTSession)llmSession).ToolCallId))
            {
                assistantMessage.tool_calls = new List<Dictionary<string, object>>()
                {
                    new Dictionary<string, object>()
                    {
                        { "id", ((ChatGPTSession)llmSession).ToolCallId },
                        { "type", "function" },
                        { "function", new Dictionary<string, string>() {
                            { "name", llmSession.FunctionName },
                            { "arguments", llmSession.StreamBuffer }
                        }},
                    }
                };
                // Add also to llmSession.Contexts to create tool_call execution response
                llmSession.Contexts.Add(assistantMessage);
            }
            context.Add(assistantMessage);

            contextUpdatedAt = Time.time;
        }

#pragma warning disable CS1998
        public override async UniTask<List<ILLMMessage>> MakePromptAsync(string userId, string inputText, Dictionary<string, object> payloads, CancellationToken token = default)
        {
            var messages = new List<ILLMMessage>();

            // System
            if (!string.IsNullOrEmpty(SystemMessageContent))
            {
                messages.Add(new ChatGPTSystemMessage(SystemMessageContent));
            }

            // Histories
            messages.AddRange(GetContext(historyTurns * 2));
            for (var i = messages.Count - 1; i >= 0; i--)
            {
                var message = messages[i] as ChatGPTAssistantMessage;
                if (message != null && message.tool_calls != null)
                {
                    // Valid sequence: tool_calls -> tool_result
                    if (i + 1 < messages.Count)
                    {
                        var nextMessage = messages[i + 1] as ChatGPTFunctionMessage;
                        if (nextMessage == null)
                        {
                            messages.RemoveAt(i);
                            continue;
                        }
                    }
                    else
                    {
                        messages.RemoveAt(i);
                        continue;
                    }
                }
            }

            // User (current input)
            if (((Dictionary<string, object>)payloads["RequestPayloads"]).ContainsKey("imageBytes"))
            {
                // Message with image as binary
                var imageBytes = (byte[])((Dictionary<string, object>)payloads["RequestPayloads"])["imageBytes"];
                messages.Add(new ChatGPTUserMessage(inputText, "data:image/jpeg;base64," + Convert.ToBase64String(imageBytes)));
            }
            else if (((Dictionary<string, object>)payloads["RequestPayloads"]).ContainsKey("imageUrl"))
            {
                // Message with image as url
                var imageUrl = (string)((Dictionary<string, object>)payloads["RequestPayloads"])["imageUrl"];
                messages.Add(new ChatGPTUserMessage(inputText, imageUrl));
            }
            else
            {
                // Text message
                messages.Add(new ChatGPTUserMessage(inputText));
            }

            return messages;
        }
#pragma warning restore CS1998

        public override async UniTask<ILLMSession> GenerateContentAsync(List<ILLMMessage> messages, Dictionary<string, object> payloads, bool useFunctions = true, int retryCounter = 1, CancellationToken token = default)
        {
            // Custom parameters and headers
            var requestPayloads = (Dictionary<string, object>)payloads["RequestPayloads"];
            var customParameters = requestPayloads.ContainsKey(CustomParameterKey) ? (Dictionary<string, string>)requestPayloads[CustomParameterKey] : new Dictionary<string, string>();
            var customHeaders = requestPayloads.ContainsKey(CustomHeaderKey) ? (Dictionary<string, string>)requestPayloads[CustomHeaderKey] : new Dictionary<string, string>();

            // Start streaming session
            var chatGPTSession = new ChatGPTSession();
            chatGPTSession.Contexts = messages;
            chatGPTSession.ContextId = contextId;
            chatGPTSession.StreamingTask = StartStreamingAsync(chatGPTSession, customParameters, customHeaders, useFunctions, token);
            await WaitForResponseType(chatGPTSession, token);

            // Retry
            if (chatGPTSession.ResponseType == ResponseType.Timeout)
            {
                if (retryCounter > 0)
                {
                    Debug.LogWarning($"ChatGPT timeouts with no response data. Retrying ...");
                    chatGPTSession = (ChatGPTSession)await GenerateContentAsync(messages, payloads, useFunctions, retryCounter - 1, token);
                }
                else
                {
                    Debug.LogError($"ChatGPT timeouts with no response data.");
                    chatGPTSession.ResponseType = ResponseType.Error;
                    chatGPTSession.StreamBuffer = ErrorMessageContent;
                }
            }

            return chatGPTSession;
        }

        public virtual async UniTask StartStreamingAsync(ChatGPTSession chatGPTSession, Dictionary<string, string> customParameters, Dictionary<string, string> customHeaders, bool useFunctions = true, CancellationToken token = default)
        {
            chatGPTSession.CurrentStreamBuffer = string.Empty;

            // Make request data
            var data = new Dictionary<string, object>()
            {
                { "model", Model },
                { "temperature", Temperature },
                { "messages", chatGPTSession.Contexts },
                { "stream", true },
            };
            if (!string.IsNullOrEmpty(ReasoningEffort))
            {
                data["reasoning_effort"] = ReasoningEffort;
                
            }
            if (!IsOpenAICompatibleAPI)
            {
                data["frequency_penalty"] = FrequencyPenalty;
                data["presence_penalty"] = PresencePenalty;
            }
            if (MaxTokens > 0)
            {
                data.Add("max_tokens", MaxTokens);
            }
            if (Tools.Count > 0)
            {
                var tools = new List<Dictionary<string, object>>();
                foreach (var tool in Tools)
                {
                    tools.Add(new Dictionary<string, object>()
                    {
                        { "type", "function" },
                        { "function", tool }
                    });
                }
                data.Add("tools", tools);
                // Mask tools if useFunctions = false. Don't remove tools to keep cache hit and to prevent hallucination
                if (!useFunctions)
                {
                    data.Add("tool_choice", "none");
                }
            }
            if (Logprobs == true)
            {
                data.Add("logprobs", true);
                data.Add("top_logprobs", TopLogprobs);
            }
            if (Stop != null && Stop.Count > 0)
            {
                data.Add("stop", Stop);
            }
            foreach (var p in customParameters)
            {
                data[p.Key] = p.Value;
            }

            // Prepare API request
            using var streamRequest = new UnityWebRequest(
                string.IsNullOrEmpty(ChatCompletionUrl) ? "https://api.openai.com/v1/chat/completions" : ChatCompletionUrl,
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
            foreach (var h in customHeaders)
            {
                streamRequest.SetRequestHeader(h.Key, h.Value);
            }

            if (DebugMode)
            {
                Debug.Log($"Request to ChatGPT: {JsonConvert.SerializeObject(data)}");
            }
            var bodyRaw = System.Text.Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(data));

            // Request and response handlers
            streamRequest.uploadHandler = new UploadHandlerRaw(bodyRaw);

            var downloadHandler = new ChatGPTStreamDownloadHandler();
            downloadHandler.DebugMode = DebugMode;
            downloadHandler.SetReceivedChunk = (chunk) =>
            {
                chatGPTSession.ResponseType = ResponseType.Content;
                // Add received data to stream buffer
                chatGPTSession.CurrentStreamBuffer += chunk;
                chatGPTSession.StreamBuffer += chunk;
            };
            downloadHandler.SetToolCallInfo = (id, name, arguments) =>
            {
                chatGPTSession.ResponseType = ResponseType.Content; // Set to exit WaitForResponseType
                if (!string.IsNullOrEmpty(id))
                {
                    chatGPTSession.ToolCallId = id;
                    chatGPTSession.FunctionName = name;
                    chatGPTSession.FunctionArguments = string.Empty;
                }
                if (!string.IsNullOrEmpty(arguments))
                {
                    chatGPTSession.FunctionArguments += arguments;
                }
            };
            streamRequest.downloadHandler = downloadHandler;

            // Start API stream
            _ = streamRequest.SendWebRequest();

            // Preprocessing response
            var noDataResponseTimeoutsAt = DateTime.Now.AddMilliseconds(noDataResponseTimeoutSec * 1000);
            while (true)
            {
                // Success
                if (streamRequest.result == UnityWebRequest.Result.Success)
                {
                    break;
                }

                // Timeout with no response data
                else if (streamRequest.downloadedBytes == 0 && DateTime.Now > noDataResponseTimeoutsAt)
                {
                    streamRequest.Abort();
                    chatGPTSession.ResponseType = ResponseType.Timeout;
                    break;
                }

                // Other errors
                else if (streamRequest.isDone)
                {
                    Debug.LogError($"ChatGPT ends with error ({streamRequest.result}): {streamRequest.error}");
                    chatGPTSession.ResponseType = ResponseType.Error;
                    break;
                }

                // Cancel
                else if (token.IsCancellationRequested)
                {
                    Debug.Log("Preprocessing response from ChatGPT canceled.");
                    chatGPTSession.ResponseType = ResponseType.Error;
                    streamRequest.Abort();
                    break;
                }

                await UniTask.Delay(10);
            }

            // Update context
            if (chatGPTSession.ResponseType != ResponseType.Error && chatGPTSession.ResponseType != ResponseType.Timeout)
            {
                UpdateContext(chatGPTSession);
            }
            else
            {
                Debug.LogWarning($"Messages are not added to context for response type is not success: {chatGPTSession.ResponseType}");
            }

            // Ends with error
            if (chatGPTSession.ResponseType == ResponseType.Error)
            {
                throw new Exception($"ChatGPT ends with error ({streamRequest.result}): {streamRequest.error}");
            }

            // Process tags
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
                        // Execute tool
                        var toolResponse = await tool.ExecuteAsync(chatGPTSession.FunctionArguments, token);
                        chatGPTSession.Contexts.Add(new ChatGPTFunctionMessage(toolResponse.Body, chatGPTSession.ToolCallId));
                        // Reset tool call info to prevent infinite loop
                        chatGPTSession.ToolCallId = null;
                        chatGPTSession.FunctionName = null;
                        chatGPTSession.FunctionArguments = null;
                        // Call recursively with tool response
                        await StartStreamingAsync(chatGPTSession, customParameters, customHeaders, false, token);
                    }
                }
            }
            else if (CaptureImage != null && extractedTags.ContainsKey("vision") && chatGPTSession.IsVisionAvailable)
            {
                // Prevent infinit loop
                chatGPTSession.IsVisionAvailable = false;

                // Get image
                var imageSource = extractedTags["vision"];
                var imageBytes = await CaptureImage(imageSource);

                // Make contexts
                if (imageBytes != null)
                {
                    chatGPTSession.Contexts.Add(new ChatGPTAssistantMessage(chatGPTSession.StreamBuffer));
                    // Image -> Text to get the better accuracy
                    chatGPTSession.Contexts.Add(new ChatGPTUserMessage(new List<IContentPart>() {
                        new ImageUrlContentPart("data:image/jpeg;base64," + Convert.ToBase64String(imageBytes)),
                        new TextContentPart($"This is the image you captured. (source: {imageSource})")
                    }));
                }
                else
                {
                    chatGPTSession.Contexts.Add(new ChatGPTUserMessage("Please inform the user that an error occurred while capturing the image."));
                }

                // Call recursively with image
                await StartStreamingAsync(chatGPTSession, customParameters, customHeaders, useFunctions, token);
            }
            else
            {
                chatGPTSession.IsResponseDone = true;

                if (DebugMode)
                {
                    Debug.Log($"Response from ChatGPT: {JsonConvert.SerializeObject(chatGPTSession.StreamBuffer)}");
                }
            }
        }

        private async UniTask WaitForResponseType(ChatGPTSession chatGPTSession, CancellationToken token)
        {
            // Wait for response type is set
            while (chatGPTSession.ResponseType == ResponseType.None && !token.IsCancellationRequested)
            {
                await UniTask.Delay(10, cancellationToken: token);
            }

            if (chatGPTSession.ResponseType == ResponseType.Error)
            {
                if (DebugMode)
                {
                    Debug.Log($"Error response");
                }
            }
        }

        // Internal classes
        protected class ChatGPTStreamDownloadHandler : DownloadHandlerScript
        {
            public Action<string> SetReceivedChunk;
            public Action<string, string, string> SetToolCallInfo;
            public bool DebugMode = false;

            protected override bool ReceiveData(byte[] data, int dataLength)
            {
                if (data == null || data.Length < 1) return false;

                var receivedData = System.Text.Encoding.UTF8.GetString(data, 0, dataLength);
                if (DebugMode)
                {
                    Debug.Log($"Chunk from ChatGPT: {receivedData}");
                }

                foreach (var d in receivedData.Split("data:"))
                {
                    if (!string.IsNullOrEmpty(d) && d.Trim() != "[DONE]")
                    {
                        // Parse JSON and add content data to resp
                        ChatGPTStreamResponse j = null;
                        try
                        {
                            j = JsonConvert.DeserializeObject<ChatGPTStreamResponse>(d);
                        }
                        catch (Exception)
                        {
                            Debug.LogError($"Deserialize error: {d}");
                            continue;
                        }

                        // Azure OpenAI returns empty choices first response. (returns prompt_filter_results)
                        try
                        {
                            if (j == null) continue;
                            if (j.choices.Count == 0) continue;
                        }
                        catch (Exception)
                        {
                            Debug.LogError($"Empty choices error: {JsonConvert.SerializeObject(j)}");
                            continue;
                        }

                        var delta = j.choices[0].delta;
                        if (delta == null) continue;

                        if (delta.tool_calls == null)
                        {
                            SetReceivedChunk(delta.content);
                        }
                        else if (delta.tool_calls.Count > 0)
                        {
                            SetToolCallInfo(
                                delta.tool_calls[0].id,
                                delta.tool_calls[0].function.name,
                                delta.tool_calls[0].function.arguments
                            );
                        }
                    }
                }

                return true;
            }
        }
    }

    public class ChatGPTStreamResponse
    {
        public string id { get; set; }
        public List<StreamChoice> choices { get; set; }
    }

    public class StreamChoice
    {
        public Delta delta { get; set; }
    }

    public class Delta
    {
        public string content { get; set; }
        public List<ToolCall> tool_calls { get; set; }
    }

    public class ToolCall
    {
        public string id { get; set; }
        public FunctionCall function { get; set; }
    }

    public class FunctionCall
    {
        public string name { get; set; }
        public string arguments { get; set; }
    }

    public class ChatGPTSession : LLMSession
    {
        public string ToolCallId { get; set; }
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

        public ChatGPTAssistantMessage(string content = null, List<Dictionary<string, object>> tool_calls = null)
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

            if (Temperature > 0.0f)
            {
                data["temperature"] = Temperature;
            }

            if (MaxTokens > 0)
            {
                data["max_output_tokens"] = MaxTokens;
            }

            if (!string.IsNullOrEmpty(ReasoningEffort))
            {
                data["reasoning"] = new Dictionary<string, object>
                {
                    { "effort", ReasoningEffort }
                };
            }

            // Responses API では stop はいったん送らない
            // if (Stop != null && Stop.Count > 0)
            // {
            //     data["stop"] = Stop;
            // }

            var tools = new List<Dictionary<string, object>>();

            if (EnableWebSearch)
            {
                tools.Add(new Dictionary<string, object>
                {
                    { "type", "web_search" }
                });
            }

            // まずは web_search 単体で通ることを優先する。
            // custom function tools は後で戻す。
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
                if (DebugMode)
                {
                    Debug.Log($"Web search: {message}");
                }

                if (message.StartsWith("search: "))
                {
                    ChatdollKit.Dialog.AgentActivityLogPresenter.Instance?.AppendSearchLog(
                        message.Substring("search: ".Length));
                }
                else if (message.Contains("http://") || message.Contains("https://"))
                {
                    var index = message.IndexOf("http", StringComparison.OrdinalIgnoreCase);
                    if (index >= 0)
                    {
                        var url = message.Substring(index).Trim();
                        ChatdollKit.Dialog.AgentActivityLogPresenter.Instance?.AppendUrlLog(url);
                    }
                    else
                    {
                        ChatdollKit.Dialog.AgentActivityLogPresenter.Instance?.AppendLog(message);
                    }
                }
                else
                {
                    ChatdollKit.Dialog.AgentActivityLogPresenter.Instance?.AppendLog(message);
                }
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

                        if (!string.IsNullOrEmpty(query))
                        {
                            SetWebSearchInfo?.Invoke($"search: {query}");
                        }
                        else if (queries != null && queries.Count > 0)
                        {
                            SetWebSearchInfo?.Invoke($"search: {string.Join(", ", queries)}");
                        }
                        else if (!string.IsNullOrEmpty(url))
                        {
                            SetWebSearchInfo?.Invoke($"{actionType}: {url}");
                        }
                        else
                        {
                            SetWebSearchInfo?.Invoke($"web_search_call: {actionType}");
                        }
                        break;
                }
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
                if (DebugMode)
                {
                    Debug.Log($"Web search: {message}");
                }

                if (message.StartsWith("search: "))
                {
                    ChatdollKit.Dialog.AgentActivityLogPresenter.Instance?.AppendSearchLog(
                        message.Substring("search: ".Length));
                }
                else if (message.Contains("http://") || message.Contains("https://"))
                {
                    var index = message.IndexOf("http", StringComparison.OrdinalIgnoreCase);
                    if (index >= 0)
                    {
                        var url = message.Substring(index).Trim();
                        ChatdollKit.Dialog.AgentActivityLogPresenter.Instance?.AppendUrlLog(url);
                    }
                    else
                    {
                        ChatdollKit.Dialog.AgentActivityLogPresenter.Instance?.AppendLog(message);
                    }
                }
                else
                {
                    ChatdollKit.Dialog.AgentActivityLogPresenter.Instance?.AppendLog(message);
                }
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

                        if (!string.IsNullOrEmpty(query))
                        {
                            SetWebSearchInfo?.Invoke($"search: {query}");
                        }
                        else if (queries != null && queries.Count > 0)
                        {
                            SetWebSearchInfo?.Invoke($"search: {string.Join(", ", queries)}");
                        }
                        else if (!string.IsNullOrEmpty(url))
                        {
                            SetWebSearchInfo?.Invoke($"{actionType}: {url}");
                        }
                        else
                        {
                            SetWebSearchInfo?.Invoke($"web_search_call: {actionType}");
                        }
                        break;
                }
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