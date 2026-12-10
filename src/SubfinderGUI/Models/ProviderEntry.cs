using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SubfinderGUI.Models;

/// <summary>
/// 密钥校验状态。
/// </summary>
public enum ProviderKeyStatus
{
    /// <summary>尚未判断。</summary>
    Unknown,

    /// <summary>已配置密钥。</summary>
    Configured,

    /// <summary>该源需要密钥但尚未配置。</summary>
    Missing,

    /// <summary>该数据源无需密钥。</summary>
    Keyless
}

/// <summary>
/// 可编辑的密钥条目。字符串不可变，用包装类型承载输入框的双向绑定。
/// </summary>
public sealed partial class ProviderKeyItem : ObservableObject
{
    /// <summary>密钥内容。</summary>
    [ObservableProperty]
    private string _value = string.Empty;
}

/// <summary>
/// provider-config.yaml 中的一个数据源条目。
/// </summary>
public sealed partial class ProviderEntry : ObservableObject
{
    #region Identity

    /// <summary>数据源名称，与 subfinder 内部标识一致。</summary>
    public required string Name { get; init; }

    /// <summary>该数据源配置的全部密钥，可同时存在多个。</summary>
    public ObservableCollection<ProviderKeyItem> Keys { get; } = [];

    #endregion

    #region State

    /// <summary>当前状态。</summary>
    [ObservableProperty]
    private ProviderKeyStatus _status = ProviderKeyStatus.Unknown;

    /// <summary>是否无需密钥。</summary>
    public bool IsKeyless => Status == ProviderKeyStatus.Keyless;

    /// <summary>是否已配置有效密钥。</summary>
    public bool HasKeys => KeyValues.Count > 0;

    /// <summary>去空后的密钥文本。</summary>
    public IReadOnlyList<string> KeyValues => Keys
        .Select(item => item.Value.Trim())
        .Where(value => value.Length > 0)
        .ToList();

    /// <summary>状态标签文本键。</summary>
    public string StatusKey => Status switch
    {
        ProviderKeyStatus.Configured => "L.Provider.Valid",
        ProviderKeyStatus.Missing => "L.Provider.Invalid",
        ProviderKeyStatus.Keyless => "L.Provider.NoKey",
        _ => "L.Provider.Unknown"
    };

    #endregion

    #region Public Methods

    /// <summary>追加一个空密钥输入框。</summary>
    public void AddKey() => Keys.Add(new ProviderKeyItem());

    /// <summary>移除指定密钥。</summary>
    public void RemoveKey(ProviderKeyItem item) => Keys.Remove(item);

    /// <summary>按当前密钥情况刷新状态。</summary>
    public void RefreshStatus()
    {
        if (IsKeyless)
        {
            return;
        }

        Status = HasKeys ? ProviderKeyStatus.Configured : ProviderKeyStatus.Missing;
        OnPropertyChanged(nameof(HasKeys));
    }

    #endregion

    #region Handlers

    partial void OnStatusChanged(ProviderKeyStatus value)
    {
        OnPropertyChanged(nameof(IsKeyless));
        OnPropertyChanged(nameof(StatusKey));
    }

    #endregion
}
