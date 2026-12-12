using DroidLink.Core.Abstractions;
using DroidLink.Core.Models;
using Serilog;

namespace DroidLink.Infrastructure.Logging;

/// <summary>
/// 内存操作日志 + Serilog 文件日志的组合。内存保留最近 500 条供“操作日志”页面展示。
/// </summary>
public sealed class OperationLog : IOperationLog
{
    private const int Capacity = 500;

    private readonly ILogger _logger;
    private readonly object _gate = new();
    private readonly LinkedList<OperationLogEntry> _entries = new();

    public OperationLog(ILogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public event EventHandler? Changed;

    public IReadOnlyList<OperationLogEntry> GetEntries()
    {
        lock (_gate)
        {
            return _entries.ToArray();
        }
    }

    public void Write(OperationLogLevel level, string category, string message)
    {
        var entry = new OperationLogEntry(DateTimeOffset.Now, level, category, message);

        lock (_gate)
        {
            _entries.AddFirst(entry);
            while (_entries.Count > Capacity)
            {
                _entries.RemoveLast();
            }
        }

        _logger.Write(MapLevel(level), "[{Category}] {Message}", category, message);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
        }

        _logger.Information("操作日志已清空");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static Serilog.Events.LogEventLevel MapLevel(OperationLogLevel level) => level switch
    {
        OperationLogLevel.Debug => Serilog.Events.LogEventLevel.Debug,
        OperationLogLevel.Warning => Serilog.Events.LogEventLevel.Warning,
        OperationLogLevel.Error => Serilog.Events.LogEventLevel.Error,
        _ => Serilog.Events.LogEventLevel.Information
    };
}
