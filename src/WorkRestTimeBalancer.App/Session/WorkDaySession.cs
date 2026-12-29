using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Session;

/// <summary>
/// Загрузка и сохранение документа ядра: при запуске документ читается один раз
/// и из него восстанавливается движок, дальше каждое принятое изменение
/// состояния дописывается в хранилище.
/// </summary>
public sealed class WorkDaySession
{
    private readonly LocalDocumentStore? _store;
    private Task _writes = Task.CompletedTask;

    private WorkDaySession(LocalDocumentStore? store, WorkDayEngine engine, bool persistenceBlocked)
    {
        _store = store;
        Engine = engine;
        PersistenceBlocked = persistenceBlocked;
    }

    /// <summary>Движок для тестов и превью: ничего не читает и не пишет.</summary>
    public static WorkDaySession InMemory(WorkDayEngine? engine = null) =>
        new(null, engine ?? new WorkDayEngine(), persistenceBlocked: false);

    public WorkDayEngine Engine { get; }

    /// <summary>
    /// Документ на устройстве есть, но не читается. Сохранять в этом случае
    /// нельзя: иначе нечитаемые данные пользователя были бы затёрты молча.
    /// </summary>
    public bool PersistenceBlocked { get; }

    /// <summary>
    /// Восстановить сессию из хранилища. Повреждённый или чужой по версии
    /// документ не применяется и не перезаписывается.
    /// </summary>
    public static async Task<WorkDaySession> RestoreAsync(
        LocalDocumentStore store,
        RestReminderPort? reminders = null)
    {
        string? payload;
        try
        {
            payload = await store.ReadAsync().ConfigureAwait(false);
        }
        catch
        {
            // Прочитать хранилище не удалось: файл может быть на месте, и
            // запись поверх него затёрла бы данные пользователя молча.
            return new WorkDaySession(store, new WorkDayEngine(reminders: reminders), true);
        }

        if (payload is null)
        {
            return new WorkDaySession(store, new WorkDayEngine(reminders: reminders), false);
        }

        try
        {
            var document = PersistedDocument.FromJsonString(payload);
            return new WorkDaySession(
                store,
                WorkDayEngine.Restore(document, reminders: reminders),
                persistenceBlocked: false);
        }
        catch (DocumentFormatException)
        {
            return new WorkDaySession(store, new WorkDayEngine(reminders: reminders), true);
        }
    }

    /// <summary>Сохранить текущее состояние ядра. Записи идут строго по очереди.</summary>
    public Task SaveAsync()
    {
        var store = _store;
        if (store is null || PersistenceBlocked)
        {
            return Task.CompletedTask;
        }

        var document = Engine.Document().ToJsonString();
        return _writes = ContinueSaveAsync(_writes, document, store);
    }

    private static async Task ContinueSaveAsync(
        Task previous,
        string document,
        LocalDocumentStore store)
    {
        try
        {
            await previous.ConfigureAwait(false);
        }
        catch
        {
            // Предыдущая запись обработала свой сбой; цепочка продолжается.
        }

        try
        {
            await store.WriteAsync(document).ConfigureAwait(false);
        }
        catch
        {
            // Сбой записи не должен ломать следующие сохранения и работу экрана:
            // состояние остаётся в памяти, а следующее изменение запишет его снова.
        }
    }
}
