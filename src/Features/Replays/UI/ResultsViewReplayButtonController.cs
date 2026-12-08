using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using ScoreSaber.Features.Players.Services;
using ScoreSaber.Core;
using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace ScoreSaber.Features.Replays.UI {
    internal class ResultsViewReplayButtonController : IInitializable, IDisposable {
        [UIComponent("watch-replay-button")]
        protected readonly Button watchReplayButton = null;

        private ResultsViewController _resultsViewController;
        private BeatmapLevel _beatmapLevel;
        private BeatmapKey _beatmapKey;
        private LevelCompletionResults _levelCompletionResults;
        private readonly GameSessionService _gameSessionService;
        private readonly ReplayLoader _replayLoader;
        private readonly ReplayService _replayService;

        private byte[] _serializedReplay;
        private int _waitForReplayVersion;

        public ResultsViewReplayButtonController(ResultsViewController resultsViewController, GameSessionService gameSessionService, ReplayLoader replayLoader, ReplayService replayService) {

            _resultsViewController = resultsViewController;
            _gameSessionService = gameSessionService;
            _replayLoader = replayLoader;
            _replayService = replayService;
        }

        public void Initialize() {
            _resultsViewController.didActivateEvent += ResultsViewController_didActivateEvent;
            _resultsViewController.continueButtonPressedEvent += ResultsViewController_continueButtonPressedEvent;
            _resultsViewController.restartButtonPressedEvent += ResultsViewController_restartButtonPressedEvent;
            _replayService.ReplaySerialized += ReplayServiceReplaySerialized;
            _replayService.ReplayCleared += ClearReplay;
        }

        private void ResultsViewController_didActivateEvent(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling) {
            if (firstActivation) {
                BsmlParser.Instance.Parse(
                    "<button-with-icon id=\"watch-replay-button\" icon=\"ScoreSaber.Resources.replay.png\" hover-hint=\"Watch Replay\" pref-width=\"15\" pref-height=\"13\" interactable=\"false\" on-click=\"replay-click\" />",
                    _resultsViewController.gameObject,
                    this
                );
                watchReplayButton.transform.localScale *= 0.4f;
                watchReplayButton.transform.localPosition = new Vector2(42.5f, 27f);
            }
            watchReplayButton.interactable = _serializedReplay != null;
            _beatmapLevel = _resultsViewController.GetBeatmapLevel();
            _beatmapKey = _resultsViewController.GetBeatmapKey();
            _levelCompletionResults = _resultsViewController._levelCompletionResults;
            WaitForReplay(++_waitForReplayVersion).RunTask();
        }

        private void ResultsViewController_restartButtonPressedEvent(ResultsViewController obj) => ClearReplay();

        private void ResultsViewController_continueButtonPressedEvent(ResultsViewController obj) => ClearReplay();

        private void ClearReplay() {
            _serializedReplay = null;
            _waitForReplayVersion++;
            if (watchReplayButton != null) {
                watchReplayButton.interactable = false;
            }
        }

        private void ReplayServiceReplaySerialized(byte[] replay) {
            _serializedReplay = replay;
        }

        private async Task WaitForReplay(int version) {
            await ScoreSaber.Core.TaskExtensions.WaitUntil(() => _serializedReplay != null || version != _waitForReplayVersion);
            if (version == _waitForReplayVersion && _serializedReplay != null) {
                watchReplayButton.interactable = true;
            }
        }

        public void Dispose() {
            _waitForReplayVersion++;
            _resultsViewController.didActivateEvent -= ResultsViewController_didActivateEvent;
            _resultsViewController.continueButtonPressedEvent -= ResultsViewController_continueButtonPressedEvent;
            _resultsViewController.restartButtonPressedEvent -= ResultsViewController_restartButtonPressedEvent;
            _replayService.ReplaySerialized -= ReplayServiceReplaySerialized;
            _replayService.ReplayCleared -= ClearReplay;
        }

        [UIAction("replay-click")]
        protected void ClickedReplayButton() {

            watchReplayButton.interactable = false;
            WatchReplay().RunTask();
        }

        private async Task WatchReplay() {

            try {
                await _replayLoader.Load(_serializedReplay, _beatmapLevel, _beatmapKey, _levelCompletionResults.gameplayModifiers, _gameSessionService.LocalPlayerInfo.playerId, _gameSessionService.LocalPlayerInfo.playerName);
            } catch (Exception ex) {
                Plugin.Log.Error($"Failed to start replay: {ex}");
                watchReplayButton.interactable = true;
            }
        }
    }
}
