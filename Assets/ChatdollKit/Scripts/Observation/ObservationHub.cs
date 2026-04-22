using System;
using System.Collections.Generic;
using UnityEngine;

public class ObservationHub : MonoBehaviour
{
    public static ObservationHub Instance { get; private set; }
    public static event Action<ObservationEvent> GlobalObservationPublished;

    [Header("History")]
    [SerializeField] private int maxHistory = 200;
    [SerializeField] private bool debugLog = false;

    private readonly List<ObservationEvent> history = new List<ObservationEvent>();

    public event Action<ObservationEvent> ObservationPublished;

    public IReadOnlyList<ObservationEvent> History => history;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public static void Publish(ObservationEvent observation)
    {
        if (observation == null)
        {
            return;
        }

        if (observation.CreatedAt <= 0f)
        {
            observation.CreatedAt = Time.realtimeSinceStartup;
        }

        Instance?.PublishInstance(observation);
        GlobalObservationPublished?.Invoke(observation);
    }

    public static void PublishWebSearchMessage(string message, string source = "responses.web_search")
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        var trimmed = message.Trim();

        if (trimmed.StartsWith("search_started:", StringComparison.OrdinalIgnoreCase))
        {
            var query = trimmed.Substring("search_started:".Length).Trim();
            Publish(ObservationEvent.Create(ObservationEvent.EventKind.SearchStarted, query, source)
                .WithQuery(query)
                .WithRaw("search_started", trimmed));
            return;
        }

        if (trimmed.StartsWith("search_queries:", StringComparison.OrdinalIgnoreCase))
        {
            var query = trimmed.Substring("search_queries:".Length).Trim();
            Publish(ObservationEvent.Create(ObservationEvent.EventKind.SearchStarted, query, source)
                .WithQuery(query)
                .WithRaw("search_queries", trimmed));
            return;
        }

        if (trimmed.StartsWith("search_action:", StringComparison.OrdinalIgnoreCase))
        {
            var raw = trimmed.Substring("search_action:".Length);
            var sepIndex = raw.IndexOf('|');
            var action = sepIndex >= 0 ? raw.Substring(0, sepIndex).Trim() : raw.Trim();
            var detail = sepIndex >= 0 ? raw.Substring(sepIndex + 1).Trim() : raw.Trim();
            var kind = ResolveWebActionKind(action);
            var evt = ObservationEvent.Create(kind, detail, source)
                .WithRaw(action, trimmed);

            if (LooksLikeUrl(detail))
            {
                evt.WithUrl(detail);
            }
            else
            {
                evt.WithQuery(detail);
            }

            Publish(evt);
            return;
        }

        if (trimmed.StartsWith("page_open:", StringComparison.OrdinalIgnoreCase))
        {
            var url = trimmed.Substring("page_open:".Length).Trim();
            Publish(ObservationEvent.Create(ObservationEvent.EventKind.PageOpened, url, source)
                .WithUrl(url)
                .WithRaw("page_open", trimmed));
            return;
        }

        if (trimmed.StartsWith("page_reading:", StringComparison.OrdinalIgnoreCase))
        {
            var url = trimmed.Substring("page_reading:".Length).Trim();
            Publish(ObservationEvent.Create(ObservationEvent.EventKind.PageReading, url, source)
                .WithUrl(url)
                .WithRaw("page_reading", trimmed));
            return;
        }

        if (trimmed.StartsWith("search_results:", StringComparison.OrdinalIgnoreCase))
        {
            var detail = trimmed.Substring("search_results:".Length).Trim();
            Publish(ObservationEvent.Create(ObservationEvent.EventKind.SearchResults, detail, source)
                .WithRaw("search_results", trimmed));
            return;
        }

        if (trimmed.StartsWith("summary:", StringComparison.OrdinalIgnoreCase))
        {
            var detail = trimmed.Substring("summary:".Length).Trim();
            Publish(ObservationEvent.Create(ObservationEvent.EventKind.ReasoningSummary, detail, source)
                .WithRaw("summary", trimmed));
            return;
        }

        Publish(ObservationEvent.Create(ObservationEvent.EventKind.Unknown, trimmed, source)
            .WithRaw("unknown", trimmed));
    }

    private void PublishInstance(ObservationEvent observation)
    {
        history.Add(observation);
        while (history.Count > Mathf.Max(1, maxHistory))
        {
            history.RemoveAt(0);
        }

        if (debugLog)
        {
            Debug.Log($"ObservationHub: {observation.Kind} {observation.Detail}");
        }

        ObservationPublished?.Invoke(observation);
    }

    private static ObservationEvent.EventKind ResolveWebActionKind(string action)
    {
        var normalized = action == null ? string.Empty : action.Trim().ToLowerInvariant();

        if (normalized.Contains("open") || normalized.Contains("visit") || normalized.Contains("navigate"))
        {
            return ObservationEvent.EventKind.PageOpened;
        }

        if (normalized.Contains("read") || normalized.Contains("scan") || normalized.Contains("find"))
        {
            return ObservationEvent.EventKind.PageReading;
        }

        if (normalized.Contains("search"))
        {
            return ObservationEvent.EventKind.SearchStarted;
        }

        return ObservationEvent.EventKind.SearchAction;
    }

    private static bool LooksLikeUrl(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
               value.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
               value.Contains(".");
    }
}
