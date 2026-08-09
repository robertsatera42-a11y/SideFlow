using Microsoft.Extensions.Logging;
using Tasklist.Mobile.Services;

namespace Tasklist.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

        builder.Services.AddSingleton<MobileTaskStore>();
        builder.Services.AddSingleton<MobileSyncClient>();
        builder.Services.AddSingleton<MainPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
