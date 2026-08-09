using System.IO;

namespace Tasklist.App.Services;

public sealed class AppPaths
{
    public AppPaths()
    {
        var root = ResolveRootDirectory(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

        RootDirectory = root;
        DatabasePath = ResolveDatabasePath(root);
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

    private static string ResolveRootDirectory(string localAppDataPath)
    {
        var currentRoot = Path.Combine(localAppDataPath, AppIdentity.Name);
        var legacyRoot = Path.Combine(localAppDataPath, AppIdentity.LegacyName);

        if (!Directory.Exists(currentRoot) && Directory.Exists(legacyRoot))
        {
            CopyDirectory(legacyRoot, currentRoot);
        }

        return currentRoot;
    }

    private static string ResolveDatabasePath(string rootDirectory)
    {
        var currentDatabasePath = Path.Combine(rootDirectory, AppIdentity.DatabaseFileName);
        if (File.Exists(currentDatabasePath))
        {
            return currentDatabasePath;
        }

        var legacyDatabasePath = Path.Combine(rootDirectory, AppIdentity.LegacyDatabaseFileName);
        return File.Exists(legacyDatabasePath) ? legacyDatabasePath : currentDatabasePath;
    }

    private static void CopyDirectory(string sourceDirectory, string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);

        foreach (var file in Directory.GetFiles(sourceDirectory))
        {
            var destinationFile = Path.Combine(destinationDirectory, Path.GetFileName(file));
            File.Copy(file, destinationFile, overwrite: true);
        }

        foreach (var directory in Directory.GetDirectories(sourceDirectory))
        {
            var childDestination = Path.Combine(destinationDirectory, Path.GetFileName(directory));
            CopyDirectory(directory, childDestination);
        }
    }
}
