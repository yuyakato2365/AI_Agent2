using System;
using System.Collections.Generic;
using UnityEngine;

public class AlignmentHub : MonoBehaviour
{
    public static AlignmentHub Instance { get; private set; }
    public static event Action<AlignmentState> GlobalAlignmentChanged;

    [Header("Behavior")]
    [SerializeField] private bool requireApprovalByDefault = false;
    [SerializeField] private bool debugLog = false;

    public event Action<AlignmentState> AlignmentChanged;
    public event Action<AlignmentState> AlignmentApproved;
    public event Action<AlignmentState> RevisionRequested;

    public AlignmentState CurrentState { get; private set; } = new AlignmentState();

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public AlignmentState BeginAlignment(string requestText, string artifactType = null, bool? requiresApproval = null)
    {
        var state = BuildInitialState(requestText, artifactType, requiresApproval ?? requireApprovalByDefault);
        SetState(state);
        return state;
    }

    public void ApplyStructuredUnderstanding(AlignmentState state)
    {
        if (state == null)
        {
            return;
        }

        if (state.ClarifyingQuestions == null)
        {
            state.ClarifyingQuestions = new List<string>();
        }

        if (state.RequiresApproval || state.ClarifyingQuestions.Count > 0)
        {
            state.Phase = state.ClarifyingQuestions.Count > 0
                ? AlignmentState.AlignmentPhase.ClarificationRequested
                : AlignmentState.AlignmentPhase.AwaitingApproval;
        }
        else
        {
            state.Phase = AlignmentState.AlignmentPhase.Approved;
        }

        SetState(state);
    }

    public void Approve()
    {
        CurrentState.Phase = AlignmentState.AlignmentPhase.Approved;
        SetState(CurrentState);
        AlignmentApproved?.Invoke(CurrentState);
    }

    public void RequestRevision(string revision)
    {
        CurrentState.Phase = AlignmentState.AlignmentPhase.RevisionRequested;
        CurrentState.UserRevision = revision ?? string.Empty;
        SetState(CurrentState);
        RevisionRequested?.Invoke(CurrentState);
    }

    public void Complete()
    {
        CurrentState.Phase = AlignmentState.AlignmentPhase.Completed;
        SetState(CurrentState);
    }

    public void Fail(string message)
    {
        CurrentState.Phase = AlignmentState.AlignmentPhase.Error;
        CurrentState.ErrorMessage = message ?? string.Empty;
        SetState(CurrentState);
    }

    private AlignmentState BuildInitialState(string requestText, string artifactType, bool requiresApproval)
    {
        var trimmed = requestText?.Trim() ?? string.Empty;
        var state = new AlignmentState
        {
            Phase = requiresApproval
                ? AlignmentState.AlignmentPhase.AwaitingApproval
                : AlignmentState.AlignmentPhase.Understanding,
            RequestText = trimmed,
            Understanding = BuildHeuristicUnderstanding(trimmed),
            ArtifactType = string.IsNullOrWhiteSpace(artifactType) ? GuessArtifactType(trimmed) : artifactType,
            Plan = BuildHeuristicPlan(trimmed),
            RecommendedAction = requiresApproval ? "承認または修正してください" : "この方針で進めます",
            RequiresApproval = requiresApproval
        };

        return state;
    }

    private void SetState(AlignmentState state)
    {
        CurrentState = state ?? new AlignmentState();

        if (debugLog)
        {
            Debug.Log($"AlignmentHub: {CurrentState.Phase} {CurrentState.Understanding}");
        }

        ObservationHub.Publish(ObservationEvent.Create(
                ObservationEvent.EventKind.AlignmentUpdated,
                CurrentState.Understanding,
                "alignment")
            .WithTitle(CurrentState.Phase.ToString()));

        AlignmentChanged?.Invoke(CurrentState);
        GlobalAlignmentChanged?.Invoke(CurrentState);
    }

    private static string BuildHeuristicUnderstanding(string requestText)
    {
        if (string.IsNullOrWhiteSpace(requestText))
        {
            return "依頼内容を確認しています。";
        }

        return $"依頼を「{TrimForDisplay(requestText, 80)}」として受け取りました。";
    }

    private static string BuildHeuristicPlan(string requestText)
    {
        var artifactType = GuessArtifactType(requestText);
        if (artifactType == "document")
        {
            return "要件を整理し、必要な調査を行い、文書 artifact としてまとめます。";
        }

        if (artifactType == "code")
        {
            return "要件を整理し、コード artifact と使い方文書を作成します。";
        }

        if (artifactType == "app")
        {
            return "要件を整理し、HTML/CSS/JS のアプリ artifact と使い方文書を作成します。";
        }

        return "依頼内容を整理し、必要に応じて調査しながら回答します。";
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

    private static string TrimForDisplay(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
        {
            return value;
        }

        return value.Substring(0, maxLength) + "...";
    }
}
