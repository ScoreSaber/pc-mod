using ScoreSaber.Features.Leaderboards.Adapters.LeaderboardCore;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.Leaderboards.Services;
using ScoreSaber.Features.Leaderboards.UI;
using System;
using Zenject;

namespace ScoreSaber.Features.Leaderboards {
    internal sealed class LeaderboardScreenCoordinator : IInitializable, IDisposable {
        private readonly ScoreSaberLeaderboardCoreViewController _leaderboardViewController;
        private readonly LeaderboardScreenSession _leaderboardSession;
        private readonly LeaderboardModalFlow _modalFlow;

        public LeaderboardScreenCoordinator(
            ScoreSaberLeaderboardCoreViewController leaderboardViewController,
            LeaderboardScreenSession leaderboardSession,
            LeaderboardModalFlow modalFlow) {
            _leaderboardViewController = leaderboardViewController;
            _leaderboardSession = leaderboardSession;
            _modalFlow = modalFlow;
        }

        public void Initialize() {
            _leaderboardSession.StateChanged += LeaderboardStateChanged;
            _leaderboardViewController.ScoreSelected += _modalFlow.ShowScore;
            _leaderboardViewController.PlayerSelected += _modalFlow.ShowProfile;
            _leaderboardViewController.ScopeSelected += _leaderboardSession.SelectScope;
            _leaderboardViewController.MyPlaysToggled += _leaderboardSession.TogglePlayerPlays;
            _leaderboardViewController.PlayerPlaysSortToggled += _leaderboardSession.TogglePlayerPlaysSort;
            _leaderboardViewController.PlayerPlaysFilterClicked += _modalFlow.ShowPlayerPlaysFilter;
            _leaderboardViewController.PageUpRequested += _leaderboardSession.PageUp;
            _leaderboardViewController.PageDownRequested += _leaderboardSession.PageDown;
        }

        private void LeaderboardStateChanged(LeaderboardScreenState state) {
            Plugin.Log.Debug($"Leaderboard UI state: {state.Status}, scores={state.Leaderboard?.Scores.Length ?? 0}");
            _leaderboardViewController.ApplyState(state);
        }

        public void Dispose() {
            _leaderboardSession.StateChanged -= LeaderboardStateChanged;
            _leaderboardViewController.ScoreSelected -= _modalFlow.ShowScore;
            _leaderboardViewController.PlayerSelected -= _modalFlow.ShowProfile;
            _leaderboardViewController.ScopeSelected -= _leaderboardSession.SelectScope;
            _leaderboardViewController.MyPlaysToggled -= _leaderboardSession.TogglePlayerPlays;
            _leaderboardViewController.PlayerPlaysSortToggled -= _leaderboardSession.TogglePlayerPlaysSort;
            _leaderboardViewController.PlayerPlaysFilterClicked -= _modalFlow.ShowPlayerPlaysFilter;
            _leaderboardViewController.PageUpRequested -= _leaderboardSession.PageUp;
            _leaderboardViewController.PageDownRequested -= _leaderboardSession.PageDown;
        }
    }
}
