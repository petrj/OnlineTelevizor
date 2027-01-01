using CommunityToolkit.Mvvm.Messaging;
using LoggerService;
using OnlineTelevizor.Messages;
using OnlineTelevizor.Models;
using OnlineTelevizor.Resources.Strings;
using OnlineTelevizor.Services;
using OnlineTelevizor.ViewModels;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using System.Linq;
using System.Threading;
using static OnlineTelevizor.ViewModels.MainPageViewModel;
using LibVLCSharp.Shared;

namespace OnlineTelevizor.Views
{
    public partial class MainPage : ContentPage, IOnKeyDown
    {
        private MainPageViewModel _viewModel;
        private DialogService _dialogService;
        private IOnlineTelevizorConfiguration _config;
        private ILoggingService _loggingService;
        private RemoteAccessService.RemoteAccessService _remoteAccessService;

        private FilterPage _filterPage = null;
        private CastRenderersPage _renderersPage;
        private TimerPage _timerPage;
        private SettingsPage _settingsPage = null;

        private DateTime _lastNumPressedTime = DateTime.MinValue;
        private DateTime _lastBackPressedTime = DateTime.MinValue;
        private DateTime _lastToggledAudioStreamTime = DateTime.MinValue;
        private DateTime _lastDetailclickedTime = DateTime.MinValue;
        private DateTime _lastActionOkMenuPopupTime = DateTime.MinValue;
        private bool _firstSelectionAfterStartup = false;
        private string _numberPressed = String.Empty;
        private bool _resumedWithoutReinitializingVideo = false;
        private bool _lastTimeHome = false;

        private LibVLC _libVLC = null;
        private MediaPlayer _mediaPlayer;
        private Media _media = null;
        private readonly object _mediaPlayerLock = new object();
        private CancellationTokenSource _playbackCts = null;
        private CancellationTokenSource _streamUnavailableCts = null;
        private long _playSessionId = 0;
        private volatile bool _isStartingPlayback = false;
        private volatile bool _hasStreamBeenAvailable = false;

        private Size _lastAllocatedSize = new Size(-1, -1);

        private DateTime _lastSingleClicked = DateTime.MinValue;

#if ANDROID
        private readonly VideoLongPressListener _videoLongPressListener;

        private sealed class VideoLongPressListener : Java.Lang.Object, Android.Views.View.IOnLongClickListener
        {
            private readonly Action _onLongPress;

            public VideoLongPressListener(Action onLongPress) => _onLongPress = onLongPress;

            public bool OnLongClick(Android.Views.View view)
            {
                _onLongPress();
                return true;
            }
        }
#endif

        private ChannelItem[] _lastPlayedChannels = new ChannelItem[2];

        public Command CheckStreamCommand { get; set; }

        public string AppVersion { get; set; } = String.Empty;

        private List<string> _remoteDevicesConnected = new List<string>();

        public MainPage(ILoggingService loggingService, IOnlineTelevizorConfiguration config)
        {
            _config = config;
            _loggingService = loggingService;

            InitializeComponent();

#if ANDROID
            _videoLongPressListener = new VideoLongPressListener(() =>
                MainThread.BeginInvokeOnMainThread(async () => await _viewModel.ShowPopupMenu(_viewModel.PlayingChannel)));
            VideoGestureSurface.HandlerChanged += (_, _) => AttachVideoLongPress(VideoGestureSurface);
            NoVideoGestureSurface.HandlerChanged += (_, _) => AttachVideoLongPress(NoVideoGestureSurface);
            AttachVideoLongPress(VideoGestureSurface);
            AttachVideoLongPress(NoVideoGestureSurface);
#endif

            _dialogService = new DialogService(this);

            Core.Initialize();

            _libVLC = new LibVLC();
            _mediaPlayer = new MediaPlayer(_libVLC) { EnableHardwareDecoding = true };
            _mediaPlayer.Opening += _mediaPlayer_Opening;
            _mediaPlayer.Buffering += _mediaPlayer_Buffering;
            _mediaPlayer.Playing += _mediaPlayer_Playing;
            videoView.MediaPlayer = _mediaPlayer;

            _loggingService.Info($"Initializing MainPage");

            BindingContext = _viewModel = new MainPageViewModel(loggingService, config, _dialogService);
            _viewModel.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(MainPageViewModel.SelectedChannelEPGTitle) ||
                    args.PropertyName == nameof(MainPageViewModel.SelectedChannelEPGDescription))
                {
                    MainThread.BeginInvokeOnMainThread(ApplyGUI);
                }
            };

            ScrollViewChannelEPGDescription.Scrolled += ScrollViewChannelEPGDescription_Scrolled;
            Appearing += MainPage_Appearing;
            Disappearing += MainPage_Disappearing;

            
            ChannelsListView.Scrolled += ChannelsListView_Scrolled;
            VideoStackLayout.SizeChanged += (_, _) =>
            {
                UpdateVideoWindowPosition();
                Dispatcher.Dispatch(UpdateVideoWindowPosition);
            };
#if WINDOWS
            VideoStackLayout.HandlerChanged += (_, _) =>
            {
                if (VideoStackLayout.Handler?.PlatformView is Microsoft.UI.Xaml.FrameworkElement fe)
                {
                    fe.LayoutUpdated += (_, _) => UpdateVideoWindowPosition();
                }
            };
#endif

            WeakReferenceMessenger.Default.Register<VideoGestureMessage>(this, (r, m) =>
            {
                MainThread.BeginInvokeOnMainThread(async () =>
                {
                    switch (m.Value)
                    {
                        case VideoGestureType.LeftSwipe:
                            ActionStop(true);
                            break;
                        case VideoGestureType.RightSwipe:
                            ActionStop(false);
                            break;
                        case VideoGestureType.Click:
                            OnSingleTapped(this, EventArgs.Empty);
                            break;
                        case VideoGestureType.DoubleClick:
                            OnDoubleTapped(this, EventArgs.Empty);
                            break;
                        case VideoGestureType.RightClick:
                            await _viewModel.ShowPopupMenu();
                            break;
                    }
                });
            });

            PlayingState = PlayingStateEnum.Stopped;

            CheckStreamCommand = new Command(async () => await CheckStream());

            _remoteAccessService = new RemoteAccessService.RemoteAccessService(_loggingService);

            Reset();

            BackgroundCommandWorker.RegisterCommand(CheckStreamCommand, "CheckStreamCommand", 3, 2);

