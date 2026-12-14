using Newtonsoft.Json.Linq;
using ScoreSaber.Core.Api;
using ScoreSaber.Core.Api.Paging;
using ScoreSaber.Core.Configuration;
using ScoreSaber.Core.Gameplay;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.LocalPlays.Domain;
using ScoreSaber.Features.LocalPlays.Services;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Players.Services;
using ScoreSaber.Features.Replays;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GeneratedApiException = ScoreSaber.Core.Api.Generated.ApiException;

namespace ScoreSaber.Features.Leaderboards.Services {
    internal class LeaderboardScreenLoader {
        private const int PageSize = 10;
        private const int OnlinePlayerPlaysFetchLimit = 100;

        private readonly BeatmapLevelsModel _beatmapLevelsModel;
        private readonly LeaderboardQueryService _leaderboardQueryService;
        private readonly BeatmapMaxScoreCache _maxScoreCache;
        private readonly BeatmapScoreTimelineService _timelineService;
        private readonly GameSessionService _gameSessionService;
        private readonly LocalPlayerPanelSession _localPlayerPanelSession;
        private readonly SettingsService _settings;
        private readonly IScoreSaberApiClient _apiClient;
        private readonly LocalPlayStore _localPlayStore;
        private readonly ReplayStorageService _replayStorageService;
        private readonly RecentReplayCache _recentReplayCache;

        private PlayerPlaysSnapshot _cachedPlayerPlays;

        public LeaderboardScreenLoader(
            BeatmapLevelsModel beatmapLevelsModel,
            LeaderboardQueryService leaderboardQueryService,
            BeatmapMaxScoreCache maxScoreCache,
            BeatmapScoreTimelineService timelineService,
            GameSessionService gameSessionService,
            LocalPlayerPanelSession localPlayerPanelSession,
            SettingsService settings,
            IScoreSaberApiClient apiClient,
            LocalPlayStore localPlayStore,
            ReplayStorageService replayStorageService,
            RecentReplayCache recentReplayCache) {
            _beatmapLevelsModel = beatmapLevelsModel;
            _leaderboardQueryService = leaderboardQueryService;
            _maxScoreCache = maxScoreCache;
            _timelineService = timelineService;
            _gameSessionService = gameSessionService;
            _localPlayerPanelSession = localPlayerPanelSession;
            _settings = settings;
            _apiClient = apiClient;
            _localPlayStore = localPlayStore;
            _replayStorageService = replayStorageService;
            _recentReplayCache = recentReplayCache;
        }

        internal void InvalidatePlayerPlaysCache() => _cachedPlayerPlays = null;

        internal bool TryBuildCachedPlayerPlaysState(BeatmapKey beatmapKey, int page, PlayerPlaysViewOptions options, out LeaderboardScreenState state) {
            PlayerPlaysSnapshot snapshot = _cachedPlayerPlays;
            if (snapshot != null && snapshot.Matches(beatmapKey, GetPlayerId())) {
                state = BuildPlayerPlaysState(snapshot, page, options);
                return true;
            }

            state = null;
            return false;
        }

