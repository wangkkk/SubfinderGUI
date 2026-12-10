using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SubfinderGUI.Models;

namespace SubfinderGUI.Services;

/// <summary>
/// 引擎探测结果。
/// </summary>
public sealed record EngineInfo(string Path, string Version);

/// <summary>
/// 一次扫描请求。
/// </summary>
public sealed record ScanRequest(
    string EnginePath,
    ScanOptions Options,
    IReadOnlyList<string> Targets,
    string? ProviderConfigPath);

/// <summary>
/// subfinder 引擎的调用入口。
/// </summary>
public interface ISubfinderService
{
    /// <summary>探测引擎版本，路径无效时返回 <c>null</c>。</summary>
    Task<EngineInfo?> ProbeAsync(string enginePath, CancellationToken cancellationToken = default);

    /// <summary>流式枚举子域名，结果按行解析后逐条产出。</summary>
    IAsyncEnumerable<SubdomainResult> EnumerateAsync(
        ScanRequest request,
        Action<string> log,
        CancellationToken cancellationToken = default);
}

/// <inheritdoc />
public sealed partial class SubfinderService : ISubfinderService
{
    #region Fields

    /// <summary>版本探测的尝试次数，用于规避进程启动瞬间的空输出。</summary>
    private const int ProbeAttempts = 2;

    private readonly IProcessRunner _processRunner;

    #endregion

    #region Construction

    public SubfinderService(IProcessRunner processRunner) => _processRunner = processRunner;

    #endregion

    #region Public Methods

    public async Task<EngineInfo?> ProbeAsync(string enginePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(enginePath) || !File.Exists(enginePath))
        {
            return null;
        }

        for (var attempt = 1; attempt <= ProbeAttempts; attempt++)
        {
            try
            {
                var result = await _processRunner
                    .RunAsync(new ProcessRequest(enginePath, ["-version"]), cancellationToken)
                    .ConfigureAwait(false);

                var match = VersionPattern().Match(result.StandardOutput + result.StandardError);

                if (match.Success)
                {
                    return new EngineInfo(enginePath, match.Groups[1].Value);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                return null;
            }
        }

        return new EngineInfo(enginePath, "unknown");
    }

    public async IAsyncEnumerable<SubdomainResult> EnumerateAsync(
        ScanRequest request,
        Action<string> log,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.EnginePath) || !File.Exists(request.EnginePath))
        {
            throw new FileNotFoundException("subfinder executable not found", request.EnginePath);
        }

        var listFile = await PrepareTargetListAsync(request.Targets, cancellationToken).ConfigureAwait(false);
        var arguments = SubfinderCommandBuilder.Build(
            request.Options,
            request.Targets,
            request.ProviderConfigPath,
            listFile);

        try
        {
            using var session = ProcessSession.Start(new ProcessRequest(request.EnginePath, arguments));
            log($"[cmd] {session.CommandLine}");

            var stderrPump = Task.Run(() => PumpErrorsAsync(session, log), CancellationToken.None);

            try
            {
                await foreach (var line in session.ReadStandardOutputAsync(cancellationToken).ConfigureAwait(false))
                {
                    if (SubfinderJsonParser.TryParse(line, out var parsed) && parsed is not null)
                    {
                        yield return parsed;
                    }
                }
            }
            finally
            {
                session.Terminate();
                await stderrPump.WaitAsync(TimeSpan.FromSeconds(2), CancellationToken.None).ConfigureAwait(false);
            }

            var exitCode = await session.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            log($"[exit] code={exitCode}");

            if (session.OutputReadError is { } readError)
            {
                throw new IOException("读取引擎输出失败", readError);
            }
        }
        finally
        {
            TryDelete(listFile);
        }
    }

    #endregion

    #region Helpers

    [GeneratedRegex(@"v?(\d+\.\d+\.\d+)")]
    private static partial Regex VersionPattern();

    /// <summary>目标过多时写入临时列表文件，避免命令行超长。</summary>
    private static async Task<string?> PrepareTargetListAsync(IReadOnlyList<string> targets, CancellationToken cancellationToken)
    {
        if (!SubfinderCommandBuilder.NeedsListFile(targets))
        {
            return null;
        }

        AppPaths.EnsureCreated();
        var path = Path.Combine(AppPaths.TempDirectory, $"targets-{Guid.NewGuid():N}.txt");
        await File.WriteAllLinesAsync(path, targets, cancellationToken).ConfigureAwait(false);
        return path;
    }

    private static async Task PumpErrorsAsync(ProcessSession session, Action<string> log)
    {
        try
        {
            await foreach (var line in session.ReadStandardErrorAsync(CancellationToken.None).ConfigureAwait(false))
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    log(line);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // 进程结束时流被关闭，属于正常收尾。
        }
    }

    private static void TryDelete(string? path)
    {
        if (path is null)
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 临时文件删除失败不影响主流程。
        }
    }

    #endregion
}
