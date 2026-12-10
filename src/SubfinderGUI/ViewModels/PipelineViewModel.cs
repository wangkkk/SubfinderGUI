using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SubfinderGUI.Models;
using SubfinderGUI.Services;

namespace SubfinderGUI.ViewModels;

/// <summary>
/// 联动页：把结果投递给 httpx 或 nuclei，并把命中回写到结果集。
/// </summary>
public sealed partial class PipelineViewModel : ViewModelBase
{
    #region Constants

    private static readonly string[] SeverityOrder = ["info", "low", "medium", "high", "critical"];

    #endregion

    #region Fields

    private readonly IPipelineService _pipeline;
    private readonly ISettingsService _settings;
    private readonly ResultStore _store;
    private readonly IClipboardService _clipboard;
    private readonly Queue<PipelineHit> _buffer = new();
    private readonly Queue<string> _logQueue = new();
    private readonly System.Text.StringBuilder _logBuilder = new();
    private readonly DispatcherTimer _flushTimer;

    private CancellationTokenSource? _cancellation;

    #endregion

    #region Construction

    public PipelineViewModel(
        IPipelineService pipeline,
        ISettingsService settings,
        ResultStore store,
        IClipboardService clipboard,
        ILocalizationService localization)
        : base(localization)
    {
        _pipeline = pipeline;
        _settings = settings;
        _store = store;
        _clipboard = clipboard;

        _flushTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _flushTimer.Tick += (_, _) => Flush();

        _settings.Changed += (_, _) => RefreshToolState();
        RefreshToolState();
        RefreshCommandPreview();
    }

    #endregion

    #region Collections

    /// <summary>下游工具的输出。</summary>
    public ObservableCollection<PipelineHit> Hits { get; } = [];

    #endregion

    #region Properties

    /// <summary>当前工具。</summary>
    [ObservableProperty]
    private ToolKind _selectedTool = ToolKind.Httpx;

    /// <summary>投递范围：All / Selected / Alive / New。</summary>
    [ObservableProperty]
    private string _scopeKey = "All";

    /// <summary>并发数。</summary>
    [ObservableProperty]
    private int _threads = 50;

    /// <summary>每秒请求上限，0 表示不限制。</summary>
    [ObservableProperty]
    private int _rateLimit;

    /// <summary>nuclei 严重级别过滤。</summary>
    [ObservableProperty]
    private string _severity = "medium,high,critical";

    /// <summary>nuclei 模板标签。</summary>
    [ObservableProperty]
    private string _tags = string.Empty;

    /// <summary>是否正在运行。</summary>
    [ObservableProperty]
    private bool _isRunning;

    /// <summary>运行日志。</summary>
    [ObservableProperty]
    private string _logText = string.Empty;

    /// <summary>状态提示。</summary>
    [ObservableProperty]
    private string _statusText = string.Empty;

    /// <summary>命令预览。</summary>
    [ObservableProperty]
    private string _commandPreview = string.Empty;

    /// <summary>命中条数。</summary>
    [ObservableProperty]
    private int _hitCount;

    /// <summary>工具缺失提示，为空表示可用。</summary>
    [ObservableProperty]
    private string? _warning;

    /// <summary>是否存在工具缺失提示。</summary>
    public bool HasWarning => !string.IsNullOrEmpty(Warning);

    /// <summary>是否已有命中。</summary>
    public bool HasHits => HitCount > 0;

    /// <summary>是否选中 httpx。</summary>
    public bool IsHttpx => SelectedTool == ToolKind.Httpx;

    /// <summary>是否选中 nuclei。</summary>
    public bool IsNuclei => SelectedTool == ToolKind.Nuclei;

    /// <summary>当前工具是否可用。</summary>
    public bool HasTool => !string.IsNullOrWhiteSpace(CurrentExecutable) && File.Exists(CurrentExecutable);

    private string CurrentExecutable => SelectedTool == ToolKind.Httpx
        ? _settings.Current.HttpxPath
        : _settings.Current.NucleiPath;

    #endregion

    #region Commands

    /// <summary>切换工具。</summary>
    [RelayCommand]
    private void SelectTool(string? key)
    {
        SelectedTool = key == "Nuclei" ? ToolKind.Nuclei : ToolKind.Httpx;
        RefreshCommandPreview();
    }

    /// <summary>切换投递范围。</summary>
    [RelayCommand]
    private void SelectScope(string? key)
    {
        ScopeKey = string.IsNullOrWhiteSpace(key) ? "All" : key;
        RefreshCommandPreview();
    }

    /// <summary>执行下游工具。</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunAsync()
    {
        var hosts = CollectHosts();
        if (hosts.Count == 0)
        {
            StatusText = L("L.Pipe.NoTarget");
            return;
        }

        Hits.Clear();
        HitCount = 0;
        _cancellation = new CancellationTokenSource();
        IsRunning = true;
        StatusText = L("L.Status.Running");
        _flushTimer.Start();

        var request = new PipelineRequest(SelectedTool, CurrentExecutable, hosts, Threads, RateLimit, Severity, Tags);
        var token = _cancellation.Token;

        try
        {
            await Task.Run(async () =>
            {
                await foreach (var hit in _pipeline.RunAsync(request, AppendLog, token))
                {
                    lock (_buffer)
                    {
                        _buffer.Enqueue(hit);
                    }
                }
            }, token);

            StatusText = L("L.Status.Done");
        }
        catch (OperationCanceledException)
        {
            StatusText = L("L.Status.Stopped");
        }
        catch (Exception ex)
        {
            AppendLog($"[error] {ex.Message}");
            StatusText = L("L.Status.Error");
        }
        finally
        {
            _flushTimer.Stop();
            Flush();
            IsRunning = false;
            _cancellation?.Dispose();
            _cancellation = null;
        }
    }

