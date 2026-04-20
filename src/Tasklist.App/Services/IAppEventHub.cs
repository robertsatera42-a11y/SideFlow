using Tasklist.App.Models;

namespace Tasklist.App.Services;

public interface IAppEventHub
{
    event EventHandler? TasksChanged;
    event EventHandler? SettingsChanged;
    event EventHandler? PluginsChanged;
    event EventHandler<QuickAction>? QuickActionRegistered;
    event EventHandler<QuickAction>? QuickActionInvoked;

    void PublishTasksChanged();
    void PublishSettingsChanged();
    void PublishPluginsChanged();
    void PublishQuickActionRegistered(QuickAction action);
    void PublishQuickActionInvoked(QuickAction action);
}
