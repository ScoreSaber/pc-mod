using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.LocalPlays.Domain;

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
            DisplayAccuracy = score.Accuracy;
        }

        internal LeaderboardScore Score { get; }
        internal LeaderboardDetails Leaderboard { get; }
        internal double DisplayAccuracy { get; set; }
        internal LocalPlayRecord LocalRecord { get; set; }
    }
}
