using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SubfinderGUI.Services;

/// <summary>
/// 一次外部进程调用的描述。
/// </summary>
public sealed record ProcessRequest(string FileName, IReadOnlyList<string> Arguments, string? WorkingDirectory = null);

/// <summary>
/// 外部进程的执行结果。
/// </summary>
public sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError, bool Canceled);

/// <summary>
/// 外部进程的包装，暴露逐行读取的异步流与可控终止能力。
/// </summary>
public sealed class ProcessSession : IDisposable
{
    #region Fields

    private readonly Process _process;
    private bool _disposed;

    #endregion

    #region Construction

    private ProcessSession(Process process, string commandLine)
    {
        _process = process;
        CommandLine = commandLine;
    }

    /// <summary>
    /// 启动进程。参数通过 <see cref="ProcessStartInfo.ArgumentList"/> 逐个传递，避免拼接引号导致的注入与路径问题。
    /// </summary>
    public static ProcessSession Start(ProcessRequest request)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = request.FileName,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        if (!string.IsNullOrWhiteSpace(request.WorkingDirectory))
        {
            startInfo.WorkingDirectory = request.WorkingDirectory;
        }

        foreach (var argument in request.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            process.Dispose();
            throw new InvalidOperationException($"无法启动进程: {request.FileName}");
        }

        return new ProcessSession(process, BuildCommandLine(startInfo));
    }

    #endregion

    #region Properties

    /// <summary>可复制的等价命令行文本。</summary>
    public string CommandLine { get; }

    /// <summary>进程号。</summary>
    public int ProcessId => _process.Id;

    /// <summary>读取标准输出时发生的异常，正常结束为 <c>null</c>。</summary>
    public Exception? OutputReadError { get; private set; }

    #endregion

    #region Streaming

    /// <summary>按行读取标准输出。</summary>
    public IAsyncEnumerable<string> ReadStandardOutputAsync(CancellationToken cancellationToken) =>
        ReadLinesAsync(_process.StandardOutput, cancellationToken, captureError: true);

    /// <summary>按行读取标准错误。</summary>
    public IAsyncEnumerable<string> ReadStandardErrorAsync(CancellationToken cancellationToken) =>
        ReadLinesAsync(_process.StandardError, cancellationToken, captureError: false);

    private async IAsyncEnumerable<string> ReadLinesAsync(
        StreamReader reader,
        [EnumeratorCancellation] CancellationToken cancellationToken,
        bool captureError)
    {
        while (true)
        {
            string? line;

            try
            {
                line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                yield break;
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
            {
                // 记录后结束，交给调用方决定是否按失败处理，避免静默吞掉引擎输出中断。
                if (captureError)
                {
                    OutputReadError = ex;
                }

                yield break;
            }

            if (line is null)
            {
                yield break;
            }

            yield return line;
        }
    }

    #endregion

    #region Lifetime

    /// <summary>等待进程退出，取消时终止整个进程树。</summary>
    public async Task<int> WaitForExitAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Terminate();
            throw;
        }

        return _process.ExitCode;
    }

    /// <summary>终止进程及其子进程，subfinder 会派生解析协程，必须整棵树一起结束。</summary>
    public void Terminate()
    {
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // 进程已退出，无需处理。
        }
        catch (Win32Exception)
        {
            // 权限不足时放弃，避免终止流程被异常打断。
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _process.Dispose();
    }

    #endregion

    #region Helpers

    private static string BuildCommandLine(ProcessStartInfo startInfo)
    {
        var builder = new StringBuilder(Quote(startInfo.FileName));
        foreach (var argument in startInfo.ArgumentList)
        {
            builder.Append(' ').Append(Quote(argument));
        }

        return builder.ToString();

        static string Quote(string value) =>
            value.Contains(' ') || value.Contains('"') ? $"\"{value.Replace("\"", "\\\"")}\"" : value;
    }

    #endregion
}

/// <summary>
/// 一次性执行的进程调用器，用于版本探测等短任务。
/// </summary>
public interface IProcessRunner
{
    /// <summary>执行进程并收集全部输出。</summary>
    Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default);
}

/// <inheritdoc />
public sealed class ProcessRunner : IProcessRunner
{
    #region Public Methods

    public async Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default)
    {
        using var session = ProcessSession.Start(request);

        var outputTask = CollectAsync(session.ReadStandardOutputAsync(cancellationToken));
        var errorTask = CollectAsync(session.ReadStandardErrorAsync(cancellationToken));

        var exitCode = 0;
        var canceled = false;

        try
        {
            exitCode = await session.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            canceled = true;
        }

        var output = await outputTask.ConfigureAwait(false);
        var error = await errorTask.ConfigureAwait(false);

        return new ProcessResult(exitCode, output, error, canceled);
    }

    #endregion

    #region Helpers

    private static async Task<string> CollectAsync(IAsyncEnumerable<string> lines)
    {
        var builder = new StringBuilder();
        await foreach (var line in lines.ConfigureAwait(false))
        {
            builder.AppendLine(line);
        }

        return builder.ToString();
    }

    #endregion
}
