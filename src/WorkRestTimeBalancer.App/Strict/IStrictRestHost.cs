using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Strict;

/// <summary>
/// Шов оболочки для модуля строгого отдыха: модуль просит открыть экран
/// отдыха и сообщает о смене состояния и новом предложении; оболочка
/// отвечает экраном, сохранением и нативным уведомлением.
/// </summary>
public interface IStrictRestHost
{
    bool IsRestScreenOpen { get; }

    void OpenRestScreen();

    void OnStateChanged();

    void ShowOffer(WorkDaySnapshot snapshot, WorkDayEvent offer);
}
