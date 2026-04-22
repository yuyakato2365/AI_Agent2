using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using ChatdollKit.Dialog;
using ChatdollKit.LLM;

public class ArtifactObservationConnector : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private DialogProcessor dialogProcessor;

    [Header("Behavior")]
    [SerializeField] private bool useCurrentStreamBufferFirst = true;

    private void Awake()
    {
        if (dialogProcessor == null)
        {
            dialogProcessor = GetComponent<DialogProcessor>();
        }

        if (dialogProcessor == null)
        {
            Debug.LogError("ArtifactObservationConnector: DialogProcessor is not found.");
            enabled = false;
            return;
        }

        dialogProcessor.LLMServiceExtensions.OnStreamingEnd += HandleStreamingEndAsync;
    }

    private void OnDestroy()
    {
        if (dialogProcessor != null)
        {
            dialogProcessor.LLMServiceExtensions.OnStreamingEnd -= HandleStreamingEndAsync;
        }
    }

    private async UniTask HandleStreamingEndAsync(
        string text,
        Dictionary<string, object> payloads,
        ILLMSession llmSession,
        CancellationToken token)
    {
        if (llmSession == null)
        {
            return;
        }

        var responseText = GetResponseText(llmSession);
        if (string.IsNullOrWhiteSpace(responseText))
        {
            await UniTask.CompletedTask;
            return;
        }

        var artifacts = ArtifactParser.ParseArtifacts(responseText);
        foreach (var artifact in artifacts)
        {
            var kind = ResolveKind(artifact);
            ObservationHub.Publish(ObservationEvent.Create(
                    kind,
                    artifact.Title,
                    "artifact")
                .WithArtifact(artifact.Id, artifact.Type.ToString(), artifact.Title));

            ObservationHub.Publish(ObservationEvent.Create(
                    ObservationEvent.EventKind.ArtifactCompleted,
                    artifact.Title,
                    "artifact")
                .WithArtifact(artifact.Id, artifact.Type.ToString(), artifact.Title));
        }

        await UniTask.CompletedTask;
    }

    private string GetResponseText(ILLMSession llmSession)
    {
        if (useCurrentStreamBufferFirst && !string.IsNullOrWhiteSpace(llmSession.CurrentStreamBuffer))
        {
            return llmSession.CurrentStreamBuffer;
        }

        return llmSession.StreamBuffer ?? string.Empty;
    }

    private static ObservationEvent.EventKind ResolveKind(ArtifactData artifact)
    {
        if (artifact == null)
        {
            return ObservationEvent.EventKind.ArtifactCompleted;
        }

        switch (artifact.Type)
        {
            case ArtifactData.ArtifactType.Document:
                return ObservationEvent.EventKind.Writing;
            case ArtifactData.ArtifactType.Code:
                return ObservationEvent.EventKind.Coding;
            case ArtifactData.ArtifactType.App:
                return ObservationEvent.EventKind.AppBuilding;
            default:
                return ObservationEvent.EventKind.ArtifactCompleted;
        }
    }
}