            RestartRemoteAccessService();
        }

        private void OnMessageReceived(RemoteAccessService.RemoteAccessMessage message)
        {
            if (message == null)
                return;

            var senderFriendlyName = message.GetSenderFriendlyName();
            if (!_remoteDevicesConnected.Contains(senderFriendlyName))
            {
                _remoteDevicesConnected.Add(senderFriendlyName);
                var msg = AppResources.ToastRemoteStarted;
                if (!string.IsNullOrEmpty(senderFriendlyName))
                {
                    msg += $" ({senderFriendlyName})";
                }

                AppMessenger.Send(BaseViewModel.MSG_ToastMessage, msg, this);
            }

            if (message.command == "keyDown")
            {
                AppMessenger.Send(BaseViewModel.MSG_RemoteKeyAction, message.commandArg1, this);
            }
            if (message.command == "sendText")
            {
                OnTextSent(message.commandArg1);
            }
        }

        private void _mediaPlayer_Buffering(object sender, MediaPlayerBufferingEventArgs e)
        {
            _loggingService.Debug($"MediaPlayer_Buffering ({e.Cache})");
        }

        private void _mediaPlayer_Opening(object sender, EventArgs e)
        {
            _loggingService.Info($"_mediaPlayer_Opening");
        }

        private void _mediaPlayer_Playing(object sender, EventArgs e)
        {
            if (sender is MediaPlayer player && ReferenceEquals(player, _mediaPlayer))
            {
                _hasStreamBeenAvailable = true;
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    CancelStreamUnavailableTimeout();
                    CheckStreamCommand?.Execute(null);
                });
            }
        }

        ~MainPage()
        {
            BackgroundCommandWorker.UnregisterCommands(_loggingService);
        }

        public void SubscribeMessages()
        {
            _loggingService.Info($"Subscribing messages");

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_KeyAction, (key) =>
            {
                var longPress = false;
                if (key.StartsWith(BaseViewModel.LongPressPrefix))
                {
                    longPress = true;
                    key = key.Substring(BaseViewModel.LongPressPrefix.Length);
                }

                OnKeyDown(key, longPress);
            });

            AppMessenger.Subscribe<MainPageViewModel>(this, BaseViewModel.MSG_ShowRenderers, (sender) =>
            {
                var item = _viewModel.SelectedItemSafe;

                if (item == null)
                    return;

                if (_renderersPage == null)
                {
                    _renderersPage = new CastRenderersPage(_loggingService, _config);
                }

                _renderersPage.Channel = item;

                Navigation.PushAsync(_renderersPage);
            });

            AppMessenger.Subscribe<MainPageViewModel>(this, BaseViewModel.MSG_ShowTimer, (sender) =>
            {
                if (IsPageOnTop(typeof(TimerPage)))
                    return;

                if (_timerPage == null)
                {
                    _timerPage = new TimerPage(_loggingService, _config, _dialogService);
                    _timerPage.Disappearing += _timerPage_Disappearing;
                }

                Navigation.PushAsync(_timerPage);
            });

            AppMessenger.Subscribe<MainPageViewModel>(this, BaseViewModel.MSG_StopCasting, (sender) =>
            {
                if (_renderersPage != null)
                {
                    _renderersPage.StopCasting();
                }
            });

            AppMessenger.Subscribe<ChannelItem>(this, BaseViewModel.MSG_PlayInternal, (sender, channel) =>
            {
                ActionPlay(channel);
            });

            AppMessenger.Subscribe<MainPageViewModel>(this, BaseViewModel.MSG_ShowConfiguration, (sender) =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    ToolbarItemSettings_Clicked(this, null);
                });
            });

            AppMessenger.Subscribe<ChannelItem>(this, BaseViewModel.MSG_CastingStarted, (sender, channel) =>
            {
                Task.Run(async () =>
                {
                    await _viewModel.NotifyCastChannel(channel.ChannelNumber, true);
                });
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_CastingStopped, (channelNumber) =>
            {
                Task.Run(async () =>
                {
                    await _viewModel.NotifyCastChannel(channelNumber, false);
                });
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_StopPlay, (sender) =>
            {
                ActionStop(true);
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_PlayInPreview, (sender) =>
            {
                ActionStop(false);
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_StopRecord, async (sender) =>
            {
                await Task.Run(async () =>
                {
                    await _viewModel.RecordChannel(false, false);
                });
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_ToggleAudioStream, (sender) =>
            {
                ToggleAudioStream(null);
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_ToggleAudioStreamId, (id) =>
            {
                ToggleAudioStream(id);
            });

            AppMessenger.Subscribe<string>(this, BaseViewModel.MSG_ToggleSubtitles, (sender) =>
            {
                //
            });

            AppMessenger.Subscribe<MainPageViewModel>(this, BaseViewModel.MSG_RefreshGUI, (sender) =>
            {
                RefreshGUI();
            });

            NoVideoStackLayout.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(VisualElement.IsVisible) && !NoVideoStackLayout.IsVisible)
                {
                    UpdateNoVideoAnimation(false);
                }
            };
        }

        public void UnsubscribeMessages()
        {
            _loggingService.Info("Unsubscribing messages");

            AppMessenger.UnsubscribeAll(this);

            if (_settingsPage != null)
            {
                _settingsPage.UnsubscribeMessages();
            }
        }

        private async void _timerPage_Disappearing(object sender, EventArgs e)
        {
            if (_timerPage.TimerMinutes>0)
            {
                await _viewModel.SetTimer(_timerPage.TimerMinutes);
            }
        }

        private void _renderersPage_Disappearing(object sender, EventArgs e)
        {
            if (_viewModel.SelectedItemSafe != null && _renderersPage != null)
            {
                _renderersPage.Channel.IsCasting = _renderersPage.IsCasting();
                _renderersPage.Channel.NotifyStateChange();
            }
        }

        private bool IsCurrentChannelRadio()
        {
            return _viewModel.PlayingChannel != null
                && !string.IsNullOrEmpty(_viewModel.PlayingChannel.Type)
                && string.Equals(_viewModel.PlayingChannel.Type, "radio", StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasVideoOutput(MediaPlayer player)
        {
            return player != null && player.IsPlaying && player.VideoTrackCount > 0;
        }

        public void RefreshGUI()
        {
            _loggingService.Info($"RefreshGUI");

            MainThread.BeginInvokeOnMainThread(ApplyGUI);
        }

        private void ApplyGUI()
        {
            var isRadio = IsCurrentChannelRadio();

            switch (PlayingState)
            {
                case PlayingStateEnum.PlayingInternal:

                    AbsoluteLayout.SetLayoutFlags(VideoMenuImage, AbsoluteLayoutFlags.All);
                    AbsoluteLayout.SetLayoutBounds(VideoMenuImage, new Rect(0.5, 0.02, 0.13, 0.14));
                    AbsoluteLayout.SetLayoutFlags(VideoFavoriteImage, AbsoluteLayoutFlags.All);
                    AbsoluteLayout.SetLayoutBounds(VideoFavoriteImage, new Rect(0.32, 0.02, 0.13, 0.14));

                    // turn off tool bar
                    NavigationPage.SetHasNavigationBar(this, false);

                    AppMessenger.Send(BaseViewModel.MSG_EnableFullScreen, this);

                    LayoutGrid.IsVisible = false;

                    AbsoluteLayout.SetLayoutFlags(VideoStackLayout, AbsoluteLayoutFlags.All);
                    AbsoluteLayout.SetLayoutBounds(VideoStackLayout, new Rect(0, 0, 1, 1));

                    AbsoluteLayout.SetLayoutFlags(NoVideoStackLayout, AbsoluteLayoutFlags.All);
                    AbsoluteLayout.SetLayoutBounds(NoVideoStackLayout, new Rect(0, 0, 1, 1));

                    if (isRadio)
                    {
                        VideoLoadingIndicator.IsRunning = false;
                        VideoLoadingIndicator.IsVisible = false;
                        if (videoView != null)
                        {
                            videoView.IsVisible = false;
                        }
                        VideoStackLayout.IsVisible = false;
                        NoVideoTitleLabel.IsVisible = true;
                        NoVideoStackLayout.IsVisible = true;
                        UpdateNoVideoAnimation(true);
                        UpdateVideoWindowVisibility(false);
                    }
                    else
                    {
                        var hasVideoOutput = HasVideoOutput(_mediaPlayer);
                        NoVideoTitleLabel.IsVisible = true;
                        NoVideoStackLayout.IsVisible = !hasVideoOutput;
                        VideoLoadingIndicator.IsRunning = !hasVideoOutput;
                        VideoLoadingIndicator.IsVisible = !hasVideoOutput;
                        // Keep the native surface measured during startup. The
                        // no-video overlay above it hides the empty surface.
                        VideoStackLayout.IsVisible = true;
                        if (videoView != null)
                        {
                            videoView.IsVisible = true;
                        }
                        UpdateNoVideoAnimation(false);
                        UpdateVideoWindowVisibility(hasVideoOutput);
                        if (hasVideoOutput)
                        {
                            UpdateVideoWindowPosition();
                        }
                    }

                    ClosePreviewVideoImage.IsVisible = false;
                    MaximizePreviewVideoImage.IsVisible = false;
                    CloseVideoImage.IsVisible = false;
                    MinimizeVideoImage.IsVisible = false;
                    VideoMenuImage.IsVisible = false;
                    VideoFavoriteImage.IsVisible = false;

                    break;
                case PlayingStateEnum.PlayingInPreview:

                    NavigationPage.SetHasNavigationBar(this, true);

                    if (!_config.Fullscreen)
                    {
                        AppMessenger.Send(BaseViewModel.MSG_DisableFullScreen, this);
                    }

                    LayoutGrid.IsVisible = true;

                    var epgEnabled = HasEPGData();

                    if (_viewModel.IsPortrait)
                    {
                        LayoutGrid.RowDefinitions[0].Height = new GridLength(50, GridUnitType.Star);
                        LayoutGrid.RowDefinitions[1].Height = new GridLength(50, GridUnitType.Star);
                        LayoutGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
                        LayoutGrid.ColumnDefinitions[1].Width = new GridLength(0, GridUnitType.Absolute);
                        Grid.SetRow(ChannelsRefreshView, 0);
                        Grid.SetRowSpan(ChannelsRefreshView, 1);
                        Grid.SetColumnSpan(ChannelsRefreshView, 2);
                        StackLayoutEPGDetail.IsVisible = false;

                        StackLayoutEPGDetail.RowDefinitions[3].Height = new GridLength(80, GridUnitType.Star);
                        StackLayoutEPGDetail.RowDefinitions[4].Height = new GridLength(0, GridUnitType.Absolute);

                        AbsoluteLayout.SetLayoutFlags(VideoStackLayout, AbsoluteLayoutFlags.All);
                        AbsoluteLayout.SetLayoutBounds(VideoStackLayout, new Rect(0, 0.5, 1, 0.5));

                        AbsoluteLayout.SetLayoutFlags(NoVideoStackLayout, AbsoluteLayoutFlags.All);
                        AbsoluteLayout.SetLayoutBounds(NoVideoStackLayout, new Rect(0, 0.5, 1, 0.5));
                        ApplyPortraitPreviewBounds();

                        AbsoluteLayout.SetLayoutFlags(ClosePreviewVideoImage, AbsoluteLayoutFlags.All);
                        AbsoluteLayout.SetLayoutBounds(ClosePreviewVideoImage, new Rect(0.86, 0.7, 0.13, 0.14));
                        AbsoluteLayout.SetLayoutFlags(MaximizePreviewVideoImage, AbsoluteLayoutFlags.All);
                        AbsoluteLayout.SetLayoutBounds(MaximizePreviewVideoImage, new Rect(0.68, 0.7, 0.13, 0.14));
                        AbsoluteLayout.SetLayoutFlags(VideoMenuImage, AbsoluteLayoutFlags.All);
                        AbsoluteLayout.SetLayoutBounds(VideoMenuImage, new Rect(0.5, 0.7, 0.13, 0.14));
                        AbsoluteLayout.SetLayoutFlags(VideoFavoriteImage, AbsoluteLayoutFlags.All);
                        AbsoluteLayout.SetLayoutBounds(VideoFavoriteImage, new Rect(0.32, 0.7, 0.13, 0.14));
                    }
                    else
                    {
                        LayoutGrid.RowDefinitions[0].Height = new GridLength(65, GridUnitType.Star);
                        LayoutGrid.RowDefinitions[1].Height = new GridLength(35, GridUnitType.Star);
                        LayoutGrid.ColumnDefinitions[0].Width = new GridLength(epgEnabled ? 70 : 65, GridUnitType.Star);
                        LayoutGrid.ColumnDefinitions[1].Width = new GridLength(epgEnabled ? 30 : 35, GridUnitType.Star);
                        Grid.SetRow(ChannelsRefreshView, 0);
                        Grid.SetRowSpan(ChannelsRefreshView, 2);
                        Grid.SetColumnSpan(ChannelsRefreshView, 1);
                        Grid.SetRow(StackLayoutEPGDetail, 0);
                        StackLayoutEPGDetail.IsVisible = epgEnabled;

                        StackLayoutEPGDetail.RowDefinitions[3].Height = new GridLength(30, GridUnitType.Star);
                        StackLayoutEPGDetail.RowDefinitions[4].Height = new GridLength(50, GridUnitType.Star);

                        var previewX = epgEnabled ? 0.7 : 0.65;
                        var previewY = epgEnabled ? 0.65 : 0.325;
                        var previewHeight = 0.35;
                        var previewWidth = epgEnabled ? 0.3 : 0.35;
                        const double closeButtonY = 0.78;

                        AbsoluteLayout.SetLayoutFlags(VideoStackLayout, AbsoluteLayoutFlags.All);
                        AbsoluteLayout.SetLayoutBounds(VideoStackLayout, new Rect(previewX, previewY, previewWidth, previewHeight));

                        AbsoluteLayout.SetLayoutFlags(NoVideoStackLayout, AbsoluteLayoutFlags.All);
                        AbsoluteLayout.SetLayoutBounds(NoVideoStackLayout, new Rect(previewX, previewY, previewWidth, previewHeight));
                        ApplyLandscapePreviewBounds(epgEnabled);

                        AbsoluteLayout.SetLayoutFlags(ClosePreviewVideoImage, AbsoluteLayoutFlags.All);
                        AbsoluteLayout.SetLayoutBounds(ClosePreviewVideoImage, new Rect(0.86, closeButtonY, 0.13, 0.14));
                        AbsoluteLayout.SetLayoutFlags(MaximizePreviewVideoImage, AbsoluteLayoutFlags.All);
                        AbsoluteLayout.SetLayoutBounds(MaximizePreviewVideoImage, new Rect(0.68, closeButtonY, 0.13, 0.14));
                        AbsoluteLayout.SetLayoutFlags(VideoMenuImage, AbsoluteLayoutFlags.All);
                        AbsoluteLayout.SetLayoutBounds(VideoMenuImage, new Rect(0.5, closeButtonY, 0.13, 0.14));
                        AbsoluteLayout.SetLayoutFlags(VideoFavoriteImage, AbsoluteLayoutFlags.All);
                        AbsoluteLayout.SetLayoutBounds(VideoFavoriteImage, new Rect(0.32, closeButtonY, 0.13, 0.14));
                    }

                    AbsoluteLayout.SetLayoutFlags(LayoutGrid, AbsoluteLayoutFlags.All);
                    AbsoluteLayout.SetLayoutBounds(LayoutGrid, new Rect(0, 0, 1, 1));
                    LayoutGrid.InvalidateMeasure();
                    ChannelsRefreshView.InvalidateMeasure();
                    ChannelsListView.InvalidateMeasure();

                    CheckStreamCommand.Execute(null);

                    ClosePreviewVideoImage.IsVisible = false;
                    MaximizePreviewVideoImage.IsVisible = false;
                    CloseVideoImage.IsVisible = false;
                    MinimizeVideoImage.IsVisible = false;
                    VideoMenuImage.IsVisible = false;
                    VideoFavoriteImage.IsVisible = false;

                    break;
                case PlayingStateEnum.Stopped:
                case PlayingStateEnum.Casting:

                    NavigationPage.SetHasNavigationBar(this, true);

                    if (!_config.Fullscreen)
                    {
                        AppMessenger.Send(BaseViewModel.MSG_DisableFullScreen, this);
                    }

                    LayoutGrid.IsVisible = true;

                    if (_viewModel.IsPortrait)
                    {
                        LayoutGrid.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star);
                        LayoutGrid.RowDefinitions[1].Height = new GridLength(0, GridUnitType.Absolute);
                        LayoutGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
                        LayoutGrid.ColumnDefinitions[1].Width = new GridLength(0, GridUnitType.Absolute);
                        Grid.SetRow(ChannelsRefreshView, 0);
                        Grid.SetRowSpan(ChannelsRefreshView, 1);
                        Grid.SetColumnSpan(ChannelsRefreshView, 2);
                        StackLayoutEPGDetail.IsVisible = false;
                    }
                    else
                    {
                        LayoutGrid.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star);
                        LayoutGrid.RowDefinitions[1].Height = new GridLength(0, GridUnitType.Absolute);
                        LayoutGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
                        LayoutGrid.ColumnDefinitions[1].Width = HasEPGData()
                            ? new GridLength(1, GridUnitType.Star)
                            : new GridLength(0, GridUnitType.Absolute);
                        Grid.SetColumnSpan(ChannelsRefreshView, HasEPGData() ? 1 : 2);
                        Grid.SetRow(ChannelsRefreshView, 0);
                        Grid.SetRowSpan(ChannelsRefreshView, 1);
                        Grid.SetRow(StackLayoutEPGDetail, 0);
                        StackLayoutEPGDetail.IsVisible = HasEPGData();
                    }

                    StackLayoutEPGDetail.RowDefinitions[3].Height = new GridLength(80, GridUnitType.Star);
                    StackLayoutEPGDetail.RowDefinitions[4].Height = new GridLength(0, GridUnitType.Absolute);

                    AbsoluteLayout.SetLayoutFlags(LayoutGrid, AbsoluteLayoutFlags.All);
                    AbsoluteLayout.SetLayoutBounds(LayoutGrid, new Rect(0, 0, 1, 1));
                    LayoutGrid.InvalidateMeasure();
                    ChannelsRefreshView.InvalidateMeasure();
                    ChannelsListView.InvalidateMeasure();
                    absoluteLayout.InvalidateMeasure();

                    // Restore normalized bounds in case preview aspect correction
                    // previously assigned pixel-based bounds to these overlays.
                    AbsoluteLayout.SetLayoutFlags(VideoStackLayout, AbsoluteLayoutFlags.All);
                    AbsoluteLayout.SetLayoutBounds(VideoStackLayout, new Rect(0, 0, 1, 1));
                    AbsoluteLayout.SetLayoutFlags(NoVideoStackLayout, AbsoluteLayoutFlags.All);
                    AbsoluteLayout.SetLayoutBounds(NoVideoStackLayout, new Rect(0, 0, 1, 1));

                    if (videoView != null)
                    {
                        videoView.IsVisible = false;
                    }
                    VideoLoadingIndicator.IsRunning = false;
                    VideoLoadingIndicator.IsVisible = false;
                    UpdateNoVideoAnimation(false);
                    VideoStackLayout.IsVisible = false;
                    NoVideoStackLayout.IsVisible = false;
                    UpdateVideoWindowVisibility(false);
                    ClosePreviewVideoImage.IsVisible = false;
                    MaximizePreviewVideoImage.IsVisible = false;
                    CloseVideoImage.IsVisible = false;
                    MinimizeVideoImage.IsVisible = false;
                    VideoMenuImage.IsVisible = false;
                    VideoFavoriteImage.IsVisible = false;

                    break;
            }
        }

        private void UpdateNoVideoAnimation(bool active)
        {
            if (NoVideoLogoImage == null)
                return;

            if (!active)
            {
                NoVideoLogoImage.AbortAnimation("RadioPulse");
                NoVideoLogoImage.Scale = 1.0;
                return;
            }

            if (NoVideoLogoImage.AnimationIsRunning("RadioPulse"))
                return;

            var pulse = new Animation();
            pulse.Add(0, 0.5, new Animation(v => NoVideoLogoImage.Scale = v, 0.96, 1.06, Easing.SinInOut));
            pulse.Add(0.5, 1, new Animation(v => NoVideoLogoImage.Scale = v, 1.06, 0.96, Easing.SinInOut));
            pulse.Commit(NoVideoLogoImage, "RadioPulse", 16, 1400, repeat: () => true);
        }

        private void UpdateVideoWindowPosition()
        {
#if WINDOWS
            if (!VideoStackLayout.IsVisible || VideoStackLayout.Width <= 0 || VideoStackLayout.Height <= 0)
                return;

            Rect rect = VideoStackLayout.Bounds;
            if (VideoStackLayout.Handler?.PlatformView is Microsoft.UI.Xaml.FrameworkElement fe &&
                fe.ActualWidth > 0 && fe.ActualHeight > 0)
            {
                try
                {
                    var transform = fe.TransformToVisual(null);
                    var pt = transform.TransformPoint(new global::Windows.Foundation.Point(0, 0));
                    rect = new Rect(pt.X, pt.Y, fe.ActualWidth, fe.ActualHeight);
                }
                catch { }
            }

            WeakReferenceMessenger.Default.Send(new ChangedVideoPositionMessage(
                new Rect(rect.X, rect.Y, Math.Max(1, rect.Width), Math.Max(1, rect.Height))));
#endif
        }

        private void UpdateVideoWindowVisibility(bool visible)
        {
#if WINDOWS
            WeakReferenceMessenger.Default.Send(new ChangedVideoVisibilityMessage(visible));
#endif
        }

        private void MainPage_Disappearing(object sender, EventArgs e)
        {
            _loggingService.Info($"MainPage_Disappearing");

#if WINDOWS
            UpdateVideoWindowVisibility(false);
#else
            // workaround for turned off TV when playing
            try
            {
                if (videoView != null)
                {
                    VideoStackLayout.Children.Remove(videoView);
                }
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex);
            }
#endif
        }

        private void SwipeGestureRecognizer_Swiped(object sender, SwipedEventArgs e)
        {
            if (e.Direction == SwipeDirection.Left)
            {
                ActionStop(true);
            } else
            {
                ActionStop(false);
            }
        }

        private void SwipeGestureRecognizer_Up(object sender, SwipedEventArgs e)
        {
            Task.Run(async () =>
            {
                if (PlayingState == PlayingStateEnum.PlayingInternal)
                {
                    await ActionKeyUp(1);
                }
                else if (PlayingState == PlayingStateEnum.PlayingInPreview)
                {
                    PlayingState = PlayingStateEnum.Stopped;
                }
            });
        }

        private void SwipeGestureRecognizer_Down(object sender, SwipedEventArgs e)
        {
            Task.Run(async () =>
            {
                if (PlayingState == PlayingStateEnum.PlayingInternal)
                {
                    await ActionKeyDown(1);
                }
                else if (PlayingState == PlayingStateEnum.PlayingInPreview)
                {
                    PlayingState = PlayingStateEnum.Stopped;
                }
            });
        }

        private void OnCloseVideoTapped(object sender, EventArgs e)
        {
            ActionStop(true);
        }

        private void OnMinimizeVideoTapped(object sender, EventArgs e)
        {
            ActionStop(false);
        }

        private void OnMaximizeVideoTapped(object sender, EventArgs e)
        {
            if (PlayingState != PlayingStateEnum.PlayingInPreview)
                return;

            PlayingState = PlayingStateEnum.PlayingInternal;
            if (_viewModel.PlayingChannel != null && _viewModel.SelectedItem?.Id != _viewModel.PlayingChannel.Id)
            {
                _viewModel.SelectedItem = _viewModel.PlayingChannel;
            }
        }

        private async void OnVideoMenuTapped(object sender, EventArgs e)
        {
            await _viewModel.ShowPopupMenu(_viewModel.PlayingChannel);
        }

        private void OnVideoFavoriteTapped(object sender, EventArgs e)
        {
            _viewModel.ToggleFav(_viewModel.PlayingChannel);
        }

        private async void OnTimerLabelTapped(object sender, EventArgs e)
        {
            await _viewModel.StopTimer();
        }

        private void OnSingleTapped(object sender, EventArgs e)
        {
            if ((_lastToggledAudioStreamTime != DateTime.MinValue) && (DateTime.Now - _lastToggledAudioStreamTime).TotalSeconds < 3)
            {
                return;
            }

            ActionTap(1);
        }

        public void OnDoubleTapped(object sender, EventArgs e)
        {
            ActionTap(2);
        }

        private void OnRightTapped(object sender, TappedEventArgs e)
        {
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                await _viewModel.ShowPopupMenu();
            });
        }

        private async void MainPage_Appearing(object sender, EventArgs e)
        {
            _loggingService.Info($"MainPage_Appearing");

            if (!_viewModel.QualityFilterEnabled)
            {
                if (ToolbarItems.Contains(ToolbarItemQuality))
                {
                    ToolbarItems.Remove(ToolbarItemQuality);
                }
            }
            else
            {
                if (!ToolbarItems.Contains(ToolbarItemQuality))
                {
                    ToolbarItems.Insert(2, ToolbarItemQuality);
                }
            }

            if (DeviceInfo.Platform == DevicePlatform.WinUI)
            {
                if (ToolbarItems.Contains(ToolbarItemHelp))
                {
                    ToolbarItems.Remove(ToolbarItemHelp);
                }
            }

            if (PlayingState != PlayingStateEnum.Stopped && !IsCurrentChannelRadio() && VideoStackLayout.IsVisible)
            {
                UpdateVideoWindowVisibility(true);
                UpdateVideoWindowPosition();
            }

            Resume();
        }

        private void ScrollViewChannelEPGDescription_Scrolled(object sender, ScrolledEventArgs e)
        {
            if (_viewModel.SelectedPart == SelectedPartEnum.ChannelsList)
            {
                // ScrollViewChannelEPGDescription got focus unexpectedly
                // hiding to lost focus
                // the only legal way to scroll EPG detail by keyobard is to change SelectedPartEnum to EPGDetail
                ScrollViewChannelEPGDescription.IsVisible = false;
                ScrollViewChannelEPGDescription.IsVisible = true;
            }
        }

        private bool HasEPGData()
        {
            return _viewModel?.Channels?.Any(channel => channel.CurrentEPGItem != null) == true;
        }

