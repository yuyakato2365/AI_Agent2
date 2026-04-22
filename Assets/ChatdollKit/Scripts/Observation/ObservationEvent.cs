using System;
using UnityEngine;

[Serializable]
public class ObservationEvent
{
    public enum EventKind
    {
        Unknown,
        DialogStatusChanged,
        SearchStarted,
        SearchResults,
        SearchAction,
        PageOpened,
        PageReading,
        FileReferenced,
        ReasoningSummary,
        ArtifactIntent,
        ArtifactStarted,
        ArtifactCompleted,
        Writing,
        Coding,
        AppBuilding,
        ClarificationRequested,
        AlignmentUpdated,
        Error
    }

    public EventKind Kind;
    public string Title;
    public string Detail;
    public string Url;
    public string Query;
    public string ArtifactId;
    public string ArtifactType;
    public string ArtifactTitle;
    public string Source;
    public string RawType;
    public string RawPayload;
    public float CreatedAt;

    public static ObservationEvent Create(EventKind kind, string detail = null, string source = null)
    {
        return new ObservationEvent
        {
            Kind = kind,
            Detail = detail ?? string.Empty,
            Source = source ?? string.Empty,
            CreatedAt = Time.realtimeSinceStartup
        };
    }

    public ObservationEvent WithTitle(string title)
    {
        Title = title ?? string.Empty;
        return this;
    }

    public ObservationEvent WithUrl(string url)
    {
        Url = url ?? string.Empty;
        return this;
    }

    public ObservationEvent WithQuery(string query)
    {
        Query = query ?? string.Empty;
        return this;
    }

    public ObservationEvent WithArtifact(string artifactId, string artifactType, string artifactTitle)
    {
        ArtifactId = artifactId ?? string.Empty;
        ArtifactType = artifactType ?? string.Empty;
        ArtifactTitle = artifactTitle ?? string.Empty;
        return this;
    }

    public ObservationEvent WithRaw(string rawType, string rawPayload)
    {
        RawType = rawType ?? string.Empty;
        RawPayload = rawPayload ?? string.Empty;
        return this;
    }
}
