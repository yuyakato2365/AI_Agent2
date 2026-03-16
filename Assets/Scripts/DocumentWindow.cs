/*
using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

public class DocumentWindow : MonoBehaviour
{
    [Header("UI")]
    [SerializeField]
    private Text titleText;

    [SerializeField]
    private Text metaText;

    [SerializeField]
    private Text bodyText;

    [SerializeField]
    private Button closeButton;

    [SerializeField]
    private Button exportHtmlButton;

    [SerializeField]
    private Button openLastExportButton;

    [SerializeField]
    private Text exportStatusText;

    [SerializeField]
    private ScrollRect scrollRect;

    [SerializeField]
    private RectTransform contentRoot;

    [SerializeField]
    private RectTransform bodyTextRectTransform;

    [SerializeField]
    private LayoutElement bodyTextLayoutElement;

    [Header("Rendering")]
    [SerializeField]
    private bool renderDocumentArtifactAsRichText = true;

    [SerializeField]
    private float bodyTextExtraPadding = 20f;

    [SerializeField]
    private bool scrollToTopOnlyOnFirstSetData = true;

    [Header("Export")]
    [SerializeField]
    private string exportFolderName = "ArtifactExports";

    private ArtifactManager owner;
    private ArtifactData artifactData;
    private bool hasInitializedScrollPosition = false;
    private string lastExportedHtmlPath = string.Empty;

    public ArtifactData ArtifactData => artifactData;

    public void SetOwner(ArtifactManager manager)
    {
        owner = manager;
    }

    private void Awake()
    {
        ForceInnerUIScaleToOne();

        if (closeButton != null)
        {
            closeButton.onClick.AddListener(CloseSelf);
        }

        if (exportHtmlButton != null)
        {
            exportHtmlButton.onClick.AddListener(ExportAsHtml);
        }

        if (openLastExportButton != null)
        {
            openLastExportButton.onClick.AddListener(OpenLastExportedHtml);
        }
    }

    private void OnDestroy()
    {
        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(CloseSelf);
        }

        if (exportHtmlButton != null)
        {
            exportHtmlButton.onClick.RemoveListener(ExportAsHtml);
        }

        if (openLastExportButton != null)
        {
            openLastExportButton.onClick.RemoveListener(OpenLastExportedHtml);
        }
    }

    public void SetData(ArtifactData data)
    {
        artifactData = data;

        ForceInnerUIScaleToOne();

        if (titleText != null)
        {
            titleText.text = string.IsNullOrWhiteSpace(data.Title) ? "Untitled" : data.Title;
        }

        if (metaText != null)
        {
            var language = string.IsNullOrWhiteSpace(data.Language) ? "-" : data.Language;
            metaText.text = $"Type: {data.TypeLabel}    Lang: {language}";
        }

        if (bodyText != null)
        {
            bodyText.supportRichText = true;

            if (data.Type == ArtifactData.ArtifactType.Document && renderDocumentArtifactAsRichText)
            {
                bodyText.text = SimpleMarkdownDocumentFormatter.ToUnityRichText(data.Content ?? string.Empty);
            }
            else
            {
                bodyText.text = data.Content ?? string.Empty;
            }
        }

        RefreshLayout();

        if (!scrollToTopOnlyOnFirstSetData || !hasInitializedScrollPosition)
        {
            ScrollToTop();
            hasInitializedScrollPosition = true;
        }

        SetExportStatus(string.Empty);
    }

    private void RefreshLayout()
    {
        Canvas.ForceUpdateCanvases();

        UpdateBodyTextPreferredHeight();

        if (bodyTextRectTransform != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(bodyTextRectTransform);
        }

        if (contentRoot != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(contentRoot);
        }

        Canvas.ForceUpdateCanvases();
    }

    private void UpdateBodyTextPreferredHeight()
    {
        if (bodyText == null || bodyTextLayoutElement == null)
        {
            return;
        }

        float preferredHeight = bodyText.preferredHeight + bodyTextExtraPadding;
        if (preferredHeight < 0f)
        {
            preferredHeight = 0f;
        }

        bodyTextLayoutElement.preferredHeight = preferredHeight;
    }

    private void ScrollToTop()
    {
        if (scrollRect != null)
        {
            Canvas.ForceUpdateCanvases();
            scrollRect.verticalNormalizedPosition = 1f;
        }
    }

    private void ForceInnerUIScaleToOne()
    {
        if (scrollRect != null && scrollRect.transform is RectTransform scrollRectTransform)
        {
            scrollRectTransform.localScale = Vector3.one;
        }

        if (contentRoot != null)
        {
            contentRoot.localScale = Vector3.one;
        }

        if (bodyTextRectTransform != null)
        {
            bodyTextRectTransform.localScale = Vector3.one;
        }
    }

    public void ExportAsHtml()
    {
        if (artifactData == null)
        {
            SetExportStatus("artifact がありません");
            return;
        }

        try
        {
            var exportDirectory = Path.Combine(Application.persistentDataPath, exportFolderName);
            Directory.CreateDirectory(exportDirectory);

            var fileName = BuildSafeFileName(
                string.IsNullOrWhiteSpace(artifactData.Title) ? "document" : artifactData.Title,
                ".html");

            var fullPath = Path.Combine(exportDirectory, fileName);

            string html;

            switch (artifactData.Type)
            {
                case ArtifactData.ArtifactType.Document:
                    html = SimpleMarkdownDocumentFormatter.ToHtmlDocument(artifactData.Title, artifactData.Content ?? string.Empty);
                    break;

                case ArtifactData.ArtifactType.Code:
                    html = BuildCodeHtmlDocument(artifactData.Title, artifactData.Content ?? string.Empty, artifactData.Language);
                    break;

                case ArtifactData.ArtifactType.App:
                    html = string.IsNullOrWhiteSpace(artifactData.Content)
                        ? "<!DOCTYPE html><html><body></body></html>"
                        : artifactData.Content;
                    break;

                default:
                    html = SimpleMarkdownDocumentFormatter.ToHtmlDocument(artifactData.Title, artifactData.Content ?? string.Empty);
                    break;
            }

            File.WriteAllText(fullPath, html, System.Text.Encoding.UTF8);
            lastExportedHtmlPath = fullPath;

            SetExportStatus($"HTMLを書き出しました: {fullPath}");
            Debug.Log($"DocumentWindow: HTML exported => {fullPath}");
        }
        catch (Exception ex)
        {
            SetExportStatus("HTML書き出しに失敗しました");
            Debug.LogError($"DocumentWindow: ExportAsHtml failed.\n{ex.Message}\n{ex.StackTrace}");
        }
    }

    public void OpenLastExportedHtml()
    {
        if (string.IsNullOrWhiteSpace(lastExportedHtmlPath) || !File.Exists(lastExportedHtmlPath))
        {
            SetExportStatus("開けるHTMLがありません");
            return;
        }

        var url = "file:///" + lastExportedHtmlPath.Replace("\\", "/");
        Application.OpenURL(url);
    }

    private string BuildCodeHtmlDocument(string title, string code, string language)
    {
        var safeTitle = string.IsNullOrWhiteSpace(title) ? "Code" : title;
        var safeCode = EscapeHtml(code ?? string.Empty);
        var safeLang = EscapeHtml(string.IsNullOrWhiteSpace(language) ? "-" : language);

        return $@"<!DOCTYPE html>
<html lang=""ja"">
<head>
  <meta charset=""utf-8"" />
  <meta name=""viewport"" content=""width=device-width, initial-scale=1"" />
  <title>{EscapeHtml(safeTitle)}</title>
  <style>
    body {{
      font-family: -apple-system, BlinkMacSystemFont, ""Segoe UI"", sans-serif;
      max-width: 1000px;
      margin: 40px auto;
      padding: 0 24px 60px 24px;
      color: #222;
      background: #fff;
    }}
    h1 {{
      margin-bottom: 0.4rem;
    }}
    .meta {{
      color: #666;
      margin-bottom: 1rem;
    }}
    pre {{
      background: #f5f5f5;
      padding: 18px;
      border-radius: 8px;
      overflow-x: auto;
      white-space: pre-wrap;
      word-break: break-word;
      font-family: Consolas, Monaco, monospace;
      line-height: 1.6;
    }}
  </style>
</head>
<body>
  <h1>{EscapeHtml(safeTitle)}</h1>
  <div class=""meta"">Language: {safeLang}</div>
  <pre>{safeCode}</pre>
</body>
</html>";
    }

    private string BuildSafeFileName(string baseName, string extension)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = baseName.Trim();

        foreach (var ch in invalid)
        {
            safe = safe.Replace(ch.ToString(), "_");
        }

        safe = safe.Replace(" ", "_");

        if (string.IsNullOrWhiteSpace(safe))
        {
            safe = "document";
        }

        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        return $"{safe}_{timestamp}{extension}";
    }

    private string EscapeHtml(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;");
    }

    private void SetExportStatus(string message)
    {
        if (exportStatusText != null)
        {
            exportStatusText.text = message ?? string.Empty;
        }
    }

    public void CloseSelf()
    {
        if (owner != null)
        {
            owner.RemoveWindow(this);
            return;
        }

        Destroy(gameObject);
    }
}
*/

