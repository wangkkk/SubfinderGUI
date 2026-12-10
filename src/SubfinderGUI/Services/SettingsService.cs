using System;
using System.IO;
using System.Text.Json;
using SubfinderGUI.Models;

namespace SubfinderGUI.Services;

/// <summary>
/// 用户设置的读写入口。
/// </summary>
public interface ISettingsService
{
    /// <summary>当前设置实例，UI 与各服务共享同一引用。</summary>
    AppSettings Current { get; }

    /// <summary>从磁盘载入设置，文件缺失时按默认值初始化并做一次引擎探测。</summary>
    void Load();

    /// <summary>写回磁盘。</summary>
    void Save();

    /// <summary>设置保存后触发，供界面刷新引擎状态等派生信息。</summary>
    event EventHandler? Changed;
}

/// <inheritdoc />
public sealed class SettingsService : ISettingsService
{
    #region Fields

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    #endregion

    #region Properties

    public AppSettings Current { get; private set; } = new();

    #endregion

    #region Public Methods

    public void Load()
    {
        AppPaths.EnsureCreated();

        if (!File.Exists(AppPaths.SettingsFile))
        {
            Current = CreateDefault();
            Save();
            return;
        }

        try
        {
            var json = File.ReadAllText(AppPaths.SettingsFile);
            Current = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions) ?? CreateDefault();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Current = CreateDefault();
        }
    }

    public void Save()
    {
        try
        {
            AppPaths.EnsureCreated();
            var json = JsonSerializer.Serialize(Current, SerializerOptions);
            File.WriteAllText(AppPaths.SettingsFile, json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 设置写失败不应中断使用，静默保留内存中的值。
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? Changed;

    #endregion

    #region Helpers

    private static AppSettings CreateDefault() => new()
    {
        EnginePath = ExecutableLocator.Find("subfinder.exe"),
        HttpxPath = ExecutableLocator.Find("httpx.exe"),
        NucleiPath = ExecutableLocator.Find("nuclei.exe"),
        ProviderConfigPath = AppPaths.DefaultProviderConfig,
        Theme = "Dark",
        Language = "zh-CN"
    };

    #endregion
}
