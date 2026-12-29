using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Ports;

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

    private readonly Func<IStorageProvider?> _storageProvider;
    private readonly Action<string>? _log;

    public StorageProviderDocumentFileGateway(
        Func<IStorageProvider?> storageProvider,
        Action<string>? log = null)
    {
        _storageProvider = storageProvider;
        _log = log;
    }

    public static StorageProviderDocumentFileGateway ForTopLevel(
        Func<TopLevel?> topLevel,
        Action<string>? log = null) =>
        new(() => topLevel()?.StorageProvider, log);

    public async Task<bool> SaveAsync(string contents, string suggestedName)
    {
        try
        {
            return await OnUiThreadAsync(async () =>
            {
                var provider = _storageProvider();
                if (provider is null)
                {
                    return false;
                }

                var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = SaveDialogTitle,
                    SuggestedFileName = suggestedName,
                    DefaultExtension = "json",
                    FileTypeChoices = [JsonFileType],
                });
                if (file is null)
                {
                    return false;
                }

                var bytes = DocumentFileText.Encode(contents);
                await using var stream = await file.OpenWriteAsync();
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
                var provider = _storageProvider();
                if (provider is null)
                {
                    return null;
                }

                var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = OpenDialogTitle,
                    AllowMultiple = false,
                    FileTypeFilter = [JsonFileType],
                });
                if (files.Count == 0)
                {
                    return null;
                }

                await using var stream = await files[0].OpenReadAsync();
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
