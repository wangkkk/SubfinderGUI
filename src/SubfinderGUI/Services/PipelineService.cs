using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using SubfinderGUI.Models;

namespace SubfinderGUI.Services;

/// <summary>
/// 下游工具的一次调用。
/// </summary>
public sealed record PipelineRequest(
    ToolKind Kind,
    string ExecutablePath,
    IReadOnlyList<string> Hosts,
    int Threads = 50,
    int RateLimit = 0,
    string Severity = "medium,high,critical",
    string Tags = "");

/// <summary>
/// httpx / nuclei 的调用入口。
/// </summary>
public interface IPipelineService
{
    /// <summary>构建参数，供执行与命令预览共用。</summary>
    IReadOnlyList<string> BuildArguments(PipelineRequest request, string listFile);

    /// <summary>生成可复制的命令行文本。</summary>
    string BuildCommandLine(PipelineRequest request, string listFile);

    /// <summary>执行并流式返回命中结果。</summary>
    IAsyncEnumerable<PipelineHit> RunAsync(PipelineRequest request, Action<string> log, CancellationToken cancellationToken = default);
}

/// <inheritdoc />
public sealed class PipelineService : IPipelineService
{
    #region Public Methods

    public IReadOnlyList<string> BuildArguments(PipelineRequest request, string listFile)
    {
        var arguments = new List<string> { "-l", listFile, "-silent", "-nc" };

        if (request.Kind == ToolKind.Httpx)
        {
            arguments.AddRange(["-json", "-status-code", "-title", "-tech-detect", "-web-server", "-timeout", "10"]);
            arguments.AddRange(["-threads", Math.Max(1, request.Threads).ToString()]);

            if (request.RateLimit > 0)
            {
                arguments.AddRange(["-rate-limit", request.RateLimit.ToString()]);
            }
        }
        else
        {
            arguments.AddRange(["-jsonl", "-c", Math.Max(1, request.Threads).ToString()]);

            if (!string.IsNullOrWhiteSpace(request.Severity))
            {
                arguments.AddRange(["-severity", request.Severity]);
            }

            if (!string.IsNullOrWhiteSpace(request.Tags))
            {
                arguments.AddRange(["-tags", request.Tags.Trim()]);
            }

            if (request.RateLimit > 0)
            {
                arguments.AddRange(["-rl", request.RateLimit.ToString()]);
            }
        }

        return arguments;
    }

    public string BuildCommandLine(PipelineRequest request, string listFile) =>
        SubfinderCommandBuilder.ToDisplay(request.ExecutablePath, BuildArguments(request, listFile));

    public async IAsyncEnumerable<PipelineHit> RunAsync(
        PipelineRequest request,
        Action<string> log,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.ExecutablePath) || !File.Exists(request.ExecutablePath))
        {
            throw new FileNotFoundException("tool not found", request.ExecutablePath);
        }

        AppPaths.EnsureCreated();
        var listFile = Path.Combine(AppPaths.TempDirectory, $"pipeline-{Guid.NewGuid():N}.txt");
        await File.WriteAllLinesAsync(listFile, request.Hosts, cancellationToken).ConfigureAwait(false);

        try
        {
            using var session = ProcessSession.Start(new ProcessRequest(request.ExecutablePath, BuildArguments(request, listFile)));
            log($"[cmd] {session.CommandLine}");

            var stderrPump = Task.Run(() => PumpErrorsAsync(session, log), CancellationToken.None);

            try
            {
                await foreach (var line in session.ReadStandardOutputAsync(cancellationToken).ConfigureAwait(false))
                {
                    if (PipelineJsonParser.TryParse(line, request.Kind, out var hit) && hit is not null)
                    {
                        yield return hit;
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
        }
        finally
        {
            try
            {
                File.Delete(listFile);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 临时文件清理失败不影响结果。
            }
        }
    }

    #endregion

    #region Helpers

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
            // 进程退出时流被关闭，属于正常收尾。
        }
    }

    #endregion
}
