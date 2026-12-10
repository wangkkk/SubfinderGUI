using System;
using System.IO;

namespace SubfinderGUI.Services;

/// <summary>
/// 应用使用的固定路径。所有可写数据集中在用户漫游目录，避免污染安装位置。
/// </summary>
public static class AppPaths
{
    #region Paths

    /// <summary>应用数据根目录。</summary>
    public static string RootDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SubfinderGUI");

    /// <summary>设置文件路径。</summary>
    public static string SettingsFile => Path.Combine(RootDirectory, "settings.json");

    /// <summary>历史数据库路径。</summary>
    public static string DatabaseFile => Path.Combine(RootDirectory, "history.db");

    /// <summary>临时文件目录，用于存放目标列表与工具输出。</summary>
    public static string TempDirectory => Path.Combine(Path.GetTempPath(), "SubfinderGUI");

    /// <summary>subfinder 默认的 provider-config.yaml 位置。</summary>
    public static string DefaultProviderConfig => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "subfinder",
        "provider-config.yaml");

    #endregion

    #region Public Methods

    /// <summary>确保目录存在。</summary>
    public static void EnsureCreated()
    {
        Directory.CreateDirectory(RootDirectory);
        Directory.CreateDirectory(TempDirectory);
    }

    #endregion
}

/// <summary>
/// 可执行文件定位，优先查 PATH，再回退到常见安装目录。
/// </summary>
public static class ExecutableLocator
{
    #region Fields

    private static readonly string[] KnownToolDirectories =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "go", "bin"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "bin"),
        @"C:\ProgramData\chocolatey\bin"
    ];

    #endregion

    #region Public Methods

    /// <summary>在 PATH 与常见目录中查找可执行文件，找不到返回空字符串。</summary>
    public static string Find(string fileName)
    {
        var fromPath = SearchPath(fileName);
        if (!string.IsNullOrEmpty(fromPath))
        {
            return fromPath;
        }

        foreach (var directory in KnownToolDirectories)
        {
            var candidate = Path.Combine(directory, fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return string.Empty;
    }

    #endregion

    #region Helpers

    private static string SearchPath(string fileName)
    {
        var pathVariable = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathVariable))
        {
            return string.Empty;
        }

        foreach (var directory in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(directory.Trim(), fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch (ArgumentException)
            {
                // PATH 中存在非法字符时跳过该条目。
            }
        }

        return string.Empty;
    }

    #endregion
}
