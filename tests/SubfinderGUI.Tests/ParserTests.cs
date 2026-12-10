using SubfinderGUI.Models;
using SubfinderGUI.Services;
using Xunit;

namespace SubfinderGUI.Tests;

/// <summary>
/// JSONL 解析测试。subfinder 的字段在不同版本间有增减，解析必须对缺失字段容错。
/// </summary>
public sealed class ParserTests
{
    #region subfinder

    [Fact]
    public void TryParse_StandardLine_ReadsHostSourcesAndInput()
    {
        const string line = """{"host":"api.example.com","input":"example.com","sources":["crtsh","anubis"]}""";

        var parsed = SubfinderJsonParser.TryParse(line, out var result);

        Assert.True(parsed);
        Assert.NotNull(result);
        Assert.Equal("api.example.com", result!.Host);
        Assert.Equal("example.com", result.InputDomain);
        Assert.Equal(["crtsh", "anubis"], result.Sources);
        Assert.Equal("crtsh, anubis", result.SourceDisplay);
    }

    [Fact]
    public void TryParse_WithoutSources_YieldsEmptySourceList()
    {
        const string line = """{"host":"a.example.com","input":"example.com"}""";

        var parsed = SubfinderJsonParser.TryParse(line, out var result);

        Assert.True(parsed);
        Assert.Empty(result!.Sources);
        Assert.Equal("-", result.SourceDisplay);
    }

    [Fact]
    public void TryParse_WithIp_ExposesIp()
    {
        const string line = """{"host":"a.example.com","input":"example.com","sources":["crtsh"],"ip":"1.2.3.4"}""";

        SubfinderJsonParser.TryParse(line, out var result);

        Assert.Equal("1.2.3.4", result!.Ip);
        Assert.True(result.HasIp);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"host":""}""")]
    [InlineData("""{"input":"example.com"}""")]
    public void TryParse_InvalidLine_ReturnsFalse(string line)
    {
        Assert.False(SubfinderJsonParser.TryParse(line, out var result));
        Assert.Null(result);
    }

    [Fact]
    public void TryParse_UppercaseHost_IsNormalized()
    {
        const string line = """{"host":"API.Example.COM","input":"example.com"}""";

        SubfinderJsonParser.TryParse(line, out var result);

        Assert.Equal("api.example.com", result!.Host);
    }

    #endregion

    #region httpx

    [Fact]
    public void TryParseHttpx_ReadsStatusTitleAndTech()
    {
        const string line = """
            {"input":"api.example.com","url":"https://api.example.com","status_code":200,"title":"Admin","tech":["Nginx","React"],"webserver":"nginx"}
            """;

        var parsed = PipelineJsonParser.TryParse(line.Trim(), ToolKind.Httpx, out var hit);

        Assert.True(parsed);
        Assert.Equal("api.example.com", hit!.Host);
        Assert.Equal(200, hit.StatusCode);
        Assert.Equal("Admin", hit.Title);
        Assert.Equal(2, hit.Technologies.Count);
        Assert.Equal("Nginx, React", hit.TechDisplay);
    }

    [Fact]
    public void TryParseHttpx_UrlWithPortAndPath_ReducesToHost()
    {
        const string line = """{"url":"https://api.example.com:8443/v1/login?x=1","status_code":302}""";

        PipelineJsonParser.TryParse(line, ToolKind.Httpx, out var hit);

        Assert.Equal("api.example.com", hit!.Host);
        Assert.Equal(302, hit.StatusCode);
    }

    #endregion

    #region nuclei

    [Fact]
    public void TryParseNuclei_ReadsTemplateAndSeverity()
    {
        const string line = """
            {"template-id":"cve-2024-0001","info":{"name":"Example RCE","severity":"high"},"host":"https://api.example.com","matched-at":"https://api.example.com/x"}
            """;

        var parsed = PipelineJsonParser.TryParse(line.Trim(), ToolKind.Nuclei, out var hit);

        Assert.True(parsed);
        Assert.Equal("api.example.com", hit!.Host);
        Assert.Equal("cve-2024-0001", hit.TemplateId);
        Assert.Equal("high", hit.Severity);
    }

    #endregion
}
