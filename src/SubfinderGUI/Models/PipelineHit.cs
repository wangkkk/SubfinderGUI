using System;
using System.Collections.Generic;
using System.Linq;

namespace SubfinderGUI.Models;

/// <summary>
/// 下游工具类型。
/// </summary>
public enum ToolKind
{
    /// <summary>httpx，存活探测与指纹识别。</summary>
    Httpx,

    /// <summary>nuclei，模板化漏洞扫描。</summary>
    Nuclei
}

/// <summary>
/// 下游工具的单条输出，httpx 与 nuclei 共用同一结构。
/// </summary>
public sealed class PipelineHit
{
    #region Identity

    /// <summary>命中的主机名。</summary>
    public required string Host { get; init; }

    /// <summary>完整 URL，nuclei 为匹配地址。</summary>
    public string? Url { get; init; }

    #endregion

    #region httpx Fields

    /// <summary>HTTP 状态码。</summary>
    public int? StatusCode { get; init; }

    /// <summary>页面标题。</summary>
    public string? Title { get; init; }

    /// <summary>识别出的技术栈。</summary>
    public IReadOnlyList<string> Technologies { get; init; } = [];

    /// <summary>响应头 Server。</summary>
    public string? WebServer { get; init; }

    #endregion

    #region nuclei Fields

    /// <summary>模板 ID。</summary>
    public string? TemplateId { get; init; }

    /// <summary>模板名称。</summary>
    public string? TemplateName { get; init; }

    /// <summary>严重级别。</summary>
    public string? Severity { get; init; }

    #endregion

    #region Derived

    /// <summary>技术栈展示文本。</summary>
    public string TechDisplay => Technologies.Count == 0 ? "-" : string.Join(", ", Technologies);

    /// <summary>状态码展示文本。</summary>
    public string StatusDisplay => StatusCode?.ToString() ?? "-";

    /// <summary>标题展示文本。</summary>
    public string TitleDisplay => string.IsNullOrWhiteSpace(Title) ? "-" : Title!;

    #endregion
}
