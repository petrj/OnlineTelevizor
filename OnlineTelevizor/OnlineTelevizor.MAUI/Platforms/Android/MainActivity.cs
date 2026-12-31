using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.Graphics;
using Android.Hardware.Input;
using Android.OS;
using Android.Provider;
using Android.Views;
using Android.Widget;
using AndroidX.Core.App;
using AndroidX.Core.Content;
using Google.Android.Material.Snackbar;
using LoggerService;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices;
using OnlineTelevizor.Models;
using OnlineTelevizor.Platforms.Android;
using OnlineTelevizor.Resources.Strings;
using OnlineTelevizor.Services;
using OnlineTelevizor.ViewModels;
using OnlineTelevizor.Views;
using System;
using System.Threading.Tasks;

namespace OnlineTelevizor
{
#if ANDROID_TV
    [Activity(
        Name = "net.petrjanousek.OnlineTelevizor.MainActivity",
        Label = "Online Televizor",
        Theme = "@style/Maui.SplashTheme",
        Banner = "@mipmap/banner",
        MainLauncher = true,
        Exported = true,
        LaunchMode = LaunchMode.SingleTop,
        ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    [IntentFilter(
        new[] { Intent.ActionMain },
        Categories = new[] { Intent.CategoryLeanbackLauncher })]
#else
    [Activity(
        Name = "net.petrjanousek.OnlineTelevizor.MainActivity",
        Label = "Online Televizor",
        Theme = "@style/Maui.SplashTheme",
        Banner = "@mipmap/banner",
        MainLauncher = true,
        Exported = true,
        ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    [IntentFilter(
        new[] { Intent.ActionMain },
        Categories = new[] { Intent.CategoryLauncher, Intent.CategoryLeanbackLauncher })]
#endif
    [IntentFilter(
        new[] { Intent.ActionView, Intent.ActionDefault },
        Categories = new[] { Intent.CategoryDefault })]
    public class MainActivity : MauiAppCompatActivity, InputManager.IInputDeviceListener
    {
        private App _app;
        private AndroidOnlineTelevizorConfiguration _cfg;
        protected ILoggingService _loggingService;
        private NotificationHelper _notificationHelper;
        private static Toast _toastInstance;
        private DateTime _lastOnGenericMotionEventTime = DateTime.MinValue;
        private bool _dispatchKeyEventEnabled = false;
        private DateTime _dispatchKeyEventEnabledAt = DateTime.MaxValue;

        const int RequestStorageId = 111;
        const int RequestFolderAccessId = 2000;

        protected override void OnCreate(Bundle savedInstanceState)
        {
            base.OnCreate(savedInstanceState);

            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;

            var services = IPlatformApplication.Current?.Services;
            _loggingService = services?.GetService<ILoggingService>() ?? new DummyLoggingService();
            _cfg = services?.GetService<IOnlineTelevizorConfiguration>() as AndroidOnlineTelevizorConfiguration
                   ?? new AndroidOnlineTelevizorConfiguration();
            _app = IPlatformApplication.Current?.Application as App;

            try
            {
                if (_cfg.EmptyCredentials && System.IO.File.Exists(_cfg.DefaultConfigurationFileName))
                {
                    var loaded = _cfg.TryLoadConfiguration();
                    if (loaded == true)
                    {
                        ShowToastMessage(AppResources.ToastConfigLoaded);
                    }
                }
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex);
            }

            try
            {
                string version = string.Empty;
                try
                {
                    version = AppInfo.Current.BuildString;
                }
                catch { }

                var uiModeManager = (UiModeManager)GetSystemService(UiModeService);
                if (uiModeManager?.CurrentModeType == UiMode.TypeTelevision)
                {
                    _cfg.IsRunningOnTV = true;
                }

                _loggingService.Info($"_cfg.IsRunningOnTV: {_cfg.IsRunningOnTV}");

                if (_app != null)
                {
                    _app.AppVersion = version;
                }

                Window?.AddFlags(WindowManagerFlags.KeepScreenOn);

                if (_cfg.Fullscreen)
                {
                    SetFullScreen(true);
                }

                _notificationHelper = new NotificationHelper(this);

                if (!ServiceStarted(typeof(OnlineTelevizorService)))
                {
                    StartService(new Intent(this, typeof(OnlineTelevizorService)));
                }

                SubscribeMessages();
                RestorePersistedPermission();
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "Application start failed");
            }
        }

        private void LaunchFolderPicker()
        {
            try
            {
                var intent = new Intent(Intent.ActionOpenDocumentTree);
                intent.AddFlags(ActivityFlags.GrantPersistableUriPermission);
                intent.AddFlags(ActivityFlags.GrantReadUriPermission);
                intent.AddFlags(ActivityFlags.GrantWriteUriPermission);
                StartActivityForResult(intent, RequestFolderAccessId);
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "LaunchFolderPicker failed");
            }
        }

        private void RequestStoragePermission()
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                LaunchFolderPicker();
            }
            else
            {
                if (ContextCompat.CheckSelfPermission(this, Manifest.Permission.WriteExternalStorage) != Permission.Granted)
                {
                    ActivityCompat.RequestPermissions(
                        this,
                        new[]
                        {
                            Manifest.Permission.WriteExternalStorage,
                            Manifest.Permission.ReadExternalStorage
                        },
                        RequestStorageId);
                }
                else
                {
                    AppMessenger.Send(BaseViewModel.MSG_SDCardPermissionsGranted, string.Empty, this);
                }
            }
        }

