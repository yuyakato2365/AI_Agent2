/*
 * using System.Collections.Generic;
using UnityEngine;
using ChatdollKit.Dialog;

public class MultiWebViewWindowManager : MonoBehaviour
{
    [Header("References")]
    [SerializeField]
    private AgentActivityLogPresenter activityLogPresenter;

    [SerializeField]
    private BrowserWebViewWindow browserWindowPrefab;

    [SerializeField]
    private Transform windowParent;

    [Header("Layout")]
    [SerializeField]
    private Vector2 windowSpacing = new Vector2(40f, -40f);

    [SerializeField]
    private bool useLocalPositionLayout = true;

    [Header("Behavior")]
    [SerializeField]
    private int maxWindows = 3;

    [SerializeField]
    private bool ignoreConsecutiveDuplicateUrl = true;

    private readonly List<BrowserWebViewWindow> windows = new List<BrowserWebViewWindow>();
    private string lastOpenedUrl = string.Empty;

    private void Start()
    {
        if (activityLogPresenter == null)
        {
            activityLogPresenter = FindFirstObjectByType<AgentActivityLogPresenter>();
        }

        if (activityLogPresenter == null)
        {
            Debug.LogWarning("MultiWebViewWindowManager: AgentActivityLogPresenter not found.");
            return;
        }

        activityLogPresenter.OnUrlLogged += HandleUrlLogged;
    }

    private void OnDestroy()
    {
        if (activityLogPresenter != null)
        {
            activityLogPresenter.OnUrlLogged -= HandleUrlLogged;
        }
    }

    private void HandleUrlLogged(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        if (ignoreConsecutiveDuplicateUrl && url == lastOpenedUrl)
        {
            return;
        }

        lastOpenedUrl = url;
        CreateWindow(url);
    }

    private void CreateWindow(string url)
    {
        if (browserWindowPrefab == null)
        {
            Debug.LogError("MultiWebViewWindowManager: browserWindowPrefab is not assigned.");
            return;
        }

        var parent = windowParent != null ? windowParent : transform;
        var window = Instantiate(browserWindowPrefab, parent);
        window.SetOwner(this);
        window.LoadUrl(url);

        windows.Add(window);
        RelayoutWindows();

        if (maxWindows > 0 && windows.Count > maxWindows)
        {
            RemoveWindow(windows[0]);
        }
    }

    public void RemoveWindow(BrowserWebViewWindow window)
    {
        if (window == null)
        {
            return;
        }

        windows.Remove(window);

        if (window != null)
        {
            Destroy(window.gameObject);
        }

        RelayoutWindows();
    }

    private void RelayoutWindows()
    {
        for (int i = 0; i < windows.Count; i++)
        {
            var window = windows[i];
            if (window == null)
            {
                continue;
            }

            var rectTransform = window.transform as RectTransform;
            if (rectTransform != null && useLocalPositionLayout)
            {
                rectTransform.anchoredPosition = new Vector2(
                    i * windowSpacing.x,
                    i * windowSpacing.y
                );
            }
            else if (useLocalPositionLayout)
            {
                window.transform.localPosition = new Vector3(
                    i * windowSpacing.x,
                    i * windowSpacing.y,
                    0f
                );
            }
        }
    }

    public void ClearAllWindows()
    {
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            if (windows[i] != null)
            {
                Destroy(windows[i].gameObject);
            }
        }

        windows.Clear();
        lastOpenedUrl = string.Empty;
    }
}
*/

