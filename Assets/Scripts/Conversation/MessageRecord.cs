using System;

[Serializable]
public class MessageRecord
{
    public string messageId;
    public string role;       // "user", "assistant", "system"
    public string text;
    public string createdAt;
}