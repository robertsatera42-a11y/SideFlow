using Microsoft.Win32;

namespace Tasklist.App.Services;

public sealed class StartupService : IStartupService
{
    private const string RegistryRunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "Tasklist";

    public Task ApplyLaunchOnStartupAsync(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RegistryRunPath, writable: true)
            ?? Registry.CurrentUser.CreateSubKey(RegistryRunPath, writable: true);

        if (enabled)
        {
            var executable = Environment.ProcessPath ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(executable))
            {
                key.SetValue(AppName, $"\"{executable}\"");
            }
        }
        else
        {
            key.DeleteValue(AppName, throwOnMissingValue: false);
        }

        return Task.CompletedTask;
    }
}
