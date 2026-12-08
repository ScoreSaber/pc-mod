using ScoreSaber.Core.Configuration;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.ScoreSubmission.Domain;
using System;
using System.IO;
using System.Linq;

namespace ScoreSaber.Features.Replays {
    internal sealed class RecentReplayCache {
        private const int MaxReplays = 30;

        private readonly SettingsService _settings;

        public RecentReplayCache(SettingsService settings) {
            _settings = settings;
        }

        private string CachePath => Path.Combine(_settings.ReplayPath, "Recent");

        internal void Save(ScoreSaberUploadData uploadData, byte[] replay) {
            if (!_settings.Current.saveLocalReplays || replay == null) {
                return;
            }

            try {
                Directory.CreateDirectory(CachePath);
                File.WriteAllBytes(PathFor(uploadData.LeaderboardId, uploadData.Difficulty, uploadData.GameMode, uploadData.Score), replay);
                foreach (FileInfo stale in new DirectoryInfo(CachePath).GetFiles("*.dat").OrderByDescending(file => file.LastWriteTimeUtc).Skip(MaxReplays)) {
                    stale.Delete();
                }
            } catch (Exception ex) {
                Plugin.Log.Error($"Failed to cache recent replay: {ex}");
            }
        }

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