#if ANDROID
        private void AttachVideoLongPress(BoxView surface)
        {
            if (surface?.Handler?.PlatformView is Android.Views.View nativeView)
            {
                nativeView.LongClickable = true;
                nativeView.SetOnLongClickListener(_videoLongPressListener);
            }
        }
#endif

        private void EnsureChannelsListItemWidths()
        {
            ChannelsRefreshView?.InvalidateMeasure();
            ChannelsListView?.InvalidateMeasure();

#if ANDROID
            if (ChannelsListView?.Handler?.PlatformView is AndroidX.RecyclerView.Widget.RecyclerView recyclerView)
            {
                recyclerView.Post(() =>
                {
                    try
                    {
                        var targetWidth = recyclerView.Width;
                        if (targetWidth <= 0)
                            return;

                        var needsRebind = false;
                        for (int i = 0; i < recyclerView.ChildCount; i++)
                        {
                            var child = recyclerView.GetChildAt(i);
                            if (child != null && child.Width != targetWidth)
                            {
                                needsRebind = true;
                                break;
                            }
                        }

                        if (needsRebind)
                        {
                            recyclerView.GetRecycledViewPool()?.Clear();
                            recyclerView.GetAdapter()?.NotifyDataSetChanged();
                        }

                        recyclerView.RequestLayout();
                    }
                    catch (Exception ex)
                    {
                        _loggingService.Error(ex, "Error refreshing RecyclerView item widths");
                    }
                });
            }
#endif
        }

        protected override void OnSizeAllocated(double width, double height)
        {
            _loggingService.Info($"OnSizeAllocated: {width}/{height}");

            if (_viewModel == null)
                return;

            if (width <= 0 || height <= 0)
            {
                base.OnSizeAllocated(width, height);
                return;
            }

            if (_lastAllocatedSize.Width == width &&
                _lastAllocatedSize.Height == height)
            {
                // no size changed
                base.OnSizeAllocated(width, height);
                return;
            }

            _viewModel.IsPortrait = width <= height;

            _lastAllocatedSize.Width = width;
            _lastAllocatedSize.Height = height;

            if (MainThread.IsMainThread)
            {
                ApplyGUI();
            }
            else
            {
                RefreshGUI();
            }

            base.OnSizeAllocated(width, height);

            // MAUI can finish arranging the AbsoluteLayout after ApplyGUI runs
            // above. Apply pixel bounds after that layout pass so rotation
            // cannot leave the preview at its previous position.
            Dispatcher.Dispatch(() =>
            {
                if (PlayingState == PlayingStateEnum.PlayingInPreview)
                {
                    if (_viewModel.IsPortrait)
                        ApplyPortraitPreviewBounds();
                    else
                        ApplyLandscapePreviewBounds(HasEPGData());
                    absoluteLayout.InvalidateMeasure();
                }
            });

            _viewModel.NotifyToolBarChange();

            MainThread.BeginInvokeOnMainThread(EnsureChannelsListItemWidths);
        }

        private void ApplyLandscapePreviewBounds(bool epgEnabled)
        {
            var width = absoluteLayout.Width;
            var height = absoluteLayout.Height;
            if (width <= 0 || height <= 0)
                return;

            var x = epgEnabled ? 0.7 : 0.65;
            var y = epgEnabled ? 0.65 : 0.325;
            var previewWidth = epgEnabled ? 0.3 : 0.35;
            var bounds = new Rect(width * x, height * y, width * previewWidth, height * 0.35);
            AbsoluteLayout.SetLayoutFlags(VideoStackLayout, AbsoluteLayoutFlags.None);
            AbsoluteLayout.SetLayoutBounds(VideoStackLayout, bounds);
            AbsoluteLayout.SetLayoutFlags(NoVideoStackLayout, AbsoluteLayoutFlags.None);
            AbsoluteLayout.SetLayoutBounds(NoVideoStackLayout, bounds);
        }

        private void ApplyPortraitPreviewBounds()
        {
            var width = absoluteLayout.Width;
            var height = absoluteLayout.Height;
            if (width <= 0 || height <= 0)
                return;

            var bounds = new Rect(0, height * 0.5, width, height * 0.5);
            AbsoluteLayout.SetLayoutFlags(VideoStackLayout, AbsoluteLayoutFlags.None);
            AbsoluteLayout.SetLayoutBounds(VideoStackLayout, bounds);
            AbsoluteLayout.SetLayoutFlags(NoVideoStackLayout, AbsoluteLayoutFlags.None);
            AbsoluteLayout.SetLayoutBounds(NoVideoStackLayout, bounds);
        }

        private void ChannelsListView_Scrolled(object sender, ItemsViewScrolledEventArgs e)
        {
            _loggingService.Debug($"ChannelsListView_Scrolled (VerticalOffset: {e.VerticalOffset})");

            // workaround for de-highlighting selected item after scroll on startup
            if (_firstSelectionAfterStartup)
            {
                _loggingService.Info($"ChannelsListView_Scrolled - highlighting channel");

                _viewModel.DoNotScrollToChannel = true;
                var item = _viewModel.SelectedItemSafe;
                _viewModel.SelectedItemSafe = null;
                _viewModel.SelectedItemSafe = item;
                _firstSelectionAfterStartup = false;
            }

        }

        private void ChannelsListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _loggingService.Info("ChannelsListView_SelectionChanged");

            var selected = e.CurrentSelection?.FirstOrDefault() as ChannelItem;
            if (!_viewModel.DoNotScrollToChannel && selected != null)
            {
                ChannelsListView.ScrollTo(selected, position: ScrollToPosition.MakeVisible, animate: false);
                _firstSelectionAfterStartup = true;
            }

            _viewModel.DoNotScrollToChannel = false;
        }

        public async void OnKeyDown(string key, bool longPress)
        {
            if (longPress)
            {
                _loggingService.Debug($"OnKeyDown - longpress {key}");
            } else
            {
                _loggingService.Debug($"OnKeyDown {key}");
            }

            var keyAction = KeyboardDeterminer.GetKeyAction(key);

            var stack = Navigation.NavigationStack;
            if (stack.Count == 0 || stack[stack.Count - 1] == null || stack[stack.Count - 1].GetType() != typeof(MainPage))
            {
                // different page on navigation top

                var pageOnTop = stack[stack.Count - 1];

                if (pageOnTop is IOnKeyDown)
                {
                    (pageOnTop as IOnKeyDown).OnKeyDown(key, longPress);
                }

                return;
            }

            switch (keyAction)
            {
                case KeyboardNavigationActionEnum.Down:
                    await ActionKeyDown(longPress ? 10 : 1);
                    break;

                case KeyboardNavigationActionEnum.Up:
                    await ActionKeyUp(longPress ? 10 : 1);
                    break;

                case KeyboardNavigationActionEnum.Right:
                    await ActionKeyRight();
                    break;

                case KeyboardNavigationActionEnum.Left:
                    await ActionKeyLeft();
                    break;

                case KeyboardNavigationActionEnum.Back:
                    ActionBack(longPress);
                    break;

                case KeyboardNavigationActionEnum.OK:
                    await ActionKeyOK(longPress);
                    break;
            }

            switch (key.ToLower())
            {
                case "end":
                case "moveend":
                    await ActionFirstOrLast(false);
                    break;
                case "home":
                case "movehome":
                    await ActionFirstOrLast(true);
                    break;
                case "mediafastforward":
                case "mediaforward":
                case "pagedown":
                    await ActionKeyDown(10);
                    break;
                case "mediarewind":
                case "mediafastrewind":
                case "pageup":
                    await ActionKeyUp(10);
                    break;
                case "mediaplaypause":
                case "mediaplaystop":
                    if (PlayingState == PlayingStateEnum.Stopped)
                    {
                        ActionPlay(_viewModel.SelectedItemSafe);
                    }
                    else
                    {
                        ActionStop(true);
                    }
                    break;
                case "mediastop":
                case "mediaclose":
                    ActionStop(true);
                    break;
                case "f7":
                case "mediapause":
                case "forwarddel": // delete
                case "delete":
                case "altleft":
                case "minus":
                case "period":
                case "apostrophe":
                case "buttonselect":
                case "break": // pause
                    ActionStop(false);
                    break;
                case "buttonl2":
                case "info":
                case "guide":
                case "i":
                case "g":
                case "numpadadd":
                case "buttonthumbl":
                case "f1":
                case "f8":
                case "menu":
                case "tab":
                case "equals":
                case "slash":
                case "backslash":
                case "insert":
                case "tvcontentsmenu":
                    Detail_Clicked(this, null);
                    break;
                case "0":
                case "num0":
                case "number0":
                    HandleNumKey(0);
                    break;
                case "1":
                case "num1":
                case "number1":
                    HandleNumKey(1);
                    break;
                case "2":
                case "num2":
                case "number2":
                    HandleNumKey(2);
                    break;
                case "3":
                case "num3":
                case "number3":
                    HandleNumKey(3);
                    break;
                case "4":
                case "num4":
                case "number4":
                    HandleNumKey(4);
                    break;
                case "5":
                case "num5":
                case "number5":
                    HandleNumKey(5);
                    break;
                case "6":
                case "num6":
                case "number6":
                    HandleNumKey(6);
                    break;
                case "7":
                case "num7":
                case "number7":
                    HandleNumKey(7);
                    break;
                case "8":
                case "num8":
                case "number8":
                    HandleNumKey(8);
                    break;
                case "9":
                case "num9":
                case "number9":
                    HandleNumKey(9);
                    break;
                case "f5":
                case "numpad0":
                case "green":
                case "proggreen":
                case "f10":
                    Reset();
                    Refresh();
                    break;
                case "record":
                case "mediarecord":
                case "red":
                case "progred":
                case "f9":
                case "r":
                    MainThread.BeginInvokeOnMainThread(async () => await _viewModel.RecordChannel(!_viewModel.IsRecording, true));
                    break;
                case "yellow":
                case "progyellow":
                case "f11":
                case "l":
                    _viewModel.ToggleFav();
                    break;
                case "blue":
                case "progblue":
                case "f12":
                case "k":
                case "leftshift":
                case "shiftleft":
                    ToggleAudioStream(null);
                    break;
            }
        }

        public void OnTextSent(string text)
        {
            MainThread.BeginInvokeOnMainThread(delegate
                {
                    var stack = Navigation.NavigationStack;
                    if (stack.Count == 0 || stack[stack.Count - 1] == null || stack[stack.Count - 1].GetType() != typeof(MainPage))
                    {
                        // different page on navigation top

                        var pageOnTop = stack[stack.Count - 1];

                        if (pageOnTop is IOnKeyDown)
                        {
                            (pageOnTop as IOnKeyDown).OnTextSent(text);
                        }

                        return;
                    }
            });
        }

        private Dictionary<int,string> GetAudioTracks()
        {
            var res = new Dictionary<int,string>();

            if (_mediaPlayer == null)
                return res;

            if (!_mediaPlayer.IsPlaying)
                return res;

            foreach (var desc in _mediaPlayer.AudioTrackDescription)
            {
                if (desc.Id >= 0)
                {
                    res.Add(desc.Id, desc.Name);
                }
            }

            return res;
        }

        private void ToggleAudioStream(string specificId)
        {
            _loggingService.Info($"ToggleAudioStream (id: {specificId})");

            if ((_lastToggledAudioStreamTime != DateTime.MinValue) && (DateTime.Now - _lastToggledAudioStreamTime).TotalSeconds < 3)
            {
                return;
            }

            _lastToggledAudioStreamTime = DateTime.Now;

            if (_mediaPlayer == null)
                return;

            if (_mediaPlayer.AudioTrackCount <= 1)
                return;

            var currentAudioTrack = _mediaPlayer.AudioTrack;
            if (currentAudioTrack == -1)
                return;

            var tracks = GetAudioTracks();

            if (tracks == null || tracks.Count == 0)
            {
                AppMessenger.Send(BaseViewModel.MSG_ToastMessage, AppResources.ToastNoAudioTrack, this);
                return;
            }

            var select = false;
            var selected = false;

            var firstAudioTrackId = -1;
            string firstAudioTrackName = null;

            string selectedName = null;
            int selectedId = -1;

            foreach (var desc in tracks)
            {
                if (firstAudioTrackId == -1)
                {
                    firstAudioTrackId = desc.Key;
                    firstAudioTrackName = desc.Value;
                }

                if (string.IsNullOrEmpty(specificId))
                {
                    // toggle next track
                    if (desc.Key == currentAudioTrack)
                    {
                        select = true;
                    }
                    else
                    {
                        if (select)
                        {
                            selectedName = desc.Value;
                            selectedId = desc.Key;
                            selected = true;
                            break;
                        }
                    }
                } else
                {
                    // toggle specific track
                    if (desc.Key.ToString() == specificId)
                    {
                        selectedName = desc.Value;
                        selectedId = desc.Key;
                        selected = true;
                        break;
                    }
                }
            }

            if (!selected)
            {
                selectedName = firstAudioTrackName;
                selectedId = firstAudioTrackId;
            }

            _mediaPlayer.SetAudioTrack(selectedId);

            if (string.IsNullOrEmpty(selectedName)) selectedName = $"# {selectedId}";

            AppMessenger.Send(BaseViewModel.MSG_ToastMessage, string.Format(AppResources.ToastAudioTrackSelected, selectedName), this);

            _loggingService.Info($"Selected stream: {selectedName}");
        }

        private void HandleNumKey(int number)
        {
            _loggingService.Info($"HandleNumKey {number}");

            if ((DateTime.Now - _lastNumPressedTime).TotalSeconds > 2)
            {
                _lastNumPressedTime = DateTime.MinValue;
                _numberPressed = String.Empty;
            }

            _lastNumPressedTime = DateTime.Now;
            _numberPressed += number;

            AppMessenger.Send(BaseViewModel.MSG_ToastMessage, _numberPressed, this);

            new Thread(() =>
            {
                Thread.CurrentThread.IsBackground = true;

                var numberPressedBefore = _numberPressed;

                Thread.Sleep(2000);

                if (numberPressedBefore == _numberPressed)
                {
                    Task.Run(async () =>
                    {
                        if (_numberPressed == "0")
                        {
                            switch (_viewModel.PlayingState)
                            {
                                case PlayingStateEnum.PlayingInternal:
                                    await ActionKeyLeft();
                                    break;
                                case PlayingStateEnum.PlayingInPreview:
                                    _viewModel.SelectedItem = _viewModel.PlayingChannel;
                                    ActionPlay(_viewModel.PlayingChannel);
                                    break;
                                case PlayingStateEnum.Stopped:
                                    if (_viewModel.StandingOnEnd)
                                    {
                                        await ActionFirstOrLast(true);
                                        _lastTimeHome = true;
                                    }
                                    else
                                    if (_viewModel.StandingOnStart)
                                    {
                                        await ActionFirstOrLast(false);
                                        _lastTimeHome = false;
                                    }
                                    else
                                    {
                                        await ActionFirstOrLast(_lastTimeHome);
                                        _lastTimeHome = !_lastTimeHome;
                                    }
                                    break;
                            };

                            return;
                        }

                        await _viewModel.SelectChannelByNumber(_numberPressed);

                        var item = _viewModel.SelectedItemSafe;

                        if (
                                (item != null) &&
                                (_numberPressed == item.ChannelNumber)
                           )
                        {
                            await _viewModel.Play(item);
                        }
                    });
                }

            }).Start();
        }

        public void Reset()
        {
            _loggingService.Info($"Reset");

            _viewModel.ResetConnectionCommand.Execute(null);
        }

        public PlayingStateEnum PlayingState
        {
            get
            {
                return _viewModel.PlayingState;
            }
            set
            {
                _viewModel.PlayingState = value;

                RefreshGUI();
            }
        }

        public void Resume()
        {
            _loggingService.Info($"Resume");

            if (_config.Fullscreen)
            {
                AppMessenger.Send(BaseViewModel.MSG_EnableFullScreen, this);
            }

            // workaround for black screen after resume
            var radio = IsCurrentChannelRadio();
            if (radio)
            {
                _resumedWithoutReinitializingVideo = true;
                return;
            }

            if ((PlayingState == PlayingStateEnum.PlayingInPreview ||
                 PlayingState == PlayingStateEnum.PlayingInternal) &&
                _viewModel.PlayingChannel != null)
            {
                var channel = _viewModel.PlayingChannel;
                var targetState = PlayingState;
                ActionPlay(channel, targetState);
            }
        }

        public void Refresh()
        {
            _viewModel.RefreshCommand.Execute(null);
        }

        public void RefreshWithnotification()
        {
            _viewModel.RefreshCommandWithNotification.Execute(null);
        }

        private void ShowJustPlayingNotification()
        {
            _loggingService.Debug($"ShowJustPlayingNotification");

            bool showCurrent;
            string msg;

            if (((DateTime.Now - _lastSingleClicked).TotalSeconds > 5) ||
                _viewModel.PlayingChannel == null ||
                _viewModel.PlayingChannel.NextEPGItem  == null)
            {
                showCurrent = true;
            }
            else
            {
                showCurrent = false;
            }

            if (showCurrent)
            {
                if (_viewModel.PlayingChannel != null)
                {
                    msg = $"\u25B6 {_viewModel.PlayingChannel.Name}";
                } else
                {
                    msg = $"\u25B6";
                }

                if (_viewModel.PlayingChannel != null &&
                _viewModel.PlayingChannel.CurrentEPGItem != null &&
                _viewModel.PlayingChannel.CurrentEPGItem.Start < DateTime.Now &&
                _viewModel.PlayingChannel.CurrentEPGItem.Finish > DateTime.Now &&
                !string.IsNullOrEmpty(_viewModel.PlayingChannel.CurrentEPGItem.Title))
                {
                    msg += $" - {_viewModel.PlayingChannel.CurrentEPGItem.Title}";
                }

                _lastSingleClicked = DateTime.Now;
            }
            else
            {
                if (_viewModel.PlayingChannel != null &&
                     _viewModel.PlayingChannel.NextEPGItem != null &&
                    !string.IsNullOrEmpty(_viewModel.PlayingChannel.NextEPGItem.Title))
                {
                    msg = $"-> {_viewModel.PlayingChannel.NextEPGItem.Start.ToString("HH:mm")} - {_viewModel.PlayingChannel.NextEPGItem.Title}";
                }
                else
                {
                    msg = $"\u25B6  {_viewModel.Title}";
                }

                _lastSingleClicked = DateTime.MinValue;
            }

            _loggingService.Info($"Test: {msg}");
            AppMessenger.Send(BaseViewModel.MSG_ToastMessage, msg, this);
        }

        private MediaPlayer CreateMediaPlayer()
        {
            var player = new MediaPlayer(_libVLC) { EnableHardwareDecoding = true };
            player.Opening += _mediaPlayer_Opening;
            player.Buffering += _mediaPlayer_Buffering;
            player.Playing += _mediaPlayer_Playing;
            return player;
        }

        private void DetachAndRemoveVideoView(LibVLCSharp.MAUI.VideoView view)
        {
            if (view == null)
                return;

            try
            {
                view.MediaPlayer = null;
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "Error detaching MediaPlayer from VideoView");
            }

            try
            {
                VideoStackLayout.Children.Remove(view);
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "Error removing VideoView from layout");
            }

            try
            {
                view.Handler?.DisconnectHandler();
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "Error disconnecting VideoView handler");
            }
        }

        private LibVLCSharp.MAUI.VideoView CreateFreshVideoView()
        {
            var newView = new LibVLCSharp.MAUI.VideoView
            {
                IsVisible = true,
                HorizontalOptions = LayoutOptions.Fill,
                VerticalOptions = LayoutOptions.Fill,
                InputTransparent = true,
                Margin = new Thickness(0)
            };

            VideoStackLayout.Children.Insert(0, newView);
            videoView = newView;
            return newView;
        }

        private void StopPlayerSafe(MediaPlayer player)
        {
            if (player == null)
                return;

            try
            {
                player.Stop();
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "Error stopping MediaPlayer");
            }
        }

        private void DisposePlayerAndMedia(MediaPlayer player, Media media)
        {
            if (player != null)
            {
                player.Opening -= _mediaPlayer_Opening;
                player.Buffering -= _mediaPlayer_Buffering;
                player.Playing -= _mediaPlayer_Playing;
                try
                {
                    player.Dispose();
                }
                catch (Exception ex)
                {
                    _loggingService.Error(ex, "Error disposing MediaPlayer");
                }
            }

            try
            {
                media?.Dispose();
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "Error disposing Media");
            }
        }

