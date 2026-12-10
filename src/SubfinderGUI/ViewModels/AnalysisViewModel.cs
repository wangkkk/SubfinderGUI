using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SubfinderGUI.Models;
using SubfinderGUI.Services;

namespace SubfinderGUI.ViewModels;

/// <summary>
/// 分析页：结构化聚合与检索。
/// </summary>
public sealed partial class AnalysisViewModel : ViewModelBase
{
    #region Fields

    private readonly ResultStore _store;

    #endregion

    #region Construction

    public AnalysisViewModel(ResultStore store, ILocalizationService localization) : base(localization)
    {
        _store = store;
        _store.Changed += (_, _) => Refresh();
        Refresh();
    }

    #endregion

    #region Collections

    /// <summary>来源分布。</summary>
    public ObservableCollection<SourceStat> SourceStats { get; } = [];

    /// <summary>前缀聚类。</summary>
    public ObservableCollection<PrefixStat> PrefixStats { get; } = [];

    /// <summary>层级分布。</summary>
    public ObservableCollection<DepthStat> DepthStats { get; } = [];

    /// <summary>检索命中的结果。</summary>
    public ObservableCollection<SubdomainResult> Matched { get; } = [];

    #endregion

    #region Properties

    /// <summary>子域名总数。</summary>
    [ObservableProperty]
    private int _total;

    /// <summary>来源数量。</summary>
    [ObservableProperty]
    private int _sourceCount;

    /// <summary>已解析 IP 的数量。</summary>
    [ObservableProperty]
    private int _resolvedCount;

    /// <summary>存活主机数量。</summary>
    [ObservableProperty]
    private int _aliveCount;

    /// <summary>检索表达式。</summary>
    [ObservableProperty]
    private string _query = string.Empty;

    /// <summary>当前快速筛选规则。</summary>
    [ObservableProperty]
    private string _ruleKey = "All";

    /// <summary>命中统计文本。</summary>
    [ObservableProperty]
    private string _matchedText = string.Empty;

    /// <summary>是否已有数据。</summary>
    public bool HasData => _store.Count > 0;

    #endregion

    #region Commands

    /// <summary>切换快速筛选规则。</summary>
    [RelayCommand]
    private void ApplyRule(string? key)
    {
        RuleKey = string.IsNullOrWhiteSpace(key) ? "All" : key;
        Refresh();
    }

    /// <summary>清空检索条件。</summary>
    [RelayCommand]
    private void ClearQuery()
    {
        Query = string.Empty;
        RuleKey = "All";
        Refresh();
    }

    #endregion

    #region Handlers

    partial void OnQueryChanged(string value) => Refresh();

    public override void OnLanguageChanged() => UpdateMatchedText();

    /// <summary>外部数据变更后重新计算。</summary>
    public void Refresh()
    {
        var snapshot = _store.Snapshot();

        Total = snapshot.Count;
        SourceCount = snapshot.SelectMany(result => result.Sources).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        ResolvedCount = snapshot.Count(result => result.HasIp);
        AliveCount = snapshot.Count(result => result.IsAlive);

        Rebuild(SourceStats, AnalysisService.BySource(snapshot));
        Rebuild(PrefixStats, AnalysisService.ByPrefix(snapshot));
        Rebuild(DepthStats, AnalysisService.ByDepth(snapshot));

        ApplyFilter(snapshot);
        OnPropertyChanged(nameof(HasData));
    }

    #endregion

    #region Helpers

    private void ApplyFilter(IReadOnlyList<SubdomainResult> snapshot)
    {
        IEnumerable<SubdomainResult> filtered = snapshot;

        if (RuleKey != "All")
        {
            filtered = RuleKey switch
            {
                "Sensitive" => filtered.Where(AnalysisService.IsSensitive),
                "Deep" => filtered.Where(result => result.Depth >= 4),
                "Resolved" => filtered.Where(result => result.HasIp),
                "Alive" => filtered.Where(result => result.IsAlive),
                _ => filtered
            };
        }

        filtered = AnalysisService.Query(filtered, Query);

        Matched.Clear();
        foreach (var result in filtered)
        {
            Matched.Add(result);
        }

        UpdateMatchedText();
    }

    private void UpdateMatchedText() => MatchedText = LF("L.Analysis.Matched", Matched.Count, Total);

    private static void Rebuild<T>(ObservableCollection<T> target, IReadOnlyList<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }

    #endregion
}
