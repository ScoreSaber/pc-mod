using ScoreSaber.Core.Configuration;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.ScoreSubmission.Domain;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ScoreSaber.Features.Replays {

    internal class ReplayStorageService {
        private readonly SettingsService _settings;

        public ReplayStorageService(SettingsService settings) {
            _settings = settings;
        }

        internal bool LocalReplayExists(BeatmapLevel beatmapLevel, BeatmapKey beatmapKey, ScoreMap scoreMap) =>
            GetReplayPaths(scoreMap.Score.Player.Id, scoreMap.Parent.SongHash, beatmapLevel, beatmapKey).Any(File.Exists);

        internal bool LocalReplayExists(string playerId, LeaderboardDetails leaderboard) {
            if (string.IsNullOrEmpty(playerId) || leaderboard == null) {
                return false;
            }

            return GetReplayPaths(playerId, leaderboard.SongHash, leaderboard.SongName, leaderboard.BeatmapDifficulty, leaderboard.CharacteristicName).Any(File.Exists);
        }

        internal byte[] ReadLocalReplay(string playerId, string songHash, BeatmapLevel beatmapLevel, BeatmapKey beatmapKey) {
            string replayPath = GetReplayPaths(playerId, songHash, beatmapLevel, beatmapKey).FirstOrDefault(File.Exists);
            if (replayPath == null) {
                return null;
            }

            try {
                return File.ReadAllBytes(replayPath);
            } catch (IOException ex) {
                Plugin.Log.Warn($"Failed to read local replay '{replayPath}': {ex.Message}");
                return null;
            }
        }

        internal void SaveLocalReplay(ScoreSaberUploadData uploadData, BeatmapKey beatmapKey, byte[] replay) {
            if (!_settings.Current.saveLocalReplays || replay == null) {
                return;
            }

            try {
                Directory.CreateDirectory(_settings.ReplayPath);
                File.WriteAllBytes(_settings.ReplayPathFor(uploadData.PlayerId, uploadData.LeaderboardId, beatmapKey), replay);
            } catch (Exception ex) {
                Plugin.Log.Error($"Failed to write local replay; {ex}");
            }
        }

        private IEnumerable<string> GetReplayPaths(string playerId, string songHash, BeatmapLevel beatmapLevel, BeatmapKey beatmapKey) =>
            GetReplayPaths(playerId, songHash, beatmapLevel.songName, beatmapKey.difficulty, beatmapKey.CharacteristicSerializedName());

        private IEnumerable<string> GetReplayPaths(string playerId, string songHash, string songName, BeatmapDifficulty difficulty, string characteristic) {
            yield return _settings.ReplayPathFor(playerId, songHash, difficulty, characteristic);

            string safeSongName = (songName ?? string.Empty).ReplaceInvalidChars().Truncate(155);
            yield return _settings.LegacyReplayPathFor(playerId, safeSongName, difficulty.SerializedName(), characteristic, songHash);
            yield return _settings.LegacyReplayPathFor(playerId, safeSongName, songHash);
        }
    }
}
