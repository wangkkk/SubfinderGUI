using System;
using System.Collections.Generic;
using System.Linq;
using SubfinderGUI.Models;

namespace SubfinderGUI.Services;

/// <summary>来源维度统计。</summary>
public sealed record SourceStat(string Name, int Count, double Ratio);

/// <summary>前缀聚类统计。</summary>
public sealed record PrefixStat(string Prefix, int Count);

/// <summary>层级分布统计。</summary>
public sealed record DepthStat(int Depth, int Count, double Ratio);

/// <summary>两次扫描的差异。</summary>
public sealed record DiffResult(IReadOnlyList<string> Added, IReadOnlyList<string> Removed);

/// <summary>
/// 结构化分析。全部为纯函数，输入结果集输出统计，便于测试与复用。
/// </summary>
public static class AnalysisService
{
    #region Constants

    /// <summary>高价值前缀，命中即视为值得优先关注的目标。</summary>
    public static readonly string[] SensitivePrefixes =
    [
        "dev", "test", "testing", "staging", "stage", "uat", "pre", "prod", "beta", "demo",
        "admin", "manage", "internal", "intranet", "vpn", "git", "gitlab", "jenkins", "ci",
        "db", "sql", "backup", "bak", "mail", "smtp", "sso", "oa", "portal", "api", "sandbox"
    ];

    #endregion

    #region Aggregation

    /// <summary>按来源聚合，一条记录可贡献多个来源。</summary>
    public static IReadOnlyList<SourceStat> BySource(IEnumerable<SubdomainResult> results, int top = 12)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var total = 0;

        foreach (var result in results)
        {
            total++;
            foreach (var source in result.Sources.DefaultIfEmpty("-"))
            {
                counts[source] = counts.GetValueOrDefault(source) + 1;
            }
        }

        var max = counts.Values.DefaultIfEmpty(1).Max();
        return counts
            .OrderByDescending(pair => pair.Value)
            .Take(top)
            .Select(pair => new SourceStat(pair.Key, pair.Value, (double)pair.Value / max))
            .ToList();
    }

    /// <summary>按最左侧标签聚类，用于发现同一业务下的批量主机。</summary>
    public static IReadOnlyList<PrefixStat> ByPrefix(IEnumerable<SubdomainResult> results, int top = 12) => results
        .GroupBy(result => result.Prefix, StringComparer.OrdinalIgnoreCase)
        .Select(group => new PrefixStat(group.Key, group.Count()))
        .OrderByDescending(stat => stat.Count)
        .ThenBy(stat => stat.Prefix, StringComparer.Ordinal)
        .Take(top)
        .ToList();

    /// <summary>按标签层级聚合。</summary>
    public static IReadOnlyList<DepthStat> ByDepth(IEnumerable<SubdomainResult> results)
    {
        var groups = results
            .GroupBy(result => result.Depth)
            .OrderBy(group => group.Key)
            .ToList();

        var max = groups.Count == 0 ? 1 : groups.Max(group => group.Count());

        return groups
            .Select(group => new DepthStat(group.Key, group.Count(), (double)group.Count() / max))
            .ToList();
    }

    /// <summary>按输入域名聚合，多目标扫描时用于分组。</summary>
    public static IReadOnlyList<SourceStat> ByInputDomain(IEnumerable<SubdomainResult> results, int top = 12)
    {
        var groups = results
            .GroupBy(result => result.InputDomain, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(group => group.Count())
            .Take(top)
            .ToList();

        var max = groups.Count == 0 ? 1 : groups[0].Count();
        return groups
            .Select(group => new SourceStat(group.Key, group.Count(), (double)group.Count() / max))
            .ToList();
    }

    #endregion

    #region Query

    /// <summary>
    /// 按检索表达式过滤。空格分隔多个关键词，全部命中才算匹配，匹配范围为主机名、来源与 IP。
    /// </summary>
    public static IEnumerable<SubdomainResult> Query(IEnumerable<SubdomainResult> results, string expression)
    {
        var terms = expression.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (terms.Length == 0)
        {
            return results;
        }

        return results.Where(result => terms.All(term => Matches(result, term)));
    }

    /// <summary>
    /// 判断主机是否命中敏感前缀规则。除完整标签外，还按连字符拆分子段，
    /// 以便识别 <c>staging-api</c> 这类组合命名。
    /// </summary>
    public static bool IsSensitive(SubdomainResult result) => result.Host
        .Split('.')
        .SelectMany(label => label.Split('-', StringSplitOptions.RemoveEmptyEntries))
        .Any(label => SensitivePrefixes.Contains(label, StringComparer.OrdinalIgnoreCase));

    /// <summary>比较两次扫描的主机集合。</summary>
    public static DiffResult Diff(IEnumerable<string> previous, IEnumerable<string> current)
    {
        var before = new HashSet<string>(previous, StringComparer.OrdinalIgnoreCase);
        var after = new HashSet<string>(current, StringComparer.OrdinalIgnoreCase);

        return new DiffResult(
            after.Except(before, StringComparer.OrdinalIgnoreCase).OrderBy(host => host, StringComparer.Ordinal).ToList(),
            before.Except(after, StringComparer.OrdinalIgnoreCase).OrderBy(host => host, StringComparer.Ordinal).ToList());
    }

    #endregion

    #region Helpers

    private static bool Matches(SubdomainResult result, string term) =>
        result.Host.Contains(term, StringComparison.OrdinalIgnoreCase) ||
        result.SourceDisplay.Contains(term, StringComparison.OrdinalIgnoreCase) ||
        (result.Ip?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false);

    #endregion
}
