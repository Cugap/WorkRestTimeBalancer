using System.Globalization;
using System.Text;
using WorkRestTimeBalancer.App.Notifications;

namespace WorkRestTimeBalancer.Desktop.Platform;

/// <summary>Учётные имена Windows-уведомлений: AUMID, ярлык, обработчик нажатия.</summary>
public static class WindowsNotificationConstants
{
    public const string Aumid = "Com.Cugap.WorkRestTimeBalancer";
    public const string ShortcutName = "WorkRestTimeBalancer.lnk";
    public const string Group = "WorkRestTimeBalancer";

    /// <summary>
    /// GUID обработчика нажатия из Flutter-версии. Оставлен для совместимости:
    /// менять его нельзя, иначе клики по уведомлениям старой версии не найдут
    /// обработчик.
    /// </summary>
    public const string HandlerGuid = "d49b0314-ee7a-4626-bf79-97cdb8a991bb";
}

/// <summary>Сборка XML Windows toast: экранирование текста и тихий звук.</summary>
public static class WindowsToastXml
{
    public const string LaunchArgument = "show";

    public static bool IsSilent(WindowsNotificationDetails? details) =>
        details?.Audio?.IsSilent == true;

    public static string Build(string title, string body, bool silent)
    {
        var builder = new StringBuilder();
        builder.Append("<toast launch=\"show\">");
        builder.Append("<visual><binding template=\"ToastGeneric\"><text>");
        builder.Append(Escape(title));
        builder.Append("</text><text>");
        builder.Append(Escape(body));
        builder.Append("</text></binding></visual>");
        if (silent)
        {
            builder.Append("<audio silent=\"true\"/>");
        }

        builder.Append("</toast>");
        return builder.ToString();
    }

    public static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        foreach (var symbol in value)
        {
            switch (symbol)
            {
                case '&':
                    builder.Append("&amp;");
                    break;
                case '<':
                    builder.Append("&lt;");
                    break;
                case '>':
                    builder.Append("&gt;");
                    break;
                case '"':
                    builder.Append("&quot;");
                    break;
                case '\'':
                    builder.Append("&apos;");
                    break;
                default:
                    builder.Append(symbol);
                    break;
            }
        }

        return builder.ToString();
    }
}

/// <summary>Правила отмены и имени запланированных Windows toast.</summary>
public static class WindowsToastRules
{
    /// <summary>
    /// Windows доставляет запланированный toast в свою секунду, а раскладка
    /// пустеет ровно в момент доставки: срочные toast'ы не отменяются.
    /// </summary>
    public static readonly TimeSpan DueWindow = TimeSpan.FromSeconds(1);

    public static string ToastTag(int id) =>
        id.ToString(CultureInfo.InvariantCulture);

    public static string ToastId(int id) =>
        "rest-" + id.ToString(CultureInfo.InvariantCulture);

    public static IReadOnlyList<int> ScheduledIdsToCancel(
        IReadOnlyDictionary<int, DateTime> scheduled,
        int? keepId,
        DateTime? keepDueAt)
    {
        var result = new List<int>();
        foreach (var entry in scheduled)
        {
            if (entry.Key == keepId)
            {
                continue;
            }

            if (keepDueAt is not null && entry.Value <= keepDueAt.Value)
            {
                continue;
            }

            result.Add(entry.Key);
        }

        return result;
    }
}

/// <summary>Состояние запуска приложения из уведомления.</summary>
public sealed record NotificationLaunchState(bool LaunchedFromNotification, int? ReminderId);

/// <summary>
/// Разбор аргументов командной строки при запуске из Windows toast
/// (<c>launch="show"</c>) или из второго экземпляра.
/// </summary>
public static class NotificationLaunchArgs
{
    public const string ShowArgument = "show";
    public const string ReminderPrefix = "rest:offer:";

    public static NotificationLaunchState Parse(IReadOnlyList<string> args)
    {
        var launched = false;
        int? reminderId = null;
        for (var index = 0; index < args.Count; index++)
        {
            var argument = args[index];
            if (string.Equals(argument, ShowArgument, StringComparison.Ordinal) ||
                string.Equals(argument, "--notification-launch", StringComparison.Ordinal))
            {
                launched = true;
                continue;
            }

            if (TryParseReminder(argument, out var id))
            {
                launched = true;
                reminderId = id;
                continue;
            }

            if (string.Equals(argument, "--reminder", StringComparison.Ordinal) &&
                index + 1 < args.Count &&
                int.TryParse(args[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var nextId) &&
                nextId > 0)
            {
                reminderId = nextId;
                index++;
            }
        }

        return new NotificationLaunchState(launched, reminderId);
    }

    public static bool TryParseReminder(string value, out int reminderId)
    {
        reminderId = 0;
        if (!value.StartsWith(ReminderPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        return int.TryParse(
            value[ReminderPrefix.Length..],
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out reminderId) && reminderId > 0;
    }

    public static string BuildReminderToken(int reminderId) =>
        ReminderPrefix + reminderId.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Команда второму экземпляру через именованный канал.</summary>
public sealed record ActivationCommandState(bool Show, int? ReminderId);

public static class ActivationCommand
{
    public const string ShowCommand = "show";

    public static string FromArgs(IReadOnlyList<string> args)
    {
        var state = NotificationLaunchArgs.Parse(args);
        return state.ReminderId is { } id
            ? $"{ShowCommand} {NotificationLaunchArgs.BuildReminderToken(id)}"
            : ShowCommand;
    }

    public static ActivationCommandState Parse(string command)
    {
        var tokens = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0 || !string.Equals(tokens[0], ShowCommand, StringComparison.Ordinal))
        {
            return new ActivationCommandState(false, null);
        }

        int? reminderId = null;
        for (var index = 1; index < tokens.Length; index++)
        {
            if (NotificationLaunchArgs.TryParseReminder(tokens[index], out var id))
            {
                reminderId = id;
                break;
            }
        }

        return new ActivationCommandState(true, reminderId);
    }
}
