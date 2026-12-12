using System.Text;
using System.Text.Json;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Models;
using Serilog;

namespace DroidLink.Infrastructure.History;

/// <summary>
/// 安装 / 传输历史的 JSON 存储。最新记录在前，每类最多保留 50 条。
/// </summary>
public sealed class JsonActivityStore : IActivityStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly ILogger _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly int _capacity;
    private StoreDocument? _cache;

    public JsonActivityStore(string storageFilePath, ILogger logger, int capacity = 50)
    {
        StorageFilePath = storageFilePath ?? throw new ArgumentNullException(nameof(storageFilePath));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _capacity = Math.Max(1, capacity);
    }

    public string StorageFilePath { get; }

    public async Task<IReadOnlyList<ApkInstallRecord>> GetApkInstallsAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var document = await LoadDocumentAsync(cancellationToken).ConfigureAwait(false);
            return document.ApkInstalls.ToArray();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<FileTransferRecord>> GetTransfersAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var document = await LoadDocumentAsync(cancellationToken).ConfigureAwait(false);
            return document.Transfers.ToArray();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task AddApkInstallAsync(
        ApkInstallRecord record,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var document = await LoadDocumentAsync(cancellationToken).ConfigureAwait(false);
            document.ApkInstalls.Insert(0, record);
            Trim(document.ApkInstalls);
            await SaveDocumentAsync(document, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task AddTransferAsync(
        FileTransferRecord record,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var document = await LoadDocumentAsync(cancellationToken).ConfigureAwait(false);
            document.Transfers.Insert(0, record);
            Trim(document.Transfers);
            await SaveDocumentAsync(document, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _cache = new StoreDocument();
            await SaveDocumentAsync(_cache, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<StoreDocument> LoadDocumentAsync(CancellationToken cancellationToken)
    {
        if (_cache is not null)
        {
            return _cache;
        }

        if (!File.Exists(StorageFilePath))
        {
            _cache = new StoreDocument();
            return _cache;
        }

        try
        {
            var json = await File.ReadAllTextAsync(StorageFilePath, Encoding.UTF8, cancellationToken)
                .ConfigureAwait(false);
            _cache = JsonSerializer.Deserialize<StoreDocument>(json, SerializerOptions) ?? new StoreDocument();
            _cache.ApkInstalls ??= new List<ApkInstallRecord>();
            _cache.Transfers ??= new List<FileTransferRecord>();
            Trim(_cache.ApkInstalls);
            Trim(_cache.Transfers);
            return _cache;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            BackupCorruptedFile();
            _logger.Warning(ex, "历史记录 {Path} 读取失败，已使用空记录", StorageFilePath);
            _cache = new StoreDocument();
            return _cache;
        }
    }

    private async Task SaveDocumentAsync(StoreDocument document, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(StorageFilePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempFile = StorageFilePath + ".tmp";
        var json = JsonSerializer.Serialize(document, SerializerOptions);
        await File.WriteAllTextAsync(tempFile, json, new UTF8Encoding(false), cancellationToken)
            .ConfigureAwait(false);
        File.Move(tempFile, StorageFilePath, overwrite: true);
    }

    private void Trim<T>(List<T> items)
    {
        if (items.Count > _capacity)
        {
            items.RemoveRange(_capacity, items.Count - _capacity);
        }
    }

    private void BackupCorruptedFile()
    {
        try
        {
            var backup = $"{StorageFilePath}.corrupt-{DateTime.Now:yyyyMMddHHmmss}";
            File.Copy(StorageFilePath, backup, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warning(ex, "备份损坏的历史记录失败");
        }
    }

    private sealed class StoreDocument
    {
        public List<ApkInstallRecord> ApkInstalls { get; set; } = new();

        public List<FileTransferRecord> Transfers { get; set; } = new();
    }
}
