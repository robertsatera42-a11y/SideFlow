using Microsoft.Win32;

namespace Tasklist.App.Services;

public sealed class StartupService : IStartupService
{
    private const string RegistryRunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public Task ApplyLaunchOnStartupAsync(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RegistryRunPath, writable: true)
            ?? Registry.CurrentUser.CreateSubKey(RegistryRunPath, writable: true);

        if (enabled)
        {
            var executable = Environment.ProcessPath ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(executable))
            {
                key.SetValue(AppIdentity.Name, $"\"{executable}\"");
                key.DeleteValue(AppIdentity.LegacyName, throwOnMissingValue: false);
            }
        }
        else
        {
            key.DeleteValue(AppIdentity.Name, throwOnMissingValue: false);
            key.DeleteValue(AppIdentity.LegacyName, throwOnMissingValue: false);
        }

        return Task.CompletedTask;
    }
}
