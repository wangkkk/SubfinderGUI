using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SubfinderGUI.Models;
using SubfinderGUI.Services;
using Xunit;

namespace SubfinderGUI.Tests;

/// <summary>
/// 端到端验证：真实调用 subfinder，确认进程流式读取与解析链路可用。
/// 本机没有引擎时自动跳过，不阻塞 CI。
/// </summary>
public sealed class EngineIntegrationTests
{
    #region Constants

    /// <summary>引擎路径，优先取环境变量 <c>SUBFINDER_EXE</c>，便于在任意机器上跑集成测试。</summary>
    private static readonly string EnginePath =
        Environment.GetEnvironmentVariable("SUBFINDER_EXE") ?? @"E:\Users\Code\subfinder.exe";

    #endregion

    #region Tests

    [Fact]
    public async Task Probe_RealEngine_ReportsVersion()
    {
        if (!File.Exists(EnginePath))
        {
            return;
        }

        var service = new SubfinderService(new ProcessRunner());

        var info = await service.ProbeAsync(EnginePath);

        Assert.NotNull(info);
        Assert.Matches(@"^\d+\.\d+\.\d+$", info!.Version);
    }

    [Fact]
    public async Task Enumerate_RealEngine_StreamsParsedResults()
    {
        if (!File.Exists(EnginePath))
        {
            return;
        }

        var service = new SubfinderService(new ProcessRunner());
        var options = new ScanOptions
        {
            SourceMode = SourceMode.Include,
            Sources = "crtsh,anubis,hackertarget",
            RateLimit = 20,
            Threads = 5,
            TimeoutSeconds = 10,
            MaxTimeMinutes = 1
        };

        var logs = new List<string>();
        var results = new List<SubdomainResult>();

        await foreach (var result in service.EnumerateAsync(
                           new ScanRequest(EnginePath, options, ["example.com"], null),
                           logs.Add))
        {
            results.Add(result);

            if (results.Count >= 15)
            {
                break;
            }
        }

        Assert.NotEmpty(results);
        Assert.All(results, item => Assert.EndsWith("example.com", item.Host));
        Assert.All(results, item => Assert.NotEmpty(item.Sources));
        Assert.Contains(logs, line => line.StartsWith("[cmd]", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Enumerate_RealEngine_KeylessPresetWithProviderConfig_ReturnsResults()
    {
        if (!File.Exists(EnginePath))
        {
            return;
        }

        var service = new SubfinderService(new ProcessRunner());
        var options = ScanOptions.CreateKeyless();

        var logs = new List<string>();
        var results = new List<SubdomainResult>();

        await foreach (var result in service.EnumerateAsync(
                           new ScanRequest(EnginePath, options, ["example.com"], null),
                           logs.Add))
        {
            results.Add(result);

            if (results.Count >= 15)
            {
                break;
            }
        }

        Assert.NotEmpty(results);
        Assert.Contains(logs, line => line.StartsWith("[cmd]", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ListSources_RealEngine_ReturnsCatalogWithKeyMetadata()
    {
        if (!File.Exists(EnginePath))
        {
            return;
        }

        var catalog = await new SourceCatalogService(new ProcessRunner()).ListAsync(EnginePath);

        Assert.NotEmpty(catalog);
        Assert.Contains(catalog, source => source.RequiresKey);
        Assert.Contains(catalog, source => source.IsKeyless);
    }

    #endregion
}
