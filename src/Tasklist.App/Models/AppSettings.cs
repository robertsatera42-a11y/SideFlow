namespace Tasklist.App.Models;

public sealed class AppSettings
{
    public EdgeSide EdgeSide { get; set; } = EdgeSide.Left;
    public double BarWidth { get; set; } = 35;
    public double? MenuTop { get; set; }
    public OpenMode OpenMode { get; set; } = OpenMode.Click;
    public bool LaunchOnStartup { get; set; }
    public bool NotificationsEnabled { get; set; } = true;
    public bool HasCompletedFirstLaunch { get; set; }
}