        internal async Task<LeaderboardScreenState> Load(
            BeatmapKey beatmapKey,
            LeaderboardScreenScope scope,
            int page,
            bool viewingPlayerPlays,
            PlayerPlaysViewOptions playerPlaysOptions,
            CancellationToken cancellationToken) {
            BeatmapLevel beatmapLevel = _beatmapLevelsModel.GetBeatmapLevel(beatmapKey.levelId);
            if (beatmapLevel == null) {
                return LeaderboardScreenState.Failed(LeaderboardScreenStatus.Error, "Failed to load beatmap", scope: scope, viewingPlayerPlays: viewingPlayerPlays, playerPlaysOptions: playerPlaysOptions);
            }

            if (viewingPlayerPlays && scope == LeaderboardScreenScope.AroundPlayer) {
                return await LoadPlayerPlays(beatmapLevel, beatmapKey, page, playerPlaysOptions, cancellationToken);
            }

            if (!_gameSessionService.HasAuthenticatedSession) {
                _gameSessionService.EnsureAuthenticated();
                if (_gameSessionService.Status != GameSessionService.LoginStatus.Error) {
                    return LeaderboardScreenState.Loading(scope, false, playerPlaysOptions);
                }

                return LeaderboardScreenState.Failed(LeaderboardScreenStatus.Error, "Authentication failed. Restart Beat Saber and try again.", scope: scope, viewingPlayerPlays: false, playerPlaysOptions: playerPlaysOptions);
            }

            bool filterAroundCountry = ShouldFilterAroundCountry(scope);
            int maxScore = await _maxScoreCache.GetMaxScore(beatmapLevel, beatmapKey);
            LeaderboardMap leaderboard;
            try {
                leaderboard = await _leaderboardQueryService.GetLeaderboardData(maxScore, beatmapLevel, beatmapKey, scope, page, filterAroundCountry, cancellationToken);
            } catch (GeneratedApiException ex) {
                string message = GetApiMessage(ex);
                if (ex.StatusCode == 404 && message.IndexOf("Leaderboard not found", StringComparison.OrdinalIgnoreCase) >= 0) {
                    return LeaderboardScreenState.Failed(LeaderboardScreenStatus.NoLeaderboard, "Play this level to create a ScoreSaber leaderboard", scope: scope, viewingPlayerPlays: false, playerPlaysOptions: playerPlaysOptions);
                }

                if (ex.StatusCode == 404 && message.IndexOf("hasn't set a score", StringComparison.OrdinalIgnoreCase) >= 0) {
                    return LeaderboardScreenState.Failed(LeaderboardScreenStatus.NoPlayerScore, message, scope: scope, viewingPlayerPlays: false, playerPlaysOptions: playerPlaysOptions);
                }

                return LeaderboardScreenState.Failed(LeaderboardScreenStatus.Error, message, scope: scope, viewingPlayerPlays: false, playerPlaysOptions: playerPlaysOptions);
            }

            await AttachLocalRecordsAsync(leaderboard);
            return CreateLoadedState(leaderboard, scope, filterAroundCountry, page, playerPlaysOptions);
        }