/*
using System.Collections.Generic;
using UnityEngine;
using Cysharp.Threading.Tasks;
using ChatdollKit.Dialog;

public class MultiWebViewWindowManager : MonoBehaviour
{
    [Header("References")]
    [SerializeField]
    private AgentActivityLogPresenter activityLogPresenter;

    [SerializeField]
    private BrowserWebViewWindow browserWindowPrefab;

    [SerializeField]
    private Transform windowParent;

    [Header("Layout")]
    [SerializeField]
    private Vector2 windowSpacing = new Vector2(120f, -80f);

    [SerializeField]
    private bool useAnchoredPosition = true;

    [Header("Behavior")]
    [SerializeField]
    private int maxWindows = 3;

    [SerializeField]
    private bool ignoreConsecutiveDuplicateUrl = true;

    private readonly List<BrowserWebViewWindow> windows = new List<BrowserWebViewWindow>();
    private string lastOpenedUrl = string.Empty;

    private void Start()
    {
        if (activityLogPresenter == null)
        {
            activityLogPresenter = FindFirstObjectByType<AgentActivityLogPresenter>();
        }

        if (activityLogPresenter == null)
        {
            Debug.LogWarning("MultiWebViewWindowManager: AgentActivityLogPresenter not found.");
            return;
        }

        activityLogPresenter.OnUrlLogged += HandleUrlLogged;
    }

    private void OnDestroy()
    {
        if (activityLogPresenter != null)
        {
            activityLogPresenter.OnUrlLogged -= HandleUrlLogged;
        }
    }

    private void HandleUrlLogged(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        if (ignoreConsecutiveDuplicateUrl && url == lastOpenedUrl)
        {
            return;
        }

        lastOpenedUrl = url;
        CreateWindowAsync(url).Forget();
    }

    private async UniTaskVoid CreateWindowAsync(string url)
    {
        if (browserWindowPrefab == null)
        {
            Debug.LogError("MultiWebViewWindowManager: browserWindowPrefab is not assigned.");
            return;
        }

        var parent = windowParent != null ? windowParent : transform;
        var window = Instantiate(browserWindowPrefab, parent, false);
        window.transform.SetAsLastSibling();
        window.SetOwner(this);

        windows.Add(window);
        RelayoutWindows();

        await window.InitializeAsync();
        window.LoadUrl(url);

        if (maxWindows > 0 && windows.Count > maxWindows)
        {
            RemoveWindow(windows[0]);
        }
    }

    public void RemoveWindow(BrowserWebViewWindow window)
    {
        if (window == null)
        {
            return;
        }

        windows.Remove(window);
        Destroy(window.gameObject);
        RelayoutWindows();
    }

    public void ClearAllWindows()
    {
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            if (windows[i] != null)
            {
                Destroy(windows[i].gameObject);
            }
        }

        windows.Clear();
        lastOpenedUrl = string.Empty;
    }

    private void RelayoutWindows()
    {
        for (int i = 0; i < windows.Count; i++)
        {
            var window = windows[i];
            if (window == null)
            {
                continue;
            }

            var rectTransform = window.transform as RectTransform;
            if (rectTransform != null && useAnchoredPosition)
            {
                rectTransform.anchoredPosition = new Vector2(
                    i * windowSpacing.x,
                    i * windowSpacing.y
                );
            }
            else
            {
                window.transform.localPosition = new Vector3(
                    i * windowSpacing.x,
                    i * windowSpacing.y,
                    0f
                );
            }
        }
    }
}
*/


using System.Collections.Generic;
using UnityEngine;
using Cysharp.Threading.Tasks;
using ChatdollKit.Dialog;

public class MultiWebViewWindowManager : MonoBehaviour
{
    [Header("References")]
    [SerializeField]
    private AgentActivityLogPresenter activityLogPresenter;

    [SerializeField]
    private BrowserWebViewWindow browserWindowPrefab;

    [SerializeField]
    private Transform windowParent;

    [Header("Initial Placement")]
    [SerializeField]
    private Vector2 windowSpacing = new Vector2(120f, -80f);

    [SerializeField]
    private bool useAnchoredPosition = true;

    [SerializeField]
    private Vector2 startAnchoredPosition = Vector2.zero;

    [SerializeField]
    private Vector3 startLocalPosition = Vector3.zero;

    [Header("Behavior")]
    [SerializeField]
    private int maxWindows = 3;

    [SerializeField]
    private bool ignoreConsecutiveDuplicateUrl = true;

    [SerializeField]
    private bool bringNewWindowToFront = true;

    [SerializeField]
    private bool useObservationHub = true;

