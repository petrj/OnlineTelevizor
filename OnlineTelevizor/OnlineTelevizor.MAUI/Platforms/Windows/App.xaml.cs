using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Hosting;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using OnlineTelevizor.Services;
using OnlineTelevizor.ViewModels;
using System;
using System.Threading.Tasks;
using System.Web;
using Windows.System;

namespace OnlineTelevizor.WinUI
{
    public partial class App : MauiWinUIApplication
    {
        private Microsoft.UI.Xaml.Window _winUIWindow;

        public App()
        {
            this.InitializeComponent();
        }

        protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            base.OnLaunched(args);

            var mauiApp = IPlatformApplication.Current?.Application as OnlineTelevizor.Views.App;
            if (mauiApp != null)
            {
                try
                {
                    mauiApp.AppVersion = AppInfo.Current.VersionString;
                }
                catch { }
            }

            if (Application.Windows.Count > 0 &&
                Application.Windows[0].Handler?.PlatformView is Microsoft.UI.Xaml.Window winWindow)
            {
                _winUIWindow = winWindow;
                if (_winUIWindow.Content is FrameworkElement rootElement)
                {
                    rootElement.KeyDown += RootElement_KeyDown;
                }
                _winUIWindow.Closed += WinUIWindow_Closed;
            }

            SubscribeMessages();
        }

        private void WinUIWindow_Closed(object sender, WindowEventArgs args)
        {
            AppMessenger.UnsubscribeAll(this);
            (IPlatformApplication.Current?.Application as OnlineTelevizor.Views.App)?.OnDestroy();
        }

        private void SubscribeMessages()
        {
            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_UriMessage, (url) =>
            {
                _ = LaunchVlcUrl(url);
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_ShareUrl, (url) =>
            {
                MainThread.BeginInvokeOnMainThread(async () =>
                {
                    await global::Windows.System.Launcher.LaunchUriAsync(new Uri(url));
                });
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_ToastMessage, (message) =>
            {
                MainThread.BeginInvokeOnMainThread(async () =>
                {
                    try
                    {
                        var toast = Toast.Make(message, ToastDuration.Short, 16);
                        await toast.Show();
                    }
                    catch { }
                });
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_EnableFullScreen, (_) =>
            {
                SetFullScreen(true);
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_DisableFullScreen, (_) =>
            {
                SetFullScreen(false);
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_StopPlayInternalNotificationAndQuit, (_) =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    try
                    {
                        Microsoft.Maui.Controls.Application.Current?.Quit();
                    }
                    catch { }

                    try
                    {
                        _winUIWindow?.Close();
                    }
                    catch { }

                    try
                    {
                        Microsoft.UI.Xaml.Application.Current?.Exit();
                    }
                    catch { }
                });
            });
        }

        private void SetFullScreen(bool on)
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                try
                {
                    var appWindow = _winUIWindow?.AppWindow;
                    if (appWindow == null)
                        return;

                    appWindow.SetPresenter(on ? AppWindowPresenterKind.FullScreen : AppWindowPresenterKind.Default);
                }
                catch { }
            });
        }

        private void RootElement_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            bool sendKey = e.Key switch
            {
                VirtualKey.Escape => true,
                VirtualKey.Enter => true,
                VirtualKey.Down => true,
                VirtualKey.Up => true,
                VirtualKey.Left => true,
                VirtualKey.Right => true,
                VirtualKey.Number0 => true,
                VirtualKey.Number1 => true,
                VirtualKey.Number2 => true,
                VirtualKey.Number3 => true,
                VirtualKey.Number4 => true,
                VirtualKey.Number5 => true,
                VirtualKey.Number6 => true,
                VirtualKey.Number7 => true,
                VirtualKey.Number8 => true,
                VirtualKey.Number9 => true,
                VirtualKey.PageUp => true,
                VirtualKey.PageDown => true,
                VirtualKey.Home => true,
                VirtualKey.End => true,
                VirtualKey.Space => true,
                _ => false
            };

            if (sendKey)
            {
                AppMessenger.Send(BaseViewModel.MSG_KeyAction, e.Key.ToString(), this);
                e.Handled = true;
            }
        }

        private static Task LaunchVlcUrl(string url)
        {
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                var uri = new Uri($"vlc://openstream/?from=url&url={HttpUtility.UrlEncode(url)}");
                await global::Windows.System.Launcher.LaunchUriAsync(uri);
            });
            return Task.CompletedTask;
        }
    }
}
