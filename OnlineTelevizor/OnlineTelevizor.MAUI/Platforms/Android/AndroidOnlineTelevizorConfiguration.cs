using Android.Content;
using Android.OS.Storage;
using Newtonsoft.Json.Linq;
using OnlineTelevizor.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;

namespace OnlineTelevizor.Platforms.Android
{
    public class AndroidOnlineTelevizorConfiguration : CustomSharedPreferencesObject, IOnlineTelevizorConfiguration
    {
        private bool _debugMode = false;

        public string KUKIsn
        {
            get => GetPersistingSettingValue<string>("KUKIsn");
            set => SavePersistingSettingValue("KUKIsn", value);
        }

        public string O2TVUsername
        {
            get => GetPersistingSettingValue<string>("O2TVUsername");
            set => SavePersistingSettingValue("O2TVUsername", value);
        }

        public string O2TVPassword
        {
            get => GetPersistingSettingValue<string>("O2TVPassword");
            set => SavePersistingSettingValue("O2TVPassword", value);
        }

        public TVAPIEnum TVApi
        {
            get => (TVAPIEnum)GetPersistingSettingValue<int>("TVApi");
            set => SavePersistingSettingValue("TVApi", (int)value);
        }

        public string Username
        {
            get => GetPersistingSettingValue<string>("Username");
            set => SavePersistingSettingValue("Username", value);
        }

        public string Password
        {
            get => GetPersistingSettingValue<string>("Password");
            set => SavePersistingSettingValue("Password", value);
        }

        public string ChildLockPIN
        {
            get => GetPersistingSettingValue<string>("ChildLockPIN");
            set => SavePersistingSettingValue("ChildLockPIN", value);
        }

        public bool ShowLocked
        {
            get => GetPersistingSettingValue<bool>("ShowLocked");
            set => SavePersistingSettingValue("ShowLocked", value);
        }

        public bool ShowAdultChannels
        {
            get => GetPersistingSettingValue<bool>("ShowAdultChannels");
            set => SavePersistingSettingValue("ShowAdultChannels", value);
        }

        public bool InternalPlayer
        {
            get => !ExternalPlayer;
            set => ExternalPlayer = !value;
        }

        public bool InternalPlayerSwitchEnabled => true;

        private bool ExternalPlayer
        {
            get => GetPersistingSettingValue<bool>("ExternalPlayer");
            set => SavePersistingSettingValue("ExternalPlayer", value);
        }

        public bool Fullscreen
        {
            get => GetPersistingSettingValue<bool>("Fullscreen");
            set => SavePersistingSettingValue("Fullscreen", value);
        }

        public bool FullscreenSwitchEnabled => true;

        public bool PlayOnBackground
        {
            get => GetPersistingSettingValue<bool>("PlayOnBackground");
            set => SavePersistingSettingValue("PlayOnBackground", value);
        }

        public bool PlayOnBackgroundSwitchEnabled => true;

        public bool SDCardOptionsEnabled => true;

        public string LastChannelNumber
        {
            get => GetPersistingSettingValue<string>("LastChannelNumber");
            set => SavePersistingSettingValue("LastChannelNumber", value);
        }

        public string AutoPlayChannelNumber
        {
            get
            {
                var channelNumber = GetPersistingSettingValue<string>("AutoPlayChannelNumber");
                return string.IsNullOrEmpty(channelNumber) ? "-1" : channelNumber;
            }
            set => SavePersistingSettingValue("AutoPlayChannelNumber", value);
        }

        public bool DebugMode
        {
            get => _debugMode;
            set => _debugMode = value;
        }

        public AppFontSizeEnum AppFontSize
        {
            get => (AppFontSizeEnum)GetPersistingSettingValue<int>("AppFontSize");
            set => SavePersistingSettingValue("AppFontSize", (int)value);
        }

        public string StreamQuality
        {
            get => GetPersistingSettingValue<string>("StreamQuality");
            set => SavePersistingSettingValue("StreamQuality", value);
        }

        public string ChannelFilterGroup
        {
            get => GetPersistingSettingValue<string>("ChannelGroup");
            set => SavePersistingSettingValue("ChannelGroup", value);
        }

        public string ChannelFilterType
        {
            get => GetPersistingSettingValue<string>("ChannelType");
            set => SavePersistingSettingValue("ChannelType", value);
        }