        private async Task<LeaderboardScreenState> LoadPlayerPlays(
            BeatmapLevel beatmapLevel,
            BeatmapKey beatmapKey,
            int page,
            PlayerPlaysViewOptions options,
            CancellationToken cancellationToken) {
            string playerId = GetPlayerId();
            PlayerPlaysSnapshot cached = _cachedPlayerPlays;
            if (cached != null && cached.Matches(beatmapKey, playerId)) {
                return BuildPlayerPlaysState(cached, page, options);
            }

            string songHash = ScoreSaberBeatmapKey.GetSongHash(beatmapKey);
            int difficulty = ScoreSaberBeatmapKey.ToDifficultyRating(beatmapKey);
            string gameMode = ScoreSaberBeatmapKey.ToGameMode(beatmapKey);

            int maxScore = await _maxScoreCache.GetMaxScore(beatmapLevel, beatmapKey);
            Task<IReadOnlyList<LocalPlayRecord>> localRecordsTask = _localPlayStore.GetLeaderboardPlaysAsync(songHash, difficulty, gameMode, playerId);

            LeaderboardDetails details = null;
            var onlinePlays = new List<PlayerPlay>();

            if (_gameSessionService.HasAuthenticatedSession && !string.IsNullOrEmpty(playerId)) {
                try {
                    var detailsQuery = new LeaderboardQuery {
                        SongHash = songHash,
                        GameMode = gameMode,
                        Difficulty = difficulty
                    };
                    details = await _apiClient.GetLeaderboardDetails(detailsQuery, cancellationToken);
                    if (details != null && details.Id > 0) {
                        PagedResult<PlayerPlay> onlineResult = await _apiClient.GetPlayerLeaderboardPlays(playerId, details.Id, 1, OnlinePlayerPlaysFetchLimit, cancellationToken);
                        if (onlineResult?.Items != null) {
                            onlinePlays.AddRange(onlineResult.Items);
                        }
                    }
                } catch (OperationCanceledException) {
                    throw;
                } catch (Exception ex) {
                    Plugin.Log.Debug($"Couldn't fetch online plays for leaderboard {songHash}, showing local plays: {ex.Message}");
                }
            }

            if (details == null) {
                details = CreateLocalLeaderboardDetails(beatmapLevel, beatmapKey, songHash, difficulty, gameMode, maxScore);
            }

            IReadOnlyList<LocalPlayRecord> localRecords = await localRecordsTask;
            var infoMap = new LeaderboardInfoMap(details, beatmapLevel, beatmapKey);
            var matchedLocalPlayIds = new HashSet<string>(StringComparer.Ordinal);
            var onlineMatches = new LocalPlayRecord[onlinePlays.Count];
            bool needsTimeline = false;

            for (int i = 0; i < onlinePlays.Count; i++) {
                LeaderboardScore score = onlinePlays[i].Score;
                LocalPlayRecord matched = _localPlayStore.TryFindMatchCached(songHash, difficulty, gameMode, score);
                onlineMatches[i] = matched;
                if (matched != null) {
                    matchedLocalPlayIds.Add(matched.PlayId);
                }

                if (BeatmapScoreTimelineService.NeedsPartialAccuracy(score) && (matched == null || !matched.PartialAccuracy.HasValue)) {
                    needsTimeline = true;
                }
            }

            if (!needsTimeline) {
                for (int i = 0; i < localRecords.Count; i++) {
                    LocalPlayRecord record = localRecords[i];
                    if (!matchedLocalPlayIds.Contains(record.PlayId)
                        && record.PlayOutcome != ScoreSaberPlayOutcome.Clear
                        && !record.PartialAccuracy.HasValue
                        && record.PlayOutcomeTime > 0d) {
                        needsTimeline = true;
                        break;
                    }
                }
            }

            BeatmapScoreTimeline timeline = needsTimeline
                ? await _timelineService.GetTimeline(beatmapLevel, beatmapKey, cancellationToken)
                : null;

            var merged = new List<ScoreMap>(onlinePlays.Count + localRecords.Count);
            PlayerSummary localPlayerSummary = BuildLocalPlayerSummary(onlinePlays);

            for (int i = 0; i < onlinePlays.Count; i++) {
                LeaderboardScore score = onlinePlays[i].Score;
                EnsurePlayerSummaryPopulated(score, localPlayerSummary);
                LocalPlayRecord matched = onlineMatches[i];
                bool hasLocalReplay = (matched != null && _localPlayStore.HasReplay(matched)) || _recentReplayCache.Has(details, score);
                double? accuracyPercent = ResolvePlayAccuracyPercent(score, matched?.PartialAccuracy, score.Accuracy, timeline, maxScore);
                merged.Add(new ScoreMap(score, infoMap, maxScore, _replayStorageService, accuracyPercent, matched, isPlayerPlayHistory: true, hasLocalPlayReplay: hasLocalReplay));
            }

            for (int i = 0; i < localRecords.Count; i++) {
                LocalPlayRecord record = localRecords[i];
                if (matchedLocalPlayIds.Contains(record.PlayId)) {
                    continue;
                }

                bool hasReplay = _localPlayStore.HasReplay(record);
                LeaderboardScore score = record.ToLeaderboardScore(localPlayerSummary, hasReplay);
                double? accuracyPercent = ResolvePlayAccuracyPercent(score, record.PartialAccuracy, record.FullMapAccuracy, timeline, maxScore);
                merged.Add(new ScoreMap(score, infoMap, maxScore, _replayStorageService, accuracyPercent, record, isPlayerPlayHistory: true, hasLocalPlayReplay: hasReplay));
            }

            cancellationToken.ThrowIfCancellationRequested();
            var snapshot = new PlayerPlaysSnapshot(beatmapKey, playerId, infoMap, merged.ToArray());
            _cachedPlayerPlays = snapshot;
            return BuildPlayerPlaysState(snapshot, page, options);
        }

