using System;
using System.Collections.Generic;
using System.IO;

using System.Threading.Tasks;
using SubfinderGUI.Models;
using SubfinderGUI.Services;
using Xunit;

namespace SubfinderGUI.Tests;

/// <summary>
/// 验证 provider-config.yaml 的读写往返：写入后能按引擎格式读回，且只保留有 Key 的数据源。
/// </summary>
public sealed class ProviderConfigTests : IDisposable
{
    #region Fields

    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"sf-provider-{Guid.NewGuid():N}");

    #endregion

    #region Construction

    public ProviderConfigTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // 清理失败不影响断言结果。
        }
    }

    #endregion

    #region Tests

    [Fact]
    public async Task Save_ThenLoad_RestoresKeys()
    {
        var path = Path.Combine(_directory, "provider-config.yaml");
        var service = new ProviderConfigService();
        var catalog = new List<SourceInfo>
        {
            new("shodan", IsDefault: true, IsRecursive: false, KeyRequirement: "required"),
            new("anubis", IsDefault: true, IsRecursive: false, KeyRequirement: "none")
        };

        var shodan = new ProviderEntry { Name = "shodan" };
        shodan.AddKey();
        shodan.Keys[0].Value = "secret-value";

        await service.SaveAsync(path, [shodan]);
        var loaded = await service.LoadAsync(path, catalog);

        var entry = Assert.Single(loaded, item => item.Name == "shodan");
        Assert.Equal(ProviderKeyStatus.Configured, entry.Status);
        Assert.Contains("secret-value", entry.KeyValues);
    }

    [Fact]
    public async Task Save_SkipsEntriesWithoutKeys()
    {
        var path = Path.Combine(_directory, "provider-config.yaml");
        var service = new ProviderConfigService();
        var catalog = new List<SourceInfo>
        {
            new("shodan", IsDefault: true, IsRecursive: false, KeyRequirement: "required")
        };

        await service.SaveAsync(path, [new ProviderEntry { Name = "shodan" }]);
        var loaded = await service.LoadAsync(path, catalog);

        var entry = Assert.Single(loaded);
        Assert.Equal(ProviderKeyStatus.Missing, entry.Status);
        Assert.False(entry.HasKeys);
    }

    [Fact]
    public async Task Load_KeepsUnknownSourcesFromFile()
    {
        var path = Path.Combine(_directory, "provider-config.yaml");
        await File.WriteAllTextAsync(path, "custom:\n  - legacy-key\n");

        var service = new ProviderConfigService();
        var loaded = await service.LoadAsync(path, []);

        var entry = Assert.Single(loaded);
        Assert.Equal("custom", entry.Name);
        Assert.Contains("legacy-key", entry.KeyValues);
    }

    #endregion
}
