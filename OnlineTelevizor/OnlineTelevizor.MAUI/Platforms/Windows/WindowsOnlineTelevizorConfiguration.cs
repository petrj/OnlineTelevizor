using LoggerService;
using Microsoft.Maui.Storage;
using OnlineTelevizor.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;

namespace OnlineTelevizor.Platforms.Windows
{
    public class WindowsOnlineTelevizorConfiguration : IOnlineTelevizorConfiguration
    {
        private bool _debugMode = false;

        protected void SaveSettingValue<T>(string key, T value)
        {
            try
            {
                if (typeof(T) == typeof(string))
                    Preferences.Default.Set(key, value as string);
                else if (typeof(T) == typeof(bool))
                    Preferences.Default.Set(key, Convert.ToBoolean(value));
                else if (typeof(T) == typeof(int))
                    Preferences.Default.Set(key, Convert.ToInt32(value));
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        protected T GetSettingValue<T>(string key)
        {
            try
            {
                if (typeof(T) == typeof(string))
                    return (T)(object)Preferences.Default.Get<string>(key, null);
                if (typeof(T) == typeof(bool))
                    return (T)(object)Preferences.Default.Get<bool>(key, false);
                if (typeof(T) == typeof(int))
                    return (T)(object)Preferences.Default.Get<int>(key, 0);
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }

            return default;
        }

        public string KUKIsn
        {
            get => GetSettingValue<string>("KUKIsn");
            set => SaveSettingValue("KUKIsn", value);
        }

        public string O2TVUsername
        {
            get => GetSettingValue<string>("O2TVUsername");
            set => SaveSettingValue("O2TVUsername", value);
        }

        public string O2TVPassword
        {
            get => GetSettingValue<string>("O2TVPassword");
            set => SaveSettingValue("O2TVPassword", value);
        }

        public TVAPIEnum TVApi
        {
            get => (TVAPIEnum)GetSettingValue<int>("TVApi");
            set => SaveSettingValue("TVApi", (int)value);
        }

        public string Username
        {
            get => GetSettingValue<string>("Username");
            set => SaveSettingValue("Username", value);
        }

        public string Password
        {
            get => GetSettingValue<string>("Password");
            set => SaveSettingValue("Password", value);
        }

        public string ChildLockPIN
        {
            get => GetSettingValue<string>("ChildLockPIN");
            set => SaveSettingValue("ChildLockPIN", value);
        }

        public bool ShowLocked
        {
            get => GetSettingValue<bool>("ShowLocked");
            set => SaveSettingValue("ShowLocked", value);
        }

        public bool ShowAdultChannels
        {
            get => GetSettingValue<bool>("ShowAdultChannels");
            set => SaveSettingValue("ShowAdultChannels", value);
        }

        public bool InternalPlayer
        {
            get => !GetSettingValue<bool>("ExternalPlayer");
            set => SaveSettingValue("ExternalPlayer", !value);
        }

        public bool InternalPlayerSwitchEnabled => true;

        public bool FullscreenSwitchEnabled => true;

        public bool Fullscreen
        {
            get => GetSettingValue<bool>("Fullscreen");
            set => SaveSettingValue("Fullscreen", value);
        }

        public bool PlayOnBackground
        {
            get => false;
            set { }
        }

        public bool PlayOnBackgroundSwitchEnabled => false;

        public string LastChannelNumber
        {
            get => GetSettingValue<string>("LastChannelNumber");
            set => SaveSettingValue("LastChannelNumber", value);
        }

        public string AutoPlayChannelNumber
        {
            get
            {
                var channelNumber = GetSettingValue<string>("AutoPlayChannelNumber");
                return string.IsNullOrEmpty(channelNumber) ? "-1" : channelNumber;
            }
            set => SaveSettingValue("AutoPlayChannelNumber", value);
        }

        public bool EnableLogging
        {
            get => GetSettingValue<bool>("EnableLogging");
            set => SaveSettingValue("EnableLogging", value);
        }

        public bool DebugMode
        {
            get => _debugMode;
            set => _debugMode = value;
        }

        public AppFontSizeEnum AppFontSize
        {
            get => (AppFontSizeEnum)GetSettingValue<int>("AppFontSize");
            set => SaveSettingValue("AppFontSize", (int)value);
        }

        public LoggingLevelEnum LoggingLevel
        {
            get
            {
                var index = GetSettingValue<int>("LoggingLevel");
                if (index == 0)
                    index = 9; // default is error
                return (LoggingLevelEnum)index;
            }
            set => SaveSettingValue("LoggingLevel", (int)value);
        }

        public string StreamQuality
        {
            get => GetSettingValue<string>("StreamQuality");
            set => SaveSettingValue("StreamQuality", value);
        }

        public string ChannelFilterGroup
        {
            get => GetSettingValue<string>("ChannelGroup");
            set => SaveSettingValue("ChannelGroup", value);
        }

        public string ChannelFilterType
        {
            get => GetSettingValue<string>("ChannelType");
            set => SaveSettingValue("ChannelType", value);
        }

        public string ChannelFilterName
        {
            get => GetSettingValue<string>("ChannelFilterName");
            set => SaveSettingValue("ChannelFilterName", value);
        }

        public string DeviceId
        {
            get => GetSettingValue<string>("DeviceId");
            set => SaveSettingValue("DeviceId", value);
        }

        public string DevicePassword
        {
            get => GetSettingValue<string>("DevicePassword");
            set => SaveSettingValue("DevicePassword", value);
        }

        public string OutputDirectory => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        public List<string> FavouriteChannelNames
        {
            get
            {
                var raw = GetSettingValue<string>("FavouriteChannelNames");
                var res = new List<string>();
                if (!string.IsNullOrEmpty(raw))
                    res.AddRange(raw.Split(';'));
                return res;
            }
            set
            {
                var parts = new List<string>();
                foreach (var channelName in value)
                {
                    if (!string.IsNullOrEmpty(channelName))
                        parts.Add(channelName.Replace(";", ","));
                }
                SaveSettingValue("FavouriteChannelNames", string.Join(";", parts));
            }
        }

        public bool ShowOnlyFavouriteChannels
        {
            get => GetSettingValue<bool>("ShowOnlyFavouriteChannels");
            set => SaveSettingValue("ShowOnlyFavouriteChannels", value);
        }

        public long UsableSpace
        {
            get
            {
                try
                {
                    var path = OutputDirectory;
                    if (string.IsNullOrEmpty(path))
                        return -1;

                    var root = Path.GetPathRoot(path);
                    if (string.IsNullOrEmpty(root))
                        return -1;

                    var drive = new DriveInfo(root);
                    return drive.AvailableFreeSpace;
                }
                catch
                {
                    return -1;
                }
            }
        }

        public bool IsRunningOnTV
        {
            get => false;
            set { }
        }

        public int RemoteAccessServicePort
        {
            get
            {
                var port = GetSettingValue<int>("RemoteAccessServicePort");
                return port == default ? 49152 : port;
            }
            set => SaveSettingValue("RemoteAccessServicePort", value);
        }

        public string RemoteAccessServiceSecurityKey
        {
            get
            {
                var key = GetSettingValue<string>("RemoteAccessServiceSecurityKey");
                return key == default ? "OnlineTelevizor" : key;
            }
            set => SaveSettingValue("RemoteAccessServiceSecurityKey", value);
        }

        public bool AllowRemoteAccessService
        {
            get => GetSettingValue<bool>("AllowRemoteAccessService");
            set => SaveSettingValue("AllowRemoteAccessService", value);
        }

        public string RemoteAccessServiceIP
        {
            get
            {
                var ip = GetSettingValue<string>("RemoteAccessServiceIP");
                if (ip == default)
                {
                    try
                    {
                        var ipHostInfo = Dns.GetHostEntry(Dns.GetHostName());
                        ip = ipHostInfo.AddressList[0].ToString();
                    }
                    catch
                    {
                        ip = "192.168.1.10";
                    }
                }
                return ip;
            }
            set => SaveSettingValue("RemoteAccessServiceIP", value);
        }

        public string DemoCustomChannelUrl
        {
            get => GetSettingValue<string>("DemoCustomChannelUrl");
            set => SaveSettingValue("DemoCustomChannelUrl", value);
        }

        public string DemoCustomChannelName
        {
            get => GetSettingValue<string>("DemoCustomChannelName");
            set => SaveSettingValue("DemoCustomChannelName", value);
        }

        public string DemoCustomChannelType
        {
            get => GetSettingValue<string>("DemoCustomChannelType");
            set => SaveSettingValue("DemoCustomChannelType", value);
        }

        public bool WriteToSDCard
        {
            get => false;
            set { }
        }

        public string SDCardPath
        {
            get => null;
            set { }
        }

        public string SDCardPathUri
        {
            get => null;
            set { }
        }

        public bool SDCardOptionsEnabled => false;
    }
}
