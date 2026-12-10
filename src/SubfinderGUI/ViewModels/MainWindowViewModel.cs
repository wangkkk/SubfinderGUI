using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SubfinderGUI.Services;

namespace SubfinderGUI.ViewModels;

/// <summary>
/// 主窗口：承载导航与页面切换，并作为跨页面事件的汇合点。
/// </summary>
public sealed partial class MainWindowViewModel : ViewModelBase
{
    #region Fields

    private readonly ISettingsService _settings;
    private readonly IThemeService _theme;
    private readonly ISubfinderService _subfinder;

    private readonly ScanViewModel _scan;
    private readonly AnalysisViewModel _analysis;
    private readonly PipelineViewModel _pipeline;
    private readonly HistoryViewModel _history;
    private readonly ProvidersViewModel _providers;
    private readonly SettingsViewModel _settingsPage;

    private string _lastProbedPath = string.Empty;

    #endregion

    #region Construction

    public MainWindowViewModel(
        ISettingsService settings,
        IThemeService theme,
        ISubfinderService subfinder,
        ScanViewModel scan,
        AnalysisViewModel analysis,
        PipelineViewModel pipeline,
        HistoryViewModel history,
        ProvidersViewModel providers,
        SettingsViewModel settingsPage,
        ILocalizationService localization)
        : base(localization)
    {
        _settings = settings;
        _theme = theme;
        _subfinder = subfinder;
        _scan = scan;
        _analysis = analysis;
        _pipeline = pipeline;
        _history = history;
        _providers = providers;
        _settingsPage = settingsPage;

        BuildNavigation(0);

        _history.RerunRequested += OnRerunRequested;
        _scan.SessionPersisted += OnSessionPersisted;
        _settings.Changed += OnSettingsChanged;
        Localization.LanguageChanged += OnLanguageChanged;

        IsDark = _settings.Current.Theme != "Light";
        LanguageLabel = _settings.Current.Language == "zh-CN" ? "EN" : "中";

        _ = RefreshEngineAsync();
    }

    #endregion

    #region Collections

    /// <summary>导航项。</summary>
    public ObservableCollection<NavItem> NavItems { get; } = [];

    #endregion

    #region Properties

    /// <summary>当前导航项。</summary>
    [ObservableProperty]
    private NavItem? _selectedNav;

    /// <summary>当前页面。</summary>
    [ObservableProperty]
    private ViewModelBase? _currentPage;

    /// <summary>引擎版本标识。</summary>
    [ObservableProperty]
    private string _engineText = "—";

    /// <summary>引擎是否可用。</summary>
    [ObservableProperty]
    private bool _engineReady;

    /// <summary>当前是否深色主题。</summary>
    [ObservableProperty]
    private bool _isDark = true;

    /// <summary>语言切换按钮文本。</summary>
    [ObservableProperty]
    private string _languageLabel = "EN";

    /// <summary>应用版本，形如 <c>v1.0.0</c>，取自程序集元数据。</summary>
    public string AppVersion =>
        "v" + (typeof(MainWindowViewModel).Assembly.GetName().Version?.ToString(3) ?? "1.0.0");

    #endregion

    #region Commands

    /// <summary>在深色与浅色之间切换。</summary>
    [RelayCommand]
    private void ToggleTheme()
    {
        var next = IsDark ? "Light" : "Dark";

        IsDark = !IsDark;
        _theme.Apply(next);
        _settings.Current.Theme = next;
        _settings.Save();
        _settingsPage.Load();
    }

    /// <summary>在中文与英文之间切换。</summary>
    [RelayCommand]
    private void ToggleLanguage()
    {
        var next = _settings.Current.Language == "zh-CN" ? "en" : "zh-CN";

        _settings.Current.Language = next;
        Localization.SetLanguage(next);
        _settings.Save();
        _settingsPage.Load();
    }

    #endregion

    #region Handlers

    partial void OnSelectedNavChanged(NavItem? value) => CurrentPage = value?.Page;

    private void OnRerunRequested(object? sender, (System.Collections.Generic.IReadOnlyList<string> Targets, Models.ScanOptions Options) payload)
    {
        _scan.LoadFrom(payload.Targets, payload.Options);
        SelectedNav = NavItems.Count > 0 ? NavItems[0] : SelectedNav;
    }

    private async void OnSessionPersisted(object? sender, Models.ScanSession session)
    {
        try
        {
            await _history.RefreshCommand.ExecuteAsync(null);
        }
        catch (Exception)
        {
            // 历史刷新失败不影响主流程。
        }
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        if (_settings.Current.EnginePath != _lastProbedPath)
        {
            _ = RefreshEngineAsync();
        }
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        var index = SelectedNav is null ? 0 : NavItems.IndexOf(SelectedNav);
        BuildNavigation(index);

        LanguageLabel = Localization.Current == "zh-CN" ? "EN" : "中";

        foreach (var page in new ViewModelBase[] { _scan, _analysis, _pipeline, _history, _providers, _settingsPage })
        {
            page.OnLanguageChanged();
        }
    }

    #endregion

    #region Helpers

    private void BuildNavigation(int index)
    {
        NavItems.Clear();
        NavItems.Add(new NavItem(L("L.Nav.Scan"), "Icon.Scan", ResolveIcon("Icon.Scan"), _scan));
        NavItems.Add(new NavItem(L("L.Nav.Analysis"), "Icon.Analysis", ResolveIcon("Icon.Analysis"), _analysis));
        NavItems.Add(new NavItem(L("L.Nav.Pipeline"), "Icon.Pipeline", ResolveIcon("Icon.Pipeline"), _pipeline));
        NavItems.Add(new NavItem(L("L.Nav.History"), "Icon.History", ResolveIcon("Icon.History"), _history));
        NavItems.Add(new NavItem(L("L.Nav.Providers"), "Icon.Source", ResolveIcon("Icon.Source"), _providers));
        NavItems.Add(new NavItem(L("L.Nav.Settings"), "Icon.Settings", ResolveIcon("Icon.Settings"), _settingsPage));

        SelectedNav = NavItems[Math.Clamp(index, 0, NavItems.Count - 1)];
    }

    /// <summary>从应用资源中取出图标几何，避免在模板里做类型转换。</summary>
    private static Avalonia.Media.Geometry? ResolveIcon(string key) =>
        Avalonia.Application.Current?.TryFindResource(key, out var resource) == true
            ? resource as Avalonia.Media.Geometry
            : null;

    private async Task RefreshEngineAsync()
    {
        var path = _settings.Current.EnginePath;
        _lastProbedPath = path;

        var info = await _subfinder.ProbeAsync(path);
        EngineReady = info is not null;
        EngineText = info is null ? "—" : $"v{info.Version}";
    }

    #endregion
}
