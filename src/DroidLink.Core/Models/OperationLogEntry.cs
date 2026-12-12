namespace DroidLink.Core.Models;

public enum OperationLogLevel
{
    Debug,
    Information,
    Warning,
    Error
}

public sealed record OperationLogEntry(
    DateTimeOffset Timestamp,
    OperationLogLevel Level,
    string Category,
    string Message);
