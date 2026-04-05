/*
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace ChatdollKit.Dialog
{
    public class AgentActivityLogPresenter : MonoBehaviour
    {
        public static AgentActivityLogPresenter Instance { get; private set; }

        [Header("UI References")]
        [SerializeField] private Text logText;               // 消えない履歴ログ
        [SerializeField] private Text statusText;            // 現在状態（ここにも詳細を出す）
        [SerializeField] private Text activityDetailText;    // 任意: 現在の詳細表示専用

        [Header("Log Settings")]
        [SerializeField] private int maxLines = 80;
        [SerializeField] private bool prependTimestamp = false;
        [SerializeField] private bool suppressDuplicateConsecutiveLines = true;
        [SerializeField] private bool includeResearchMetricsInLog = true;
        [SerializeField] private bool includeResearchStepNumber = true;
        [SerializeField] private bool showDetailedMessageInStatusText = true;
        [SerializeField] private bool showCategoryPrefixInStatusText = true;

        public Action<string> OnSearchLogged;
        public Action<string> OnUrlLogged;
        public Action<string> OnSummaryLogged;
        public Action<string> OnWritingLogged;
        public Action<string> OnTypingLogged;
        public Action<string> OnDrawingLogged;
        public Action<string> OnResearchCompleted;

        private readonly Queue<string> lines = new Queue<string>();
        private readonly HashSet<string> visitedUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> visitedDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private string lastLine = string.Empty;
        private string latestUrl = string.Empty;
        private string currentResearchQuery = string.Empty;
        private string currentResearchTitle = string.Empty;
        private string currentStatusCategory = string.Empty;
        private string currentStatusDetail = string.Empty;

        private bool isResearchSessionActive;
        private int researchSessionSerial;
        private int researchStepIndex;
        private int searchAttemptCount;
        private int pageVisitCount;
        private float researchSessionStartedAt = -1.0f;

        public string LatestUrl => latestUrl;
        public string CurrentStatusCategory => currentStatusCategory;
        public string CurrentStatusDetail => currentStatusDetail;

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

        public void SetStatus(string status)
        {
            currentStatusCategory = status ?? string.Empty;
            currentStatusDetail = status ?? string.Empty;
            RefreshStatusViews();
        }

        public void SetDetailedStatus(string category, string detail)
        {
            currentStatusCategory = category ?? string.Empty;
            currentStatusDetail = detail ?? string.Empty;
            RefreshStatusViews();
        }

        public void AppendLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            var trimmed = message.Trim();
            var line = prependTimestamp ? $"[{DateTime.Now:HH:mm:ss}] {trimmed}" : trimmed;

            if (suppressDuplicateConsecutiveLines && line == lastLine)
            {
                return;
            }

            lastLine = line;
            lines.Enqueue(line);

            while (lines.Count > maxLines)
            {
                lines.Dequeue();
            }

            RefreshLog();
        }

        public void AppendSearchLog(string query)
        {
            AppendSearchStartedLog(query);
        }

        public void AppendSearchStartedLog(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return;
            }

            EnsureResearchSession();

            var trimmed = query.Trim();
            currentResearchQuery = trimmed;
            currentResearchTitle = trimmed;
            searchAttemptCount++;

            var detail = $"{trimmed} (検索 {searchAttemptCount} 回目)";
            AppendResearchLine("検索開始", detail);
            SetDetailedStatus("検索中", $"検索開始: {detail}");
            OnSearchLogged?.Invoke(trimmed);
        }

        public void AppendSearchQueriesLog(IReadOnlyList<string> queries)
        {
            if (queries == null || queries.Count == 0)
            {
                return;
            }

            EnsureResearchSession();

            var sanitized = new List<string>();
            foreach (var query in queries)
            {
                if (!string.IsNullOrWhiteSpace(query))
                {
                    sanitized.Add(query.Trim());
                }
            }

            if (sanitized.Count == 0)
            {
                return;
            }

            var joined = string.Join(" / ", sanitized);
            currentResearchQuery = sanitized[0];
            currentResearchTitle = sanitized[0];

            var detail = $"{sanitized.Count}件のクエリ候補を展開: {joined}";
            AppendResearchLine("検索方針", detail);
            SetDetailedStatus("検索中", $"検索方針: {detail}");
            OnSearchLogged?.Invoke(joined);
        }

        public void AppendSearchResultsLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            EnsureResearchSession();

            var trimmed = message.Trim();
            AppendResearchLine("検索結果", trimmed);
            SetDetailedStatus("検索結果を確認中", $"検索結果: {trimmed}");
            OnSearchLogged?.Invoke(trimmed);
        }

        public void AppendSearchResultsCountLog(string query, int count)
        {
            EnsureResearchSession();

            var safeQuery = string.IsNullOrWhiteSpace(query) ? currentResearchQuery : query.Trim();
            var safeCount = Mathf.Max(0, count);
            var detail = $"{safeQuery} / {safeCount}件";

            AppendResearchLine("検索結果件数", detail);
            SetDetailedStatus("検索結果を確認中", $"検索結果件数: {detail}");
            OnSearchLogged?.Invoke(detail);
        }

        public void AppendSearchActionLog(string actionType, string detail = null)
        {
            EnsureResearchSession();

            var normalizedAction = NormalizeActionType(actionType);
            var payload = string.IsNullOrWhiteSpace(detail) ? "詳細なし" : detail.Trim();

            AppendResearchLine($"Web操作:{normalizedAction}", payload);

            if (normalizedAction == "検索")
            {
                SetDetailedStatus("検索中", $"Web操作: {payload}");
                OnSearchLogged?.Invoke(payload);
            }
            else if (normalizedAction == "ページを開く" || normalizedAction == "ページ内確認" || normalizedAction == "ページ確認")
            {
                SetDetailedStatus("ページ確認中", $"Web操作: {payload}");
                OnUrlLogged?.Invoke(payload);
            }
            else
            {
                SetDetailedStatus("リサーチ中", $"Web操作: {normalizedAction} / {payload}");
                OnSummaryLogged?.Invoke(payload);
            }
        }

        public void AppendUrlLog(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return;
            }

            EnsureResearchSession();

            var normalizedUrl = NormalizeUrl(url);
            latestUrl = normalizedUrl;

            var isNewUrl = visitedUrls.Add(normalizedUrl);
            var domain = ExtractDomain(normalizedUrl);
            if (!string.IsNullOrWhiteSpace(domain))
            {
                visitedDomains.Add(domain);
            }

            pageVisitCount++;

            var novelty = isNewUrl ? "新規ページ" : "再訪ページ";
            var metrics = includeResearchMetricsInLog
                ? $" / ページ {pageVisitCount}件目 / ドメイン {visitedDomains.Count}件"
                : string.Empty;

            var detail = $"{novelty}: {normalizedUrl}{metrics}";
            AppendResearchLine("ページを開く", detail);
            SetDetailedStatus("ページ確認中", $"ページを開く: {detail}");
            OnUrlLogged?.Invoke(normalizedUrl);
        }

        public void AppendPageReadingLog(string pageLabel)
        {
            if (string.IsNullOrWhiteSpace(pageLabel))
            {
                return;
            }

            EnsureResearchSession();

            var trimmed = pageLabel.Trim();
            AppendResearchLine("ページ確認", trimmed);
            SetDetailedStatus("ページ確認中", $"ページ確認: {trimmed}");
            OnUrlLogged?.Invoke(trimmed);
        }

        public void AppendComparisonLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            EnsureResearchSession();

            var trimmed = message.Trim();
            AppendResearchLine("比較・照合", trimmed);
            SetDetailedStatus("情報を比較中", $"比較・照合: {trimmed}");
            OnSummaryLogged?.Invoke(trimmed);
        }

        public void AppendSummaryLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            EnsureResearchSession();

            var trimmed = message.Trim();
            AppendResearchLine("整理", trimmed);
            SetDetailedStatus("整理中", $"整理: {trimmed}");
            OnSummaryLogged?.Invoke(trimmed);
        }

        public void AppendResearchSummaryLog(string message)
        {
            AppendSummaryLog(message);
        }

        public void AppendResearchCompletedLog(string message = null)
        {
            EnsureResearchSession();

            var elapsed = researchSessionStartedAt >= 0.0f
                ? Mathf.Max(0.0f, Time.realtimeSinceStartup - researchSessionStartedAt)
                : 0.0f;

            var suffix = string.IsNullOrWhiteSpace(message) ? string.Empty : $" / {message.Trim()}";
            var detail = $"検索 {searchAttemptCount}回 / ページ {pageVisitCount}件 / ドメイン {visitedDomains.Count}件 / {elapsed:F1}秒{suffix}";

            AppendResearchLine("リサーチ完了", detail);
            SetDetailedStatus("リサーチ完了", $"リサーチ完了: {detail}");
            OnResearchCompleted?.Invoke(message?.Trim() ?? string.Empty);
            ResetResearchState();
        }

        public void AppendWritingLog(string message)
        {
            var trimmed = string.IsNullOrWhiteSpace(message) ? "文書を作成しています" : message.Trim();
            AppendLog(FormatLine("文書作成", trimmed));
            SetDetailedStatus("文書作成中", $"文書作成: {trimmed}");
            OnWritingLogged?.Invoke(trimmed);
        }

        public void AppendTypingLog(string message)
        {
            var trimmed = string.IsNullOrWhiteSpace(message) ? "コードを作成しています" : message.Trim();
            AppendLog(FormatLine("コーディング", trimmed));
            SetDetailedStatus("コーディング中", $"コーディング: {trimmed}");
            OnTypingLogged?.Invoke(trimmed);
        }

        public void AppendDrawingLog(string message)
        {
            var trimmed = string.IsNullOrWhiteSpace(message) ? "アプリを作成しています" : message.Trim();
            AppendLog(FormatLine("アプリ作成", trimmed));
            SetDetailedStatus("アプリ作成中", $"アプリ作成: {trimmed}");
            OnDrawingLogged?.Invoke(trimmed);
        }

        public void Clear()
        {
            lines.Clear();
            lastLine = string.Empty;
            latestUrl = string.Empty;
            currentStatusCategory = string.Empty;
            currentStatusDetail = string.Empty;
            ResetResearchState();
            RefreshLog();
            RefreshStatusViews();
        }

        private void EnsureResearchSession()
        {
            if (isResearchSessionActive)
            {
                return;
            }

            isResearchSessionActive = true;
            researchSessionSerial++;
            researchStepIndex = 0;
            searchAttemptCount = 0;
            pageVisitCount = 0;
            researchSessionStartedAt = Time.realtimeSinceStartup;
            visitedUrls.Clear();
            visitedDomains.Clear();
            currentResearchQuery = string.Empty;
            currentResearchTitle = string.Empty;
            latestUrl = string.Empty;
        }

        private void ResetResearchState()
        {
            isResearchSessionActive = false;
            researchStepIndex = 0;
            searchAttemptCount = 0;
            pageVisitCount = 0;
            researchSessionStartedAt = -1.0f;
            currentResearchQuery = string.Empty;
            currentResearchTitle = string.Empty;
            visitedUrls.Clear();
            visitedDomains.Clear();
        }

        private void AppendResearchLine(string category, string detail)
        {
            EnsureResearchSession();
            researchStepIndex++;

            var prefix = includeResearchStepNumber
                ? $"調査 {researchSessionSerial:D2}-{researchStepIndex:D2} | {category}"
                : category;

            AppendLog($"{prefix}: {detail}");
        }

        private string FormatLine(string category, string detail)
        {
            return $"{category}: {detail}";
        }

        private string NormalizeActionType(string actionType)
        {
            if (string.IsNullOrWhiteSpace(actionType))
            {
                return "Web探索";
            }

            var normalized = actionType.Trim().ToLowerInvariant();
            if (normalized.Contains("search")) return "検索";
            if (normalized.Contains("open") || normalized.Contains("visit") || normalized.Contains("navigate")) return "ページを開く";
            if (normalized.Contains("read") || normalized.Contains("scan") || normalized.Contains("find")) return "ページ内確認";
            if (normalized.Contains("result")) return "検索結果確認";
            if (normalized.Contains("page")) return "ページ確認";
            return actionType.Trim();
        }

        private string NormalizeUrl(string url)
        {
            var trimmed = url.Trim();

            if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = "https://" + trimmed;
            }

            return trimmed;
        }

        private string ExtractDomain(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return string.Empty;
            }

            if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                return uri.Host ?? string.Empty;
            }

            return string.Empty;
        }

        private void RefreshLog()
        {
            if (logText == null)
            {
                return;
            }

            var sb = new StringBuilder();
            foreach (var line in lines)
            {
                sb.AppendLine(line);
            }

            logText.text = sb.ToString().TrimEnd();
        }

        private void RefreshStatusViews()
        {
            var statusDisplay = BuildStatusDisplayText();

            if (statusText != null)
            {
                statusText.text = statusDisplay;
            }

            if (activityDetailText != null)
            {
                activityDetailText.text = currentStatusDetail ?? string.Empty;
            }
        }

        private string BuildStatusDisplayText()
        {
            if (!showDetailedMessageInStatusText)
            {
                return currentStatusCategory ?? string.Empty;
            }

            if (string.IsNullOrWhiteSpace(currentStatusDetail))
            {
                return currentStatusCategory ?? string.Empty;
            }

            if (!showCategoryPrefixInStatusText || string.IsNullOrWhiteSpace(currentStatusCategory))
            {
                return currentStatusDetail;
            }

            if (currentStatusDetail.StartsWith(currentStatusCategory, StringComparison.Ordinal))
            {
                return currentStatusDetail;
            }

            return $"{currentStatusCategory}\n{currentStatusDetail}";
        }
    }
}
*/