        private static LeaderboardScreenState BuildPlayerPlaysState(PlayerPlaysSnapshot snapshot, int page, PlayerPlaysViewOptions options) {
            var filtered = new List<ScoreMap>(snapshot.AllPlays.Length);
            for (int i = 0; i < snapshot.AllPlays.Length; i++) {
                ScoreMap play = snapshot.AllPlays[i];
                if (options.Filter.Matches(play.Score.PlayOutcome)) {
                    filtered.Add(play);
                }
            }

            filtered.Sort((a, b) => ComparePlayerPlays(a, b, options));

            int skip = Math.Max(0, (page - 1) * PageSize);
            ScoreMap[] pageItems = filtered.Skip(skip).Take(PageSize).ToArray();
            var leaderboardMap = new LeaderboardMap(snapshot.InfoMap, pageItems);

            if (pageItems.Length == 0) {
                bool hasFilteredOutPlays = snapshot.AllPlays.Length > 0 && filtered.Count == 0;
                string emptyMessage;
                if (snapshot.AllPlays.Length == 0) {
                    emptyMessage = "No plays recorded on this leaderboard yet";
                } else if (options.Filter.EnabledCount == 0) {
                    emptyMessage = "All play filters are disabled";
                } else if (hasFilteredOutPlays) {
                    emptyMessage = "No plays match the selected filters";
                } else {
                    emptyMessage = "No more plays on this page";
                }

                return LeaderboardScreenState.Failed(
                    LeaderboardScreenStatus.Empty,
                    emptyMessage,
                    leaderboardMap,
                    page > 1,
                    LeaderboardScreenScope.AroundPlayer,
                    viewingPlayerPlays: true,
                    playerPlaysOptions: options,
                    hasFilteredOutPlays: hasFilteredOutPlays);
            }

            bool canPageUp = page > 1;
            bool canPageDown = skip + pageItems.Length < filtered.Count;
            return LeaderboardScreenState.Loaded(
                leaderboardMap,
                canPageUp,
                canPageDown,
                LeaderboardScreenScope.AroundPlayer,
                viewingPlayerPlays: true,
                playerPlaysOptions: options,
                pageStartRank: skip + 1);
        }

        private static int ComparePlayerPlays(ScoreMap a, ScoreMap b, PlayerPlaysViewOptions options) {
            int comparison;
            if (options.SortField == PlayerPlaysSortField.Accuracy) {
                comparison = options.SortDescending
                    ? b.Accuracy.CompareTo(a.Accuracy)
                    : a.Accuracy.CompareTo(b.Accuracy);
                if (comparison != 0) {
                    return comparison;
                }

                comparison = b.Score.CreatedAt.CompareTo(a.Score.CreatedAt);
                if (comparison != 0) {
                    return comparison;
                }
            } else {
                comparison = options.SortDescending
                    ? b.Score.CreatedAt.CompareTo(a.Score.CreatedAt)
                    : a.Score.CreatedAt.CompareTo(b.Score.CreatedAt);
                if (comparison != 0) {
                    return comparison;
                }

                comparison = b.Accuracy.CompareTo(a.Accuracy);
                if (comparison != 0) {
                    return comparison;
                }
            }

            return b.Score.ModifiedScore.CompareTo(a.Score.ModifiedScore);
        }

        private static void EnsurePlayerSummaryPopulated(LeaderboardScore score, PlayerSummary fallback) {
            if (score == null || fallback == null) {
                return;
            }

            if (score.Player == null) {
                score.Player = fallback;
                return;
            }

            if (string.IsNullOrEmpty(score.Player.Id)) {
                score.Player.Id = fallback.Id;
            }

            if (string.IsNullOrEmpty(score.Player.Name)) {
                score.Player.Name = fallback.Name;
            }

            if (string.IsNullOrEmpty(score.Player.Avatar)) {
                score.Player.Avatar = fallback.Avatar;
            }

            if (string.IsNullOrEmpty(score.Player.Country)) {
                score.Player.Country = fallback.Country;
            }

            if (string.IsNullOrEmpty(score.Player.Role)) {
                score.Player.Role = fallback.Role;
            }

            if (score.Player.Permissions == 0) {
                score.Player.Permissions = fallback.Permissions;
            }
        }

        private async Task AttachLocalRecordsAsync(LeaderboardMap leaderboard) {
            if (leaderboard == null) {
                return;
            }

            string playerId = GetPlayerId();
            if (string.IsNullOrEmpty(playerId)) {
                return;
            }

            bool hasLocalRow = leaderboard.PlayerScore != null && string.Equals(leaderboard.PlayerScore.Score.Player?.Id, playerId, StringComparison.Ordinal);
            if (!hasLocalRow) {
                for (int i = 0; i < leaderboard.Scores.Length; i++) {
                    if (string.Equals(leaderboard.Scores[i].Score.Player?.Id, playerId, StringComparison.Ordinal)) {
                        hasLocalRow = true;
                        break;
                    }
                }
            }

            if (!hasLocalRow) {
                return;
            }

            string songHash = leaderboard.LeaderboardInfo.SongHash;
            int difficulty = ScoreSaberBeatmapKey.ToDifficultyRating(leaderboard.LeaderboardInfo.BeatmapKey);
            string gameMode = ScoreSaberBeatmapKey.ToGameMode(leaderboard.LeaderboardInfo.BeatmapKey);

            await TryAttachLocalRecordAsync(leaderboard.PlayerScore, playerId, songHash, difficulty, gameMode);
            for (int i = 0; i < leaderboard.Scores.Length; i++) {
                await TryAttachLocalRecordAsync(leaderboard.Scores[i], playerId, songHash, difficulty, gameMode);
            }
        }

