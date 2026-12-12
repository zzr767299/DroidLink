using System.Diagnostics;
using System.Text;
using DroidLink.Core.Abstractions;
using Serilog;

namespace DroidLink.Infrastructure.Adb;

/// <summary>
/// 基于 System.Diagnostics.Process 的外部进程执行器。
/// 支持超时、取消、进程树终止，以及按 \r / \n 切分的流式输出回调。
/// </summary>
public sealed class ProcessRunner : IProcessRunner
{
    private readonly ILogger _logger;

    public ProcessRunner(ILogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task<ProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default) =>
        RunCoreAsync(fileName, arguments, timeout, null, cancellationToken);

    public Task<ProcessResult> RunStreamingAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        Action<string> onOutputSegment,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(onOutputSegment);
        return RunCoreAsync(fileName, arguments, timeout, onOutputSegment, cancellationToken);
    }

    private async Task<ProcessResult> RunCoreAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        Action<string>? onOutputSegment,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(arguments);

        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };

        try
        {
            if (!process.Start())
            {
                return new ProcessResult(-1, string.Empty, "无法启动 ADB 进程");
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _logger.Error(ex, "启动进程 {File} 失败", fileName);
            return new ProcessResult(-1, string.Empty, ex.Message);
        }

        using var timeoutSource = new CancellationTokenSource(timeout);
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeoutSource.Token);

        // stdout / stderr 两个泵可能同时回调，串行化避免进度状态竞争。
        var outputLock = new object();
        Action<string>? serializedCallback = onOutputSegment is null
            ? null
            : segment =>
            {
                lock (outputLock)
                {
                    onOutputSegment(segment);
                }
            };

        Task<string>? stdoutTask = null;
        Task<string>? stderrTask = null;

        try
        {
            stdoutTask = PumpAsync(process.StandardOutput, serializedCallback);
            stderrTask = PumpAsync(process.StandardError, serializedCallback);
            await process.WaitForExitAsync(linkedSource.Token).ConfigureAwait(false);

            var stdout = await stdoutTask.ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);
            return new ProcessResult(process.ExitCode, stdout.TrimEnd(), stderr.TrimEnd());
        }
        catch (OperationCanceledException)
        {
            var timedOut = timeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested;
            var canceled = cancellationToken.IsCancellationRequested;

            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                _logger.Debug(ex, "终止 ADB 进程时出现异常");
            }

            try
            {
                await process.WaitForExitAsync(CancellationToken.None)
                    .WaitAsync(TimeSpan.FromSeconds(2))
                    .ConfigureAwait(false);

                if (stdoutTask is not null && stderrTask is not null)
                {
                    await Task.WhenAll(stdoutTask, stderrTask)
                        .WaitAsync(TimeSpan.FromSeconds(2))
                        .ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is TimeoutException or OperationCanceledException or IOException)
            {
                _logger.Debug(ex, "读取已终止进程的输出时出现异常");
            }

            var message = timedOut
                ? $"命令执行超时（{timeout.TotalSeconds:0} 秒）"
                : "命令已取消";

            return new ProcessResult(-1, string.Empty, message, timedOut, canceled);
        }
    }

    private static async Task<string> PumpAsync(StreamReader reader, Action<string>? onSegment)
    {
        var fullOutput = new StringBuilder();
        var segment = new StringBuilder();
        var buffer = new char[4096];

        while (true)
        {
            int read;
            try
            {
                read = await reader.ReadAsync(buffer.AsMemory(0, buffer.Length)).ConfigureAwait(false);
            }
            catch (IOException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }

            if (read == 0)
            {
                break;
            }

            fullOutput.Append(buffer, 0, read);

            for (var index = 0; index < read; index++)
            {
                var current = buffer[index];
                if (current is '\r' or '\n')
                {
                    FlushSegment();
                }
                else
                {
                    segment.Append(current);
                }
            }
        }

        FlushSegment();
        return fullOutput.ToString();

        void FlushSegment()
        {
            if (segment.Length == 0)
            {
                return;
            }

            var text = segment.ToString();
            segment.Clear();

            if (onSegment is null)
            {
                return;
            }

            try
            {
                onSegment(text);
            }
            catch (Exception)
            {
                // 进度回调不能影响 ADB 命令本身。
            }
        }
    }
}
