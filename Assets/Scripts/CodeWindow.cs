using System;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

public class CodeWindow : ArtifactWindowBase
{
    [Header("UI References")]
    [SerializeField]
    private Text titleText;

    [SerializeField]
    private Text metaText;

    [SerializeField]
    private Text bodyText;

    [SerializeField]
    private Button closeButton;

    [SerializeField]
    private Button copyButton;

    [SerializeField]
    private Button saveButton;

    [SerializeField]
    private Text statusText;

    [Header("Behavior")]
    [SerializeField]
    private bool normalizeLineEndings = true;

    [SerializeField]
    private bool trimTrailingSpaces = false;

    [SerializeField]
    private bool debugLog = true;

    private string lastSavedPath = string.Empty;

    private void Awake()
    {
        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(OnCloseClicked);
            closeButton.onClick.AddListener(OnCloseClicked);
        }

        if (copyButton != null)
        {
            copyButton.onClick.RemoveListener(OnCopyClicked);
            copyButton.onClick.AddListener(OnCopyClicked);
        }

        if (saveButton != null)
        {
            saveButton.onClick.RemoveListener(OnSaveClicked);
            saveButton.onClick.AddListener(OnSaveClicked);
        }
    }

    protected override void RefreshView()
    {
        if (artifactData == null)
        {
            if (debugLog)
            {
                Debug.LogWarning("CodeWindow: artifactData が null です。");
            }
            return;
        }

        var title = string.IsNullOrWhiteSpace(artifactData.Title) ? "code.txt" : artifactData.Title;
        var language = string.IsNullOrWhiteSpace(artifactData.Language) ? "txt" : artifactData.Language;
        var code = PrepareCodeForDisplay(artifactData.Content ?? string.Empty);

        if (titleText != null)
        {
            titleText.text = title;
        }

        if (metaText != null)
        {
            metaText.text = $"CODE  |  lang={language}";
        }

        if (bodyText != null)
        {
            bodyText.supportRichText = false;
            bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bodyText.verticalOverflow = VerticalWrapMode.Overflow;
            bodyText.text = code;
        }

        SetStatus("コードを表示しました。");

        if (debugLog)
        {
            Debug.Log($"CodeWindow: RefreshView 完了 title={title}, lang={language}, length={code.Length}");
        }
    }

    private string PrepareCodeForDisplay(string source)
    {
        var text = source ?? string.Empty;

        if (normalizeLineEndings)
        {
            text = text.Replace("\r\n", "\n").Replace("\r", "\n");
        }

        if (trimTrailingSpaces)
        {
            var lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                lines[i] = lines[i].TrimEnd();
            }
            text = string.Join("\n", lines);
        }

        return text;
    }

    private void OnCloseClicked()
    {
        CloseWindow();
    }

    private void OnCopyClicked()
    {
        var code = artifactData != null ? artifactData.Content ?? string.Empty : string.Empty;
        GUIUtility.systemCopyBuffer = code;
        SetStatus("コードをクリップボードにコピーしました。");

        if (debugLog)
        {
            Debug.Log("CodeWindow: コードをコピーしました。");
        }
    }

    private void OnSaveClicked()
    {
        try
        {
            var fileName = ResolveFileName();
            var dir = Path.Combine(Application.persistentDataPath, "ArtifactExports", "Code");
            Directory.CreateDirectory(dir);

            var path = Path.Combine(dir, fileName);
            var content = artifactData != null ? artifactData.Content ?? string.Empty : string.Empty;

            File.WriteAllText(path, content, new UTF8Encoding(false));
            lastSavedPath = path;

            SetStatus($"保存しました: {path}");

            if (debugLog)
            {
                Debug.Log($"CodeWindow: 保存完了 path={path}");
            }
        }
        catch (Exception ex)
        {
            SetStatus("保存に失敗しました。");
            Debug.LogError($"CodeWindow: 保存失敗 {ex}");
        }
    }

    private string ResolveFileName()
    {
        if (artifactData == null || string.IsNullOrWhiteSpace(artifactData.Title))
        {
            return "code.txt";
        }

        var raw = artifactData.Title.Trim();
        foreach (var c in Path.GetInvalidFileNameChars())
        {
            raw = raw.Replace(c, '_');
        }

        if (string.IsNullOrWhiteSpace(raw))
        {
            raw = "code.txt";
        }

        return raw;
    }

    private void SetStatus(string message)
    {
        if (statusText != null)
        {
            statusText.text = message;
        }
    }

    public string GetLastSavedPath()
    {
        return lastSavedPath;
    }
}