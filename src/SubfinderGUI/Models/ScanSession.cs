using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SubfinderGUI.Models;

/// <summary>
/// 扫描任务状态。
/// </summary>
public enum ScanStatus
{
    /// <summary>尚未启动。</summary>
    Ready,

    /// <summary>正在运行。</summary>
    Running,

    /// <summary>正常结束。</summary>
    Completed,

    /// <summary>被用户中止。</summary>
    Stopped,

    /// <summary>引擎异常退出。</summary>
    Failed
}

/// <summary>
/// 一次扫描的完整上下文，同时作为历史记录的数据载体。
/// </summary>
public sealed partial class ScanSession : ObservableObject
{
    #region Identity

    /// <summary>数据库主键，未落库时为 0。</summary>
    public long Id { get; set; }

    /// <summary>开始时间。</summary>
    public DateTimeOffset StartedAt { get; init; } = DateTimeOffset.Now;

    /// <summary>结束时间，运行中为 <c>null</c>。</summary>
    [ObservableProperty]
    private DateTimeOffset? _finishedAt;

    /// <summary>本次扫描的目标域名。</summary>
    public IReadOnlyList<string> Targets { get; init; } = [];

    /// <summary>启动时使用的参数快照。</summary>
    public ScanOptions Options { get; init; } = new();

    /// <summary>结果集合，按发现顺序追加。</summary>
    public ObservableCollection<SubdomainResult> Results { get; } = [];

    #endregion

    #region State

    /// <summary>当前状态。</summary>
    [ObservableProperty]
    private ScanStatus _status = ScanStatus.Ready;

    /// <summary>结果条数。历史列表中结果明细未加载，因此单独存储。</summary>
    [ObservableProperty]
    private int _resultCount;

    /// <summary>内存中的结果条数。</summary>
    public int Count => Results.Count;

    /// <summary>耗时，运行中按当前时间计算。</summary>
    public TimeSpan Duration => (FinishedAt ?? DateTimeOffset.Now) - StartedAt;

    /// <summary>目标摘要，用于列表展示。</summary>
    public string TargetSummary => Targets.Count switch
    {
        0 => "-",
        1 => Targets[0],
        _ => $"{Targets[0]} +{Targets.Count - 1}"
    };

    /// <summary>耗时展示文本。</summary>
    public string DurationDisplay => Duration.TotalHours >= 1
        ? Duration.ToString(@"h\:mm\:ss")
        : Duration.ToString(@"m\:ss");

    /// <summary>开始时间展示文本。</summary>
    public string StartedAtDisplay => StartedAt.ToLocalTime().ToString("MM-dd HH:mm");

    #endregion

    #region Handlers

    partial void OnFinishedAtChanged(DateTimeOffset? value)
    {
        OnPropertyChanged(nameof(Duration));
        OnPropertyChanged(nameof(DurationDisplay));
    }

    partial void OnStatusChanged(ScanStatus value) => OnPropertyChanged(nameof(IsFinished));

    /// <summary>是否已经结束。</summary>
    public bool IsFinished => Status is ScanStatus.Completed or ScanStatus.Stopped or ScanStatus.Failed;

    #endregion
}
