using Tasklist.App.Models;

namespace Tasklist.App.Services;

public sealed class AppEventHub : IAppEventHub
{
    public event EventHandler? TasksChanged;
    public event EventHandler? SettingsChanged;
    public event EventHandler? PluginsChanged;
    public event EventHandler<QuickAction>? QuickActionRegistered;
    public event EventHandler<QuickAction>? QuickActionInvoked;

    public void PublishTasksChanged() => TasksChanged?.Invoke(this, EventArgs.Empty);

    public void PublishSettingsChanged() => SettingsChanged?.Invoke(this, EventArgs.Empty);

    public void PublishPluginsChanged() => PluginsChanged?.Invoke(this, EventArgs.Empty);

    public void PublishQuickActionRegistered(QuickAction action) => QuickActionRegistered?.Invoke(this, action);

    public void PublishQuickActionInvoked(QuickAction action) => QuickActionInvoked?.Invoke(this, action);
}
