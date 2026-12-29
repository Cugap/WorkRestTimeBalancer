using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.Core.Tests;

public sealed class RestKindProfileTest
{
    [Fact]
    public void RestRotationDuration_ShortRest_RotatesWholePlannedDuration()
    {
        var settings = RhythmSettings.Defaults with
        {
            ShortRestDuration = TimeSpan.FromMinutes(4),
        };

        Assert.Equal(
            TimeSpan.FromMinutes(4),
            RestKindProfile.RestRotationDuration(RestKind.Short, settings));
    }

    [Fact]
    public void RestRotationDuration_LongRest_RotatesWholePlannedDuration()
    {
        var settings = RhythmSettings.Defaults with
        {
            LongRestDuration = TimeSpan.FromMinutes(15),
        };

        Assert.Equal(
            TimeSpan.FromMinutes(15),
            RestKindProfile.RestRotationDuration(RestKind.Long, settings));
    }

    [Fact]
    public void RestRotationDuration_Meal_RotatesFirstFiveMinutes()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), RestKindProfile.MealRotationDuration);
        Assert.Equal(
            RestKindProfile.MealRotationDuration,
            RestKindProfile.RestRotationDuration(RestKind.Meal, RhythmSettings.Defaults));
    }

    [Fact]
    public void RestRotationDuration_ShortMeal_RotatesWholeMeal()
    {
        var settings = RhythmSettings.Defaults with
        {
            MealDuration = TimeSpan.FromMinutes(3),
        };

        Assert.Equal(
            TimeSpan.FromMinutes(3),
            RestKindProfile.RestRotationDuration(RestKind.Meal, settings));
    }

    [Fact]
    public void RestDuration_DoesNotChangePlannedDurations()
    {
        Assert.Equal(
            TimeSpan.FromMinutes(3),
            RestKindProfile.RestDuration(RestKind.Short, RhythmSettings.Defaults));
        Assert.Equal(
            TimeSpan.FromMinutes(10),
            RestKindProfile.RestDuration(RestKind.Long, RhythmSettings.Defaults));
        Assert.Equal(
            TimeSpan.FromMinutes(60),
            RestKindProfile.RestDuration(RestKind.Meal, RhythmSettings.Defaults));
    }
}
