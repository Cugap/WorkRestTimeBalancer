using System.Text;

namespace WorkRestTimeBalancer.App.Notifications;

/// <summary>
/// Сборка аргумента <c>osascript -e</c> для показа уведомления. Значения
/// заворачиваются в строковый литерал AppleScript с экранированием, поэтому
/// кавычка или обратный слэш в заголовке/теле не могут закрыть литерал и
/// вписать свою команду.
/// </summary>
public static class MacAppleScript
{
    /// <summary>
    /// Литерал AppleScript: значение в двойных кавычках, где обратный слэш,
    /// кавычка и переводы строки экранированы.
    /// </summary>
    public static string Quote(string? value)
    {
        var builder = new StringBuilder((value?.Length ?? 0) + 2);
        builder.Append('"');
        foreach (var c in value ?? string.Empty)
        {
            switch (c)
            {
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                default:
                    builder.Append(c);
                    break;
            }
        }

        builder.Append('"');
        return builder.ToString();
    }

    /// <summary>
    /// Аргумент <c>osascript -e</c>: <c>display notification "&lt;body&gt;"
    /// with title "&lt;title&gt;"</c>.
    /// </summary>
    public static string NotificationScript(string? title, string? body) =>
        $"display notification {Quote(body)} with title {Quote(title)}";
}
