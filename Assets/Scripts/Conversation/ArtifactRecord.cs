using System;

[Serializable]
public class ArtifactRecord
{
    public string artifactId;
    public string conversationId;
    public string title;
    public string type;           // "html", "code", "app", etc.
    public string language;       // "html", "csharp", "python", etc.
    public string content;
    public string createdAt;
    public string savedFilePath;
    public string sourceMessageId;
}
