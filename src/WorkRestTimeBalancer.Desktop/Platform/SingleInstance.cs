using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WorkRestTimeBalancer.Desktop.Platform;

/// <summary>
/// Одноэкземплярность desktop-приложения: файловая блокировка в temp и
/// именованный канал. Второй запуск отправляет команду первому (например,
/// <c>show</c> при клике по уведомлению) и выходит с кодом 0.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    public const string DefaultLockFileName = "work-rest-time-balancer.lock";
    public const string DefaultPipeName = "WorkRestTimeBalancer.Activate";

    private readonly FileStream _lockStream;
    private readonly string _pipeName;
    private readonly Action<string>? _log;
    private readonly CancellationTokenSource _cts = new();
    private readonly object _gate = new();
    private readonly Queue<string> _pending = new();
    private Action<string>? _onCommand;
    private bool _disposed;

    private SingleInstance(FileStream lockStream, string pipeName, Action<string>? log)
    {
        _lockStream = lockStream;
        _pipeName = pipeName;
        _log = log;
        _ = Task.Run(RunServerAsync);
    }

    public static SingleInstance? TryAcquire(
        string? lockFileName = null,
        string? pipeName = null,
        string? lockDirectory = null,
        Action<string>? log = null)
    {
        var directory = lockDirectory ?? Path.GetTempPath();
        try
        {
            Directory.CreateDirectory(directory);
            var lockPath = Path.Combine(directory, lockFileName ?? DefaultLockFileName);
            var stream = new FileStream(
                lockPath,
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.None);
            return new SingleInstance(stream, pipeName ?? DefaultPipeName, log);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static bool SignalExisting(
        string? pipeName = null,
        string command = ActivationCommand.ShowCommand,
        int timeoutMs = 2000)
    {
        try
        {
            using var client = new NamedPipeClientStream(
                ".",
                pipeName ?? DefaultPipeName,
                PipeDirection.Out);
            client.Connect(timeoutMs);
            using var writer = new StreamWriter(client, new UTF8Encoding(false)) { AutoFlush = true };
            writer.WriteLine(command);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void SetCommandHandler(Action<string>? handler)
    {
        List<string> pending;
        lock (_gate)
        {
            _onCommand = handler;
            if (handler is null)
            {
                return;
            }

            pending = new List<string>(_pending);
            _pending.Clear();
        }

        foreach (var command in pending)
        {
            handler(command);
        }
    }

    private async Task RunServerAsync()
    {
        try
        {
            await using var server = new NamedPipeServerStream(
                _pipeName,
                PipeDirection.In,
                1,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous);
            while (!_cts.IsCancellationRequested)
            {
                await server.WaitForConnectionAsync(_cts.Token).ConfigureAwait(false);
                try
                {
                    using var reader = new StreamReader(
                        server,
                        Encoding.UTF8,
                        detectEncodingFromByteOrderMarks: false,
                        bufferSize: 1024,
                        leaveOpen: true);
                    var line = await reader.ReadLineAsync().ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        Deliver(line.Trim());
                    }
                }
                finally
                {
                    try
                    {
                        server.Disconnect();
                    }
                    catch
                    {
                        // Соединение уже закрыто клиентом.
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
        catch (Exception error)
        {
            _log?.Invoke($"single instance: server error: {error}");
        }
    }

    private void Deliver(string command)
    {
        Action<string>? handler;
        lock (_gate)
        {
            handler = _onCommand;
            if (handler is null)
            {
                _pending.Enqueue(command);
                return;
            }
        }

        handler(command);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cts.Cancel();
        _lockStream.Dispose();
    }
}
