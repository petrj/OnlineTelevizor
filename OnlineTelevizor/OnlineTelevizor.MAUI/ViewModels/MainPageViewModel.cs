using LoggerService;
using SledovaniTVAPI;
using OnlineTelevizor.Models;
using OnlineTelevizor.Resources.Strings;
using OnlineTelevizor.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Graphics;
using System.Threading;
using TVAPI;
using System.ComponentModel;
using System.Net;
using System.IO;
using LibVLCSharp.Shared;

namespace OnlineTelevizor.ViewModels
{
    public class MainPageViewModel : BaseViewModel
    {
        private TVService _service;
        private static SemaphoreSlim _semaphoreSlim = new SemaphoreSlim(1, 1);

        public ObservableCollection<ChannelItem> Channels { get; set; } = new ObservableCollection<ChannelItem>();
        public ObservableCollection<ChannelItem> AllNotFilteredChannels { get; set; } = new ObservableCollection<ChannelItem>();
        public Command UpdateRecordNotificationCommand { get; set; }
        public Command UpdateNotificationCommand { get; set; }

        private PlayingStateEnum _playingState = PlayingStateEnum.Stopped;

        public Command VideoLongPressCommand { get; set; }

        public bool IsCasting { get; set; }  = false;
        public bool IsRecording { get; set; } = false;

        private Dictionary<string, ChannelItem> _channelById { get; set; } = new Dictionary<string, ChannelItem>();
        private List<ChannelItem> _channelsSnapshot = new List<ChannelItem>();
        private readonly object _selectedItemLock = new object();
        private bool _isPullRefreshing = false;
        private int _isRefreshingGuard = 0;
        private TVAPIEnum _lastTVApi;
        private bool _selectFirstChannelOnNextRefresh = false;

        public bool IsPullRefreshing
        {
            get => _isPullRefreshing;
            set => SetProperty(ref _isPullRefreshing, value);
        }

        private BackgroundWorker _recordingBackgroundWorker = new BackgroundWorker();

        private ChannelItem _selectedItem;

        private bool _firstRefresh = true;
        private int _lastRefreshChannelsDelay = 0;
        private int _lastRefreshEPEGsDelay = 0;
        private int _notFilteredChannelsCount = 0;
        private bool _emptyCredentialsChecked = false;

        private string _selectedChannelEPGDescription = String.Empty;

        private ChannelItem _recordingChannel = null;
        private ChannelItem _castingChannel = null;

        private DateTime _shutdownTime = DateTime.MinValue;

        private int _animePos = 2;
        private bool _animePosIncreasing = true;

        public enum SelectedPartEnum
        {
            ChannelsList = 0,
            EPGDetail = 1,
            ToolBar = 2
        }

        public string SelectedToolbarItemName { get; set; } = null;

        private SelectedPartEnum _selectedPart = SelectedPartEnum.ChannelsList;

        public bool IsPortrait { get; set; } = true;
        public bool DoNotScrollToChannel { get; set; } = false;

        public Command RefreshCommand { get; set; }
        public Command RefreshCommandWithNotification { get; set; }

        public Command PlayCommand { get; set; }

        public Command RefreshChannelsCommand { get; set; }
        public Command RefreshEPGCommand { get; set; }
        public Command ResetConnectionCommand { get; set; }

        public Command LongPressCommand { get; set; }
        public Command ShortPressCommand { get; set; }

        public Command AnimeIconCommand { get; set; }

        public Command ShutdownTimerCommand { get; set; }

        public Command UpCommand { get; set; }
        public Command DownCommand { get; set; }
        public Command LeftCommand { get; set; }
        public Command RightCommand { get; set; }
        public Command OKCommand { get; set; }
        public Command BackCommand { get; set; }

        public MainPageViewModel(ILoggingService loggingService, IOnlineTelevizorConfiguration config, IDialogService dialogService)
           : base(loggingService, config, dialogService)
        {
            _loggingService.Info("Initializing MainPageViewModel");

            _service = new TVService(loggingService, config);
            _loggingService = loggingService;
            _dialogService = dialogService;
            Config = config;
            _lastTVApi = config.TVApi;

            _recordingBackgroundWorker.DoWork += _recordingBackgroundWorker_DoWork;

            RefreshCommand = new Command(async () => await Refresh());
            RefreshCommandWithNotification = new Command(async () => await RefreshWithNotification());

            RefreshEPGCommand = new Command(async () => await RefreshEPG());

            RefreshChannelsCommand = new Command(async () => await RefreshChannels());

            ResetConnectionCommand = new Command(async () => await ResetConnection());

            PlayCommand = new Command(async () => await PlaySelectedChannel());

            AnimeIconCommand = new Command(async () => await Anime());

            ShutdownTimerCommand = new Command(async () => await ShutdownTimer());

            LongPressCommand = new Command(LongPress);
            ShortPressCommand = new Command(ShortPress);

            VideoLongPressCommand = new Command(VideoLongPress);

            UpdateRecordNotificationCommand = new Command(async () => await UpdateRecordNotification());

            UpdateNotificationCommand = new Command(async () => await UpdateNotification());

            StartBackgroundThreads();
        }

        public PlayingStateEnum PlayingState
        {
            get
            {
                return _playingState;
            }
            set
            {
                _playingState = value;

                OnPropertyChanged(nameof(SelectedChannelEPGTitle));
                OnPropertyChanged(nameof(SelectedChannelEPGDescription));
            }
        }

        private void StartBackgroundThreads()
        {
            // refreshing every hour with no start delay
            BackgroundCommandWorker.RegisterCommand(RefreshCommand, "RefreshCommand", 3600, 3600);

            // refreshing EPG every min with 60s start delay
            BackgroundCommandWorker.RegisterCommand(RefreshEPGCommand, "RefreshEPGCommand", 60, 60);

            // update record notification
            BackgroundCommandWorker.RegisterCommand(UpdateRecordNotificationCommand, "UpdateRecordNotificationCommand", 10, 5);

            // update playing notification
            BackgroundCommandWorker.RegisterCommand(UpdateNotificationCommand, "UpdateNotificationCommand", 10, 5);

            BackgroundCommandWorker.RegisterCommand(AnimeIconCommand, "AnimeIconCommand", 1, 1);

            BackgroundCommandWorker.RegisterCommand(ShutdownTimerCommand, "ShutdownTimerCommand", 1, 1);
        }

        public string TimerText
        {
            get
            {
                if (_shutdownTime == DateTime.MinValue)
                {
                    return string.Empty;
                }

                var totalSecsToShutDown = (_shutdownTime - DateTime.Now).TotalSeconds;

                var minutes = Math.Floor(totalSecsToShutDown / 60.0);
                var secs = Math.Floor(totalSecsToShutDown - minutes*60);

                if (minutes > 0 || secs > 0)
                {
                    return minutes.ToString("#0").PadLeft(2, '0') + ":" + secs.ToString("#0").PadLeft(2, '0');
                }

                return string.Empty;
            }
        }

