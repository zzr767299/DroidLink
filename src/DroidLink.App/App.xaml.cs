using System.Windows;
using System.Windows.Threading;
using DroidLink.App.Composition;
using DroidLink.App.Services;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Models;
using DroidLink.Infrastructure.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace DroidLink.App;

public partial class App : Application
{
    private Mutex? _instance;
    private ServiceProvider? _services;
    private DeviceMonitor? _monitor;
    private ILanChannel? _lanChannel;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _instance = new Mutex(false, @"Local\DroidLink.Desktop", out var first);
        if (!first)
        {
            MessageBox.Show("DroidLink 已在运行，请使用已打开的窗口。", "DroidLink");
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        try
        {
            var services = new ServiceCollection();
            services.AddDroidLinkInfrastructure();
            services.AddDroidLinkApp();

            _services = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true
            });

            _services.ConfigureDroidLinkLogging();

            var settingsService = _services.GetRequiredService<IAppSettingsService>();
            var settings = await settingsService.LoadAsync();
            _services.ApplyConfiguredLogLevel(settings.LogLevel);

            var log = _services.GetRequiredService<IOperationLog>();
            log.Write(
                OperationLogLevel.Information,
                "系统",
                $"DroidLink {AppInfo.Version} 已启动 · 配置文件 {settingsService.SettingsFilePath}");

            if (!string.IsNullOrWhiteSpace(settingsService.LastError))
            {
                log.Write(OperationLogLevel.Warning, "配置", settingsService.LastError);
            }

            _monitor = _services.GetRequiredService<DeviceMonitor>();

            var window = _services.GetRequiredService<MainWindow>();
            MainWindow = window;
            window.Show();

            _ = InitializeDeviceMonitorAsync(_monitor, log);

            _lanChannel = _services.GetRequiredService<ILanChannel>();
            _ = StartLanChannelAsync(_lanChannel, log);
            if (settings.AutoStartHotspot)
                _ = _services.GetRequiredService<ViewModels.WirelessViewModel>().StartHotspotCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "应用启动失败");
            MessageBox.Show(
                $"DroidLink 启动失败：\n\n{ex.Message}",
                "DroidLink",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            if (_monitor is not null)
            {
                _monitor.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "关闭设备监视器时出现异常");
        }

        try
        {
            _lanChannel?.StopAsync().Wait(TimeSpan.FromSeconds(3));
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "关闭局域网通道时出现异常");
        }

        Log.CloseAndFlush();
        _services?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _instance?.Dispose();
        base.OnExit(e);
    }

    private static async Task StartLanChannelAsync(ILanChannel channel, IOperationLog log)
    {
        try
        {
            await channel.StartAsync();
            if (channel.Status.State == LanChannelState.Failed)
            {
                log.Write(OperationLogLevel.Warning, "局域网", channel.Status.Message ?? "通道启动失败");
            }
        }
        catch (Exception ex)
        {
            log.Write(OperationLogLevel.Error, "局域网", $"通道启动异常：{ex.Message}");
            Log.Error(ex, "局域网通道启动失败");
        }
    }

    private static async Task InitializeDeviceMonitorAsync(DeviceMonitor monitor, IOperationLog log)
    {
        try
        {
            await monitor.InitializeAsync();
        }
        catch (Exception ex)
        {
            log.Write(OperationLogLevel.Error, "系统", $"设备监视器启动失败：{ex.Message}");
            Log.Error(ex, "设备监视器启动失败");
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error(e.Exception, "未处理的 UI 异常");
        MessageBox.Show(
            $"发生未处理的错误：\n\n{e.Exception.Message}",
            "DroidLink",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        Log.Fatal(e.ExceptionObject as Exception, "未处理的应用程序异常");
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Log.Error(e.Exception, "未观察的任务异常");
        e.SetObserved();
    }
}
