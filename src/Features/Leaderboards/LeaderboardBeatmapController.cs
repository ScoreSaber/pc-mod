using LeaderboardCore.Interfaces;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.Leaderboards.Services;
using ScoreSaber.Features.Players.Services;

namespace ScoreSaber.Features.Leaderboards {
    internal partial class LeaderboardBeatmapController : INotifyLeaderboardSet {
        private readonly GameSessionService _gameSessionService;
        private readonly LeaderboardScreenSession _leaderboardSession;

        public LeaderboardBeatmapController(
            GameSessionService gameSessionService,
            LeaderboardScreenSession leaderboardSession) {
            _gameSessionService = gameSessionService;
            _leaderboardSession = leaderboardSession;
        }

        public void OnLeaderboardSet(BeatmapKey beatmapKey) {
            if (!ScoreSaberBeatmapKey.IsSupported(beatmapKey)) {
                _leaderboardSession.ClearBeatmap();
                return;
            }

            _gameSessionService.EnsureAuthenticated();
            _leaderboardSession.SetBeatmap(beatmapKey);
        }
    }
}
