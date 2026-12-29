using WorkRestTimeBalancer.App.Formatting;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class LabelsTest
{
    [Fact]
    public void ShowsHoursAndMinutesWithLeadingZeros()
    {
        Assert.Equal("09:05", Labels.FormatWallClock(new DateTime(2026, 3, 4, 9, 5, 0)));
        Assert.Equal("00:00", Labels.FormatWallClock(new DateTime(2026, 3, 4, 0, 0, 0)));
        Assert.Equal("23:59", Labels.FormatWallClock(new DateTime(2026, 3, 4, 23, 59, 0)));
    }

    [Fact]
    public void Shows24HourFormatWithoutSeconds()
    {
        Assert.Equal("14:35", Labels.FormatWallClock(new DateTime(2026, 3, 4, 14, 35, 0)));
        Assert.Equal("09:05", Labels.FormatWallClock(new DateTime(2026, 3, 4, 9, 5, 42, 123)));
    }

    [Fact]
    public void FormatsOtherLabelsLikeFlutter()
    {
        Assert.Equal("9 ч", Labels.FormatHoursMinutes(TimeSpan.FromHours(9)));
        Assert.Equal("25 мин", Labels.FormatHoursMinutes(TimeSpan.FromMinutes(25)));
        Assert.Equal("1 ч 5 мин", Labels.FormatHoursMinutes(TimeSpan.FromMinutes(65)));
        Assert.Equal("01:05", Labels.FormatClock(TimeSpan.FromSeconds(65)));
        Assert.Equal("1:01:05", Labels.FormatClock(TimeSpan.FromSeconds(3665)));
        Assert.Equal("Отдых начнётся через 15 секунд", Labels.StrictAutoStartText(TimeSpan.FromMilliseconds(14100)));
        Assert.Equal("Рабочий день не начат", Labels.PhaseTitle(WorkDayPhase.NotStarted));
        Assert.Equal("Начать новый рабочий день", Labels.CommandLabel(WorkDayCommand.Start, WorkDayPhase.Finished));
        Assert.Equal("Начать обед", Labels.CommandLabel(WorkDayCommand.StartRest, WorkDayPhase.RestOffered, RestKind.Meal));
        Assert.Equal("30 с", Labels.FormatExerciseDuration(TimeSpan.FromSeconds(30)));
        Assert.Equal("2 мин", Labels.FormatExerciseDuration(TimeSpan.FromMinutes(2)));
        Assert.Equal("2 мин 5 с", Labels.FormatExerciseDuration(TimeSpan.FromSeconds(125)));
        Assert.Equal("Глаза", Labels.ExerciseCategoryLabel(ExerciseCategory.Eyes));
        Assert.Equal("Отдых уже отложен дважды: можно начать или пропустить", Labels.RejectionText(RejectionReason.PostponeLimitReached));
    }
}
