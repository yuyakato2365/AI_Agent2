using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Networking;
using ChatdollKit.LLM.ChatGPT;

public class ArtifactIntentAgent : MonoBehaviour
{
    [Header("References")]
    [SerializeField]
    private ChatGPTService sourceService;

    [Header("Intent model settings")]
    [SerializeField]
    private bool useSourceServiceModel = true;

    [SerializeField]
    private string intentModel = "";

    [SerializeField]
    private bool sendMaxOutputTokens = false;

    [SerializeField]
    private int maxOutputTokens = 180;

    [SerializeField]
    private bool useSameEndpointAsSourceService = true;

    [SerializeField]
    private string customIntentEndpoint = "";

    [Header("Timeout")]
    [SerializeField]
    private int responseTimeoutSec = 20;

    [Header("Behavior")]
    [SerializeField]
    private bool disableWebSearchForIntent = true;

    [SerializeField]
    private bool debugLog = true;

    public async UniTask<ArtifactIntentDecision> ResolveIntentAsync(string userText, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(userText))
        {
            return ArtifactIntentDecision.None("Input was empty.");
        }

        sourceService = sourceService ?? GetComponent<ChatGPTService>();
        if (sourceService == null)
        {
            Debug.LogError("ArtifactIntentAgent: ChatGPTService が見つかりません。");
            return ArtifactIntentDecision.None("Source service not found.");
        }

