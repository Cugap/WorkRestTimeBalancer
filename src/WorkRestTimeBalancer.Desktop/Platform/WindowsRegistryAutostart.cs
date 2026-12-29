using WorkRestTimeBalancer.App.Desktop;

namespace WorkRestTimeBalancer.Desktop.Platform;

/// <summary>Операции с веткой реестра Run; в тестах подменяется фейком.</summary>
public interface IRegistryRunStore
{
    string? GetValue(string name);

    void SetValue(string name, string value);

    void DeleteValue(string name);
}

/// <summary>
/// Автозапуск Windows через <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c>:
/// значение <c>WorkRestTimeBalancer</c> с путём к exe в кавычках. Включение и
/// выключение проверяются чтением обратно; отсутствие Windows или ошибки — false.
/// </summary>
public sealed class WindowsRegistryAutostart : IAutostartPort
{
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "WorkRestTimeBalancer";

    private readonly IRegistryRunStore _store;
    private readonly string? _executable;
    private readonly Action<string>? _log;

    public WindowsRegistryAutostart(
        string? executable,
        IRegistryRunStore? store = null,
        Action<string>? log = null)
    {
        _executable = executable;
        _store = store ?? CreateDefaultStore();
        _log = log;
    }

    public static WindowsRegistryAutostart Create(Action<string>? log = null) =>
        new(Environment.ProcessPath, store: null, log: log);

    public Task<bool> IsEnabledAsync()
    {
        var expected = QuotedExecutable();
        if (expected is null)
        {
            return Task.FromResult(false);
        }

        try
        {
            var actual = _store.GetValue(ValueName);
            return Task.FromResult(string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception error)
        {
            _log?.Invoke($"autostart: cannot read: {error}");
            return Task.FromResult(false);
        }
    }

    public Task<bool> SetEnabledAsync(bool enabled)
    {
        var expected = QuotedExecutable();
        if (expected is null)
        {
            return Task.FromResult(false);
        }

        try
        {
            if (enabled)
            {
                _store.SetValue(ValueName, expected);
            }
            else
            {
                _store.DeleteValue(ValueName);
            }

            var actual = _store.GetValue(ValueName);
            var verified = enabled
                ? string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase)
                : actual is null;
            if (!verified)
            {
                _log?.Invoke($"autostart: readback mismatch for {ValueName}");
            }

            return Task.FromResult(verified);
        }
        catch (Exception error)
        {
            _log?.Invoke($"autostart: cannot {(enabled ? "enable" : "disable")}: {error}");
            return Task.FromResult(false);
        }
    }

    private string? QuotedExecutable()
    {
        if (string.IsNullOrWhiteSpace(_executable))
        {
            return null;
        }

        return $"\"{_executable}\"";
    }

    private static IRegistryRunStore CreateDefaultStore()
    {
#if WINDOWS
        return new RegistryRunStore();
#else
        return new UnsupportedRegistryRunStore();
#endif
    }

#if WINDOWS
    private sealed class RegistryRunStore : IRegistryRunStore
    {
        public string? GetValue(string name)
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return key?.GetValue(name) as string;
        }

        public void SetValue(string name, string value)
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKeyPath);
            key.SetValue(name, value);
        }

        public void DeleteValue(string name)
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            key?.DeleteValue(name, throwOnMissingValue: false);
        }
    }
#else
    private sealed class UnsupportedRegistryRunStore : IRegistryRunStore
    {
        public string? GetValue(string name) => null;

        public void SetValue(string name, string value) =>
            throw new PlatformNotSupportedException("Windows registry is unavailable");

        public void DeleteValue(string name) =>
            throw new PlatformNotSupportedException("Windows registry is unavailable");
    }
#endif
}
