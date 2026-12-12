namespace DroidLink.Core.Models;

/// <summary>ADB 操作的可展示结果，不向 UI 泄露异常细节。</summary>
public sealed record OperationResult(bool Success, string Message, string? Detail = null)
{
    public static OperationResult Ok(string message, string? detail = null) => new(true, message, detail);

    public static OperationResult Fail(string message, string? detail = null) => new(false, message, detail);
}
