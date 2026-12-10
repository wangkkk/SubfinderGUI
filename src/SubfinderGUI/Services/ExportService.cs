using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SubfinderGUI.Models;

namespace SubfinderGUI.Services;

/// <summary>导出格式。</summary>
public enum ExportFormat
{
    /// <summary>每行一个主机名。</summary>
    Txt,

    /// <summary>带表头的表格。</summary>
    Csv,

    /// <summary>保留来源与状态的结构化输出。</summary>
    Jsonl
}

/// <summary>
/// 结果导出。
/// </summary>
public static class ExportService
{
    #region Public Methods

    /// <summary>按格式写出文件。</summary>
    public static async Task ExportAsync(
        string path,
        ExportFormat format,
        IEnumerable<SubdomainResult> results,
        CancellationToken cancellationToken = default)
    {
        var content = format switch
        {
            ExportFormat.Txt => BuildTxt(results),
            ExportFormat.Csv => BuildCsv(results),
            ExportFormat.Jsonl => BuildJsonl(results),
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await File.WriteAllTextAsync(path, content, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>默认扩展名。</summary>
    public static string GetExtension(ExportFormat format) => format switch
    {
        ExportFormat.Txt => "txt",
        ExportFormat.Csv => "csv",
        _ => "jsonl"
    };

    #endregion

    #region Builders

    private static string BuildTxt(IEnumerable<SubdomainResult> results)
    {
        var builder = new StringBuilder();
        foreach (var result in results)
        {
            builder.AppendLine(result.Host);
        }

        return builder.ToString();
    }

    private static string BuildCsv(IEnumerable<SubdomainResult> results)
    {
        var builder = new StringBuilder();
        builder.AppendLine("host,input,sources,ip,http_status,title,discovered_at");

        foreach (var result in results)
        {
            builder.Append(Escape(result.Host)).Append(',')
                .Append(Escape(result.InputDomain)).Append(',')
                .Append(Escape(result.SourceDisplay)).Append(',')
                .Append(Escape(result.Ip ?? string.Empty)).Append(',')
                .Append(result.StatusCode?.ToString(CultureInfo.InvariantCulture) ?? string.Empty).Append(',')
                .Append(Escape(result.Title ?? string.Empty)).Append(',')
                .Append(Escape(result.DiscoveredAt.ToString("O", CultureInfo.InvariantCulture)))
                .AppendLine();
        }

        return builder.ToString();
    }

    private static string BuildJsonl(IEnumerable<SubdomainResult> results)
    {
        var builder = new StringBuilder();

        foreach (var result in results)
        {
            var payload = new
            {
                host = result.Host,
                input = result.InputDomain,
                sources = result.Sources,
                ip = result.Ip,
                http_status = result.StatusCode,
                title = result.Title,
                discovered_at = result.DiscoveredAt
            };

            builder.AppendLine(System.Text.Json.JsonSerializer.Serialize(payload));
        }

        return builder.ToString();
    }

    private static string Escape(string value) =>
        value.Contains(',') || value.Contains('"') || value.Contains('\n')
            ? $"\"{value.Replace("\"", "\"\"")}\""
            : value;

    #endregion
}
