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
        [SerializeField]
        private Text logText;

        [SerializeField]
        private Text statusText;

        [Header("Log Settings")]
        [SerializeField]
        private int maxLines = 30;

        [SerializeField]
        private bool prependTimestamp = false;

        [SerializeField]
        private bool suppressDuplicateConsecutiveLines = true;

        private readonly Queue<string> lines = new Queue<string>();
        private string lastLine = string.Empty;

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
            if (statusText != null)
            {
                statusText.text = status ?? string.Empty;
            }
        }

        public void AppendLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            var line = prependTimestamp
                ? $"[{DateTime.Now:HH:mm:ss}] {message}"
                : message;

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

            Refresh();
        }

        public void AppendSearchLog(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return;
            }

            AppendLog($"検索: {query}");
            SetStatus("検索中");
        }

        public void AppendUrlLog(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return;
            }

            AppendLog($"URL: {url}");
            SetStatus("ページ確認中");
        }

        public void AppendSummaryLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            AppendLog($"整理: {message}");
            SetStatus("整理中");
        }

        public void Clear()
        {
            lines.Clear();
            lastLine = string.Empty;
            Refresh();
        }

        private void Refresh()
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
    }
}
*/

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
        [SerializeField]
        private Text logText;

        [SerializeField]
        private Text statusText;

        [Header("Log Settings")]
        [SerializeField]
        private int maxLines = 30;

        [SerializeField]
        private bool prependTimestamp = false;

        [SerializeField]
        private bool suppressDuplicateConsecutiveLines = true;

        private readonly Queue<string> lines = new Queue<string>();
        private string lastLine = string.Empty;
        private string latestUrl = string.Empty;

        public string LatestUrl => latestUrl;

        public Action<string> OnUrlLogged;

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
            if (statusText != null)
            {
                statusText.text = status ?? string.Empty;
            }
        }

        public void AppendLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            var line = prependTimestamp
                ? $"[{DateTime.Now:HH:mm:ss}] {message}"
                : message;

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

            Refresh();
        }

        public void AppendSearchLog(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return;
            }

            AppendLog($"検索: {query}");
            SetStatus("検索中");
        }

        public void AppendUrlLog(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return;
            }

            var normalizedUrl = NormalizeUrl(url);
            latestUrl = normalizedUrl;

            AppendLog($"URL: {normalizedUrl}");
            SetStatus("ページ確認中");

            OnUrlLogged?.Invoke(normalizedUrl);
        }

        public void AppendSummaryLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            AppendLog($"整理: {message}");
            SetStatus("整理中");
        }

        public void Clear()
        {
            lines.Clear();
            lastLine = string.Empty;
            Refresh();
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

        private void Refresh()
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
    }
}
*/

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
        [SerializeField]
        private Text logText;

        [SerializeField]
        private Text statusText;

        [Header("Log Settings")]
        [SerializeField]
        private int maxLines = 30;

        [SerializeField]
        private bool prependTimestamp = false;

        [SerializeField]
        private bool suppressDuplicateConsecutiveLines = true;

        private readonly Queue<string> lines = new Queue<string>();
        private string lastLine = string.Empty;
        private string latestUrl = string.Empty;

        public string LatestUrl => latestUrl;

        // ChatdollKit外へ URL を通知するためのイベント
        public Action<string> OnUrlLogged;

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
            if (statusText != null)
            {
                statusText.text = status ?? string.Empty;
            }
        }

        public void AppendLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            var line = prependTimestamp
                ? $"[{DateTime.Now:HH:mm:ss}] {message}"
                : message;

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

            Refresh();
        }

        public void AppendSearchLog(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return;
            }

            AppendLog($"検索: {query}");
            SetStatus("検索中");
        }

        public void AppendUrlLog(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return;
            }

            var normalizedUrl = NormalizeUrl(url);
            latestUrl = normalizedUrl;

            AppendLog($"URL: {normalizedUrl}");
            SetStatus("ページ確認中");

            OnUrlLogged?.Invoke(normalizedUrl);
        }

        public void AppendSummaryLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            AppendLog($"整理: {message}");
            SetStatus("整理中");
        }

        public void Clear()
        {
            lines.Clear();
            lastLine = string.Empty;
            Refresh();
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

        private void Refresh()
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
    }
}
*/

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
        [SerializeField]
        private Text logText;

        [SerializeField]
        private Text statusText;

        [Header("Log Settings")]
        [SerializeField]
        private int maxLines = 30;

        [SerializeField]
        private bool prependTimestamp = false;

        [SerializeField]
        private bool suppressDuplicateConsecutiveLines = true;

        private readonly Queue<string> lines = new Queue<string>();
        private string lastLine = string.Empty;
        private string latestUrl = string.Empty;

        public string LatestUrl => latestUrl;

        // ChatdollKit外へ URL を通知するためのイベント
        public Action<string> OnUrlLogged;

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
            if (statusText != null)
            {
                statusText.text = status ?? string.Empty;
            }
        }

        public void AppendLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            var line = prependTimestamp
                ? $"[{DateTime.Now:HH:mm:ss}] {message}"
                : message;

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

            Refresh();
        }

        public void AppendSearchLog(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return;
            }

            AppendLog($"検索: {query}");
            SetStatus("検索中");
        }

        public void AppendUrlLog(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return;
            }

            var normalizedUrl = NormalizeUrl(url);
            latestUrl = normalizedUrl;

            AppendLog($"URL: {normalizedUrl}");
            SetStatus("ページ確認中");

            OnUrlLogged?.Invoke(normalizedUrl);
        }

        public void AppendSummaryLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            AppendLog($"整理: {message}");
            SetStatus("整理中");
        }

        public void Clear()
        {
            lines.Clear();
            lastLine = string.Empty;
            Refresh();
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

        private void Refresh()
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
    }
}
*/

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
        [SerializeField] private Text logText;
        [SerializeField] private Text statusText;

        [Header("Log Settings")]
        [SerializeField] private int maxLines = 30;
        [SerializeField] private bool prependTimestamp = false;
        [SerializeField] private bool suppressDuplicateConsecutiveLines = true;

        public Action<string> OnSearchLogged;
        public Action<string> OnUrlLogged;
        public Action<string> OnSummaryLogged;
        public Action<string> OnWritingLogged;
        public Action<string> OnTypingLogged;
        public Action<string> OnDrawingLogged;

        private readonly Queue<string> lines = new Queue<string>();
        private string lastLine = string.Empty;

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
            if (statusText != null)
            {
                statusText.text = status ?? string.Empty;
            }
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

            Refresh();
        }

        public void AppendSearchLog(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return;
            }

            var trimmed = query.Trim();
            AppendLog($"検索: {trimmed}");
            SetStatus("検索中");
            OnSearchLogged?.Invoke(trimmed);
        }

        public void AppendUrlLog(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return;
            }

            var trimmed = url.Trim();
            AppendLog($"URL: {trimmed}");
            SetStatus("ページ確認中");
            OnUrlLogged?.Invoke(trimmed);
        }

        public void AppendSummaryLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            var trimmed = message.Trim();
            AppendLog($"整理: {trimmed}");
            SetStatus("整理中");
            OnSummaryLogged?.Invoke(trimmed);
        }

        public void AppendWritingLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            var trimmed = message.Trim();
            AppendLog($"文書: {trimmed}");
            SetStatus("文書作成中");
            OnWritingLogged?.Invoke(trimmed);
        }

        public void AppendTypingLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            var trimmed = message.Trim();
            AppendLog($"コード: {trimmed}");
            SetStatus("コーディング中");
            OnTypingLogged?.Invoke(trimmed);
        }

        public void AppendDrawingLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            var trimmed = message.Trim();
            AppendLog($"アプリ: {trimmed}");
            SetStatus("アプリ作成中");
            OnDrawingLogged?.Invoke(trimmed);
        }

        public void Clear()
        {
            lines.Clear();
            lastLine = string.Empty;
            Refresh();
        }

        private void Refresh()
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

        [Header("Log Settings")]
        [SerializeField] private int maxLines = 30;
        [SerializeField] private bool prependTimestamp = false;
        [SerializeField] private bool suppressDuplicateConsecutiveLines = true;

        public Action<string> OnSearchLogged;
        public Action<string> OnUrlLogged;
        public Action<string> OnSummaryLogged;
        public Action<string> OnWritingLogged;
        public Action<string> OnTypingLogged;
        public Action<string> OnDrawingLogged;
        public Action<string> OnResearchCompleted;

        private readonly Queue<string> lines = new Queue<string>();
        private string lastLine = string.Empty;
        private string latestUrl = string.Empty;

        public string LatestUrl => latestUrl;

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
            if (statusText != null)
            {
                statusText.text = status ?? string.Empty;
            }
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

            Refresh();
        }

        public void AppendSearchLog(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return;
            }

            var trimmed = query.Trim();
            AppendLog($"検索: {trimmed}");
            SetStatus("検索中");
            OnSearchLogged?.Invoke(trimmed);
        }

        public void AppendSearchStartedLog(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return;
            }

            var trimmed = query.Trim();
            AppendLog($"検索開始: {trimmed}");
            SetStatus("検索中");
            OnSearchLogged?.Invoke(trimmed);
        }

        public void AppendSearchResultsLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            var trimmed = message.Trim();
            AppendLog($"検索結果: {trimmed}");
            SetStatus("検索結果を確認中");
            OnSearchLogged?.Invoke(trimmed);
        }

        public void AppendSearchResultsCountLog(string query, int count)
        {
            var safeQuery = string.IsNullOrWhiteSpace(query) ? "検索" : query.Trim();
            var safeCount = Mathf.Max(0, count);
            AppendLog($"検索結果件数: {safeQuery} / {safeCount}件");
            SetStatus("検索結果を確認中");
            OnSearchLogged?.Invoke($"{safeQuery} / {safeCount}件");
        }

        public void AppendUrlLog(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return;
            }

            var normalizedUrl = NormalizeUrl(url);
            latestUrl = normalizedUrl;

            AppendLog($"URL: {normalizedUrl}");
            SetStatus("ページ確認中");
            OnUrlLogged?.Invoke(normalizedUrl);
        }

        public void AppendPageReadingLog(string pageLabel)
        {
            if (string.IsNullOrWhiteSpace(pageLabel))
            {
                return;
            }

            var trimmed = pageLabel.Trim();
            AppendLog($"ページ確認: {trimmed}");
            SetStatus("ページ確認中");
            OnUrlLogged?.Invoke(trimmed);
        }

        public void AppendSummaryLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            var trimmed = message.Trim();
            AppendLog($"整理: {trimmed}");
            SetStatus("整理中");
            OnSummaryLogged?.Invoke(trimmed);
        }

        public void AppendResearchSummaryLog(string message)
        {
            AppendSummaryLog(message);
        }

        public void AppendResearchCompletedLog(string message = null)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                AppendLog("リサーチ完了");
            }
            else
            {
                AppendLog($"リサーチ完了: {message.Trim()}");
            }

            SetStatus("リサーチ完了");
            OnResearchCompleted?.Invoke(message?.Trim() ?? string.Empty);
        }

        public void AppendWritingLog(string message)
        {
            var trimmed = string.IsNullOrWhiteSpace(message) ? "文書を作成しています" : message.Trim();
            AppendLog($"文書作成: {trimmed}");
            SetStatus("文書作成中");
            OnWritingLogged?.Invoke(trimmed);
        }

        public void AppendTypingLog(string message)
        {
            var trimmed = string.IsNullOrWhiteSpace(message) ? "コードを作成しています" : message.Trim();
            AppendLog($"コーディング: {trimmed}");
            SetStatus("コーディング中");
            OnTypingLogged?.Invoke(trimmed);
        }

        public void AppendDrawingLog(string message)
        {
            var trimmed = string.IsNullOrWhiteSpace(message) ? "アプリを作成しています" : message.Trim();
            AppendLog($"アプリ作成: {trimmed}");
            SetStatus("アプリ作成中");
            OnDrawingLogged?.Invoke(trimmed);
        }

        public void Clear()
        {
            lines.Clear();
            lastLine = string.Empty;
            Refresh();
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

        private void Refresh()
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
    }
}
