namespace Tasklist.App.Models;

public sealed class InstalledPlugin
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string PluginId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string TargetApp { get; set; } = string.Empty;
    public string InstallPath { get; set; } = string.Empty;
    public string PermissionsJson { get; set; } = "[]";
    public DateTimeOffset InstalledAt { get; set; } = DateTimeOffset.UtcNow;
    public bool IsEnabled { get; set; } = true;
}
