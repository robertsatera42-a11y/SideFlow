using Tasklist.App.Models;

namespace Tasklist.App.Services;

public interface IPluginCatalog
{
    Task<IReadOnlyList<InstalledPlugin>> GetInstalledPluginsAsync();
    Task<InstalledPlugin> InstallPluginAsync(string packagePath);
}