        var endpoint = ResolveEndpoint();
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            Debug.LogError("ArtifactIntentAgent: endpoint を解決できませんでした。");
            return ArtifactIntentDecision.None("Endpoint not found.");
        }

        var modelName = ResolveModelName();
        var instructions = BuildIntentClassifierInstructions();

        var data = new Dictionary<string, object>
        {
            { "model", modelName },
            { "input", userText },
            { "instructions", instructions },
            { "stream", false },
            { "store", false }
        };

        if (sendMaxOutputTokens && maxOutputTokens > 0)
        {
            data["max_output_tokens"] = maxOutputTokens;
        }

        if (!disableWebSearchForIntent && sourceService.EnableWebSearch)
        {
            data["tools"] = new List<Dictionary<string, object>>
            {
                new Dictionary<string, object> { { "type", "web_search" } }
            };
            data["tool_choice"] = "auto";
        }

        using var request = new UnityWebRequest(endpoint, "POST");
        request.timeout = responseTimeoutSec;

        if (sourceService.IsAzure)
        {
            request.SetRequestHeader("api-key", sourceService.ApiKey);
        }
        else
        {
            request.SetRequestHeader("Authorization", "Bearer " + sourceService.ApiKey);
        }

        request.SetRequestHeader("Content-Type", "application/json");
        request.SetRequestHeader("Accept", "application/json");

        var bodyJson = JsonConvert.SerializeObject(data);
        var bodyRaw = Encoding.UTF8.GetBytes(bodyJson);
        request.uploadHandler = new UploadHandlerRaw(bodyRaw);
        request.downloadHandler = new DownloadHandlerBuffer();

        if (debugLog)
        {
            Debug.Log($"ArtifactIntentAgent: endpoint = {endpoint}");
            Debug.Log($"ArtifactIntentAgent: model = {modelName}");
            Debug.Log($"ArtifactIntentAgent: request body = {bodyJson}");
        }

        var op = request.SendWebRequest();

        while (!op.isDone)
        {
            if (token.IsCancellationRequested)
            {
                request.Abort();
                return ArtifactIntentDecision.None("Intent request canceled.");
            }

            await UniTask.Delay(10, cancellationToken: token);
        }

        var responseText = request.downloadHandler?.text ?? string.Empty;

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError(
                $"ArtifactIntentAgent: request error ({request.result}) {request.error}\n" +
                $"endpoint={endpoint}\n" +
                $"model={modelName}\n" +
                $"responseBody=\n{responseText}"
            );

            return ArtifactIntentDecision.None("Intent request error.");
        }

        if (debugLog)
        {
            Debug.Log($"ArtifactIntentAgent: raw response =\n{responseText}");
        }

        var outputText = ExtractOutputText(responseText);

        if (debugLog)
        {
            Debug.Log($"ArtifactIntentAgent: extracted output_text =\n{outputText}");
        }

        var decision = ParseDecision(outputText);
        decision.Normalize();

        if (debugLog)
        {
            Debug.Log(
                $"ArtifactIntentAgent: decision => shouldCreate={decision.ShouldCreateArtifact}, type={decision.ArtifactType}, title={decision.Title}, reason={decision.Reason}");
        }

        return decision;
    }

    private string ResolveEndpoint()
    {
        if (!useSameEndpointAsSourceService && !string.IsNullOrWhiteSpace(customIntentEndpoint))
        {
            return customIntentEndpoint;
        }

        if (!string.IsNullOrWhiteSpace(sourceService.ChatCompletionUrl))
        {
            return sourceService.ChatCompletionUrl;
        }

        return "https://api.openai.com/v1/responses";
    }

    private string ResolveModelName()
    {
        if (useSourceServiceModel || string.IsNullOrWhiteSpace(intentModel))
        {
            return sourceService.Model;
        }

        return intentModel.Trim();
    }

    private string BuildIntentClassifierInstructions()
    {
        return
@"あなたはユーザー要求が、通常会話で返すべきか、成果物として返すべきかを判定する分類器です。

必ず JSON のみを返してください。
説明文、前置き、コードブロックは禁止です。

判定対象:
- none
- document
- code
- app

判断基準:
- 整理された文章、まとめ、レポート、メモ、資料化、提出用文書が主目的なら document
- 実行可能なコード、スクリプト、関数、クラス、プログラム本体が主目的なら code
- HTML/CSS/JS、UI、Webページ、小さなアプリの成果物が主目的なら app
- 単純な質問応答、説明、雑談、短い助言なら none

重要:
- ユーザーが明示的に『文書』『コード』『アプリ』と言わなくても、意味的に成果物が必要なら shouldCreateArtifact を true にしてください。
- 長く整理された結果を後で見返す価値が高い場合は document を優先してください。
- 単なる説明で十分なら none にしてください。
- title は短く自然な日本語または適切なファイル名にしてください。

出力形式:
{
  ""shouldCreateArtifact"": true,
  ""artifactType"": ""document"",
  ""title"": ""調査まとめ"",
  ""reason"": ""依頼の主目的が整理された成果物の作成だから""
}";
    }

    private string ExtractOutputText(string rawResponse)
    {
        if (string.IsNullOrWhiteSpace(rawResponse))
        {
            return string.Empty;
        }

        try
        {
            var root = Newtonsoft.Json.Linq.JObject.Parse(rawResponse);

            var output = root["output"];
            if (output != null)
            {
                var sb = new StringBuilder();

                foreach (var item in output)
                {
                    var content = item["content"];
                    if (content == null)
                    {
                        continue;
                    }

                    foreach (var part in content)
                    {
                        var type = (string)part["type"];
                        if (type == "output_text")
                        {
                            var text = (string)part["text"];
                            if (!string.IsNullOrEmpty(text))
                            {
                                sb.Append(text);
                            }
                        }
                    }
                }

                if (sb.Length > 0)
                {
                    return sb.ToString();
                }
            }

            return rawResponse;
        }
        catch
        {
            return rawResponse;
        }
    }

    private ArtifactIntentDecision ParseDecision(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return ArtifactIntentDecision.None("Intent response was empty.");
        }

        var json = ExtractFirstJsonObject(raw);
        if (string.IsNullOrWhiteSpace(json))
        {
            return ArtifactIntentDecision.None("JSON object not found in intent response.");
        }

        try
        {
            var decision = JsonConvert.DeserializeObject<ArtifactIntentDecision>(json);
            if (decision == null)
            {
                return ArtifactIntentDecision.None("Deserialized decision was null.");
            }

            return decision;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"ArtifactIntentAgent: JSON parse failed.\n{ex.Message}\njson={json}");
            return ArtifactIntentDecision.None("Intent JSON parse failed.");
        }
    }

    private string ExtractFirstJsonObject(string raw)
    {
        int start = -1;
        int depth = 0;
        bool inString = false;
        bool escaped = false;

        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];

            if (start == -1)
            {
                if (c == '{')
                {
                    start = i;
                    depth = 1;
                    inString = false;
                    escaped = false;
                }
                continue;
            }

            if (escaped)
            {
                escaped = false;
                continue;
            }

            if (c == '\\')
            {
                if (inString)
                {
                    escaped = true;
                }
                continue;
            }

            if (c == '"')
            {
                inString = !inString;
                continue;
            }

            if (inString)
            {
                continue;
            }

            if (c == '{')
            {
                depth++;
            }
            else if (c == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return raw.Substring(start, i - start + 1);
                }
            }
        }

        return string.Empty;
    }
}