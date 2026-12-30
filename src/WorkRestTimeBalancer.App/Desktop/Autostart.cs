using System.Text;

namespace WorkRestTimeBalancer.App.Desktop;

/// <summary>Автозапуск вместе с системой: ядро хранит только настройку.</summary>
public interface IAutostartPort
{
    Task<bool> IsEnabledAsync();

    Task<bool> SetEnabledAsync(bool enabled);
}

/// <summary>
/// Автозапуск Windows в памяти процесса: запасная реализация по умолчанию
/// для <see cref="AutostartFactory"/> и тестов. Desktop-голова Windows
/// подставляет настоящий адаптер <c>WindowsRegistryAutostart</c> (HKCU\...\Run).
/// </summary>
public sealed class RegistryAutostart : IAutostartPort
{
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "WorkRestTimeBalancer";

    private bool _enabled;

    public Task<bool> IsEnabledAsync() => Task.FromResult(_enabled);

    public Task<bool> SetEnabledAsync(bool enabled)
    {
        _enabled = enabled;
        return Task.FromResult(true);
    }
}

/// <summary>
/// Автозапуск Linux через XDG autostart: файл <c>.desktop</c> в
/// <c>$XDG_CONFIG_HOME/autostart</c>, а без него — в
/// <c>$HOME/.config/autostart</c>.
/// </summary>
public sealed class XdgAutostart : IAutostartPort
{
    public const string FileName = "work-rest-time-balancer.desktop";

    private readonly string _executable;
    private readonly IReadOnlyDictionary<string, string>? _environment;
    private readonly string? _directory;
    private readonly Action<string>? _log;

    public XdgAutostart(
        string? executable = null,
        IReadOnlyDictionary<string, string>? environment = null,
        string? directory = null,
        Action<string>? log = null)
    {
        _executable = executable ?? Environment.ProcessPath ?? string.Empty;
        _environment = environment;
        _directory = directory;
        _log = log;
    }

    private string? AutostartDirectory
    {
        get
        {
            var directory = _directory;
            if (directory is not null)
            {
                return directory;
            }

            var configHome = ReadEnvironment("XDG_CONFIG_HOME");
            if (!string.IsNullOrEmpty(configHome))
            {
                return JoinPath(configHome, "autostart");
            }

            var home = ReadEnvironment("HOME");
            if (!string.IsNullOrEmpty(home))
            {
                return JoinPath(JoinPath(home, ".config"), "autostart");
            }

            return null;
        }
    }

    private string? FilePath
    {
        get
        {
            var directory = AutostartDirectory;
            return directory is null ? null : JoinPath(directory, FileName);
        }
    }

    private string? ReadEnvironment(string name)
    {
        if (_environment is not null)
        {
            return _environment.TryGetValue(name, out var value) ? value : null;
        }

        return Environment.GetEnvironmentVariable(name);
    }

    public Task<bool> IsEnabledAsync()
    {
        var file = FilePath;
        if (file is null)
        {
            return Task.FromResult(false);
        }

        try
        {
            return Task.FromResult(File.Exists(file));
        }
        catch (Exception error)
        {
            _log?.Invoke($"autostart: cannot read: {error}");
            return Task.FromResult(false);
        }
    }

    public async Task<bool> SetEnabledAsync(bool enabled)
    {
        var file = FilePath;
        if (file is null)
        {
            return false;
        }

        try
        {
            if (enabled)
            {
                var parent = Path.GetDirectoryName(file);
                if (!string.IsNullOrEmpty(parent))
                {
                    Directory.CreateDirectory(parent);
                }

                await File.WriteAllTextAsync(file, DesktopEntry(), new UTF8Encoding(false)).ConfigureAwait(false);
            }
            else if (File.Exists(file))
            {
                File.Delete(file);
            }
        }
        catch (Exception error)
        {
            _log?.Invoke($"autostart: cannot write: {error}");
            return false;
        }

        return await IsEnabledAsync().ConfigureAwait(false) == enabled;
    }

    private string DesktopEntry() =>
        "[Desktop Entry]\n" +
        "Type=Application\n" +
        "Name=WorkRestTimeBalancer\n" +
        $"Exec={ExecArgument(_executable)}\n" +
        "Terminal=false\n" +
        "X-GNOME-Autostart-enabled=true\n";

    /// <summary>Аргумент Exec в кавычках по правилам Desktop Entry.</summary>
    public static string ExecArgument(string executable)
    {
        var escaped = new StringBuilder();
        foreach (var symbol in executable)
        {
            if (symbol is '"' or '`' or '$' or '\\')
            {
                escaped.Append('\\').Append(symbol);
            }
            else if (symbol == '%')
            {
                escaped.Append("%%");
            }
            else
            {
                escaped.Append(symbol);
            }
        }

        var quoted = $"\"{escaped}\"";
        var output = new StringBuilder();
        foreach (var symbol in quoted)
        {
            switch (symbol)
            {
                case '\\':
                    output.Append(@"\\");
                    break;
                case '\n':
                    output.Append(@"\n");
                    break;
                case '\t':
                    output.Append(@"\t");
                    break;
                case '\r':
                    output.Append(@"\r");
                    break;
                default:
                    output.Append(symbol);
                    break;
            }
        }

        return output.ToString();
    }

    private static string JoinPath(string basePath, params string[] parts)
    {
        var result = basePath;
        foreach (var part in parts)
        {
            if (result.EndsWith('/') || result.EndsWith('\\'))
            {
                result += part;
            }
            else
            {
                result = result + Path.DirectorySeparatorChar + part;
            }
        }

        return result;
    }
}

