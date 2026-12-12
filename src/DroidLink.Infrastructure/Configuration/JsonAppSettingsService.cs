using System.Text;
using System.Text.Json;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Configuration;
using Serilog;

namespace DroidLink.Infrastructure.Configuration;

/// <summary>
/// JSON 配置存储。写入使用临时文件 + 原子替换；读取损坏文件时自动备份并回退默认值。
/// </summary>
public sealed class JsonAppSettingsService : IAppSettingsService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly ILogger _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private AppSettings _current = new AppSettings().Normalize();

    public JsonAppSettingsService(string settingsFilePath, ILogger logger)
    {
        SettingsFilePath = settingsFilePath ?? throw new ArgumentNullException(nameof(settingsFilePath));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string SettingsFilePath { get; }

    public string? LastError { get; private set; }

    public AppSettings Current => _current.Clone();

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                LastError = null;
                _current = new AppSettings().Normalize();
                return _current.Clone();
            }

            try
            {
                var json = await File.ReadAllTextAsync(SettingsFilePath, Encoding.UTF8, cancellationToken)
                    .ConfigureAwait(false);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions)
                             ?? new AppSettings();
                _current = loaded.Normalize();
                LastError = null;
                _logger.Information("已加载配置文件 {Path}", SettingsFilePath);
                return _current.Clone();
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                LastError = $"配置文件读取失败，已使用默认设置：{ex.Message}";
                BackupCorruptedFile();
                _current = new AppSettings().Normalize();
                _logger.Warning(ex, "配置文件 {Path} 读取失败，已回退默认设置", SettingsFilePath);
                return _current.Clone();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var normalized = settings.Clone().Normalize();
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var directory = Path.GetDirectoryName(SettingsFilePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempFile = SettingsFilePath + ".tmp";
            var json = JsonSerializer.Serialize(normalized, SerializerOptions);
            await File.WriteAllTextAsync(tempFile, json, new UTF8Encoding(false), cancellationToken)
                .ConfigureAwait(false);
            File.Move(tempFile, SettingsFilePath, overwrite: true);

            _current = normalized;
            LastError = null;
            _logger.Information("配置已保存到 {Path}", SettingsFilePath);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void BackupCorruptedFile()
    {
        try
        {
            var backup = $"{SettingsFilePath}.corrupt-{DateTime.Now:yyyyMMddHHmmss}";
            File.Copy(SettingsFilePath, backup, overwrite: true);
            _logger.Warning("损坏的配置文件已备份到 {Backup}", backup);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warning(ex, "备份损坏的配置文件失败");
        }
    }
}
