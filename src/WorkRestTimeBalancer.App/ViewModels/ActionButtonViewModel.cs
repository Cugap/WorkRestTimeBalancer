using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace WorkRestTimeBalancer.App.ViewModels;

/// <summary>Кнопка действия в списке команд экрана.</summary>
public sealed class ActionButtonViewModel
{
    public ActionButtonViewModel(string key, string label, Action execute)
    {
        Key = key;
        Label = label;
        Command = new RelayCommand(execute);
    }

    public string Key { get; }

    public string Label { get; }

    public IRelayCommand Command { get; }
}

/// <summary>Строка диалога нехватки доступов.</summary>
public sealed class CapabilityProblemViewModel
{
    public CapabilityProblemViewModel(
        string id,
        string title,
        string consequence,
        Func<Task>? request)
    {
        Id = id;
        Title = title;
        Consequence = consequence;
        HasRequest = request is not null;
        RequestKey = $"capability-request-{id}";
        RequestCommand = request is null ? null : new AsyncRelayCommand(request);
    }

    public string Id { get; }

    public string Title { get; }

    public string Consequence { get; }

    public bool HasRequest { get; }

    public string RequestKey { get; }

    public IAsyncRelayCommand? RequestCommand { get; }
}
