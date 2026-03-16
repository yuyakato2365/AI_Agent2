using System.Collections.Generic;
using UnityEngine;

public class ArtifactManager : MonoBehaviour
{
    [Header("Prefabs")]
    [SerializeField]
    private ArtifactWindowBase documentWindowPrefab;

    [SerializeField]
    private ArtifactWindowBase codeWindowPrefab;

    [SerializeField]
    private ArtifactWindowBase appWindowPrefab;

    [Header("Hierarchy")]
    [SerializeField]
    private Transform windowParent;

    [Header("Placement")]
    [SerializeField]
    private Vector2 initialOffset = new Vector2(520f, -40f);

    [SerializeField]
    private Vector2 windowSpacing = new Vector2(40f, -40f);

    [SerializeField]
    private bool useAnchoredPosition = true;

    [Header("Behavior")]
    [SerializeField]
    private bool clearPreviousWindowsOnNewResponse = true;

    [SerializeField]
    private bool ignoreDuplicateArtifactId = true;

    [SerializeField]
    private bool debugLog = true;

    private readonly List<ArtifactWindowBase> windows = new List<ArtifactWindowBase>();
    private readonly HashSet<string> shownArtifactIds = new HashSet<string>();

    public void CreateArtifactsFromResponse(string responseText)
    {
        if (debugLog)
        {
            Debug.Log($"ArtifactManager: CreateArtifactsFromResponse() 開始\n{responseText}");
        }

        if (string.IsNullOrWhiteSpace(responseText))
        {
            if (debugLog)
            {
                Debug.LogWarning("ArtifactManager: responseText が空です。");
            }
            return;
        }

        var artifacts = ArtifactParser.ParseArtifacts(responseText);

        if (debugLog)
        {
            Debug.Log($"ArtifactManager: 抽出された artifact 数 = {artifacts.Count}");
        }

        if (artifacts.Count == 0)
        {
            Debug.LogWarning("ArtifactManager: artifact が 0 件です。パーサの入力や書式を確認してください。");
            return;
        }

        if (clearPreviousWindowsOnNewResponse)
        {
            ClearAllWindows();
        }

        foreach (var artifact in artifacts)
        {
            if (debugLog)
            {
                Debug.Log($"ArtifactManager: artifact生成開始 id={artifact.Id}, type={artifact.Type}, title={artifact.Title}, lang={artifact.Language}");
            }

            if (ignoreDuplicateArtifactId &&
                !string.IsNullOrWhiteSpace(artifact.Id) &&
                shownArtifactIds.Contains(artifact.Id))
            {
                if (debugLog)
                {
                    Debug.LogWarning($"ArtifactManager: 重複 artifact をスキップ id={artifact.Id}");
                }
                continue;
            }

            CreateWindow(artifact);

            if (!string.IsNullOrWhiteSpace(artifact.Id))
            {
                shownArtifactIds.Add(artifact.Id);
            }
        }
    }

    public void RemoveWindow(ArtifactWindowBase window)
    {
        if (window == null)
        {
            return;
        }

        windows.Remove(window);
        Destroy(window.gameObject);

        if (debugLog)
        {
            Debug.Log("ArtifactManager: window を削除しました。");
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
        shownArtifactIds.Clear();

        if (debugLog)
        {
            Debug.Log("ArtifactManager: 既存 window を全削除しました。");
        }
    }

    private void CreateWindow(ArtifactData artifact)
    {
        var prefab = ResolvePrefab(artifact.Type);
        if (prefab == null)
        {
            Debug.LogError("ArtifactManager: 対応する Window prefab が未設定です。");
            return;
        }

        var parent = windowParent != null ? windowParent : transform;
        var window = Instantiate(prefab, parent, false);
        window.transform.SetAsLastSibling();
        window.SetOwner(this);
        window.SetData(artifact);

        ApplyInitialPosition(window, windows.Count);

        windows.Add(window);

        if (debugLog)
        {
            var rt = window.transform as RectTransform;
            var pos = rt != null ? rt.anchoredPosition.ToString() : window.transform.localPosition.ToString();
            Debug.Log($"ArtifactManager: window 生成完了 name={window.name}, parent={parent.name}, pos={pos}");
        }
    }

    private ArtifactWindowBase ResolvePrefab(ArtifactData.ArtifactType type)
    {
        switch (type)
        {
            case ArtifactData.ArtifactType.Document:
                return documentWindowPrefab;

            case ArtifactData.ArtifactType.Code:
                if (codeWindowPrefab != null)
                {
                    return codeWindowPrefab;
                }
                return documentWindowPrefab;

            case ArtifactData.ArtifactType.App:
                if (appWindowPrefab != null)
                {
                    return appWindowPrefab;
                }
                return documentWindowPrefab;

            default:
                return documentWindowPrefab;
        }
    }

    private void ApplyInitialPosition(ArtifactWindowBase window, int index)
    {
        var rectTransform = window.transform as RectTransform;
        var pos = new Vector2(
            initialOffset.x + windowSpacing.x * index,
            initialOffset.y + windowSpacing.y * index
        );

        if (rectTransform != null && useAnchoredPosition)
        {
            rectTransform.anchoredPosition = pos;
        }
        else
        {
            window.transform.localPosition = new Vector3(pos.x, pos.y, 0f);
        }
    }
}