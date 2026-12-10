using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SubfinderGUI.Models;
using SubfinderGUI.Services;

namespace SubfinderGUI.ViewModels;

/// <summary>
/// 扫描页：目标输入、参数编排、结果流式呈现。
/// </summary>
public sealed partial class ScanViewModel : ViewModelBase
{
    #region Fields

    private readonly ISubfinderService _subfinder;
    private readonly ISettingsService _settings;
    private readonly IHistoryStore _history;
    private readonly IDialogService _dialogs;
    private readonly IClipboardService _clipboard;
    private readonly INotificationService _notifications;
    private readonly ResultStore _store;

    private readonly List<SubdomainResult> _buffer = [];
    private readonly Lock _bufferGate = new();
    private readonly Queue<string> _logQueue = new();
    private readonly StringBuilder _logBuilder = new();
    private readonly DispatcherTimer _flushTimer;
    private readonly Stopwatch _clock = new();

    private CancellationTokenSource? _cancellation;
    private IReadOnlyList<string> _activeTargets = [];
    private DateTimeOffset _startedAt = DateTimeOffset.Now;
    private bool _applyingPreset;

    #endregion

    #region Construction

    public ScanViewModel(
        ISubfinderService subfinder,
        ISettingsService settings,
        IHistoryStore history,
        IDialogService dialogs,
        IClipboardService clipboard,
        INotificationService notifications,
        ResultStore store,
        ILocalizationService localization)
        : base(localization)
    {
        _subfinder = subfinder;
        _settings = settings;
        _history = history;
        _dialogs = dialogs;
        _clipboard = clipboard;
        _notifications = notifications;
        _store = store;

        _flushTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _flushTimer.Tick += (_, _) => Flush();

        Options.PropertyChanged += OnOptionChanged;
        _settings.Changed += (_, _) => OnSettingsChanged();
        _store.Changed += (_, _) => OnResultsChanged();
        _store.Reloaded += OnStoreReloaded;

        TargetsText = _settings.Current.LastTargets;
        StatusText = BuildStatusText();
        RefreshTargetSummary();
        OnResultsChanged();
        RefreshCommandPreview();
    }

    #endregion

    #region Properties

    /// <summary>结果集，供分析页与联动页共享。</summary>
    public ResultStore Store => _store;

    /// <summary>当前筛选后展示的结果。</summary>
    public ObservableCollection<SubdomainResult> VisibleResults { get; } = [];

    /// <summary>扫描参数，直接绑定到界面。</summary>
    public ScanOptions Options { get; } = ScanOptions.CreateFast();

    /// <summary>目标输入框内容。</summary>
    [ObservableProperty]
    private string _targetsText = string.Empty;

    /// <summary>有效目标数量。</summary>
    [ObservableProperty]
    private int _targetCount;

    /// <summary>无效输入数量。</summary>
    [ObservableProperty]
    private int _invalidCount;

    /// <summary>当前预设标识。</summary>
    [ObservableProperty]
    private string _presetKey = "Fast";

    /// <summary>是否正在扫描。</summary>
    [ObservableProperty]
    private bool _isRunning;

    /// <summary>扫描状态。</summary>
    [ObservableProperty]
    private ScanStatus _status = ScanStatus.Ready;

    /// <summary>状态文案。</summary>
    [ObservableProperty]
    private string _statusText = string.Empty;

    /// <summary>已运行时长。</summary>
    [ObservableProperty]
    private string _elapsed = "00:00";

    /// <summary>结果搜索关键字。</summary>
    [ObservableProperty]
    private string _searchText = string.Empty;

    /// <summary>运行日志。</summary>
    [ObservableProperty]
    private string _logText = string.Empty;

    /// <summary>等价命令行预览。</summary>
    [ObservableProperty]
    private string _commandPreview = string.Empty;

    /// <summary>本轮新增条数。</summary>
    [ObservableProperty]
    private int _newCount;

    /// <summary>是否已有结果。</summary>
    [ObservableProperty]
    private bool _hasResults;

    /// <summary>目标统计文本。</summary>
    [ObservableProperty]
    private string _targetSummary = string.Empty;

    /// <summary>无效输入提示，无无效输入时为空。</summary>
    [ObservableProperty]
    private string _invalidSummary = string.Empty;

