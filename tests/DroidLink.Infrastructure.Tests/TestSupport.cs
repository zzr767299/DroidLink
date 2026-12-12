using DroidLink.Core.Abstractions;
using DroidLink.Core.Configuration;
using DroidLink.Core.Models;
using Serilog;

namespace DroidLink.Infrastructure.Tests;

internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        DirectoryPath = Path.Combine(
            Path.GetTempPath(),
            "DroidLink.Infrastructure.Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DirectoryPath);
    }

    public string DirectoryPath { get; }

    public string File(string name) => Path.Combine(DirectoryPath, name);

    public void Dispose()
    {
        try
        {
            Directory.Delete(DirectoryPath, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

internal sealed class FakeSettingsService : IAppSettingsService
{
    public string SettingsFilePath { get; init; } = "in-memory-settings.json";

    public string? LastError => null;

    public AppSettings Current { get; set; } = new AppSettings().Normalize();

    public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Current.Clone());

    public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        Current = settings.Clone().Normalize();
        return Task.CompletedTask;
    }
}

internal sealed class RecordingOperationLog : IOperationLog
{
    private readonly List<OperationLogEntry> _entries = new();

    public event EventHandler? Changed;

    public IReadOnlyList<OperationLogEntry> GetEntries() => _entries;

    public void Write(OperationLogLevel level, string category, string message)
    {
        _entries.Insert(0, new OperationLogEntry(DateTimeOffset.Now, level, category, message));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        _entries.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

internal sealed record ProcessInvocation(
    string FileName,
    IReadOnlyList<string> Arguments,
    TimeSpan Timeout);

internal sealed class ScriptedProcessRunner : IProcessRunner
{
    private readonly Func<string, IReadOnlyList<string>, ProcessResult> _handler;
    private readonly Func<IReadOnlyList<string>, IReadOnlyList<string>>? _segmentsFactory;

    public ScriptedProcessRunner(
        Func<string, IReadOnlyList<string>, ProcessResult> handler,
        Func<IReadOnlyList<string>, IReadOnlyList<string>>? segmentsFactory = null)
    {
        _handler = handler;
        _segmentsFactory = segmentsFactory;
    }

    public List<ProcessInvocation> Invocations { get; } = new();

    public Task<ProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        Invocations.Add(new ProcessInvocation(fileName, arguments.ToArray(), timeout));
        return Task.FromResult(_handler(fileName, arguments));
    }

    public Task<ProcessResult> RunStreamingAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        Action<string> onOutputSegment,
        CancellationToken cancellationToken = default)
    {
        Invocations.Add(new ProcessInvocation(fileName, arguments.ToArray(), timeout));

        var segments = _segmentsFactory?.Invoke(arguments) ?? Array.Empty<string>();
        foreach (var segment in segments)
        {
            onOutputSegment(segment);
        }

        return Task.FromResult(_handler(fileName, arguments));
    }
}

internal sealed class RecordingProgress<T> : IProgress<T>
{
    private readonly List<T> _values = new();

    public IReadOnlyList<T> Values
    {
        get
        {
            lock (_values)
            {
                return _values.ToArray();
            }
        }
    }

    public void Report(T value)
    {
        lock (_values)
        {
            _values.Add(value);
        }
    }
}

internal static class TestLogger
{
    public static ILogger Create() => new LoggerConfiguration()
        .MinimumLevel.Debug()
        .CreateLogger();
}