#if ANDROID
        private sealed class SurfaceReadyCallback : Java.Lang.Object, Android.Views.ISurfaceHolderCallback
        {
            private readonly TaskCompletionSource<bool> _tcs;

            public SurfaceReadyCallback(TaskCompletionSource<bool> tcs)
            {
                _tcs = tcs;
            }

            public void SurfaceChanged(Android.Views.ISurfaceHolder holder, Android.Graphics.Format format, int width, int height)
            {
                if (width > 0 && height > 0 && holder?.Surface?.IsValid == true)
                {
                    _tcs.TrySetResult(true);
                }
            }

            public void SurfaceCreated(Android.Views.ISurfaceHolder holder)
            {
                if (holder?.Surface?.IsValid == true)
                {
                    var frame = holder.SurfaceFrame;
                    if (frame != null && frame.Width() > 0 && frame.Height() > 0)
                    {
                        _tcs.TrySetResult(true);
                    }
                }
            }

            public void SurfaceDestroyed(Android.Views.ISurfaceHolder holder)
            {
            }
        }
#endif

        private async Task WaitForVideoSurfaceReadyAsync(LibVLCSharp.MAUI.VideoView view, CancellationToken cancellationToken)
        {
            if (view == null)
                return;

#if ANDROID
            Android.Views.SurfaceView surfaceView = null;
            var waitStart = DateTime.UtcNow;

            while (surfaceView == null && !cancellationToken.IsCancellationRequested && (DateTime.UtcNow - waitStart).TotalMilliseconds < 1000)
            {
                surfaceView = await MainThread.InvokeOnMainThreadAsync(() => view.Handler?.PlatformView as Android.Views.SurfaceView);
                if (surfaceView == null)
                {
                    await Task.Delay(16, cancellationToken);
                }
            }

            if (surfaceView == null || cancellationToken.IsCancellationRequested)
                return;

            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var callback = new SurfaceReadyCallback(tcs);
            Android.Views.ISurfaceHolder holder = null;

            var alreadyReady = await MainThread.InvokeOnMainThreadAsync(() =>
            {
                holder = surfaceView.Holder;
                if (holder == null)
                    return false;

                if (holder.Surface?.IsValid == true && surfaceView.Width > 0 && surfaceView.Height > 0)
                    return true;

                holder.AddCallback(callback);
                return false;
            });

            if (alreadyReady)
                return;

            try
            {
                using (cancellationToken.Register(() => tcs.TrySetCanceled()))
                {
                    var timeoutTask = Task.Delay(1500, cancellationToken);
                    await Task.WhenAny(tcs.Task, timeoutTask);
                }
            }
            finally
            {
                if (holder != null)
                {
                    await MainThread.InvokeOnMainThreadAsync(() =>
                    {
                        try
                        {
                            holder.RemoveCallback(callback);
                        }
                        catch (Exception ex)
                        {
                            _loggingService.Error(ex, "Error removing SurfaceHolder callback");
                        }
                    });
                }
            }
#elif WINDOWS
            if (view == null)
                return;

            Microsoft.UI.Xaml.FrameworkElement platformView = null;
            var waitStart = DateTime.UtcNow;

            while (platformView == null && !cancellationToken.IsCancellationRequested && (DateTime.UtcNow - waitStart).TotalMilliseconds < 1000)
            {
                platformView = await MainThread.InvokeOnMainThreadAsync(() => view.Handler?.PlatformView as Microsoft.UI.Xaml.FrameworkElement);
                if (platformView == null)
                {
                    await Task.Delay(16, cancellationToken);
                }
            }

            if (platformView == null || cancellationToken.IsCancellationRequested)
                return;

            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            void CheckReady()
            {
                if (platformView.IsLoaded && platformView.ActualWidth > 0 && platformView.ActualHeight > 0)
                {
                    tcs.TrySetResult(true);
                }
            }

            void OnLoaded(object s, Microsoft.UI.Xaml.RoutedEventArgs e) => CheckReady();
            void OnSizeChanged(object s, Microsoft.UI.Xaml.SizeChangedEventArgs e) => CheckReady();

            var alreadyReady = await MainThread.InvokeOnMainThreadAsync(() =>
            {
                if (platformView.IsLoaded && platformView.ActualWidth > 0 && platformView.ActualHeight > 0)
                    return true;

                platformView.Loaded += OnLoaded;
                platformView.SizeChanged += OnSizeChanged;
                return false;
            });

            if (alreadyReady)
                return;

            try
            {
                using (cancellationToken.Register(() => tcs.TrySetCanceled()))
                {
                    var timeoutTask = Task.Delay(1500, cancellationToken);
                    await Task.WhenAny(tcs.Task, timeoutTask);
                }
            }
            finally
            {
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    try
                    {
                        platformView.Loaded -= OnLoaded;
                        platformView.SizeChanged -= OnSizeChanged;
                    }
                    catch (Exception ex)
                    {
                        _loggingService.Error(ex, "Error detaching WinUI VideoView readiness handlers");
                    }
                });
            }
