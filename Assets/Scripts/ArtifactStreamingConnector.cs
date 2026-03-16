using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using ChatdollKit.Dialog;
using ChatdollKit.LLM;

public class ArtifactStreamingConnector : MonoBehaviour
{
    [Header("References")]
    [SerializeField]
    private DialogProcessor dialogProcessor;

    [SerializeField]
    private ArtifactManager artifactManager;

    [Header("Behavior")]
    [SerializeField]
    private bool useCurrentStreamBufferFirst = true;

    [SerializeField]
    private bool debugLog = true;

    private void Awake()
    {
        if (dialogProcessor == null)
        {
            dialogProcessor = GetComponent<DialogProcessor>();
        }

        if (artifactManager == null)
        {
            artifactManager = FindFirstObjectByType<ArtifactManager>();
        }

        if (dialogProcessor == null)
        {
            Debug.LogError("ArtifactStreamingConnector: DialogProcessor が見つかりません。");
            return;
        }

        if (artifactManager == null)
        {
            Debug.LogError("ArtifactStreamingConnector: ArtifactManager が見つかりません。");
            return;
        }

        dialogProcessor.LLMServiceExtensions.OnStreamingEnd += HandleStreamingEndAsync;

        if (debugLog)
        {
            Debug.Log("ArtifactStreamingConnector: OnStreamingEnd を購読しました。");
            Debug.Log($"ArtifactStreamingConnector: dialogProcessor={dialogProcessor.name}, artifactManager={artifactManager.name}");
        }
    }

    private void OnDestroy()
    {
        if (dialogProcessor != null)
        {
            dialogProcessor.LLMServiceExtensions.OnStreamingEnd -= HandleStreamingEndAsync;

            if (debugLog)
            {
                Debug.Log("ArtifactStreamingConnector: OnStreamingEnd の購読を解除しました。");
            }
        }
    }

    private async UniTask HandleStreamingEndAsync(
        string text,
        Dictionary<string, object> payloads,
        ILLMSession llmSession,
        CancellationToken token)
    {
        if (debugLog)
        {
            Debug.Log("ArtifactStreamingConnector: HandleStreamingEndAsync が呼ばれました。");
        }

        if (artifactManager == null)
        {
            Debug.LogError("ArtifactStreamingConnector: artifactManager が null です。");
            return;
        }

        if (llmSession == null)
        {
            Debug.LogError("ArtifactStreamingConnector: llmSession が null です。");
            return;
        }

        string responseText = string.Empty;

        if (useCurrentStreamBufferFirst && !string.IsNullOrWhiteSpace(llmSession.CurrentStreamBuffer))
        {
            responseText = llmSession.CurrentStreamBuffer;

            if (debugLog)
            {
                Debug.Log("ArtifactStreamingConnector: CurrentStreamBuffer を使用します。");
            }
        }
        else
        {
            responseText = llmSession.StreamBuffer;

            if (debugLog)
            {
                Debug.Log("ArtifactStreamingConnector: StreamBuffer を使用します。");
            }
        }

        if (debugLog)
        {
            Debug.Log($"ArtifactStreamingConnector: responseText=\n{responseText}");
        }

        artifactManager.CreateArtifactsFromResponse(responseText);

        await UniTask.CompletedTask;
    }
}