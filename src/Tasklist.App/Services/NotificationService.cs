using System.Drawing;
using System.Windows.Forms;

namespace Tasklist.App.Services;

public sealed class NotificationService : INotificationService, IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private string? _lastPayload;

    public NotificationService()
    {
        _notifyIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Visible = false
        };
        _notifyIcon.BalloonTipClicked += (_, _) => NotificationClicked?.Invoke(this, _lastPayload);
    }

    public event EventHandler<string?>? NotificationClicked;

    public NotifyIcon NotifyIcon => _notifyIcon;

    public void ShowNotification(string title, string message, string? payload = null)
    {
        _lastPayload = payload;
        _notifyIcon.BalloonTipTitle = title;
        _notifyIcon.BalloonTipText = message;
        _notifyIcon.Visible = true;
        _notifyIcon.ShowBalloonTip(5000);
    }

    public void Dispose()
    {
        _notifyIcon.Dispose();
    }
}
