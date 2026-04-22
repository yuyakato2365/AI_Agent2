using System.Text;
using UnityEngine;
using UnityEngine.UI;

public class AlignmentPanelController : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private Text phaseText;
    [SerializeField] private Text understandingText;
    [SerializeField] private Text planText;
    [SerializeField] private Text questionsText;
    [SerializeField] private InputField revisionInput;
    [SerializeField] private Button approveButton;
    [SerializeField] private Button revisionButton;
    [SerializeField] private Button hideButton;

    [Header("Behavior")]
    [SerializeField] private bool showWhenApprovalNeeded = true;
    [SerializeField] private bool hideAfterApprove = true;

    private void Awake()
    {
        if (approveButton != null) approveButton.onClick.AddListener(Approve);
        if (revisionButton != null) revisionButton.onClick.AddListener(RequestRevision);
        if (hideButton != null) hideButton.onClick.AddListener(Hide);
    }

    private void OnDestroy()
    {
        if (approveButton != null) approveButton.onClick.RemoveListener(Approve);
        if (revisionButton != null) revisionButton.onClick.RemoveListener(RequestRevision);
        if (hideButton != null) hideButton.onClick.RemoveListener(Hide);
    }

    private void OnEnable()
    {
        AlignmentHub.GlobalAlignmentChanged += HandleAlignmentChanged;
    }

    private void OnDisable()
    {
        AlignmentHub.GlobalAlignmentChanged -= HandleAlignmentChanged;
    }

    public void Show()
    {
        SetPanelVisible(true);
    }

    public void Hide()
    {
        SetPanelVisible(false);
    }

    private void HandleAlignmentChanged(AlignmentState state)
    {
        if (state == null)
        {
            return;
        }

        SetText(phaseText, state.Phase.ToString());
        SetText(understandingText, state.Understanding);
        SetText(planText, state.Plan);
        SetText(questionsText, BuildQuestionsText(state));

        var shouldShow =
            state.Phase == AlignmentState.AlignmentPhase.AwaitingApproval ||
            state.Phase == AlignmentState.AlignmentPhase.ClarificationRequested ||
            state.Phase == AlignmentState.AlignmentPhase.RevisionRequested ||
            (!showWhenApprovalNeeded && state.Phase != AlignmentState.AlignmentPhase.Idle);

        if (shouldShow)
        {
            SetPanelVisible(true);
        }

        if (state.Phase == AlignmentState.AlignmentPhase.Approved && hideAfterApprove)
        {
            SetPanelVisible(false);
        }
    }

    private void Approve()
    {
        AlignmentHub.Instance?.Approve();
    }

    private void RequestRevision()
    {
        var revision = revisionInput != null ? revisionInput.text : string.Empty;
        AlignmentHub.Instance?.RequestRevision(revision);
    }

    private void SetPanelVisible(bool visible)
    {
        if (panelRoot != null)
        {
            panelRoot.SetActive(visible);
        }
        else
        {
            gameObject.SetActive(visible);
        }
    }

    private static string BuildQuestionsText(AlignmentState state)
    {
        if (state.ClarifyingQuestions == null || state.ClarifyingQuestions.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        foreach (var question in state.ClarifyingQuestions)
        {
            if (!string.IsNullOrWhiteSpace(question))
            {
                sb.AppendLine(question.Trim());
            }
        }

        return sb.ToString().TrimEnd();
    }

    private static void SetText(Text text, string value)
    {
        if (text != null)
        {
            text.text = value ?? string.Empty;
        }
    }
}
