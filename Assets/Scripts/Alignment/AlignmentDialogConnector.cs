using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using ChatdollKit.Dialog;

public class AlignmentDialogConnector : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private DialogProcessor dialogProcessor;
    [SerializeField] private AlignmentHub alignmentHub;

    [Header("Behavior")]
    [SerializeField] private bool enablePreflightAlignment = true;
    [SerializeField] private bool requireApprovalForArtifactRequests = false;
    [SerializeField] private bool requireApprovalForAllRequests = false;
    [SerializeField] private int approvalTimeoutMs = 0;

    private void Awake()
    {
        if (dialogProcessor == null)
        {
            dialogProcessor = GetComponent<DialogProcessor>();
        }

        if (alignmentHub == null)
        {
            alignmentHub = FindFirstObjectByType<AlignmentHub>();
        }

        if (dialogProcessor == null)
        {
            Debug.LogError("AlignmentDialogConnector: DialogProcessor is not found.");
            enabled = false;
            return;
        }

        dialogProcessor.OnBeforeLLMAsync += HandleBeforeLLMAsync;
    }

    private void OnDestroy()
    {
        if (dialogProcessor != null)
        {
            dialogProcessor.OnBeforeLLMAsync -= HandleBeforeLLMAsync;
        }
    }

    private async UniTask<string> HandleBeforeLLMAsync(
        string text,
        Dictionary<string, object> payloads,
        CancellationToken token)
    {
        if (!enablePreflightAlignment)
        {
            return text;
        }

        var hub = alignmentHub != null ? alignmentHub : AlignmentHub.Instance;
        if (hub == null)
        {
            return text;
        }

        var artifactType = GuessArtifactType(text);
        var needsApproval = requireApprovalForAllRequests ||
                            (requireApprovalForArtifactRequests && artifactType != "chat");

        var state = hub.BeginAlignment(text, artifactType, needsApproval);

        if (!needsApproval)
        {
            return text;
        }

        ObservationHub.Publish(ObservationEvent.Create(
                ObservationEvent.EventKind.ClarificationRequested,
                state.Understanding,
                "alignment")
            .WithTitle("ApprovalRequired"));

        var elapsed = 0;
        while (!token.IsCancellationRequested)
        {
            if (state.Phase == AlignmentState.AlignmentPhase.Approved)
            {
                return text;
            }

            if (state.Phase == AlignmentState.AlignmentPhase.RevisionRequested)
            {
                var revision = state.UserRevision ?? string.Empty;
                return string.IsNullOrWhiteSpace(revision)
                    ? text
                    : $"{text}\n\nUser revision before execution:\n{revision}";
            }

            if (approvalTimeoutMs > 0 && elapsed >= approvalTimeoutMs)
            {
                hub.Fail("Approval timed out.");
                return text;
            }

            await UniTask.Delay(100, cancellationToken: token);
            elapsed += 100;
        }

        return text;
    }

    private static string GuessArtifactType(string requestText)
    {
        var lower = requestText?.ToLowerInvariant() ?? string.Empty;

        if (lower.Contains("html") || lower.Contains("app") || lower.Contains("アプリ"))
        {
            return "app";
        }

        if (lower.Contains("code") || lower.Contains("script") || lower.Contains("コード") || lower.Contains("実装"))
        {
            return "code";
        }

        if (lower.Contains("document") || lower.Contains("report") || lower.Contains("文書") || lower.Contains("資料"))
        {
            return "document";
        }

        return "chat";
    }
}
