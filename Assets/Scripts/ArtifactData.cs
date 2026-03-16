using System;
using UnityEngine;

[Serializable]
public class ArtifactData
{
    public enum ArtifactType
    {
        Unknown,
        Document,
        Code,
        App
    }

    [SerializeField]
    private string id;

    [SerializeField]
    private ArtifactType type = ArtifactType.Unknown;

    [SerializeField]
    private string title;

    [SerializeField]
    private string language;

    [TextArea(5, 20)]
    [SerializeField]
    private string content;

    public string Id
    {
        get => id;
        set => id = value;
    }

    public ArtifactType Type
    {
        get => type;
        set => type = value;
    }

    public string Title
    {
        get => title;
        set => title = value;
    }

    public string Language
    {
        get => language;
        set => language = value;
    }

    public string Content
    {
        get => content;
        set => content = value;
    }

    public string TypeLabel
    {
        get
        {
            switch (type)
            {
                case ArtifactType.Document:
                    return "DOCUMENT";
                case ArtifactType.Code:
                    return "CODE";
                case ArtifactType.App:
                    return "APP";
                default:
                    return "UNKNOWN";
            }
        }
    }

    public static ArtifactType ParseType(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return ArtifactType.Unknown;
        }

        switch (raw.Trim().ToLowerInvariant())
        {
            case "document":
            case "doc":
                return ArtifactType.Document;

            case "code":
            case "source":
                return ArtifactType.Code;

            case "app":
            case "html":
            case "webapp":
                return ArtifactType.App;

            default:
                return ArtifactType.Unknown;
        }
    }
}