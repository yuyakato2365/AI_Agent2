using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

public static class SimpleMarkdownDocumentFormatter
{
    public static string ToUnityRichText(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return string.Empty;
        }

        var lines = Normalize(markdown).Split('\n');
        var sb = new StringBuilder();

        int i = 0;
        while (i < lines.Length)
        {
            var rawLine = lines[i];
            var line = rawLine.TrimEnd();
            var trimmed = line.Trim();

            if (string.IsNullOrWhiteSpace(trimmed))
            {
                sb.AppendLine();
                i++;
                continue;
            }

            // Heading
            if (trimmed.StartsWith("### "))
            {
                sb.AppendLine($"<size=24><b>{ApplyInlineRichText(trimmed.Substring(4))}</b></size>");
                sb.AppendLine();
                i++;
                continue;
            }

            if (trimmed.StartsWith("## "))
            {
                sb.AppendLine($"<size=30><b>{ApplyInlineRichText(trimmed.Substring(3))}</b></size>");
                sb.AppendLine();
                i++;
                continue;
            }

            if (trimmed.StartsWith("# "))
            {
                sb.AppendLine($"<size=38><b>{ApplyInlineRichText(trimmed.Substring(2))}</b></size>");
                sb.AppendLine();
                i++;
                continue;
            }

            // Bullet list
            if (IsBulletLine(trimmed))
            {
                while (i < lines.Length && IsBulletLine(lines[i].Trim()))
                {
                    var bulletText = RemoveBulletMarker(lines[i].Trim());
                    sb.AppendLine($"• {ApplyInlineRichText(bulletText)}");
                    i++;
                }

                sb.AppendLine();
                continue;
            }

            // Ordered list
            if (IsOrderedListLine(trimmed))
            {
                while (i < lines.Length && IsOrderedListLine(lines[i].Trim()))
                {
                    var itemText = RemoveOrderedListMarker(lines[i].Trim(), out var numberPrefix);
                    sb.AppendLine($"{numberPrefix} {ApplyInlineRichText(itemText)}");
                    i++;
                }

                sb.AppendLine();
                continue;
            }

            // Table (display simplification)
            if (IsTableLine(trimmed))
            {
                var tableLines = new List<string>();
                while (i < lines.Length && IsTableLine(lines[i].Trim()))
                {
                    tableLines.Add(lines[i].Trim());
                    i++;
                }

                sb.AppendLine(ConvertTableBlockToRichText(tableLines));
                sb.AppendLine();
                continue;
            }

            // Paragraph
            var paragraphLines = new List<string>();
            while (i < lines.Length)
            {
                var t = lines[i].Trim();

                if (string.IsNullOrWhiteSpace(t) ||
                    t.StartsWith("# ") ||
                    t.StartsWith("## ") ||
                    t.StartsWith("### ") ||
                    IsBulletLine(t) ||
                    IsOrderedListLine(t) ||
                    IsTableLine(t))
                {
                    break;
                }

                paragraphLines.Add(lines[i].Trim());
                i++;
            }

            var paragraph = string.Join(" ", paragraphLines);
            sb.AppendLine(ApplyInlineRichText(paragraph));
            sb.AppendLine();
        }

