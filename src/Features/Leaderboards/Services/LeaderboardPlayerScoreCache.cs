using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.Realms;
using System.Collections.Generic;

namespace ScoreSaber.Features.Leaderboards.Services {
    internal class LeaderboardPlayerScoreCache {
        private readonly Dictionary<string, LeaderboardScore> _scores = new Dictionary<string, LeaderboardScore>();
        private readonly RealmSelection _realms;

        public LeaderboardPlayerScoreCache(RealmSelection realms) {
            _realms = realms;
        }

        internal void Remember(LeaderboardQuery query, string playerId, LeaderboardScore score) {
            if (string.IsNullOrEmpty(playerId)) {
                return;
            }

            string key = CreateKey(query.SongHash, query.GameMode, query.Difficulty, playerId);
            if (score == null) {
                _scores.Remove(key);
                return;
            }

            _scores[key] = score;
        }

        internal bool TryGet(BeatmapKey beatmapKey, string playerId, out LeaderboardScore score) {
            string songHash;
            if (string.IsNullOrEmpty(playerId) || !ScoreSaberBeatmapKey.TryGetSongHash(beatmapKey, out songHash)) {
                score = null;
                return false;
            }

            return _scores.TryGetValue(CreateKey(
                songHash,
                $"Solo{beatmapKey.CharacteristicSerializedName()}",
                BeatmapDifficultyMethods.DefaultRating(beatmapKey.difficulty),
                playerId), out score);
        }

        private string CreateKey(string songHash, string gameMode, int difficulty, string playerId) =>
            $"{playerId}|{_realms.Id}|{songHash}|{gameMode}|{difficulty}";
    }
}
