using ScoreSaber.Core.Configuration;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.Players.Services;
using System;
using Newtonsoft.Json.Linq;
using System.Threading;
using System.Threading.Tasks;
using GeneratedApiException = ScoreSaber.Core.Api.Generated.ApiException;

namespace ScoreSaber.Features.Leaderboards.Services {
    internal class LeaderboardScreenLoader {
        private const int PageSize = 10;

        private readonly BeatmapLevelsModel _beatmapLevelsModel;
        private readonly LeaderboardQueryService _leaderboardQueryService;
        private readonly BeatmapMaxScoreCache _maxScoreCache;
        private readonly GameSessionService _gameSessionService;
        private readonly SettingsService _settings;

        public LeaderboardScreenLoader(
            BeatmapLevelsModel beatmapLevelsModel,
            LeaderboardQueryService leaderboardQueryService,
            BeatmapMaxScoreCache maxScoreCache,
            GameSessionService gameSessionService,
            SettingsService settings) {
            _beatmapLevelsModel = beatmapLevelsModel;
            _leaderboardQueryService = leaderboardQueryService;
            _maxScoreCache = maxScoreCache;
            _gameSessionService = gameSessionService;
            _settings = settings;
        }

        internal async Task<LeaderboardScreenState> Load(BeatmapKey beatmapKey, LeaderboardScreenScope scope, int page, CancellationToken cancellationToken) {
            BeatmapLevel beatmapLevel = _beatmapLevelsModel.GetBeatmapLevel(beatmapKey.levelId);
            if (beatmapLevel == null) {
                return LeaderboardScreenState.Failed(LeaderboardScreenStatus.Error, "Failed to load beatmap");
            }

            if (!_gameSessionService.HasAuthenticatedSession) {
                _gameSessionService.EnsureAuthenticated();
                if (_gameSessionService.Status != GameSessionService.LoginStatus.Error) {
                    return LeaderboardScreenState.Loading();
                }

                return LeaderboardScreenState.Failed(LeaderboardScreenStatus.Error, "Authentication failed. Restart Beat Saber and try again.");
            }

            bool filterAroundCountry = ShouldFilterAroundCountry(scope);
            int maxScore = await _maxScoreCache.GetMaxScore(beatmapLevel, beatmapKey);
            LeaderboardMap leaderboard;
            try {
                leaderboard = await _leaderboardQueryService.GetLeaderboardData(maxScore, beatmapLevel, beatmapKey, scope, page, filterAroundCountry, cancellationToken);
            } catch (GeneratedApiException ex) {
                string message = GetApiMessage(ex);
                if (ex.StatusCode == 404 && message.IndexOf("Leaderboard not found", StringComparison.OrdinalIgnoreCase) >= 0) {
                    return LeaderboardScreenState.Failed(LeaderboardScreenStatus.NoLeaderboard, "Play this level to create a ScoreSaber leaderboard");
                }

                if (ex.StatusCode == 404 && message.IndexOf("hasn't set a score", StringComparison.OrdinalIgnoreCase) >= 0) {
                    return LeaderboardScreenState.Failed(LeaderboardScreenStatus.NoPlayerScore, message);
                }

                return LeaderboardScreenState.Failed(LeaderboardScreenStatus.Error, message);
            }

            return CreateLoadedState(leaderboard, scope, filterAroundCountry, page);
        }

        private LeaderboardScreenState CreateLoadedState(LeaderboardMap leaderboard, LeaderboardScreenScope scope, bool filterAroundCountry, int page) {
            bool hasPlayerScore = HasPlayerScore(leaderboard);
            bool canPage = CanPageScope(scope, filterAroundCountry);
            if (scope == LeaderboardScreenScope.AroundPlayer && !hasPlayerScore && !filterAroundCountry) {
                return LeaderboardScreenState.Failed(LeaderboardScreenStatus.NoPlayerScore, "You haven't set a score on this leaderboard", leaderboard);
            }

            if (leaderboard.Scores.Length == 0) {
                string emptyText = page > 1 ? "No scores on this page" : "No scores on this leaderboard, be the first!";
                return LeaderboardScreenState.Failed(LeaderboardScreenStatus.Empty, emptyText, leaderboard, canPage && page > 1);
            }

            return LeaderboardScreenState.Loaded(leaderboard, canPage && page > 1, canPage && leaderboard.Scores.Length >= PageSize);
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

        private bool HasPlayerScore(LeaderboardMap leaderboard) => Array.Exists(leaderboard.Scores, score => score.Score.Player.Id == _gameSessionService.LocalPlayerInfo.playerId);
    }
}
