using System;
using System.Globalization;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

using Newtonsoft.Json.Linq;
using NLog;

using DisplayProfileManager.Application;
using DisplayProfileManager.Common;
using DisplayProfileManager.Settings;

namespace DisplayProfileManager.Integration
{
    public sealed class GitHubUpdateChecker : IUpdateChecker
    {
        private static readonly Logger _logger = LoggerHelper.GetLogger();

        private const string ReleasesApi = "https://api.github.com/repos/exytral/DisplayProfileManager/releases/latest";
        private const string ReleasesPage = "https://github.com/exytral/DisplayProfileManager/releases/latest";

        private const int ReleaseDaysCooldown = 3;
        private readonly SettingsService _settingsService;
        private readonly Func<HttpMessageHandler> _messageHandlerFactory;

        internal GitHubUpdateChecker(SettingsService settingsService, Func<HttpMessageHandler> messageHandlerFactory = null)
        {
            _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
            _messageHandlerFactory = messageHandlerFactory;
        }

        public async Task<UpdateCheckResult> CheckAsync(bool bypassStartupOptOut = false)
        {
            if (!bypassStartupOptOut && !_settingsService.ShouldCheckForUpdates())
            {
                return null;
            }

            try
            {
                var handler = _messageHandlerFactory?.Invoke();
                using var client = handler != null ? new HttpClient(handler) : new HttpClient();
                client.Timeout = TimeSpan.FromSeconds(10);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("DisplayProfileManager");
                client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

                var json = await client.GetStringAsync(ReleasesApi);
                var release = JObject.Parse(json);
                var tag = release["tag_name"]?.ToString();

                if (string.IsNullOrWhiteSpace(tag))
                {
                    _logger.Debug("Update check: response carried no tag_name");
                    return null;
                }

                var latest = ParseVersion(tag);
                var current = ParseVersion(AboutInfoProvider.GetInformationalVersion());

                if (latest == null || current == null)
                {
                    _logger.Debug($"Update check: could not compare '{tag}' against running version");
                    return null;
                }

                var isNewer = latest > current;
                var cooldownLeft = CooldownLeft(release["published_at"], DateTimeOffset.UtcNow);
                var clearedCooldown = cooldownLeft <= TimeSpan.Zero;

                var result = new UpdateCheckResult
                {
                    UpdateAvailable = isNewer && clearedCooldown,
                    LatestVersion = NormalizeVersionTag(tag),
                    ReleaseUrl = ReleasesPage,
                    CooldownDaysLeft = isNewer ? DaysLeft(cooldownLeft) : 0
                };

                if (isNewer && !clearedCooldown)
                    _logger.Info($"Update check: {latest} is available but still inside {ReleaseDaysCooldown}-day cooldown window");
                else
                    _logger.Info($"Update check: running {current}, latest {latest}");

                return result;
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Update check failed");
                return null;
            }
        }

        public static int CooldownDaysLeft(JToken publishedAt) => DaysLeft(CooldownLeft(publishedAt, DateTimeOffset.UtcNow));

        public static bool IsPastCooldown(JToken publishedAt) => CooldownLeft(publishedAt, DateTimeOffset.UtcNow) <= TimeSpan.Zero;

        internal static bool TryReadPublished(JToken publishedAt, out DateTimeOffset published)
        {
            published = default;
            if (publishedAt == null)
            {
                return false;
            }

            if (publishedAt is JValue { Value: DateTimeOffset offset })
            {
                published = offset;
                return true;
            }

            if (publishedAt is JValue { Value: DateTime date })
            {
                published = date.Kind == DateTimeKind.Unspecified ? new DateTimeOffset(date, TimeSpan.Zero) : new DateTimeOffset(date);
                return true;
            }

            return DateTimeOffset.TryParse(publishedAt.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out published);
        }

        private static TimeSpan CooldownLeft(JToken publishedAt, DateTimeOffset now) => TryReadPublished(publishedAt, out var published) ? published + TimeSpan.FromDays(ReleaseDaysCooldown) - now : TimeSpan.Zero;

        private static int DaysLeft(TimeSpan remaining) => remaining <= TimeSpan.Zero ? 0 : Math.Min(ReleaseDaysCooldown, (int)Math.Ceiling(remaining.TotalDays));

        public static string NormalizeVersionTag(string tag) => tag?.TrimStart('v', 'V') ?? string.Empty;

        public static Version ParseVersion(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            var match = Regex.Match(raw, @"(\d+)\.(\d+)(?:\.(\d+))?(?:\.(\d+))?");
            if (!match.Success)
            {
                return null;
            }

            int Part(int i) => match.Groups[i].Success ? int.Parse(match.Groups[i].Value) : 0;
            return new Version(Part(1), Part(2), Part(3), Part(4));
        }
    }
}
