using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace SubfinderGUI.Services;

/// <summary>
/// 可选语言。
/// </summary>
public sealed record LanguageOption(string Code, string DisplayName);

/// <summary>
/// 界面文案访问入口。XAML 使用 <c>DynamicResource</c> 取文案，代码使用索引器取文案。
/// </summary>
public interface ILocalizationService
{
    /// <summary>当前语言代码。</summary>
    string Current { get; }

    /// <summary>支持的语言列表。</summary>
    IReadOnlyList<LanguageOption> Languages { get; }

    /// <summary>语言切换完成后触发，供视图模型刷新自持文本。</summary>
    event EventHandler? LanguageChanged;

    /// <summary>按键取值，缺失时返回键名本身以便定位。</summary>
    string this[string key] { get; }

    /// <summary>取值并格式化。</summary>
    string Format(string key, params object?[] arguments);

    /// <summary>切换语言并替换已合并的资源字典。</summary>
    void SetLanguage(string code);
}

/// <inheritdoc />
public sealed class LocalizationService : ILocalizationService
{
    #region Fields

    private const string DefaultLanguage = "zh-CN";
    private const string ResourcePathFormat = "avares://SubfinderGUI/Localization/Strings.{0}.axaml";

    private readonly Dictionary<string, string> _strings = new(StringComparer.Ordinal);
    private ResourceDictionary? _activeDictionary;

    #endregion

    #region Construction

    public LocalizationService()
    {
        Languages =
        [
            new LanguageOption("zh-CN", "简体中文"),
            new LanguageOption("en", "English")
        ];
    }

    #endregion

    #region Properties

    public string Current { get; private set; } = DefaultLanguage;

    public IReadOnlyList<LanguageOption> Languages { get; }

    public event EventHandler? LanguageChanged;

    public string this[string key] => _strings.TryGetValue(key, out var value) ? value : key;

    #endregion

    #region Public Methods

    public string Format(string key, params object?[] arguments)
    {
        var template = this[key];
        return arguments.Length == 0 ? template : string.Format(CultureInfo.CurrentCulture, template, arguments);
    }

    public void SetLanguage(string code)
    {
        var normalized = Normalize(code);

        if (normalized == Current && _activeDictionary is not null)
        {
            return;
        }

        var dictionary = LoadDictionary(normalized);
        var resources = Application.Current?.Resources;
        if (resources is null)
        {
            return;
        }

        if (_activeDictionary is not null)
        {
            resources.MergedDictionaries.Remove(_activeDictionary);
        }

        resources.MergedDictionaries.Add(dictionary);
        _activeDictionary = dictionary;

        _strings.Clear();
        foreach (var key in dictionary.Keys)
        {
            if (key is string name && dictionary[key] is string text)
            {
                _strings[name] = text;
            }
        }

        Current = normalized;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo(normalized);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(normalized);

        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    #endregion

    #region Helpers

    private static ResourceDictionary LoadDictionary(string code) =>
        (ResourceDictionary)AvaloniaXamlLoader.Load(new Uri(string.Format(ResourcePathFormat, code)));

    private static string Normalize(string code) => code switch
    {
        "en" or "en-US" => "en",
        _ => DefaultLanguage
    };

    #endregion
}

/// <summary>
/// 主题切换。
/// </summary>
public interface IThemeService
{
    /// <summary>当前主题标识：Dark / Light / System。</summary>
    string Current { get; }

    /// <summary>应用主题。</summary>
    void Apply(string theme);
}

/// <inheritdoc />
public sealed class ThemeService : IThemeService
{
    #region Properties

    public string Current { get; private set; } = "Dark";

    #endregion

    #region Public Methods

    public void Apply(string theme)
    {
        if (Application.Current is null)
        {
            return;
        }

        Current = theme;
        Application.Current.RequestedThemeVariant = theme switch
        {
            "Light" => ThemeVariant.Light,
            "System" => ThemeVariant.Default,
            _ => ThemeVariant.Dark
        };
    }

    #endregion
}
