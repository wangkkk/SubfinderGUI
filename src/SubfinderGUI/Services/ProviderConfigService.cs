using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SubfinderGUI.Models;
using YamlDotNet.Serialization;

namespace SubfinderGUI.Services;

/// <summary>
/// subfinder 数据源的元信息，来自 <c>-ls -oJ</c>。
/// </summary>
public sealed record SourceInfo(string Name, bool IsDefault, bool IsRecursive, string KeyRequirement)
{
    /// <summary>必须配置密钥才能工作。</summary>
    public bool RequiresKey => string.Equals(KeyRequirement, "required", StringComparison.OrdinalIgnoreCase);

    /// <summary>无需任何密钥。</summary>
    public bool IsKeyless => string.Equals(KeyRequirement, "none", StringComparison.OrdinalIgnoreCase);

    /// <summary>密钥可选，配置后结果更全。</summary>
    public bool KeyOptional => string.Equals(KeyRequirement, "optional", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// 数据源目录查询。
/// </summary>
public interface ISourceCatalogService
{
    /// <summary>读取引擎支持的全部数据源，引擎不可用时返回空集合。</summary>
    Task<IReadOnlyList<SourceInfo>> ListAsync(string enginePath, CancellationToken cancellationToken = default);
}

/// <inheritdoc />
public sealed class SourceCatalogService : ISourceCatalogService
{
    #region Fields

    private readonly IProcessRunner _processRunner;

    #endregion

    #region Construction

    public SourceCatalogService(IProcessRunner processRunner) => _processRunner = processRunner;

    #endregion

    #region Public Methods

    public async Task<IReadOnlyList<SourceInfo>> ListAsync(string enginePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(enginePath) || !File.Exists(enginePath))
        {
            return [];
        }

        try
        {
            var result = await _processRunner
                .RunAsync(new ProcessRequest(enginePath, ["-ls", "-oJ", "-nc"]), cancellationToken)
                .ConfigureAwait(false);

            return Parse(result.StandardOutput);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return [];
        }
    }

    #endregion

    #region Helpers

    private static IReadOnlyList<SourceInfo> Parse(string output)
    {
        var sources = new List<SourceInfo>();

        foreach (var line in output.Split('\n'))
        {
            var text = line.Trim();
            if (text.Length == 0 || text[0] != '{')
            {
                continue;
            }

            try
            {
                using var document = JsonDocument.Parse(text);
                var root = document.RootElement;

                if (!root.TryGetProperty("name", out var nameElement) ||
                    nameElement.GetString() is not { Length: > 0 } name)
                {
                    continue;
                }

                sources.Add(new SourceInfo(
                    name,
                    root.TryGetProperty("default", out var defaultElement) && defaultElement.ValueKind == JsonValueKind.True,
                    root.TryGetProperty("recursive", out var recursiveElement) && recursiveElement.ValueKind == JsonValueKind.True,
                    root.TryGetProperty("keyRequirement", out var keyElement) ? keyElement.GetString() ?? "none" : "none"));
            }
            catch (JsonException)
            {
                // 单行损坏不影响其余数据源。
            }
        }

        return sources;
    }

    #endregion
}

/// <summary>
/// provider-config.yaml 的读写。
/// </summary>
public interface IProviderConfigService
{
    /// <summary>把用户配置的路径归一化为实际文件路径。</summary>
    string ResolvePath(string configuredPath);

    /// <summary>读取配置并与数据源目录合并，得到完整条目列表。</summary>
    Task<IReadOnlyList<ProviderEntry>> LoadAsync(
        string path,
        IReadOnlyList<SourceInfo> catalog,
        CancellationToken cancellationToken = default);

    /// <summary>仅写回已配置密钥的条目。</summary>
    Task SaveAsync(string path, IEnumerable<ProviderEntry> entries, CancellationToken cancellationToken = default);
}

/// <inheritdoc />
public sealed class ProviderConfigService : IProviderConfigService
{
    #region Fields

    private static readonly IDeserializer Deserializer = new DeserializerBuilder().Build();
    private static readonly ISerializer Serializer = new SerializerBuilder().Build();

    #endregion

    #region Public Methods

    public string ResolvePath(string configuredPath) =>
        string.IsNullOrWhiteSpace(configuredPath) ? AppPaths.DefaultProviderConfig : configuredPath;

    public async Task<IReadOnlyList<ProviderEntry>> LoadAsync(
        string path,
        IReadOnlyList<SourceInfo> catalog,
        CancellationToken cancellationToken = default)
    {
        var configured = await ReadAsync(path, cancellationToken).ConfigureAwait(false);
        var entries = new List<ProviderEntry>();
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var source in catalog.OrderBy(s => s.Name, StringComparer.Ordinal))
        {
            known.Add(source.Name);
            entries.Add(CreateEntry(source.Name, configured.GetValueOrDefault(source.Name), source));
        }

        // 配置中存在但引擎未列出的条目也保留，避免用户手动添加的内容被丢弃
        foreach (var (name, keys) in configured.Where(pair => !known.Contains(pair.Key)))
        {
            entries.Add(CreateEntry(name, keys, null));
        }

        return entries;
    }

    public async Task SaveAsync(string path, IEnumerable<ProviderEntry> entries, CancellationToken cancellationToken = default)
    {
        var payload = entries
            .Where(entry => entry.KeyValues.Count > 0)
            .ToDictionary(
                entry => entry.Name,
                entry => entry.KeyValues.ToList(),
                StringComparer.OrdinalIgnoreCase);

        var yaml = Serializer.Serialize(payload);
        var directory = Path.GetDirectoryName(path);

        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await File.WriteAllTextAsync(path, yaml, cancellationToken).ConfigureAwait(false);
    }

    #endregion

    #region Helpers

    private static ProviderEntry CreateEntry(string name, IReadOnlyList<string>? keys, SourceInfo? source)
    {
        var entry = new ProviderEntry { Name = name };

        if (keys is not null)
        {
            foreach (var key in keys)
            {
                entry.Keys.Add(new ProviderKeyItem { Value = key });
            }
        }

        entry.Status = source?.IsKeyless == true
            ? ProviderKeyStatus.Keyless
            : entry.KeyValues.Count > 0
                ? ProviderKeyStatus.Configured
                : ProviderKeyStatus.Missing;

        return entry;
    }

    private static async Task<Dictionary<string, List<string>>> ReadAsync(string path, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        if (!File.Exists(path))
        {
            return result;
        }

        string yaml;
        try
        {
            yaml = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return result;
        }

        try
        {
            var raw = Deserializer.Deserialize<Dictionary<string, object?>>(yaml);
            if (raw is null)
            {
                return result;
            }

            foreach (var (name, value) in raw)
            {
                result[name] = value switch
                {
                    List<object?> list => list.Select(item => item?.ToString() ?? string.Empty)
                        .Where(text => text.Length > 0)
                        .ToList(),
                    string single when single.Length > 0 => [single],
                    _ => []
                };
            }
        }
        catch (YamlDotNet.Core.YamlException)
        {
            // 配置格式损坏时返回空表，由界面提示用户重新填写。
        }

        return result;
    }

    #endregion
}
