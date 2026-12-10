namespace SubfinderGUI.Models;

/// <summary>
/// 持久化的用户设置，序列化为 JSON 存于数据目录。
/// </summary>
public sealed class AppSettings
{
    #region Engine Paths

    /// <summary>subfinder 可执行文件路径。</summary>
    public string EnginePath { get; set; } = string.Empty;

    /// <summary>httpx 可执行文件路径。</summary>
    public string HttpxPath { get; set; } = string.Empty;

    /// <summary>nuclei 可执行文件路径。</summary>
    public string NucleiPath { get; set; } = string.Empty;

    /// <summary>provider-config.yaml 路径，为空时使用 subfinder 默认位置。</summary>
    public string ProviderConfigPath { get; set; } = string.Empty;

    #endregion

    #region Appearance

    /// <summary>主题：Dark / Light / System。</summary>
    public string Theme { get; set; } = "Dark";

    /// <summary>界面语言：zh-CN / en。</summary>
    public string Language { get; set; } = "zh-CN";

    #endregion

    #region Behavior

    /// <summary>最近一次使用的目标域名，便于继续上次工作。</summary>
    public string LastTargets { get; set; } = string.Empty;

    /// <summary>是否在扫描结束后发送系统通知。</summary>
    public bool NotifyOnFinish { get; set; } = true;

    #endregion
}
