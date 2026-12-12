using DroidLink.Infrastructure.Adb;

namespace DroidLink.Infrastructure.Tests;

public sealed class ProcessRunnerTests
{
    [Fact]
    public async Task RunStreamingAsync_EmitsOutputSegments()
    {
        var runner = new ProcessRunner(TestLogger.Create());
        var segments = new List<string>();

        var result = await runner.RunStreamingAsync(
            "cmd.exe",
            new[] { "/c", "echo alpha & echo beta" },
            TimeSpan.FromSeconds(10),
            segment =>
            {
                lock (segments)
                {
                    segments.Add(segment);
                }
            });

        Assert.True(result.Succeeded);
        Assert.Contains(segments, segment => segment.Contains("alpha", StringComparison.Ordinal));
        Assert.Contains(segments, segment => segment.Contains("beta", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RunAsync_Cancellation_KillsProcessAndMarksCanceled()
    {
        var runner = new ProcessRunner(TestLogger.Create());
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        var result = await runner.RunAsync(
            "cmd.exe",
            new[] { "/c", "ping -n 10 127.0.0.1" },
            TimeSpan.FromSeconds(20),
            cts.Token);

        Assert.True(result.Canceled);
        Assert.False(result.TimedOut);
        Assert.Contains("取消", result.StandardError);
    }

    [Fact]
    public async Task RunAsync_Timeout_MarksTimedOut()
    {
        var runner = new ProcessRunner(TestLogger.Create());

        var result = await runner.RunAsync(
            "cmd.exe",
            new[] { "/c", "ping -n 10 127.0.0.1" },
            TimeSpan.FromMilliseconds(300));

        Assert.True(result.TimedOut);
        Assert.False(result.Canceled);
        Assert.Contains("超时", result.StandardError);
    }
}
