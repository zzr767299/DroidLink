using DroidLink.Core.Configuration;

namespace DroidLink.Core.Abstractions;

/// <summary>JSON 本地配置的读写抽象。</summary>
public interface IAppSettingsService
{
    string SettingsFilePath { get; }

    string? LastError { get; }

    AppSettings Current { get; }

    Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);
}
