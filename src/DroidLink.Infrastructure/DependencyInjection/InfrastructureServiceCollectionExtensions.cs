using System.Text;
using System.Text.Json;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Models;
using DroidLink.Infrastructure.Adb;
using DroidLink.Infrastructure.Configuration;
using DroidLink.Infrastructure.History;
using DroidLink.Infrastructure.Logging;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Core;

namespace DroidLink.Infrastructure.DependencyInjection;

public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>注册 ADB、配置、历史、日志与日志级别控制实现。</summary>
    public static IServiceCollection AddDroidLinkInfrastructure(
        this IServiceCollection services,
        string? dataDirectory = null)
    {
        var root = string.IsNullOrWhiteSpace(dataDirectory) ? AppPaths.RootDirectory : dataDirectory;

        services.AddSingleton<LoggingLevelSwitch>(_ => LoggingSetup.CreateLevelSwitch());
        services.AddSingleton<ILogLevelController, SerilogLevelController>();
        services.AddSingleton<Serilog.ILogger>(_ => Log.Logger);
        services.AddSingleton<IProcessRunner, ProcessRunner>();
        services.AddSingleton<IAppSettingsService>(provider =>
            new JsonAppSettingsService(
                Path.Combine(root, "settings.json"),
                provider.GetRequiredService<Serilog.ILogger>()));
        services.AddSingleton<IOperationLog>(provider =>
            new OperationLog(provider.GetRequiredService<Serilog.ILogger>()));
        services.AddSingleton<IActivityStore>(provider =>
            new JsonActivityStore(
                Path.Combine(root, "activity.json"),
                provider.GetRequiredService<Serilog.ILogger>()));
        services.AddSingleton<IAdbService, AdbService>();
        services.AddSingleton<ILanProbe, Networking.LanPortProbe>();
        services.AddSingleton<ILocalNetworkProvider, Networking.LocalNetworkProvider>();
        services.AddSingleton<ILanChannel, Lan.LanChannel>();

        return services;
    }

    /// <summary>在启动时初始化 Serilog（文件 + Debug 输出）。</summary>
    public static void ConfigureDroidLinkLogging(this IServiceProvider provider)
    {
        LoggingSetup.Configure(provider.GetRequiredService<LoggingLevelSwitch>());
    }

    /// <summary>按设置切换日志级别，立即生效。</summary>
    public static void ApplyConfiguredLogLevel(this IServiceProvider provider, string level)
    {
        provider.GetRequiredService<ILogLevelController>().Apply(level);
    }
}
