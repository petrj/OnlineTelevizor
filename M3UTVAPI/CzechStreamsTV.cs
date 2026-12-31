using LoggerService;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using TVAPI;

namespace M3UTVAPI
{
    public class CzechStreamsTV : ITVAPI
    {
        public const string DefaultUrl = "http://www.petrjanousek.net/iradio/stations.json";

        private static readonly HttpClient _httpClient = CreateHttpClient();

        private readonly ILoggingService _log;
        private string _stationsUrl;
        private StatusEnum _status;
        private List<Channel> _cachedChannels;
        private DateTime _cachedChannelsRefreshTime = DateTime.MinValue;

        public CzechStreamsTV(ILoggingService loggingService, string stationsUrl = DefaultUrl)
        {
            _log = loggingService;
            _stationsUrl = string.IsNullOrWhiteSpace(stationsUrl) ? DefaultUrl : stationsUrl.Trim();
            _status = StatusEnum.Logged;
        }

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(30)
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("OnlineTelevizor/1.0");
            return client;
        }

        public DeviceConnection Connection => new DeviceConnection();

        public bool EPGEnabled => false;

        public bool SubtitlesEnabled => false;

        public bool QualityFilterEnabled => false;

        public bool AdultLockEnabled => false;

        public StatusEnum Status => _status;

        public string LastErrorDescription { get; private set; } = string.Empty;

        public async Task<List<Channel>> GetChannels(string quality = null)
        {
            if (string.IsNullOrWhiteSpace(_stationsUrl))
            {
                _status = StatusEnum.EmptyCredentials;
                LastErrorDescription = "Stations URL is empty.";
                return new List<Channel>();
            }

            if (_cachedChannels != null &&
                (DateTime.UtcNow - _cachedChannelsRefreshTime) < TimeSpan.FromMinutes(15))
            {
                _status = StatusEnum.Logged;
                return _cachedChannels;
            }

            try
            {
                _log?.Info($"Downloading Czech streams JSON from {_stationsUrl}");
                var json = await _httpClient.GetStringAsync(_stationsUrl).ConfigureAwait(false);
                var channels = ParseStationsJson(json);

                _cachedChannels = channels;
                _cachedChannelsRefreshTime = DateTime.UtcNow;
                _status = StatusEnum.Logged;
                LastErrorDescription = string.Empty;

                _log?.Info($"Loaded {channels.Count} channels from Czech streams");
                return channels;
            }
            catch (Exception ex)
            {
                _log?.Error(ex, $"Error loading Czech streams from {_stationsUrl}");
                _status = StatusEnum.ConnectionNotAvailable;
                LastErrorDescription = ex.Message;
                return new List<Channel>();
            }
        }

        public static List<Channel> ParseStationsJson(string json)
        {
            var channels = new List<Channel>();
            if (string.IsNullOrWhiteSpace(json))
                return channels;

            var stations = JArray.Parse(json);
            int index = 0;

            foreach (var station in stations)
            {
                var stationName = station["name"]?.ToString()?.Trim();
                if (!(station["streams"] is JArray streams))
                    continue;

                foreach (var stream in streams)
                {
                    var url = stream["url"]?.ToString()?.Trim();
                    if (string.IsNullOrEmpty(url))
                        continue;

                    index++;
                    var streamName = stream["name"]?.ToString()?.Trim();

                    string displayName;
                    if (!string.IsNullOrEmpty(stationName) && !string.IsNullOrEmpty(streamName))
                        displayName = $"{stationName} ({streamName})";
                    else if (!string.IsNullOrEmpty(stationName))
                        displayName = stationName;
                    else if (!string.IsNullOrEmpty(streamName))
                        displayName = streamName;
                    else
                        displayName = url;

                    var id = index.ToString();
                    channels.Add(new Channel
                    {
                        Id = id,
                        ChannelNumber = id,
                        EPGId = id,
                        Name = displayName,
                        Url = url,
                        Group = stationName ?? string.Empty,
                        Type = "radio",
                        Locked = "none"
                    });
                }
            }

            return channels;
        }

        public Task<Dictionary<string, List<EPGItem>>> GetChannelsEPG()
        {
            return Task.FromResult(new Dictionary<string, List<EPGItem>>());
        }

        public Task<List<EPGItem>> GetEPG()
        {
            return Task.FromResult(new List<EPGItem>());
        }

        public Task<string> GetEPGItemDescription(EPGItem epgItem)
        {
            return Task.FromResult(string.Empty);
        }

        public Task<List<Quality>> GetStreamQualities()
        {
            return Task.FromResult(new List<Quality>
            {
                new Quality { Id = "1", Name = "Standard" }
            });
        }

        public Task Lock() => Task.CompletedTask;

        public Task Login(bool force = false)
        {
            if (force)
            {
                _cachedChannels = null;
                _cachedChannelsRefreshTime = DateTime.MinValue;
            }

            _status = string.IsNullOrWhiteSpace(_stationsUrl)
                ? StatusEnum.EmptyCredentials
                : StatusEnum.Logged;

            return Task.CompletedTask;
        }

        public void ResetConnection()
        {
            _cachedChannels = null;
            _cachedChannelsRefreshTime = DateTime.MinValue;
            _status = string.IsNullOrWhiteSpace(_stationsUrl)
                ? StatusEnum.EmptyCredentials
                : StatusEnum.Logged;
        }

        public void SetConnection(string deviceId, string password)
        {
            if (!string.IsNullOrWhiteSpace(deviceId))
                _stationsUrl = deviceId.Trim();

            _status = string.IsNullOrWhiteSpace(_stationsUrl)
                ? StatusEnum.EmptyCredentials
                : StatusEnum.Logged;
        }

        public void SetCredentials(string username, string password, string childLockPIN = null)
        {
        }

        public Task Stop() => Task.CompletedTask;

        public Task Unlock() => Task.CompletedTask;
    }
}
