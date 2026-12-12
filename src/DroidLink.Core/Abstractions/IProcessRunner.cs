namespace DroidLink.Core.Abstractions;

/// <summary>外部进程执行结果。</summary>
public sealed record ProcessResult(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    bool TimedOut = false,
    bool Canceled = false)
{
    public bool Succeeded => ExitCode == 0 && !TimedOut && !Canceled;

    public string CombinedOutput => string.Join(
        Environment.NewLine,
        new[] { StandardOutput, StandardError }.Where(text => !string.IsNullOrWhiteSpace(text)));
}

/// <summary>可替换的进程执行器，便于对 ADB 适配层做单元测试。</summary>
public interface IProcessRunner
{
    Task<ProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 流式执行：按 \r / \n 切分输出片段并即时回调，用于 adb push/pull 的百分比进度。
    /// </summary>
    Task<ProcessResult> RunStreamingAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        Action<string> onOutputSegment,
        CancellationToken cancellationToken = default);
}
