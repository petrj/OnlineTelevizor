using CommunityToolkit.Maui;
using LibVLCSharp.MAUI;
using LoggerService;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Hosting;
using Microsoft.Maui.Hosting;
using OnlineTelevizor.Models;
using OnlineTelevizor.Views;

namespace OnlineTelevizor
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {
            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                .UseMauiCommunityToolkit()
                .UseLibVLCSharp();

#if WINDOWS
            builder.ConfigureMauiHandlers(handlers =>
            {
                handlers.AddHandler(typeof(LibVLCSharp.MAUI.VideoView), typeof(Platforms.Windows.VideoViewHandler));
            });
#endif

#if DEBUG
            builder.Logging.AddDebug();
#endif

            builder.Services.AddSingleton<ILoggingService>(_ => CreateLoggingService());
            builder.Services.AddSingleton<IOnlineTelevizorConfiguration>(_ => CreateConfiguration());

            return builder.Build();
        }

        private static ILoggingService CreateLoggingService()
        {
#if ANDROID
#if LOGGING
            var loggingService = new NLogLoggingService(typeof(MauiProgram).Assembly, "OnlineTelevizor.Droid");
            loggingService.Info("Starting MAUI app on Android");
            return loggingService;
#else
            return new DummyLoggingService();
#endif
#elif WINDOWS
#if LOGGING
            var loggingService = new FileLoggingService(LoggingLevelEnum.Info);
            var path = System.IO.Path.Combine(
                System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                "OnlineTelevizor",
                $"OnlineTelevizor-{System.DateTime.Now:yyyy-MM-dd}.log");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            loggingService.LogFilename = path;
            loggingService.WriteToOutput = true;
            return loggingService;
#else
            return new BasicLoggingService();
#endif
#else
            return new BasicLoggingService();
#endif
        }

        private static IOnlineTelevizorConfiguration CreateConfiguration()
        {
#if ANDROID
            return new Platforms.Android.AndroidOnlineTelevizorConfiguration();
#elif WINDOWS
            return new Platforms.Windows.WindowsOnlineTelevizorConfiguration();
#else
            throw new System.PlatformNotSupportedException();
#endif
        }
    }
}
