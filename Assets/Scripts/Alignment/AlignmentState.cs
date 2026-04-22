using System;
using System.Collections.Generic;

[Serializable]
public class AlignmentState
{
    public enum AlignmentPhase
    {
        Idle,
        Understanding,
        AwaitingApproval,
        Approved,
        RevisionRequested,
        ClarificationRequested,
        Completed,
        Error
    }

    public AlignmentPhase Phase = AlignmentPhase.Idle;
    public string RequestText;
    public string Understanding;
    public string ArtifactType;
    public string Plan;
    public string RecommendedAction;
    public bool RequiresApproval;
    public List<string> ClarifyingQuestions = new List<string>();
    public string UserRevision;
    public string ErrorMessage;
}
