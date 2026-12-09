using ScoreSaber.Core.Gameplay;
using System;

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

    internal enum PlayerPlaysSortField {
        Time,
        Accuracy
    }

    internal readonly struct PlayerPlaysFilter : IEquatable<PlayerPlaysFilter> {
        internal bool Clears { get; }
        internal bool Restarts { get; }
        internal bool Quits { get; }
        internal bool Fails { get; }

        internal static PlayerPlaysFilter All => new PlayerPlaysFilter(true, true, true, true);

        internal int EnabledCount => (Clears ? 1 : 0) + (Restarts ? 1 : 0) + (Quits ? 1 : 0) + (Fails ? 1 : 0);

        internal PlayerPlaysFilter(bool clears, bool restarts, bool quits, bool fails) {
            Clears = clears;
            Restarts = restarts;
            Quits = quits;
            Fails = fails;
        }

        internal bool Matches(ScoreSaberPlayOutcome outcome) {
            switch (outcome) {
                case ScoreSaberPlayOutcome.Clear:
                    return Clears;
                case ScoreSaberPlayOutcome.Restart:
                    return Restarts;
                case ScoreSaberPlayOutcome.Quit:
                    return Quits;
                case ScoreSaberPlayOutcome.Fail:
                    return Fails;
                default:
                    return true;
            }
        }

        internal PlayerPlaysFilter With(bool? clears = null, bool? restarts = null, bool? quits = null, bool? fails = null) =>
            new PlayerPlaysFilter(clears ?? Clears, restarts ?? Restarts, quits ?? Quits, fails ?? Fails);

        public bool Equals(PlayerPlaysFilter other) =>
            Clears == other.Clears && Restarts == other.Restarts && Quits == other.Quits && Fails == other.Fails;

        public override bool Equals(object obj) => obj is PlayerPlaysFilter other && Equals(other);

        public override int GetHashCode() => (Clears ? 1 : 0) | (Restarts ? 2 : 0) | (Quits ? 4 : 0) | (Fails ? 8 : 0);
    }

    internal readonly struct PlayerPlaysViewOptions : IEquatable<PlayerPlaysViewOptions> {
        internal PlayerPlaysSortField SortField { get; }
        internal bool SortDescending { get; }
        internal PlayerPlaysFilter Filter { get; }

        internal static PlayerPlaysViewOptions Default => new PlayerPlaysViewOptions(PlayerPlaysSortField.Time, true, PlayerPlaysFilter.All);

        internal PlayerPlaysViewOptions(PlayerPlaysSortField sortField, bool sortDescending, PlayerPlaysFilter filter) {
            SortField = sortField;
            SortDescending = sortDescending;
            Filter = filter;
        }

        public bool Equals(PlayerPlaysViewOptions other) =>
            SortField == other.SortField && SortDescending == other.SortDescending && Filter.Equals(other.Filter);

        public override bool Equals(object obj) => obj is PlayerPlaysViewOptions other && Equals(other);

        public override int GetHashCode() {
            unchecked {
                int hash = ((int)SortField * 397) ^ (SortDescending ? 1 : 0);
                return (hash * 397) ^ Filter.GetHashCode();
            }
        }
    }

    internal class LeaderboardScreenState {
        internal LeaderboardScreenStatus Status { get; private set; }
        internal LeaderboardScreenScope Scope { get; private set; }
        internal bool ViewingPlayerPlays { get; private set; }
        internal PlayerPlaysViewOptions PlayerPlaysOptions { get; private set; } = PlayerPlaysViewOptions.Default;
        internal int PageStartRank { get; private set; } = 1;
        internal bool HasFilteredOutPlays { get; private set; }
        internal LeaderboardMap Leaderboard { get; private set; }
        internal string ErrorText { get; private set; }
        internal bool CanPageUp { get; private set; }
        internal bool CanPageDown { get; private set; }

        private LeaderboardScreenState() {
            ErrorText = string.Empty;
        }

        internal static LeaderboardScreenState Loading(
            LeaderboardScreenScope scope = LeaderboardScreenScope.Global,
            bool viewingPlayerPlays = false,
            PlayerPlaysViewOptions? playerPlaysOptions = null) {
            return new LeaderboardScreenState {
                Status = LeaderboardScreenStatus.Loading,
                Scope = scope,
                ViewingPlayerPlays = viewingPlayerPlays,
                PlayerPlaysOptions = playerPlaysOptions ?? PlayerPlaysViewOptions.Default
            };
        }

        internal static LeaderboardScreenState Loaded(
            LeaderboardMap leaderboard,
            bool canPageUp,
            bool canPageDown,
            LeaderboardScreenScope scope = LeaderboardScreenScope.Global,
            bool viewingPlayerPlays = false,
            PlayerPlaysViewOptions? playerPlaysOptions = null,
            int pageStartRank = 1) {
            return new LeaderboardScreenState {
                Status = LeaderboardScreenStatus.Loaded,
                Scope = scope,
                ViewingPlayerPlays = viewingPlayerPlays,
                PlayerPlaysOptions = playerPlaysOptions ?? PlayerPlaysViewOptions.Default,
                PageStartRank = pageStartRank,
                Leaderboard = leaderboard,
                CanPageUp = canPageUp,
                CanPageDown = canPageDown
            };
        }

        internal static LeaderboardScreenState Failed(
            LeaderboardScreenStatus status,
            string errorText,
            LeaderboardMap leaderboard = null,
            bool canPageUp = false,
            LeaderboardScreenScope scope = LeaderboardScreenScope.Global,
            bool viewingPlayerPlays = false,
            PlayerPlaysViewOptions? playerPlaysOptions = null,
            bool hasFilteredOutPlays = false) {
            return new LeaderboardScreenState {
                Status = status,
                Scope = scope,
                ViewingPlayerPlays = viewingPlayerPlays,
                PlayerPlaysOptions = playerPlaysOptions ?? PlayerPlaysViewOptions.Default,
                HasFilteredOutPlays = hasFilteredOutPlays,
                Leaderboard = leaderboard,
                ErrorText = errorText,
                CanPageUp = canPageUp
            };
        }
    }
}