    /// <summary>结果统计文本。</summary>
    [ObservableProperty]
    private string _resultSummary = string.Empty;

    /// <summary>日志面板是否展开。</summary>
    [ObservableProperty]
    private bool _isLogVisible;

    /// <summary>高级参数是否展开。</summary>
    [ObservableProperty]
    private bool _isAdvancedVisible;

    /// <summary>引擎路径是否可用。</summary>
    public bool HasEngine => !string.IsNullOrWhiteSpace(EnginePath) && File.Exists(EnginePath);

    /// <summary>结果总数。</summary>
    public int ResultCount => _store.Count;

    /// <summary>引擎路径。</summary>
    private string EnginePath => _settings.Current.EnginePath;

    #endregion

    #region Commands

    /// <summary>开始扫描。</summary>
    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        var targets = ParseTargets();
        if (targets.Count == 0 || !HasEngine)
        {
            return;
        }

        _activeTargets = targets;
        _startedAt = DateTimeOffset.Now;
        _store.MarkBaseline();
        NewCount = 0;
        _cancellation = new CancellationTokenSource();
        _clock.Restart();
        IsRunning = true;
        Status = ScanStatus.Running;
        _flushTimer.Start();

        AppendLog($"[start] targets={targets.Count} preset={PresetKey}");
        SaveLastTargets();

        var request = new ScanRequest(EnginePath, Options.Clone(), targets, ResolveProviderConfig());
        var token = _cancellation.Token;

