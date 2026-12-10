using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using SubfinderGUI.Services;
using SubfinderGUI.ViewModels;
using SubfinderGUI.Views;

namespace SubfinderGUI;

/// <summary>
/// 应用级资源、依赖注入容器与生命周期宿主。
/// </summary>
public partial class App : Application
{
    #region Properties

    /// <summary>全局服务容器。</summary>
    public static IServiceProvider Services { get; private set; } = null!;

    #endregion

    #region Lifecycle

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        var provider = BuildServiceProvider();
        Services = provider;

        var settings = provider.GetRequiredService<ISettingsService>();
        settings.Load();

        provider.GetRequiredService<IThemeService>().Apply(settings.Current.Theme);
        provider.GetRequiredService<ILocalizationService>().SetLanguage(settings.Current.Language);

        _ = provider.GetRequiredService<IHistoryStore>().InitializeAsync();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow
            {
                DataContext = provider.GetRequiredService<MainWindowViewModel>()
            };

            provider.GetRequiredService<IDialogService>().Attach(window);
            provider.GetRequiredService<IClipboardService>().Attach(window);
            provider.GetRequiredService<WindowNotificationService>().Attach(window);

            desktop.MainWindow = window;

            // 首屏之外的页面按需预取，避免首次进入时空白
            _ = provider.GetRequiredService<ProvidersViewModel>().ReloadCommand.ExecuteAsync(null);
            _ = provider.GetRequiredService<HistoryViewModel>().RefreshCommand.ExecuteAsync(null);
        }

        base.OnFrameworkInitializationCompleted();
    }

    #endregion

    #region Composition

    private static ServiceProvider BuildServiceProvider()
    {
        var services = new ServiceCollection();

        services.AddSingleton<IProcessRunner, ProcessRunner>();
        services.AddSingleton<ISubfinderService, SubfinderService>();
        services.AddSingleton<ISourceCatalogService, SourceCatalogService>();
        services.AddSingleton<IProviderConfigService, ProviderConfigService>();
        services.AddSingleton<IPipelineService, PipelineService>();
        services.AddSingleton<IHistoryStore, HistoryStore>();
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<ILocalizationService, LocalizationService>();
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<IClipboardService, ClipboardService>();
        services.AddSingleton<WindowNotificationService>();
        services.AddSingleton<INotificationService>(sp => sp.GetRequiredService<WindowNotificationService>());

        services.AddSingleton<ResultStore>();

        services.AddSingleton<ScanViewModel>();
        services.AddSingleton<AnalysisViewModel>();
        services.AddSingleton<PipelineViewModel>();
        services.AddSingleton<HistoryViewModel>();
        services.AddSingleton<ProvidersViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<MainWindowViewModel>();

        return services.BuildServiceProvider();
    }

    #endregion
}
