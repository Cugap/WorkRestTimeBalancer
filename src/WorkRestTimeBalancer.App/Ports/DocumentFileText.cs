using System.Text;

namespace WorkRestTimeBalancer.App.Ports;

/// <summary>
/// Кодирование содержимого файла экспорта/импорта: UTF-8 без BOM при записи
/// и декодирование с заменой повреждённых байтов при чтении — как
/// <c>utf8.decode(bytes, allowMalformed: true)</c> во Flutter-версии.
/// </summary>
public static class DocumentFileText
{
    private static readonly UTF8Encoding Utf8WithoutBom = new(false);
    private static readonly UTF8Encoding Utf8MalformedTolerant = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: false);

    public static byte[] Encode(string contents) => Utf8WithoutBom.GetBytes(contents);

    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            bytes = bytes[3..];
        }

        return Utf8MalformedTolerant.GetString(bytes);
    }
}