        try
        {
            await Task.Run(async () =>
            {
                await foreach (var result in _subfinder.EnumerateAsync(request, AppendLog, token))
                {
                    lock (_bufferGate)
                    {
                        _buffer.Add(result);
                    }
                }
            }, token);

            Status = ScanStatus.Completed;
        }
        catch (OperationCanceledException)
        {
            Status = ScanStatus.Stopped;
        }
        catch (Exception ex)
        {
            AppendLog($"[error] {ex.Message}");
            Status = ScanStatus.Failed;
        }
        finally
        {
            _flushTimer.Stop();
            Flush();
            _clock.Stop();
            IsRunning = false;
            _cancellation?.Dispose();
            _cancellation = null;
            await PersistSessionAsync();

            if (_settings.Current.NotifyOnFinish)
            {
                _notifications.NotifyScanFinished();
            }
        }
    }

    private bool CanStart() => !IsRunning && TargetCount > 0 && HasEngine;

    /// <summary>停止扫描。</summary>
    [RelayCommand]
    private void Stop()
    {
        if (_cancellation is { IsCancellationRequested: false })
        {
            _cancellation.Cancel();
        }
    }

    /// <summary>清空目标。</summary>
    [RelayCommand]
    private void ClearTargets() => TargetsText = string.Empty;

    /// <summary>从文件导入目标。</summary>
    [RelayCommand]
    private async Task ImportTargetsAsync()
    {
        var path = await _dialogs.PickTextFileAsync(L("L.Scan.Import"));
        if (path is null)
        {
            return;
        }

        try
        {
            var content = await File.ReadAllTextAsync(path);
            TargetsText = string.IsNullOrWhiteSpace(TargetsText)
                ? content
                : TargetsText.TrimEnd() + Environment.NewLine + content;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppendLog($"[error] {ex.Message}");
        }
    }

    /// <summary>导出结果，格式由用户选择的扩展名决定。</summary>
    [RelayCommand]
    private async Task ExportAsync()
    {
        if (_store.Count == 0)
        {
            return;
        }

        var path = await _dialogs.PickDataFileAsync(
            L("L.Scan.Export"),
            $"subdomains-{DateTime.Now:yyyyMMdd-HHmm}");

        if (path is null)
        {
            return;
        }

        var kind = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".csv" => ExportFormat.Csv,
            ".jsonl" => ExportFormat.Jsonl,
            _ => ExportFormat.Txt
        };

        await ExportService.ExportAsync(path, kind, _store.Snapshot());
        AppendLog($"[export] {path}");
        Flush();
    }

    /// <summary>复制全部主机名。</summary>
    [RelayCommand]
    private async Task CopyAllAsync()
    {
        if (_store.Count == 0)
        {
            return;
        }

        await _clipboard.SetTextAsync(string.Join(Environment.NewLine, _store.Results.Select(result => result.Host)));
    }

    /// <summary>复制等价命令。</summary>
    [RelayCommand]
    private Task CopyCommandAsync() => _clipboard.SetTextAsync(CommandPreview);

    /// <summary>复制单个主机名。</summary>
    [RelayCommand]
    private Task CopyHostAsync(SubdomainResult? result) =>
        result is null ? Task.CompletedTask : _clipboard.SetTextAsync(result.Host);

    #endregion

    #region Preset Handling

    /// <summary>切换预设。</summary>
    [RelayCommand]
    private void ApplyPreset(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        _applyingPreset = true;
        try
        {
            var preset = key switch
            {
                "Deep" => ScanOptions.CreateDeep(),
                "Free" => ScanOptions.CreateKeyless(),
                _ => ScanOptions.CreateFast()
            };

            Options.ApplyFrom(preset);
            PresetKey = key;
        }
        finally
        {
            _applyingPreset = false;
        }

        RefreshCommandPreview();
    }

    #endregion

    #region Pipeline

    private void OnOptionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (!_applyingPreset)
        {
            PresetKey = "Custom";
        }

        RefreshCommandPreview();
    }

    partial void OnTargetsTextChanged(string value)
    {
        RefreshTargetSummary();
        RefreshCommandPreview();
        StartCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsRunningChanged(bool value)
    {
        StartCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
    }

    partial void OnStatusChanged(ScanStatus value) => StatusText = BuildStatusText();

    partial void OnSearchTextChanged(string value) => RefreshVisible();

    /// <summary>设置变更后刷新引擎相关状态。</summary>
    public void OnSettingsChanged()
    {
        OnPropertyChanged(nameof(HasEngine));
        RefreshCommandPreview();
        StartCommand.NotifyCanExecuteChanged();
    }

    /// <summary>语言切换后刷新自持文本。</summary>
    public override void OnLanguageChanged()
    {
        StatusText = BuildStatusText();
        RefreshTargetSummary();
        OnResultsChanged();
    }

    /// <summary>结果集变化后同步派生状态。</summary>
    private void OnResultsChanged()
    {
        OnPropertyChanged(nameof(ResultCount));
        HasResults = _store.Count > 0;
        ResultSummary = LF("L.Common.Items", _store.Count);

        if (_store.Count == 0)
        {
            VisibleResults.Clear();
        }
    }

    /// <summary>结果集被整体替换（载入历史或清空）后重建可见列表。</summary>
    private void OnStoreReloaded(object? sender, EventArgs e)
    {
        NewCount = 0;
        RefreshVisible();
        OnResultsChanged();
    }

    /// <summary>切换数据源模式。</summary>
    [RelayCommand]
    private void SetSourceMode(string? mode) => Options.SourceMode = mode switch
    {
        "Include" => SourceMode.Include,
        "Exclude" => SourceMode.Exclude,
        _ => SourceMode.All
    };

    /// <summary>展开或收起日志面板。</summary>
    [RelayCommand]
    private void ToggleLog() => IsLogVisible = !IsLogVisible;

    /// <summary>把历史任务的目标与参数载入当前页。</summary>
    public void LoadFrom(IReadOnlyList<string> targets, ScanOptions options)
    {
        TargetsText = string.Join(Environment.NewLine, targets);
        _applyingPreset = true;
        try
        {
            Options.ApplyFrom(options);
        }
        finally
        {
            _applyingPreset = false;
        }

        PresetKey = "Custom";
        RefreshCommandPreview();
    }

    /// <summary>结果集被外部替换后刷新可见列表。</summary>
    public void RefreshResults() => RefreshVisible();

    #endregion

    #region Helpers

    /// <summary>把缓冲区与日志刷到界面，由定时器驱动以降低高吞吐时的渲染压力。</summary>
    private void Flush()
    {
        List<SubdomainResult> batch;
        lock (_bufferGate)
        {
            if (_buffer.Count == 0 && _logQueue.Count == 0)
            {
                UpdateElapsed();
                return;
            }

            batch = [.. _buffer];
            _buffer.Clear();
        }

        if (batch.Count > 0)
        {
            var added = _store.AddRange(batch);
            NewCount += added.Count;

            if (string.IsNullOrWhiteSpace(SearchText))
            {
                foreach (var item in added)
                {
                    VisibleResults.Add(item);
                }
            }
            else
            {
                RefreshVisible();
            }
        }

        DrainLog();
        UpdateElapsed();
    }

    private void DrainLog()
    {
        if (_logQueue.Count == 0)
        {
            return;
        }

        while (_logQueue.TryDequeue(out var line))
        {
            _logBuilder.AppendLine(line);
        }

        if (_logBuilder.Length > 160_000)
        {
            _logBuilder.Remove(0, _logBuilder.Length - 80_000);
        }

        LogText = _logBuilder.ToString();
    }

    private void UpdateElapsed()
    {
        if (!_clock.IsRunning && !IsRunning)
        {
            return;
        }

        Elapsed = _clock.Elapsed.ToString(@"mm\:ss");
    }

    private void AppendLog(string line) => _logQueue.Enqueue($"[{DateTime.Now:HH:mm:ss}] {line}");

    private void RefreshVisible()
    {
        var keyword = SearchText.Trim();

        VisibleResults.Clear();
        foreach (var result in _store.Results)
        {
            if (keyword.Length == 0 ||
                result.Host.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                result.SourceDisplay.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                (result.Ip?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false))
            {
                VisibleResults.Add(result);
            }
        }
    }

    private void RefreshTargetSummary()
    {
        var (valid, invalid) = CountTargets(TargetsText);
        TargetCount = valid;
        InvalidCount = invalid;
        TargetSummary = LF("L.Scan.TargetCount", valid);
        InvalidSummary = invalid > 0 ? LF("L.Scan.InvalidCount", invalid) : string.Empty;
    }

    private static (int Valid, int Invalid) CountTargets(string text)
    {
        var valid = 0;
        var invalid = 0;

        foreach (var token in SplitTargets(text))
        {
            if (DomainValidator.IsValid(DomainValidator.Normalize(token)))
            {
                valid++;
            }
            else
            {
                invalid++;
            }
        }

        return (valid, invalid);
    }

    private IReadOnlyList<string> ParseTargets() => SplitTargets(TargetsText)
        .Select(DomainValidator.Normalize)
        .Where(DomainValidator.IsValid)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    private static IEnumerable<string> SplitTargets(string text) => text.Split(
        ['\r', '\n', ',', ';', '\t', ' '],
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private void RefreshCommandPreview()
    {
        var targets = ParseTargets();
        var arguments = SubfinderCommandBuilder.Build(Options, targets, ResolveProviderConfig());
        CommandPreview = SubfinderCommandBuilder.ToDisplay(string.IsNullOrWhiteSpace(EnginePath) ? "subfinder" : EnginePath, arguments);
    }

    private string? ResolveProviderConfig() => string.IsNullOrWhiteSpace(_settings.Current.ProviderConfigPath)
        ? null
        : _settings.Current.ProviderConfigPath;

    private string BuildStatusText() => Status switch
    {
        ScanStatus.Running => L("L.Status.Running"),
        ScanStatus.Completed => L("L.Status.Done"),
        ScanStatus.Stopped => L("L.Status.Stopped"),
        ScanStatus.Failed => L("L.Status.Error"),
        _ => L("L.Status.Ready")
    };

    private void SaveLastTargets()
    {
        _settings.Current.LastTargets = TargetsText;
        _settings.Save();
    }

    private async Task PersistSessionAsync()
    {
        if (_store.Count == 0)
        {
            return;
        }

        try
        {
            var session = new ScanSession
            {
                StartedAt = _startedAt,
                FinishedAt = DateTimeOffset.Now,
                Targets = _activeTargets,
                Options = Options.Clone(),
                Status = Status
            };

            foreach (var result in _store.Snapshot())
            {
                session.Results.Add(result);
            }

            session.ResultCount = session.Results.Count;

            await _history.SaveAsync(session);
            SessionPersisted?.Invoke(this, session);
        }
        catch (Exception ex)
        {
            AppendLog($"[error] history: {ex.Message}");
            Flush();
        }
    }

    /// <summary>扫描落库完成后触发，供历史页刷新。</summary>
    public event EventHandler<ScanSession>? SessionPersisted;

    #endregion
}