using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

public class DocumentWindow : ArtifactWindowBase
{
    [Header("UI")]
    [SerializeField]
    private Text titleText;

    [SerializeField]
    private Text metaText;

    [SerializeField]
    private Text bodyText;

    [SerializeField]
    private Button closeButton;

    [SerializeField]
    private Button exportHtmlButton;

    [SerializeField]
    private Button openLastExportButton;

    [SerializeField]
    private Text exportStatusText;

    [SerializeField]
    private ScrollRect scrollRect;

    [SerializeField]
    private RectTransform contentRoot;

    [SerializeField]
    private RectTransform bodyTextRectTransform;

    [SerializeField]
    private LayoutElement bodyTextLayoutElement;

    [Header("Rendering")]
    [SerializeField]
    private bool renderDocumentArtifactAsRichText = true;

    [SerializeField]
    private float bodyTextExtraPadding = 20f;

    [SerializeField]
    private bool scrollToTopOnlyOnFirstSetData = true;

    [Header("Export")]
    [SerializeField]
    private string exportFolderName = "ArtifactExports";

    private bool hasInitializedScrollPosition = false;
    private string lastExportedHtmlPath = string.Empty;

    public ArtifactData ArtifactData => artifactData;

    public override void SetOwner(ArtifactManager manager)
    {
        base.SetOwner(manager);
    }

