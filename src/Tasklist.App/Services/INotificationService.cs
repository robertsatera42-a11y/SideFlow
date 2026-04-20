namespace Tasklist.App.Services;

public interface INotificationService
{
    event EventHandler<string?>? NotificationClicked;

    void ShowNotification(string title, string message, string? payload = null);
}
