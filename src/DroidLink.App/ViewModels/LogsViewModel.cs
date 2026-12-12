using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DroidLink.App.Services;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Models;

namespace DroidLink.App.ViewModels;

public sealed record LogLevelFilter(string Label, OperationLogLevel? Level);

public sealed partial class LogsViewModel : PageViewModelBase, INavigationAware
{
    private readonly IOperationLog _operationLog;
    private readonly IDialogService _dialogs;

    public LogsViewModel(IOperationLog operationLog, IDialogService dialogs)
    {
        _operationLog = operationLog;
        _dialogs = dialogs;

        Filters = new[]
        {
            new LogLevelFilter("全部", null),
            new LogLevelFilter("信息", OperationLogLevel.Information),
            new LogLevelFilter("警告", OperationLogLevel.Warning),
            new LogLevelFilter("错误", OperationLogLevel.Error),
            new LogLevelFilter("调试", OperationLogLevel.Debug)
        };

        SelectedFilter = Filters[0];
    }

    public IReadOnlyList<LogLevelFilter> Filters { get; }

    [ObservableProperty]
    private LogLevelFilter? _selectedFilter;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEntries))]
    private IReadOnlyList<OperationLogEntry> _entries = Array.Empty<OperationLogEntry>();

    [ObservableProperty]
    private int _totalCount;

    public bool HasEntries => Entries.Count > 0;

    [RelayCommand]
    private void Refresh()
    {
        var all = _operationLog.GetEntries();
        TotalCount = all.Count;

        Entries = SelectedFilter?.Level is { } level
            ? all.Where(entry => entry.Level == level).ToArray()
            : all;
    }

    [RelayCommand]
    private void Clear()
    {
        if (!_dialogs.Confirm("清空操作日志", "确定要清空当前操作日志吗？磁盘上的 Serilog 日志文件不会被删除。"))
        {
            return;
        }

        _operationLog.Clear();
        Refresh();
    }

    partial void OnSelectedFilterChanged(LogLevelFilter? value) => Refresh();

    public Task OnNavigatedToAsync()
    {
        Refresh();
        return Task.CompletedTask;
    }
}
