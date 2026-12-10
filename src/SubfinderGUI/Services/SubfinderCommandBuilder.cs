using System;
using System.Collections.Generic;
using System.Linq;
using SubfinderGUI.Models;

namespace SubfinderGUI.Services;

/// <summary>
/// 把扫描参数翻译成 subfinder 命令行参数。
/// 该类型不依赖任何 UI 状态，便于单元测试。
/// </summary>
public static class SubfinderCommandBuilder
{
    #region Constants

    /// <summary>单次调用允许的最大内联目标数，超过后改用列表文件。</summary>
    public const int InlineTargetLimit = 30;

    #endregion

    #region Public Methods

    /// <summary>
    /// 构建参数列表。
    /// </summary>
    /// <param name="options">扫描参数。</param>
    /// <param name="targets">目标域名。</param>
    /// <param name="providerConfigPath">provider-config.yaml 路径，为空时使用 subfinder 默认位置。</param>
    /// <param name="listFilePath">目标数量超过阈值时使用的列表文件路径。</param>
    public static IReadOnlyList<string> Build(
        ScanOptions options,
        IReadOnlyList<string> targets,
        string? providerConfigPath = null,
        string? listFilePath = null)
    {
        var arguments = new List<string>();

        // 输入
        if (!string.IsNullOrWhiteSpace(listFilePath))
        {
            arguments.Add("-dL");
            arguments.Add(listFilePath);
        }
        else
        {
            foreach (var target in targets)
            {
                arguments.Add("-d");
                arguments.Add(target);
            }
        }

        // 固定输出协议：JSONL + 来源字段 + 无 ANSI 颜色，UI 才能稳定解析
        arguments.Add("-json");
        arguments.Add("-cs");
        arguments.Add("-silent");
        arguments.Add("-nc");
        arguments.Add("-duc");

        AppendSourceSelection(arguments, options);
        AppendThrottling(arguments, options);
        AppendNetwork(arguments, options);
        AppendFiltering(arguments, options);

        if (!string.IsNullOrWhiteSpace(providerConfigPath))
        {
            arguments.Add("-pc");
            arguments.Add(providerConfigPath);
        }

        return arguments;
    }

    /// <summary>生成可直接粘贴到终端的命令行文本。</summary>
    public static string ToDisplay(string executablePath, IReadOnlyList<string> arguments)
    {
        var parts = new List<string> { Quote(executablePath) };
        parts.AddRange(arguments.Select(Quote));
        return string.Join(' ', parts);
    }

    /// <summary>判断目标数量是否需要走列表文件。</summary>
    public static bool NeedsListFile(IReadOnlyList<string> targets) => targets.Count > InlineTargetLimit;

    #endregion

    #region Segments

    private static void AppendSourceSelection(List<string> arguments, ScanOptions options)
    {
        var sources = ScanOptions.SplitList(options.Sources);

        switch (options.SourceMode)
        {
            case SourceMode.All:
                arguments.Add("-all");
                break;

            case SourceMode.Include when sources.Count > 0:
                arguments.Add("-s");
                arguments.Add(string.Join(',', sources));
                break;

            case SourceMode.Exclude when sources.Count > 0:
                arguments.Add("-es");
                arguments.Add(string.Join(',', sources));
                break;
        }

        if (options.Recursive)
        {
            arguments.Add("-recursive");
        }
    }

    private static void AppendThrottling(List<string> arguments, ScanOptions options)
    {
        if (options.RateLimit > 0)
        {
            arguments.Add("-rl");
            arguments.Add(options.RateLimit.ToString());
        }

        if (options.Threads > 0)
        {
            arguments.Add("-t");
            arguments.Add(options.Threads.ToString());
        }

        if (options.TimeoutSeconds > 0)
        {
            arguments.Add("-timeout");
            arguments.Add(options.TimeoutSeconds.ToString());
        }

        if (options.MaxTimeMinutes > 0)
        {
            arguments.Add("-max-time");
            arguments.Add(options.MaxTimeMinutes.ToString());
        }

        if (options.MaxResults > 0)
        {
            arguments.Add("-mr");
            arguments.Add(options.MaxResults.ToString());
        }
    }

    private static void AppendNetwork(List<string> arguments, ScanOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.Proxy))
        {
            arguments.Add("-proxy");
            arguments.Add(options.Proxy.Trim());
        }

        var resolvers = ScanOptions.SplitList(options.Resolvers);
        if (resolvers.Count > 0)
        {
            arguments.Add("-r");
            arguments.Add(string.Join(',', resolvers));
        }
    }

    private static void AppendFiltering(List<string> arguments, ScanOptions options)
    {
        // -nW 触发主动解析，-oI 只有在主动模式下才有意义
        if (options.ActiveOnly)
        {
            arguments.Add("-nW");

            if (options.IncludeIp)
            {
                arguments.Add("-oI");
            }
        }

        if (!string.IsNullOrWhiteSpace(options.Match))
        {
            arguments.Add("-m");
            arguments.Add(options.Match.Trim());
        }

        if (!string.IsNullOrWhiteSpace(options.Filter))
        {
            arguments.Add("-f");
            arguments.Add(options.Filter.Trim());
        }
    }

    #endregion

    #region Helpers

    private static string Quote(string value) =>
        value.Contains(' ') ? $"\"{value}\"" : value;

    #endregion
}
