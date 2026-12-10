using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SubfinderGUI.Models;

/// <summary>
/// 一条子域名发现记录，同时承载 subfinder 输出与下游工具（httpx / nuclei）回写的属性。
/// </summary>
public sealed partial class SubdomainResult : ObservableObject
{
    #region Identity

    /// <summary>完整主机名。</summary>
    public required string Host { get; init; }

    /// <summary>产生该记录的输入域名。</summary>
    public required string InputDomain { get; init; }

    /// <summary>发现该记录的被动数据源，同一主机被多次发现时会合并。</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _sources = [];

    /// <summary>首次入库时间。</summary>
    public DateTimeOffset DiscoveredAt { get; init; } = DateTimeOffset.Now;

    #endregion

    #region Downstream State

    /// <summary>解析得到的 IP，未解析时为 <c>null</c>。</summary>
    [ObservableProperty]
    private string? _ip;

    /// <summary>httpx 探测到的存活状态。</summary>
    [ObservableProperty]
    private bool _isAlive;

    /// <summary>httpx 返回的 HTTP 状态码。</summary>
    [ObservableProperty]
    private int? _statusCode;

    /// <summary>页面标题。</summary>
    [ObservableProperty]
    private string? _title;

    /// <summary>响应头中的 Server。</summary>
    [ObservableProperty]
    private string? _webServer;

    /// <summary>指纹识别出的技术栈。</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _technologies = [];

    /// <summary>nuclei 命中的模板数量。</summary>
    [ObservableProperty]
    private int _findingCount;

    /// <summary>nuclei 命中的最高严重级别。</summary>
    [ObservableProperty]
    private string? _maxSeverity;

    #endregion

    #region Derived

    /// <summary>层级深度，按标签数减一计算。</summary>
    public int Depth => Host.Count(c => c == '.') + 1;

    /// <summary>主机名最左侧标签，用于前缀聚类。</summary>
    public string Prefix => Host.Split('.')[0];

    /// <summary>多源聚合后的来源展示文本。</summary>
    public string SourceDisplay => Sources.Count == 0 ? "-" : string.Join(", ", Sources);

    /// <summary>首个来源，用于表格紧凑展示。</summary>
    public string PrimarySource => Sources.Count > 0 ? Sources[0] : "-";

    /// <summary>是否已有解析结果。</summary>
    public bool HasIp => !string.IsNullOrEmpty(Ip);

    /// <summary>是否存在 nuclei 命中。</summary>
    public bool HasFinding => FindingCount > 0;

    /// <summary>发现时间，仅保留时分秒。</summary>
    public string DiscoveredTime => DiscoveredAt.ToString("HH:mm:ss");

    /// <summary>状态列展示文本。</summary>
    public string StatusDisplay => StatusCode is null ? (IsAlive ? "alive" : "-") : StatusCode.Value.ToString();

    #endregion

    #region Handlers

    partial void OnIpChanged(string? value) => OnPropertyChanged(nameof(HasIp));

    partial void OnStatusCodeChanged(int? value) => OnPropertyChanged(nameof(StatusDisplay));

    partial void OnIsAliveChanged(bool value) => OnPropertyChanged(nameof(StatusDisplay));

    partial void OnFindingCountChanged(int value) => OnPropertyChanged(nameof(HasFinding));

    partial void OnSourcesChanged(IReadOnlyList<string> value)
    {
        OnPropertyChanged(nameof(SourceDisplay));
        OnPropertyChanged(nameof(PrimarySource));
    }

    #endregion
}
