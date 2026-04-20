namespace Tasklist.App.Services;

public interface IStartupService
{
    Task ApplyLaunchOnStartupAsync(bool enabled);
}
