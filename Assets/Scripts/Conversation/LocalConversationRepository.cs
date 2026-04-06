/*
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public class LocalConversationRepository
{
    private const string ConversationsFolderName = "conversations";
    private const string IndexFileName = "index.json";
    private const string ConversationFileName = "conversation.json";
    private const string ArtifactsFolderName = "artifacts";

    private string BaseDirectoryPath => Path.Combine(Application.persistentDataPath, ConversationsFolderName);
    private string IndexFilePath => Path.Combine(BaseDirectoryPath, IndexFileName);

    public void Initialize()
    {
        if (!Directory.Exists(BaseDirectoryPath))
        {
            Directory.CreateDirectory(BaseDirectoryPath);
        }

        if (!File.Exists(IndexFilePath))
        {
            var emptyIndex = new ConversationIndex();
            SaveIndex(emptyIndex);
        }
    }

    public ConversationRecord CreateConversation(string title = "新しい会話")
    {
        var now = DateTimeOffset.Now.ToString("o");
        var conversationId = Guid.NewGuid().ToString();

        var conversation = new ConversationRecord
        {
            conversationId = conversationId,
            title = title,
            createdAt = now,
            updatedAt = now,
            messages = new List<MessageRecord>(),
            artifacts = new List<ArtifactRecord>()
        };

        var conversationDirectory = GetConversationDirectoryPath(conversationId);
        Directory.CreateDirectory(conversationDirectory);
        Directory.CreateDirectory(GetArtifactsDirectoryPath(conversationId));

        SaveConversation(conversation);

        return conversation;
    }

    public string SaveArtifactFile(string conversationId, string fileName, string content)
    {
        if (string.IsNullOrWhiteSpace(conversationId))
        {
            Debug.LogError("SaveArtifactFile failed: conversationId is null or empty.");
            return null;
        }

        if (string.IsNullOrWhiteSpace(fileName))
        {
            Debug.LogError("SaveArtifactFile failed: fileName is null or empty.");
            return null;
        }

        var artifactsDirectory = GetArtifactsDirectoryPath(conversationId);
        if (!Directory.Exists(artifactsDirectory))
        {
            Directory.CreateDirectory(artifactsDirectory);
        }

        foreach (var c in Path.GetInvalidFileNameChars())
        {
            fileName = fileName.Replace(c, '_');
        }

        var filePath = Path.Combine(artifactsDirectory, fileName);
        File.WriteAllText(filePath, content ?? string.Empty);
        return filePath;
    }
    public void SaveConversation(ConversationRecord conversation)
    {
        if (conversation == null)
        {
            Debug.LogError("SaveConversation failed: conversation is null.");
            return;
        }

        if (string.IsNullOrEmpty(conversation.conversationId))
        {
            Debug.LogError("SaveConversation failed: conversationId is null or empty.");
            return;
        }

        var conversationDirectory = GetConversationDirectoryPath(conversation.conversationId);
        if (!Directory.Exists(conversationDirectory))
        {
            Directory.CreateDirectory(conversationDirectory);
        }

        var artifactsDirectory = GetArtifactsDirectoryPath(conversation.conversationId);
        if (!Directory.Exists(artifactsDirectory))
        {
            Directory.CreateDirectory(artifactsDirectory);
        }

        var conversationFilePath = GetConversationFilePath(conversation.conversationId);
        var json = JsonUtility.ToJson(conversation, true);
        File.WriteAllText(conversationFilePath, json);

        UpdateIndex(conversation);
    }

    public ConversationRecord LoadConversation(string conversationId)
    {
        if (string.IsNullOrEmpty(conversationId))
        {
            Debug.LogError("LoadConversation failed: conversationId is null or empty.");
            return null;
        }

        var conversationFilePath = GetConversationFilePath(conversationId);
        if (!File.Exists(conversationFilePath))
        {
            Debug.LogWarning($"LoadConversation failed: file not found. path={conversationFilePath}");
            return null;
        }

        var json = File.ReadAllText(conversationFilePath);
        var conversation = JsonUtility.FromJson<ConversationRecord>(json);

        if (conversation.messages == null)
        {
            conversation.messages = new List<MessageRecord>();
        }

        if (conversation.artifacts == null)
        {
            conversation.artifacts = new List<ArtifactRecord>();
        }

        return conversation;
    }

    public List<ConversationIndexEntry> ListConversations()
    {
        var index = LoadIndex();

        if (index.entries == null)
        {
            index.entries = new List<ConversationIndexEntry>();
        }

        return index.entries
            .OrderByDescending(entry => entry.updatedAt)
            .ToList();
    }

    public void DeleteConversation(string conversationId)
    {
        if (string.IsNullOrEmpty(conversationId))
        {
            Debug.LogError("DeleteConversation failed: conversationId is null or empty.");
            return;
        }

        var conversationDirectory = GetConversationDirectoryPath(conversationId);
        if (Directory.Exists(conversationDirectory))
        {
            Directory.Delete(conversationDirectory, true);
        }

        var index = LoadIndex();
        index.entries.RemoveAll(entry => entry.conversationId == conversationId);
        SaveIndex(index);
    }

    private void UpdateIndex(ConversationRecord conversation)
    {
        var index = LoadIndex();

        if (index.entries == null)
        {
            index.entries = new List<ConversationIndexEntry>();
        }

        var lastMessagePreview = "";
        if (conversation.messages != null && conversation.messages.Count > 0)
        {
            var lastMessage = conversation.messages[conversation.messages.Count - 1];
            if (!string.IsNullOrEmpty(lastMessage.text))
            {
                lastMessagePreview = lastMessage.text.Length > 50
                    ? lastMessage.text.Substring(0, 50)
                    : lastMessage.text;
            }
        }

        var existingEntry = index.entries.FirstOrDefault(entry => entry.conversationId == conversation.conversationId);

        if (existingEntry == null)
        {
            existingEntry = new ConversationIndexEntry();
            index.entries.Add(existingEntry);
        }

        existingEntry.conversationId = conversation.conversationId;
        existingEntry.title = string.IsNullOrEmpty(conversation.title) ? "新しい会話" : conversation.title;
        existingEntry.updatedAt = conversation.updatedAt;
        existingEntry.lastMessagePreview = lastMessagePreview;

        SaveIndex(index);
    }

    private ConversationIndex LoadIndex()
    {
        if (!File.Exists(IndexFilePath))
        {
            return new ConversationIndex();
        }

        var json = File.ReadAllText(IndexFilePath);
        var index = JsonUtility.FromJson<ConversationIndex>(json);

        if (index == null)
        {
            index = new ConversationIndex();
        }

        if (index.entries == null)
        {
            index.entries = new List<ConversationIndexEntry>();
        }

        return index;
    }

    private void SaveIndex(ConversationIndex index)
    {
        if (index == null)
        {
            Debug.LogError("SaveIndex failed: index is null.");
            return;
        }

        var json = JsonUtility.ToJson(index, true);
        File.WriteAllText(IndexFilePath, json);
    }

    private string GetConversationDirectoryPath(string conversationId)
    {
        return Path.Combine(BaseDirectoryPath, conversationId);
    }

    private string GetConversationFilePath(string conversationId)
    {
        return Path.Combine(GetConversationDirectoryPath(conversationId), ConversationFileName);
    }

    private string GetArtifactsDirectoryPath(string conversationId)
    {
        return Path.Combine(GetConversationDirectoryPath(conversationId), ArtifactsFolderName);
    }
}
*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public class LocalConversationRepository
{
    private const string ConversationsFolderName = "conversations";
    private const string IndexFileName = "index.json";
    private const string ConversationFileName = "conversation.json";
    private const string ArtifactsFolderName = "artifacts";

    private string BaseDirectoryPath => Path.Combine(Application.persistentDataPath, ConversationsFolderName);
    private string IndexFilePath => Path.Combine(BaseDirectoryPath, IndexFileName);

    public void Initialize()
    {
        if (!Directory.Exists(BaseDirectoryPath))
        {
            Directory.CreateDirectory(BaseDirectoryPath);
        }

        if (!File.Exists(IndexFilePath))
        {
            var emptyIndex = new ConversationIndex();
            SaveIndex(emptyIndex);
        }
    }

    public ConversationRecord CreateConversation(string title = "新しい会話")
    {
        var now = DateTimeOffset.Now.ToString("o");
        var conversationId = Guid.NewGuid().ToString();

        var conversation = new ConversationRecord
        {
            conversationId = conversationId,
            title = title,
            createdAt = now,
            updatedAt = now,
            messages = new List<MessageRecord>(),
            artifacts = new List<ArtifactRecord>()
        };

        var conversationDirectory = GetConversationDirectoryPath(conversationId);
        Directory.CreateDirectory(conversationDirectory);
        Directory.CreateDirectory(GetArtifactsDirectoryPath(conversationId));

        SaveConversation(conversation);

        return conversation;
    }

    public string SaveArtifactFile(string conversationId, string fileName, string content)
    {
        if (string.IsNullOrWhiteSpace(conversationId))
        {
            Debug.LogError("SaveArtifactFile failed: conversationId is null or empty.");
            return null;
        }

        if (string.IsNullOrWhiteSpace(fileName))
        {
            Debug.LogError("SaveArtifactFile failed: fileName is null or empty.");
            return null;
        }

        var artifactsDirectory = GetArtifactsDirectoryPath(conversationId);
        if (!Directory.Exists(artifactsDirectory))
        {
            Directory.CreateDirectory(artifactsDirectory);
        }

        foreach (var c in Path.GetInvalidFileNameChars())
        {
            fileName = fileName.Replace(c, '_');
        }

        var filePath = BuildUniqueFilePath(artifactsDirectory, fileName);
        File.WriteAllText(filePath, content ?? string.Empty);
        return filePath;
    }

    public void SaveConversation(ConversationRecord conversation)
    {
        if (conversation == null)
        {
            Debug.LogError("SaveConversation failed: conversation is null.");
            return;
        }

        if (string.IsNullOrEmpty(conversation.conversationId))
        {
            Debug.LogError("SaveConversation failed: conversationId is null or empty.");
            return;
        }

        var conversationDirectory = GetConversationDirectoryPath(conversation.conversationId);
        if (!Directory.Exists(conversationDirectory))
        {
            Directory.CreateDirectory(conversationDirectory);
        }

        var artifactsDirectory = GetArtifactsDirectoryPath(conversation.conversationId);
        if (!Directory.Exists(artifactsDirectory))
        {
            Directory.CreateDirectory(artifactsDirectory);
        }

        var conversationFilePath = GetConversationFilePath(conversation.conversationId);
        var json = JsonUtility.ToJson(conversation, true);
        File.WriteAllText(conversationFilePath, json);

        UpdateIndex(conversation);
    }

    public ConversationRecord LoadConversation(string conversationId)
    {
        if (string.IsNullOrEmpty(conversationId))
        {
            Debug.LogError("LoadConversation failed: conversationId is null or empty.");
            return null;
        }

        var conversationFilePath = GetConversationFilePath(conversationId);
        if (!File.Exists(conversationFilePath))
        {
            Debug.LogWarning($"LoadConversation failed: file not found. path={conversationFilePath}");
            return null;
        }

        var json = File.ReadAllText(conversationFilePath);
        var conversation = JsonUtility.FromJson<ConversationRecord>(json);

        if (conversation.messages == null)
        {
            conversation.messages = new List<MessageRecord>();
        }

        if (conversation.artifacts == null)
        {
            conversation.artifacts = new List<ArtifactRecord>();
        }

        return conversation;
    }

    public List<ConversationIndexEntry> ListConversations()
    {
        var index = LoadIndex();

        if (index.entries == null)
        {
            index.entries = new List<ConversationIndexEntry>();
        }

        return index.entries
            .OrderByDescending(entry => entry.updatedAt)
            .ToList();
    }

    public void DeleteConversation(string conversationId)
    {
        if (string.IsNullOrEmpty(conversationId))
        {
            Debug.LogError("DeleteConversation failed: conversationId is null or empty.");
            return;
        }

        var conversationDirectory = GetConversationDirectoryPath(conversationId);
        if (Directory.Exists(conversationDirectory))
        {
            Directory.Delete(conversationDirectory, true);
        }

        var index = LoadIndex();
        index.entries.RemoveAll(entry => entry.conversationId == conversationId);
        SaveIndex(index);
    }

    private void UpdateIndex(ConversationRecord conversation)
    {
        var index = LoadIndex();

        if (index.entries == null)
        {
            index.entries = new List<ConversationIndexEntry>();
        }

        var lastMessagePreview = "";
        if (conversation.messages != null && conversation.messages.Count > 0)
        {
            var lastMessage = conversation.messages[conversation.messages.Count - 1];
            if (!string.IsNullOrEmpty(lastMessage.text))
            {
                lastMessagePreview = lastMessage.text.Length > 50
                    ? lastMessage.text.Substring(0, 50)
                    : lastMessage.text;
            }
        }

        var existingEntry = index.entries.FirstOrDefault(entry => entry.conversationId == conversation.conversationId);

        if (existingEntry == null)
        {
            existingEntry = new ConversationIndexEntry();
            index.entries.Add(existingEntry);
        }

        existingEntry.conversationId = conversation.conversationId;
        existingEntry.title = string.IsNullOrEmpty(conversation.title) ? "新しい会話" : conversation.title;
        existingEntry.updatedAt = conversation.updatedAt;
        existingEntry.lastMessagePreview = lastMessagePreview;

        SaveIndex(index);
    }

    private ConversationIndex LoadIndex()
    {
        if (!File.Exists(IndexFilePath))
        {
            return new ConversationIndex();
        }

        var json = File.ReadAllText(IndexFilePath);
        var index = JsonUtility.FromJson<ConversationIndex>(json);

        if (index == null)
        {
            index = new ConversationIndex();
        }

        if (index.entries == null)
        {
            index.entries = new List<ConversationIndexEntry>();
        }

        return index;
    }

    private void SaveIndex(ConversationIndex index)
    {
        if (index == null)
        {
            Debug.LogError("SaveIndex failed: index is null.");
            return;
        }

        var json = JsonUtility.ToJson(index, true);
        File.WriteAllText(IndexFilePath, json);
    }

    private string BuildUniqueFilePath(string directoryPath, string fileName)
    {
        var fileNameWithoutExtension = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        var candidatePath = Path.Combine(directoryPath, fileName);
        var suffix = 1;

        while (File.Exists(candidatePath))
        {
            candidatePath = Path.Combine(directoryPath, $"{fileNameWithoutExtension}_{suffix}{extension}");
            suffix++;
        }

        return candidatePath;
    }

    private string GetConversationDirectoryPath(string conversationId)
    {
        return Path.Combine(BaseDirectoryPath, conversationId);
    }

    private string GetConversationFilePath(string conversationId)
    {
        return Path.Combine(GetConversationDirectoryPath(conversationId), ConversationFileName);
    }

    private string GetArtifactsDirectoryPath(string conversationId)
    {
        return Path.Combine(GetConversationDirectoryPath(conversationId), ArtifactsFolderName);
    }
}