        public bool TimerTextVisible
        {
            get
            {
                if (_shutdownTime == DateTime.MinValue)
                {
                    return false;
                } else
                {
                    return true;
                }
            }
        }

        private async Task ShutdownTimer()
        {
            if (_shutdownTime == DateTime.MinValue)
            {
                return;
            }

            MainThread.BeginInvokeOnMainThread(() =>
            {
                OnPropertyChanged(nameof(TimerTextVisible));
                OnPropertyChanged(nameof(TimerText));
            });

            if (_shutdownTime < DateTime.Now)
            {
                AppMessenger.Send(BaseViewModel.MSG_StopPlayInternalNotificationAndQuit, this);
            }
        }

        private async Task Anime()
        {
            if (_animePosIncreasing)
            {
                _animePos++;
                if (_animePos > 3)
                {
                    _animePos = 2;
                    _animePosIncreasing = !_animePosIncreasing;
                }
            }
            else
            {
                _animePos--;
                if (_animePos < 0)
                {
                    _animePos = 1;
                    _animePosIncreasing = !_animePosIncreasing;
                }
            }

            try
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    OnPropertyChanged(nameof(AudioIcon));
                });
            }
            catch {
            // UWP platform fix
            }
        }

        public async Task StopTimer()
        {
            if (_shutdownTime != DateTime.MinValue)
            {
                var confirm = await _dialogService.Confirm(AppResources.ConfirmCancelTimer);
                if (confirm)
                {
                    _shutdownTime = DateTime.MinValue;
                    _loggingService.Info($"Timer stopped");
                }
            }

            OnPropertyChanged(nameof(TimerTextVisible));
            OnPropertyChanged(nameof(TimerText));
        }

        public async Task SetTimer(decimal minutesTimeout)
        {
            if (minutesTimeout == 0)
                return;

            var confirm = await _dialogService.Confirm($"Vypnout aplikaci za {minutesTimeout} minut?");
            if (confirm)
            {
                _shutdownTime = DateTime.Now.AddMinutes(Convert.ToDouble(minutesTimeout));

                AppMessenger.Send(BaseViewModel.MSG_ToastMessage, $"Aplikace se vypne za {minutesTimeout} minut", this);

                _loggingService.Info($"Timer: {minutesTimeout}");

                OnPropertyChanged(nameof(TimerTextVisible));
                OnPropertyChanged(nameof(TimerText));
            }
        }

        private async Task UpdateRecordNotification()
        {
            _loggingService.Debug($"UpdateRecordNotification");

            await Task.Run( async () =>
            {
               try
               {
                    await _semaphoreSlim.WaitAsync();

                    if (!IsRecording || _recordingChannel == null || !Config.PlayOnBackground)
                       return;

                   ChannelItem channel = null;

                   foreach (var ch in Channels)
                   {
                       if (ch.ChannelNumber == _recordingChannel.ChannelNumber)
                       {
                           channel = ch;
                           break;
                       }
                   }

                   if (channel == null)
                       return;

                   AppMessenger.Send(BaseViewModel.MSG_UpdateRecordNotificationMessage, channel, this);

               }
               catch (Exception ex)
               {
                   _loggingService.Error(ex);
               }
               finally
               {
                    _semaphoreSlim.Release();
               }
           });
        }

        private void _recordingBackgroundWorker_DoWork(object sender, DoWorkEventArgs e)
        {
            _loggingService.Info($"_recordingBackgroundWorker_DoWork started");


            var outputFileName = Path.Combine(Config.OutputDirectory, $"{_recordingChannel.Name} {DateTime.Now.ToString("yyyy-MM-dd--HH-mm-ss")}.ts");

            if (!Directory.Exists(Config.OutputDirectory))
            {
                System.IO.Directory.CreateDirectory(Config.OutputDirectory);
            }

            using (var libvlc = new LibVLC())
            using (var mediaPlayer = new MediaPlayer(libvlc))
            {
                var media = new Media(libvlc, _recordingChannel.Url, FromType.FromLocation);

                media.AddOption(":sout=#file{dst=" + outputFileName + "}");
                media.AddOption(":sout-keep");

                // Start recording
                mediaPlayer.Play(media);

                do
                {
                    System.Threading.Thread.Sleep(500);

                    var freespaceGB = Convert.ToInt64(Config.UsableSpace / 1000000000);

                    if (freespaceGB < 1)
                    {
                        throw new Exception(AppResources.ErrorInsufficientSpace);
                    }

                } while (IsRecording);

                mediaPlayer.Stop();
            }
        }

        public async Task ShowPopupMenu(ChannelItem item = null)
        {
            if (item == null)
                item = PlayingChannel;

            var itmName = item == null ? String.Empty : item.Name;
            _loggingService.Info($"ShowPopupMenu: {itmName}");

            string optionCancel = AppResources.CommonCancel;

            string optionPlay = AppResources.MenuPlay;
            string optionStop = AppResources.CommonStop;
            string optionPlayInPreview = AppResources.MenuPlayInPreview;
            string optionPlayInFullscreen = AppResources.MenuPlayInFullscreen;
            string optionCast = AppResources.MenuCast;
            string optionStopCast = AppResources.MenuStopCast;
            string optionShareUrl = AppResources.MenuOpenLink;
            string optionClosePreview = AppResources.CommonStop;

            string optionToggleAudioStream = AppResources.MenuChangeAudioTrack;
            string optionToggleSubtitleTrack = AppResources.MenuSubtitles;

            string optionAddToFav = AppResources.MenuAddToFav;
            string optionRemoveFromFav = AppResources.MenuRemoveFromFav;
            string optionGoToChannelNumber = AppResources.MenuGoToChannelNumber;

            string optionRecord = AppResources.MenuRecordToFile;
            string optionStopRecord = AppResources.MenuStopRecord;

            string optionSetTimer = AppResources.MenuSetTimer;
            string optionStopTimer = AppResources.MenuCancelTimer;

            string optionStopApp = AppResources.MenuExitApp;

            var actions = new List<string>();

            if (item != null && item != PlayingChannel)
            {
                actions.Add(optionPlay);
            }

            if (item != null)
            {
                actions.Add(optionShareUrl);
            }

            if (item != null && item == PlayingChannel)
            {
                if (PlayingState == PlayingStateEnum.PlayingInternal)
                {
                    actions.Add(optionPlayInPreview);
                }
                if (PlayingState == PlayingStateEnum.PlayingInPreview)
                {
                    actions.Add(optionPlayInFullscreen);
                }
            }

            if (item != null && item == PlayingChannel)
            {
                if (PlayingState == PlayingStateEnum.PlayingInPreview)
                {
                    actions.Add(optionClosePreview);
                }
                if (PlayingState == PlayingStateEnum.PlayingInternal)
                {
                    actions.Add(optionStop);
                }
            }

            if (PlayingChannel != null &&
                (
                PlayingState == PlayingStateEnum.PlayingInPreview ||
                PlayingState == PlayingStateEnum.PlayingInternal)
                )
            {
                actions.Add(optionToggleAudioStream);

                if (_service.SubtitlesEnabled)
                {
                    actions.Add(optionToggleSubtitleTrack);
                }
            }

            if (item != null && !IsCasting && !IsRecording)
            {
                actions.Add(optionCast);
                actions.Add(optionRecord);
            }

            if (IsRecording)
            {
                actions.Add(optionStopRecord);
            }

            if (IsCasting)
            {
                actions.Add(optionStopCast);
            }

            if (item != null)
            {
                if (Config.FavouriteChannelNames.Contains(item.Name.Replace(";", ",")))
                {
                    actions.Add(optionRemoveFromFav);
                }
                else
                {
                    actions.Add(optionAddToFav);
                }
            }

            if (Channels != null && Channels.Count > 0)
            {
                actions.Add(optionGoToChannelNumber);
            }

            if (_shutdownTime == DateTime.MinValue)
            {
                actions.Add(optionSetTimer);
            } else
            {
                actions.Add(optionStopTimer);
            }

            actions.Add(optionStopApp);

            var title = item == null ? "Menu" : (item as ChannelItem).Name;

            if (DeviceInfo.Platform == DevicePlatform.WinUI)
            {
                actions.Remove(optionRecord);
                actions.Remove(optionCast);
            }

            var selectedvalue = await _dialogService.Select(actions, title, optionCancel);

            if (selectedvalue == optionCancel)
            {
                return;
            }
            else if (selectedvalue == optionPlay)
            {
                await PlaySelectedChannel();
            }
            else if (selectedvalue == optionPlayInFullscreen)
            {
                await PlaySelectedChannel();
            }
            else if (selectedvalue == optionStop)
            {
                AppMessenger.Send(BaseViewModel.MSG_StopPlay, this);
            }
            else if (selectedvalue == optionPlayInPreview)
            {
                AppMessenger.Send(BaseViewModel.MSG_PlayInPreview, this);
            }
            else if (selectedvalue == optionShareUrl)
            {
                AppMessenger.Send(BaseViewModel.MSG_ShareUrl, item.Url, this);
            }
            else if (selectedvalue == optionCast)
            {
                AppMessenger.Send(BaseViewModel.MSG_ShowRenderers, this, this);
            }
            else if (selectedvalue == optionStopCast)
            {
                AppMessenger.Send(BaseViewModel.MSG_StopCasting, this, this);
            }
            else if (selectedvalue == optionRecord)
            {
                await RecordChannel(true, false);
            }
            else if (selectedvalue == optionStopRecord)
            {
                await RecordChannel(false, false);
            }
            else if (selectedvalue == optionClosePreview)
            {
                AppMessenger.Send(BaseViewModel.MSG_StopPlay, this);
            }
            else if (selectedvalue == optionToggleAudioStream)
            {
                await AudioSubMenu();
            }
            else if (selectedvalue == optionToggleSubtitleTrack)
            {
                AppMessenger.Send(BaseViewModel.MSG_ToggleSubtitles, this);
            }
            else if (selectedvalue == optionStopApp)
            {
                var confirm = await _dialogService.Confirm(AppResources.ConfirmExitApp);
                if (confirm)
                    AppMessenger.Send(BaseViewModel.MSG_StopPlayInternalNotificationAndQuit, this);
            }
            else if (selectedvalue == optionAddToFav)
            {
                AddToFav(item);
            }
            else if (selectedvalue == optionRemoveFromFav)
            {
                RemoveFromFav(item);
            }
            else if (selectedvalue == optionGoToChannelNumber)
            {
                await GoToChannelNumber();
            }
            else if (selectedvalue == optionSetTimer)
            {
                AppMessenger.Send(BaseViewModel.MSG_ShowTimer, this, this);
            }
            else if (selectedvalue == optionStopTimer)
            {
                await StopTimer();
            }
        }

        private async Task GoToChannelNumber()
        {
            if (Channels == null || Channels.Count == 0)
                return;

            var maxNumber = Channels.Count;
            var message = string.Format(AppResources.PromptEnterChannelNumber, maxNumber);
            var result = await _dialogService.Prompt(
                message,
                AppResources.MenuGoToChannelNumber,
                placeholder: $"1..{maxNumber}",
                keyboard: Microsoft.Maui.Keyboard.Numeric);

            if (string.IsNullOrWhiteSpace(result))
                return;

            if (!int.TryParse(result.Trim(), out int channelIndex) || channelIndex < 1 || channelIndex > maxNumber)
            {
                await _dialogService.Information(string.Format(AppResources.ErrorInvalidChannelNumber, maxNumber));
                return;
            }

            var targetChannel = Channels[channelIndex - 1];
            if (targetChannel != null)
            {
                DoNotScrollToChannel = false;
                SelectedItemSafe = null;
                SelectedItemSafe = targetChannel;
            }
        }

        public async Task AudioSubMenu()
        {
            if (PlayingChannel != null &&
                PlayingChannel.AudioTracks != null &&
                PlayingChannel.AudioTracks.Count > 0
                )
            {
                var menuTitleToTrackId = new Dictionary<string, int>(); // menu value -> audio track id
                var menu = new List<string>();

                foreach (var kvp in PlayingChannel.AudioTracks)
                {
                    var uniqueMenuTitle = kvp.Value;

                    if (menuTitleToTrackId.ContainsKey(uniqueMenuTitle))
                    {
                        var num = 1;
                        string name;

                        do
                        {
                            num++;
                            name = $"{kvp.Value} ({num})";
                        }
                        while (menuTitleToTrackId.ContainsKey(name));

                        uniqueMenuTitle = name;
                    }

                    menuTitleToTrackId.Add(uniqueMenuTitle, kvp.Key);
                    menu.Add(uniqueMenuTitle);
                }

                var selectedAudioTrack = await _dialogService.Select(menu, AppResources.SelectAudioTrackTitle, AppResources.CommonCancelAction);

                if (selectedAudioTrack != null && menuTitleToTrackId.ContainsKey(selectedAudioTrack))
                {
                    AppMessenger.Send(BaseViewModel.MSG_ToggleAudioStreamId, menuTitleToTrackId[selectedAudioTrack].ToString(), this);
                }
            }
            else
            {
                AppMessenger.Send(BaseViewModel.MSG_ToggleAudioStream, this);
            }
        }

        public void ToggleFav()
        {
            ToggleFav(SelectedItemSafe);
        }

        public void ToggleFav(ChannelItem item)
        {
            _loggingService.Info("ToggleFav");

            if (item != null)
            {
                if (Config.FavouriteChannelNames.Contains(item.Name.Replace(";", ",")))
                {
                    RemoveFromFav(item);
                }
                else
                {
                    AddToFav(item);
                }
            }
        }

        private void AddToFav(ChannelItem item)
        {
            if (item == null || item.Name == null)
                return;

            _loggingService.Info($"AddToFav: {item.Name}");

            var name = item.Name.Replace(";", ",");
            var fav = Config.FavouriteChannelNames;

            if (!fav.Contains(name))
            {
                fav.Add(name);
                Config.FavouriteChannelNames = fav;

                item.IsFav = true;
                item.NotifyStateChange();
                if (ReferenceEquals(item, PlayingChannel))
                    OnPropertyChanged(nameof(PlayingChannelFavIcon));

                AppMessenger.Send(BaseViewModel.MSG_ToastMessage, string.Format(AppResources.ToastAddedToFav, item.Name), this);
            }
        }

        private void RemoveFromFav(ChannelItem item)
        {
            if (item == null || item.Name == null)
                return;

            _loggingService.Info($"RemoveFromFav: {item.Name}");

            var name = item.Name.Replace(";", ",");
            var fav = Config.FavouriteChannelNames;

            if (fav.Contains(name))
            {
                fav.Remove(name);
                Config.FavouriteChannelNames = fav;

                item.IsFav = false;
                item.NotifyStateChange();
                if (ReferenceEquals(item, PlayingChannel))
                    OnPropertyChanged(nameof(PlayingChannelFavIcon));

                AppMessenger.Send(BaseViewModel.MSG_ToastMessage, string.Format(AppResources.ToastRemovedFromFav, item.Name), this);
            }
        }

        public void LongPress(object item)
        {
            _loggingService.Info($"LongPress");

            if (item is not ChannelItem channel)
                return;

            MainThread.BeginInvokeOnMainThread(async () =>
            {
                var wasAlreadySelected = ReferenceEquals(SelectedItemSafe, channel);

                // Always push the item from the gesture into the two-way selection binding.
                SelectedItemSafe = channel;

                if (wasAlreadySelected)
                    await ShowPopupMenu(channel);
            });
        }

        private void ShortPress(object item)
        {
            _loggingService.Info($"ShortPress");

            if (item != null && item is ChannelItem)
            {
                // select and play

                SelectedItemSafe = item as ChannelItem;

                if (SelectedItemSafe != null)
                {
                    _loggingService.Info($"Short press (channel {SelectedItemSafe.Name})");
                    Task.Run(async () => await PlaySelectedChannel());
                }
            }
        }

        private void VideoLongPress(object item)
        {
            _loggingService.Info($"VideoLongPress");

            MainThread.BeginInvokeOnMainThread(async () =>
            {
                await ShowPopupMenu(item as ChannelItem);
            });

            //MessagingCenter.Send<string>(string.Empty, BaseViewModel.ToggleAudioStream);
        }

        public async Task NotifyCastChannel(string channelNumber, bool castingStart)
        {
            _loggingService.Info($"NotifyCastChannel: {channelNumber},{castingStart}");

            foreach (var ch in Channels)
            {
                if (ch.IsCasting)
                {
                    ch.IsCasting = false;
                    ch.NotifyStateChange();
                } else
                {
                    ch.IsCasting = false;
                }
            }

            IsCasting = castingStart;

            var channel = await SelectChannelByNumber(channelNumber);

            if (channel != null)
            {
                channel.IsCasting = castingStart;
                channel.NotifyStateChange();

                if (castingStart)
                {
                    _castingChannel = channel;
                } else
                {
                    _castingChannel = null;
                }
            }
        }

        public async Task RecordChannel(bool recordStart, bool skipConfirmation)
        {
            _loggingService.Info($"RecordChannel: {recordStart},{skipConfirmation}");

            var channel = SelectedItemSafe;
            if (channel == null)
                return;

            if (recordStart)
            {
                var freespace = Config.UsableSpace;
                var freespaceGB = Convert.ToInt64(freespace / 1000000000);

                if (freespaceGB < 1)
                {
                    await _dialogService.Information(AppResources.RecordRequires1GB);
                    return;
                }

                // confirm
                var msg = string.Format(AppResources.RecordSaveFolder, Config.OutputDirectory) + System.Environment.NewLine + System.Environment.NewLine;

                if (!Config.PlayOnBackground)
                {
                    msg += AppResources.RecordBackgroundWarning + System.Environment.NewLine + System.Environment.NewLine;
                }

                msg += string.Format(AppResources.RecordStartConfirm, channel.Name);

                if (!skipConfirmation)
                {
                    var confirm = await _dialogService.Confirm(msg);
                    if (!confirm)
                        return;
                }
            }

            foreach (var ch in Channels)
            {
                if (ch.IsRecording)
                {
                    ch.IsRecording = false;
                    ch.NotifyStateChange();
                } else
                {
                    ch.IsRecording = false;
                }
            }

            IsRecording = recordStart;

            channel.IsRecording = recordStart;
            channel.NotifyStateChange();

            if (recordStart)
            {
                _recordingChannel = channel;
                _recordingBackgroundWorker.RunWorkerAsync();

                AppMessenger.Send(BaseViewModel.MSG_ToastMessage, AppResources.ToastRecordStarted, this);

                if (Config.PlayOnBackground)
                {
                    AppMessenger.Send(BaseViewModel.MSG_RecordNotificationMessage, channel, this);
                }
            } else
            {
                _recordingChannel = null;
                AppMessenger.Send(BaseViewModel.MSG_ToastMessage, AppResources.ToastRecordStopped, this);

                if (Config.PlayOnBackground)
                {
                    AppMessenger.Send(BaseViewModel.MSG_StopRecordNotificationMessage, this);
                }
            }
        }

        public async Task<ChannelItem> SelectChannelByNumber(string number)
        {
            _loggingService.Info($"Selecting channel by number {number}");

            return await Task.Run(
                async () =>
                {
                    try
                    {
                        await _semaphoreSlim.WaitAsync();

                        var channelsSnapshot = _channelsSnapshot;

                        // looking for channel by its number:
                        foreach (var ch in channelsSnapshot)
                        {
                            if (ch.ChannelNumber == number)
                            {
                                SelectedItem = ch;
                                return ch;
                            }
                        }

                        return null;
                    }
                    finally
                    {
                        _semaphoreSlim.Release();
                    };
                });
        }

        public bool StandingOnStart
        {
            get
            {
                var item = SelectedItemSafe;
                if (item == null)
                    return true;

                var snapshot = _channelsSnapshot;
                if (snapshot.Count == 0)
                    return true;

                return snapshot[0] == item;
            }
        }

        public bool StandingOnEnd
        {
            get
            {
                var item = SelectedItemSafe;
                if (item == null)
                    return true;

                var snapshot = _channelsSnapshot;
                if (snapshot.Count == 0)
                    return true;

                return snapshot[snapshot.Count - 1] == item;
            }
        }

        public TVService TVService
        {
            get
            {
                return _service;
            }
        }

        public string AudioIcon
        {
            get
            {
                return "audio" + _animePos.ToString() + ".png";
            }
        }

        public string SelectedChannelEPGTitle
        {
            get
            {
                var item = SelectedItemSafe;
                if (item == null || item.CurrentEPGItem == null)
                    return String.Empty;

                if (_playingState != PlayingStateEnum.PlayingInternal)
                {
                    return item.CurrentEPGItem.Title;
                } else
                {
                    return item.Name;
                }
            }
        }

        public string SelectedChannelEPGTimeStart
        {
            get
            {
                var item = SelectedItemSafe;
                if (item == null)
                    return String.Empty;

                return item.EPGTimeStart;
            }
        }

        public string SelectedChannelEPGTimeFinish
        {
            get
            {
                var item = SelectedItemSafe;
                if (item == null)
                    return String.Empty;

                return item.EPGTimeFinish;
            }
        }

        public string ViewPreviewDescription
        {
            get
            {
                var item = SelectedItemSafe;
                if (item == null)
                    return String.Empty;

                if (item.CurrentEPGItem == null)
                {
                    return item.Name;
                }

                return $"{item.Name} - {item.CurrentEPGItem.Title}";
            }
        }

        public double SelectedChannelEPGProgress
        {
            get
            {
                var item = SelectedItemSafe;
                if (item == null || item.CurrentEPGItem == null)
                    return 0;

                return item.CurrentEPGItem.Progress;
            }
        }

        public Color EPGProgressBackgroundColor
        {
            get
            {
                var item = SelectedItemSafe;
                if (item == null || item.CurrentEPGItem == null)
                    return Colors.Black;

                return Colors.White;
            }
        }

        public SelectedPartEnum SelectedPart
        {
            get
            {
                return _selectedPart;
            }
            set
            {
                _selectedPart = value;

                OnPropertyChanged(nameof(EPGDescriptionBackgroundColor));
                NotifyToolBarChange();
            }
        }

        public void NotifyToolBarChange()
        {
            _loggingService.Info($"NotifyToolBarChange");

            MainThread.BeginInvokeOnMainThread(() =>
            {
                OnPropertyChanged(nameof(TitleIconBackgroundColor));
                OnPropertyChanged(nameof(ToolbarItemFilterIcon));
                OnPropertyChanged(nameof(ToolbarItemHelpIcon));
                OnPropertyChanged(nameof(ToolbarItemQualityIcon));
                OnPropertyChanged(nameof(ToolbarItemInfoIcon));
                OnPropertyChanged(nameof(ToolbarItemSettingsIcon));
            });
        }

        public Color EPGDescriptionBackgroundColor
        {
            get
            {
                if (SelectedPart == SelectedPartEnum.EPGDetail )
                    return Color.FromArgb("#005996");

                return Colors.Black;
            }
        }

        private async Task UpdateNotification()
        {
            _loggingService.Debug("UpdateNotification");

            if (PlayingChannel != null)
            {
                AppMessenger.Send(BaseViewModel.MSG_UpdateInternalNotification, PlayingChannel, this);
            }
        }

        private async Task UpdateSelectedChannelEPGDescription()
        {
            var item = SelectedItemSafe;
            if (item == null || item.CurrentEPGItem == null)
            {
                SelectedChannelEPGDescription = String.Empty;
                return;
            }

            SelectedChannelEPGDescription = await _service.GetEPGItemDescription(item.CurrentEPGItem);
        }

        public string SelectedChannelEPGDescription
        {
            get
            {
                if (PlayingState != PlayingStateEnum.PlayingInternal)
                {
                    return _selectedChannelEPGDescription.Trim();
                }
                else
                {
                    var item = SelectedItemSafe;
                    if (item == null || item.CurrentEPGItem == null)
                        return String.Empty;

                    return item.CurrentEPGItem.Title;
                }
            }
            set
            {
                _selectedChannelEPGDescription = value;
                OnPropertyChanged(nameof(SelectedChannelEPGDescription));
            }
        }

        public bool QualityFilterEnabled
        {
            get
            {
                return _service.QualityFilterEnabled;
            }
        }

        public ChannelItem SelectedItemSafe
        {
            get
            {
                lock (_selectedItemLock)
                {
                    return _selectedItem;
                }
            }
            set
            {
                lock (_selectedItemLock)
                {
                    SelectedItem = value;
                }
                OnPropertyChanged(nameof(SelectedItem));
            }
        }

        public ChannelItem SelectedItem
        {
            get
            {
                return _selectedItem;
            }
            set
            {
                _selectedItem = value;
                if (value != null)
                    Config.LastChannelNumber = value.ChannelNumber;

                OnPropertyChanged(nameof(SelectedChannelEPGTitle));
                OnPropertyChanged(nameof(SelectedChannelEPGProgress));
                OnPropertyChanged(nameof(EPGProgressBackgroundColor));
                OnPropertyChanged(nameof(SelectedChannelEPGTimeStart));
                OnPropertyChanged(nameof(SelectedChannelEPGTimeFinish));
                OnPropertyChanged(nameof(SelectedItem));

                Task.Run(async () => await UpdateSelectedChannelEPGDescription());
            }
        }

        public async Task SelectNextChannel(int step = 1)
        {
            _loggingService.Info($"Selecting next channel (step {step})");

            await Task.Run(
                async () =>
                {
                    await _semaphoreSlim.WaitAsync();

                    try
                    {
                        if (Channels.Count == 0)
                            return;

                        if (SelectedItem == null)
                        {
                            SelectedItem = Channels[0];
                        }
                        else
                        {
                            bool next = false;
                            var nextCount = 1;
                            for (var i = 0; i < Channels.Count; i++)
                            {
                                var ch = Channels[i];

                                if (next)
                                {
                                    if (nextCount == step || i == Channels.Count - 1)
                                    {
                                        SelectedItem = ch;
                                        break;
                                    }
                                    else
                                    {
                                        nextCount++;
                                    }
                                }
                                else
                                {
                                    if (ch == SelectedItem)
                                    {
                                        next = true;
                                    }
                                }
                            }
                        }
                    }
                    finally
                    {
                        _semaphoreSlim.Release();
                    };
                });
        }

        public async Task SelectFirstOrLastChannel(bool first)
        {
            _loggingService.Info($"Selecting last channel");

            await Task.Run(
                async () =>
                {
                    await _semaphoreSlim.WaitAsync();

                    try
                    {
                        if (Channels.Count == 0)
                            return;

                        if (first)
                        {
                            SelectedItem = Channels[0];
                        }
                        else
                        {
                            SelectedItem = Channels[Channels.Count - 1];
                        }
                    }
                    finally
                    {
                        _semaphoreSlim.Release();
                    };
                });
        }

        public async Task SelectPreviousChannel(int step = 1)
        {
            _loggingService.Info($"Selecting previous channel (step {step})");

            await Task.Run(
                async () =>
                {
                    await _semaphoreSlim.WaitAsync();

                    try
                    {
                        if (Channels.Count == 0)
                            return;

                        if (SelectedItem == null)
                        {
                            SelectedItem = Channels[Channels.Count - 1];
                        }
                        else
                        {
                            bool previous = false;
                            var previousCount = 1;

                            for (var i = Channels.Count-1; i >=0 ; i--)
                            {
                                if (previous)
                                {
                                    if (previousCount == step || i == 0)
                                    {
                                        SelectedItem = Channels[i];
                                        break;
                                    } else
                                    {
                                        previousCount++;
                                    }
                                }
                                else
                                {
                                    if (Channels[i] == SelectedItem)
                                    {
                                        previous = true;
                                    }
                                }
                            }
                        }
                    }
                    finally
                    {
                        _semaphoreSlim.Release();
                        OnPropertyChanged(nameof(SelectedItem));
                    };
                });
        }

        private Dictionary<string, ChannelItem> ChannelById
        {
            get
            {
                return _channelById;
            }
        }

        public string FontSizeForChannel
        {
            get
            {
                return GetScaledSize(16).ToString();
            }
        }

        public string FontSizeForInfoLabel
        {
            get
            {
                return GetScaledSize(12).ToString();
            }
        }

        public string FontSizeForChannelNumber
        {
            get
            {
                return GetScaledSize(11).ToString();
            }
        }

        public string FontSizeForTime
        {
            get
            {
                return GetScaledSize(11).ToString();
            }
        }

        public string FontSizeForNextTitle
        {
            get
            {
                return GetScaledSize(10).ToString();
            }
        }

        public string FontSizeForChannelEPG
        {
            get
            {
                return GetScaledSize(14).ToString();
            }
        }

        public string FontSizeForTimer
        {
            get
            {
                return GetScaledSize(15).ToString();
            }
        }


        public int HeightForChannelNameRow
        {
            get
            {
                return GetScaledSize(40);
            }
        }

        public int WidthForIcon
        {
            get
            {
                return GetScaledSize(40);
            }
        }

        public int HeightForChannelEPGRow
        {
            get
            {
                return GetScaledSize(30);
            }
        }

        public int HeightForTimeRow
        {
            get
            {
                return GetScaledSize(15);
            }
        }

        public int HeightForNextTitleRow
        {
            get
            {
                return GetScaledSize(20);
            }
        }

        public string FontSizeForTitle
        {
            get
            {
                return GetScaledSize(22).ToString();
            }
        }

        public string FontSizeForEPGTitle
        {
            get
            {
                return GetScaledSize(18).ToString();
            }
        }

        public string FontSizeForDescription
        {
            get
            {
                return GetScaledSize(16).ToString();
            }
        }

        public bool VideoViewVisible
        {
            get
            {
                return true;
            }
        }

        public string StatusLabel
        {
            get
            {
                if (IsBusy ||
                    (_lastRefreshChannelsDelay > 0 && _lastRefreshChannelsDelay <= 5 )) // only first few seconds
                {
                    return AppResources.StatusUpdatingChannels;
                }

                switch (_service.Status)
                {
                    case StatusEnum.GeneralError: return AppResources.StatusIPTVUnavailable;
                    case StatusEnum.ConnectionNotAvailable: return AppResources.StatusConnectionError;
                    case StatusEnum.NotInitialized: return "";
                    case StatusEnum.EmptyCredentials: return AppResources.StatusEmptyCredentials;
                    case StatusEnum.Logged: return GetChannelsStatus;
                    case StatusEnum.LoginFailed:
                        var res = AppResources.StatusLoginError;
                        if (!string.IsNullOrEmpty(_service.LastErrorDescription))
                        {
                            res += $" ({_service.LastErrorDescription})";
                        }
                        return res;
                    case StatusEnum.Paired: return AppResources.StatusUserLoggedIn;
                    case StatusEnum.PairingFailed: return AppResources.StatusInvalidCredentials;
                    case StatusEnum.BadPin: return AppResources.StatusBadPin;
                    default: return String.Empty;
                }
            }
        }


        private string GetChannelsStatus
        {
            get
            {
                string status = String.Empty;

                if (_notFilteredChannelsCount == 0)
                {
                    return string.Format(AppResources.StatusNoChannels, status);
                }

                if (_notFilteredChannelsCount != Channels.Count)
                {
                    return string.Format(AppResources.StatusFilteredChannels, status, Channels.Count, _notFilteredChannelsCount);
                } else
                {
                    if (Channels.Count == 1)
                    {
                        return string.Format(AppResources.StatusLoaded1Channel, status);
                    }
                    else
                    if ((Channels.Count >= 2) && (Channels.Count <= 4))
                    {
                        return string.Format(AppResources.StatusLoadedFewChannels, status, Channels.Count);
                    }
                    else
                    {
                        return string.Format(AppResources.StatusLoadedManyChannels, status, Channels.Count);
                    }
                }
            }
        }

        private async Task RefreshWithNotification()
        {
            _loggingService.Info($"RefreshWithNotification");

            if (Interlocked.CompareExchange(ref _isRefreshingGuard, 1, 0) != 0)
            {
                MainThread.BeginInvokeOnMainThread(() => IsPullRefreshing = false);
                return;
            }

            try
            {
                await Refresh();

                if (_lastRefreshChannelsDelay == 0)
                {
                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        AppMessenger.Send(BaseViewModel.MSG_ToastMessage, StatusLabel, this);
                    });
                }
            }
            finally
            {
                Interlocked.Exchange(ref _isRefreshingGuard, 0);
                MainThread.BeginInvokeOnMainThread(() => IsPullRefreshing = false);
            }

            _loggingService.Info($"RefreshWithNotification finished");
        }

        private async Task Refresh()
        {
            _loggingService.Info($"Refresh");

            if (await CheckEmptyCredentials())
            {
                AppMessenger.Send(BaseViewModel.MSG_ShowConfiguration, this, this);
                return;
            }

            await RefreshChannels();
            var epgItemsRefreshedCount = await RefreshEPG();

            // auto refresh channels ?
            if ((_notFilteredChannelsCount == 0) &&
                 (_service.Status != StatusEnum.NotInitialized) &&
                 (_service.Status != StatusEnum.EmptyCredentials) &&
                 (_service.Status != StatusEnum.LoginFailed) &&
                 (_service.Status != StatusEnum.PairingFailed) &&
                 (_lastRefreshChannelsDelay < 3600)
               )
            {
                if (_lastRefreshChannelsDelay == 0)
                {
                    // first refresh
                    _lastRefreshChannelsDelay = 2;
                }
                else
                {
                    _lastRefreshChannelsDelay *= 2;
                }

                // refresh again after _lastRefreshChannelsDelay seconds
                BackgroundCommandWorker.RunCommandWithDelay(RefreshCommand, _lastRefreshChannelsDelay);
            }
            else
            {
                _lastRefreshChannelsDelay = 0;
            }

            // auto refresh epg?
            if (
                (epgItemsRefreshedCount == 0) &&
                   (_service.Status != StatusEnum.NotInitialized) &&
                   (_service.Status != StatusEnum.EmptyCredentials) &&
                   (_service.Status != StatusEnum.LoginFailed) &&
                   (_service.Status != StatusEnum.PairingFailed) &&
                   (_lastRefreshEPEGsDelay < 60)
                   )
            {
                if (_lastRefreshEPEGsDelay == 0)
                {
                    // first refresh
                    _lastRefreshEPEGsDelay = 2;
                }
                else
                {
                    _lastRefreshEPEGsDelay *= 2;
                }

                // refresh again after _lastRefreshEPEGsDelay seconds
                BackgroundCommandWorker.RunCommandWithDelay(RefreshEPGCommand, _lastRefreshEPEGsDelay);
            } else
            {
                _lastRefreshEPEGsDelay = 0;
            }

            if (_service.Status == StatusEnum.Logged && Channels.Count>0)
            {
                if (_firstRefresh)
                {
                    // auto play?
                    await AutoPlay();
                }

                _firstRefresh = false;
            }

            _loggingService.Info($"Refresh finished");
        }

        private async Task RefreshChannels()
        {
            _loggingService.Info($"RefreshChannels");

            string selectedChannelNumber = null;
            string firstVisibleChannelNumber = null;
            bool selectedChannelNumberVisible = false;
            bool selectFirstChannel = _selectFirstChannelOnNextRefresh;
            _selectFirstChannelOnNextRefresh = false;

            if (!_firstRefresh && !selectFirstChannel)
                DoNotScrollToChannel = true;

            bool semaphoreAcquired = false;
            try
            {
                if (SelectedItemSafe == null)
                {
                    selectedChannelNumber = Config.LastChannelNumber;
                }
                else
                {
                    selectedChannelNumber = SelectedItem.ChannelNumber;
                }

                if (selectedChannelNumber == null)
                {
                    selectedChannelNumber = "1";
                }

                var channels = await _service.GetChannels();

                MainThread.BeginInvokeOnMainThread(() =>
                {
                    IsBusy = true;
                });

                await _semaphoreSlim.WaitAsync();
                semaphoreAcquired = true;

                if (channels != null && channels.Count > 0)
                {
                    _notFilteredChannelsCount = channels.Count;
                    var allChannels = new List<ChannelItem>(channels.Count);
                    var filteredChannels = new List<ChannelItem>();
                    var newChannelById = new Dictionary<string, ChannelItem>();

                    foreach (var ch in channels)
                    {
                        allChannels.Add(ch);

                        if (Config.ChannelFilterGroup != "*" &&
                            Config.ChannelFilterGroup != null &&
                            !ChannelMatchesGroupFilter(ch.Group, Config.ChannelFilterGroup))
                            continue;

                        if (Config.ChannelFilterType != "*" &&
                            Config.ChannelFilterType != null &&
                            !string.Equals(Config.ChannelFilterType, ch.Type, StringComparison.OrdinalIgnoreCase))
                            continue;

                        if ((!String.IsNullOrEmpty(Config.ChannelFilterName)) &&
                            (Config.ChannelFilterName != "*") &&
                            !ch.Name.ToLower().Contains(Config.ChannelFilterName.ToLower()))
                            continue;

                        if (IsRecording &&
                            _recordingChannel != null &&
                            _recordingChannel.ChannelNumber == ch.ChannelNumber)
                        {
                            ch.IsRecording = true;
                        }

                        if (IsCasting &&
                            _castingChannel!= null &&
                            _castingChannel.ChannelNumber == ch.ChannelNumber)
                        {
                            ch.IsCasting = true;
                        }

                        if (Config.FavouriteChannelNames.Contains(ch.Name.Replace(";",",")))
                        {
                            ch.IsFav = true;
                        }

                        if (Config.ShowOnlyFavouriteChannels &&
                            !(Config.FavouriteChannelNames.Contains(ch.Name.Replace(";", ","))))
                        {
                            continue;
                        }

                        if (firstVisibleChannelNumber == null)
                        {
                            firstVisibleChannelNumber = ch.ChannelNumber;
                        }

                        if (selectedChannelNumber != null && ch.ChannelNumber == selectedChannelNumber)
                        {
                            selectedChannelNumberVisible = true;
                        }

                        filteredChannels.Add(ch);

                        if (!newChannelById.ContainsKey(ch.Id))
                            newChannelById.Add(ch.Id, ch); // for faster EPG refresh
                    }

                    _channelById = newChannelById;
                    _channelsSnapshot = filteredChannels;

                    await MainThread.InvokeOnMainThreadAsync(() =>
                    {
                        AllNotFilteredChannels.Clear();
                        foreach (var ch in allChannels)
                        {
                            AllNotFilteredChannels.Add(ch);
                        }

                        Channels.Clear();
                        foreach (var ch in filteredChannels)
                        {
                            Channels.Add(ch);
                        }
                    });
                }
                else
                {
                    _notFilteredChannelsCount = 0;
                }

            }
            finally
            {
                if (semaphoreAcquired)
                    _semaphoreSlim.Release();

                MainThread.BeginInvokeOnMainThread( async () =>
                {
                    IsBusy = false;

                    OnPropertyChanged(nameof(SelectedItem));
                    OnPropertyChanged(nameof(IsBusy));
                    OnPropertyChanged(nameof(SelectedChannelEPGTitle));
                    OnPropertyChanged(nameof(SelectedChannelEPGProgress));
                    OnPropertyChanged(nameof(EPGProgressBackgroundColor));
                    OnPropertyChanged(nameof(SelectedChannelEPGTimeStart));
                    OnPropertyChanged(nameof(SelectedChannelEPGTimeFinish));

                    if (selectFirstChannel)
                    {
                        DoNotScrollToChannel = false;
                        if (firstVisibleChannelNumber != null)
                        {
                            await SelectChannelByNumber(firstVisibleChannelNumber);
                        }
                        else
                        {
                            SelectedItemSafe = null;
                        }
                    }
                    else if (selectedChannelNumber != null)
                    {
                        if (selectedChannelNumberVisible)
                        {
                            await SelectChannelByNumber(selectedChannelNumber);
                        }
                        else if (firstVisibleChannelNumber != null)
                        {
                            await SelectChannelByNumber(firstVisibleChannelNumber);
                        }
                        else
                        {
                            SelectedItemSafe = null;
                        }
                    }

                });

                DoNotScrollToChannel = false;
            }

            _loggingService.Info($"RefreshChannels finished");
        }

        private static bool ChannelMatchesGroupFilter(string channelGroup, string filterGroup)
        {
            if (string.IsNullOrWhiteSpace(filterGroup))
                return string.IsNullOrWhiteSpace(channelGroup);

            if (string.IsNullOrWhiteSpace(channelGroup))
                return false;

            foreach (var part in channelGroup.Split(';'))
            {
                if (string.Equals(part.Trim(), filterGroup, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private async Task<int> RefreshEPG()
        {
            if (!_service.EPGEnabled)
                return 0;

            _loggingService.Info($"RefreshEPG");

            if (Channels.Count == 0)
                return 0;

            var epgItemsCountRead = 0;
            bool semaphoreAcquired = false;
            try
            {
                var epg = await _service.GetEPG();

                await _semaphoreSlim.WaitAsync();
                semaphoreAcquired = true;

                MainThread.BeginInvokeOnMainThread(async () =>
                {
                    IsBusy = true;
                });

                if (epg != null)
                {
                    var channelsSnapshot = _channelsSnapshot;
                    var channelById = _channelById;

                    foreach (var channelItem in channelsSnapshot)
                    {
                        channelItem.ClearEPG();
                    }

                    foreach (var channelId in epg.Keys)
                    {
                        if (channelById.ContainsKey(channelId))
                        {
                            foreach (var epgItem in epg[channelId])
                            {
                                if (epgItem.Finish < DateTime.Now)
                                    continue;

                                channelById[channelId].AddEPGItem(epgItem);
                                epgItemsCountRead++;
                            }
                        }
                    }
                }
            }
            catch(Exception ex)
            {
                _loggingService.Error(ex, "Error while refreshing EPG");
            }
            finally
            {
                if (semaphoreAcquired)
                    _semaphoreSlim.Release();

                MainThread.BeginInvokeOnMainThread(async () =>
                {
                    foreach (var channelItem in _channelsSnapshot)
                    {
                        channelItem.NotifyEPGChange();
                    }

                    IsBusy = false;

                    OnPropertyChanged(nameof(IsBusy));
                    OnPropertyChanged(nameof(SelectedChannelEPGTitle));
                    OnPropertyChanged(nameof(SelectedChannelEPGProgress));
                    OnPropertyChanged(nameof(EPGProgressBackgroundColor));
                    OnPropertyChanged(nameof(SelectedChannelEPGTimeStart));
                    OnPropertyChanged(nameof(SelectedChannelEPGTimeFinish));

                    await UpdateSelectedChannelEPGDescription();

                });
            }

            _loggingService.Info($"RefreshEPG finished");

            return epgItemsCountRead;
        }

        private async Task AutoPlay()
        {
            _loggingService.Info("AutoPlay");

            if (String.IsNullOrEmpty(Config.AutoPlayChannelNumber) ||
                Config.AutoPlayChannelNumber == "-1")
                return;

            string channelNumber;

            if (Config.AutoPlayChannelNumber == "0")
            {
                if (string.IsNullOrEmpty(Config.LastChannelNumber))
                    return;

                channelNumber = Config.LastChannelNumber;
            } else
            {
                channelNumber = Config.AutoPlayChannelNumber;
            }

            var ch = await SelectChannelByNumber(channelNumber);
            if (ch != null)
            {
                await PlaySelectedChannel();
            }
        }

        private async Task ResetConnection()
        {
            _loggingService.Info("Reseting connection");

            await _semaphoreSlim.WaitAsync();

            IsBusy = true;

            try
            {
                if (_lastTVApi != Config.TVApi)
                {
                    _lastTVApi = Config.TVApi;
                    Config.ChannelFilterGroup = "*";
                    Config.ChannelFilterType = "*";
                    Config.ChannelFilterName = "";
                    Config.ShowOnlyFavouriteChannels = false;
                    Config.LastChannelNumber = null;
                    SelectedItemSafe = null;
                    _selectFirstChannelOnNextRefresh = true;
                    NotifyToolBarChange();
                }

                await _service.ResetConnection();
            }
            finally
            {
                IsBusy = false;

                _semaphoreSlim.Release();

                NotifyFontSizeChange();

                AppMessenger.Send(BaseViewModel.MSG_RefreshGUI, this);
            }
        }

        public void NotifyFontSizeChange()
        {
            _loggingService.Info($"NotifyFontSizeChange");

            OnPropertyChanged(nameof(FontSizeForChannel));
            OnPropertyChanged(nameof(FontSizeForChannelNumber));
            OnPropertyChanged(nameof(FontSizeForTime));
            OnPropertyChanged(nameof(FontSizeForNextTitle));
            OnPropertyChanged(nameof(FontSizeForTitle));
            OnPropertyChanged(nameof(FontSizeForDescription));
            OnPropertyChanged(nameof(FontSizeForChannelEPG));
            OnPropertyChanged(nameof(HeightForChannelNameRow));
            OnPropertyChanged(nameof(HeightForChannelEPGRow));
            OnPropertyChanged(nameof(HeightForTimeRow));
            OnPropertyChanged(nameof(HeightForNextTitleRow));
            OnPropertyChanged(nameof(FontSizeForInfoLabel));
            OnPropertyChanged(nameof(WidthForIcon));
            OnPropertyChanged(nameof(FontSizeForTimer));
        }

        public async Task PlaySelectedChannel()
        {
            var item = SelectedItemSafe;

            if (item == null)
                return;

            _loggingService.Info($"Playing selected channel {item.Name}");

            await Play(item);
        }

        public async Task<bool> CheckEmptyCredentials()
        {
            if (!_emptyCredentialsChecked && EmptyCredentials)
            {
                await _dialogService.ConfirmSingleButton(AppResources.EmptyCredentialsTitle +
                    Environment.NewLine +
                    Environment.NewLine +
                    AppResources.EmptyCredentialsMessage,
                    AppResources.AppTitle, AppResources.GoToSettings);

                _emptyCredentialsChecked = true;
                return true;
            }

            _emptyCredentialsChecked = true;
            return false;
        }

        public Microsoft.Maui.Graphics.Color TitleIconBackgroundColor
        {
            get
            {
                if (SelectedToolbarItemName == "ToolbarItemAbout")
                    return Microsoft.Maui.Graphics.Color.FromArgb("#005996");

                return Microsoft.Maui.Graphics.Colors.Transparent;
            }
        }

        public string ToolbarItemHelpIcon
        {
            get
            {
                if (SelectedToolbarItemName == "ToolbarItemHelp")
                    return "helpselected.png";

                return "help.png";
            }
        }

        public string ToolbarItemFilterIcon
        {
            get
            {
                if (SelectedToolbarItemName == "ToolbarItemFilter")
                    return "filterselected.png";

                return "filter.png";
            }
        }

        public string ToolbarItemQualityIcon
        {
            get
            {
                if (SelectedToolbarItemName == "ToolbarItemQuality")
                    return "qualityselected.png";

                return "quality.png";
            }
        }

        public string ToolbarItemInfoIcon
        {
            get
            {
                if (SelectedToolbarItemName == "ToolbarItemInfo")
                    return "menuselected.png";

                return "menu.png";
            }
        }

        public string ToolbarItemSettingsIcon
        {
            get
            {
                if (SelectedToolbarItemName == "ToolbarItemSettings")
                    return "settingsselected.png";

                return "settings.png";
            }
        }
    }
}