        public string ChannelFilterName
        {
            get => GetPersistingSettingValue<string>("ChannelFilterName");
            set => SavePersistingSettingValue("ChannelFilterName", value);
        }

        public string DeviceId
        {
            get => GetPersistingSettingValue<string>("DeviceId");
            set => SavePersistingSettingValue("DeviceId", value);
        }

        public string DevicePassword
        {
            get => GetPersistingSettingValue<string>("DevicePassword");
            set => SavePersistingSettingValue("DevicePassword", value);
        }

        private static T GetTypedJObject<T>(JObject obj, string paramName)
        {
            if (obj != null && obj.TryGetValue(paramName, out var token))
            {
                return token.Value<T>();
            }

            return default;
        }

        public bool EmptyCredentials =>
            string.IsNullOrEmpty(Username) &&
            string.IsNullOrEmpty(Password) &&
            string.IsNullOrEmpty(KUKIsn) &&
            string.IsNullOrEmpty(O2TVUsername) &&
            string.IsNullOrEmpty(O2TVPassword);

        private string InternalStorageDirectory
        {
            get
            {
                var context = global::Android.App.Application.Context;
                try
                {
                    var pathToExternalMediaDirs = context.GetExternalMediaDirs();
                    if (pathToExternalMediaDirs == null || pathToExternalMediaDirs.Length == 0)
                        throw new DirectoryNotFoundException();

                    return pathToExternalMediaDirs[0].AbsolutePath;
                }
                catch
                {
                    var dir = context.GetExternalFilesDir(Environment.SpecialFolder.MyDocuments.ToString())
                              ?? context.GetExternalFilesDir(string.Empty);
                    return dir?.AbsolutePath ?? context.FilesDir.AbsolutePath;
                }
            }
        }

        public string SDCardPath
        {
            get => GetPersistingSettingValue<string>("SDCardPath");
            set => SavePersistingSettingValue("SDCardPath", value);
        }

        public string SDCardPathUri
        {
            get => GetPersistingSettingValue<string>("SDCardPathUri");
            set => SavePersistingSettingValue("SDCardPathUri", value);
        }

        public string OutputDirectory
        {
            get
            {
                if (!WriteToSDCard)
                    return InternalStorageDirectory;

                if (!string.IsNullOrEmpty(SDCardPath))
                    return SDCardPath;

                var externalPath = string.Empty;
                var context = global::Android.App.Application.Context;

                try
                {
                    var storageManager = (StorageManager)context.GetSystemService(Context.StorageService);
                    if (OperatingSystem.IsAndroidVersionAtLeast(30) && storageManager != null)
                    {
                        foreach (var volume in storageManager.StorageVolumes)
                        {
                            if (volume.IsPrimary || volume.IsEmulated || !volume.IsRemovable)
                                continue;

                            if (volume.Directory != null)
                            {
                                externalPath = volume.Directory.AbsolutePath;
                                break;
                            }
                        }
                    }
                }
                catch
                {
                    var dirs = context.GetExternalFilesDirs(null);
                    if (dirs != null)
                    {
                        foreach (var dir in dirs)
                        {
                            if (dir == null || dir.ToString().StartsWith("/storage/emulated/"))
                                continue;

                            externalPath = dir.ToString();
                            break;
                        }
                    }
                }

                return externalPath;
            }
        }

        public long UsableSpace
        {
            get
            {
                try
                {
                    return global::Android.OS.Environment.ExternalStorageDirectory?.UsableSpace ?? -1;
                }
                catch
                {
                    return -1;
                }
            }
        }

        public List<string> FavouriteChannelNames
        {
            get
            {
                var raw = GetPersistingSettingValue<string>("FavouriteChannelNames");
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
                SavePersistingSettingValue("FavouriteChannelNames", string.Join(";", parts));
            }
        }

        public bool ShowOnlyFavouriteChannels
        {
            get => GetPersistingSettingValue<bool>("ShowOnlyFavouriteChannels");
            set => SavePersistingSettingValue("ShowOnlyFavouriteChannels", value);
        }

        public bool WriteToSDCard
        {
            get => GetPersistingSettingValue<bool>("WriteToSDCard");
            set => SavePersistingSettingValue("WriteToSDCard", value);
        }

        public string DefaultConfigurationFileName =>
            Path.Join(InternalStorageDirectory, "OnlineTelevizor.configuration.json");

