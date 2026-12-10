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
/// 数据源页：provider-config.yaml 的可视化编辑。
/// </summary>
public sealed partial class ProvidersViewModel : ViewModelBase
{
    #region Fields

    private readonly IProviderConfigService _config;
    private readonly ISourceCatalogService _catalog;
    private readonly ISettingsService _settings;
    private readonly IDialogService _dialogs;

    #endregion

    #region Construction

    public ProvidersViewModel(
        IProviderConfigService config,
        ISourceCatalogService catalog,
        ISettingsService settings,
        IDialogService dialogs,
        ILocalizationService localization)
        : base(localization)
    {
        _config = config;
        _catalog = catalog;
        _settings = settings;
        _dialogs = dialogs;
        ConfigPath = _config.ResolvePath(_settings.Current.ProviderConfigPath);
    }

    #endregion

    #region Collections

    /// <summary>全部数据源条目。</summary>
    public ObservableCollection<ProviderEntry> Entries { get; } = [];

    /// <summary>按关键字过滤后的条目。</summary>
    public ObservableCollection<ProviderEntry> Filtered { get; } = [];

    #endregion

    #region Properties

    /// <summary>配置文件路径。</summary>
    [ObservableProperty]
    private string _configPath = string.Empty;

    /// <summary>搜索关键字。</summary>
    [ObservableProperty]
    private string _filterText = string.Empty;

    /// <summary>状态提示。</summary>
    [ObservableProperty]
    private string _statusText = string.Empty;

    /// <summary>是否正在读写。</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>已配置密钥的源数量。</summary>
    [ObservableProperty]
    private int _configuredCount;

    /// <summary>缺少密钥的源数量。</summary>
    [ObservableProperty]
    private int _missingCount;

    /// <summary>免密钥的源数量。</summary>
    [ObservableProperty]
    private int _keylessCount;

    /// <summary>引擎是否可用，不可用时无法读取源目录。</summary>
    [ObservableProperty]
    private bool _hasEngine;

    #endregion

    #region Commands

    /// <summary>重新读取配置与源目录。</summary>
    [RelayCommand]
    private async Task ReloadAsync()
    {
        IsBusy = true;
        try
        {
            var enginePath = _settings.Current.EnginePath;
            HasEngine = !string.IsNullOrWhiteSpace(enginePath) && System.IO.File.Exists(enginePath);

            var catalog = await _catalog.ListAsync(enginePath);
            var entries = await _config.LoadAsync(ConfigPath, catalog);

            Entries.Clear();
            foreach (var entry in entries)
            {
                Entries.Add(entry);
            }

            ApplyFilter();
            UpdateCounts();

            StatusText = HasEngine ? string.Empty : L("L.Provider.NeedEngine");
        }
        catch (Exception ex)
        {
            StatusText = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>写回配置文件。</summary>
    [RelayCommand]
    private async Task SaveAsync()
    {
        IsBusy = true;
        try
        {
            await _config.SaveAsync(ConfigPath, Entries);
            foreach (var entry in Entries)
            {
                entry.RefreshStatus();
            }

            UpdateCounts();
            StatusText = L("L.Provider.Saved");
        }
        catch (Exception ex)
        {
            StatusText = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>为指定数据源追加一个密钥输入框。</summary>
    [RelayCommand]
    private void AddKey(ProviderEntry? entry) => entry?.AddKey();

    /// <summary>移除密钥。</summary>
    [RelayCommand]
    private void RemoveKey(ProviderKeyItem? item)
    {
        if (item is null)
        {
            return;
        }

        var owner = Entries.FirstOrDefault(entry => entry.Keys.Contains(item));
        owner?.RemoveKey(item);
        owner?.RefreshStatus();
        UpdateCounts();
    }

    /// <summary>在资源管理器中定位配置文件。</summary>
    [RelayCommand]
    private void RevealConfig()
    {
        if (!string.IsNullOrWhiteSpace(ConfigPath))
        {
            _dialogs.RevealInExplorer(ConfigPath);
        }
    }

    #endregion

    #region Handlers

    partial void OnFilterTextChanged(string value) => ApplyFilter();

    public override void OnLanguageChanged()
    {
        if (!HasEngine)
        {
            StatusText = L("L.Provider.NeedEngine");
        }
    }

    #endregion

    #region Helpers

    private void ApplyFilter()
    {
        var keyword = FilterText.Trim();

        Filtered.Clear();
        foreach (var entry in Entries)
        {
            if (keyword.Length == 0 || entry.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                Filtered.Add(entry);
            }
        }
    }

    private void UpdateCounts()
    {
        ConfiguredCount = Entries.Count(entry => entry.Status == ProviderKeyStatus.Configured);
        MissingCount = Entries.Count(entry => entry.Status == ProviderKeyStatus.Missing);
        KeylessCount = Entries.Count(entry => entry.Status == ProviderKeyStatus.Keyless);
    }

    #endregion
}
