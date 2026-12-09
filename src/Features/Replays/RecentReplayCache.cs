using ScoreSaber.Core.Configuration;
using ScoreSaber.Features.Leaderboards.Domain;
using System.IO;

namespace ScoreSaber.Features.Replays {
    internal sealed class RecentReplayCache {
        private readonly SettingsService _settings;

        public RecentReplayCache(SettingsService settings) {
            _settings = settings;
        }

        private string CachePath => Path.Combine(_settings.ReplayPath, "Recent");

        internal byte[] Read(LeaderboardDetails leaderboard, LeaderboardScore score) {
            string path = PathFor(leaderboard, score);
            if (!File.Exists(path)) {
                return null;
            }

            try {
                return File.ReadAllBytes(path);
            } catch (IOException ex) {
                Plugin.Log.Warn($"Failed to read cached recent replay '{path}': {ex.Message}");
                return null;
            }
        }

        internal bool Has(LeaderboardDetails leaderboard, LeaderboardScore score) => File.Exists(PathFor(leaderboard, score));

        private string PathFor(LeaderboardDetails leaderboard, LeaderboardScore score) =>
            PathFor(leaderboard.SongHash, leaderboard.Difficulty, leaderboard.GameMode, score.UnmodifiedScore);

        private string PathFor(string songHash, int difficulty, string gameMode, int score) =>
            Path.Combine(CachePath, $"{(songHash ?? string.Empty).ToLowerInvariant().ReplaceInvalidChars()}-{difficulty}-{(gameMode ?? string.Empty).ReplaceInvalidChars()}-{score}.dat");
    }
}
