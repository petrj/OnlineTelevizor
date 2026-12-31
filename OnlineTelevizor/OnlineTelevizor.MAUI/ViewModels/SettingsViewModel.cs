using LoggerService;
using OnlineTelevizor.Models;
using OnlineTelevizor.Resources.Strings;
using OnlineTelevizor.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using System.Collections.ObjectModel;
using System.Reflection;
using Microsoft.Maui.ApplicationModel;
using OnlineTelevizor.Views;

namespace OnlineTelevizor.ViewModels
{
    public class SettingsViewModel : BaseViewModel
    {
        private bool _isPruchased;
        private bool _requestWriteToSDCardDisabled = false;
        private bool _showSledovaniPairedDevice = false;
        private TVService _service;
        private List<LanguageOption> _languageOptions;
        private LanguageOption _selectedLanguage;

        public Command StopStreamCommand { get; set; }
        public Command DeactivateSledovaniTVDeviceCommand { get; set; }

        public Command AboutCommand { get; set; }

        public ObservableCollection<ChannelItem> AutoPlayChannels { get; set; } = new ObservableCollection<ChannelItem>();

        private ChannelItem _selectedChannelItem;

        public SettingsViewModel(ILoggingService loggingService, IOnlineTelevizorConfiguration config, IDialogService dialogService, TVService service)
            : base(loggingService, config, dialogService)
        {
            _service = service;
            _loggingService = loggingService;
            _dialogService = dialogService;
            Config = config;

            StopStreamCommand = new Command(async () => await StopStream());
            DeactivateSledovaniTVDeviceCommand = new Command(async () => await DeactivateSledovaniTVDevice());
            AboutCommand = new Command(async () => await About());

            _languageOptions = LocalizationHelper.GetLanguageOptions();
            var savedLang = config.AppLanguage ?? string.Empty;
            _selectedLanguage = _languageOptions.Find(l => string.Equals(l.Code, savedLang, StringComparison.OrdinalIgnoreCase))
                ?? _languageOptions[0];
        }

        public string AppVersion { get; set; } = String.Empty;

        public string FontSizeForCaption
        {
            get
            {
                return GetScaledSize(14).ToString();
            }
        }

        public bool IsFullScreen
        {
            get
            {
                return Config.Fullscreen;
            }
            set
            {
                Config.Fullscreen = value;
                if (value)
                {
                    AppMessenger.Send(BaseViewModel.MSG_EnableFullScreen, this);
                }
                else
                {
                    AppMessenger.Send(BaseViewModel.MSG_DisableFullScreen, this);
                }

                OnPropertyChanged(nameof(IsFullScreen));
            }
        }

        public string FontSizeForText
        {
            get
            {
                return GetScaledSize(11).ToString();
            }
        }

        public string FontSizeForEntry
        {
            get
            {
                return GetScaledSize(14).ToString();
            }
        }

        public string FontSizeForPicker
        {
            get
            {
                return GetScaledSize(12).ToString();
            }
        }

        public string SledovaniTVDeviceID
        {
            get
            {
                return Config.DeviceId;
            }
            set
            {
                Config.DeviceId = value;
                OnPropertyChanged(nameof(SledovaniTVDeviceID));
            }
        }

        public string SledovaniTVDevicePassword
        {
            get
            {
                return Config.DevicePassword;
            }
            set
            {
                Config.DevicePassword = value;
                OnPropertyChanged(nameof(SledovaniTVDevicePassword));
            }
        }

        public void NotifyFontSizeChange()
        {
            OnPropertyChanged(nameof(FontSizeForCaption));
            OnPropertyChanged(nameof(FontSizeForEntry));
            OnPropertyChanged(nameof(FontSizeForPicker));
            OnPropertyChanged(nameof(FontSizeForText));
        }

        public void NotifySledovaniTVDeviceIChange()
        {
            OnPropertyChanged(nameof(SledovaniTVDeviceID));
            OnPropertyChanged(nameof(SledovaniTVDevicePassword));
        }

