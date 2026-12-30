using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.Core.Tests;

/// <summary>
/// <see cref="WorkDayEngine.Execute"/> принимает команду из снимка и обязана
/// быть эквивалентна прямому вызову соответствующего метода: тот же результат,
/// тот же документ, та же раскладка напоминаний в порту. Команда приходит в
/// момент раньше последнего наблюдаемого: так видна синхронизация часов,
/// а записывающий порт показывает пуш плана напоминаний.
/// </summary>
public sealed class WorkDayEngineExecuteTest
{
    private static DateTime At(int hour, int minute = 0) =>
        new(2026, 3, 4, hour, minute, 0, DateTimeKind.Unspecified);

    private sealed class Desk
    {
        public Desk()
        {
            Port = new RecordingReminderPort();
            Engine = new WorkDayEngine(reminderLimit: 6, reminders: Port);
        }

        public RecordingReminderPort Port { get; }

        public WorkDayEngine Engine { get; }
    }

    /// <summary>
    /// Приводит движок к фазе, где команда принимается. Пролог одинаков на двух
    /// движках и идёт прямыми вызовами, поэтому единственный источник
    /// различий — путь финальной команды.
    /// </summary>
    private static void Preamble(WorkDayEngine engine, WorkDayCommand command)
    {
        engine.StartWorkDay(At(9));
        switch (command)
        {
            case WorkDayCommand.Start:
                engine.FinishWorkDay(At(9, 5));
                break;
            case WorkDayCommand.Resume:
                engine.Pause(At(9, 5));
                break;
            case WorkDayCommand.StartRest:
            case WorkDayCommand.SkipRest:
            case WorkDayCommand.PostponeRest:
                // Короткий отдых по умолчанию предлагается через 25 минут.
                engine.Snapshot(At(9, 25));
                break;
            case WorkDayCommand.FinishRest:
                engine.Snapshot(At(9, 25));
                engine.StartRest(At(9, 25));
                break;
            default:
                engine.Snapshot(At(9, 5));
                break;
        }
    }

    private static WorkDayCommandResult CallDirect(
        WorkDayEngine engine,
        WorkDayCommand command,
        DateTime now) => command switch
    {
        WorkDayCommand.Start => engine.StartWorkDay(now),
        WorkDayCommand.Pause => engine.Pause(now),
        WorkDayCommand.Resume => engine.Resume(now),
        WorkDayCommand.Finish => engine.FinishWorkDay(now),
        WorkDayCommand.StartRest => engine.StartRest(now),
        WorkDayCommand.FinishRest => engine.FinishRest(now),
        WorkDayCommand.SkipRest => engine.SkipRest(now),
        WorkDayCommand.PostponeRest => engine.PostponeRest(now),
        WorkDayCommand.StartMeal => engine.StartMeal(now),
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    [Theory]
    [InlineData(WorkDayCommand.Start)]
    [InlineData(WorkDayCommand.Pause)]
    [InlineData(WorkDayCommand.Resume)]
    [InlineData(WorkDayCommand.Finish)]
    [InlineData(WorkDayCommand.StartRest)]
    [InlineData(WorkDayCommand.FinishRest)]
    [InlineData(WorkDayCommand.SkipRest)]
    [InlineData(WorkDayCommand.PostponeRest)]
    [InlineData(WorkDayCommand.StartMeal)]
    public async Task Execute_MatchesDirectMethod(WorkDayCommand command)
    {
        var direct = new Desk();
        var viaExecute = new Desk();
        Preamble(direct.Engine, command);
        Preamble(viaExecute.Engine, command);

        // Момент раньше последнего наблюдаемого: без синхронизации часов
        // команда ушла бы в прошлое и состояние разошлось бы.
        var now = At(9, 1);
        var directResult = CallDirect(direct.Engine, command, now);
        var executeResult = viaExecute.Engine.Execute(command, now);
        await direct.Engine.RemindersFlushed();
        await viaExecute.Engine.RemindersFlushed();

        Assert.IsType<WorkDayCommandAccepted>(directResult);
        Assert.Equal(directResult, executeResult);
        Assert.Equal(
            direct.Engine.Document().ToJsonString(),
            viaExecute.Engine.Document().ToJsonString());
        Assert.Equal(direct.Port.Planned, viaExecute.Port.Planned);
        Assert.Equal(direct.Port.Dismissed, viaExecute.Port.Dismissed);
        Assert.Equal(direct.Port.CancelAllCalls, viaExecute.Port.CancelAllCalls);
    }
}
