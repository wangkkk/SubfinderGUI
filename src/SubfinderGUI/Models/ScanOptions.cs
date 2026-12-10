using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SubfinderGUI.Models;

/// <summary>
/// 数据源选择方式。
/// </summary>
public enum SourceMode
{
    /// <summary>使用全部数据源（<c>-all</c>）。</summary>
    All,

    /// <summary>只使用指定数据源（<c>-s</c>）。</summary>
    Include,

    /// <summary>排除指定数据源（<c>-es</c>）。</summary>
    Exclude
}

/// <summary>
/// 扫描参数集合，字段与 subfinder 命令行一一对应。
/// </summary>
public sealed partial class ScanOptions : ObservableObject
{
    #region Constants

    /// <summary>无需 API Key 即可工作的数据源。</summary>
    public static readonly string[] KeylessSources =
    [
        "anubis", "crtsh", "hackertarget", "rapiddns", "waybackarchive",
        "alienvault", "urlscan", "commoncrawl", "dnsdumpster", "riddler"
    ];

    #endregion

    #region Source Selection

    /// <summary>数据源选择方式。</summary>
    [ObservableProperty]
    private SourceMode _sourceMode = SourceMode.All;

    /// <summary>逗号分隔的数据源列表，含义随 <see cref="SourceMode"/> 变化。</summary>
    [ObservableProperty]
    private string _sources = string.Empty;

    /// <summary>是否只使用支持递归枚举的数据源。</summary>
    [ObservableProperty]
    private bool _recursive;

    #endregion

    #region Throttling

    /// <summary>每秒最大请求数，0 表示不限制。</summary>
    [ObservableProperty]
    private int _rateLimit = 50;

    /// <summary>并发域名与 DNS 解析数量。</summary>
    [ObservableProperty]
    private int _threads = 10;

    /// <summary>单次请求超时秒数。</summary>
    [ObservableProperty]
    private int _timeoutSeconds = 10;

    /// <summary>整体枚举最长分钟数。</summary>
    [ObservableProperty]
    private int _maxTimeMinutes = 3;

    /// <summary>单个数据源的结果上限，0 表示不限制。</summary>
    [ObservableProperty]
    private int _maxResults;

    #endregion

    #region Network

    /// <summary>HTTP 代理地址。</summary>
    [ObservableProperty]
    private string _proxy = string.Empty;

    /// <summary>自定义 DNS 解析服务器，逗号分隔。</summary>
    [ObservableProperty]
    private string _resolvers = string.Empty;

    #endregion

    #region Output Filtering

    /// <summary>只输出存活子域名（需要主动解析）。</summary>
    [ObservableProperty]
    private bool _activeOnly;

    /// <summary>输出中携带解析 IP，仅在主动模式下有效。</summary>
    [ObservableProperty]
    private bool _includeIp;

    /// <summary>保留规则，逗号分隔。</summary>
    [ObservableProperty]
    private string _match = string.Empty;

    /// <summary>排除规则，逗号分隔。</summary>
    [ObservableProperty]
    private string _filter = string.Empty;

    #endregion

    #region Presets

    /// <summary>快速模式：低超时、有限速，适合单域名快速摸底。</summary>
    public static ScanOptions CreateFast() => new()
    {
        SourceMode = SourceMode.All,
        Recursive = false,
        RateLimit = 50,
        Threads = 10,
        TimeoutSeconds = 10,
        MaxTimeMinutes = 2,
        MaxResults = 0
    };

    /// <summary>深度模式：全量数据源、开启递归、放宽限速。</summary>
    public static ScanOptions CreateDeep() => new()
    {
        SourceMode = SourceMode.All,
        Recursive = true,
        RateLimit = 0,
        Threads = 25,
        TimeoutSeconds = 30,
        MaxTimeMinutes = 15,
        MaxResults = 0
    };

    /// <summary>免密钥模式：只跑公开数据源，避免空跑。</summary>
    public static ScanOptions CreateKeyless() => new()
    {
        SourceMode = SourceMode.Include,
        Sources = string.Join(',', KeylessSources),
        Recursive = false,
        RateLimit = 20,
        Threads = 10,
        TimeoutSeconds = 15,
        MaxTimeMinutes = 5,
        MaxResults = 0
    };

    #endregion

    #region Mutation

    /// <summary>把另一组参数覆盖到当前实例，保持绑定引用不变。</summary>
    public void ApplyFrom(ScanOptions other)
    {
        SourceMode = other.SourceMode;
        Sources = other.Sources;
        Recursive = other.Recursive;
        RateLimit = other.RateLimit;
        Threads = other.Threads;
        TimeoutSeconds = other.TimeoutSeconds;
        MaxTimeMinutes = other.MaxTimeMinutes;
        MaxResults = other.MaxResults;
        Proxy = other.Proxy;
        Resolvers = other.Resolvers;
        ActiveOnly = other.ActiveOnly;
        IncludeIp = other.IncludeIp;
        Match = other.Match;
        Filter = other.Filter;
    }

    /// <summary>创建独立副本，用于历史快照。</summary>
    public ScanOptions Clone() => new()
    {
        SourceMode = SourceMode,
        Sources = Sources,
        Recursive = Recursive,
        RateLimit = RateLimit,
        Threads = Threads,
        TimeoutSeconds = TimeoutSeconds,
        MaxTimeMinutes = MaxTimeMinutes,
        MaxResults = MaxResults,
        Proxy = Proxy,
        Resolvers = Resolvers,
        ActiveOnly = ActiveOnly,
        IncludeIp = IncludeIp,
        Match = Match,
        Filter = Filter
    };

    /// <summary>把逗号或空格分隔的列表拆成去重集合。</summary>
    public static IReadOnlyList<string> SplitList(string value) => string.IsNullOrWhiteSpace(value)
        ? []
        : value.Split([',', ' ', ';', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    #endregion
}
