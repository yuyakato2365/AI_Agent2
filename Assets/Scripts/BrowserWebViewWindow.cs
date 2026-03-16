/*
using UnityEngine;
using UnityEngine.UI;
using Cysharp.Threading.Tasks;
using Vuplex.WebView;

public class BrowserWebViewWindow : MonoBehaviour
{
    [Header("Vuplex")]
    [SerializeField]
    private CanvasWebViewPrefab canvasWebViewPrefab;

    [Header("UI")]
    [SerializeField]
    private Text titleText;

    [SerializeField]
    private Text currentUrlText;

    [SerializeField]
    private Button closeButton;

    [SerializeField]
    private Button backButton;

    [SerializeField]
    private Button forwardButton;

    [SerializeField]
    private Button reloadButton;

    private bool isInitialized = false;
    private string pendingUrl = null;
    private string currentUrl = string.Empty;
    private MultiWebViewWindowManager owner;

    public string CurrentUrl => currentUrl;

    public void SetOwner(MultiWebViewWindowManager manager)
    {
        owner = manager;
    }

    private async void Start()
    {
        if (closeButton != null) closeButton.onClick.AddListener(CloseSelf);
        if (backButton != null) backButton.onClick.AddListener(GoBack);
        if (forwardButton != null) forwardButton.onClick.AddListener(GoForward);
        if (reloadButton != null) reloadButton.onClick.AddListener(Reload);

        await InitializeAsync();
    }

    private void OnDestroy()
    {
        if (closeButton != null) closeButton.onClick.RemoveListener(CloseSelf);
        if (backButton != null) backButton.onClick.RemoveListener(GoBack);
        if (forwardButton != null) forwardButton.onClick.RemoveListener(GoForward);
        if (reloadButton != null) reloadButton.onClick.RemoveListener(Reload);
    }

    public async UniTask InitializeAsync()
    {
        if (isInitialized)
        {
            return;
        }

        if (canvasWebViewPrefab == null)
        {
            Debug.LogError("BrowserWebViewWindow: CanvasWebViewPrefab is not assigned.");
            return;
        }

        await canvasWebViewPrefab.WaitUntilInitialized();
        isInitialized = true;

        if (!string.IsNullOrWhiteSpace(pendingUrl))
        {
            var url = pendingUrl;
            pendingUrl = null;
            LoadUrl(url);
        }
    }

    public void LoadUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        var normalizedUrl = NormalizeUrl(url);
        currentUrl = normalizedUrl;

        if (titleText != null)
        {
            titleText.text = MakeShortTitle(normalizedUrl);
        }

        if (currentUrlText != null)
        {
            currentUrlText.text = normalizedUrl;
        }

        if (!isInitialized)
        {
            pendingUrl = normalizedUrl;
            return;
        }

        canvasWebViewPrefab.WebView.LoadUrl(normalizedUrl);
    }

    public void GoBack()
    {
        if (!isInitialized || canvasWebViewPrefab == null || canvasWebViewPrefab.WebView == null)
        {
            return;
        }

        canvasWebViewPrefab.WebView.GoBack();
    }

    public void GoForward()
    {
        if (!isInitialized || canvasWebViewPrefab == null || canvasWebViewPrefab.WebView == null)
        {
            return;
        }

        canvasWebViewPrefab.WebView.GoForward();
    }

    public void Reload()
    {
        if (!isInitialized || canvasWebViewPrefab == null || canvasWebViewPrefab.WebView == null)
        {
            return;
        }

        canvasWebViewPrefab.WebView.Reload();
    }

    public void CloseSelf()
    {
        if (owner != null)
        {
            owner.RemoveWindow(this);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private string NormalizeUrl(string url)
    {
        var trimmed = url.Trim();

        if (!trimmed.StartsWith("http://") && !trimmed.StartsWith("https://"))
        {
            trimmed = "https://" + trimmed;
        }

        return trimmed;
    }

    private string MakeShortTitle(string url)
    {
        const int maxLength = 40;
        if (string.IsNullOrEmpty(url))
        {
            return "Browser";
        }

        return url.Length <= maxLength ? url : url.Substring(0, maxLength) + "...";
    }
}
*/

using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Cysharp.Threading.Tasks;
using Vuplex.WebView;

