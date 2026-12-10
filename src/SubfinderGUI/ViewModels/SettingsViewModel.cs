using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SubfinderGUI.Services;

namespace SubfinderGUI.ViewModels;

/// <summary>
/// 设置页：引擎路径、外观与数据目录。
/// </summary>
public sealed partial class SettingsViewModel : ViewModelBase
{
    #region Fields

    private readonly ISettingsService _settings;
    private readonly IThemeService _themeService;
    private readonly IProcessRunner _processRunner;
    private readonly IDialogService _dialogs;
    private bool _loading;

    #endregion

    #region Construction

    public SettingsViewModel(
        ISettingsService settings,
        IThemeService theme,
        IProcessRunner processRunner,
        IDialogService dialogs,
        ILocalizationService localization)
        : base(localization)
    {
        _settings = settings;
        _themeService = theme;
        _processRunner = processRunner;
        _dialogs = dialogs;

        Load();
    }

    #endregion

    #region Properties

    /// <summary>subfinder 路径。</summary>
    [ObservableProperty]
    private string _enginePath = string.Empty;

    /// <summary>httpx 路径。</summary>
    [ObservableProperty]
    private string _httpxPath = string.Empty;

    /// <summary>nuclei 路径。</summary>
    [ObservableProperty]
    private string _nucleiPath = string.Empty;

    /// <summary>provider-config.yaml 路径。</summary>
    [ObservableProperty]
    private string _providerConfigPath = string.Empty;

    /// <summary>当前主题。</summary>
    [ObservableProperty]
    private string _theme = "Dark";

    /// <summary>当前语言。</summary>
    [ObservableProperty]
    private string _language = "zh-CN";

    /// <summary>扫描结束后是否闪烁任务栏提醒。</summary>
    [ObservableProperty]
    private bool _notifyOnFinish = true;

    /// <summary>subfinder 检测结果。</summary>
    [ObservableProperty]
    private string _engineStatus = string.Empty;

    /// <summary>httpx 检测结果。</summary>
    [ObservableProperty]
    private string _httpxStatus = string.Empty;

    /// <summary>nuclei 检测结果。</summary>
    [ObservableProperty]
    private string _nucleiStatus = string.Empty;

    /// <summary>数据目录。</summary>
    public string DataFolder => AppPaths.RootDirectory;

    /// <summary>可选语言。</summary>
    public IReadOnlyList<LanguageOption> Languages => Localization.Languages;

    #endregion

    #region Commands

    /// <summary>浏览 subfinder。</summary>
    [RelayCommand]
    private async Task BrowseEngineAsync() => EnginePath = await _dialogs.PickExecutableAsync(L("L.Settings.Subfinder")) ?? EnginePath;

    /// <summary>浏览 httpx。</summary>
    [RelayCommand]
    private async Task BrowseHttpxAsync() => HttpxPath = await _dialogs.PickExecutableAsync(L("L.Settings.Httpx")) ?? HttpxPath;

    /// <summary>浏览 nuclei。</summary>
    [RelayCommand]
    private async Task BrowseNucleiAsync() => NucleiPath = await _dialogs.PickExecutableAsync(L("L.Settings.Nuclei")) ?? NucleiPath;

    /// <summary>检测 subfinder 是否可执行。</summary>
    [RelayCommand]
    private async Task VerifyEngineAsync() => EngineStatus = await ProbeAsync(EnginePath);

    /// <summary>检测 httpx 是否可执行。</summary>
    [RelayCommand]
    private async Task VerifyHttpxAsync() => HttpxStatus = await ProbeAsync(HttpxPath);

    /// <summary>检测 nuclei 是否可执行。</summary>
    [RelayCommand]
    private async Task VerifyNucleiAsync() => NucleiStatus = await ProbeAsync(NucleiPath);

    /// <summary>打开数据目录。</summary>
    [RelayCommand]
    private void OpenDataFolder()
    {
        AppPaths.EnsureCreated();
        _dialogs.RevealInExplorer(AppPaths.SettingsFile);
    }

    /// <summary>切换主题。</summary>
    [RelayCommand]
    private void SelectTheme(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        Theme = value;
        _themeService.Apply(value);
        _settings.Current.Theme = value;
        _settings.Save();
    }

    /// <summary>切换语言。</summary>
    [RelayCommand]
    private void SelectLanguage(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        Language = value;
        Localization.SetLanguage(value);
        _settings.Current.Language = value;
        _settings.Save();
    }

    #endregion

    #region Handlers

    partial void OnEnginePathChanged(string value) => Persist(path => _settings.Current.EnginePath = path, value);

    partial void OnHttpxPathChanged(string value) => Persist(path => _settings.Current.HttpxPath = path, value);

    partial void OnNucleiPathChanged(string value) => Persist(path => _settings.Current.NucleiPath = path, value);

    partial void OnProviderConfigPathChanged(string value) => Persist(path => _settings.Current.ProviderConfigPath = path, value);

    partial void OnNotifyOnFinishChanged(bool value)
    {
        if (_loading)
        {
            return;
        }

        _settings.Current.NotifyOnFinish = value;
        _settings.Save();
    }

    #endregion

    #region Helpers

    /// <summary>载入设置到界面。</summary>
    public void Load()
    {
        _loading = true;
        try
        {
            var current = _settings.Current;
            EnginePath = current.EnginePath;
            HttpxPath = current.HttpxPath;
            NucleiPath = current.NucleiPath;
            ProviderConfigPath = current.ProviderConfigPath;
            Theme = current.Theme;
            Language = current.Language;
            NotifyOnFinish = current.NotifyOnFinish;
        }
        finally
        {
            _loading = false;
        }
    }

    private void Persist(Action<string> setter, string value)
    {
        if (_loading)
        {
            return;
        }

        setter(value);
        _settings.Save();
    }

    private async Task<string> ProbeAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return L("L.Settings.VerifyFailed");
        }

        try
        {
            var result = await _processRunner.RunAsync(new ProcessRequest(path, ["-version"]));
            var text = (result.StandardOutput + " " + result.StandardError).Trim();
            var line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();

            return string.IsNullOrWhiteSpace(line)
                ? L("L.Settings.VerifyFailed")
                : LF("L.Settings.Verified", line);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return L("L.Settings.VerifyFailed");
        }
    }

    #endregion
}
