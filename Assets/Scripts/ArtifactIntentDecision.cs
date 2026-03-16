using System;
using Newtonsoft.Json;

[Serializable]
public class ArtifactIntentDecision
{
    [JsonProperty("shouldCreateArtifact")]
    public bool ShouldCreateArtifact { get; set; }

    [JsonProperty("artifactType")]
    public string ArtifactType { get; set; } = "none";

    [JsonProperty("title")]
    public string Title { get; set; } = string.Empty;

    [JsonProperty("reason")]
    public string Reason { get; set; } = string.Empty;

    [JsonIgnore]
    public string NormalizedArtifactType
    {
        get
        {
            if (string.IsNullOrWhiteSpace(ArtifactType))
            {
                return "none";
            }

            var normalized = ArtifactType.Trim().ToLowerInvariant();
            return normalized switch
            {
                "document" => "document",
                "code" => "code",
                "app" => "app",
                _ => "none"
            };
        }
    }

    public void Normalize()
    {
        ArtifactType = NormalizedArtifactType;

        if (ArtifactType == "none")
        {
            ShouldCreateArtifact = false;
        }

        if (string.IsNullOrWhiteSpace(Title))
        {
            Title = ArtifactType switch
            {
                "document" => "•¶‘",
                "code" => "code.txt",
                "app" => "index.html",
                _ => string.Empty
            };
        }

        Title = SanitizeTitle(Title);
    }

    public static ArtifactIntentDecision None(string reason = "No artifact required.")
    {
        return new ArtifactIntentDecision
        {
            ShouldCreateArtifact = false,
            ArtifactType = "none",
            Title = string.Empty,
            Reason = reason ?? string.Empty
        };
    }

    public static string SanitizeTitle(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var sanitized = value
            .Replace("[", " ")
            .Replace("]", " ")
            .Replace(":", " ")
            .Replace("\r", " ")
            .Replace("\n", " ")
            .Trim();

        while (sanitized.Contains("  "))
        {
            sanitized = sanitized.Replace("  ", " ");
        }

        return sanitized;
    }
}