using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace ChatdollKit.Dialog
{
    public class AgentActivityLogPresenter : MonoBehaviour
    {
        public static AgentActivityLogPresenter Instance { get; private set; }

        [Header("UI References")]
        [SerializeField] private Text logText;
        [SerializeField] private Text statusText;
        [SerializeField] private Text activityDetailText;

        [Header("Log Settings")]
        [SerializeField] private int maxLines = 200;
        [SerializeField] private bool prependTimestamp = false;
        [SerializeField] private bool suppressDuplicateConsecutiveLines = false;
        [SerializeField] private bool includeResearchMetricsInLog = true;
        [SerializeField] private bool includeResearchStepNumber = true;
        [SerializeField] private bool showDetailedMessageInStatusText = true;
        [SerializeField] private bool showCategoryPrefixInStatusText = true;

        public Action<string> OnSearchLogged;
        public Action<string> OnUrlLogged;
        public Action<string> OnSummaryLogged;
        public Action<string> OnWritingLogged;
        public Action<string> OnTypingLogged;
        public Action<string> OnDrawingLogged;
        public Action<string> OnResearchCompleted;

        private readonly List<string> lines = new List<string>();
        private readonly HashSet<string> visitedUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> visitedDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private string lastLine = string.Empty;
        private string latestUrl = string.Empty;
        private string currentStatusCategory = string.Empty;
        private string currentStatusDetail = string.Empty;
        private string currentResearchQuery = string.Empty;
        private bool isResearchSessionActive;
        private int researchSessionSerial;
        private int researchStepIndex;
        private int searchAttemptCount;
        private int pageVisitCount;
        private float researchSessionStartedAt = -1.0f;

        public string LatestUrl => latestUrl;
        public string CurrentStatusCategory => currentStatusCategory;
        public string CurrentStatusDetail => currentStatusDetail;

        private void Awake()
        {
            Instance = this;
            RefreshAllViews();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void SetStatus(string status)
        {
            SetDetailedStatus(status, status);
        }

        public void SetDetailedStatus(string category, string detail)
        {
            currentStatusCategory = category ?? string.Empty;
            currentStatusDetail = detail ?? string.Empty;
            RefreshStatusViews();
        }

        public void AppendLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            var trimmed = message.Trim();
            var line = prependTimestamp ? $"[{DateTime.Now:HH:mm:ss}] {trimmed}" : trimmed;

            if (suppressDuplicateConsecutiveLines && line == lastLine)
            {
                return;
            }

            lastLine = line;
            lines.Add(line);

            while (lines.Count > Mathf.Max(1, maxLines))
            {
                lines.RemoveAt(0);
            }

            RefreshLog();
        }

        public void AppendSearchLog(string query)
        {
            AppendSearchStartedLog(query);
        }

        public void AppendSearchStartedLog(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return;
            EnsureResearchSession();
            var trimmed = query.Trim();
            currentResearchQuery = trimmed;
            searchAttemptCount++;
            var detail = $"検索開始: {trimmed} (検索 {searchAttemptCount} 回目)";
            AppendResearchLine("検索開始", detail);
            SetDetailedStatus("検索中", detail);
            OnSearchLogged?.Invoke(trimmed);
        }

        public void AppendSearchQueriesLog(IReadOnlyList<string> queries)
        {
            if (queries == null || queries.Count == 0) return;
            EnsureResearchSession();

            var sanitized = new List<string>();
            foreach (var query in queries)
            {
                if (!string.IsNullOrWhiteSpace(query)) sanitized.Add(query.Trim());
            }
            if (sanitized.Count == 0) return;

            currentResearchQuery = sanitized[0];
            var joined = string.Join(" / ", sanitized);
            var detail = $"検索候補 {sanitized.Count}件: {joined}";
            AppendResearchLine("検索方針", detail);
            SetDetailedStatus("検索中", detail);
            OnSearchLogged?.Invoke(joined);
        }

        public void AppendSearchResultsLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            EnsureResearchSession();
            var trimmed = message.Trim();
            var detail = $"検索結果: {trimmed}";
            AppendResearchLine("検索結果", detail);
            SetDetailedStatus("検索結果を確認中", detail);
            OnSearchLogged?.Invoke(trimmed);
        }

        public void AppendSearchResultsCountLog(string query, int count)
        {
            EnsureResearchSession();
            var safeQuery = string.IsNullOrWhiteSpace(query) ? currentResearchQuery : query.Trim();
            var detail = $"検索結果件数: {safeQuery} / {Mathf.Max(0, count)}件";
            AppendResearchLine("検索結果件数", detail);
            SetDetailedStatus("検索結果を確認中", detail);
            OnSearchLogged?.Invoke(detail);
        }

        public void AppendSearchActionLog(string actionType, string detail = null)
        {
            EnsureResearchSession();
            var normalizedAction = NormalizeActionType(actionType);
            var payload = string.IsNullOrWhiteSpace(detail) ? "詳細なし" : detail.Trim();
            var line = $"Web操作[{normalizedAction}]: {payload}";
            AppendResearchLine($"Web操作:{normalizedAction}", payload);

            if (normalizedAction == "検索")
            {
                SetDetailedStatus("検索中", line);
                OnSearchLogged?.Invoke(payload);
            }
            else if (normalizedAction == "ページを開く" || normalizedAction == "ページ確認" || normalizedAction == "ページ内確認")
            {
                SetDetailedStatus("ページ確認中", line);
                OnUrlLogged?.Invoke(payload);
            }
            else
            {
                SetDetailedStatus("整理中", line);
                OnSummaryLogged?.Invoke(payload);
            }
        }

        public void AppendUrlLog(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;
            EnsureResearchSession();

            var normalizedUrl = NormalizeUrl(url);
            latestUrl = normalizedUrl;
            var isNewUrl = visitedUrls.Add(normalizedUrl);
            var domain = ExtractDomain(normalizedUrl);
            if (!string.IsNullOrWhiteSpace(domain)) visitedDomains.Add(domain);
            pageVisitCount++;

            var novelty = isNewUrl ? "新規ページ" : "再訪ページ";
            var metrics = includeResearchMetricsInLog ? $" / ページ {pageVisitCount}件目 / ドメイン {visitedDomains.Count}件" : string.Empty;
            var detail = $"ページを開く: {novelty}: {normalizedUrl}{metrics}";
            AppendResearchLine("ページを開く", detail);
            SetDetailedStatus("ページ確認中", detail);
            OnUrlLogged?.Invoke(normalizedUrl);
        }

        public void AppendPageReadingLog(string pageLabel)
        {
            if (string.IsNullOrWhiteSpace(pageLabel)) return;
            EnsureResearchSession();
            var trimmed = pageLabel.Trim();
            var detail = $"ページ確認: {trimmed}";
            AppendResearchLine("ページ確認", detail);
            SetDetailedStatus("ページ確認中", detail);
            OnUrlLogged?.Invoke(trimmed);
        }

        public void AppendSummaryLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            EnsureResearchSession();
            var trimmed = message.Trim();
            var detail = $"整理: {trimmed}";
            AppendResearchLine("整理", detail);
            SetDetailedStatus("整理中", detail);
            OnSummaryLogged?.Invoke(trimmed);
        }

        public void AppendResearchSummaryLog(string message)
        {
            AppendSummaryLog(message);
        }

        public void AppendResearchCompletedLog(string message = null)
        {
            EnsureResearchSession();
            var elapsed = researchSessionStartedAt >= 0.0f ? Mathf.Max(0.0f, Time.realtimeSinceStartup - researchSessionStartedAt) : 0.0f;
            var suffix = string.IsNullOrWhiteSpace(message) ? string.Empty : $" / {message.Trim()}";
            var detail = $"リサーチ完了: 検索 {searchAttemptCount}回 / ページ {pageVisitCount}件 / ドメイン {visitedDomains.Count}件 / {elapsed:F1}秒{suffix}";
            AppendResearchLine("リサーチ完了", detail);
            SetDetailedStatus("リサーチ完了", detail);
            OnResearchCompleted?.Invoke(message?.Trim() ?? string.Empty);
            ResetResearchState();
        }

        public void AppendWritingLog(string message)
        {
            var trimmed = string.IsNullOrWhiteSpace(message) ? "文書を作成しています" : message.Trim();
            var detail = $"文書作成: {trimmed}";
            AppendLog(detail);
            SetDetailedStatus("文書作成中", detail);
            OnWritingLogged?.Invoke(trimmed);
        }

        public void AppendTypingLog(string message)
        {
            var trimmed = string.IsNullOrWhiteSpace(message) ? "コードを作成しています" : message.Trim();
            var detail = $"コーディング: {trimmed}";
            AppendLog(detail);
            SetDetailedStatus("コーディング中", detail);
            OnTypingLogged?.Invoke(trimmed);
        }

        public void AppendDrawingLog(string message)
        {
            var trimmed = string.IsNullOrWhiteSpace(message) ? "アプリを作成しています" : message.Trim();
            var detail = $"アプリ作成: {trimmed}";
            AppendLog(detail);
            SetDetailedStatus("アプリ作成中", detail);
            OnDrawingLogged?.Invoke(trimmed);
        }

        public void Clear()
        {
            lines.Clear();
            visitedUrls.Clear();
            visitedDomains.Clear();
            lastLine = string.Empty;
            latestUrl = string.Empty;
            currentStatusCategory = string.Empty;
            currentStatusDetail = string.Empty;
            ResetResearchState();
            RefreshAllViews();
        }

        private void EnsureResearchSession()
        {
            if (isResearchSessionActive) return;
            isResearchSessionActive = true;
            researchSessionSerial++;
            researchStepIndex = 0;
            searchAttemptCount = 0;
            pageVisitCount = 0;
            researchSessionStartedAt = Time.realtimeSinceStartup;
            currentResearchQuery = string.Empty;
            visitedUrls.Clear();
            visitedDomains.Clear();
        }

        private void ResetResearchState()
        {
            isResearchSessionActive = false;
            researchStepIndex = 0;
            searchAttemptCount = 0;
            pageVisitCount = 0;
            researchSessionStartedAt = -1.0f;
            currentResearchQuery = string.Empty;
        }

        private void AppendResearchLine(string category, string detail)
        {
            EnsureResearchSession();
            researchStepIndex++;
            var prefix = includeResearchStepNumber ? $"調査 {researchSessionSerial:D2}-{researchStepIndex:D2} | {category}" : category;
            AppendLog($"{prefix}: {detail}");
        }

        private string NormalizeActionType(string actionType)
        {
            if (string.IsNullOrWhiteSpace(actionType)) return "Web探索";
            var normalized = actionType.Trim().ToLowerInvariant();
            if (normalized.Contains("search")) return "検索";
            if (normalized.Contains("open") || normalized.Contains("visit") || normalized.Contains("navigate")) return "ページを開く";
            if (normalized.Contains("read") || normalized.Contains("scan") || normalized.Contains("find")) return "ページ内確認";
            if (normalized.Contains("result")) return "検索結果確認";
            if (normalized.Contains("page")) return "ページ確認";
            return actionType.Trim();
        }

        private string NormalizeUrl(string url)
        {
            var trimmed = url.Trim();
            if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = "https://" + trimmed;
            }
            return trimmed;
        }

        private string ExtractDomain(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return string.Empty;
            return Uri.TryCreate(url, UriKind.Absolute, out var uri) ? (uri.Host ?? string.Empty) : string.Empty;
        }

        private void RefreshAllViews()
        {
            RefreshLog();
            RefreshStatusViews();
        }

        private void RefreshLog()
        {
            if (logText == null) return;
            var sb = new StringBuilder();
            foreach (var line in lines) sb.AppendLine(line);
            logText.text = sb.ToString().TrimEnd();
        }

        private void RefreshStatusViews()
        {
            var statusDisplay = BuildStatusDisplayText();
            if (statusText != null) statusText.text = statusDisplay;
            if (activityDetailText != null) activityDetailText.text = currentStatusDetail ?? string.Empty;
        }

        private string BuildStatusDisplayText()
        {
            if (!showDetailedMessageInStatusText) return currentStatusCategory ?? string.Empty;
            if (string.IsNullOrWhiteSpace(currentStatusDetail)) return currentStatusCategory ?? string.Empty;
            if (!showCategoryPrefixInStatusText || string.IsNullOrWhiteSpace(currentStatusCategory)) return currentStatusDetail;
            if (currentStatusDetail.StartsWith(currentStatusCategory, StringComparison.Ordinal)) return currentStatusDetail;
            return $"{currentStatusCategory}\n{currentStatusDetail}";
        }
    }
}
