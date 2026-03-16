using System;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Cysharp.Threading.Tasks;
using Vuplex.WebView;

public class AppWindow : ArtifactWindowBase, IPointerDownHandler
{
    [Header("Vuplex")]
    [SerializeField]
    private CanvasWebViewPrefab webViewPrefabTemplate;

    [SerializeField]
    private RectTransform webViewMount;

    [Header("UI")]
    [SerializeField]
    private Text titleText;

    [SerializeField]
    private Text metaText;

    [SerializeField]
    private Text sourceBodyText;

    [SerializeField]
    private Button closeButton;

    [SerializeField]
    private Button saveHtmlButton;

    [SerializeField]
    private Button previewButton;

    [SerializeField]
    private Button openExternalButton;

    [SerializeField]
    private Text statusText;

    [SerializeField]
    private ScrollRect sourceScrollRect;

    [SerializeField]
    private RectTransform sourceContentRoot;

    [SerializeField]
    private RectTransform sourceBodyTextRectTransform;

    [SerializeField]
    private LayoutElement sourceBodyTextLayoutElement;

    [Header("Behavior")]
    [SerializeField]
    private float sourceTextExtraPadding = 20f;

    [SerializeField]
    private bool scrollSourceToTopOnSetData = true;

    [SerializeField]
    private bool autoPreviewAfterSetData = true;

    [SerializeField]
    private string exportFolderName = "ArtifactExports";

    [SerializeField]
    private bool debugLog = true;

    private CanvasWebViewPrefab runtimeWebViewPrefab;
    private bool isWebViewInitialized = false;
    private bool hasInitializedScrollPosition = false;
    private string lastSavedHtmlPath = string.Empty;
    private string pendingPreviewUrl = null;

    private void Awake()
    {
        ForceInnerUIScaleToOne();

        if (closeButton != null)
        {
            closeButton.onClick.AddListener(CloseSelf);
        }

        if (saveHtmlButton != null)
        {
            saveHtmlButton.onClick.AddListener(SaveHtml);
        }

        if (previewButton != null)
        {
            previewButton.onClick.AddListener(PreviewSavedHtml);
        }

        if (openExternalButton != null)
        {
            openExternalButton.onClick.AddListener(OpenExternally);
        }
    }

    private async void Start()
    {
        await InitializeWebViewAsync();
    }

    private void OnDestroy()
    {
        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(CloseSelf);
        }

        if (saveHtmlButton != null)
        {
            saveHtmlButton.onClick.RemoveListener(SaveHtml);
        }

        if (previewButton != null)
        {
            previewButton.onClick.RemoveListener(PreviewSavedHtml);
        }