        public bool? TryLoadConfiguration()
        {
            try
            {
                string credentials = File.ReadAllText(DefaultConfigurationFileName);
                var credentialsJson = JObject.Parse(credentials);

                if (credentialsJson.TryGetValue("SledovaniTV", out var sledovaniTVToken) && sledovaniTVToken is JObject stvObj)
                {
                    Username = GetTypedJObject<string>(stvObj, "username");
                    Password = GetTypedJObject<string>(stvObj, "password");
                    DeviceId = GetTypedJObject<string>(stvObj, "deviceid");
                    DevicePassword = GetTypedJObject<string>(stvObj, "deviceauth");
                }

                if (credentialsJson.TryGetValue("O2TV", out var o2TVToken) && o2TVToken is JObject o2Obj)
                {
                    O2TVUsername = GetTypedJObject<string>(o2Obj, "username");
                    O2TVPassword = GetTypedJObject<string>(o2Obj, "password");
                }

                if (credentialsJson.TryGetValue("KUKI", out var kukiToken) && kukiToken is JObject kukiObj)
                {
                    KUKIsn = GetTypedJObject<string>(kukiObj, "KUKIsn");
                }

                if (credentialsJson.GetValue("internalPlayer") != null)
                    InternalPlayer = GetTypedJObject<bool>(credentialsJson, "internalPlayer");

                if (credentialsJson.GetValue("playOnBackground") != null)
                    PlayOnBackground = GetTypedJObject<bool>(credentialsJson, "playOnBackground");

                if (credentialsJson.GetValue("fullscreen") != null)
                    Fullscreen = GetTypedJObject<bool>(credentialsJson, "fullscreen");

                var tvApiAsString = GetTypedJObject<string>(credentialsJson, "TVAPI");
                if (!string.IsNullOrEmpty(tvApiAsString) && Enum.TryParse<TVAPIEnum>(tvApiAsString, out var api))
                {
                    TVApi = api;
                }

                var fontSizeAsString = GetTypedJObject<string>(credentialsJson, "fontSize");
                if (!string.IsNullOrEmpty(fontSizeAsString) && Enum.TryParse<AppFontSizeEnum>(fontSizeAsString, out var fs))
                {
                    AppFontSize = fs;
                }

                if (credentialsJson.TryGetValue("Demo", out var demoToken) && demoToken is JObject demoObj)
                {
                    DemoCustomChannelUrl = GetTypedJObject<string>(demoObj, "url");
                    DemoCustomChannelName = GetTypedJObject<string>(demoObj, "name");
                    DemoCustomChannelType = GetTypedJObject<string>(demoObj, "type");
                }

                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
                return false;
            }
        }

        public bool IsRunningOnTV { get; set; } = false;

        public int RemoteAccessServicePort
        {
            get
            {
                var port = GetPersistingSettingValue<int>("RemoteAccessServicePort");
                return port == default ? 49152 : port;
            }
            set => SavePersistingSettingValue("RemoteAccessServicePort", value);
        }

        public string RemoteAccessServiceSecurityKey
        {
            get
            {
                var key = GetPersistingSettingValue<string>("RemoteAccessServiceSecurityKey");
                return key == default ? "OnlineTelevizor" : key;
            }
            set => SavePersistingSettingValue("RemoteAccessServiceSecurityKey", value);
        }

        public string RemoteAccessServiceIP
        {
            get
            {
                var ip = GetPersistingSettingValue<string>("RemoteAccessServiceIP");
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
            set => SavePersistingSettingValue("RemoteAccessServiceIP", value);
        }

        public bool AllowRemoteAccessService
        {
            get => GetPersistingSettingValue<bool>("AllowRemoteAccessService");
            set => SavePersistingSettingValue("AllowRemoteAccessService", value);
        }

        public string DemoCustomChannelUrl
        {
            get => GetPersistingSettingValue<string>("DemoCustomChannelUrl");
            set => SavePersistingSettingValue("DemoCustomChannelUrl", value);
        }

        public string DemoCustomChannelName
        {
            get => GetPersistingSettingValue<string>("DemoCustomChannelName");
            set => SavePersistingSettingValue("DemoCustomChannelName", value);
        }

        public string DemoCustomChannelType
        {
            get => GetPersistingSettingValue<string>("DemoCustomChannelType");
            set => SavePersistingSettingValue("DemoCustomChannelType", value);
        }
    }
}
