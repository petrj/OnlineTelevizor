using LoggerService;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using TVAPI;

namespace M3UTVAPI
{
    public class IcecastTV : ITVAPI
    {
        public const string CesnetIcecastUrl = "https://amp.cesnet.cz:8443/status-json.xsl";

        private static readonly HttpClient _httpClient = CreateHttpClient();

        private readonly ILoggingService _log;
        private string _statusUrl;
        private StatusEnum _status;
        private List<Channel> _cachedChannels;
        private DateTime _cachedChannelsRefreshTime = DateTime.MinValue;

        public IcecastTV(ILoggingService loggingService, string statusUrl = CesnetIcecastUrl)
        {
            _log = loggingService;
            _statusUrl = string.IsNullOrWhiteSpace(statusUrl) ? CesnetIcecastUrl : statusUrl.Trim();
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
            if (string.IsNullOrWhiteSpace(_statusUrl))
            {
                _status = StatusEnum.EmptyCredentials;
                LastErrorDescription = "Icecast status URL is empty.";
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
                _log?.Info($"Downloading Icecast status JSON from {_statusUrl}");
                var json = await _httpClient.GetStringAsync(_statusUrl).ConfigureAwait(false);
                var channels = ParseStatusJson(json, _statusUrl);

                _cachedChannels = channels;
                _cachedChannelsRefreshTime = DateTime.UtcNow;
                _status = StatusEnum.Logged;
                LastErrorDescription = string.Empty;

                _log?.Info($"Loaded {channels.Count} channels from Icecast");
                return channels;
            }
            catch (Exception ex)
            {
                _log?.Error(ex, $"Error loading Icecast status from {_statusUrl}");
                _status = StatusEnum.ConnectionNotAvailable;
                LastErrorDescription = ex.Message;
                return new List<Channel>();
            }
        }

        public static List<Channel> ParseStatusJson(string json, string statusUrl = CesnetIcecastUrl)
        {
            var channels = new List<Channel>();
            if (string.IsNullOrWhiteSpace(json))
                return channels;

            var root = JObject.Parse(json);
            var sourceToken = root["icestats"]?["source"];
            if (sourceToken == null)
                return channels;

            IEnumerable<JToken> sources = sourceToken is JArray arr
                ? (IEnumerable<JToken>)arr
                : new JToken[] { sourceToken };

            Uri.TryCreate(statusUrl, UriKind.Absolute, out var statusUri);
            var baseStreamUrl = statusUri != null
                ? $"{statusUri.Scheme}://{statusUri.Authority}"
                : null;

            int index = 0;
            foreach (var src in sources)
            {
                var listenUrl = src["listenurl"]?.ToString()?.Trim();
                if (string.IsNullOrEmpty(listenUrl))
                    continue;

                string mountPath = string.Empty;
                if (Uri.TryCreate(listenUrl, UriKind.Absolute, out var listenUri))
                {
                    mountPath = listenUri.AbsolutePath;
                    if (!string.IsNullOrEmpty(baseStreamUrl))
                    {
                        listenUrl = baseStreamUrl + mountPath;
                    }
                }

                index++;
                var serverName = src["server_name"]?.ToString()?.Trim();
                var genre = src["genre"]?.ToString()?.Trim() ?? string.Empty;
                var subtype = src["subtype"]?.ToString()?.Trim();
                var formatLabel = BuildFormatLabel(mountPath, subtype);

                var displayName = !string.IsNullOrEmpty(serverName)
                    ? (string.IsNullOrEmpty(formatLabel) ? serverName : $"{serverName} ({formatLabel})")
                    : listenUrl;

                var id = index.ToString();
                channels.Add(new Channel
                {
                    Id = id,
                    ChannelNumber = id,
                    EPGId = id,
                    Name = displayName,
                    Url = listenUrl,
                    Group = genre,
                    Type = "radio",
                    Locked = "none"
                });
            }

            return channels;
        }

        private static string BuildFormatLabel(string mountPath, string subtype)
        {
            var fileName = string.IsNullOrEmpty(mountPath)
                ? string.Empty
                : mountPath.TrimStart('/');

            if (fileName.EndsWith(".flac", StringComparison.OrdinalIgnoreCase))
                return "FLAC";

            var codec = string.IsNullOrEmpty(subtype)
                ? string.Empty
                : (string.Equals(subtype, "vorbis", StringComparison.OrdinalIgnoreCase) ? "Vorbis" : subtype);

            var is256 = fileName.IndexOf("-256.", StringComparison.OrdinalIgnoreCase) >= 0;

            if (!string.IsNullOrEmpty(codec))
                return is256 ? $"{codec} 256" : codec;

            return fileName;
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

            _status = string.IsNullOrWhiteSpace(_statusUrl)
                ? StatusEnum.EmptyCredentials
                : StatusEnum.Logged;

            return Task.CompletedTask;
        }

        public void ResetConnection()
        {
            _cachedChannels = null;
            _cachedChannelsRefreshTime = DateTime.MinValue;
            _status = string.IsNullOrWhiteSpace(_statusUrl)
                ? StatusEnum.EmptyCredentials
                : StatusEnum.Logged;
        }

        public void SetConnection(string deviceId, string password)
        {
            if (!string.IsNullOrWhiteSpace(deviceId))
                _statusUrl = deviceId.Trim();

            _status = string.IsNullOrWhiteSpace(_statusUrl)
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