    private readonly List<BrowserWebViewWindow> windows = new List<BrowserWebViewWindow>();
    private string lastOpenedUrl = string.Empty;
    private int createdWindowCount = 0;

    private void Start()
    {
        if (useObservationHub)
        {
            ObservationHub.GlobalObservationPublished += HandleObservationPublished;
            return;
        }

        if (activityLogPresenter == null)
        {
            activityLogPresenter = FindFirstObjectByType<AgentActivityLogPresenter>();
        }

        if (activityLogPresenter == null)
        {
            Debug.LogWarning("MultiWebViewWindowManager: AgentActivityLogPresenter not found.");
            return;
        }

        activityLogPresenter.OnUrlLogged += HandleUrlLogged;
    }

    private void OnDestroy()
    {
        ObservationHub.GlobalObservationPublished -= HandleObservationPublished;

        if (activityLogPresenter != null)
        {
            activityLogPresenter.OnUrlLogged -= HandleUrlLogged;
        }
    }

    private void HandleObservationPublished(ObservationEvent observation)
    {
        if (observation == null || observation.Kind != ObservationEvent.EventKind.PageOpened)
        {
            return;
        }

        var url = !string.IsNullOrWhiteSpace(observation.Url)
            ? observation.Url
            : observation.Detail;

        HandleUrlLogged(url);
    }

    private void HandleUrlLogged(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        if (ignoreConsecutiveDuplicateUrl && url == lastOpenedUrl)
        {
            return;
        }

        lastOpenedUrl = url;
        CreateWindowAsync(url).Forget();
    }

    private async UniTaskVoid CreateWindowAsync(string url)
    {
        if (browserWindowPrefab == null)
        {
            Debug.LogError("MultiWebViewWindowManager: browserWindowPrefab is not assigned.");
            return;
        }

        var parent = windowParent != null ? windowParent : transform;
        var window = Instantiate(browserWindowPrefab, parent, false);

        if (bringNewWindowToFront)
        {
            window.transform.SetAsLastSibling();
        }

        window.SetOwner(this);

        ApplyInitialPlacement(window, createdWindowCount);
        createdWindowCount++;

        windows.Add(window);

        await window.InitializeAsync();
        window.LoadUrl(url);

        if (maxWindows > 0 && windows.Count > maxWindows)
        {
            RemoveOldestWindow();
        }
    }

    public void RemoveWindow(BrowserWebViewWindow window)
    {
        if (window == null)
        {
            return;
        }

        windows.Remove(window);
        Destroy(window.gameObject);
    }

    public void RemoveOldestWindow()
    {
        CleanupNullWindows();

        if (windows.Count == 0)
        {
            return;
        }

        var oldest = windows[0];
        windows.RemoveAt(0);

        if (oldest != null)
        {
            Destroy(oldest.gameObject);
        }
    }

    public void ClearAllWindows()
    {
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            if (windows[i] != null)
            {
                Destroy(windows[i].gameObject);
            }
        }

        windows.Clear();
        lastOpenedUrl = string.Empty;
        createdWindowCount = 0;
    }

    public void BringWindowToFront(BrowserWebViewWindow window)
    {
        if (window == null)
        {
            return;
        }

        window.transform.SetAsLastSibling();
    }

    public IReadOnlyList<BrowserWebViewWindow> GetWindows()
    {
        CleanupNullWindows();
        return windows;
    }

    private void ApplyInitialPlacement(BrowserWebViewWindow window, int index)
    {
        if (window == null)
        {
            return;
        }

        var rectTransform = window.transform as RectTransform;

        if (rectTransform != null && useAnchoredPosition)
        {
            rectTransform.anchoredPosition = startAnchoredPosition + new Vector2(
                index * windowSpacing.x,
                index * windowSpacing.y
            );
        }
        else
        {
            window.transform.localPosition = startLocalPosition + new Vector3(
                index * windowSpacing.x,
                index * windowSpacing.y,
                0f
            );
        }
    }

    private void CleanupNullWindows()
    {
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            if (windows[i] == null)
            {
                windows.RemoveAt(i);
            }
        }
    }
}
