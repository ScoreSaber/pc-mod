using HMUI;
using ScoreSaber.Features.Replays.Services;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.Players.Services;
using ScoreSaber.Features.Realms;
using ScoreSaber.Features.Replays;
using ScoreSaber.Features.Replays.Format;
using ScoreSaber.Core;
using ScoreSaber.Core.Api;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Features.Leaderboards.UI.ScoreDetails;
using ScoreSaber.Features.Players.Profile;
using System;
using System.Threading.Tasks;
using IPA.Utilities;
using ScoreSaber.Features.SettingsMenu;
using UnityEngine;

namespace ScoreSaber.Features.Leaderboards.UI {
    internal class LeaderboardModalFlow : IDisposable {
        private static readonly FieldAccessor<ModalView, bool>.Accessor AnimateParentCanvas =
            FieldAccessor<ModalView, bool>.GetAccessor("_animateParentCanvas");

        private readonly PanelView _panelView;
        private readonly ReplayLoader _replayLoader;
        private readonly ReplayQueryService _replayQueryService;
        private readonly GameSessionService _gameSessionService;
        private readonly SettingsModal _settingsModal;
        private readonly LeaderboardMenu _leaderboardMenu;
        private readonly ScoreDetailView _scoreDetailView;

        private ProfileDetailView _profileDetailView;
        private RealmSwitcher _realmSwitcher;
        private Transform _modalParent;
        private bool _replayDownloading;

        internal event Action<string> PlayerScoresSelected;

        public LeaderboardModalFlow(
            PanelView panelView,
            ReplayLoader replayLoader,
            ReplayQueryService replayQueryService,
            GameSessionService gameSessionService,
            RemoteImageService remoteImageService,
            ScoreSaberUIMaterials materials,
            LeaderboardDeviceIconService deviceIcons,
            IScoreSaberApiClient apiClient,
            SettingsModal settingsModal,
            LeaderboardMenu leaderboardMenu,
            UIAnimator animator) {

            _panelView = panelView;
            _replayLoader = replayLoader;
            _replayQueryService = replayQueryService;
            _gameSessionService = gameSessionService;
            _settingsModal = settingsModal;
            _leaderboardMenu = leaderboardMenu;
            _scoreDetailView = new ScoreDetailView(remoteImageService, materials, deviceIcons, apiClient, animator);
            _scoreDetailView.showProfile += ShowProfile;
        }

        internal void Bind(ProfileDetailView profileDetailView, RealmSwitcher realmSwitcher, Transform modalParent) {
            if (_profileDetailView != null) {
                _profileDetailView.ScoresSelected -= OnPlayerScoresSelected;
            }

            _profileDetailView = profileDetailView;
            if (_profileDetailView != null) {
                _profileDetailView.ScoresSelected += OnPlayerScoresSelected;
            }

            _realmSwitcher = realmSwitcher;
            _modalParent = modalParent;
            _scoreDetailView.Attach(modalParent);
        }

        internal void ShowScore(ScoreMap score) {
            if (_modalParent == null || _scoreDetailView.detailModalRoot == null) {
                return;
            }

            CloseModals();
            _scoreDetailView.Show();
            _scoreDetailView.SetScoreInfo(score.Score, score.Parent.Leaderboard.Status == LeaderboardStatus.Ranked, score.Accuracy,
                score.Score.HasReplay ? () => StartReplay(score) : (Action)null, _replayDownloading);
        }

        private void StartReplay(ScoreMap score) => StartReplayAsync(score).RunTask();

        private async Task StartReplayAsync(ScoreMap score) {
            CloseModals();
            _replayDownloading = true;

            try {
                _panelView.SetPromptInfo("Downloading Replay...", true);
                byte[] replay = await _replayQueryService.GetReplayData(score);
                _panelView.SetPromptInfo("Replay downloaded! Unpacking...", true);
                await _replayLoader.Load(replay, score.Parent.BeatmapLevel, score.Parent.BeatmapKey, score.GameplayModifiers, score.Score.Player.Id, score.Score.Player.Name);
                _panelView.SetPromptSuccess("Replay Started!", false, 1f);
            } catch (ReplayVersionException ex) {
                _panelView.SetPromptError("Unsupported replay version", false, 3f);
                Plugin.Log.Error($"Failed to start replay (unsupported version): {ex}");
            } catch (Exception ex) {
                _panelView.SetPromptError("Failed to start replay! Error written to log.", false, 3f);
                Plugin.Log.Error($"Failed to start replay: {ex}");
            } finally {
                _replayDownloading = false;
                _scoreDetailView.SetReplayDownloading(false);
            }
        }

        internal void ShowLocalPlayerProfile() {
            if (_gameSessionService.LocalPlayerInfo == null) {
                return;
            }

            ShowProfile(_gameSessionService.LocalPlayerInfo.playerId);
        }

        internal void ShowProfile(string playerId) {
            if (_profileDetailView == null) {
                return;
            }

            CloseModals();
            _profileDetailView.Show();
            _profileDetailView.ShowProfile(playerId).RunTask();
        }

        internal void ShowSettings() {
            if (_modalParent == null) {
                return;
            }

            CloseModals();
            _settingsModal.Show(_modalParent);
        }

        internal void CloseModals() {
            _scoreDetailView.Hide();
            _profileDetailView?.Hide(true);
            _settingsModal?.Hide(false);
            _leaderboardMenu?.Hide(false);
            _realmSwitcher?.Hide(false);
        }

        internal void HideModals() {
            if (_scoreDetailView.detailModalRoot != null) {
                AnimateParentCanvas(ref _scoreDetailView.detailModalRoot) = true;
                _scoreDetailView.detailModalRoot.Hide(false);
                _scoreDetailView.detailModalRoot.gameObject.SetActive(false);
            }

            _profileDetailView?.Hide(false);
            _settingsModal?.Hide(false);
            _leaderboardMenu?.Hide(false);
            _realmSwitcher?.Hide(false);
        }

        internal void AllowReplayWatching(bool value) => _scoreDetailView.AllowReplayWatching(value);

        private void OnPlayerScoresSelected(string playerId) {
            CloseModals();
            PlayerScoresSelected?.Invoke(playerId);
        }

        public void Dispose() {
            if (_profileDetailView != null) {
                _profileDetailView.ScoresSelected -= OnPlayerScoresSelected;
            }

            _scoreDetailView.showProfile -= ShowProfile;
            _scoreDetailView.Dispose();
        }
    }
}
