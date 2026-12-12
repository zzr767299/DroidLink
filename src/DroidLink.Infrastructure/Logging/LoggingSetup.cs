using DroidLink.Core.Abstractions;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace DroidLink.Infrastructure.Logging;

/// <summary>Serilog 的启动配置与运行期级别切换。</summary>
public static class LoggingSetup
{
    public static LoggingLevelSwitch CreateLevelSwitch() =>
        new(LogEventLevel.Information);

    public static void Configure(LoggingLevelSwitch levelSwitch)
    {
        var logDirectory = Configuration.AppPaths.LogDirectory;
        Configuration.AppPaths.EnsureDirectory(logDirectory);

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.ControlledBy(levelSwitch)
            .Enrich.FromLogContext()
            .WriteTo.Debug()
            .WriteTo.File(
                Path.Combine(logDirectory, "droidlink-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7,
                shared: true,
                outputTemplate:
                "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
            .CreateLogger();
    }

    public static LogEventLevel Parse(string? level) =>
        level?.Trim().ToLowerInvariant() switch
        {
            "debug" => LogEventLevel.Debug,
            "warning" => LogEventLevel.Warning,
            "error" => LogEventLevel.Error,
            _ => LogEventLevel.Information
        };
}

public sealed class SerilogLevelController : ILogLevelController
{
    private readonly LoggingLevelSwitch _levelSwitch;

    public SerilogLevelController(LoggingLevelSwitch levelSwitch)
    {
        _levelSwitch = levelSwitch ?? throw new ArgumentNullException(nameof(levelSwitch));
    }

    public void Apply(string level)
    {
        _levelSwitch.MinimumLevel = LoggingSetup.Parse(level);
    }
}
