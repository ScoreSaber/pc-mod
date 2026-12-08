using ScoreSaber.Features.Leaderboards.Domain;

namespace ScoreSaber.Features.Players.Domain {
    internal enum PlayerPlaysTab {
        Top,
        Recent,
        All
    }

    internal sealed class PlayerPlay {
        internal PlayerPlay(LeaderboardScore score, LeaderboardDetails leaderboard) {
            Score = score;
            Leaderboard = leaderboard;
        }

        internal LeaderboardScore Score { get; }
        internal LeaderboardDetails Leaderboard { get; }
    }
}
