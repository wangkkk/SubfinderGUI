using System.Linq;
using SubfinderGUI.Models;
using SubfinderGUI.Services;
using Xunit;

namespace SubfinderGUI.Tests;

/// <summary>
/// 命令行参数构建的契约测试。参数拼错是这类工具最常见的故障，必须锁死。
/// </summary>
public sealed class CommandBuilderTests
{
    #region Input

    [Fact]
    public void Build_SingleTarget_EmitsOneDomainFlag()
    {
        var arguments = SubfinderCommandBuilder.Build(new ScanOptions(), ["example.com"]);

        Assert.Equal(["-d", "example.com"], arguments.Take(2));
    }

    [Fact]
    public void Build_ManyTargets_SwitchesToListFile()
    {
        var targets = Enumerable.Range(0, 40).Select(index => $"host{index}.example.com").ToList();

        var arguments = SubfinderCommandBuilder.Build(new ScanOptions(), targets, listFilePath: @"C:\tmp\t.txt");

        Assert.Contains("-dL", arguments);
        Assert.DoesNotContain("-d", arguments);
        Assert.True(SubfinderCommandBuilder.NeedsListFile(targets));
    }

    #endregion

    #region Output Contract

    [Fact]
    public void Build_AlwaysRequestsStructuredSilentOutput()
    {
        var arguments = SubfinderCommandBuilder.Build(new ScanOptions(), ["example.com"]);

        Assert.Contains("-json", arguments);
        Assert.Contains("-cs", arguments);
        Assert.Contains("-silent", arguments);
        Assert.Contains("-nc", arguments);
    }

    #endregion

    #region Source Selection

    [Fact]
    public void Build_AllSources_UsesAllFlag()
    {
        var options = new ScanOptions { SourceMode = SourceMode.All };

        var arguments = SubfinderCommandBuilder.Build(options, ["example.com"]);

        Assert.Contains("-all", arguments);
        Assert.DoesNotContain("-s", arguments);
    }

    [Fact]
    public void Build_IncludeSources_JoinsWithComma()
    {
        var options = new ScanOptions { SourceMode = SourceMode.Include, Sources = "crtsh, github ,anubis" };

        var arguments = SubfinderCommandBuilder.Build(options, ["example.com"]);

        var index = arguments.ToList().IndexOf("-s");
        Assert.True(index >= 0);
        Assert.Equal("crtsh,github,anubis", arguments[index + 1]);
    }

    [Fact]
    public void Build_ExcludeSources_UsesExcludeFlag()
    {
        var options = new ScanOptions { SourceMode = SourceMode.Exclude, Sources = "zoomeyeapi" };

        var arguments = SubfinderCommandBuilder.Build(options, ["example.com"]);

        Assert.Contains("-es", arguments);
        Assert.DoesNotContain("-s", arguments);
    }

    [Fact]
    public void Build_IncludeModeWithoutSources_OmitsFlagInsteadOfFailing()
    {
        var options = new ScanOptions { SourceMode = SourceMode.Include, Sources = "" };

        var arguments = SubfinderCommandBuilder.Build(options, ["example.com"]);

        Assert.DoesNotContain("-s", arguments);
        Assert.DoesNotContain("-all", arguments);
    }

    #endregion

    #region Filtering

    [Fact]
    public void Build_IncludeIpWithoutActiveMode_IsIgnored()
    {
        var options = new ScanOptions { ActiveOnly = false, IncludeIp = true };

        var arguments = SubfinderCommandBuilder.Build(options, ["example.com"]);

        Assert.DoesNotContain("-oI", arguments);
        Assert.DoesNotContain("-nW", arguments);
    }

    [Fact]
    public void Build_ActiveModeWithIp_EmitsBothFlags()
    {
        var options = new ScanOptions { ActiveOnly = true, IncludeIp = true };

        var arguments = SubfinderCommandBuilder.Build(options, ["example.com"]);

        Assert.Contains("-nW", arguments);
        Assert.Contains("-oI", arguments);
    }

    #endregion

    #region Throttling

    [Fact]
    public void Build_ZeroRateLimit_OmitsFlag()
    {
        var options = new ScanOptions { RateLimit = 0 };

        var arguments = SubfinderCommandBuilder.Build(options, ["example.com"]);

        Assert.DoesNotContain("-rl", arguments);
    }

    [Fact]
    public void Build_CustomProviderConfig_PassesPath()
    {
        var arguments = SubfinderCommandBuilder.Build(new ScanOptions(), ["example.com"], @"D:\cfg\provider-config.yaml");

        var index = arguments.ToList().IndexOf("-pc");
        Assert.True(index >= 0);
        Assert.Equal(@"D:\cfg\provider-config.yaml", arguments[index + 1]);
    }

    #endregion

    #region Display

    [Fact]
    public void ToDisplay_QuotesPathsWithSpaces()
    {
        var display = SubfinderCommandBuilder.ToDisplay(@"C:\Program Files\subfinder.exe", ["-d", "example.com"]);

        Assert.StartsWith("\"C:\\Program Files\\subfinder.exe\"", display);
        Assert.EndsWith("-d example.com", display);
    }

    #endregion
}