#else
            await Task.Delay(50, cancellationToken);
#endif
        }

        private void CancelStreamUnavailableTimeout()
        {
            var cts = _streamUnavailableCts;
            _streamUnavailableCts = null;

            if (cts != null)
            {
                try
                {
                    cts.Cancel();
                    cts.Dispose();
                }
                catch { }
            }
        }

        private void StartStreamUnavailableTimeout(long sessionId)
        {
            if (_hasStreamBeenAvailable || _streamUnavailableCts != null)
                return;

            var cts = new CancellationTokenSource();
            _streamUnavailableCts = cts;
            var token = cts.Token;

            Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(5000, token);

                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        if (token.IsCancellationRequested ||
                            sessionId != Interlocked.Read(ref _playSessionId) ||
                            PlayingState == PlayingStateEnum.Stopped ||
                            _isStartingPlayback ||
                            _hasStreamBeenAvailable)
                        {
                            return;
                        }

                        var currentPlayer = _mediaPlayer;
                        if (currentPlayer == null || !currentPlayer.IsPlaying)
                        {
                            CancelStreamUnavailableTimeout();
                            AppMessenger.Send(BaseViewModel.MSG_ToastMessage, AppResources.ToastNoStreamAvailable, this);
                            ActionStop(true);
                        }
                    });
                }
                catch (OperationCanceledException)
                {
                    // Stream recovered or playback stopped/changed.
                }
                catch (Exception ex)
                {
                    _loggingService.Error(ex, "Stream unavailable timeout error");
                }
            }, token);
        }

        private CancellationToken ResetPlaybackCts()
        {
            _hasStreamBeenAvailable = false;
            CancelStreamUnavailableTimeout();

            var oldCts = _playbackCts;
            var newCts = new CancellationTokenSource();
            _playbackCts = newCts;

            if (oldCts != null)
            {
                try
                {
                    oldCts.Cancel();
                    oldCts.Dispose();
                }
                catch { }
            }

            return newCts.Token;
        }

        public void ActionPlay(ChannelItem channel)
        {
            ActionPlay(channel, PlayingStateEnum.PlayingInternal);
        }

        private void ActionPlay(ChannelItem channel, PlayingStateEnum targetState)
        {
            if (channel == null)
                return;

            var channelName = channel == null ? String.Empty : channel.Name;
            _loggingService.Info($"ActionPlay: {channelName}");

            try
            {
                if (_config.InternalPlayer)
                {
                    if (_lastPlayedChannels[1] != channel)
                    {
                        _lastPlayedChannels[0] = _lastPlayedChannels[1];
                        _lastPlayedChannels[1] = channel;
                    }

                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        try
                        {
                            if (targetState == PlayingStateEnum.PlayingInternal &&
                                PlayingState == PlayingStateEnum.PlayingInPreview &&
                                _viewModel.PlayingChannel == channel &&
                                _mediaPlayer != null &&
                                videoView != null)
                            {
                                PlayingState = PlayingStateEnum.PlayingInternal;
                                return;
                            }

                            var ct = ResetPlaybackCts();
                            var sessionId = Interlocked.Increment(ref _playSessionId);
                            _isStartingPlayback = true;

                            var oldPlayer = _mediaPlayer;
                            var oldMedia = _media;
                            var oldView = videoView;

                            _mediaPlayer = null;
                            _media = null;
                            videoView = null;

                            var isRadio = !string.IsNullOrEmpty(channel.Type)
                                && string.Equals(channel.Type, "radio", StringComparison.OrdinalIgnoreCase);

                            _viewModel.PlayingChannel = channel;
                            _viewModel.PlayingState = targetState;
                            ApplyGUI();

                            if (oldView != null)
                            {
                                oldView.IsVisible = false;
                            }

                            if (_config.PlayOnBackground)
                            {
                                AppMessenger.Send(BaseViewModel.MSG_PlayInternalNotification, channel, this);
                            }

                            Task.Run(async () =>
                            {
                                try
                                {
                                    // 1. Stop previous player while its view/AWindow is still valid.
                                    if (oldPlayer != null)
                                    {
                                        lock (_mediaPlayerLock)
                                        {
                                            StopPlayerSafe(oldPlayer);
                                        }
                                    }

                                    // 2. Detach and disconnect old VideoView on main thread.
                                    if (oldView != null)
                                    {
                                        await MainThread.InvokeOnMainThreadAsync(() => DetachAndRemoveVideoView(oldView));
                                    }

                                    // 3. Dispose old player and media so hardware codecs are fully released.
                                    if (oldPlayer != null || oldMedia != null)
                                    {
                                        lock (_mediaPlayerLock)
                                        {
                                            DisposePlayerAndMedia(oldPlayer, oldMedia);
                                        }
                                    }

                                    if (ct.IsCancellationRequested || sessionId != Interlocked.Read(ref _playSessionId))
                                        return;

                                    // 4. Create new player and media, attach to a fresh VideoView.
                                    var newPlayer = CreateMediaPlayer();
                                    var newMedia = new Media(_libVLC, channel.Url, FromType.FromLocation);
                                    LibVLCSharp.MAUI.VideoView newView = null;

                                    await MainThread.InvokeOnMainThreadAsync(() =>
                                    {
                                        if (ct.IsCancellationRequested || sessionId != Interlocked.Read(ref _playSessionId))
                                        {
                                            DisposePlayerAndMedia(newPlayer, newMedia);
                                            return;
                                        }

                                        _mediaPlayer = newPlayer;
                                        _media = newMedia;

                                        if (isRadio)
                                        {
                                            VideoLoadingIndicator.IsRunning = false;
                                            VideoLoadingIndicator.IsVisible = false;
                                            NoVideoTitleLabel.IsVisible = true;
                                            NoVideoStackLayout.IsVisible = true;
                                            UpdateNoVideoAnimation(true);
                                            VideoStackLayout.IsVisible = false;
                                        }
                                        else
                                        {
                                            // Show the channel placeholder while VLC opens
                                            // and waits for its first video track/frame.
                                            NoVideoTitleLabel.IsVisible = true;
                                            NoVideoStackLayout.IsVisible = true;
                                            VideoLoadingIndicator.IsVisible = true;
                                            VideoLoadingIndicator.IsRunning = true;
                                            UpdateNoVideoAnimation(false);
                                            VideoStackLayout.IsVisible = true;

                                            newView = CreateFreshVideoView();
                                            newView.IsVisible = true;
                                            newView.MediaPlayer = newPlayer;
                                        }
                                    });

                                    if (ct.IsCancellationRequested || sessionId != Interlocked.Read(ref _playSessionId))
                                        return;

                                    // 5. Wait for Android SurfaceView surface to be valid and sized before Play().
                                    if (!isRadio && newView != null)
                                    {
                                        await WaitForVideoSurfaceReadyAsync(newView, ct);
                                    }

                                    if (ct.IsCancellationRequested || sessionId != Interlocked.Read(ref _playSessionId))
                                        return;

                                    // 6. Start playback on background thread.
                                    lock (_mediaPlayerLock)
                                    {
                                        if (!ct.IsCancellationRequested &&
                                            sessionId == Interlocked.Read(ref _playSessionId) &&
                                            _media == newMedia &&
                                            _mediaPlayer == newPlayer)
                                        {
                                            newPlayer.Play(newMedia);
                                        }
                                    }

                                    await Task.Delay(500, ct);
                                    if (!ct.IsCancellationRequested && sessionId == Interlocked.Read(ref _playSessionId))
                                    {
                                        ShowJustPlayingNotification();
                                    }
                                }
                                catch (OperationCanceledException)
                                {
                                    // Superseded by a newer play/stop request.
                                }
                                catch (Exception ex)
                                {
                                    _loggingService.Error(ex, "PlayStream async error");
                                }
                                finally
                                {
                                    if (sessionId == Interlocked.Read(ref _playSessionId))
                                    {
                                        _isStartingPlayback = false;
                                    }
                                }
                            });
                        }
                        catch (Exception ex)
                        {
                            _loggingService.Error(ex, "PlayStream general error");
                            //AppMessenger.Send(BaseViewModel.MSG_ToastMessage, $"Chyba: {ex.Message}", this);
                        }
                    });
                }
                else
                {
                    AppMessenger.Send(BaseViewModel.MSG_UriMessage, channel.Url, this);
                }
            } catch (Exception ex)
            {
                _loggingService.Error(ex, "PlayStream general error");
                //AppMessenger.Send(BaseViewModel.MSG_ToastMessage, $"Chyba: {ex.Message}", this);
            }
        }

        public void ActionTap(int count)
        {
            _loggingService.Info($"ActionTap: {count}");

            try
            {
                if (count == 1)
                {
                    if (PlayingState == PlayingStateEnum.PlayingInternal || PlayingState == PlayingStateEnum.PlayingInPreview)
                    {
                        ShowJustPlayingNotification();
                    }

                    if (PlayingState == PlayingStateEnum.PlayingInternal || PlayingState == PlayingStateEnum.PlayingInPreview)
                    {
                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            CloseVideoImage.IsVisible = MinimizeVideoImage.IsVisible = PlayingState == PlayingStateEnum.PlayingInternal;
                            ClosePreviewVideoImage.IsVisible = MaximizePreviewVideoImage.IsVisible = PlayingState == PlayingStateEnum.PlayingInPreview;
                            VideoMenuImage.IsVisible = PlayingState == PlayingStateEnum.PlayingInternal || PlayingState == PlayingStateEnum.PlayingInPreview;
                            VideoFavoriteImage.IsVisible = PlayingState == PlayingStateEnum.PlayingInternal || PlayingState == PlayingStateEnum.PlayingInPreview;
                        });

                        Task.Run(async () =>
                        {
                            await Task.Delay(5000);

                            MainThread.BeginInvokeOnMainThread(() =>
                            {
                                CloseVideoImage.IsVisible = false;
                                ClosePreviewVideoImage.IsVisible = false;
                                MaximizePreviewVideoImage.IsVisible = false;
                                MinimizeVideoImage.IsVisible = false;
                                VideoMenuImage.IsVisible = false;
                                VideoFavoriteImage.IsVisible = false;
                            });
                        });
                    }
                }

                if (count == 2)
                {
                    if (PlayingState == PlayingStateEnum.PlayingInPreview)
                    {
                        PlayingState = PlayingStateEnum.PlayingInternal;

                        if  (_viewModel.SelectedItem.Id != _viewModel.PlayingChannel.Id)
                        {
                            _viewModel.SelectedItem = _viewModel.PlayingChannel;
                        }
                    }
                    else
                    if (PlayingState == PlayingStateEnum.PlayingInternal)
                    {
                        PlayingState = PlayingStateEnum.PlayingInPreview;
                    }
                }
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "ActionTap general error");
                //AppMessenger.Send(BaseViewModel.MSG_ToastMessage, $"Chyba: {ex.Message}", this);
            }
        }

        public void ActionStop(bool force)
        {
            _loggingService.Info($"ActionStop: {force}");

            try
            {
                if (_config.InternalPlayer)
                {
                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        try
                        {

                            if (_media == null || _mediaPlayer == null)
                            {
                                if (force && _isStartingPlayback)
                                {
                                    ResetPlaybackCts();
                                    Interlocked.Increment(ref _playSessionId);
                                    _isStartingPlayback = false;
                                    var pendingView = videoView;
                                    videoView = null;
                                    if (pendingView != null)
                                    {
                                        DetachAndRemoveVideoView(pendingView);
                                    }
                                    _viewModel.PlayingChannel = null;
                                    _viewModel.PlayingState = PlayingStateEnum.Stopped;
                                    ApplyGUI();
                                    AppMessenger.Send(BaseViewModel.MSG_StopPlayInternalNotification, this);
                                }
                                return;
                            }

                            if (!force && (PlayingState == PlayingStateEnum.PlayingInternal))
                            {
                                PlayingState = PlayingStateEnum.PlayingInPreview;
                            }
                            else
                            if (force || (PlayingState == PlayingStateEnum.PlayingInPreview))
                            {
                                ResetPlaybackCts();
                                Interlocked.Increment(ref _playSessionId);
                                _isStartingPlayback = false;

                                var playerToStop = _mediaPlayer;
                                var mediaToDispose = _media;
                                var viewToDetach = videoView;
                                _mediaPlayer = null;
                                _media = null;
                                videoView = null;

                                if (viewToDetach != null)
                                {
                                    viewToDetach.IsVisible = false;
                                }
                                _viewModel.PlayingChannel = null;
                                _viewModel.PlayingState = PlayingStateEnum.Stopped;
                                ApplyGUI();

                                AppMessenger.Send(BaseViewModel.MSG_StopPlayInternalNotification, this);

                                Task.Run(async () =>
                                {
                                    lock (_mediaPlayerLock)
                                    {
                                        StopPlayerSafe(playerToStop);
                                    }

                                    if (viewToDetach != null)
                                    {
                                        await MainThread.InvokeOnMainThreadAsync(() => DetachAndRemoveVideoView(viewToDetach));
                                    }

                                    lock (_mediaPlayerLock)
                                    {
                                        DisposePlayerAndMedia(playerToStop, mediaToDispose);
                                    }
                                });
                            }
                        }
                        catch (Exception ex)
                        {
                            _loggingService.Error(ex, "ActionStop general error");
                            //AppMessenger.Send(BaseViewModel.MSG_ToastMessage, $"Chyba: {ex.Message}", this);
                        }
                    });
                }
                else
                {
                    PlayingState = PlayingStateEnum.Stopped;
                }
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "ActionStop general error");
                //AppMessenger.Send(BaseViewModel.MSG_ToastMessage, $"Chyba: {ex.Message}", this);
            }
        }

        private async Task ActionKeyOK(bool longPress)
        {
            _loggingService.Info($"ActionKeyOK (LongPress: {longPress})");

            try
            {
                if (PlayingState == PlayingStateEnum.PlayingInternal)
                {
                    if (longPress)
                    {
                        // this event is called immediately after Navigation.PopAsync();
                        if (_lastActionOkMenuPopupTime != DateTime.MinValue && ((DateTime.Now - _lastActionOkMenuPopupTime).TotalSeconds < 2))
                        {
                            // ignoring this event
                            return;
                        }

                        _lastActionOkMenuPopupTime = DateTime.Now;

                        MainThread.BeginInvokeOnMainThread(async () =>
                        {
                            await _viewModel.ShowPopupMenu();
                        });
                    }
                    else
                    {
                        ShowJustPlayingNotification();
                    }
                    return;
                }

                if (_viewModel.SelectedPart == SelectedPartEnum.ChannelsList ||
                    _viewModel.SelectedPart == SelectedPartEnum.EPGDetail)
                {
                    ActionPlay(_viewModel.SelectedItemSafe);
                    return;
                }

                if (_viewModel.SelectedPart == SelectedPartEnum.ToolBar)
                {
                    ActionStop(true);

                    if (_viewModel.SelectedToolbarItemName == "ToolbarItemSettings")
                    {
                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            ToolbarItemSettings_Clicked(this, null);
                            _viewModel.SelectedToolbarItemName = null;
                            _viewModel.SelectedPart = SelectedPartEnum.ChannelsList;
                        });
                    }
                    else if (_viewModel.SelectedToolbarItemName == "ToolbarItemInfo")
                    {
                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            Detail_Clicked(this, null);
                            _viewModel.SelectedToolbarItemName = null;
                            _viewModel.SelectedPart = SelectedPartEnum.ChannelsList;
                        });
                    }
                    else if (_viewModel.SelectedToolbarItemName == "ToolbarItemQuality")
                    {
                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            ToolbarItemQuality_Clicked(this, null);
                            _viewModel.SelectedToolbarItemName = null;
                            _viewModel.SelectedPart = SelectedPartEnum.ChannelsList;
                        });
                    }
                    else if (_viewModel.SelectedToolbarItemName == "ToolbarItemFilter")
                    {
                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            ToolbarItemFilter_Clicked(this, null);
                            _viewModel.SelectedToolbarItemName = null;
                            _viewModel.SelectedPart = SelectedPartEnum.ChannelsList;
                        });
                    }
                    else if (_viewModel.SelectedToolbarItemName == "ToolbarItemHelp")
                    {
                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            ToolbarItemHelp_Clicked(this, null);
                            _viewModel.SelectedToolbarItemName = null;
                            _viewModel.SelectedPart = SelectedPartEnum.ChannelsList;
                        });
                    }
                    else if (_viewModel.SelectedToolbarItemName == "ToolbarItemAbout")
                    {
                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            AppIcon_Clicked(this, null);
                            _viewModel.SelectedToolbarItemName = null;
                            _viewModel.SelectedPart = SelectedPartEnum.ChannelsList;
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "ActionKeyOK general error");
                //AppMessenger.Send(BaseViewModel.MSG_ToastMessage, $"Chyba: {ex.Message}", this);
            }
        }

        private async Task ActionKeyLeft()
        {
            _loggingService.Info($"ActionKeyLeft");

            try
            {
                if (PlayingState == PlayingStateEnum.PlayingInternal)
                {
                    _lastSingleClicked = DateTime.MinValue;

                    // play last channel?
                    if (_lastPlayedChannels != null &&
                        _lastPlayedChannels[0] != _viewModel.SelectedItemSafe)
                    {
                        _viewModel.SelectedItemSafe = _lastPlayedChannels[0];
                        await _viewModel.PlaySelectedChannel();
                    }
                    else
                    if (!_viewModel.StandingOnStart)
                    {

                        await _viewModel.SelectPreviousChannel();
                        await _viewModel.PlaySelectedChannel();
                    }
                }
                else
                {
                    if (_viewModel.SelectedPart == SelectedPartEnum.ChannelsList)
                    {
                        _viewModel.SelectedPart = SelectedPartEnum.ToolBar;
                        _viewModel.SelectedToolbarItemName = "ToolbarItemSettings";
                        _viewModel.NotifyToolBarChange();
                    }
                    else if (_viewModel.SelectedPart == SelectedPartEnum.EPGDetail)
                    {
                        await ScrollViewChannelEPGDescription.ScrollToAsync(0, 0, false);
                        _viewModel.SelectedPart = SelectedPartEnum.ChannelsList;
                    }
                    else if (_viewModel.SelectedPart == SelectedPartEnum.ToolBar)
                    {
                        SelecPreviousToolBarItem();
                    }
                }
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "ActionKeyLeft general error");
                //AppMessenger.Send(BaseViewModel.MSG_ToastMessage, $"Chyba: {ex.Message}", this);
            }
        }

        private async Task ActionKeyRight()
        {
            _loggingService.Info($"ActionKeyRight");

            try
            {
                if (PlayingState == PlayingStateEnum.PlayingInternal)
                {
                    if (!_viewModel.StandingOnEnd)
                    {
                        _lastSingleClicked = DateTime.MinValue;
                        await _viewModel.SelectNextChannel();
                        await _viewModel.PlaySelectedChannel();
                    }
                }
                else
                {
                    if (_viewModel.SelectedPart == SelectedPartEnum.ChannelsList)
                    {
                        if (_viewModel.IsPortrait || _viewModel.Channels.Count == 0 || String.IsNullOrEmpty(_viewModel.SelectedChannelEPGDescription))
                        {
                            // no EPG detail on right
                            _viewModel.SelectedPart = SelectedPartEnum.ToolBar;
                            _viewModel.SelectedToolbarItemName = "ToolbarItemHelp";
                            _viewModel.NotifyToolBarChange();
                        }
                        else
                        {
                            // EPG detail on right
                            _viewModel.SelectedPart = SelectedPartEnum.EPGDetail;
                        }
                    }
                    else if (_viewModel.SelectedPart == SelectedPartEnum.ToolBar)
                    {
                        SelectNextToolBarItem(true);
                    }
                    else if (_viewModel.SelectedPart == SelectedPartEnum.EPGDetail)
                    {
                        _viewModel.SelectedPart = SelectedPartEnum.ToolBar;
                        _viewModel.SelectedToolbarItemName = "ToolbarItemHelp";
                        _viewModel.NotifyToolBarChange();
                    }
                }
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "ActionKeyRight general error");
                //AppMessenger.Send(BaseViewModel.MSG_ToastMessage, $"Chyba: {ex.Message}", this);
            }
        }

        private async Task ActionFirstOrLast(bool first)
        {
            _loggingService.Info($"ActionFirstOrLast");

            try
            {
                if (PlayingState != PlayingStateEnum.PlayingInternal)
                {
                    if (_viewModel.SelectedPart == SelectedPartEnum.ChannelsList)
                    {
                        await _viewModel.SelectFirstOrLastChannel(first);
                    }
                }
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "ActionFirstOrLast general error");
                //AppMessenger.Send(BaseViewModel.MSG_ToastMessage, $"Chyba: {ex.Message}", this);
            }
        }

        private async Task ActionKeyDown(int step)
        {
            _loggingService.Info($"ActionKeyDown");

            try
            {
                if (PlayingState == PlayingStateEnum.PlayingInternal)
                {
                    if (!_viewModel.StandingOnEnd)
                    {
                        _lastSingleClicked = DateTime.MinValue;
                        await _viewModel.SelectNextChannel(step);
                        await _viewModel.PlaySelectedChannel();
                    }
                }
                else
                {
                    if (_viewModel.SelectedPart == SelectedPartEnum.ChannelsList)
                    {
                        await _viewModel.SelectNextChannel(step);
                    }
                    else if (_viewModel.SelectedPart == SelectedPartEnum.EPGDetail)
                    {
                        await ScrollViewChannelEPGDescription.ScrollToAsync(ScrollViewChannelEPGDescription.ScrollX, ScrollViewChannelEPGDescription.ScrollY + 10 + (int)_config.AppFontSize, false);
                    }
                    else if (_viewModel.SelectedPart == SelectedPartEnum.ToolBar)
                    {
                        _viewModel.SelectedPart = SelectedPartEnum.ChannelsList;
                        _viewModel.SelectedToolbarItemName = null;
                        _viewModel.NotifyToolBarChange();
                    }
                }
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "ActionKeyDown general error");
                //AppMessenger.Send(BaseViewModel.MSG_ToastMessage, $"Chyba: {ex.Message}", this);
            }
        }

        private async Task ActionKeyUp(int step)
        {
            _loggingService.Info($"ActionKeyUp");

            try
            {
                if (PlayingState == PlayingStateEnum.PlayingInternal)
                {
                    if (!_viewModel.StandingOnStart)
                    {
                        _lastSingleClicked = DateTime.MinValue;
                        await _viewModel.SelectPreviousChannel(step);
                        await _viewModel.PlaySelectedChannel();
                    }
                }
                else
                {
                    if (_viewModel.SelectedPart == SelectedPartEnum.ChannelsList)
                    {
                        await _viewModel.SelectPreviousChannel(step);
                    }
                    else if (_viewModel.SelectedPart == SelectedPartEnum.EPGDetail)
                    {
                        await ScrollViewChannelEPGDescription.ScrollToAsync(ScrollViewChannelEPGDescription.ScrollX, ScrollViewChannelEPGDescription.ScrollY - (10 + (int)_config.AppFontSize), false);
                    }
                    else if (_viewModel.SelectedPart == SelectedPartEnum.ToolBar)
                    {
                        SelectNextToolBarItem(false);
                    }
                }
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "ActionKeyUp general error");
                //AppMessenger.Send(BaseViewModel.MSG_ToastMessage, $"Chyba: {ex.Message}", this);
            }
        }

        private void SelecPreviousToolBarItem()
        {
            _loggingService.Info($"SelecPreviousToolBarItem");

            if (_viewModel.SelectedToolbarItemName == null)
            {
                _viewModel.SelectedToolbarItemName = "ToolbarItemSettings";
            }
            else
            if (_viewModel.SelectedToolbarItemName == "ToolbarItemSettings")
            {
                _viewModel.SelectedToolbarItemName = "ToolbarItemInfo";
            }
            else
            if (_viewModel.SelectedToolbarItemName == "ToolbarItemInfo")
            {
                if (_viewModel.QualityFilterEnabled)
                {
                    _viewModel.SelectedToolbarItemName = "ToolbarItemQuality";
                } else
                {
                    _viewModel.SelectedToolbarItemName = "ToolbarItemFilter";
                }
            }
            else
            if (_viewModel.SelectedToolbarItemName == "ToolbarItemQuality")
            {
                _viewModel.SelectedToolbarItemName = "ToolbarItemFilter";
            } else
            if (_viewModel.SelectedToolbarItemName == "ToolbarItemFilter")
            {
                _viewModel.SelectedToolbarItemName = "ToolbarItemHelp";
            }
            else
            if (_viewModel.SelectedToolbarItemName == "ToolbarItemHelp")
            {
                _viewModel.SelectedToolbarItemName = "ToolbarItemAbout";
            }
            else
            if (_viewModel.SelectedToolbarItemName == "ToolbarItemAbout")
            {
                _viewModel.SelectedPart = SelectedPartEnum.ChannelsList;
                _viewModel.SelectedToolbarItemName = null;
            }

            _viewModel.NotifyToolBarChange();
        }

        private void SelectNextToolBarItem(bool canExitToolBar)
        {
            _loggingService.Info($"SelectNextToolBarItem");

            if (_viewModel.SelectedToolbarItemName == null)
            {
                _viewModel.SelectedToolbarItemName = "ToolbarItemSettings";
            } else
            if (_viewModel.SelectedToolbarItemName == "ToolbarItemSettings")
            {
                if (canExitToolBar)
                {
                    _viewModel.SelectedPart = SelectedPartEnum.ChannelsList;
                    _viewModel.SelectedToolbarItemName = null;
                } else
                {
                    _viewModel.SelectedToolbarItemName = "ToolbarItemAbout";
                }
            } else
            if (_viewModel.SelectedToolbarItemName == "ToolbarItemAbout")
            {
                _viewModel.SelectedToolbarItemName = "ToolbarItemHelp";
            } else
            if (_viewModel.SelectedToolbarItemName == "ToolbarItemHelp")
            {
                _viewModel.SelectedToolbarItemName = "ToolbarItemFilter";
            }
            else
            if (_viewModel.SelectedToolbarItemName == "ToolbarItemFilter")
            {
                if (_viewModel.QualityFilterEnabled)
                {
                    _viewModel.SelectedToolbarItemName = "ToolbarItemQuality";
                } else
                {
                    _viewModel.SelectedToolbarItemName = "ToolbarItemInfo";
                }
            } else
            if (_viewModel.SelectedToolbarItemName == "ToolbarItemQuality")
            {
                _viewModel.SelectedToolbarItemName = "ToolbarItemInfo";
            } else
            if (_viewModel.SelectedToolbarItemName == "ToolbarItemInfo")
            {
                _viewModel.SelectedToolbarItemName = "ToolbarItemSettings";
            }

            _viewModel.NotifyToolBarChange();
        }

        private bool IsPageOnTop(Type type)
        {
            var stack = Navigation.NavigationStack;
            var typeOfPageOnTop = stack[stack.Count - 1].GetType();

            if (typeOfPageOnTop == type)
                return true;

            return false;
        }

        private async void AppIcon_Clicked(object sender, EventArgs e)
        {
            _loggingService.Info($"AppIcon_Clicked");

            if (IsPageOnTop(typeof(AboutPage)))
                return;

            var aboutPage = new AboutPage(_loggingService, _config, _dialogService);
            await Navigation.PushAsync(aboutPage);
        }

        private async void ToolbarItemHelp_Clicked(object sender, EventArgs e)
        {
            _loggingService.Info($"ToolbarItemHelp_Clicked");

            if (IsPageOnTop(typeof(HelpPage)))
                return;

            var helpPage = new HelpPage(_loggingService, _config, _dialogService, _viewModel.TVService);
            await Navigation.PushAsync(helpPage);
        }

        private async void ToolbarItemFilter_Clicked(object sender, EventArgs e)
        {
            _loggingService.Info($"ToolbarItemFilter_Clicked");

            if (IsPageOnTop(typeof(FilterPage)))
                return;

            _filterPage = new FilterPage(_loggingService, _config, _viewModel.TVService);
            _filterPage.Disappearing += delegate
            {
                _viewModel.RefreshCommandWithNotification.Execute(null);
            };

            await Navigation.PushAsync(_filterPage);
        }

        private async void ToolbarItemSettings_Clicked(object sender, EventArgs e)
        {
            _loggingService.Info($"ToolbarItemSettings_Clicked");

            if (IsPageOnTop(typeof(SettingsPage)))
                return;

            if (_settingsPage == null)
            {
                _settingsPage = new SettingsPage(_loggingService, _config, _dialogService, _viewModel.TVService);
                _settingsPage.FillAutoPlayChannels(_viewModel.AllNotFilteredChannels);
                _settingsPage.AppVersion = AppVersion;

                _settingsPage.Disappearing += delegate
                {
                    _viewModel.ResetConnectionCommand.Execute(null);
                    _viewModel.RefreshCommandWithNotification.Execute(null);

                    RestartRemoteAccessService();
                };
            }

            await Navigation.PushAsync(_settingsPage);
        }

        private void RestartRemoteAccessService()
        {
            if (_config.AllowRemoteAccessService)
            {
                if (_remoteAccessService.IsBusy)
                {
                    if (_remoteAccessService.ParamsChanged(_config.RemoteAccessServiceIP, _config.RemoteAccessServicePort, _config.RemoteAccessServiceSecurityKey))
                    {
                        _remoteAccessService.StopListening();
                        _remoteAccessService.SetConnection(_config.RemoteAccessServiceIP, _config.RemoteAccessServicePort, _config.RemoteAccessServiceSecurityKey);
                        _remoteAccessService.StartListening(OnMessageReceived, BaseViewModel.DeviceFriendlyName);
                    }
                }
                else
                {
                    _remoteAccessService.SetConnection(_config.RemoteAccessServiceIP, _config.RemoteAccessServicePort, _config.RemoteAccessServiceSecurityKey);
                    _remoteAccessService.StartListening(OnMessageReceived, BaseViewModel.DeviceFriendlyName);
                }
            }
            else
            {
                _remoteAccessService.StopListening();
            }
        }

        private async void ToolbarItemQuality_Clicked(object sender, EventArgs e)
        {
            _loggingService.Info($"ToolbarItemQuality_Clicked");

            if (IsPageOnTop(typeof(QualitiesPage)))
                return;

            var qualitiesPage = new QualitiesPage(_loggingService, _config, _viewModel.TVService);

            qualitiesPage.Disappearing += delegate
            {
                _viewModel.RefreshCommandWithNotification.Execute(null);
            };

            await Navigation.PushAsync(qualitiesPage);
        }

        private async void Detail_Clicked(object sender, EventArgs e)
        {
           _loggingService.Info($"Detail_Clicked");

            // this event is called immediately after Navigation.PopAsync();
            if (_lastDetailclickedTime != DateTime.MinValue && ((DateTime.Now - _lastDetailclickedTime).TotalSeconds < 1))
            {
                // ignoring this event
                return;
            }

            _lastDetailclickedTime = DateTime.Now;

            if (PlayingState == PlayingStateEnum.PlayingInternal)
            {
                ShowJustPlayingNotification();
            }
            else
            {
                await _viewModel.ShowPopupMenu(_viewModel.SelectedItemSafe);
            }
        }

        private void ActionBack(bool longPress)
        {
            _loggingService.Info($"OnBackButtonPressed");

            if (PlayingState == PlayingStateEnum.PlayingInternal || PlayingState == PlayingStateEnum.PlayingInPreview)
            {
                if (PlayingState == PlayingStateEnum.PlayingInternal && !longPress)
                {
                    // Keep playback running in the preview so the channel list
                    // remains available for selecting another channel.
                    if (_viewModel.PlayingChannel != null &&
                        _viewModel.SelectedItem?.Id != _viewModel.PlayingChannel.Id)
                    {
                        _viewModel.SelectedItem = _viewModel.PlayingChannel;
                    }

                    ActionStop(false);
                }
                else
                {
                    ActionStop(longPress);
                }

                _lastBackPressedTime = DateTime.MinValue;
                return;
            }

            if ((_lastBackPressedTime == DateTime.MinValue) || ((DateTime.Now-_lastBackPressedTime).TotalSeconds>3))
            {
                if (longPress)
                {
                    AppMessenger.Send(BaseViewModel.MSG_StopPlayInternalNotificationAndQuit, this);
                }

                AppMessenger.Send(BaseViewModel.MSG_ToastMessage, AppResources.ToastPressAgainToExit, this);
                _lastBackPressedTime = DateTime.Now;
            } else
            {
                AppMessenger.Send(BaseViewModel.MSG_StopPlayInternalNotificationAndQuit, this);
            }
        }

        private async Task CheckStream()
        {
            _loggingService.Debug("CheckStream");

            MainThread.BeginInvokeOnMainThread(() =>
            {
                try
                {
                    if (PlayingState == PlayingStateEnum.Stopped)
                    {
                        CancelStreamUnavailableTimeout();
                        VideoLoadingIndicator.IsRunning = false;
                        VideoLoadingIndicator.IsVisible = false;
                        NoVideoStackLayout.IsVisible = false;
                        if (videoView != null)
                        {
                            videoView.IsVisible = false;
                        }
                        VideoStackLayout.IsVisible = false;
                        UpdateVideoWindowVisibility(false);

                        return;
                    }

                    if (_isStartingPlayback)
                        return;

                    var currentMedia = _media;
                    var currentPlayer = _mediaPlayer;
                    if (currentPlayer == null)
                        return;

                    var state = currentPlayer.State;
                    if (currentMedia != null &&
                        (state == VLCState.NothingSpecial || state == VLCState.Stopped || state == VLCState.Error))
                    {
                        var sessionId = Interlocked.Read(ref _playSessionId);
                        Task.Run(() =>
                        {
                            lock (_mediaPlayerLock)
                            {
                                if (!_isStartingPlayback &&
                                    sessionId == Interlocked.Read(ref _playSessionId) &&
                                    _media == currentMedia &&
                                    _mediaPlayer == currentPlayer &&
                                    (currentPlayer.State == VLCState.NothingSpecial ||
                                     currentPlayer.State == VLCState.Stopped ||
                                     currentPlayer.State == VLCState.Error))
                                {
                                    currentPlayer.Play(currentMedia);
                                }
                            }
                        });
                    }

                    var radio = IsCurrentChannelRadio();
                    var hasVideoOutput = HasVideoOutput(currentPlayer);
                    var isAudioOnly = radio || (currentPlayer.IsPlaying && currentPlayer.Time > 5000 && currentPlayer.VideoTrackCount == 0);
                    var isStreamUnavailable = state == VLCState.Error || state == VLCState.Ended || state == VLCState.Stopped;

                    if (currentPlayer.IsPlaying)
                    {
                        _hasStreamBeenAvailable = true;
                        CancelStreamUnavailableTimeout();
                    }

                    // Show NoVideoStackLayout with channel name and icon for radio/audio-only streams (with pulse)
                    // and for unavailable/errored streams (without pulse; auto-stop after 5s only if stream was never available).
                    if (isAudioOnly || isStreamUnavailable || !hasVideoOutput)
                    {
                        NoVideoTitleLabel.IsVisible = true;
                        NoVideoStackLayout.IsVisible = true;
                        UpdateNoVideoAnimation(isAudioOnly);
                        var isWaitingForVideo = !isAudioOnly && !isStreamUnavailable && !hasVideoOutput;
                        VideoLoadingIndicator.IsVisible = isWaitingForVideo;
                        VideoLoadingIndicator.IsRunning = isWaitingForVideo;

                        if (isStreamUnavailable && !_hasStreamBeenAvailable)
                        {
                            StartStreamUnavailableTimeout(Interlocked.Read(ref _playSessionId));
                        }

                        var keepSurfaceWarm = !isAudioOnly && !isStreamUnavailable;
                        if (videoView != null)
                        {
                            videoView.IsVisible = keepSurfaceWarm;
                        }
                        VideoStackLayout.IsVisible = keepSurfaceWarm;
                        UpdateVideoWindowVisibility(false);
                    }
                    else
                    {
                        PreviewVideoBordersFix();

                        VideoLoadingIndicator.IsRunning = false;
                        VideoLoadingIndicator.IsVisible = false;
                        NoVideoTitleLabel.IsVisible = false;
                        NoVideoStackLayout.IsVisible = false;
                        if (videoView != null)
                        {
                            videoView.IsVisible = true;
                        }
                        VideoStackLayout.IsVisible = true;
                        UpdateVideoWindowVisibility(true);
                        UpdateVideoWindowPosition();
                    }

                    if (currentPlayer.IsPlaying &&
                        _viewModel.PlayingChannel != null)
                    {

                        // there can be more video tracks, but MediaPlayer always returns video track id -1
                        // ==> detecting video with biggest height

                        var height = (uint)0;

                        if (currentPlayer.Media?.Tracks != null)
                        {
                            foreach (var track in currentPlayer.Media.Tracks)
                            {
                                if (track.TrackType == TrackType.Video && track.Data.Video.Height > height)
                                {
                                    _viewModel.PlayingChannel.VideoTrackDescription = $"{track.Data.Video.Width}x{track.Data.Video.Height}   ";
                                    height = track.Data.Video.Height;
                                }
                            }
                        }

                        if (_viewModel.PlayingChannel.AudioTracks != null &&
                            _viewModel.PlayingChannel.AudioTracks.Count == 0)
                        {
                            _viewModel.PlayingChannel.AudioTracks = GetAudioTracks();
                        }


                        if (currentPlayer.SpuDescription != null)
                        {
                            foreach (var desc in currentPlayer.SpuDescription)
                            {
                                if (desc.Id >= 0)
                                {

                                }
                            }
                        }

                    }

                } catch (Exception ex)
                {
                    _loggingService.Error(ex, "CheckStream error");
                }
            });
        }

        private void PreviewVideoBordersFix()
        {
            try
            {
                if (PlayingState == PlayingStateEnum.PlayingInPreview && _viewModel.IsPortrait &&
                    _media?.Tracks != null &&
                    _media.Tracks.Length > 0 &&
                    _mediaPlayer != null &&
                    _mediaPlayer.VideoTrackCount > 0 &&
                    _mediaPlayer.VideoTrack != -1
                    )
                {
                    var originalVideoWidth = _media.Tracks[0].Data.Video.Width;
                    var originalVideoHeight = _media.Tracks[0].Data.Video.Height;

                    if (originalVideoWidth == 0 || originalVideoHeight == 0)
                        return; // video not initialized yet?

                    var aspect = (double)originalVideoWidth / (double)originalVideoHeight;
                    var newVideoHeight = VideoStackLayout.Width / aspect;

                    var borderHeight = (VideoStackLayout.Height - newVideoHeight) / 2.0;

                    var rect = new Rect(
                        VideoStackLayout.X,
                        VideoStackLayout.Y + borderHeight,
                        VideoStackLayout.Width,
                        newVideoHeight);

                    if (rect.X != VideoStackLayout .X ||
                        rect.Y != VideoStackLayout.Y ||
                        rect.Width != VideoStackLayout.Width ||
                        rect.Height != VideoStackLayout.Height)
                    {
                        AbsoluteLayout.SetLayoutFlags(VideoStackLayout, AbsoluteLayoutFlags.None);
                        AbsoluteLayout.SetLayoutBounds(VideoStackLayout, rect);

                        //VideoStackLayout.Layout(rect);
                    }
                }
            } catch (Exception ex)
            {
                _loggingService.Error(ex);
            }
        }

        
    }
}