        private async Task TryAttachLocalRecordAsync(ScoreMap scoreMap, string playerId, string songHash, int difficulty, string gameMode) {
            if (scoreMap == null || !string.Equals(scoreMap.Score.Player?.Id, playerId, StringComparison.Ordinal)) {
                return;
            }

            LocalPlayRecord record = await _localPlayStore.TryFindMatchAsync(songHash, difficulty, gameMode, scoreMap.Score);
            if (record == null) {
                return;
            }

            scoreMap.LocalRecord = record;
            if (_localPlayStore.HasReplay(record)) {
                scoreMap.HasLocalReplay = true;
                scoreMap.Score.HasReplay = true;
            }
        }

        private static double? ResolvePlayAccuracyPercent(LeaderboardScore score, double? cachedPartialAccuracy, double fallbackFullMapAccuracy, BeatmapScoreTimeline timeline, int fullMapMaxScore) {
            if (score.PlayOutcome != ScoreSaberPlayOutcome.Clear) {
                if (cachedPartialAccuracy.HasValue) {
                    return cachedPartialAccuracy.Value * 100d;
                }

                double? computed = BeatmapScoreTimelineService.ComputePartialAccuracy(score, timeline);
                if (computed.HasValue) {
                    return computed.Value * 100d;
                }
            }

            if (fallbackFullMapAccuracy > 0d) {
                return fallbackFullMapAccuracy * 100d;
            }

            return fullMapMaxScore > 0 ? (double?)null : 0d;
        }

        private PlayerSummary BuildLocalPlayerSummary(List<PlayerPlay> onlinePlays) {
            PlayerProfile panelProfile = _localPlayerPanelSession.CurrentState.Player;
            for (int i = 0; i < onlinePlays.Count; i++) {
                PlayerSummary player = onlinePlays[i].Score?.Player;
                if (player != null && !string.IsNullOrEmpty(player.Name)) {
                    return MergePlayerSummaries(player, panelProfile);
                }
            }

            if (panelProfile != null && !string.IsNullOrEmpty(panelProfile.Name)) {
                return panelProfile;
            }

            if (_gameSessionService.GameSession?.Player != null && !string.IsNullOrEmpty(_gameSessionService.GameSession.Player.Name)) {
                return MergePlayerSummaries(_gameSessionService.GameSession.Player, panelProfile);
            }

            return new PlayerSummary {
                Id = _gameSessionService.LocalPlayerInfo?.playerId ?? string.Empty,
                Name = _gameSessionService.LocalPlayerInfo?.playerName ?? string.Empty,
                Country = panelProfile?.Country ?? string.Empty,
                Role = panelProfile?.Role ?? string.Empty,
                Avatar = panelProfile?.Avatar ?? string.Empty,
                Permissions = panelProfile?.Permissions ?? 0
            };
        }

        private static PlayerSummary MergePlayerSummaries(PlayerSummary primary, PlayerSummary fallback) {
            if (fallback == null) {
                return primary;
            }

            return new PlayerSummary {
                Id = !string.IsNullOrEmpty(primary.Id) ? primary.Id : fallback.Id,
                Name = !string.IsNullOrEmpty(primary.Name) ? primary.Name : fallback.Name,
                Country = !string.IsNullOrEmpty(primary.Country) ? primary.Country : fallback.Country,
                Role = !string.IsNullOrEmpty(primary.Role) ? primary.Role : fallback.Role,
                Avatar = !string.IsNullOrEmpty(primary.Avatar) ? primary.Avatar : fallback.Avatar,
                Permissions = primary.Permissions != 0 ? primary.Permissions : fallback.Permissions
            };
        }

