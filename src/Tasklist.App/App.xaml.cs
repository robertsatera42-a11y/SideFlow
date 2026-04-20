using System.Windows;

namespace Tasklist.App;

public partial class App : WpfApplication
{
    private Bootstrapper? _bootstrapper;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _bootstrapper = new Bootstrapper();
        await _bootstrapper.StartAsync();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_bootstrapper is not null)
        {
            await _bootstrapper.DisposeAsync();
        }

        base.OnExit(e);
    }
}