        public void FillAutoPlayChannels(ObservableCollection<ChannelItem> channels = null)
        {
            AutoPlayChannels.Clear();

            var first = new ChannelItem()
            {
                Name = AppResources.SettingsAutoPlayNone,
                ChannelNumber = "-1"
            };
            var second = new ChannelItem()
            {
                Name = AppResources.SettingsAutoPlayLast,
                ChannelNumber = "0"
            };

            AutoPlayChannels.Add(first);
            AutoPlayChannels.Add(second);

            var anythingSelected = false;

            foreach (var ch in channels)
            {
                AutoPlayChannels.Add(ch);

                if (ch.ChannelNumber == Config.AutoPlayChannelNumber)
                {
                    anythingSelected = true;
                    SelectedChannelItem = ch;
                }
            }

            if (!anythingSelected)
            {
                if (Config.AutoPlayChannelNumber == "0")
                {
                    SelectedChannelItem = second;
                }
                else
                {
                    SelectedChannelItem = first;
                }
            }

            OnPropertyChanged(nameof(AutoPlayChannels));
        }

        protected async Task StopStream()
        {
            await _service.StopStream();
        }

        protected async Task DeactivateSledovaniTVDevice()
        {
            if (await _dialogService.Confirm(AppResources.ConfirmDeactivateDevice))
            {
                SledovaniTVDeviceID = string.Empty;
                SledovaniTVDevicePassword = string.Empty;

                OnPropertyChanged(nameof(SledovaniTVPaired));
                OnPropertyChanged(nameof(ShowUnpairButton));

                ShowSledovaniPairedDevice = false;
            };
        }

        protected async Task About()
        {
            var uri = new Uri("https://onlinetelevizor.petrjanousek.net");
            await Browser.OpenAsync(uri, BrowserLaunchMode.SystemPreferred);
        }

        public int TVAPIIndex
        {
            get
            {
                return Config.TVApi switch
                {
                    TVAPIEnum.FreeTV => 0,
                    TVAPIEnum.IPTVOrg => 1,
                    TVAPIEnum.SledovaniTV => 2,
                    TVAPIEnum.KUKI => 3,
                    TVAPIEnum.CesnetIcecast => 4,
                    TVAPIEnum.CzechStreams => 5,
                    _ => 0
                };
            }
            set
            {
                Config.TVApi = value switch
                {
                    0 => TVAPIEnum.FreeTV,
                    1 => TVAPIEnum.IPTVOrg,
                    2 => TVAPIEnum.SledovaniTV,
                    3 => TVAPIEnum.KUKI,
                    4 => TVAPIEnum.CesnetIcecast,
                    5 => TVAPIEnum.CzechStreams,
                    _ => TVAPIEnum.FreeTV
                };

                OnPropertyChanged(nameof(TVAPIIndex));
                OnPropertyChanged(nameof(IsFreeTVVisible));
                OnPropertyChanged(nameof(IsIPTVOrgVisible));
                OnPropertyChanged(nameof(IsSledovaniTVVisible));
                OnPropertyChanged(nameof(IsKUKITVVisible));
                OnPropertyChanged(nameof(IsO2TVVisible));
                OnPropertyChanged(nameof(IsCesnetIcecastVisible));
                OnPropertyChanged(nameof(IsCzechStreamsVisible));
            }
        }

        public bool IsFreeTVVisible
        {
            get
            {
                return Config.TVApi == TVAPIEnum.FreeTV;
            }
        }

        public bool IsCesnetIcecastVisible
        {
            get
            {
                return Config.TVApi == TVAPIEnum.CesnetIcecast;
            }
        }

        public bool IsCzechStreamsVisible
        {
            get
            {
                return Config.TVApi == TVAPIEnum.CzechStreams;
            }
        }

        public bool IsIPTVOrgVisible
        {
            get
            {
                return Config.TVApi == TVAPIEnum.IPTVOrg;
            }
        }

        public bool IsSledovaniTVVisible
        {
            get
            {
                return Config.TVApi == TVAPIEnum.SledovaniTV;
            }
        }

        public bool IsKUKITVVisible
        {
            get
            {
                return Config.TVApi == TVAPIEnum.KUKI;
            }
        }

        public bool IsO2TVVisible
        {
            get
            {
                return Config.TVApi == TVAPIEnum.O2TV;
            }
        }

        public List<LanguageOption> LanguageOptions => _languageOptions;

