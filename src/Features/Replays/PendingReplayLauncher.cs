using ScoreSaber.Core;
using ScoreSaber.Features.Players.Services;
using System;
using System.Threading.Tasks;
using Zenject;

namespace ScoreSaber.Features.Replays {
    internal sealed class PendingReplayLauncher : IInitializable, IDisposable {
        private readonly PendingReplayLaunchService _pendingReplayLaunchService;
        private readonly ReplayLoader _replayLoader;
        private readonly GameSessionService _gameSessionService;
        private readonly GameScenesManager _gameScenesManager;
        private readonly StandardLevelScenesTransitionSetupData _standardTransition;

        public PendingReplayLauncher(
            PendingReplayLaunchService pendingReplayLaunchService,
            ReplayLoader replayLoader,
            GameSessionService gameSessionService,
            GameScenesManager gameScenesManager,
            StandardLevelScenesTransitionSetupData standardTransition) {
            _pendingReplayLaunchService = pendingReplayLaunchService;
            _replayLoader = replayLoader;
            _gameSessionService = gameSessionService;
            _gameScenesManager = gameScenesManager;
            _standardTransition = standardTransition;
        }

        public void Initialize() {
            _standardTransition.didFinishEvent += HandleStandardLevelFinished;
        }

        public void Dispose() {
            _standardTransition.didFinishEvent -= HandleStandardLevelFinished;
        }

        private void HandleStandardLevelFinished(StandardLevelScenesTransitionSetupData transition, LevelCompletionResults results) {
            if (!_pendingReplayLaunchService.TryTake(out PendingReplayLaunch pending)) {
                return;
            }

            LaunchAfterReturnToMenu(pending).RunTask();
        }

        private async Task LaunchAfterReturnToMenu(PendingReplayLaunch pending) {
            try {
                await Task.Delay(50);
                await IPA.Utilities.UnityGame.SwitchToMainThreadAsync();
                await ScoreSaber.Core.TaskExtensions.WaitUntil(() => !_gameScenesManager.isInTransition);

                string playerId = _gameSessionService.GameSession?.PlayerId ?? _gameSessionService.LocalPlayerInfo?.playerId ?? string.Empty;
                string playerName = _gameSessionService.GameSession?.PlayerName ?? _gameSessionService.LocalPlayerInfo?.playerName ?? "Local Player";
                await _replayLoader.Load(pending.ReplayFile, pending.BeatmapLevel, pending.BeatmapKey, pending.GameplayModifiers, playerId, playerName);
            } catch (Exception ex) {
                Plugin.Log.Error($"Failed to launch in-memory pause replay: {ex}");
            }
        }
    }
}
