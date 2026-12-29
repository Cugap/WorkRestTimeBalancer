namespace WorkRestTimeBalancer.App.Ports;

/// <summary>
/// Булев порт с защёлкой: решение запоминается до вызова, а платформа
/// вызывается только при его смене. Ошибка порта логируется и не откатывает
/// защёлку.
/// </summary>
public sealed class LatchedPort
{
    private readonly Func<bool, Task> _onSet;
    private readonly Action<bool, Exception> _onError;
    private bool? _state;

    public LatchedPort(
        Func<bool, Task> onSet,
        Action<bool, Exception> onError,
        bool? initial = null)
    {
        _onSet = onSet;
        _onError = onError;
        _state = initial;
    }

    /// <summary>Последнее запрошенное состояние; null — порт ещё не вызывали.</summary>
    public bool? State => _state;

    public async Task SetAsync(bool desired, bool force = false)
    {
        if (!force && desired == _state)
        {
            return;
        }

        _state = desired;
        try
        {
            await _onSet(desired).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            _onError(desired, error);
        }
    }

    public Task ReleaseAsync() => _state == true ? SetAsync(false) : Task.CompletedTask;
}