        private static LeaderboardDetails CreateLocalLeaderboardDetails(BeatmapLevel beatmapLevel, BeatmapKey beatmapKey, string songHash, int difficulty, string gameMode, int maxScore) {
            return new LeaderboardDetails {
                Id = 0,
                SongHash = songHash,
                SongName = beatmapLevel.songName ?? string.Empty,
                SongSubName = beatmapLevel.songSubName ?? string.Empty,
                SongAuthorName = beatmapLevel.songAuthorName ?? string.Empty,
                LevelAuthorName = beatmapLevel.allMappers != null ? string.Join(", ", beatmapLevel.allMappers) : string.Empty,
                Difficulty = difficulty,
                GameMode = gameMode,
                MaxScore = maxScore,
                Status = LeaderboardStatus.Unranked
            };
        }

        private LeaderboardScreenState CreateLoadedState(LeaderboardMap leaderboard, LeaderboardScreenScope scope, bool filterAroundCountry, int page, PlayerPlaysViewOptions playerPlaysOptions) {
            bool hasPlayerScore = HasPlayerScore(leaderboard);
            bool canPage = CanPageScope(scope, filterAroundCountry);
            if (scope == LeaderboardScreenScope.AroundPlayer && !hasPlayerScore && !filterAroundCountry) {
                return LeaderboardScreenState.Failed(LeaderboardScreenStatus.NoPlayerScore, "You haven't set a score on this leaderboard", leaderboard, scope: scope, viewingPlayerPlays: false, playerPlaysOptions: playerPlaysOptions);
            }

            if (leaderboard.Scores.Length == 0) {
                string emptyText = page > 1 ? "No scores on this page" : "No scores on this leaderboard, be the first!";
                return LeaderboardScreenState.Failed(LeaderboardScreenStatus.Empty, emptyText, leaderboard, canPage && page > 1, scope: scope, viewingPlayerPlays: false, playerPlaysOptions: playerPlaysOptions);
            }

            return LeaderboardScreenState.Loaded(leaderboard, canPage && page > 1, canPage && leaderboard.Scores.Length >= PageSize, scope: scope, viewingPlayerPlays: false, playerPlaysOptions: playerPlaysOptions);
        }

        private bool ShouldFilterAroundCountry(LeaderboardScreenScope scope) => scope == LeaderboardScreenScope.Country && _settings.Current.enableCountryLeaderboards;

        private static bool CanPageScope(LeaderboardScreenScope scope, bool filterAroundCountry) => scope != LeaderboardScreenScope.AroundPlayer || filterAroundCountry;

        private static string GetApiMessage(GeneratedApiException ex) {
            if (!string.IsNullOrEmpty(ex.Response)) {
                try {
                    JObject body = JObject.Parse(ex.Response);
                    string message = body.Value<string>("message") ?? body.Value<string>("errorMessage") ?? body.Value<string>("error");
                    if (!string.IsNullOrEmpty(message)) {
                        return message;
                    }
                } catch (Exception) {
                }
            }

            return string.IsNullOrEmpty(ex.Message) ? "Failed to load leaderboard" : ex.Message;
        }

        private string GetPlayerId() => _gameSessionService.GameSession != null ? _gameSessionService.GameSession.PlayerId : _gameSessionService.LocalPlayerInfo != null ? _gameSessionService.LocalPlayerInfo.playerId : string.Empty;

        private bool HasPlayerScore(LeaderboardMap leaderboard) => Array.Exists(leaderboard.Scores, score => score.Score.Player.Id == GetPlayerId());

        private sealed class PlayerPlaysSnapshot {
            private readonly BeatmapKey _beatmapKey;
            private readonly string _playerId;

            internal LeaderboardInfoMap InfoMap { get; }
            internal ScoreMap[] AllPlays { get; }

            internal PlayerPlaysSnapshot(BeatmapKey beatmapKey, string playerId, LeaderboardInfoMap infoMap, ScoreMap[] allPlays) {
                _beatmapKey = beatmapKey;
                _playerId = playerId ?? string.Empty;
                InfoMap = infoMap;
                AllPlays = allPlays;
            }

            internal bool Matches(BeatmapKey beatmapKey, string playerId) =>
                _beatmapKey.Equals(beatmapKey) && string.Equals(_playerId, playerId ?? string.Empty, StringComparison.Ordinal);
        }
    }
}
