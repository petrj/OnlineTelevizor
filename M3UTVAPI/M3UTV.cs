using LoggerService;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using TVAPI;

namespace M3UTVAPI
{
    public class M3UTV : ITVAPI
    {
        public const string FreeTVDefaultUrl = "https://raw.githubusercontent.com/Free-TV/IPTV/master/playlist.m3u8";
        public const string IPTVOrgDefaultUrl = "https://iptv-org.github.io/iptv/index.m3u";

        private static readonly HttpClient _httpClient = CreateHttpClient();
        private static readonly Regex _attrRegex = new Regex(@"([a-zA-Z0-9_-]+)=""([^""]*)""", RegexOptions.Compiled);

        private readonly ILoggingService _log;
        private string _playlistUrl;
        private StatusEnum _status;
        private List<Channel> _cachedChannels;
        private DateTime _cachedChannelsRefreshTime = DateTime.MinValue;

        public M3UTV(ILoggingService loggingService, string playlistUrl)
        {
            _log = loggingService;
            _playlistUrl = playlistUrl;
            _status = string.IsNullOrWhiteSpace(_playlistUrl)
                ? StatusEnum.EmptyCredentials
                : StatusEnum.Logged;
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
            if (string.IsNullOrWhiteSpace(_playlistUrl))
            {
                _status = StatusEnum.EmptyCredentials;
                LastErrorDescription = "Playlist URL is empty.";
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
                _log?.Info($"Downloading M3U playlist from {_playlistUrl}");
                var content = await _httpClient.GetStringAsync(_playlistUrl).ConfigureAwait(false);
                var channels = ParseM3U(content);

                _cachedChannels = channels;
                _cachedChannelsRefreshTime = DateTime.UtcNow;
                _status = StatusEnum.Logged;
                LastErrorDescription = string.Empty;

                _log?.Info($"Loaded {channels.Count} channels from M3U playlist");
                return channels;
            }
            catch (Exception ex)
            {
                _log?.Error(ex, $"Error loading M3U playlist from {_playlistUrl}");
                _status = StatusEnum.ConnectionNotAvailable;
                LastErrorDescription = ex.Message;
                return new List<Channel>();
            }
        }

        /// <summary>
        /// Parses an M3U/M3U8 playlist string into a list of <see cref="Channel"/> objects.
        /// </summary>
        public static List<Channel> ParseM3U(string content)
        {
            var channels = new List<Channel>();
            if (string.IsNullOrWhiteSpace(content))
                return channels;

            using (var reader = new StringReader(content))
            {
                string line;
                string pendingExtInf = null;
                int index = 0;

                while ((line = reader.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (string.IsNullOrEmpty(line))
                        continue;

                    if (line.StartsWith("#EXTINF:", StringComparison.OrdinalIgnoreCase))
                    {
                        pendingExtInf = line;
                        continue;
                    }

                    if (line.StartsWith("#", StringComparison.Ordinal))
                    {
                        // Skip other directives (#EXTM3U, #EXTVLCOPT, #KODIPROP, etc.)
                        continue;
                    }

                    if (pendingExtInf != null)
                    {
                        index++;
                        var channel = CreateChannelFromExtInf(pendingExtInf, line, index);
                        channels.Add(channel);
                        pendingExtInf = null;
                    }
                }
            }

            return channels;
        }

        private static Channel CreateChannelFromExtInf(string extInfLine, string streamUrl, int index)
        {
            var commaIndex = FindDisplayNameCommaIndex(extInfLine);
            var metadataPart = commaIndex >= 0 ? extInfLine.Substring(0, commaIndex) : extInfLine;
            var displayName = commaIndex >= 0 && commaIndex + 1 < extInfLine.Length
                ? extInfLine.Substring(commaIndex + 1).Trim()
                : string.Empty;

            string tvgId = null;
            string tvgName = null;
            string tvgLogo = null;
            string groupTitle = null;
            bool isRadio = false;

            foreach (Match match in _attrRegex.Matches(metadataPart))
            {
                var key = match.Groups[1].Value.ToLowerInvariant();
                var value = match.Groups[2].Value.Trim();

                switch (key)
                {
                    case "tvg-id":
                        tvgId = value;
                        break;
                    case "tvg-name":
                        tvgName = value;
                        break;
                    case "tvg-logo":
                        tvgLogo = value;
                        break;
                    case "group-title":
                        groupTitle = value;
                        break;
                    case "radio":
                        isRadio = string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
                        break;
                }
            }

            var name = !string.IsNullOrEmpty(displayName)
                ? displayName
                : (!string.IsNullOrEmpty(tvgName) ? tvgName : streamUrl);

            var id = index.ToString();

            return new Channel
            {
                Id = id,
                ChannelNumber = id,
                EPGId = !string.IsNullOrEmpty(tvgId) ? tvgId : id,
                Name = name,
                Url = streamUrl,
                LogoUrl = string.IsNullOrEmpty(tvgLogo) ? null : tvgLogo,
                Group = string.IsNullOrEmpty(groupTitle) ? string.Empty : groupTitle,
                Type = isRadio ? "radio" : "tv",
                Locked = "none"
            };
        }

        private static int FindDisplayNameCommaIndex(string extInfLine)
        {
            bool inQuotes = false;
            for (int i = 0; i < extInfLine.Length; i++)
            {
                char c = extInfLine[i];
                if (c == '"')
                {
                    inQuotes = !inQuotes;
                }
                else if (c == ',' && !inQuotes)
                {
                    return i;
                }
            }
            return -1;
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

        public Task Lock()
        {
            return Task.CompletedTask;
        }

        public Task Login(bool force = false)
        {
            if (force)
            {
                _cachedChannels = null;
                _cachedChannelsRefreshTime = DateTime.MinValue;
            }

            _status = string.IsNullOrWhiteSpace(_playlistUrl)
                ? StatusEnum.EmptyCredentials
                : StatusEnum.Logged;

            return Task.CompletedTask;
        }

        public void ResetConnection()
        {
            _cachedChannels = null;
            _cachedChannelsRefreshTime = DateTime.MinValue;
            _status = string.IsNullOrWhiteSpace(_playlistUrl)
                ? StatusEnum.EmptyCredentials
                : StatusEnum.Logged;
        }

        public void SetConnection(string deviceId, string password)
        {
            if (!string.IsNullOrWhiteSpace(deviceId))
            {
                _playlistUrl = deviceId.Trim();
            }
            _status = string.IsNullOrWhiteSpace(_playlistUrl)
                ? StatusEnum.EmptyCredentials
                : StatusEnum.Logged;
        }

        public void SetCredentials(string username, string password, string childLockPIN = null)
        {
        }

        public Task Stop()
        {
            return Task.CompletedTask;
        }

        public Task Unlock()
        {
            return Task.CompletedTask;
        }
    }
}