        if (openExternalButton != null)
        {
            openExternalButton.onClick.RemoveListener(OpenExternally);
        }
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        transform.SetAsLastSibling();
    }

    protected override void RefreshView()
    {
        if (artifactData == null)
        {
            return;
        }

        ForceInnerUIScaleToOne();

        var title = string.IsNullOrWhiteSpace(artifactData.Title) ? "index.html" : artifactData.Title;
        var language = string.IsNullOrWhiteSpace(artifactData.Language) ? "html" : artifactData.Language;
        var html = artifactData.Content ?? string.Empty;

        if (titleText != null)
        {
            titleText.text = title;
        }

        if (metaText != null)
        {
            metaText.text = $"APP  |  lang={language}";
        }

        if (sourceBodyText != null)
        {
            sourceBodyText.supportRichText = false;
            sourceBodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            sourceBodyText.verticalOverflow = VerticalWrapMode.Overflow;
            sourceBodyText.text = html;
        }

        RefreshLayout();

        if (scrollSourceToTopOnSetData && !hasInitializedScrollPosition)
        {
            ScrollSourceToTop();
            hasInitializedScrollPosition = true;
        }

        SetStatus("アプリHTMLを表示しました。");

        if (autoPreviewAfterSetData)
        {
            SaveHtml();
            PreviewSavedHtml();
        }

        if (debugLog)
        {
            Debug.Log($"AppWindow: RefreshView 完了 title={title}, lang={language}, length={html.Length}");
        }
    }

    private async UniTask InitializeWebViewAsync()
    {
        if (isWebViewInitialized)
        {
            return;
        }

        if (webViewPrefabTemplate == null)
        {
            Debug.LogError("AppWindow: webViewPrefabTemplate is not assigned.");
            return;
        }

        if (webViewMount == null)
        {
            Debug.LogError("AppWindow: webViewMount is not assigned.");
            return;
        }

        runtimeWebViewPrefab = CanvasWebViewPrefab.Instantiate();
        runtimeWebViewPrefab.transform.SetParent(webViewMount, false);

        var runtimeRect = runtimeWebViewPrefab.transform as RectTransform;
        if (runtimeRect != null)
        {
            runtimeRect.anchorMin = Vector2.zero;
            runtimeRect.anchorMax = Vector2.one;
            runtimeRect.offsetMin = Vector2.zero;
            runtimeRect.offsetMax = Vector2.zero;
            runtimeRect.localScale = Vector3.one;
            runtimeRect.localRotation = Quaternion.identity;
        }

        CopyPrefabSettings(webViewPrefabTemplate, runtimeWebViewPrefab);

        await runtimeWebViewPrefab.WaitUntilInitialized();
        isWebViewInitialized = true;

        if (!string.IsNullOrWhiteSpace(pendingPreviewUrl))
        {
            var url = pendingPreviewUrl;
            pendingPreviewUrl = null;
            LoadPreviewUrl(url);
        }

        if (debugLog)
        {
            Debug.Log("AppWindow: WebView 初期化完了。");
        }
    }

    public void SaveHtml()
    {
        if (artifactData == null)
        {
            SetStatus("保存する artifact がありません。");
            return;
        }

        try
        {
            var directory = Path.Combine(Application.persistentDataPath, exportFolderName, "Apps");
            Directory.CreateDirectory(directory);

            var fileName = ResolveHtmlFileName();
            var fullPath = Path.Combine(directory, fileName);
            var html = NormalizeHtmlDocument(artifactData.Content ?? string.Empty, artifactData.Title);

            File.WriteAllText(fullPath, html, new UTF8Encoding(false));
            lastSavedHtmlPath = fullPath;

            SetStatus($"HTML を保存しました: {fullPath}");

            if (debugLog)
            {
                Debug.Log($"AppWindow: HTML保存完了 path={fullPath}");
            }
        }
        catch (Exception ex)
        {
            SetStatus("HTML の保存に失敗しました。");
            Debug.LogError($"AppWindow: SaveHtml failed.\n{ex}");
        }
    }

    public void PreviewSavedHtml()
    {
        if (string.IsNullOrWhiteSpace(lastSavedHtmlPath) || !File.Exists(lastSavedHtmlPath))
        {
            SaveHtml();
        }

        if (string.IsNullOrWhiteSpace(lastSavedHtmlPath) || !File.Exists(lastSavedHtmlPath))
        {
            SetStatus("プレビューするHTMLがありません。");
            return;
        }

        var url = "file:///" + lastSavedHtmlPath.Replace("\\", "/");
        LoadPreviewUrl(url);
    }

    public void OpenExternally()
    {
        if (string.IsNullOrWhiteSpace(lastSavedHtmlPath) || !File.Exists(lastSavedHtmlPath))
        {
            SaveHtml();
        }

        if (string.IsNullOrWhiteSpace(lastSavedHtmlPath) || !File.Exists(lastSavedHtmlPath))
        {
            SetStatus("外部で開くHTMLがありません。");
            return;
        }

        var url = "file:///" + lastSavedHtmlPath.Replace("\\", "/");
        Application.OpenURL(url);
        SetStatus("外部ブラウザで開きました。");
    }

    private void LoadPreviewUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        if (!isWebViewInitialized || runtimeWebViewPrefab == null || runtimeWebViewPrefab.WebView == null)
        {
            pendingPreviewUrl = url;
            return;
        }

        runtimeWebViewPrefab.WebView.LoadUrl(url);
        SetStatus("アプリをプレビュー中です。");

        if (debugLog)
        {
            Debug.Log($"AppWindow: Preview URL loaded => {url}");
        }
    }

    private string ResolveHtmlFileName()
    {
        var raw = string.IsNullOrWhiteSpace(artifactData?.Title) ? "index.html" : artifactData.Title.Trim();

        foreach (var c in Path.GetInvalidFileNameChars())
        {
            raw = raw.Replace(c, '_');
        }

        if (!raw.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        {
            raw += ".html";
        }

        if (string.IsNullOrWhiteSpace(raw))
        {
            raw = "index.html";
        }

        return raw;
    }

    private string NormalizeHtmlDocument(string html, string title)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return BuildFallbackHtmlDocument(title);
        }

        var trimmed = html.TrimStart();

        if (trimmed.StartsWith("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("<html", StringComparison.OrdinalIgnoreCase))
        {
            return html;
        }

        return BuildWrappedHtmlDocument(title, html);
    }

    private string BuildFallbackHtmlDocument(string title)
    {
        var safeTitle = EscapeHtml(string.IsNullOrWhiteSpace(title) ? "App" : title);

        return $@"<!DOCTYPE html>
<html lang=""ja"">
<head>
  <meta charset=""utf-8"" />
  <meta name=""viewport"" content=""width=device-width, initial-scale=1"" />
  <title>{safeTitle}</title>
</head>
<body>
  <h1>{safeTitle}</h1>
</body>
</html>";
    }

    private string BuildWrappedHtmlDocument(string title, string bodyContent)
    {
        var safeTitle = EscapeHtml(string.IsNullOrWhiteSpace(title) ? "App" : title);

        return $@"<!DOCTYPE html>
<html lang=""ja"">
<head>
  <meta charset=""utf-8"" />
  <meta name=""viewport"" content=""width=device-width, initial-scale=1"" />
  <title>{safeTitle}</title>
</head>
<body>
{bodyContent}
</body>
</html>";
    }

    private void RefreshLayout()
    {
        Canvas.ForceUpdateCanvases();

        UpdateSourceTextPreferredHeight();

        if (sourceBodyTextRectTransform != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(sourceBodyTextRectTransform);
        }

        if (sourceContentRoot != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(sourceContentRoot);
        }

        Canvas.ForceUpdateCanvases();
    }

    private void UpdateSourceTextPreferredHeight()
    {
        if (sourceBodyText == null || sourceBodyTextLayoutElement == null)
        {
            return;
        }

        float preferredHeight = sourceBodyText.preferredHeight + sourceTextExtraPadding;
        if (preferredHeight < 0f)
        {
            preferredHeight = 0f;
        }

        sourceBodyTextLayoutElement.preferredHeight = preferredHeight;
    }

    private void ScrollSourceToTop()
    {
        if (sourceScrollRect != null)
        {
            Canvas.ForceUpdateCanvases();
            sourceScrollRect.verticalNormalizedPosition = 1f;
        }
    }

    private void ForceInnerUIScaleToOne()
    {
        if (sourceScrollRect != null && sourceScrollRect.transform is RectTransform scrollRectTransform)
        {
            scrollRectTransform.localScale = Vector3.one;
        }

        if (sourceContentRoot != null)
        {
            sourceContentRoot.localScale = Vector3.one;
        }

        if (sourceBodyTextRectTransform != null)
        {
            sourceBodyTextRectTransform.localScale = Vector3.one;
        }

        if (webViewMount != null)
        {
            webViewMount.localScale = Vector3.one;
        }
    }

    private void CopyPrefabSettings(CanvasWebViewPrefab source, CanvasWebViewPrefab destination)
    {
        destination.Resolution = source.Resolution;
        destination.PixelDensity = source.PixelDensity;
        destination.DragMode = source.DragMode;
        destination.ClickingEnabled = source.ClickingEnabled;
        destination.HoveringEnabled = source.HoveringEnabled;
        destination.ScrollingEnabled = source.ScrollingEnabled;
        destination.ScrollingSensitivity = source.ScrollingSensitivity;
        destination.KeyboardEnabled = source.KeyboardEnabled;
        destination.CursorIconsEnabled = source.CursorIconsEnabled;
        destination.Native2DModeEnabled = false;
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

    private void SetStatus(string message)
    {
        if (statusText != null)
        {
            statusText.text = message ?? string.Empty;
        }
    }

    public void CloseSelf()
    {
        CloseWindow();
    }

    public string GetLastSavedHtmlPath()
    {
        return lastSavedHtmlPath;
    }
}