namespace Tasklist.App.Models;

public sealed class PluginManifest
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = "1.0.0";
    public string TargetApp { get; set; } = string.Empty;
    public List<string> Permissions { get; set; } = new();
    public string Entrypoint { get; set; } = string.Empty;
    public string MinHostVersion { get; set; } = "1.0.0";
}
