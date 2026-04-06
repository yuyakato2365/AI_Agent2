/*
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using ChatdollKit.Dialog;
using ChatdollKit.LLM;

public class ConversationPersistenceConnector : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private DialogProcessor dialogProcessor;

    [Header("Behavior")]
    [SerializeField] private bool createNewConversationOnStart = true;
    [SerializeField] private string defaultConversationTitle = "新しい会話";
    [SerializeField] private bool debugLog = true;

    private LocalConversationRepository repository;
    private ConversationSessionManager sessionManager;

    private Func<string, Dictionary<string, object>, CancellationToken, UniTask> previousOnRequestRecievedAsync;

    public ConversationSessionManager SessionManager => sessionManager;

    private void Awake()
    {
        if (dialogProcessor == null)
        {
            dialogProcessor = GetComponent<DialogProcessor>();
        }

        if (dialogProcessor == null)
        {
            Debug.LogError("ConversationPersistenceConnector: DialogProcessor が見つかりません。");
            enabled = false;
            return;
        }

        repository = new LocalConversationRepository();
        repository.Initialize();
        sessionManager = new ConversationSessionManager(repository);
    }

    private void Start()
    {
        if (createNewConversationOnStart && sessionManager.CurrentConversation == null)
        {
            var conversation = sessionManager.StartNewConversation(defaultConversationTitle);

            if (debugLog)
            {
                Debug.Log($"ConversationPersistenceConnector: 新規会話を開始しました id={conversation.conversationId}");
            }
        }

        ChainUserMessageCallback();
        dialogProcessor.LLMServiceExtensions.OnStreamingEnd += HandleStreamingEndAsync;

        if (debugLog)
        {
            Debug.Log("ConversationPersistenceConnector: 保存連携を開始しました。");
        }
    }

    private void OnDestroy()
    {
        if (dialogProcessor != null)
        {
            dialogProcessor.LLMServiceExtensions.OnStreamingEnd -= HandleStreamingEndAsync;
        }
    }

    private void ChainUserMessageCallback()
    {
        previousOnRequestRecievedAsync = dialogProcessor.OnRequestRecievedAsync;

        dialogProcessor.OnRequestRecievedAsync = async (text, payloads, token) =>
        {
            if (previousOnRequestRecievedAsync != null)
            {
                await previousOnRequestRecievedAsync(text, payloads, token);
            }

            HandleUserMessage(text);
        };
    }

    private void HandleUserMessage(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        EnsureConversationExists();

        var message = sessionManager.AppendUserMessage(text);

        if (debugLog && message != null)
        {
            Debug.Log($"ConversationPersistenceConnector: user message を保存しました id={message.messageId}");
        }
    }

    private async UniTask HandleStreamingEndAsync(
        string text,
        Dictionary<string, object> payloads,
        ILLMSession llmSession,
        CancellationToken token)
    {
        if (llmSession == null)
        {
            Debug.LogWarning("ConversationPersistenceConnector: llmSession が null です。");
            return;
        }

        EnsureConversationExists();

        var responseText = GetAssistantResponseText(llmSession);

        if (!string.IsNullOrWhiteSpace(responseText))
        {
            var assistantMessage = sessionManager.AppendAssistantMessage(responseText);

            if (debugLog && assistantMessage != null)
            {
                Debug.Log($"ConversationPersistenceConnector: assistant message を保存しました id={assistantMessage.messageId}");
            }

            SaveArtifactsFromResponse(responseText, assistantMessage?.messageId);
        }

        await UniTask.CompletedTask;
    }

    private string GetAssistantResponseText(ILLMSession llmSession)
    {
        if (!string.IsNullOrWhiteSpace(llmSession.CurrentStreamBuffer))
        {
            return llmSession.CurrentStreamBuffer;
        }

        if (!string.IsNullOrWhiteSpace(llmSession.StreamBuffer))
        {
            return llmSession.StreamBuffer;
        }

        return string.Empty;
    }

    private void SaveArtifactsFromResponse(string responseText, string sourceMessageId)
    {
        var artifacts = ArtifactParser.ParseArtifacts(responseText);
        if (artifacts == null || artifacts.Count == 0)
        {
            if (debugLog)
            {
                Debug.Log("ConversationPersistenceConnector: artifact は検出されませんでした。");
            }
            return;
        }

        foreach (var artifact in artifacts)
        {
            var fileName = BuildArtifactFileName(artifact);
            var savedPath = repository.SaveArtifactFile(
                sessionManager.CurrentConversation.conversationId,
                fileName,
                artifact.Content);

            var record = sessionManager.AppendArtifact(
                artifact.Title,
                artifact.Type.ToString(),
                artifact.Language,
                artifact.Content,
                sourceMessageId,
                savedPath);

            if (debugLog && record != null)
            {
                Debug.Log($"ConversationPersistenceConnector: artifact を保存しました id={record.artifactId}, path={savedPath}");
            }
        }
    }

    private string BuildArtifactFileName(ArtifactData artifact)
    {
        var safeTitle = string.IsNullOrWhiteSpace(artifact.Title) ? "artifact" : artifact.Title;

        foreach (var c in Path.GetInvalidFileNameChars())
        {
            safeTitle = safeTitle.Replace(c, '_');
        }

        var extension = GetExtension(artifact);
        return $"{safeTitle}{extension}";
    }

    private string GetExtension(ArtifactData artifact)
    {
        if (artifact == null)
        {
            return ".txt";
        }

        if (artifact.Type == ArtifactData.ArtifactType.App)
        {
            return ".html";
        }

        if (artifact.Type == ArtifactData.ArtifactType.Document)
        {
            return ".md";
        }

        var language = (artifact.Language ?? string.Empty).ToLowerInvariant();

        return language switch
        {
            "csharp" => ".cs",
            "cs" => ".cs",
            "python" => ".py",
            "javascript" => ".js",
            "js" => ".js",
            "typescript" => ".ts",
            "ts" => ".ts",
            "html" => ".html",
            "css" => ".css",
            "json" => ".json",
            "xml" => ".xml",
            "yaml" => ".yml",
            "yml" => ".yml",
            "markdown" => ".md",
            "md" => ".md",
            _ => ".txt"
        };
    }

    private void EnsureConversationExists()
    {
        if (sessionManager.CurrentConversation != null)
        {
            return;
        }

        var conversation = sessionManager.StartNewConversation(defaultConversationTitle);

        if (debugLog)
        {
            Debug.Log($"ConversationPersistenceConnector: 会話が無かったため新規作成しました id={conversation.conversationId}");
        }
    }

    public List<ConversationIndexEntry> ListConversations()
    {
        return repository.ListConversations();
    }

    public ConversationRecord GetCurrentConversation()
    {
        return sessionManager.CurrentConversation;
    }
}
*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using ChatdollKit.Dialog;
using ChatdollKit.LLM;

public class ConversationPersistenceConnector : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private DialogProcessor dialogProcessor;

    [Header("Behavior")]
    [SerializeField] private bool createNewConversationOnStart = false;
    [SerializeField] private string defaultConversationTitle = "新しい会話";
    [SerializeField] private bool debugLog = true;

    private LocalConversationRepository repository;
    private ConversationSessionManager sessionManager;

    private Func<string, Dictionary<string, object>, CancellationToken, UniTask> previousOnRequestRecievedAsync;

    public event Action<ConversationRecord> OnConversationChanged;
    public event Action<MessageRecord> OnMessageAppended;
    public event Action<ArtifactRecord> OnArtifactAppended;

    public ConversationSessionManager SessionManager => sessionManager;

    private void Awake()
    {
        if (dialogProcessor == null)
        {
            dialogProcessor = GetComponent<DialogProcessor>();
        }

        if (dialogProcessor == null)
        {
            Debug.LogError("ConversationPersistenceConnector: DialogProcessor が見つかりません。");
            enabled = false;
            return;
        }

        repository = new LocalConversationRepository();
        repository.Initialize();
        sessionManager = new ConversationSessionManager(repository);
    }

    private void Start()
    {
        if (createNewConversationOnStart && sessionManager.CurrentConversation == null)
        {
            var conversation = sessionManager.StartNewConversation(defaultConversationTitle);
            RaiseConversationChanged(conversation);

            if (debugLog)
            {
                Debug.Log($"ConversationPersistenceConnector: 新規会話を開始しました id={conversation.conversationId}");
            }
        }

        ChainUserMessageCallback();
        dialogProcessor.LLMServiceExtensions.OnStreamingEnd += HandleStreamingEndAsync;

        if (debugLog)
        {
            Debug.Log("ConversationPersistenceConnector: 保存連携を開始しました。");
        }
    }

    private void OnDestroy()
    {
        if (dialogProcessor != null)
        {
            dialogProcessor.LLMServiceExtensions.OnStreamingEnd -= HandleStreamingEndAsync;
        }
    }

    private void ResetLlmContext()
    {
        if (dialogProcessor?.LLMService is ChatdollKit.LLM.ChatGPT.ChatGPTService chatGPTService)
        {
            chatGPTService.ResetConversationContext();

            if (debugLog)
            {
                Debug.Log("ConversationPersistenceConnector: LLM context をリセットしました。");
            }
        }
    }
    public ConversationRecord StartNewConversation(string title = null)
    {
        var conversation = sessionManager.StartNewConversation(string.IsNullOrWhiteSpace(title) ? defaultConversationTitle : title);

        ResetLlmContext();
        RaiseConversationChanged(conversation);

        if (debugLog && conversation != null)
        {
            Debug.Log($"ConversationPersistenceConnector: UI から新規会話を開始しました id={conversation.conversationId}");
        }

        return conversation;
    }

    public ConversationRecord LoadConversation(string conversationId)
    {
        var conversation = sessionManager.LoadConversation(conversationId);

        RestoreLlmContext(conversation);
        RaiseConversationChanged(conversation);

        if (debugLog && conversation != null)
        {
            Debug.Log($"ConversationPersistenceConnector: 会話を読み込みました id={conversation.conversationId}");
        }

        return conversation;
    }

    private void RestoreLlmContext(ConversationRecord conversation)
    {
        if (!(dialogProcessor?.LLMService is ChatdollKit.LLM.ChatGPT.ChatGPTService chatGPTService))
        {
            Debug.LogWarning("ConversationPersistenceConnector: ChatGPTService 系 LLMService が見つからないため context 復元をスキップしました。");
            return;
        }

        chatGPTService.ResetConversationContext();

        if (conversation?.messages != null)
        {
            foreach (var record in conversation.messages)
            {
                chatGPTService.AppendConversationContextMessage(record.role, record.text);
            }
        }

        if (debugLog)
        {
            Debug.Log($"ConversationPersistenceConnector: LLM context を復元しました messages={conversation?.messages?.Count ?? 0}");
        }
    }

    public bool DeleteConversation(string conversationId)
    {
        if (string.IsNullOrWhiteSpace(conversationId))
        {
            Debug.LogError("ConversationPersistenceConnector: DeleteConversation failed because conversationId is null or empty.");
            return false;
        }

        var deletedCurrentConversation = sessionManager.CurrentConversation != null &&
                                         sessionManager.CurrentConversation.conversationId == conversationId;

        repository.DeleteConversation(conversationId);

        if (deletedCurrentConversation)
        {
            sessionManager.ClearCurrentConversation();
            ResetLlmContext();
            RaiseConversationChanged(null);
        }

        if (debugLog)
        {
            Debug.Log($"ConversationPersistenceConnector: 会話を削除しました id={conversationId}");
        }

        return true;
    }

    public List<ConversationIndexEntry> ListConversations()
    {
        return repository.ListConversations();
    }

    public ConversationRecord GetCurrentConversation()
    {
        return sessionManager.CurrentConversation;
    }

    private void ChainUserMessageCallback()
    {
        previousOnRequestRecievedAsync = dialogProcessor.OnRequestRecievedAsync;

        dialogProcessor.OnRequestRecievedAsync = async (text, payloads, token) =>
        {
            if (previousOnRequestRecievedAsync != null)
            {
                await previousOnRequestRecievedAsync(text, payloads, token);
            }

            HandleUserMessage(text);
        };
    }

    private void HandleUserMessage(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (sessionManager.CurrentConversation == null)
        {
            Debug.LogWarning("ConversationPersistenceConnector: 現在の会話が選択されていないため、user message を保存しませんでした。Open か New を先に実行してください。");
            return;
        }

        var message = sessionManager.AppendUserMessage(text);

        if (message != null)
        {
            OnMessageAppended?.Invoke(message);
        }

        if (debugLog && message != null)
        {
            Debug.Log($"ConversationPersistenceConnector: user message を保存しました id={message.messageId}, conversationId={sessionManager.CurrentConversation.conversationId}");
        }
    }

    private async UniTask HandleStreamingEndAsync(
    string text,
    Dictionary<string, object> payloads,
    ILLMSession llmSession,
    CancellationToken token)
    {
        if (llmSession == null)
        {
            Debug.LogWarning("ConversationPersistenceConnector: llmSession が null です。");
            return;
        }

        if (sessionManager.CurrentConversation == null)
        {
            Debug.LogWarning("ConversationPersistenceConnector: 現在の会話が選択されていないため、assistant message を保存しませんでした。");
            await UniTask.CompletedTask;
            return;
        }

        var responseText = GetAssistantResponseText(llmSession);

        if (!string.IsNullOrWhiteSpace(responseText))
        {
            var assistantMessage = sessionManager.AppendAssistantMessage(responseText);

            if (assistantMessage != null)
            {
                OnMessageAppended?.Invoke(assistantMessage);
            }

            if (debugLog && assistantMessage != null)
            {
                Debug.Log($"ConversationPersistenceConnector: assistant message を保存しました id={assistantMessage.messageId}, conversationId={sessionManager.CurrentConversation.conversationId}");
            }

            SaveArtifactsFromResponse(responseText, assistantMessage?.messageId);
        }

        await UniTask.CompletedTask;
    }

    private string GetAssistantResponseText(ILLMSession llmSession)
    {
        if (!string.IsNullOrWhiteSpace(llmSession.CurrentStreamBuffer))
        {
            return llmSession.CurrentStreamBuffer;
        }

        if (!string.IsNullOrWhiteSpace(llmSession.StreamBuffer))
        {
            return llmSession.StreamBuffer;
        }

        return string.Empty;
    }

    private void SaveArtifactsFromResponse(string responseText, string sourceMessageId)
    {
        var artifacts = ArtifactParser.ParseArtifacts(responseText);
        if (artifacts == null || artifacts.Count == 0)
        {
            if (debugLog)
            {
                Debug.Log("ConversationPersistenceConnector: artifact は検出されませんでした。");
            }
            return;
        }

        foreach (var artifact in artifacts)
        {
            var fileName = BuildArtifactFileName(artifact);
            var savedPath = repository.SaveArtifactFile(
                sessionManager.CurrentConversation.conversationId,
                fileName,
                artifact.Content);

            var record = sessionManager.AppendArtifact(
                artifact.Title,
                artifact.Type.ToString(),
                artifact.Language,
                artifact.Content,
                sourceMessageId,
                savedPath);

            if (record != null)
            {
                OnArtifactAppended?.Invoke(record);
            }

            if (debugLog && record != null)
            {
                Debug.Log($"ConversationPersistenceConnector: artifact を保存しました id={record.artifactId}, path={savedPath}");
            }
        }
    }

    private string BuildArtifactFileName(ArtifactData artifact)
    {
        var safeTitle = string.IsNullOrWhiteSpace(artifact.Title) ? "artifact" : artifact.Title;

        foreach (var c in Path.GetInvalidFileNameChars())
        {
            safeTitle = safeTitle.Replace(c, '_');
        }

        var extension = GetExtension(artifact);
        return $"{safeTitle}_{DateTimeOffset.Now:yyyyMMdd_HHmmss_fff}{extension}";
    }

    private string GetExtension(ArtifactData artifact)
    {
        if (artifact == null)
        {
            return ".txt";
        }

        if (artifact.Type == ArtifactData.ArtifactType.App)
        {
            return ".html";
        }

        if (artifact.Type == ArtifactData.ArtifactType.Document)
        {
            return ".md";
        }

        var language = (artifact.Language ?? string.Empty).ToLowerInvariant();

        return language switch
        {
            "csharp" => ".cs",
            "cs" => ".cs",
            "python" => ".py",
            "javascript" => ".js",
            "js" => ".js",
            "typescript" => ".ts",
            "ts" => ".ts",
            "html" => ".html",
            "css" => ".css",
            "json" => ".json",
            "xml" => ".xml",
            "yaml" => ".yml",
            "yml" => ".yml",
            "markdown" => ".md",
            "md" => ".md",
            _ => ".txt"
        };
    }


    private void EnsureConversationExists()
    {
        if (sessionManager.CurrentConversation != null)
        {
            return;
        }

        var conversation = sessionManager.StartNewConversation(defaultConversationTitle);
        RaiseConversationChanged(conversation);

        if (debugLog)
        {
            Debug.Log($"ConversationPersistenceConnector: 会話が存在しなかったため新規作成しました id={conversation.conversationId}");
        }
    }

    private void RaiseConversationChanged(ConversationRecord conversation)
    {
        OnConversationChanged?.Invoke(conversation);
    }
}
