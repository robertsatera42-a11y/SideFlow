using System.IO;

namespace Tasklist.App.Services;

public sealed class AppPaths
{
    public AppPaths()
    {
        var root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Tasklist");

        RootDirectory = root;
        DatabasePath = Path.Combine(root, "tasklist.db");
        PluginsDirectory = Path.Combine(root, "Plugins");
        PackagesDirectory = Path.Combine(root, "Packages");
    }

    public string RootDirectory { get; }

    public string DatabasePath { get; }

    public string PluginsDirectory { get; }

    public string PackagesDirectory { get; }

    public void EnsureCreated()
    {
        Directory.CreateDirectory(RootDirectory);
        Directory.CreateDirectory(PluginsDirectory);
        Directory.CreateDirectory(PackagesDirectory);
    }
}
