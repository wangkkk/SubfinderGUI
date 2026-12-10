using System;
using System.Text.RegularExpressions;

namespace SubfinderGUI.Services;

/// <summary>
/// 域名合法性校验与归一化。
/// </summary>
public static partial class DomainValidator
{
    #region Public Methods

    /// <summary>
    /// 把用户输入整理成裸域名：去掉协议、路径、端口、通配符与首尾的点。
    /// </summary>
    public static string Normalize(string raw)
    {
        var value = raw.Trim().ToLowerInvariant();

        if (value.Contains("://", StringComparison.Ordinal))
        {
            value = value[(value.IndexOf("://", StringComparison.Ordinal) + 3)..];
        }

        var cut = value.IndexOfAny(['/', '?', '#', ' ']);
        if (cut >= 0)
        {
            value = value[..cut];
        }

        var colon = value.IndexOf(':');
        if (colon > 0)
        {
            value = value[..colon];
        }

        if (value.StartsWith("*.", StringComparison.Ordinal))
        {
            value = value[2..];
        }

        return value.Trim('.');
    }

    /// <summary>判断是否为合法域名。</summary>
    public static bool IsValid(string host) => !string.IsNullOrWhiteSpace(host) && HostPattern().IsMatch(host);

    #endregion

    #region Patterns

    [GeneratedRegex(@"^(?=.{1,253}$)(?!-)[a-z0-9-]{1,63}(?<!-)(\.(?!-)[a-z0-9-]{1,63}(?<!-))+$", RegexOptions.IgnoreCase)]
    private static partial Regex HostPattern();

    #endregion
}
