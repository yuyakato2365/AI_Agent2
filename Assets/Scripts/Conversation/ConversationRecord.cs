using System;
using System.Collections.Generic;

[Serializable]
public class ConversationRecord
{
    public string conversationId;
    public string title;
    public string createdAt;
    public string updatedAt;
    public List<MessageRecord> messages = new List<MessageRecord>();
    public List<ArtifactRecord> artifacts = new List<ArtifactRecord>();
}