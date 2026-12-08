using HMUI;
using ScoreSaber.Core;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Players.Services;
using System;
using System.Threading;
using System.Threading.Tasks;
using Zenject;

namespace ScoreSaber.Features.MainMenu.MainFlow.PlayerProfile {
    internal sealed class PlayerProfileFlowCoordinator : FlowCoordinator, IScoreSaberFlowCoordinator {
        private FlowCoordinator _lastFlowCoordinator;
        private PlayerScoresViewController _scoresViewController;
        private PlayerOverviewViewController _overviewViewController;
        private PlayerProfileService _playerProfileService;
        private GameSessionService _gameSessionService;
        private CancellationTokenSource _profileCancellation;
        private string _playerId;

        internal event Action<BeatmapLevel, BeatmapKey> MapSelected;

        FlowCoordinator IScoreSaberFlowCoordinator.FlowCoordinator => this;

        [Inject]
        private void Construct(
            PlayerScoresViewController scoresViewController,
            PlayerOverviewViewController overviewViewController,
            PlayerProfileService playerProfileService,
            GameSessionService gameSessionService) {

            _scoresViewController = scoresViewController;
            _overviewViewController = overviewViewController;
            _playerProfileService = playerProfileService;
            _gameSessionService = gameSessionService;
            _scoresViewController.MapSelected += OnMapSelected;
        }

        internal void Prepare(string playerId, PlayerPlaysTab initialTab = PlayerPlaysTab.Top) {
            _playerId = playerId;
            _scoresViewController.Prepare(playerId, initialTab);
            _overviewViewController.SetLoading();
            if (isActivated) {
                LoadProfile().RunTask();
            }
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling) {
            if (firstActivation) {
                SetTitle("ScoreSaber");
                showBackButton = true;
                ProvideInitialViewControllers(_scoresViewController, _overviewViewController);
            } else if (addedToHierarchy) {
                SetLeftScreenViewController(_overviewViewController, ViewController.AnimationType.None);
            }

            if (addedToHierarchy) {
                LoadProfile().RunTask();
            }
        }

        protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling) {
            CancelProfileLoad();
            base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
        }

        protected override void BackButtonWasPressed(ViewController topViewController) {
            SetLeftScreenViewController(null, ViewController.AnimationType.None);
            SetRightScreenViewController(null, ViewController.AnimationType.None);
            _lastFlowCoordinator?.DismissFlowCoordinator(this);
        }

        public void SetPresentingFlowCoordinator(FlowCoordinator flowCoordinator) => _lastFlowCoordinator = flowCoordinator;

        private async Task LoadProfile() {
            CancelProfileLoad();
            string targetId = string.IsNullOrEmpty(_playerId) ? _gameSessionService.LocalPlayerInfo?.playerId : _playerId;
            if (string.IsNullOrEmpty(targetId)) {
                _overviewViewController.SetError();
                return;
            }

            _profileCancellation = new CancellationTokenSource();
            CancellationToken cancellationToken = _profileCancellation.Token;
            _overviewViewController.SetLoading();

            try {
                Players.Domain.PlayerProfile profile = await _playerProfileService.GetPlayerProfileWithHistory(targetId, cancellationToken);
                if (cancellationToken.IsCancellationRequested || this == null) {
                    return;
                }

                _overviewViewController.ApplyProfile(profile);
                _scoresViewController.ApplyProfile(profile);
            } catch (OperationCanceledException) {
            } catch (Exception) when (cancellationToken.IsCancellationRequested) {
            } catch (Exception ex) {
                Plugin.Log.Error($"Failed to load player profile {targetId}: {ex}");
                if (!cancellationToken.IsCancellationRequested && this != null) {
                    _overviewViewController.SetError();
                }
            }
        }

        private void CancelProfileLoad() {
            _profileCancellation?.Cancel();
            _profileCancellation?.Dispose();
            _profileCancellation = null;
        }

        private void OnMapSelected(BeatmapLevel level, BeatmapKey key) => MapSelected?.Invoke(level, key);

        private void OnDestroy() {
            CancelProfileLoad();
            if (_scoresViewController != null) {
                _scoresViewController.MapSelected -= OnMapSelected;
            }
        }
    }
}
