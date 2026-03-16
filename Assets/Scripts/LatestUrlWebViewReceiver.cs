using UnityEngine;
using UnityEngine.UI;
using Cysharp.Threading.Tasks;
using Vuplex.WebView;
using ChatdollKit.Dialog;

public class LatestUrlWebViewReceiver : MonoBehaviour
{
    [Header("References")]
    [SerializeField]
    private AgentActivityLogPresenter activityLogPresenter;

    [SerializeField]
    private CanvasWebViewPrefab canvasWebViewPrefab;

    [SerializeField]
    private Text currentUrlText;

    [SerializeField]
    private Button backButton;

    [SerializeField]
    private Button forwardButton;

    [SerializeField]
    private Button reloadButton;

    [Header("Options")]
    [SerializeField]
    private string initialUrl = "";

    private bool isInitialized = false;
    private string pendingUrl = null;

    private async void Start()
    {
        if (activityLogPresenter == null)
        {
            activityLogPresenter = FindFirstObjectByType<AgentActivityLogPresenter>();
        }

        if (activityLogPresenter != null)
        {
            activityLogPresenter.OnUrlLogged += HandleLoggedUrl;
        }

        if (backButton != null) backButton.onClick.AddListener(GoBack);
        if (forwardButton != null) forwardButton.onClick.AddListener(GoForward);
        if (reloadButton != null) reloadButton.onClick.AddListener(Reload);

        await InitializeAsync();
    }

    private void OnDestroy()
    {
        if (activityLogPresenter != null)
        {
            activityLogPresenter.OnUrlLogged -= HandleLoggedUrl;
        }

        if (backButton != null) backButton.onClick.RemoveListener(GoBack);
        if (forwardButton != null) forwardButton.onClick.RemoveListener(GoForward);
        if (reloadButton != null) reloadButton.onClick.RemoveListener(Reload);
    }

    private async UniTask InitializeAsync()
    {
        if (isInitialized)
        {
            return;
        }

        if (canvasWebViewPrefab == null)
        {
            Debug.LogError("LatestUrlWebViewReceiver: CanvasWebViewPrefab is not assigned.");
            return;
        }

        await canvasWebViewPrefab.WaitUntilInitialized();
        isInitialized = true;

        if (!string.IsNullOrWhiteSpace(initialUrl))
        {
            LoadUrl(initialUrl);
        }

        if (!string.IsNullOrWhiteSpace(pendingUrl))
        {
            var url = pendingUrl;
            pendingUrl = null;
            LoadUrl(url);
        }
    }

    private void HandleLoggedUrl(string url)
    {
        LoadUrl(url);
    }

    public void LoadUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        var normalizedUrl = NormalizeUrl(url);

        if (!isInitialized)
        {
            pendingUrl = normalizedUrl;
            return;
        }

        if (currentUrlText != null)
        {
            currentUrlText.text = normalizedUrl;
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

    private string NormalizeUrl(string url)
    {
        var trimmed = url.Trim();

        if (!trimmed.StartsWith("http://") && !trimmed.StartsWith("https://"))
        {
            trimmed = "https://" + trimmed;
        }

        return trimmed;
    }
}