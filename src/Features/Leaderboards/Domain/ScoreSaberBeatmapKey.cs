using System;

namespace ScoreSaber.Features.Leaderboards.Domain {
    internal static class ScoreSaberBeatmapKey {
        private const string CustomLevelPrefix = "custom_level_";
        private const string OstLevelPrefix = "ost_";
        private const string WipLevelSuffix = " WIP";
        private const string WipLevelSegment = "_WIP";

        internal static bool IsSupported(BeatmapKey beatmapKey) => TryGetSongHash(beatmapKey, out _);

        internal static bool IsSupportedLevelId(string levelId) => TryGetSongHash(levelId, out _);

        internal static bool IsCustomLevel(BeatmapKey beatmapKey) => IsCustomLevelId(beatmapKey.levelId);

        internal static bool IsCustomLevelId(string levelId) => !string.IsNullOrEmpty(levelId) && levelId.StartsWith(CustomLevelPrefix, StringComparison.Ordinal);

        internal static bool TryGetSongHash(BeatmapKey beatmapKey, out string songHash) => TryGetSongHash(beatmapKey.levelId, out songHash);

        internal static string GetSongHash(BeatmapKey beatmapKey) {
            string songHash;
            if (!TryGetSongHash(beatmapKey, out songHash)) {
                throw new InvalidOperationException($"Unsupported ScoreSaber level id: {beatmapKey.levelId}");
            }

            return songHash;
        }

        internal static bool TryGetSongHash(string levelId, out string songHash) {
            songHash = string.Empty;
            if (string.IsNullOrEmpty(levelId)) {
                return false;
            }

            if (IsCustomLevelId(levelId) && IsWipLevelId(levelId)) {
                return false;
            }

            songHash = FormatSongHash(levelId);
            return !string.IsNullOrEmpty(songHash);
        }

        internal static bool IsWipLevelId(string levelId) => !string.IsNullOrEmpty(levelId) && (levelId.IndexOf(WipLevelSuffix, StringComparison.OrdinalIgnoreCase) >= 0 || levelId.IndexOf(WipLevelSegment, StringComparison.OrdinalIgnoreCase) >= 0);

        internal static BeatmapDifficulty ToBeatmapDifficulty(int rating) => (BeatmapDifficulty)Math.Max(0, (rating - 1) / 2);

        internal static int ToDifficultyRating(BeatmapKey beatmapKey) => BeatmapDifficultyMethods.DefaultRating(beatmapKey.difficulty);

        internal static string ToGameMode(BeatmapKey beatmapKey) => $"Solo{beatmapKey.CharacteristicSerializedName()}";

        internal static string ToCharacteristicName(string gameMode) =>
            !string.IsNullOrEmpty(gameMode) && gameMode.StartsWith("Solo", StringComparison.OrdinalIgnoreCase) && gameMode.Length > 4
                ? gameMode.Substring(4)
                : (gameMode ?? string.Empty);

        private static string FormatSongHash(string levelId) => levelId.IndexOf(CustomLevelPrefix, StringComparison.Ordinal) >= 0
            ? levelId.Replace(CustomLevelPrefix, string.Empty)
            : OstLevelPrefix + levelId;
    }
}
