using ScoreSaber.Core;
using ScoreSaber.Features.Live.Compete.Services;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Players.Services;
using ScoreSaber.Features.MainMenu;
using System;
using System.Threading;
using System.Threading.Tasks;
using Zenject;

namespace ScoreSaber.Features.Leaderboards.UI {
    internal class LeaderboardPanelFlow : IInitializable, IDisposable {
        private readonly PanelView _panelView;
        private readonly GameSessionService _gameSessionService;
        private readonly CompeteDirectoryService _competeDirectoryService;
        private readonly LocalPlayerPanelSession _localPlayerPanelSession;
        private readonly ScoreSaberMenuNavigator _menuNavigator;
        private readonly LeaderboardModalFlow _modalFlow;
        private readonly LeaderboardMenu _menu;

        private bool _hasActiveTournaments;
        private CancellationTokenSource _tournamentActionsCancellation;

        public LeaderboardPanelFlow(
            PanelView panelView,
            GameSessionService gameSessionService,
            CompeteDirectoryService competeDirectoryService,
            LocalPlayerPanelSession localPlayerPanelSession,
            ScoreSaberMenuNavigator menuNavigator,
            LeaderboardModalFlow modalFlow,
            LeaderboardMenu menu) {

            _panelView = panelView;
            _gameSessionService = gameSessionService;
            _competeDirectoryService = competeDirectoryService;
            _localPlayerPanelSession = localPlayerPanelSession;
            _menuNavigator = menuNavigator;
            _modalFlow = modalFlow;
            _menu = menu;
        }

        public void Initialize() {
            _panelView.Disabled += _modalFlow.HideModals;
            _panelView.MenuSelected += PanelViewMenuSelected;
            _panelView.ProfileSelected += PanelViewProfileSelected;
            _panelView.GlobalRankSelected += PanelViewGlobalRankSelected;
            _panelView.CountryRankSelected += PanelViewCountryRankSelected;
            _menu.ProfileSelected += _menuNavigator.ShowMyProfile;
            _menu.RankingsSelected += _menuNavigator.ShowMain;
            _menu.CompeteSelected += _menuNavigator.ShowCompete;
            _menu.SettingsSelected += _modalFlow.ShowSettings;
            _menu.AboutSelected += _menuNavigator.ShowAbout;
            _modalFlow.PlayerScoresSelected += PlayerScoresSelected;
            _gameSessionService.LoginStatusChanged += GameSessionServiceLoginStatusChanged;
            _localPlayerPanelSession.StateChanged += _panelView.ApplyState;
            _localPlayerPanelSession.RefreshFailed += LocalPlayerPanelSessionRefreshFailed;
            _panelView.ApplyState(_localPlayerPanelSession.CurrentState);
            if (HasAuthenticatedGameSession()) {
                RefreshTournamentActionVisibility();
            }
        }

        private void PanelViewMenuSelected() {
            _modalFlow.CloseModals();
            _menu.Show(_panelView.MenuButton, HasAuthenticatedGameSession() && _hasActiveTournaments);
        }

        private void PanelViewProfileSelected() {
            if (_localPlayerPanelSession.CurrentState.Player != null) {
                _modalFlow.ShowLocalPlayerProfile();
            }
        }

        private void PanelViewGlobalRankSelected() {
            if (_localPlayerPanelSession.CurrentState.Player == null) {
                return;
            }

            _modalFlow.CloseModals();
            _menuNavigator.ShowGlobalAroundPlayer();
        }

        private void PanelViewCountryRankSelected() {
            Players.Domain.PlayerProfile player = _localPlayerPanelSession.CurrentState.Player;
            if (player == null) {
                return;
            }

            _modalFlow.CloseModals();
            _menuNavigator.ShowCountryAroundPlayer(player.Stats.CountryRank);
        }

        private void PlayerScoresSelected(string playerId) => _menuNavigator.ShowPlayerProfile(playerId, PlayerPlaysTab.Recent);

        private void LocalPlayerPanelSessionRefreshFailed(string message) => _panelView.SetPromptError(message, false, 1.5f);

        private void GameSessionServiceLoginStatusChanged(GameSessionService.LoginStatus loginStatus, string status) {
            if (loginStatus == GameSessionService.LoginStatus.Success) {
                RefreshTournamentActionVisibility();
                return;
            }

            _hasActiveTournaments = false;
            CancelTournamentActionRefresh();
        }

        private void RefreshTournamentActionVisibility() {
            if (!HasAuthenticatedGameSession()) {
                _hasActiveTournaments = false;
                return;
            }

            CancelTournamentActionRefresh();
            _tournamentActionsCancellation = new CancellationTokenSource();
            RefreshTournamentActionVisibility(_tournamentActionsCancellation).RunTask();
        }

        private async Task RefreshTournamentActionVisibility(CancellationTokenSource refreshSource) {
            bool? hasActiveTournaments = await HasActiveTournaments(refreshSource.Token);
            if (_tournamentActionsCancellation == refreshSource) {
                if (hasActiveTournaments is bool value) {
                    _hasActiveTournaments = value;
                }

                _tournamentActionsCancellation = null;
            }

            refreshSource.Dispose();
        }

        private async Task<bool?> HasActiveTournaments(CancellationToken cancellationToken) {
            try {
                return (await _competeDirectoryService.GetActiveTournaments(cancellationToken)).Count > 0;
            } catch (OperationCanceledException) {
                return null;
            } catch (Exception ex) {
                Plugin.Log.Warn($"Failed to refresh live tournament availability: {ex.Message}");
                return false;
            }
        }

        private bool HasAuthenticatedGameSession() {
            return _gameSessionService.HasAuthenticatedSession && _gameSessionService.Status == GameSessionService.LoginStatus.Success;
        }

        private void CancelTournamentActionRefresh() {
            if (_tournamentActionsCancellation == null) {
                return;
            }

            _tournamentActionsCancellation.Cancel();
            _tournamentActionsCancellation = null;
        }

        public void Dispose() {
            _panelView.Disabled -= _modalFlow.HideModals;
            _panelView.MenuSelected -= PanelViewMenuSelected;
            _panelView.ProfileSelected -= PanelViewProfileSelected;
            _panelView.GlobalRankSelected -= PanelViewGlobalRankSelected;
            _panelView.CountryRankSelected -= PanelViewCountryRankSelected;
            _menu.ProfileSelected -= _menuNavigator.ShowMyProfile;
            _menu.RankingsSelected -= _menuNavigator.ShowMain;
            _menu.CompeteSelected -= _menuNavigator.ShowCompete;
            _menu.SettingsSelected -= _modalFlow.ShowSettings;
            _menu.AboutSelected -= _menuNavigator.ShowAbout;
            _modalFlow.PlayerScoresSelected -= PlayerScoresSelected;
            _gameSessionService.LoginStatusChanged -= GameSessionServiceLoginStatusChanged;
            _localPlayerPanelSession.StateChanged -= _panelView.ApplyState;
            _localPlayerPanelSession.RefreshFailed -= LocalPlayerPanelSessionRefreshFailed;
            CancelTournamentActionRefresh();
        }
    }
}
