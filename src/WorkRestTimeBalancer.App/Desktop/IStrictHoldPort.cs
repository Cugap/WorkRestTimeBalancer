namespace WorkRestTimeBalancer.App.Desktop;

/// <summary>Удержание окна во время строгого отдыха.</summary>
public interface IStrictHoldPort
{
    Task SetHoldAsync(bool hold);
}
