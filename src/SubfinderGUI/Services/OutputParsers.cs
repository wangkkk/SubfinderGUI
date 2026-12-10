using System;
using System.Collections.Generic;
using System.Text.Json;
using SubfinderGUI.Models;

namespace SubfinderGUI.Services;

/// <summary>
/// subfinder 的 JSONL 输出解析器。
/// </summary>
public static class SubfinderJsonParser
{
    #region Public Methods

    /// <summary>
    /// 解析单行 JSONL。非 JSON 行、缺少 host 的行一律视为无效，交由调用方丢弃。
    /// </summary>
    public static bool TryParse(string line, out SubdomainResult? result)
    {
        result = null;

        if (string.IsNullOrWhiteSpace(line) || line[0] != '{')
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;

            if (!root.TryGetProperty("host", out var hostElement) ||
                hostElement.GetString() is not { Length: > 0 } host)
            {
                return false;
            }

            var input = root.TryGetProperty("input", out var inputElement)
                ? inputElement.GetString() ?? host
                : host;

            result = new SubdomainResult
            {
                Host = host.Trim().ToLowerInvariant(),
                InputDomain = input.Trim().ToLowerInvariant(),
                Sources = ReadSources(root),
                Ip = ReadIp(root)
            };

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    #endregion

    #region Helpers

    private static IReadOnlyList<string> ReadSources(JsonElement root)
    {
        if (!root.TryGetProperty("sources", out var sourcesElement) ||
            sourcesElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var sources = new List<string>();
        foreach (var item in sourcesElement.EnumerateArray())
        {
            if (item.GetString() is { Length: > 0 } name)
            {
                sources.Add(name);
            }
        }

        return sources;
    }

    private static string? ReadIp(JsonElement root)
    {
        if (!root.TryGetProperty("ip", out var ipElement) || ipElement.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var ip = ipElement.GetString();
        return string.IsNullOrWhiteSpace(ip) ? null : ip;
    }

    #endregion
}

/// <summary>
/// 下游工具（httpx / nuclei）的 JSONL 输出解析器。
/// </summary>
public static class PipelineJsonParser
{
    #region Public Methods

    /// <summary>按工具类型解析单行输出。</summary>
    public static bool TryParse(string line, ToolKind kind, out PipelineHit? hit)
    {
        hit = null;

        if (string.IsNullOrWhiteSpace(line) || line[0] != '{')
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;

            hit = kind == ToolKind.Httpx ? ParseHttpx(root) : ParseNuclei(root);
            return hit is not null;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    #endregion

    #region Parsers

    private static PipelineHit? ParseHttpx(JsonElement root)
    {
        var host = FirstString(root, "input", "host", "url");
        if (string.IsNullOrWhiteSpace(host))
        {
            return null;
        }

        return new PipelineHit
        {
            Host = NormalizeHost(host),
            Url = FirstString(root, "url"),
            StatusCode = TryInt(root, "status_code"),
            Title = FirstString(root, "title"),
            WebServer = FirstString(root, "webserver"),
            Technologies = ReadStringArray(root, "tech")
        };
    }

    private static PipelineHit? ParseNuclei(JsonElement root)
    {
        var host = FirstString(root, "host", "matched-at", "url");
        if (string.IsNullOrWhiteSpace(host))
        {
            return null;
        }

        var templateId = FirstString(root, "template-id", "templateID");
        string? name = null;
        string? severity = null;

        if (root.TryGetProperty("info", out var info) && info.ValueKind == JsonValueKind.Object)
        {
            name = FirstString(info, "name");
            severity = FirstString(info, "severity");
        }

        return new PipelineHit
        {
            Host = NormalizeHost(host),
            Url = FirstString(root, "matched-at", "url"),
            TemplateId = templateId,
            TemplateName = name,
            Severity = severity?.ToLowerInvariant()
        };
    }

    #endregion

    #region Helpers

    private static string? FirstString(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (element.TryGetProperty(name, out var property) &&
                property.ValueKind == JsonValueKind.String &&
                property.GetString() is { Length: > 0 } value)
            {
                return value;
            }
        }

        return null;
    }

    private static int? TryInt(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var property))
        {
            return null;
        }

        return property.ValueKind switch
        {
            JsonValueKind.Number when property.TryGetInt32(out var number) => number,
            JsonValueKind.String when int.TryParse(property.GetString(), out var parsed) => parsed,
            _ => null
        };
    }

    private static IReadOnlyList<string> ReadStringArray(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var values = new List<string>();
        foreach (var item in property.EnumerateArray())
        {
            if (item.GetString() is { Length: > 0 } value)
            {
                values.Add(value);
            }
        }

        return values;
    }

    /// <summary>把 URL 形式的地址还原成主机名，便于与结果表关联。</summary>
    private static string NormalizeHost(string value)
    {
        var text = value.Trim();

        if (text.Contains("://", StringComparison.Ordinal))
        {
            text = text[(text.IndexOf("://", StringComparison.Ordinal) + 3)..];
        }

        var cut = text.IndexOfAny(['/', '?', '#']);
        if (cut >= 0)
        {
            text = text[..cut];
        }

        var colon = text.IndexOf(':');
        if (colon > 0)
        {
            text = text[..colon];
        }

        return text.Trim().ToLowerInvariant();
    }

    #endregion
}
