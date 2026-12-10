using Avalonia;

namespace SubfinderGUI;

/// <summary>
/// 应用入口。
/// </summary>
internal static class Program
{
    #region Entry Point

    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);

    #endregion

    #region App Builder

    /// <summary>
    /// 构建 Avalonia 应用实例，供桌面启动与设计器复用。
    /// </summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .WithInterFont()
        .LogToTrace();

    #endregion
}
