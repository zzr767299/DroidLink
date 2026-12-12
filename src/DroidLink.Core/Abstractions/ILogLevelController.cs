namespace DroidLink.Core.Abstractions;

/// <summary>运行期日志级别控制（对应 Serilog 的 MinimumLevel）。</summary>
public interface ILogLevelController
{
    void Apply(string level);
}
