using System.Text;

namespace WorkRestTimeBalancer.App.Storage;

/// <summary>
/// Атомарная запись файла: содержимое пишется во временный файл рядом с
/// целевым и заменяет его переименованием. Читатель видит либо старый файл
/// целиком, либо новый целиком, но не половину записи.
/// </summary>
public static class AtomicFile
{
    private static readonly UTF8Encoding Utf8WithoutBom = new(false);

    public static async Task WriteAllTextAsync(string path, string contents, Encoding? encoding = null)
    {
        var directory = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(directory))
        {
            directory = ".";
        }

        Directory.CreateDirectory(directory);
        var tempPath = Path.Combine(
            directory,
            $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            var bytes = (encoding ?? Utf8WithoutBom).GetBytes(contents);
            await using (var stream = new FileStream(
                tempPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                FileOptions.Asynchronous))
            {
                await stream.WriteAsync(bytes).ConfigureAwait(false);
                await stream.FlushAsync().ConfigureAwait(false);
            }

            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // Временный файл не должен прятать исходную ошибку записи.
            }

            throw;
        }
    }
}
