namespace Tasklist.App.Models;

public sealed class QuickAction
{
    public string Id { get; set; } = string.Empty;
    public string PluginId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Payload { get; set; }
}
