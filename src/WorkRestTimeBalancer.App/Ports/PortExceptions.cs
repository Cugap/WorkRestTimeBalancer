namespace WorkRestTimeBalancer.App.Ports;

/// <summary>Ошибка платформенного порта: отсутствие сервиса, отказ канала и т. п.</summary>
public class PlatformException : Exception
{
    public PlatformException(string message, string? code = null, Exception? inner = null)
        : base(message, inner)
    {
        Code = code;
    }

    public string? Code { get; }
}

/// <summary>Платформенный плагин отсутствует.</summary>
public sealed class MissingPluginException : PlatformException
{
    public MissingPluginException(string message = "plugin is missing")
        : base(message)
    {
    }
}