/// <summary>
/// Автозапуск macOS через LaunchAgent: plist-файл
/// <c>~/Library/LaunchAgents/com.cugap.work-rest-time-balancer.plist</c> с
/// <c>ProgramArguments</c> = путь к бинарнику внутри <c>.app</c> и
/// <c>RunAtLoad = true</c>. Подпись не нужна.
/// </summary>
public sealed class MacLoginItemAutostart : IAutostartPort
{
    public const string Label = "com.cugap.work-rest-time-balancer";
    public const string FileName = Label + ".plist";

    private readonly string _executable;
    private readonly IReadOnlyDictionary<string, string>? _environment;
    private readonly string? _directory;
    private readonly Action<string>? _log;

    public MacLoginItemAutostart(
        string? executable = null,
        IReadOnlyDictionary<string, string>? environment = null,
        string? directory = null,
        Action<string>? log = null)
    {
        _executable = executable ?? Environment.ProcessPath ?? string.Empty;
        _environment = environment;
        _directory = directory;
        _log = log;
    }

    private string? LaunchAgentsDirectory
    {
        get
        {
            if (_directory is not null)
            {
                return _directory;
            }

            var home = ReadEnvironment("HOME");
            if (!string.IsNullOrEmpty(home))
            {
                return JoinPath(JoinPath(home, "Library"), "LaunchAgents");
            }

            return null;
        }
    }

    private string? FilePath
    {
        get
        {
            var directory = LaunchAgentsDirectory;
            return directory is null ? null : JoinPath(directory, FileName);
        }
    }

    private string? ReadEnvironment(string name)
    {
        if (_environment is not null)
        {
            return _environment.TryGetValue(name, out var value) ? value : null;
        }

        return Environment.GetEnvironmentVariable(name);
    }

    public async Task<bool> IsEnabledAsync()
    {
        var file = FilePath;
        if (file is null)
        {
            return false;
        }

        try
        {
            if (!File.Exists(file))
            {
                return false;
            }

            var content = await File.ReadAllTextAsync(file).ConfigureAwait(false);
            return content.Contains(Label, StringComparison.Ordinal);
        }
        catch (Exception error)
        {
            _log?.Invoke($"autostart: cannot read: {error}");
            return false;
        }
    }

    public async Task<bool> SetEnabledAsync(bool enabled)
    {
        var file = FilePath;
        if (file is null)
        {
            return false;
        }

        try
        {
            if (enabled)
            {
                var parent = Path.GetDirectoryName(file);
                if (!string.IsNullOrEmpty(parent))
                {
                    Directory.CreateDirectory(parent);
                }

                await File.WriteAllTextAsync(file, Plist(), new UTF8Encoding(false)).ConfigureAwait(false);
            }
            else if (File.Exists(file))
            {
                File.Delete(file);
            }
        }
        catch (Exception error)
        {
            _log?.Invoke($"autostart: cannot write: {error}");
            return false;
        }

        return await IsEnabledAsync().ConfigureAwait(false) == enabled;
    }

    private string Plist() =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
        "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n" +
        "<plist version=\"1.0\">\n" +
        "<dict>\n" +
        "    <key>Label</key>\n" +
        $"    <string>{Label}</string>\n" +
        "    <key>ProgramArguments</key>\n" +
        "    <array>\n" +
        $"        <string>{EscapeXml(_executable)}</string>\n" +
        "    </array>\n" +
        "    <key>RunAtLoad</key>\n" +
        "    <true/>\n" +
        "</dict>\n" +
        "</plist>\n";

    /// <summary>Экранирование значений для XML plist: &amp;, &lt;, &gt;, кавычки.</summary>
    private static string EscapeXml(string value)
    {
        if (value.IndexOfAny(['&', '<', '>', '"', '\'']) < 0)
        {
            return value;
        }

        var escaped = new StringBuilder(value.Length);
        foreach (var symbol in value)
        {
            switch (symbol)
            {
                case '&':
                    escaped.Append("&amp;");
                    break;
                case '<':
                    escaped.Append("&lt;");
                    break;
                case '>':
                    escaped.Append("&gt;");
                    break;
                case '"':
                    escaped.Append("&quot;");
                    break;
                case '\'':
                    escaped.Append("&apos;");
                    break;
                default:
                    escaped.Append(symbol);
                    break;
            }
        }

        return escaped.ToString();
    }

    private static string JoinPath(string basePath, params string[] parts)
    {
        var result = basePath;
        foreach (var part in parts)
        {
            if (result.EndsWith('/') || result.EndsWith('\\'))
            {
                result += part;
            }
            else
            {
                result = result + Path.DirectorySeparatorChar + part;
            }
        }

        return result;
    }
}

/// <summary>
/// Запасной платформенный автозапуск по умолчанию: XDG на Linux,
/// <see cref="MacLoginItemAutostart"/> на macOS,
/// <see cref="RegistryAutostart"/> на остальных платформах. Desktop-голова
/// подставляет <c>WindowsRegistryAutostart</c> для Windows.
/// </summary>
public static class AutostartFactory
{
    public static IAutostartPort DefaultAutostart(PlatformKind? platform = null)
    {
        var target = platform ?? PlatformContext.Kind;
        return target switch
        {
            PlatformKind.Linux => new XdgAutostart(),
            PlatformKind.MacOS => new MacLoginItemAutostart(),
            _ => new RegistryAutostart(),
        };
    }
}
