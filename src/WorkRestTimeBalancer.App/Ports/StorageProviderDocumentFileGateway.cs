using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Ports;

/// <summary>
/// Тонкий шов над системным диалогом файлов: показывает диалог и отдаёт
/// поток выбранного файла. В приложении это Avalonia StorageProvider, в
/// тестах — фейк (типы Avalonia StorageProvider недоступны для реализации).
/// </summary>
public interface IDocumentFileDialogBackend
{
    Task<Stream?> OpenWriteAsync(FilePickerSaveOptions options);

    Task<Stream?> OpenReadAsync(FilePickerOpenOptions options);
}

/// <summary>Диалоги файлов через Avalonia StorageProvider.</summary>
public sealed class StorageProviderDocumentFileDialogBackend : IDocumentFileDialogBackend
{
    private readonly Func<IStorageProvider?> _storageProvider;

    public StorageProviderDocumentFileDialogBackend(Func<IStorageProvider?> storageProvider)
    {
        _storageProvider = storageProvider;
    }

    public async Task<Stream?> OpenWriteAsync(FilePickerSaveOptions options)
    {
        var provider = _storageProvider();
        if (provider is null)
        {
            return null;
        }

        var file = await provider.SaveFilePickerAsync(options).ConfigureAwait(false);
        return file is null ? null : await file.OpenWriteAsync().ConfigureAwait(false);
    }

    public async Task<Stream?> OpenReadAsync(FilePickerOpenOptions options)
    {
        var provider = _storageProvider();
        if (provider is null)
        {
            return null;
        }

        var files = await provider.OpenFilePickerAsync(options).ConfigureAwait(false);
        return files.Count == 0 ? null : await files[0].OpenReadAsync().ConfigureAwait(false);
    }
}

/// <summary>
/// Файловые диалоги экспорта и импорта через Avalonia StorageProvider.
/// Работает и на desktop, и на Android: голова передаёт способ получить
/// текущий TopLevel (окно или корневое представление активности).
/// </summary>
public sealed class StorageProviderDocumentFileGateway : DocumentFileGateway
{
    public const string SaveDialogTitle = "Экспорт данных";
    public const string OpenDialogTitle = "Импорт данных";

    private static readonly FilePickerFileType JsonFileType = new("JSON")
    {
        Patterns = ["*.json"],
        MimeTypes = ["application/json"],
    };

    private readonly IDocumentFileDialogBackend _backend;
    private readonly Action<string>? _log;

    public StorageProviderDocumentFileGateway(
        IDocumentFileDialogBackend backend,
        Action<string>? log = null)
    {
        _backend = backend;
        _log = log;
    }

    public static StorageProviderDocumentFileGateway ForTopLevel(
        Func<TopLevel?> topLevel,
        Action<string>? log = null) =>
        new(new StorageProviderDocumentFileDialogBackend(() => topLevel()?.StorageProvider), log);

    public async Task<bool> SaveAsync(string contents, string suggestedName)
    {
        try
        {
            return await OnUiThreadAsync(async () =>
            {
                var options = new FilePickerSaveOptions
                {
                    Title = SaveDialogTitle,
                    SuggestedFileName = suggestedName,
                    DefaultExtension = "json",
                    FileTypeChoices = [JsonFileType],
                };
                await using var stream = await _backend.OpenWriteAsync(options).ConfigureAwait(true);
                if (stream is null)
                {
                    return false;
                }

                var bytes = DocumentFileText.Encode(contents);
                await stream.WriteAsync(bytes).ConfigureAwait(true);
                await stream.FlushAsync().ConfigureAwait(true);
                return true;
            }).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            _log?.Invoke($"file gateway: cannot save export: {error}");
            return false;
        }
    }

    public async Task<string?> PickAsync()
    {
        try
        {
            return await OnUiThreadAsync(async () =>
            {
                var options = new FilePickerOpenOptions
                {
                    Title = OpenDialogTitle,
                    AllowMultiple = false,
                    FileTypeFilter = [JsonFileType],
                };
                await using var stream = await _backend.OpenReadAsync(options).ConfigureAwait(true);
                if (stream is null)
                {
                    return null;
                }

                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer).ConfigureAwait(true);
                return DocumentFileText.Decode(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
            }).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            _log?.Invoke($"file gateway: cannot read import: {error}");
            return null;
        }
    }

    private static async Task<T> OnUiThreadAsync<T>(Func<Task<T>> action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            return await action().ConfigureAwait(true);
        }

        return await Dispatcher.UIThread.InvokeAsync(action);
    }
}
