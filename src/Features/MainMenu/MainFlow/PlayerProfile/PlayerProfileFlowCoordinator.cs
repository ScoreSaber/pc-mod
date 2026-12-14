using HMUI;
using ScoreSaber.Core;
using ScoreSaber.Core.Api;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Players.Services;
using ScoreSaber.Features.Realms;
using System;
using System.Threading;
using System.Threading.Tasks;
using Zenject;

namespace ScoreSaber.Features.MainMenu.MainFlow.PlayerProfile {
    internal sealed class PlayerProfileFlowCoordinator : FlowCoordinator, IScoreSaberFlowCoordinator {
        private FlowCoordinator _lastFlowCoordinator;
        private PlayerScoresViewController _scoresViewController;
        private IScoreSaberApiClient _apiClient;
        private GameSessionService _gameSessionService;
        private RealmSelection _realms;
        private CancellationTokenSource _profileCancellation;
        private string _playerId;
        private bool _pendingProfileLoad;

        internal event Action<BeatmapLevel, BeatmapKey> MapSelected;
        internal event Action RankingsSelected;

        FlowCoordinator IScoreSaberFlowCoordinator.FlowCoordinator => this;

        [Inject]
        private void Construct(
            PlayerScoresViewController scoresViewController,
            IScoreSaberApiClient apiClient,
            RealmSelection realms,
            GameSessionService gameSessionService) {

            _scoresViewController = scoresViewController;
            _apiClient = apiClient;
            _gameSessionService = gameSessionService;
            _realms = realms;
            _realms.Changed += RealmChanged;
            _scoresViewController.MapSelected += OnMapSelected;
            _scoresViewController.RankingsSelected += OnRankingsSelected;
            _scoresViewController.PlayerScoresSelected += OnPlayerScoresSelected;
        }

        private void RealmChanged() {
            CancelProfileLoad();
            _scoresViewController.RealmChanged();
            if (isActivated) {
                LoadProfile().RunTask();
            } else {
                _pendingProfileLoad = true;
            }
        }

        internal void Prepare(string playerId, PlayerPlaysTab initialTab = PlayerPlaysTab.Top) {
            _playerId = playerId;
            _scoresViewController.Prepare(playerId, initialTab);
            if (isActivated) {
                _pendingProfileLoad = false;
                LoadProfile().RunTask();
            } else {
                _pendingProfileLoad = true;
            }
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling) {
            if (firstActivation) {
                SetTitle("ScoreSaber");
                showBackButton = true;
                ProvideInitialViewControllers(_scoresViewController);
            }

            if (addedToHierarchy || _pendingProfileLoad) {
                _pendingProfileLoad = false;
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
                return;
            }

            _profileCancellation = new CancellationTokenSource();
            CancellationToken cancellationToken = _profileCancellation.Token;

            try {
                Players.Domain.PlayerProfile profile = await _apiClient.GetPlayerProfile(targetId, cancellationToken);
                if (cancellationToken.IsCancellationRequested || this == null) {
                    return;
                }

                _scoresViewController.ApplyProfile(profile);
            } catch (OperationCanceledException) {
            } catch (Exception) when (cancellationToken.IsCancellationRequested) {
            } catch (Exception ex) {
                Plugin.Log.Error($"Failed to load player profile {targetId}: {ex}");
            }
        }

        private void CancelProfileLoad() {
            _profileCancellation?.Cancel();
            _profileCancellation?.Dispose();
            _profileCancellation = null;
        }

        private void OnMapSelected(BeatmapLevel level, BeatmapKey key) => MapSelected?.Invoke(level, key);

        private void OnRankingsSelected() => RankingsSelected?.Invoke();

        private void OnPlayerScoresSelected(string playerId) => Prepare(playerId, PlayerPlaysTab.Top);

        private void OnDestroy() {
            _realms.Changed -= RealmChanged;
            CancelProfileLoad();
            if (_scoresViewController != null) {
                _scoresViewController.MapSelected -= OnMapSelected;
                _scoresViewController.RankingsSelected -= OnRankingsSelected;
                _scoresViewController.PlayerScoresSelected -= OnPlayerScoresSelected;
            }
        }
    }
}
