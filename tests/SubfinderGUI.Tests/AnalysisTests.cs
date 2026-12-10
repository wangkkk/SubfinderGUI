using System.Collections.Generic;
using System.Linq;
using SubfinderGUI.Models;
using SubfinderGUI.Services;
using Xunit;

namespace SubfinderGUI.Tests;

/// <summary>
/// 结构化分析的纯函数测试。
/// </summary>
public sealed class AnalysisTests
{
    #region Fixtures

    private static SubdomainResult Create(string host, params string[] sources) => new()
    {
        Host = host,
        InputDomain = "example.com",
        Sources = sources.Length == 0 ? ["crtsh"] : sources
    };

    #endregion

    #region Aggregation

    [Fact]
    public void BySource_CountsEachSourceContribution()
    {
        var results = new[]
        {
            Create("a.example.com", "crtsh"),
            Create("b.example.com", "crtsh", "anubis"),
            Create("c.example.com", "anubis")
        };

        var stats = AnalysisService.BySource(results);

        Assert.Equal(2, stats.Count);
        Assert.Equal("crtsh", stats[0].Name);
        Assert.Equal(2, stats[0].Count);
        Assert.Equal(1d, stats[0].Ratio);
    }

    [Fact]
    public void ByPrefix_GroupsByLeftmostLabel()
    {
        var results = new[]
        {
            Create("api.example.com"),
            Create("api.test.example.com"),
            Create("dev.example.com")
        };

        var stats = AnalysisService.ByPrefix(results);

        Assert.Equal("api", stats[0].Prefix);
        Assert.Equal(2, stats[0].Count);
    }

    [Fact]
    public void ByDepth_OrdersAscending()
    {
        var results = new[]
        {
            Create("a.b.c.example.com"),
            Create("example.com")
        };

        var stats = AnalysisService.ByDepth(results);

        Assert.Equal([2, 5], stats.Select(item => item.Depth));
        Assert.Equal(1d, stats[0].Ratio);
    }

    #endregion

    #region Query

    [Fact]
    public void Query_MultipleTerms_RequireAllToMatch()
    {
        var results = new[]
        {
            Create("dev-api.example.com", "crtsh"),
            Create("dev.example.com", "anubis")
        };

        var matched = AnalysisService.Query(results, "dev api").ToList();

        Assert.Single(matched);
        Assert.Equal("dev-api.example.com", matched[0].Host);
    }

    [Fact]
    public void Query_EmptyExpression_ReturnsEverything()
    {
        var results = new[] { Create("a.example.com"), Create("b.example.com") };

        Assert.Equal(2, AnalysisService.Query(results, "   ").Count());
    }

    [Fact]
    public void Query_MatchesIp()
    {
        var result = Create("a.example.com");
        result.Ip = "10.0.0.5";

        Assert.Single(AnalysisService.Query([result], "10.0.0"));
    }

    #endregion

    #region Rules

    [Theory]
    [InlineData("dev.example.com", true)]
    [InlineData("api.example.com", true)]
    [InlineData("staging-api.example.com", true)]
    [InlineData("www.example.com", false)]
    public void IsSensitive_DetectsKnownPrefixes(string host, bool expected) =>
        Assert.Equal(expected, AnalysisService.IsSensitive(Create(host)));

    #endregion

    #region Diff

    [Fact]
    public void Diff_ReportsAddedAndRemoved()
    {
        string[] before = ["a.example.com", "b.example.com"];
        string[] after = ["b.example.com", "c.example.com"];

        var diff = AnalysisService.Diff(before, after);

        Assert.Equal(["c.example.com"], diff.Added);
        Assert.Equal(["a.example.com"], diff.Removed);
    }

    [Fact]
    public void Diff_IsCaseInsensitive()
    {
        var diff = AnalysisService.Diff(["A.Example.com"], ["a.example.com"]);

        Assert.Empty(diff.Added);
        Assert.Empty(diff.Removed);
    }

    #endregion

    #region Domain Validation

    [Theory]
    [InlineData("example.com", "example.com")]
    [InlineData("https://api.example.com/v1/x?y=1", "api.example.com")]
    [InlineData("*.example.com", "example.com")]
    [InlineData("  Example.COM:8443  ", "example.com")]
    public void Normalize_ProducesBareDomain(string input, string expected) =>
        Assert.Equal(expected, DomainValidator.Normalize(input));

    [Theory]
    [InlineData("example.com", true)]
    [InlineData("a.b.example.co.uk", true)]
    [InlineData("-bad.example.com", false)]
    [InlineData("localhost", false)]
    [InlineData("", false)]
    public void IsValid_RejectsMalformedHosts(string host, bool expected) =>
        Assert.Equal(expected, DomainValidator.IsValid(host));

    #endregion
}
