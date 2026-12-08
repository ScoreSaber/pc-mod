using System.Linq;
using System.Reflection;

namespace ScoreSaber.Core {
    internal static class ScoreSaberEndpoints {
        private const string DefaultWebsiteBaseUrl = "https://scoresaber.com";
        private const string DefaultApiBaseUrl = "https://scoresaber.com";
        private const string DefaultLudusUrl = "wss://ludus-1.scoresaber.com/v1/connect";
        private const string DefaultEncoreRepositoryUrl = "https://encore.scoresaber.com/repos/scoresaber.json";

        internal const string RankingSystemWikiUrl = "https://wiki.scoresaber.com/ranking-system.html";

        internal static readonly string WebsiteBaseUrl = ConfiguredUrl("ScoreSaberWebsiteBaseUrl", DefaultWebsiteBaseUrl);
        internal static readonly string ApiBaseUrl = ConfiguredUrl("ScoreSaberApiBaseUrl", DefaultApiBaseUrl);
        internal static readonly string LudusUrl = ConfiguredUrl("ScoreSaberLudusUrl", DefaultLudusUrl);
        internal static readonly string EncoreRepositoryUrl = ConfiguredUrl("ScoreSaberEncoreRepositoryUrl", DefaultEncoreRepositoryUrl);

        internal static string Player(string playerId) {
            return $"{WebsiteBaseUrl}/u/{playerId}";
        }

        internal static string Flag(string country) {
            if (string.IsNullOrEmpty(country) || country.Length != 2 || !country.All(letter => letter is >= 'A' and <= 'Z' or >= 'a' and <= 'z')) {
                return string.Empty;
            }

            string codePoints = string.Join("-", country.ToLowerInvariant().Select(letter => (0x1F1E6 + letter - 'a').ToString("x")));
            return $"{WebsiteBaseUrl}/twemoji/{codePoints}.png";
        }

        private static string ConfiguredUrl(string key, string fallback) {
            string value = typeof(Plugin)
                .Assembly
                .GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(x => x.Key == key)
                ?.Value;

            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim().TrimEnd('/');
        }
    }
}
