using ScoreSaber.Core.Api.Generated;
using ScoreSaber.Core.Api.Paging;
using ScoreSaber.Core.Gameplay;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Leaderboards.Domain;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace ScoreSaber.Core.Api {

    internal static class GeneratedModelMapper {

        internal static LeaderboardDetails ToDomain(LeaderboardResponse source) => MapLeaderboardDetails(
            source.Id,
            source.Map.Hash,
            source.Map.SongName,
            source.Map.SongSubName,
            source.Map.SongAuthorName,
            source.Map.LevelAuthorName,
            source.Map.CoverUrl,
            source.Difficulty.Difficulty,
            source.Difficulty.RawDifficulty,
            source.Difficulty.GameMode,
            source.MaxScore,
            source.TotalScores,
            source.DailyScores,
            source.CreatedAt,
            source.Realm.RankedAt,
            source.Realm.QualifiedAt,
            source.Realm.LovedAt,
            ParseLeaderboardStatus(source.Realm.LeaderboardStatus),
            source.Realm.PositiveModifiers,
            source.Realm.Stars,
            source.Realm.RealmId,
            source.Realm.RealmName);

        internal static PPCurve ToDomain(RealmPPCurveResponse source, LeaderboardDetails leaderboard) {
            const double starsToPP = 450d / 10.685333512d;
            double maxPP = source.MaxPP > 0d ? source.MaxPP : Math.Round(leaderboard.Stars * starsToPP, 2);
            bool positiveModifiers = leaderboard.PositiveModifiers && source.PositiveModifierCurve.Count > 0;
            return new PPCurve(maxPP, positiveModifiers ? source.PositiveModifierCurve : source.Curve);
        }

        internal static LeaderboardScore ToDomain(LeaderboardScoresResponseDataItem source) => MapScore(
            source.Id,
            source.Rank,
            source.UnmodifiedScore,
            source.ModifiedScore,
            source.Accuracy,
            source.PP,
            source.Weight,
            source.Mods,
            source.BadCuts,
            source.MissedNotes,
            source.MaxCombo,
            source.FullCombo,
            source.HasReplay,
            source.PersonalBest,
            ParsePlayOutcome(source.PlayOutcome),
            source.PlayOutcomeTime,
            source.LegacyHMDId,
            source.Version,
            source.CreatedAt,
            ToDomain(source.Player),
            ToDomain(source.Device));

        internal static LeaderboardScore ToDomain(LeaderboardScoresResponsePlayerScore source) {
            if (source == null) {
                return null;
            }

            return MapScore(
                source.Id,
                source.Rank,
                source.UnmodifiedScore,
                source.ModifiedScore,
                source.Accuracy,
                source.PP,
                source.Weight,
                source.Mods,
                source.BadCuts,
                source.MissedNotes,
                source.MaxCombo,
                source.FullCombo,
                source.HasReplay,
                source.PersonalBest,
                ParsePlayOutcome(source.PlayOutcome),
                source.PlayOutcomeTime,
                source.LegacyHMDId,
                source.Version,
                source.CreatedAt,
                ToDomain(source.Player),
                ToDomain(source.Device));
        }

        internal static PlayerPlay ToDomain(PlayerScoresResponseDataItem source) {
            PlayerScoresResponseDataItemScore score = source.Score;
            PlayerScoresResponseDataItemLeaderboard leaderboard = source.Leaderboard;
            return new PlayerPlay(
                MapScore(
                    score.Id,
                    score.Rank,
                    score.UnmodifiedScore,
                    score.ModifiedScore,
                    score.Accuracy,
                    score.PP,
                    score.Weight,
                    score.Mods,
                    score.BadCuts,
                    score.MissedNotes,
                    score.MaxCombo,
                    score.FullCombo,
                    score.HasReplay,
                    score.PersonalBest,
                    ParsePlayOutcome(score.PlayOutcome),
                    score.PlayOutcomeTime,
                    score.LegacyHMDId,
                    score.Version,
                    score.CreatedAt,
                    MapPlayerSummary(score.Player.Id, score.Player.PlayerNameInGame, score.Player.Name, score.Player.Country, score.Player.Role, score.Player.Avatar, score.Player.Permissions),
                    score.Device == null ? new PlayerDevice() : MapPlayerDevice(score.Device.HMD, score.Device.ControllerLeft, score.Device.ControllerRight)),
                MapLeaderboardDetails(
                    leaderboard.Id,
                    leaderboard.Map.Hash,
                    leaderboard.Map.SongName,
                    leaderboard.Map.SongSubName,
                    leaderboard.Map.SongAuthorName,
                    leaderboard.Map.LevelAuthorName,
                    leaderboard.Map.CoverUrl,
                    leaderboard.Difficulty.Difficulty,
                    leaderboard.Difficulty.RawDifficulty,
                    leaderboard.Difficulty.GameMode,
                    leaderboard.MaxScore,
                    leaderboard.TotalScores,
                    leaderboard.DailyScores,
                    leaderboard.CreatedAt,
                    leaderboard.Realm.RankedAt,
                    leaderboard.Realm.QualifiedAt,
                    leaderboard.Realm.LovedAt,
                    ParseLeaderboardStatus(leaderboard.Realm.LeaderboardStatus),
                    leaderboard.Realm.PositiveModifiers,
                    leaderboard.Realm.Stars,
                    leaderboard.Realm.RealmId,
                    leaderboard.Realm.RealmName));
        }

        internal static PlayerSummary ToDomain(LeaderboardScoresResponseDataItemPlayer source) =>
            MapPlayerSummary(source.Id, source.PlayerNameInGame, source.Name, source.Country, source.Role, source.Avatar, source.Permissions);

        internal static PlayerSummary ToDomain(LeaderboardScoresResponsePlayerScorePlayer source) =>
            MapPlayerSummary(source.Id, source.PlayerNameInGame, source.Name, source.Country, source.Role, source.Avatar, source.Permissions);

        internal static PlayerSummary ToDomain(PlayerListResponseDataItem source) =>
            MapPlayerSummary(source.Id, source.PlayerNameInGame, source.Name, source.Country, source.Role, source.Avatar, source.Permissions, source.Banned, source.Inactive, ToDomain(source.Stats));

        internal static PlayerProfile ToDomain(PlayerProfileResponse source) {
            var profile = new PlayerProfile {
                Id = source.Id ?? string.Empty,
                Name = ToPlayerName(source.PlayerNameInGame, source.Name),
                Country = source.Country ?? string.Empty,
                Role = source.Role ?? string.Empty,
                Avatar = source.Avatar ?? string.Empty,
                Permissions = ToInt(source.Permissions),
                Banned = source.Banned,
                Inactive = source.Inactive,
                Stats = ToDomain(source.Stats),
                Bio = source.Bio ?? string.Empty,
                CreatedAt = ParseOffset(source.CreatedAt),
                LastSeenAt = ParseOffset(source.LastSeenAt),
                Followers = ToInt(source.Followers),
                Following = ToInt(source.Following)
            };

            foreach (var badge in source.Badges) {
                profile.Badges.Add(new PlayerBadge {
                    Image = badge.Image ?? string.Empty,
                    Description = badge.Description ?? string.Empty
                });
            }

            return profile;
        }

        internal static PlayerProfile ToDomain(PlayerBasicProfileResponse source) {
            return new PlayerProfile {
                Id = source.Id ?? string.Empty,
                Name = ToPlayerName(source.PlayerNameInGame, source.Name),
                Country = source.Country ?? string.Empty,
                Role = source.Role ?? string.Empty,
                Avatar = source.Avatar ?? string.Empty,
                Permissions = ToInt(source.Permissions),
                Banned = source.Banned,
                Inactive = source.Inactive,
                Stats = ToDomain(source.Stats)
            };
        }

        internal static PageMetadata ToDomain(LeaderboardScoresResponseMetadata source) =>
            MapPageMetadata(source.Page, source.ItemsPerPage, source.TotalItems, source.TotalPages);

        internal static PageMetadata ToDomain(PlayerListResponseMetadata source) =>
            MapPageMetadata(source.Page, source.ItemsPerPage, source.TotalItems, source.TotalPages);

        internal static PageMetadata ToDomain(PlayerScoresResponseMetadata source) =>
            MapPageMetadata(source.Page, source.ItemsPerPage, source.TotalItems, source.TotalPages);

        private static PlayerStats ToDomain(PlayerListResponseDataItemStats source) =>
            source == null ? new PlayerStats() : MapPlayerStats(
                source.RealmId, source.RealmName, source.Rank, source.CountryRank, source.RankChange, source.TotalPP,
                source.TotalScore, source.TotalRankedScore, source.TotalPlayedLeaderboards, source.TotalPlayedRankedLeaderboards,
                source.TotalSubmittedPlays, source.TotalReplayViews, source.AverageAccuracy, source.WeightedAverageAccuracy,
                source.CompletionAccuracy, ToDomain(source.Device));

        private static PlayerStats ToDomain(PlayerProfileResponseStats source) =>
            source == null ? new PlayerStats() : MapPlayerStats(
                source.RealmId, source.RealmName, source.Rank, source.CountryRank, source.RankChange, source.TotalPP,
                source.TotalScore, source.TotalRankedScore, source.TotalPlayedLeaderboards, source.TotalPlayedRankedLeaderboards,
                source.TotalSubmittedPlays, source.TotalReplayViews, source.AverageAccuracy, source.WeightedAverageAccuracy,
                source.CompletionAccuracy, ToDomain(source.Device));

        private static PlayerStats ToDomain(PlayerBasicProfileResponseStats source) =>
            source == null ? new PlayerStats() : MapPlayerStats(
                source.RealmId, source.RealmName, source.Rank, source.CountryRank, source.RankChange, source.TotalPP,
                source.TotalScore, source.TotalRankedScore, source.TotalPlayedLeaderboards, source.TotalPlayedRankedLeaderboards,
                source.TotalSubmittedPlays, source.TotalReplayViews, source.AverageAccuracy, source.WeightedAverageAccuracy,
                source.CompletionAccuracy, ToDomain(source.Device));

        private static PlayerDevice ToDomain(LeaderboardScoresResponseDataItemDevice source) =>
            source == null ? new PlayerDevice() : MapPlayerDevice(source.HMD, source.ControllerLeft, source.ControllerRight);

        private static PlayerDevice ToDomain(LeaderboardScoresResponsePlayerScoreDevice source) =>
            source == null ? new PlayerDevice() : MapPlayerDevice(source.HMD, source.ControllerLeft, source.ControllerRight);

        private static PlayerDevice ToDomain(PlayerListResponseDataItemStatsDevice source) =>
            source == null ? new PlayerDevice() : MapPlayerDevice(source.HMD, source.ControllerLeft, source.ControllerRight);

        private static PlayerDevice ToDomain(PlayerProfileResponseStatsDevice source) =>
            source == null ? new PlayerDevice() : MapPlayerDevice(source.HMD, source.ControllerLeft, source.ControllerRight);

        private static PlayerDevice ToDomain(PlayerBasicProfileResponseStatsDevice source) =>
            source == null ? new PlayerDevice() : MapPlayerDevice(source.HMD, source.ControllerLeft, source.ControllerRight);

        private static LeaderboardDetails MapLeaderboardDetails(
            double id,
            string songHash,
            string songName,
            string songSubName,
            string songAuthorName,
            string levelAuthorName,
            string coverImage,
            double difficulty,
            string difficultyRaw,
            string gameMode,
            double maxScore,
            double totalScores,
            double dailyScores,
            string createdAt,
            string rankedAt,
            string qualifiedAt,
            string lovedAt,
            LeaderboardStatus status,
            bool positiveModifiers,
            double stars,
            double realmId,
            string realmName) {
            return new LeaderboardDetails {
                Id = ToInt(id),
                SongHash = songHash ?? string.Empty,
                SongName = songName ?? string.Empty,
                SongSubName = songSubName ?? string.Empty,
                SongAuthorName = songAuthorName ?? string.Empty,
                LevelAuthorName = levelAuthorName ?? string.Empty,
                CoverImage = coverImage ?? string.Empty,
                Difficulty = ToInt(difficulty),
                DifficultyRaw = difficultyRaw ?? string.Empty,
                GameMode = gameMode ?? string.Empty,
                MaxScore = ToInt(maxScore),
                Plays = ToInt(totalScores),
                DailyPlays = ToInt(dailyScores),
                CreatedAt = ParseOffset(createdAt),
                RankedAt = ParseNullableOffset(rankedAt),
                QualifiedAt = ParseNullableOffset(qualifiedAt),
                LovedAt = ParseNullableOffset(lovedAt),
                Status = status,
                PositiveModifiers = positiveModifiers,
                Stars = stars,
                RealmId = ToInt(realmId),
                RealmName = realmName ?? string.Empty
            };
        }

        private static LeaderboardScore MapScore(
            double id,
            double rank,
            double unmodifiedScore,
            double modifiedScore,
            double accuracy,
            double pp,
            double weight,
            List<string> mods,
            double badCuts,
            double missedNotes,
            double maxCombo,
            bool fullCombo,
            bool hasReplay,
            bool personalBest,
            ScoreSaberPlayOutcome playOutcome,
            double? playOutcomeTime,
            double? legacyHmdId,
            string version,
            string createdAt,
            PlayerSummary player,
            PlayerDevice device) {
            return new LeaderboardScore {
                Id = ToInt(id),
                Rank = ToInt(rank),
                UnmodifiedScore = ToInt(unmodifiedScore),
                ModifiedScore = ToInt(modifiedScore),
                Accuracy = accuracy,
                PP = pp,
                Weight = weight,
                Mods = mods ?? new List<string>(),
                BadCuts = ToInt(badCuts),
                MissedNotes = ToInt(missedNotes),
                MaxCombo = ToInt(maxCombo),
                FullCombo = fullCombo,
                HasReplay = hasReplay,
                PersonalBest = personalBest,
                PlayOutcome = playOutcome,
                PlayOutcomeTime = playOutcomeTime,
                LegacyHMDId = legacyHmdId.HasValue ? ToInt(legacyHmdId.Value) : 0,
                Version = version ?? string.Empty,
                CreatedAt = ParseDate(createdAt),
                Player = player,
                Device = device
            };
        }

        private static PlayerSummary MapPlayerSummary(
            string id,
            string playerNameInGame,
            string name,
            string country,
            string role,
            string avatar,
            double permissions,
            bool banned = false,
            bool inactive = false,
            PlayerStats stats = null) {
            var summary = new PlayerSummary {
                Id = id ?? string.Empty,
                Name = ToPlayerName(playerNameInGame, name),
                Country = country ?? string.Empty,
                Role = role ?? string.Empty,
                Avatar = avatar ?? string.Empty,
                Permissions = ToInt(permissions),
                Banned = banned,
                Inactive = inactive
            };
            if (stats != null) {
                summary.Stats = stats;
            }

            return summary;
        }

        private static PageMetadata MapPageMetadata(double page, double itemsPerPage, double totalItems, double totalPages) {
            return new PageMetadata {
                Page = ToInt(page),
                ItemsPerPage = ToInt(itemsPerPage),
                TotalItems = ToInt(totalItems),
                TotalPages = ToInt(totalPages)
            };
        }

        private static PlayerStats MapPlayerStats(
            double realmId,
            string realmName,
            double rank,
            double countryRank,
            double? rankChange,
            double totalPP,
            string totalScore,
            string totalRankedScore,
            double totalPlayedLeaderboards,
            double totalPlayedRankedLeaderboards,
            double totalSubmittedPlays,
            double totalReplayViews,
            double averageAccuracy,
            double weightedAverageAccuracy,
            double completionAccuracy,
            PlayerDevice device) {
            return new PlayerStats {
                RealmId = ToInt(realmId),
                RealmName = realmName ?? string.Empty,
                Rank = ToInt(rank),
                CountryRank = ToInt(countryRank),
                RankChange = ToInt(rankChange ?? 0),
                TotalPP = totalPP,
                TotalScore = ToLong(totalScore),
                TotalRankedScore = ToLong(totalRankedScore),
                TotalPlayedLeaderboards = ToInt(totalPlayedLeaderboards),
                TotalPlayedRankedLeaderboards = ToInt(totalPlayedRankedLeaderboards),
                TotalSubmittedPlays = ToInt(totalSubmittedPlays),
                TotalReplayViews = ToInt(totalReplayViews),
                AverageAccuracy = averageAccuracy,
                WeightedAverageAccuracy = weightedAverageAccuracy,
                CompletionAccuracy = completionAccuracy,
                Device = device
            };
        }

        private static PlayerDevice MapPlayerDevice(string hmd, string controllerLeft, string controllerRight) {
            return new PlayerDevice {
                HMD = hmd ?? string.Empty,
                ControllerLeft = controllerLeft ?? string.Empty,
                ControllerRight = controllerRight ?? string.Empty
            };
        }

        private static LeaderboardStatus ParseLeaderboardStatus(Enum status) =>
            Enum.TryParse(status.ToString(), ignoreCase: true, out LeaderboardStatus parsed) ? parsed : LeaderboardStatus.Unranked;

        private static ScoreSaberPlayOutcome ParsePlayOutcome(Enum outcome) =>
            Enum.TryParse(outcome.ToString(), ignoreCase: true, out ScoreSaberPlayOutcome parsed) ? parsed : ScoreSaberPlayOutcome.Clear;

        private static int ToInt(double value) => Convert.ToInt32(value);

        private static long ToLong(string value) =>
            long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed) ? parsed : 0;

        private static string ToPlayerName(string playerNameInGame, string name) =>
            !string.IsNullOrEmpty(playerNameInGame) ? playerNameInGame : name ?? string.Empty;

        private static DateTimeOffset ParseOffset(string value) => ParseNullableOffset(value) ?? default;

        private static DateTimeOffset? ParseNullableOffset(string value) {
            if (string.IsNullOrEmpty(value)) {
                return null;
            }

            return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset parsed)
                ? parsed
                : (DateTimeOffset?)null;
        }

        private static DateTime ParseDate(string value) =>
            DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime parsed)
                ? parsed
                : default;
    }
}