        public LanguageOption SelectedLanguage
        {
            get => _selectedLanguage;
            set
            {
                if (value == null || _selectedLanguage == value)
                    return;

                _selectedLanguage = value;
                var newCode = value.Code ?? string.Empty;
                var previousCode = Config.AppLanguage ?? string.Empty;

                OnPropertyChanged(nameof(SelectedLanguage));

                if (!string.Equals(newCode, previousCode, StringComparison.OrdinalIgnoreCase))
                {
                    Config.AppLanguage = newCode;
                    LocalizationHelper.ApplyLanguage(newCode);
                    _ = PromptRestartForLanguageChangeAsync();
                }
            }
        }

        private async Task PromptRestartForLanguageChangeAsync()
        {
            if (await _dialogService.Confirm(AppResources.ConfirmRestartAfterSettings))
            {
                AppMessenger.Send(BaseViewModel.MSG_StopPlayInternalNotificationAndQuit, this);
            }
        }

        public List<string> FontSizeOptions => new List<string>
        {
            AppResources.FontSizeNormal,
            AppResources.FontSizeIncreased,
            AppResources.FontSizeLarge,
            AppResources.FontSizeLargePlus,
            AppResources.FontSizeHuge,
            AppResources.FontSizeHugePlus
        };

        public int AppFontSizeIndex
        {
            get
            {
                return (int)Config.AppFontSize;
            }
            set
            {
                Config.AppFontSize = (AppFontSizeEnum)value;

                OnPropertyChanged(nameof(AppFontSizeIndex));

                NotifyFontSizeChange();
            }
        }

        public bool ShowAdultChannels
        {
            get
            {
                return Config.ShowAdultChannels;
            }
            set
            {
                Config.ShowAdultChannels = value;
                OnPropertyChanged(nameof(IsPINShowed));
            }
        }

        public bool SledovaniTVPaired
        {
            get
            {
                return !(String.IsNullOrEmpty(Config.DeviceId)) &&
                        !(String.IsNullOrEmpty(Config.DevicePassword));
            }
        }

        public bool ShowSledovaniPairedDevice
        {
            get
            {
                return _showSledovaniPairedDevice;
            }
            set
            {
                _showSledovaniPairedDevice = value;
                OnPropertyChanged(nameof(ShowSledovaniPairedDevice));
                OnPropertyChanged(nameof(ShowUnpairButton));
            }
        }

        public bool ShowUnpairButton
        {
            get
            {
                return SledovaniTVPaired && ShowSledovaniPairedDevice;
            }
        }

        public bool IsPINShowed
        {
            get
            {
                return Config.ShowAdultChannels;
            }
        }

        public ChannelItem SelectedChannelItem
        {
            get
            {
                return _selectedChannelItem;
            }
            set
            {
                _selectedChannelItem = value;

                if (value != null)
                    Config.AutoPlayChannelNumber = value.ChannelNumber;

                OnPropertyChanged(nameof(SelectedChannelItem));
            }
        }

        public bool AllowRemoteAccessService
        {
            get
            {
                return Config.AllowRemoteAccessService;
            }
            set
            {
                Config.AllowRemoteAccessService = value;

                NotifyConfigChanged();
            }
        }

        public void RequestWriteToSDCard()
        {
            if (_requestWriteToSDCardDisabled)
                return;

            _loggingService.Info("RequestWriteToSDCard");

            // automatically diable write to sd card until permissions granted
            Config.WriteToSDCard = false;

            // check SD card permissions
            AppMessenger.Send(BaseViewModel.MSG_RequestSDCardPermissions, this);

            NotifyConfigChanged();
        }

        public void AllowWriteToSDCard(string path)
        {
            _loggingService.Info($"AllowWriteToSDCard: {path}");

            try
            {
                _requestWriteToSDCardDisabled = true;

                Config.WriteToSDCard = true;
                Config.SDCardPath = path; // Android11 stores path to SD Card folder here

                NotifyConfigChanged();
            } finally
            {
                _requestWriteToSDCardDisabled = false;
            }
        }

        public void NotifyConfigChanged()
        {
            OnPropertyChanged(nameof(Config));
        }
    }
}
