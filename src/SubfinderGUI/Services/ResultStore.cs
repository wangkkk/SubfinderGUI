using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using SubfinderGUI.Models;

namespace SubfinderGUI.Services;

/// <summary>
/// 结果集的单一来源。扫描页写入，分析与联动页读取，避免各页面各自持有一份数据。
/// 所有成员均需在 UI 线程访问。
/// </summary>
public sealed partial class ResultStore : ObservableObject
{
    #region Fields

    private readonly Dictionary<string, SubdomainResult> _index = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _baseline = new(StringComparer.OrdinalIgnoreCase);

    #endregion

    #region Properties

    /// <summary>按发现顺序排列的结果，直接绑定到列表控件。</summary>
    public ObservableCollection<SubdomainResult> Results { get; } = [];

    /// <summary>当前选中的结果。</summary>
    [ObservableProperty]
    private SubdomainResult? _selected;

    /// <summary>结果条数。</summary>
    public int Count => Results.Count;

    /// <summary>结果发生变化时触发。</summary>
    public event EventHandler? Changed;

    /// <summary>结果集被整体替换或清空时触发，订阅方需要重建列表而不是追加。</summary>
    public event EventHandler? Reloaded;

    #endregion

    #region Mutation

    /// <summary>批量写入，重复主机只合并来源，返回真正新增的条目。</summary>
    public IReadOnlyList<SubdomainResult> AddRange(IEnumerable<SubdomainResult> items)
    {
        var added = new List<SubdomainResult>();

        foreach (var item in items)
        {
            if (_index.TryGetValue(item.Host, out var existing))
            {
                MergeSources(existing, item.Sources);
                continue;
            }

            _index[item.Host] = item;
            Results.Add(item);
            added.Add(item);
        }

        if (added.Count > 0)
        {
            OnPropertyChanged(nameof(Count));
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return added;
    }

    /// <summary>用历史数据整体替换当前结果。</summary>
    public void Reset(IEnumerable<SubdomainResult> items)
    {
        Results.Clear();
        _index.Clear();

        foreach (var item in items)
        {
            if (_index.TryAdd(item.Host, item))
            {
                Results.Add(item);
            }
        }

        OnPropertyChanged(nameof(Count));
        Changed?.Invoke(this, EventArgs.Empty);
        Reloaded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>清空结果。</summary>
    public void Clear()
    {
        Results.Clear();
        _index.Clear();
        Selected = null;
        OnPropertyChanged(nameof(Count));
        Changed?.Invoke(this, EventArgs.Empty);
        Reloaded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>把当前结果记为基线，之后新增的主机即为本轮新发现。</summary>
    public void MarkBaseline() => _baseline = new HashSet<string>(_index.Keys, StringComparer.OrdinalIgnoreCase);

    /// <summary>判断主机是否为本轮新增。</summary>
    public bool IsNew(string host) => !_baseline.Contains(host);

    /// <summary>导出用的快照，避免遍历时被并发修改。</summary>
    public IReadOnlyList<SubdomainResult> Snapshot() => Results.ToList();

    /// <summary>按主机名查找。</summary>
    public SubdomainResult? Find(string host) => _index.GetValueOrDefault(host);

    #endregion

    #region Helpers

    private static void MergeSources(SubdomainResult target, IReadOnlyList<string> sources)
    {
        if (sources.Count == 0)
        {
            return;
        }

        var merged = target.Sources.Union(sources, StringComparer.OrdinalIgnoreCase).ToList();
        if (merged.Count != target.Sources.Count)
        {
            target.Sources = merged;
        }
    }

    #endregion
}
