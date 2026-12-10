using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SubfinderGUI.Models;
using SubfinderGUI.Services;

namespace SubfinderGUI.ViewModels;

/// <summary>
/// 历史页：回看、对比与重跑。
/// </summary>
public sealed partial class HistoryViewModel : ViewModelBase
{
    #region Fields

    private readonly IHistoryStore _history;
    private readonly ResultStore _store;

    #endregion

    #region Construction

    public HistoryViewModel(IHistoryStore history, ResultStore store, ILocalizationService localization)
        : base(localization)
    {
        _history = history;
        _store = store;
    }

    #endregion

    #region Collections

    /// <summary>历史会话列表。</summary>
    public ObservableCollection<ScanSession> Sessions { get; } = [];

    /// <summary>选中会话的结果预览。</summary>
    public ObservableCollection<SubdomainResult> Preview { get; } = [];

    #endregion

    #region Properties

    /// <summary>当前选中会话。</summary>
    [ObservableProperty]
    private ScanSession? _selectedSession;

    /// <summary>相比上次新增的主机数。</summary>
    [ObservableProperty]
    private int _addedCount;

    /// <summary>相比上次消失的主机数。</summary>
    [ObservableProperty]
    private int _removedCount;

    /// <summary>是否正在加载。</summary>
    [ObservableProperty]
    private bool _isLoading;

    /// <summary>状态提示。</summary>
    [ObservableProperty]
    private string _statusText = string.Empty;

    /// <summary>是否已有历史。</summary>
    public bool HasSessions => Sessions.Count > 0;

    /// <summary>是否选中了某个会话。</summary>
    public bool HasSelection => SelectedSession is not null;

    #endregion

    #region Events

    /// <summary>请求把某个历史任务的目标与参数送回扫描页。</summary>
    public event EventHandler<(IReadOnlyList<string> Targets, ScanOptions Options)>? RerunRequested;

    #endregion

    #region Commands

    /// <summary>重新载入列表。</summary>
    [RelayCommand]
    private async Task RefreshAsync()
    {
        IsLoading = true;
        try
        {
            var sessions = await _history.ListAsync();
            var previousId = SelectedSession?.Id ?? 0;

            Sessions.Clear();
            foreach (var session in sessions)
            {
                Sessions.Add(session);
            }

            OnPropertyChanged(nameof(HasSessions));

            // 列表项是重建出来的新实例，必须按 Id 重新绑定，否则预览会停留在已被替换的旧对象上。
            SelectedSession = Sessions.Count == 0
                ? null
                : Sessions.FirstOrDefault(item => item.Id == previousId) ?? Sessions[0];
        }
        catch (Exception ex)
        {
            StatusText = ex.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>删除选中会话。</summary>
    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (SelectedSession is not { Id: > 0 } session)
        {
            return;
        }

        await _history.DeleteAsync(session.Id);
        Sessions.Remove(session);
        SelectedSession = Sessions.FirstOrDefault();
        OnPropertyChanged(nameof(HasSessions));
    }

    /// <summary>清空全部历史。</summary>
    [RelayCommand]
    private async Task ClearAsync()
    {
        await _history.ClearAsync();
        Sessions.Clear();
        Preview.Clear();
        SelectedSession = null;
        AddedCount = 0;
        RemovedCount = 0;
        OnPropertyChanged(nameof(HasSessions));
    }

    /// <summary>把选中会话载入当前结果集。</summary>
    [RelayCommand]
    private async Task RestoreAsync()
    {
        if (SelectedSession is not { Id: > 0 } session)
        {
            return;
        }

        var results = await _history.LoadResultsAsync(session.Id);
        _store.Reset(results);
        StatusText = LF("L.Common.Items", results.Count);
    }

    /// <summary>重跑选中会话。</summary>
    [RelayCommand]
    private void Rerun()
    {
        if (SelectedSession is not { } session)
        {
            return;
        }

        RerunRequested?.Invoke(this, (session.Targets, session.Options.Clone()));
    }

    #endregion

    #region Handlers

    partial void OnSelectedSessionChanged(ScanSession? value)
    {
        OnPropertyChanged(nameof(HasSelection));

        if (value is not null)
        {
            _ = LoadPreviewAsync(value);
        }
    }

    public override void OnLanguageChanged() => StatusText = string.Empty;

    #endregion

    #region Helpers

    private async Task LoadPreviewAsync(ScanSession session)
    {
        Preview.Clear();
        AddedCount = 0;
        RemovedCount = 0;

        if (session.Id <= 0)
        {
            return;
        }

        try
        {
            var results = await _history.LoadResultsAsync(session.Id);
            foreach (var result in results)
            {
                Preview.Add(result);
            }

            var previous = await FindPreviousAsync(session);
            if (previous is null)
            {
                return;
            }

            var previousResults = await _history.LoadResultsAsync(previous.Id);
            var diff = AnalysisService.Diff(
                previousResults.Select(item => item.Host),
                results.Select(item => item.Host));

            AddedCount = diff.Added.Count;
            RemovedCount = diff.Removed.Count;
        }
        catch (Exception ex)
        {
            StatusText = ex.Message;
        }
    }

    /// <summary>找到同一组目标的上一次扫描。</summary>
    private async Task<ScanSession?> FindPreviousAsync(ScanSession session)
    {
        var candidates = Sessions
            .Where(item => item.Id < session.Id && item.Targets.Count == session.Targets.Count)
            .Where(item => item.Targets.SequenceEqual(session.Targets, StringComparer.OrdinalIgnoreCase))
            .OrderByDescending(item => item.Id)
            .ToList();

        return await Task.FromResult(candidates.FirstOrDefault());
    }

    #endregion
}
