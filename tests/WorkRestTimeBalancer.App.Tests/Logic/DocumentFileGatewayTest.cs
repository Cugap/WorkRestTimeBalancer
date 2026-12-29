using Avalonia.Headless.XUnit;
using Avalonia.Platform.Storage;
using WorkRestTimeBalancer.App.Ports;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class DocumentFileGatewayTest
{
    [AvaloniaFact]
    public async Task SaveUsesExportDialogTitleSuggestionAndJsonType()
    {
        var backend = new FakeDialogBackend();
        var gateway = new StorageProviderDocumentFileGateway(backend);

        var saved = await gateway.SaveAsync("{\"formatVersion\":1}", "work-rest-backup.json");

        Assert.True(saved);
        Assert.NotNull(backend.LastSaveOptions);
        Assert.Equal("Экспорт данных", backend.LastSaveOptions!.Title);
        Assert.Equal("work-rest-backup.json", backend.LastSaveOptions.SuggestedFileName);
        Assert.Equal("json", backend.LastSaveOptions.DefaultExtension);
        var type = Assert.Single(backend.LastSaveOptions.FileTypeChoices!);
        Assert.NotNull(type.Patterns);
        Assert.Contains("*.json", type.Patterns!);
        Assert.NotNull(type.MimeTypes);
        Assert.Contains("application/json", type.MimeTypes!);
        Assert.Equal("{\"formatVersion\":1}", backend.SavedText);
        Assert.False(backend.SavedBytes!.Length >= 3 &&
            backend.SavedBytes[0] == 0xEF &&
            backend.SavedBytes[1] == 0xBB &&
            backend.SavedBytes[2] == 0xBF);
    }

    [AvaloniaFact]
    public async Task SaveCancelReturnsFalseWithoutError()
    {
        var backend = new FakeDialogBackend { CancelWrite = true };
        var gateway = new StorageProviderDocumentFileGateway(backend);

        Assert.False(await gateway.SaveAsync("{}", "work-rest-backup.json"));
    }

    [AvaloniaFact]
    public async Task SaveErrorIsLoggedAndReturnsFalse()
    {
        var logs = new List<string>();
        var backend = new FakeDialogBackend { OpenWriteFailure = new IOException("disk full") };
        var gateway = new StorageProviderDocumentFileGateway(backend, logs.Add);

        Assert.False(await gateway.SaveAsync("{}", "work-rest-backup.json"));
        Assert.Contains(logs, message => message.Contains("cannot save export", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task PickUsesImportDialogFilterAndDecodesMalformedUtf8()
    {
        var backend = new FakeDialogBackend
        {
            ReadContent = new byte[] { 0xEF, 0xBB, 0xBF, (byte)'{', 0xC3, (byte)'}' },
        };
        var gateway = new StorageProviderDocumentFileGateway(backend);

        var picked = await gateway.PickAsync();

        Assert.Equal("{\uFFFD}", picked);
        Assert.NotNull(backend.LastOpenOptions);
        Assert.Equal("Импорт данных", backend.LastOpenOptions!.Title);
        Assert.False(backend.LastOpenOptions.AllowMultiple);
        var type = Assert.Single(backend.LastOpenOptions.FileTypeFilter!);
        Assert.NotNull(type.Patterns);
        Assert.Contains("*.json", type.Patterns!);
        Assert.NotNull(type.MimeTypes);
        Assert.Contains("application/json", type.MimeTypes!);
    }

    [AvaloniaFact]
    public async Task PickCancelReturnsNull()
    {
        var gateway = new StorageProviderDocumentFileGateway(new FakeDialogBackend());

        Assert.Null(await gateway.PickAsync());
    }

    [AvaloniaFact]
    public async Task PickErrorIsLoggedAndReturnsNull()
    {
        var logs = new List<string>();
        var backend = new FakeDialogBackend { OpenReadFailure = new IOException("denied") };
        var gateway = new StorageProviderDocumentFileGateway(backend, logs.Add);

        Assert.Null(await gateway.PickAsync());
        Assert.Contains(logs, message => message.Contains("cannot read import", StringComparison.Ordinal));
    }

    private sealed class FakeDialogBackend : IDocumentFileDialogBackend
    {
        public FilePickerSaveOptions? LastSaveOptions { get; private set; }

        public FilePickerOpenOptions? LastOpenOptions { get; private set; }

        public bool CancelWrite { get; set; }

        public Exception? OpenWriteFailure { get; set; }

        public Exception? OpenReadFailure { get; set; }

        public byte[]? SavedBytes { get; private set; }

        public string? SavedText => SavedBytes is null ? null : DocumentFileText.Decode(SavedBytes);

        public byte[]? ReadContent { get; set; }

        public Task<Stream?> OpenWriteAsync(FilePickerSaveOptions options)
        {
            LastSaveOptions = options;
            if (OpenWriteFailure is not null)
            {
                throw OpenWriteFailure;
            }

            return Task.FromResult<Stream?>(
                CancelWrite ? null : new CaptureStream(bytes => SavedBytes = bytes));
        }

        public Task<Stream?> OpenReadAsync(FilePickerOpenOptions options)
        {
            LastOpenOptions = options;
            if (OpenReadFailure is not null)
            {
                throw OpenReadFailure;
            }

            if (ReadContent is null)
            {
                return Task.FromResult<Stream?>(null);
            }

            return Task.FromResult<Stream?>(new MemoryStream(ReadContent));
        }
    }

    private sealed class CaptureStream : MemoryStream
    {
        private readonly Action<byte[]> _onDispose;
        private bool _captured;

        public CaptureStream(Action<byte[]> onDispose) => _onDispose = onDispose;

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_captured)
            {
                _captured = true;
                _onDispose(ToArray());
            }

            base.Dispose(disposing);
        }
    }
}
