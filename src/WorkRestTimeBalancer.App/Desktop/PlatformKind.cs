namespace WorkRestTimeBalancer.App.Desktop;

/// <summary>Вид платформы, переданный головой приложения.</summary>
public enum PlatformKind
{
    Other,
    Windows,
    Linux,
    MacOS,
    Android,
}

/// <summary>
/// Текущий вид платформы по умолчанию. Голова выставляет его при запуске, а
/// App нигде не спрашивает ОС напрямую.
/// </summary>
public static class PlatformContext
{
    public static PlatformKind Kind { get; set; } = PlatformKind.Other;
}