public class BrowserWebViewWindow : MonoBehaviour, IPointerDownHandler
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
    private Text currentUrlText;

    [SerializeField]
    private Button closeButton;

    [SerializeField]
    private Button backButton;

    [SerializeField]
    private Button forwardButton;

    [SerializeField]
    private Button reloadButton;

    private CanvasWebViewPrefab runtimeWebViewPrefab;
    private MultiWebViewWindowManager owner;
    private bool isInitialized = false;
    private string currentUrl = string.Empty;
    private string pendingUrl = null;

    public string CurrentUrl => currentUrl;

    public void SetOwner(MultiWebViewWindowManager manager)
    {
        owner = manager;
    }

    public async UniTask InitializeAsync()
    {
        if (isInitialized)
        {
            return;
        }

        if (webViewPrefabTemplate == null)
        {
            Debug.LogError("BrowserWebViewWindow: webViewPrefabTemplate is not assigned.");
            return;
        }

        if (webViewMount == null)
        {
            Debug.LogError("BrowserWebViewWindow: webViewMount is not assigned.");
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

        isInitialized = true;

        if (!string.IsNullOrWhiteSpace(pendingUrl))
        {
            var url = pendingUrl;
            pendingUrl = null;
            LoadUrl(url);
        }
    }

    private void Awake()
    {
        if (closeButton != null) closeButton.onClick.AddListener(CloseSelf);
        if (backButton != null) backButton.onClick.AddListener(GoBack);
        if (forwardButton != null) forwardButton.onClick.AddListener(GoForward);
        if (reloadButton != null) reloadButton.onClick.AddListener(Reload);
    }

    private void OnDestroy()
    {
        if (closeButton != null) closeButton.onClick.RemoveListener(CloseSelf);
        if (backButton != null) backButton.onClick.RemoveListener(GoBack);
        if (forwardButton != null) forwardButton.onClick.RemoveListener(GoForward);
        if (reloadButton != null) reloadButton.onClick.RemoveListener(Reload);
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        transform.SetAsLastSibling();
    }

    public void LoadUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        var normalizedUrl = NormalizeUrl(url);
        currentUrl = normalizedUrl;

        if (titleText != null)
        {
            titleText.text = MakeShortTitle(normalizedUrl);
        }

        if (currentUrlText != null)
        {
            currentUrlText.text = normalizedUrl;
        }

        if (!isInitialized || runtimeWebViewPrefab == null || runtimeWebViewPrefab.WebView == null)
        {
            pendingUrl = normalizedUrl;
            return;
        }

        runtimeWebViewPrefab.WebView.LoadUrl(normalizedUrl);
    }

    public void GoBack()
    {
        if (!isInitialized || runtimeWebViewPrefab == null || runtimeWebViewPrefab.WebView == null)
        {
            return;
        }

        runtimeWebViewPrefab.WebView.GoBack();
    }

    public void GoForward()
    {
        if (!isInitialized || runtimeWebViewPrefab == null || runtimeWebViewPrefab.WebView == null)
        {
            return;
        }

        runtimeWebViewPrefab.WebView.GoForward();
    }

    public void Reload()
    {
        if (!isInitialized || runtimeWebViewPrefab == null || runtimeWebViewPrefab.WebView == null)
        {
            return;
        }

        runtimeWebViewPrefab.WebView.Reload();
    }

    public void CloseSelf()
    {
        if (owner != null)
        {
            owner.RemoveWindow(this);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private string NormalizeUrl(string url)
    {
        var trimmed = url.Trim();

        if (!trimmed.StartsWith("http://") && !trimmed.StartsWith("https://"))
        {
            trimmed = "https://" + trimmed;
        }

        return trimmed;
    }

    private string MakeShortTitle(string url)
    {
        const int maxLength = 40;
        if (string.IsNullOrEmpty(url))
        {
            return "Browser";
        }

        return url.Length <= maxLength ? url : url.Substring(0, maxLength) + "...";
    }

    private void CopyPrefabSettings(CanvasWebViewPrefab source, CanvasWebViewPrefab destination)
    {
        // 基本的な見た目と操作設定だけコピーする。
        // Native 2D Mode は複数ウィンドウ用途では OFF 推奨。
        destination.Resolution = source.Resolution;
        destination.PixelDensity = source.PixelDensity;
        destination.DragMode = source.DragMode;
        destination.ClickingEnabled = source.ClickingEnabled;
        destination.HoveringEnabled = source.HoveringEnabled;
        destination.ScrollingEnabled = source.ScrollingEnabled;
        destination.ScrollingSensitivity = source.ScrollingSensitivity;
        destination.KeyboardEnabled = source.KeyboardEnabled;
        destination.CursorIconsEnabled = source.CursorIconsEnabled;

        // 複数ウィンドウで独立表示したいので OFF に固定
        destination.Native2DModeEnabled = false;
    }
}