        private void TaskScheduler_UnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
        {
            _loggingService.Error(e.Exception, "TaskScheduler_UnobservedTaskException");
        }

        private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            _loggingService.Error(e.ExceptionObject as Exception, "CurrentDomain_UnhandledException");
        }

        private bool ServiceStarted(Type serviceType)
        {
            var manager = (ActivityManager)GetSystemService(ActivityService);
            if (manager == null)
                return false;

            foreach (var service in manager.GetRunningServices(int.MaxValue))
            {
                if (service.Service?.ClassName?.Contains(serviceType.Name) == true)
                    return true;
            }

            return false;
        }

        private void RestorePersistedPermission()
        {
            try
            {
                if (_cfg.SDCardPathUri == null)
                    return;

                var uri = Android.Net.Uri.Parse(_cfg.SDCardPathUri);
                ContentResolver.TakePersistableUriPermission(
                    uri,
                    ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "RestorePersistedPermission failed");
            }
        }

        private void SubscribeMessages()
        {
            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_RequestSDCardPermissions, (_) =>
            {
                RequestStoragePermission();
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_ToastMessage, (message) =>
            {
                ShowToastMessage(message);
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_ShareUrl, (url) =>
            {
                var intent = new Intent(Intent.ActionView);
                intent.SetData(Android.Net.Uri.Parse(url));
                intent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTask);
                Android.App.Application.Context.StartActivity(intent);
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_UriMessage, (url) =>
            {
                var intent = new Intent(Intent.ActionView);
                intent.SetDataAndType(Android.Net.Uri.Parse(url), "video/*");
                intent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTask);
                Android.App.Application.Context.StartActivity(intent);
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_EnableFullScreen, (_) =>
            {
                SetFullScreen(true);
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_DisableFullScreen, (_) =>
            {
                SetFullScreen(false);
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_CheckBatterySettings, (_) =>
            {
                try
                {
                    var pm = (PowerManager)Android.App.Application.Context.GetSystemService(PowerService);
                    bool ignoring = pm.IsIgnoringBatteryOptimizations("net.petrjanousek.OnlineTelevizor");

                    if (!ignoring)
                    {
                        AppMessenger.Send(BaseViewModel.MSG_RequestBatterySettings, this);
                    }
                }
                catch (Exception ex)
                {
                    _loggingService.Error(ex);
                }
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_SetBatterySettings, (_) =>
            {
                try
                {
                    var intent = new Intent();
                    intent.SetAction(Android.Provider.Settings.ActionIgnoreBatteryOptimizationSettings);
                    intent.SetFlags(ActivityFlags.NewTask);
                    Android.App.Application.Context.StartActivity(intent);
                }
                catch (Exception ex)
                {
                    _loggingService.Error(ex);
                }
            });

            AppMessenger.Subscribe<ChannelItem>(this, BaseViewModel.MSG_PlayInternalNotification, (channel) =>
            {
                MainThread.BeginInvokeOnMainThread(() => ShowPlayingNotification(channel));
            });

            AppMessenger.Subscribe<ChannelItem>(this, BaseViewModel.MSG_UpdateInternalNotification, (channel) =>
            {
                MainThread.BeginInvokeOnMainThread(() => ShowPlayingNotification(channel));
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_StopPlayInternalNotification, (_) =>
            {
                MainThread.BeginInvokeOnMainThread(StopPlayingNotification);
            });

            AppMessenger.Subscribe<ChannelItem>(this, BaseViewModel.MSG_RecordNotificationMessage, (channel) =>
            {
                MainThread.BeginInvokeOnMainThread(() => ShowRecordNotification(channel));
            });

            AppMessenger.Subscribe<ChannelItem>(this, BaseViewModel.MSG_UpdateRecordNotificationMessage, (channel) =>
            {
                MainThread.BeginInvokeOnMainThread(() => ShowRecordNotification(channel));
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_StopRecordNotificationMessage, (_) =>
            {
                MainThread.BeginInvokeOnMainThread(StopRecordNotification);
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_StopPlayInternalNotificationAndQuit, (_) =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    StopRecordNotification();
                    StopPlayingNotification();
                    Process.KillProcess(Process.MyPid());
                });
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_DisableDispatchKeyEvent, (_) =>
            {
                _dispatchKeyEventEnabled = false;
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_EnableDispatchKeyEvent, (_) =>
            {
                _dispatchKeyEventEnabledAt = DateTime.Now;
                _dispatchKeyEventEnabled = true;
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_RemoteKeyAction, (code) =>
            {
                SendRemoteKey(code);
            });
        }

        protected override void OnDestroy()
        {
            _loggingService.Info("Activity destroyed");
            AppMessenger.UnsubscribeAll(this);
            _app?.OnDestroy();
            base.OnDestroy();
        }

        private void ShowPlayingNotification(ChannelItem channel)
        {
            try
            {
                _loggingService.Info("ShowPlayingNotification");

                string subTitle = string.Empty;
                string detail = string.Empty;
                if (channel.CurrentEPGItem != null)
                {
                    subTitle = channel.CurrentEPGItem.Title;
                    detail = $"{channel.CurrentEPGItem.Start:HH:mm} - {channel.CurrentEPGItem.Finish:HH:mm}";
                }

                _notificationHelper.ShowPlayNotification(1, channel.Name, subTitle, detail);
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex);
            }
        }

        private void ShowRecordNotification(ChannelItem channel)
        {
            try
            {
                _loggingService.Info("ShowRecordNotification");

                string subTitle = channel.CurrentEPGItem?.Title ?? string.Empty;
                string detail = AppResources.NotificationRecording;

                _notificationHelper.ShowRecordNotification(2, channel.Name, subTitle, detail);
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex);
            }
        }

        private void StopPlayingNotification()
        {
            try { _notificationHelper.CloseNotification(1); }
            catch (Exception ex) { _loggingService.Error(ex); }
        }

        private void StopRecordNotification()
        {
            try { _notificationHelper.CloseNotification(2); }
            catch (Exception ex) { _loggingService.Error(ex); }
        }

        private void SetFullScreen(bool on)
        {
            try
            {
                if (Window?.DecorView == null)
                    return;

                if (on)
                {
                    _loggingService.Info("Enabling full screen mode");

                    if (OperatingSystem.IsAndroidVersionAtLeast(30))
                    {
                        Window.SetDecorFitsSystemWindows(false);
                        var controller = Window.DecorView.WindowInsetsController;
                        if (controller != null)
                        {
                            controller.Hide(WindowInsets.Type.StatusBars() | WindowInsets.Type.NavigationBars());
                            controller.SystemBarsBehavior = (int)WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
                        }
                    }
                    else
                    {
#pragma warning disable CA1422
                        Window.DecorView.SystemUiFlags =
                            SystemUiFlags.Fullscreen |
                            SystemUiFlags.HideNavigation |
                            SystemUiFlags.ImmersiveSticky;
#pragma warning restore CA1422
                    }
                }
                else
                {
                    _loggingService.Info("Disabling full screen mode");

                    if (OperatingSystem.IsAndroidVersionAtLeast(30))
                    {
                        Window.SetDecorFitsSystemWindows(true);
                        Window.DecorView.WindowInsetsController?.Show(WindowInsets.Type.StatusBars() | WindowInsets.Type.NavigationBars());
                    }
                    else
                    {
#pragma warning disable CA1422
                        Window.ClearFlags(WindowManagerFlags.Fullscreen);
                        Window.DecorView.SystemUiFlags = SystemUiFlags.Visible;
#pragma warning restore CA1422
                    }
                }
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex);
            }
        }

        private void SendRemoteKey(string code)
        {
            _loggingService.Debug($"SendRemoteKey: {code}");

            if (Enum.TryParse<Keycode>(code, out var keyCode))
            {
                new Instrumentation().SendKeyDownUpSync(keyCode);
            }
            else
            {
                _loggingService.Info("SendRemoteKey: invalid key code");
            }
        }

        public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
        {
            Platform.OnRequestPermissionsResult(requestCode, permissions, grantResults);
            base.OnRequestPermissionsResult(requestCode, permissions, grantResults);

            if (requestCode == RequestStorageId)
            {
                if (grantResults.Length > 0 && grantResults[0] == Permission.Granted)
                {
                    AppMessenger.Send(BaseViewModel.MSG_SDCardPermissionsGranted, string.Empty, this);
                }
                else
                {
                    ShowToastMessage(AppResources.ToastSDPermissionDenied);
                }
            }
        }

        private string GetFullPathFromTreeUri(Android.Net.Uri treeUri)
        {
            var docId = DocumentsContract.GetTreeDocumentId(treeUri);
            string[] split = docId.Split(':');
            if (split.Length < 2)
                return null;

            string type = split[0];
            string relativePath = split[1];

            if (type.Equals("primary", StringComparison.OrdinalIgnoreCase))
            {
                return $"{Android.OS.Environment.ExternalStorageDirectory}/{relativePath}";
            }

            return $"/storage/{type}/{relativePath}";
        }

        protected override void OnActivityResult(int requestCode, Result resultCode, Intent data)
        {
            base.OnActivityResult(requestCode, resultCode, data);

            if (requestCode == RequestFolderAccessId && resultCode == Result.Ok && data?.Data != null)
            {
                var treeUri = data.Data;
                _loggingService.Info($"Setting External directory: {treeUri}");

                var takeFlags = data.Flags & (ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
                ContentResolver.TakePersistableUriPermission(treeUri, takeFlags);

                _cfg.SDCardPathUri = treeUri.ToString();

                var path = GetFullPathFromTreeUri(treeUri);
                _loggingService.Info($"full path directory: {path}");

                AppMessenger.Send(BaseViewModel.MSG_SDCardPermissionsGranted, path, this);
            }
        }

        public override bool DispatchGenericMotionEvent(MotionEvent ev)
        {
            if (ev.Action == MotionEventActions.Scroll)
            {
                _loggingService.Info($"Wheel action axis: {ev.GetAxisValue(Axis.Vscroll)}");

                if (ev.GetAxisValue(Axis.Vscroll) <= 0)
                {
                    AppMessenger.Send(BaseViewModel.MSG_KeyAction, "down", this);
                }
                else
                {
                    AppMessenger.Send(BaseViewModel.MSG_KeyAction, "up", this);
                }

                return true;
            }

            return base.DispatchGenericMotionEvent(ev);
        }

        public override bool DispatchKeyEvent(KeyEvent e)
        {
            var code = e.KeyCode.ToString();

            if (e.Action == KeyEventActions.Up)
            {
                _loggingService.Debug($"DispatchKeyEvent: {code} consumed (ignoring key up event)");
                return true;
            }

            if (e.IsNumLockOn && code != null && code.ToLower().StartsWith("numpad") && code.Length > 6)
            {
                code = code.Substring(6);
            }

            var keyAction = KeyboardDeterminer.GetKeyAction(code);
            if (e.IsLongPress)
            {
                code = $"{BaseViewModel.LongPressPrefix}{code}";
            }

            if (_dispatchKeyEventEnabled)
            {
                var ms = (DateTime.Now - _dispatchKeyEventEnabledAt).TotalMilliseconds;
                if (keyAction == KeyboardNavigationActionEnum.OK && ms < 1000)
                {
                    _loggingService.Debug($"DispatchKeyEvent: {code} -> ignoring OK action");
                    return true;
                }

                _loggingService.Debug($"DispatchKeyEvent: {code} -> sending to ancestor");
                return base.DispatchKeyEvent(e);
            }

            if (keyAction != KeyboardNavigationActionEnum.Unknown)
            {
                _loggingService.Debug($"DispatchKeyEvent: {code} -> sending to application, time: {e.EventTime - e.DownTime}");
                AppMessenger.Send(BaseViewModel.MSG_KeyAction, code, this);
                return true;
            }

            _loggingService.Debug($"DispatchKeyEvent: {code} -> unknown key sending to ancestor");
#if DEBUG
            ShowToastMessage($"<{code}>");
#endif
            return base.DispatchKeyEvent(e);
        }

        public override bool OnGenericMotionEvent(MotionEvent e)
        {
            try
            {
                if (_lastOnGenericMotionEventTime > DateTime.MinValue &&
                    (DateTime.Now - _lastOnGenericMotionEventTime).TotalMilliseconds < 100)
                {
                    return false;
                }

                _lastOnGenericMotionEventTime = DateTime.Now;

                int sources = (int)e.Device.Sources;
                if (((sources & (int)InputSourceType.Gamepad) == (int)InputSourceType.Gamepad) ||
                    ((sources & (int)InputSourceType.Joystick) == (int)InputSourceType.Joystick))
                {
                    var x = e.GetAxisValue(Axis.X);
                    var y = e.GetAxisValue(Axis.Y);
                    var x1 = e.GetAxisValue(Axis.Z);
                    var y1 = e.GetAxisValue(Axis.Rz);

                    if (x > 0.5 || x1 > 0.5)
                    {
                        AppMessenger.Send(BaseViewModel.MSG_KeyAction, "Right", this);
                        return true;
                    }
                    if (x < -0.5 || x1 < -0.5)
                    {
                        AppMessenger.Send(BaseViewModel.MSG_KeyAction, "Left", this);
                        return true;
                    }
                    if (y > 0.5 || y1 > 0.5)
                    {
                        AppMessenger.Send(BaseViewModel.MSG_KeyAction, "Down", this);
                        return true;
                    }
                    if (y < -0.5 || y1 < -0.5)
                    {
                        AppMessenger.Send(BaseViewModel.MSG_KeyAction, "Up", this);
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex);
            }

            return base.OnGenericMotionEvent(e);
        }

        private void ShowToastMessage(string message)
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                try
                {
                    _toastInstance?.Cancel();
                    _toastInstance = Toast.MakeText(Android.App.Application.Context, message, ToastLength.Short);

                    TextView textView;
                    Snackbar snackBar = null;

                    if (OperatingSystem.IsAndroidVersionAtLeast(30))
                    {
                        var activity = Platform.CurrentActivity;
                        var view = activity?.FindViewById(Android.Resource.Id.Content);
                        if (view == null)
                        {
                            _toastInstance.Show();
                            return;
                        }

                        snackBar = Snackbar.Make(view, message, Snackbar.LengthLong);
                        snackBar.View.SetBackgroundColor(Android.Graphics.Color.Rgb(48, 48, 48));
                        textView = snackBar.View.FindViewById<TextView>(Resource.Id.snackbar_text);
                    }
                    else
                    {
#pragma warning disable CA1422
                        var tView = _toastInstance.View;
                        if (tView == null)
                        {
                            _toastInstance.Show();
                            return;
                        }

                        tView.Background?.SetColorFilter(Android.Graphics.Color.Gray, PorterDuff.Mode.SrcIn);
                        textView = (TextView)tView.FindViewById(Android.Resource.Id.Message);
                        textView?.SetTypeface(Typeface.DefaultBold, TypefaceStyle.Bold);
#pragma warning restore CA1422
                    }

                    if (textView != null)
                    {
                        var minTextSize = textView.TextSize;
                        textView.SetTextColor(Android.Graphics.Color.White);

                        int screenHeightRate = DeviceDisplay.MainDisplayInfo.Height < DeviceDisplay.MainDisplayInfo.Width
                            ? Convert.ToInt32(DeviceDisplay.MainDisplayInfo.Height / 16.0)
                            : Convert.ToInt32(DeviceDisplay.MainDisplayInfo.Height / 32.0);
                        textView.SetMaxLines(5);

                        var fontSizeRange = screenHeightRate - minTextSize;
                        var fontSizePerValue = fontSizeRange / 5;
                        var fontSize = minTextSize + (int)_cfg.AppFontSize * fontSizePerValue;

                        textView.SetTextSize(Android.Util.ComplexUnitType.Px, Convert.ToSingle(fontSize));
                    }

                    if (snackBar != null)
                    {
                        snackBar.Show();
                    }
                    else
                    {
                        _toastInstance.Show();
                    }
                }
                catch (Exception ex)
                {
                    _loggingService.Error(ex);
                }
            });
        }

        public void OnInputDeviceAdded(int deviceId) { }
        public void OnInputDeviceChanged(int deviceId) { }
        public void OnInputDeviceRemoved(int deviceId) { }
    }
}
