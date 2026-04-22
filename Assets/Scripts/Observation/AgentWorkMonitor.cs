using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class AgentWorkMonitor : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private Text statusText;
    [SerializeField] private Text queryText;
    [SerializeField] private Text urlText;
    [SerializeField] private Text artifactText;
    [SerializeField] private Text detailText;

    [Header("TextMeshPro UI")]
    [SerializeField] private TMP_Text statusTmpText;
    [SerializeField] private TMP_Text queryTmpText;
    [SerializeField] private TMP_Text urlTmpText;
    [SerializeField] private TMP_Text artifactTmpText;
    [SerializeField] private TMP_Text detailTmpText;

    [Header("Behavior")]
    [SerializeField] private int maxDetailLines = 8;

    private readonly StringBuilder detailBuffer = new StringBuilder();
    private int detailLineCount;

    private void OnEnable()
    {
        ObservationHub.GlobalObservationPublished += HandleObservation;
    }

    private void OnDisable()
    {
        ObservationHub.GlobalObservationPublished -= HandleObservation;
    }

    private void HandleObservation(ObservationEvent observation)
    {
        if (observation == null)
        {
            return;
        }

        SetText(statusText, statusTmpText, ToStatusLabel(observation));

        if (!string.IsNullOrWhiteSpace(observation.Query))
        {
            SetText(queryText, queryTmpText, observation.Query);
        }

        if (!string.IsNullOrWhiteSpace(observation.Url))
        {
            SetText(urlText, urlTmpText, observation.Url);
        }

        if (!string.IsNullOrWhiteSpace(observation.ArtifactTitle) ||
            !string.IsNullOrWhiteSpace(observation.ArtifactType))
        {
            var artifact = string.IsNullOrWhiteSpace(observation.ArtifactTitle)
                ? observation.ArtifactType
                : $"{observation.ArtifactTitle} ({observation.ArtifactType})";
            SetText(artifactText, artifactTmpText, artifact);
        }

        AppendDetail(observation);
    }

    private void AppendDetail(ObservationEvent observation)
    {
        if (detailText == null && detailTmpText == null)
        {
            return;
        }

        var detail = string.IsNullOrWhiteSpace(observation.Detail)
            ? observation.Kind.ToString()
            : observation.Detail;

        detailBuffer.AppendLine($"{ToStatusLabel(observation)}: {detail}");
        detailLineCount++;

        var lines = detailBuffer.ToString().Split('\n');
        if (detailLineCount > maxDetailLines)
        {
            detailBuffer.Length = 0;
            var start = Mathf.Max(0, lines.Length - maxDetailLines - 1);
            for (int i = start; i < lines.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(lines[i]))
                {
                    detailBuffer.AppendLine(lines[i]);
                }
            }
            detailLineCount = Mathf.Min(detailLineCount, maxDetailLines);
        }

        SetText(detailText, detailTmpText, detailBuffer.ToString().TrimEnd());
    }

    private static void SetText(Text text, TMP_Text tmpText, string value)
    {
        if (text != null)
        {
            text.text = value ?? string.Empty;
        }

        if (tmpText != null)
        {
            tmpText.text = value ?? string.Empty;
        }
    }

    private static string ToStatusLabel(ObservationEvent observation)
    {
        switch (observation.Kind)
        {
            case ObservationEvent.EventKind.SearchStarted: return "検索中";
            case ObservationEvent.EventKind.SearchResults: return "検索結果を確認中";
            case ObservationEvent.EventKind.PageOpened: return "ページを開いています";
            case ObservationEvent.EventKind.PageReading: return "ページを読んでいます";
            case ObservationEvent.EventKind.FileReferenced: return "資料を参照中";
            case ObservationEvent.EventKind.ReasoningSummary: return "方針を整理中";
            case ObservationEvent.EventKind.ArtifactIntent: return "成果物を準備中";
            case ObservationEvent.EventKind.ArtifactStarted: return "成果物を作成中";
            case ObservationEvent.EventKind.ArtifactCompleted: return "成果物が完成";
            case ObservationEvent.EventKind.Writing: return "文書作成中";
            case ObservationEvent.EventKind.Coding: return "コーディング中";
            case ObservationEvent.EventKind.AppBuilding: return "アプリ作成中";
            case ObservationEvent.EventKind.ClarificationRequested: return "確認待ち";
            case ObservationEvent.EventKind.AlignmentUpdated: return "すり合わせ中";
            case ObservationEvent.EventKind.Error: return "エラー";
            default: return "作業中";
        }
    }
}
