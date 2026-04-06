/*
using System;
using System.Collections.Generic;
using UnityEngine;

public class ConversationSessionManager
{
    private readonly LocalConversationRepository repository;

    public ConversationRecord CurrentConversation { get; private set; }

    public ConversationSessionManager(LocalConversationRepository repository)
    {
        this.repository = repository;

        if (this.repository == null)
        {
            Debug.LogError("ConversationSessionManager: repository is null.");
        }
    }

    public ConversationRecord StartNewConversation(string title = "新しい会話")
    {
        CurrentConversation = repository.CreateConversation(title);
        return CurrentConversation;
    }

    public ConversationRecord LoadConversation(string conversationId)
    {
        CurrentConversation = repository.LoadConversation(conversationId);

        if (CurrentConversation == null)
        {
            Debug.LogWarning($"ConversationSessionManager: failed to load conversation. id={conversationId}");
        }

        return CurrentConversation;
    }

    public void SaveCurrentConversation()
    {
        if (CurrentConversation == null)
        {
            Debug.LogWarning("SaveCurrentConversation skipped: CurrentConversation is null.");
            return;
        }

        CurrentConversation.updatedAt = DateTimeOffset.Now.ToString("o");
        repository.SaveConversation(CurrentConversation);
    }

    public MessageRecord AppendUserMessage(string text)
    {
        return AppendMessage("user", text);
    }

    public MessageRecord AppendAssistantMessage(string text)
    {
        return AppendMessage("assistant", text);
    }

    public MessageRecord AppendSystemMessage(string text)
    {
        return AppendMessage("system", text);
    }

    public ArtifactRecord AppendArtifact(
        string title,
        string type,
        string language,
        string content,
        string sourceMessageId = null,
        string savedFilePath = null)
    {
        if (CurrentConversation == null)
        {
            Debug.LogError("AppendArtifact failed: CurrentConversation is null.");
            return null;
        }

        var now = DateTimeOffset.Now.ToString("o");

        var artifact = new ArtifactRecord
        {
            artifactId = Guid.NewGuid().ToString(),
            conversationId = CurrentConversation.conversationId,
            title = title,
            type = type,
            language = language,
            content = content,
            createdAt = now,
            savedFilePath = savedFilePath,
            sourceMessageId = sourceMessageId
        };

        if (CurrentConversation.artifacts == null)
        {
            CurrentConversation.artifacts = new List<ArtifactRecord>();
        }

        CurrentConversation.artifacts.Add(artifact);
        CurrentConversation.updatedAt = now;
        repository.SaveConversation(CurrentConversation);

        return artifact;
    }

    private MessageRecord AppendMessage(string role, string text)
    {
        if (CurrentConversation == null)
        {
            Debug.LogError("AppendMessage failed: CurrentConversation is null.");
            return null;
        }

        var now = DateTimeOffset.Now.ToString("o");

        var message = new MessageRecord
        {
            messageId = Guid.NewGuid().ToString(),
            role = role,
            text = text,
            createdAt = now
        };

        if (CurrentConversation.messages == null)
        {
            CurrentConversation.messages = new List<MessageRecord>();
        }

        CurrentConversation.messages.Add(message);

        if (string.IsNullOrWhiteSpace(CurrentConversation.title) || CurrentConversation.title == "新しい会話")
        {
            if (role == "user" && !string.IsNullOrWhiteSpace(text))
            {
                CurrentConversation.title = text.Length > 30 ? text.Substring(0, 30) : text;
            }
        }

        CurrentConversation.updatedAt = now;
        repository.SaveConversation(CurrentConversation);

        return message;
    }
}
*/

using System;
using System.Collections.Generic;
using UnityEngine;

public class ConversationSessionManager
{
    private readonly LocalConversationRepository repository;

    public ConversationRecord CurrentConversation { get; private set; }

    public ConversationSessionManager(LocalConversationRepository repository)
    {
        this.repository = repository;

        if (this.repository == null)
        {
            Debug.LogError("ConversationSessionManager: repository is null.");
        }
    }

    public ConversationRecord StartNewConversation(string title = "新しい会話")
    {
        CurrentConversation = repository.CreateConversation(title);
        return CurrentConversation;
    }

    public ConversationRecord LoadConversation(string conversationId)
    {
        CurrentConversation = repository.LoadConversation(conversationId);

        if (CurrentConversation == null)
        {
            Debug.LogWarning($"ConversationSessionManager: failed to load conversation. id={conversationId}");
        }

        return CurrentConversation;
    }

    public void ClearCurrentConversation()
    {
        CurrentConversation = null;
    }

    public void SaveCurrentConversation()
    {
        if (CurrentConversation == null)
        {
            Debug.LogWarning("SaveCurrentConversation skipped: CurrentConversation is null.");
            return;
        }

        CurrentConversation.updatedAt = DateTimeOffset.Now.ToString("o");
        repository.SaveConversation(CurrentConversation);
    }

    public MessageRecord AppendUserMessage(string text)
    {
        return AppendMessage("user", text);
    }

    public MessageRecord AppendAssistantMessage(string text)
    {
        return AppendMessage("assistant", text);
    }

    public MessageRecord AppendSystemMessage(string text)
    {
        return AppendMessage("system", text);
    }

    public ArtifactRecord AppendArtifact(
        string title,
        string type,
        string language,
        string content,
        string sourceMessageId = null,
        string savedFilePath = null)
    {
        if (CurrentConversation == null)
        {
            Debug.LogError("AppendArtifact failed: CurrentConversation is null.");
            return null;
        }

        var now = DateTimeOffset.Now.ToString("o");

        var artifact = new ArtifactRecord
        {
            artifactId = Guid.NewGuid().ToString(),
            conversationId = CurrentConversation.conversationId,
            title = title,
            type = type,
            language = language,
            content = content,
            createdAt = now,
            savedFilePath = savedFilePath,
            sourceMessageId = sourceMessageId
        };

        if (CurrentConversation.artifacts == null)
        {
            CurrentConversation.artifacts = new List<ArtifactRecord>();
        }

        CurrentConversation.artifacts.Add(artifact);
        CurrentConversation.updatedAt = now;
        repository.SaveConversation(CurrentConversation);

        return artifact;
    }

    private MessageRecord AppendMessage(string role, string text)
    {
        if (CurrentConversation == null)
        {
            Debug.LogError("AppendMessage failed: CurrentConversation is null.");
            return null;
        }

        var now = DateTimeOffset.Now.ToString("o");

        var message = new MessageRecord
        {
            messageId = Guid.NewGuid().ToString(),
            role = role,
            text = text,
            createdAt = now
        };

        if (CurrentConversation.messages == null)
        {
            CurrentConversation.messages = new List<MessageRecord>();
        }

        CurrentConversation.messages.Add(message);

        if (string.IsNullOrWhiteSpace(CurrentConversation.title) || CurrentConversation.title == "新しい会話")
        {
            if (role == "user" && !string.IsNullOrWhiteSpace(text))
            {
                CurrentConversation.title = text.Length > 30 ? text.Substring(0, 30) : text;
            }
        }

        CurrentConversation.updatedAt = now;
        repository.SaveConversation(CurrentConversation);

        return message;
    }
}
