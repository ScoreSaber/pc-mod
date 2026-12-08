namespace ScoreSaber.Features.Leaderboards.Domain {
    internal enum LeaderboardScreenScope {
        Global,
        AroundPlayer,
        Friends,
        Country
    }

    internal enum LeaderboardScreenStatus {
        Loading,
        Loaded,
        Empty,
        NoLeaderboard,
        NoPlayerScore,
        Error
    }

    internal class LeaderboardScreenState {
        internal LeaderboardScreenStatus Status { get; private set; }
        internal LeaderboardMap Leaderboard { get; private set; }
        internal string ErrorText { get; private set; }
        internal bool CanPageUp { get; private set; }
        internal bool CanPageDown { get; private set; }

        private LeaderboardScreenState() {
            ErrorText = string.Empty;
        }

        internal static LeaderboardScreenState Loading() {
            return new LeaderboardScreenState {
                Status = LeaderboardScreenStatus.Loading
            };
        }

        internal static LeaderboardScreenState Loaded(LeaderboardMap leaderboard, bool canPageUp, bool canPageDown) {
            return new LeaderboardScreenState {
                Status = LeaderboardScreenStatus.Loaded,
                Leaderboard = leaderboard,
                CanPageUp = canPageUp,
                CanPageDown = canPageDown
            };
        }

        internal static LeaderboardScreenState Failed(LeaderboardScreenStatus status, string errorText, LeaderboardMap leaderboard = null, bool canPageUp = false) {
            return new LeaderboardScreenState {
                Status = status,
                Leaderboard = leaderboard,
                ErrorText = errorText,
                CanPageUp = canPageUp
            };
        }
    }
}
