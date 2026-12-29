namespace WorkRestTimeBalancer.App.Time;

/// <summary>Источник времени для оболочки.</summary>
public interface IClock
{
    DateTime Now();
}
