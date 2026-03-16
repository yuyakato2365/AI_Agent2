using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

public static class ArtifactParser
{
    private static readonly Regex ArtifactBlockRegex = new Regex(
        @"\[ARTIFACT(?<header>[^\]]*)\](?<content>.*?)\[/ARTIFACT\]",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled
    );

    public static List<ArtifactData> ParseArtifacts(string responseText)
    {
        var results = new List<ArtifactData>();

        if (string.IsNullOrWhiteSpace(responseText))
        {
            Debug.LogWarning("ArtifactParser: responseText Ç™ãÛÇ≈Ç∑ÅB");
            return results;
        }

        var matches = ArtifactBlockRegex.Matches(responseText);

        Debug.Log($"ArtifactParser: matches.Count = {matches.Count}");

        int runningIndex = 0;

        foreach (Match match in matches)
        {
            if (!match.Success)
            {
                continue;
            }

            var header = match.Groups["header"].Value;
            var content = match.Groups["content"].Value;

            Debug.Log($"ArtifactParser: header = {header}");
            Debug.Log($"ArtifactParser: content = {content}");

            var fields = ParseHeaderFields(header);

            var artifact = new ArtifactData
            {
                Id = fields.ContainsKey("id") && !string.IsNullOrWhiteSpace(fields["id"])
                    ? fields["id"]
                    : $"artifact_{runningIndex}",

                Type = fields.ContainsKey("type")
                    ? ArtifactData.ParseType(fields["type"])
                    : ArtifactData.ArtifactType.Unknown,

                Title = fields.ContainsKey("title") && !string.IsNullOrWhiteSpace(fields["title"])
                    ? fields["title"]
                    : $"Artifact {runningIndex + 1}",

                Language = fields.ContainsKey("lang")
                    ? fields["lang"]
                    : (fields.ContainsKey("language") ? fields["language"] : string.Empty),

                Content = NormalizeContent(content)
            };

            results.Add(artifact);
            runningIndex++;
        }

        return results;
    }

    public static string RemoveArtifacts(string responseText)
    {
        if (string.IsNullOrWhiteSpace(responseText))
        {
            return string.Empty;
        }

        return ArtifactBlockRegex.Replace(responseText, string.Empty).Trim();
    }

    private static Dictionary<string, string> ParseHeaderFields(string rawHeader)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(rawHeader))
        {
            return result;
        }

        var header = rawHeader.Trim();

        if (header.StartsWith(":"))
        {
            header = header.Substring(1);
        }

        var tokens = SplitHeaderTokens(header);

        foreach (var token in tokens)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                continue;
            }

            var eqIndex = token.IndexOf('=');
            if (eqIndex <= 0 || eqIndex >= token.Length - 1)
            {
                continue;
            }

            var key = token.Substring(0, eqIndex).Trim().ToLowerInvariant();
            var value = token.Substring(eqIndex + 1).Trim();

            value = TrimQuotes(value);

            if (!result.ContainsKey(key))
            {
                result.Add(key, value);
            }
            else
            {
                result[key] = value;
            }
        }

        return result;
    }

    private static List<string> SplitHeaderTokens(string header)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false;
        char quoteChar = '\0';

        for (int i = 0; i < header.Length; i++)
        {
            char c = header[i];

            if (c == '"' || c == '\'')
            {
                if (!inQuotes)
                {
                    inQuotes = true;
                    quoteChar = c;
                }
                else if (quoteChar == c)
                {
                    inQuotes = false;
                    quoteChar = '\0';
                }

                sb.Append(c);
                continue;
            }

            if (c == ':' && !inQuotes)
            {
                result.Add(sb.ToString());
                sb.Clear();
                continue;
            }

            sb.Append(c);
        }

        if (sb.Length > 0)
        {
            result.Add(sb.ToString());
        }

        return result;
    }

    private static string TrimQuotes(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        if (value.Length >= 2)
        {
            if ((value[0] == '"' && value[value.Length - 1] == '"') ||
                (value[0] == '\'' && value[value.Length - 1] == '\''))
            {
                return value.Substring(1, value.Length - 2);
            }
        }

        return value;
    }

    private static string NormalizeContent(string content)
    {
        if (content == null)
        {
            return string.Empty;
        }

        return content
            .Replace("\r\n", "\n")
            .Trim('\n', '\r', ' ', '\t');
    }
}