    private bool CanRun() => !IsRunning && HasTool;

    /// <summary>停止。</summary>
    [RelayCommand]
    private void Stop() => _cancellation?.Cancel();

    /// <summary>把命中回写到结果集。</summary>
    [RelayCommand]
    private void Merge()
    {
        var merged = 0;

        foreach (var hit in Hits)
        {
            if (_store.Find(hit.Host) is not { } target)
            {
                continue;
            }

            if (SelectedTool == ToolKind.Httpx)
            {
                target.IsAlive = true;
                target.StatusCode = hit.StatusCode;
                target.Title = hit.Title;
                target.WebServer = hit.WebServer;
                target.Technologies = hit.Technologies;
            }
            else
            {
                target.FindingCount++;
                target.MaxSeverity = MaxSeverity(target.MaxSeverity, hit.Severity);
            }

            merged++;
        }

        StatusText = LF("L.Pipe.Merged", merged);
    }

    /// <summary>复制命令预览。</summary>
    [RelayCommand]
    private Task CopyCommandAsync() => _clipboard.SetTextAsync(CommandPreview);

    #endregion

    #region Handlers

    partial void OnSelectedToolChanged(ToolKind value)
    {
        OnPropertyChanged(nameof(IsHttpx));
        OnPropertyChanged(nameof(IsNuclei));
        OnPropertyChanged(nameof(HasTool));
        RefreshToolState();
        RefreshCommandPreview();
        RunCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsRunningChanged(bool value) => RunCommand.NotifyCanExecuteChanged();

    partial void OnThreadsChanged(int value) => RefreshCommandPreview();

    partial void OnRateLimitChanged(int value) => RefreshCommandPreview();

    partial void OnSeverityChanged(string value) => RefreshCommandPreview();

    partial void OnTagsChanged(string value) => RefreshCommandPreview();

    partial void OnWarningChanged(string? value) => OnPropertyChanged(nameof(HasWarning));

    partial void OnHitCountChanged(int value) => OnPropertyChanged(nameof(HasHits));

    public override void OnLanguageChanged()
    {
        RefreshToolState();
        RefreshCommandPreview();
    }

    #endregion

    #region Helpers

    private void RefreshToolState()
    {
        Warning = HasTool
            ? null
            : LF("L.Pipe.ToolMissing", SelectedTool == ToolKind.Httpx ? "httpx" : "nuclei");

        OnPropertyChanged(nameof(HasTool));
        RunCommand.NotifyCanExecuteChanged();
    }

    private void RefreshCommandPreview()
    {
        var placeholder = Path.Combine(AppPaths.TempDirectory, "targets.txt");
        var request = new PipelineRequest(
            SelectedTool,
            string.IsNullOrWhiteSpace(CurrentExecutable) ? (SelectedTool == ToolKind.Httpx ? "httpx" : "nuclei") : CurrentExecutable,
            ["..."],
            Threads,
            RateLimit,
            Severity,
            Tags);

        CommandPreview = _pipeline.BuildCommandLine(request, placeholder);
    }

    private IReadOnlyList<string> CollectHosts()
    {
        IEnumerable<SubdomainResult> source = _store.Results;

        source = ScopeKey switch
        {
            "Alive" => source.Where(result => result.IsAlive),
            "New" => source.Where(result => _store.IsNew(result.Host)),
            "Selected" => _store.Selected is null ? [] : [ _store.Selected ],
            _ => source
        };

        return source.Select(result => result.Host).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private void Flush()
    {
        var hits = new List<PipelineHit>();
        lock (_buffer)
        {
            while (_buffer.TryDequeue(out var hit))
            {
                hits.Add(hit);
            }
        }

        foreach (var hit in hits)
        {
            Hits.Add(hit);
        }

        if (hits.Count > 0)
        {
            HitCount += hits.Count;
            StatusText = LF("L.Pipe.Summary", HitCount);
        }

        if (_logQueue.Count > 0)
        {
            while (_logQueue.TryDequeue(out var line))
            {
                _logBuilder.AppendLine(line);
            }

            if (_logBuilder.Length > 120_000)
            {
                _logBuilder.Remove(0, _logBuilder.Length - 60_000);
            }

            LogText = _logBuilder.ToString();
        }
    }

    private void AppendLog(string line) => _logQueue.Enqueue($"[{DateTime.Now:HH:mm:ss}] {line}");

    private static string? MaxSeverity(string? current, string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return current;
        }

        var currentRank = current is null ? -1 : Array.IndexOf(SeverityOrder, current.ToLowerInvariant());
        var candidateRank = Array.IndexOf(SeverityOrder, candidate.ToLowerInvariant());

        return candidateRank > currentRank ? candidate.ToLowerInvariant() : current;
    }

    #endregion
}