    public override void SetData(ArtifactData data)
    {
        base.SetData(data);
    }

    private void Awake()
    {
        ForceInnerUIScaleToOne();

        if (closeButton != null)
        {
            closeButton.onClick.AddListener(CloseSelf);
        }

        if (exportHtmlButton != null)
        {
            exportHtmlButton.onClick.AddListener(ExportAsHtml);
        }

        if (openLastExportButton != null)
        {
            openLastExportButton.onClick.AddListener(OpenLastExportedHtml);
        }
    }

    private void OnDestroy()
    {
        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(CloseSelf);
        }

        if (exportHtmlButton != null)
        {
            exportHtmlButton.onClick.RemoveListener(ExportAsHtml);
        }

        if (openLastExportButton != null)
        {
            openLastExportButton.onClick.RemoveListener(OpenLastExportedHtml);
        }
    }

    protected override void RefreshView()
    {
        if (artifactData == null)
        {
            return;
        }

        ForceInnerUIScaleToOne();

        if (titleText != null)
        {
            titleText.text = string.IsNullOrWhiteSpace(artifactData.Title) ? "Untitled" : artifactData.Title;
        }

        if (metaText != null)
        {
            var language = string.IsNullOrWhiteSpace(artifactData.Language) ? "-" : artifactData.Language;
            metaText.text = $"Type: {artifactData.TypeLabel}    Lang: {language}";
        }

        if (bodyText != null)
        {
            bodyText.supportRichText = true;

            if (artifactData.Type == ArtifactData.ArtifactType.Document && renderDocumentArtifactAsRichText)
            {
                bodyText.text = SimpleMarkdownDocumentFormatter.ToUnityRichText(artifactData.Content ?? string.Empty);
            }
            else
            {
                bodyText.text = artifactData.Content ?? string.Empty;
            }
        }

        RefreshLayout();

        if (!scrollToTopOnlyOnFirstSetData || !hasInitializedScrollPosition)
        {
            ScrollToTop();
            hasInitializedScrollPosition = true;
        }

        SetExportStatus(string.Empty);
    }

    private void RefreshLayout()
    {
        Canvas.ForceUpdateCanvases();

        UpdateBodyTextPreferredHeight();

        if (bodyTextRectTransform != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(bodyTextRectTransform);
        }

        if (contentRoot != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(contentRoot);
        }

        Canvas.ForceUpdateCanvases();
    }

    private void UpdateBodyTextPreferredHeight()
    {
        if (bodyText == null || bodyTextLayoutElement == null)
        {
            return;
        }

        float preferredHeight = bodyText.preferredHeight + bodyTextExtraPadding;
        if (preferredHeight < 0f)
        {
            preferredHeight = 0f;
        }

        bodyTextLayoutElement.preferredHeight = preferredHeight;
    }

    private void ScrollToTop()
    {
        if (scrollRect != null)
        {
            Canvas.ForceUpdateCanvases();
            scrollRect.verticalNormalizedPosition = 1f;
        }
    }

    private void ForceInnerUIScaleToOne()
    {
        if (scrollRect != null && scrollRect.transform is RectTransform scrollRectTransform)
        {
            scrollRectTransform.localScale = Vector3.one;
        }

        if (contentRoot != null)
        {
            contentRoot.localScale = Vector3.one;
        }

        if (bodyTextRectTransform != null)
        {
            bodyTextRectTransform.localScale = Vector3.one;
        }
    }

    public void ExportAsHtml()
    {
        if (artifactData == null)
        {
            SetExportStatus("artifact がありません");
            return;
        }

        try
        {
            var exportDirectory = Path.Combine(Application.persistentDataPath, exportFolderName);
            Directory.CreateDirectory(exportDirectory);

            var fileName = BuildSafeFileName(
                string.IsNullOrWhiteSpace(artifactData.Title) ? "document" : artifactData.Title,
                ".html");

            var fullPath = Path.Combine(exportDirectory, fileName);

            string html;

            switch (artifactData.Type)
            {
                case ArtifactData.ArtifactType.Document:
                    html = SimpleMarkdownDocumentFormatter.ToHtmlDocument(artifactData.Title, artifactData.Content ?? string.Empty);
                    break;

                case ArtifactData.ArtifactType.Code:
                    html = BuildCodeHtmlDocument(artifactData.Title, artifactData.Content ?? string.Empty, artifactData.Language);
                    break;

                case ArtifactData.ArtifactType.App:
                    html = string.IsNullOrWhiteSpace(artifactData.Content)
                        ? "<!DOCTYPE html><html><body></body></html>"
                        : artifactData.Content;
                    break;

                default:
                    html = SimpleMarkdownDocumentFormatter.ToHtmlDocument(artifactData.Title, artifactData.Content ?? string.Empty);
                    break;
            }

            File.WriteAllText(fullPath, html, System.Text.Encoding.UTF8);
            lastExportedHtmlPath = fullPath;

            SetExportStatus($"HTMLを書き出しました: {fullPath}");
            Debug.Log($"DocumentWindow: HTML exported => {fullPath}");
        }
        catch (Exception ex)
        {
            SetExportStatus("HTML書き出しに失敗しました");
            Debug.LogError($"DocumentWindow: ExportAsHtml failed.\n{ex.Message}\n{ex.StackTrace}");
        }
    }

    public void OpenLastExportedHtml()
    {
        if (string.IsNullOrWhiteSpace(lastExportedHtmlPath) || !File.Exists(lastExportedHtmlPath))
        {
            SetExportStatus("開けるHTMLがありません");
            return;
        }

        var url = "file:///" + lastExportedHtmlPath.Replace("\\", "/");
        Application.OpenURL(url);
    }

    private string BuildCodeHtmlDocument(string title, string code, string language)
    {
        var safeTitle = string.IsNullOrWhiteSpace(title) ? "Code" : title;
        var safeCode = EscapeHtml(code ?? string.Empty);
        var safeLang = EscapeHtml(string.IsNullOrWhiteSpace(language) ? "-" : language);

        return $@"<!DOCTYPE html>
<html lang=""ja"">
<head>
  <meta charset=""utf-8"" />
  <meta name=""viewport"" content=""width=device-width, initial-scale=1"" />
  <title>{EscapeHtml(safeTitle)}</title>
  <style>
    body {{
      font-family: -apple-system, BlinkMacSystemFont, ""Segoe UI"", sans-serif;
      max-width: 1000px;
      margin: 40px auto;
      padding: 0 24px 60px 24px;
      color: #222;
      background: #fff;
    }}
    h1 {{
      margin-bottom: 0.4rem;
    }}
    .meta {{
      color: #666;
      margin-bottom: 1rem;
    }}
    pre {{
      background: #f5f5f5;
      padding: 18px;
      border-radius: 8px;
      overflow-x: auto;
      white-space: pre-wrap;
      word-break: break-word;
      font-family: Consolas, Monaco, monospace;
      line-height: 1.6;
    }}
  </style>
</head>
<body>
  <h1>{EscapeHtml(safeTitle)}</h1>
  <div class=""meta"">Language: {safeLang}</div>
  <pre>{safeCode}</pre>
</body>
</html>";
    }

    private string BuildSafeFileName(string baseName, string extension)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = (baseName ?? string.Empty).Trim();

        foreach (var ch in invalid)
        {
            safe = safe.Replace(ch.ToString(), "_");
        }

        safe = safe.Replace(" ", "_");

        if (string.IsNullOrWhiteSpace(safe))
        {
            safe = "document";
        }

        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        return $"{safe}_{timestamp}{extension}";
    }

    private string EscapeHtml(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;");
    }

    private void SetExportStatus(string message)
    {
        if (exportStatusText != null)
        {
            exportStatusText.text = message ?? string.Empty;
        }
    }

    public void CloseSelf()
    {
        CloseWindow();
    }
}