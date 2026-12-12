using DroidLink.Core.Models;

namespace DroidLink.Core.Abstractions;

/// <summary>内存中的操作日志（同时由 Infrastructure 写入 Serilog 文件）。</summary>
public interface IOperationLog
{
    event EventHandler? Changed;

    IReadOnlyList<OperationLogEntry> GetEntries();

    void Write(OperationLogLevel level, string category, string message);

    void Clear();
}
