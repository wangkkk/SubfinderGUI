using System;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using SubfinderGUI.Services;

namespace SubfinderGUI.ViewModels;

/// <summary>
/// 视图模型基类，统一本地化访问方式。
/// </summary>
public abstract class ViewModelBase : ObservableObject
{
    #region Construction

    protected ViewModelBase(ILocalizationService localization) => Localization = localization;

    #endregion

    #region Properties

    /// <summary>本地化服务。</summary>
    protected ILocalizationService Localization { get; }

    #endregion

    #region Localization

    /// <summary>按键取当前语言文案。</summary>
    protected string L(string key) => Localization[key];

    /// <summary>按键取文案并格式化。</summary>
    protected string LF(string key, params object?[] arguments) => Localization.Format(key, arguments);

    /// <summary>语言切换后的刷新入口，子类按需覆盖。</summary>
    public virtual void OnLanguageChanged()
    {
    }

    #endregion
}

/// <summary>
/// 侧边导航项。
/// </summary>
public sealed class NavItem(string title, string iconKey, Geometry? icon, ViewModelBase page)
{
    /// <summary>显示标题，随语言切换重建。</summary>
    public string Title { get; } = title;

    /// <summary>图标资源键。</summary>
    public string IconKey { get; } = iconKey;

    /// <summary>已解析的图标几何。</summary>
    public Geometry? Icon { get; } = icon;

    /// <summary>对应页面视图模型。</summary>
    public ViewModelBase Page { get; } = page;
}