        return sb.ToString().Trim();
    }

    public static string ToHtmlDocument(string title, string markdown)
    {
        var safeTitle = string.IsNullOrWhiteSpace(title) ? "Document" : title;
        var bodyHtml = ToHtmlBody(markdown);

        return $@"<!DOCTYPE html>
<html lang=""ja"">
<head>
  <meta charset=""utf-8"" />
  <meta name=""viewport"" content=""width=device-width, initial-scale=1"" />
  <title>{EscapeHtml(safeTitle)}</title>
  <style>
    body {{
      font-family: -apple-system, BlinkMacSystemFont, ""Segoe UI"", ""Hiragino Sans"", ""Yu Gothic UI"", ""Meiryo"", sans-serif;
      line-height: 1.75;
      color: #222;
      background: #fff;
      max-width: 920px;
      margin: 48px auto;
      padding: 0 28px 80px 28px;
    }}
    h1 {{
      font-size: 2.2rem;
      margin: 0 0 1.1rem 0;
      padding-bottom: 0.5rem;
      border-bottom: 2px solid #ddd;
    }}
    h2 {{
      font-size: 1.6rem;
      margin-top: 2.2rem;
      margin-bottom: 0.8rem;
    }}
    h3 {{
      font-size: 1.25rem;
      margin-top: 1.6rem;
      margin-bottom: 0.6rem;
    }}
    p {{
      margin: 0.8rem 0;
    }}
    ul, ol {{
      margin: 0.7rem 0 1rem 1.6rem;
    }}
    li {{
      margin: 0.25rem 0;
    }}
    table {{
      border-collapse: collapse;
      width: 100%;
      margin: 1rem 0 1.4rem 0;
      font-size: 0.96rem;
    }}
    th, td {{
      border: 1px solid #ccc;
      padding: 10px 12px;
      vertical-align: top;
      text-align: left;
    }}
    th {{
      background: #f5f5f5;
      font-weight: 700;
    }}
    code {{
      background: #f3f3f3;
      padding: 0.12rem 0.35rem;
      border-radius: 4px;
      font-family: Consolas, Monaco, monospace;
    }}
    strong {{
      font-weight: 700;
    }}
  </style>
</head>
<body>
{bodyHtml}
</body>
</html>";
    }

    private static string ToHtmlBody(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return string.Empty;
        }

        var lines = Normalize(markdown).Split('\n');
        var sb = new StringBuilder();

        int i = 0;
        while (i < lines.Length)
        {
            var line = lines[i].TrimEnd();
            var trimmed = line.Trim();

            if (string.IsNullOrWhiteSpace(trimmed))
            {
                i++;
                continue;
            }

            if (trimmed.StartsWith("### "))
            {
                sb.AppendLine($"<h3>{ApplyInlineHtml(trimmed.Substring(4))}</h3>");
                i++;
                continue;
            }

            if (trimmed.StartsWith("## "))
            {
                sb.AppendLine($"<h2>{ApplyInlineHtml(trimmed.Substring(3))}</h2>");
                i++;
                continue;
            }

            if (trimmed.StartsWith("# "))
            {
                sb.AppendLine($"<h1>{ApplyInlineHtml(trimmed.Substring(2))}</h1>");
                i++;
                continue;
            }

            if (IsBulletLine(trimmed))
            {
                sb.AppendLine("<ul>");
                while (i < lines.Length && IsBulletLine(lines[i].Trim()))
                {
                    var itemText = RemoveBulletMarker(lines[i].Trim());
                    sb.AppendLine($"  <li>{ApplyInlineHtml(itemText)}</li>");
                    i++;
                }
                sb.AppendLine("</ul>");
                continue;
            }

            if (IsOrderedListLine(trimmed))
            {
                sb.AppendLine("<ol>");
                while (i < lines.Length && IsOrderedListLine(lines[i].Trim()))
                {
                    var itemText = RemoveOrderedListMarker(lines[i].Trim(), out _);
                    sb.AppendLine($"  <li>{ApplyInlineHtml(itemText)}</li>");
                    i++;
                }
                sb.AppendLine("</ol>");
                continue;
            }

            if (IsTableBlock(lines, i))
            {
                var tableLines = new List<string>();
                while (i < lines.Length && IsTableLine(lines[i].Trim()))
                {
                    tableLines.Add(lines[i].Trim());
                    i++;
                }

                sb.AppendLine(ConvertTableBlockToHtml(tableLines));
                continue;
            }

            var paragraphLines = new List<string>();
            while (i < lines.Length)
            {
                var t = lines[i].Trim();

                if (string.IsNullOrWhiteSpace(t) ||
                    t.StartsWith("# ") ||
                    t.StartsWith("## ") ||
                    t.StartsWith("### ") ||
                    IsBulletLine(t) ||
                    IsOrderedListLine(t) ||
                    IsTableLine(t))
                {
                    break;
                }

                paragraphLines.Add(lines[i].Trim());
                i++;
            }

            sb.AppendLine($"<p>{ApplyInlineHtml(string.Join(" ", paragraphLines))}</p>");
        }

        return sb.ToString();
    }

    private static string ConvertTableBlockToRichText(List<string> lines)
    {
        if (lines == null || lines.Count == 0)
        {
            return string.Empty;
        }

        var output = new StringBuilder();

        foreach (var line in lines)
        {
            if (IsTableSeparatorLine(line))
            {
                continue;
            }

            var cells = SplitTableCells(line);
            if (cells.Count == 0)
            {
                continue;
            }

            output.AppendLine(string.Join("    |    ", cells.ConvertAll(ApplyInlineRichText)));
        }

        return output.ToString().TrimEnd();
    }

    private static string ConvertTableBlockToHtml(List<string> lines)
    {
        if (lines == null || lines.Count < 2)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        sb.AppendLine("<table>");

        var headerCells = SplitTableCells(lines[0]);
        if (headerCells.Count > 0)
        {
            sb.AppendLine("  <thead>");
            sb.AppendLine("    <tr>");
            foreach (var cell in headerCells)
            {
                sb.AppendLine($"      <th>{ApplyInlineHtml(cell)}</th>");
            }
            sb.AppendLine("    </tr>");
            sb.AppendLine("  </thead>");
        }

        sb.AppendLine("  <tbody>");
        for (int i = 1; i < lines.Count; i++)
        {
            if (IsTableSeparatorLine(lines[i]))
            {
                continue;
            }

            var cells = SplitTableCells(lines[i]);
            if (cells.Count == 0)
            {
                continue;
            }

            sb.AppendLine("    <tr>");
            foreach (var cell in cells)
            {
                sb.AppendLine($"      <td>{ApplyInlineHtml(cell)}</td>");
            }
            sb.AppendLine("    </tr>");
        }
        sb.AppendLine("  </tbody>");
        sb.AppendLine("</table>");

        return sb.ToString();
    }

    private static bool IsTableBlock(string[] lines, int index)
    {
        if (index + 1 >= lines.Length)
        {
            return false;
        }

        return IsTableLine(lines[index].Trim()) && IsTableSeparatorLine(lines[index + 1].Trim());
    }

    private static bool IsTableLine(string line)
    {
        return !string.IsNullOrWhiteSpace(line) &&
               line.Contains("|") &&
               line.StartsWith("|") &&
               line.EndsWith("|");
    }

    private static bool IsTableSeparatorLine(string line)
    {
        if (!IsTableLine(line))
        {
            return false;
        }

        var core = line.Replace("|", "").Replace("-", "").Replace(":", "").Trim();
        return string.IsNullOrEmpty(core);
    }

    private static List<string> SplitTableCells(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.StartsWith("|"))
        {
            trimmed = trimmed.Substring(1);
        }
        if (trimmed.EndsWith("|"))
        {
            trimmed = trimmed.Substring(0, trimmed.Length - 1);
        }

        var rawCells = trimmed.Split('|');
        var cells = new List<string>();
        foreach (var cell in rawCells)
        {
            cells.Add(cell.Trim());
        }

        return cells;
    }

    private static bool IsBulletLine(string line)
    {
        return line.StartsWith("- ") || line.StartsWith("* ");
    }

    private static string RemoveBulletMarker(string line)
    {
        if (line.StartsWith("- ") || line.StartsWith("* "))
        {
            return line.Substring(2).Trim();
        }

        return line;
    }

    private static bool IsOrderedListLine(string line)
    {
        return Regex.IsMatch(line, @"^\d+\.\s+");
    }

    private static string RemoveOrderedListMarker(string line, out string prefix)
    {
        var match = Regex.Match(line, @"^(\d+\.)\s+(.*)$");
        if (match.Success)
        {
            prefix = match.Groups[1].Value;
            return match.Groups[2].Value.Trim();
        }

        prefix = "1.";
        return line;
    }

    private static string ApplyInlineRichText(string text)
    {
        var escaped = EscapeRichText(text);

        escaped = Regex.Replace(escaped, @"\*\*(.+?)\*\*", "<b>$1</b>");
        escaped = Regex.Replace(escaped, @"`(.+?)`", "<b><color=#444444>$1</color></b>");

        return escaped;
    }

    private static string ApplyInlineHtml(string text)
    {
        var escaped = EscapeHtml(text);

        escaped = Regex.Replace(escaped, @"\*\*(.+?)\*\*", "<strong>$1</strong>");
        escaped = Regex.Replace(escaped, @"`(.+?)`", "<code>$1</code>");

        return escaped;
    }

    private static string EscapeRichText(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;");
    }

    private static string EscapeHtml(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;");
    }

    private static string Normalize(string text)
    {
        return text.Replace("\r\n", "\n").Replace("\r", "\n");
    }
}