using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.ViewModels;

/// <summary>Навигация главного экрана: экран отдыха и экран настроек.</summary>
public interface IWorkDayNavigation
{
    Task OpenRestScreenFromWorkDayAsync(WorkDaySnapshot snapshot);

    Task OpenSettingsScreenAsync();
}
