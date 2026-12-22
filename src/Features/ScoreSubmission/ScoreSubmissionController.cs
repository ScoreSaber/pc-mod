using ScoreSaber.Core;
using ScoreSaber.Core.Gameplay;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.Leaderboards.Services;
using ScoreSaber.Features.Live.Compete.Services;
using ScoreSaber.Features.Live.Replay;
using ScoreSaber.Features.Players.Services;
using ScoreSaber.Features.Replays;
using ScoreSaber.Features.ScoreSubmission.Domain;
using ScoreSaber.Features.ScoreSubmission.Services;
using System;
using System.Threading;
using System.Threading.Tasks;
using Zenject;

namespace ScoreSaber.Features.ScoreSubmission {
    internal interface IScoreSubmissionStatusSource {
        event Action<ScoreSubmissionStatus> StatusChanged;
    }

    internal class ScoreSubmissionController : IInitializable, IDisposable, IScoreSubmissionStatusSource {
        public event Action<ScoreSubmissionStatus> StatusChanged;

        private readonly ScoreSubmissionWorkflow _submissionWorkflow;
        private readonly ScoreSubmissionService _scoreSubmissionService;
        private readonly LeaderboardPlayerScoreCache _playerScoreCache;
        private readonly GameSessionService _gameSessionService;
        private readonly ReplayState _replayState;
        private readonly LiveReplayStreamingService _liveReplayStreamingService;
        private readonly CompeteGameplayState _competeGameplayState;
        private readonly PracticeViewController _practiceViewController;
        private int _visibleUploadCount;

        public ScoreSubmissionController(ScoreSubmissionWorkflow submissionWorkflow, ScoreSubmissionService scoreSubmissionService, LeaderboardPlayerScoreCache playerScoreCache, GameSessionService gameSessionService, ReplayState replayState, LiveReplayStreamingService liveReplayStreamingService, CompeteGameplayState competeGameplayState, [InjectOptional] PracticeViewController practiceViewController) {
            _submissionWorkflow = submissionWorkflow;
            _scoreSubmissionService = scoreSubmissionService;
            _playerScoreCache = playerScoreCache;
            _gameSessionService = gameSessionService;
            _replayState = replayState;
            _liveReplayStreamingService = liveReplayStreamingService;
            _competeGameplayState = competeGameplayState;
            _practiceViewController = practiceViewController;
            Plugin.Log.Debug("Upload service setup!");
        }

        public void Initialize() {
            _scoreSubmissionService.RegisterCallbacks(HandleStandardLevelFinished, HandleMultiplayerLevelFinished);
        }

        private void HandleStandardLevelFinished(StandardLevelScenesTransitionSetupData transition, LevelCompletionResults results) {
            HandleLevelFinished(new ScoreSubmissionRequest(transition.GetGameMode(), transition.GetBeatmapLevel(), transition.GetBeatmapKey(), results, transition.practiceSettings != null, results.endSongTime));
        }

        private void HandleMultiplayerLevelFinished(MultiplayerLevelScenesTransitionSetupData transition, MultiplayerResultsData resultsData) {
            if (transition.GetBeatmapLevel() == null) {
                return;
            }

            MultiplayerLevelCompletionResults multiplayerResults = resultsData.localPlayerResultData.multiplayerLevelCompletionResults;
            if (multiplayerResults.levelCompletionResults == null) {
                return;
            }

            if (multiplayerResults.playerLevelEndReason == MultiplayerLevelCompletionResults.MultiplayerPlayerLevelEndReason.HostEndedLevel) {
                return;
            }

            HandleLevelFinished(new ScoreSubmissionRequest(transition.GetGameMode(), transition.GetBeatmapLevel(), transition.GetBeatmapKey(), multiplayerResults.levelCompletionResults, false, multiplayerResults.levelCompletionResults.endSongTime));
        }

        private void HandleLevelFinished(ScoreSubmissionRequest request) {
            try {
                ScoreSaberPlayOutcome? playOutcomeOverride = GetPlayOutcomeOverride(request);
                _liveReplayStreamingService.Complete(request.Results, request.PlayOutcomeTime, playOutcomeOverride);
                if (!TryDecideSubmission(request, playOutcomeOverride, out bool showStatus, out string reason)) {
                    Plugin.Log.Debug($"Score submission decision: Ignore {reason}");
                    if (ShouldSaveLocallyWhenNotSubmitted(request)) {
                        Plugin.Log.Debug($"Saving non-submitted play locally ({reason})");
                        _submissionWorkflow.SaveLocalPlayOnly(request.BeatmapLevel, request.BeatmapKey, request.Results, request.PlayOutcomeTime, playOutcomeOverride).RunTask();
                    } else {
                        _submissionWorkflow.DiscardReplay();
                    }
                    return;
                }

                Plugin.Log.Debug($"Score submission decision: SubmitScore {reason}");
                SubmitScore(request, showStatus, playOutcomeOverride).RunTask();
            } catch (Exception ex) {
                Report(ScoreUploadStatus.Error, "Failed to upload score, error written to log.");
                Plugin.Log.Error($"Failed to upload score: {ex}");
            }
        }

        private async Task SubmitScore(ScoreSubmissionRequest request, bool showStatus, ScoreSaberPlayOutcome? playOutcomeOverride) {
            bool visibleUpload = showStatus && ShouldShowUploadStatus(request);
            if (visibleUpload) {
                Interlocked.Increment(ref _visibleUploadCount);
            }

            try {
                ScoreUploadResult result = await _submissionWorkflow.SubmitScore(
                    request.BeatmapLevel,
                    request.BeatmapKey,
                    request.Results,
                    request.PlayOutcomeTime,
                    playOutcomeOverride,
                    visibleUpload ? Emit : (Action<ScoreSubmissionStatus>)null);

                if (result.Success) {
                    Plugin.Log.Info("Score uploaded!");
                } else {
                    Plugin.Log.Error($"Failed to upload score: {result.Message}");
                }

                if (visibleUpload) {
                    Emit(ScoreSubmissionStatus.FromResult(result));
                }
            } catch (Exception ex) {
                if (visibleUpload) {
                    Report(ScoreUploadStatus.Error, "Failed to upload score, error written to log.");
                }
                Plugin.Log.Error($"Failed to upload score: {ex}");
            } finally {
                if (visibleUpload && Interlocked.Decrement(ref _visibleUploadCount) == 0) {
                    Report(ScoreUploadStatus.Done, string.Empty);
                }
            }
        }

        private bool ShouldShowUploadStatus(ScoreSubmissionRequest request) {
            LeaderboardScore playerScore;
            if (!_playerScoreCache.TryGet(request.BeatmapKey, GetPlayerId(), out playerScore)) {
                Plugin.Log.Debug("No cached API player score for this leaderboard; showing score upload status");
                return true;
            }

            if (!playerScore.PersonalBest) {
                Plugin.Log.Debug("Cached API player score is not marked as a PB; showing score upload status");
                return true;
            }

            if (playerScore.PlayOutcome != ScoreSaberPlayOutcome.Clear) {
                Plugin.Log.Debug("Cached API player score is not a clear; showing score upload status");
                return true;
            }

            if (request.Results.GetMultipliedScore() > playerScore.ModifiedScore) {
                Plugin.Log.Debug($"Score beats cached API PB ({request.Results.GetMultipliedScore()} > {playerScore.ModifiedScore}); showing score upload status");
                return true;
            }

            Plugin.Log.Debug($"Score did not beat cached API PB ({request.Results.GetMultipliedScore()} <= {playerScore.ModifiedScore}); uploading silently");
            return false;
        }

        private string GetPlayerId() => _gameSessionService.GameSession != null ? _gameSessionService.GameSession.PlayerId : _gameSessionService.LocalPlayerInfo != null ? _gameSessionService.LocalPlayerInfo.playerId : string.Empty;

        private void Report(ScoreUploadStatus status, string statusText) => Emit(ScoreSubmissionStatus.Progress(status, statusText));

        private void Emit(ScoreSubmissionStatus status) => StatusChanged?.Invoke(status);

        private bool TryDecideSubmission(ScoreSubmissionRequest request, ScoreSaberPlayOutcome? playOutcomeOverride, out bool showStatus, out string reason) {
            showStatus = false;

            if (_replayState.IsPlaybackEnabled) {
                reason = "replay playback is active";
                return false;
            }

            if (request.GameMode != GameMode.Solo && request.GameMode != GameMode.Multiplayer) {
                reason = "unsupported game mode";
                return false;
            }

            if (!ScoreSaberBeatmapKey.IsSupported(request.BeatmapKey)) {
                reason = "unsupported or WIP ScoreSaber level id";
                return false;
            }

            if (request.Practicing || (_practiceViewController != null && _practiceViewController.isInViewControllerHierarchy)) {
                reason = "practice run";
                return false;
            }

            if (request.Results.GetMultipliedScore() <= 0) {
                reason = "score is 0, server would reject it";
                return false;
            }

            if (playOutcomeOverride == ScoreSaberPlayOutcome.Quit) {
                reason = "live map was stopped by host";
                return true;
            }

            if (request.Results.levelEndStateType == LevelCompletionResults.LevelEndStateType.Failed) {
                reason = "level failed";
                return true;
            }

            if (request.Results.levelEndAction == LevelCompletionResults.LevelEndAction.Restart) {
                reason = "level was restarted";
                return true;
            }

            if (request.Results.levelEndAction == LevelCompletionResults.LevelEndAction.Quit) {
                reason = "level was quit";
                return true;
            }

            if (request.Results.levelEndStateType != LevelCompletionResults.LevelEndStateType.Cleared) {
                reason = $"level was not cleared ({request.Results.levelEndStateType}, {request.Results.levelEndAction})";
                return false;
            }

            showStatus = true;
            reason = "level cleared";
            return true;
        }

        private bool ShouldSaveLocallyWhenNotSubmitted(ScoreSubmissionRequest request) {
            if (_replayState.IsPlaybackEnabled) {
                return false;
            }

            if (request.GameMode != GameMode.Solo && request.GameMode != GameMode.Multiplayer) {
                return false;
            }

            if (request.Practicing || (_practiceViewController != null && _practiceViewController.isInViewControllerHierarchy)) {
                return false;
            }

            return request.Results.GetMultipliedScore() > 0 || request.Results.GetMissedCount() > 0 || request.Results.badCutsCount > 0;
        }

        private ScoreSaberPlayOutcome? GetPlayOutcomeOverride(ScoreSubmissionRequest request) {
            string songHash;
            if (!ScoreSaberBeatmapKey.TryGetSongHash(request.BeatmapKey, out songHash)) {
                songHash = string.Empty;
            }

            return _competeGameplayState.TryConsumeHostStop(songHash) ? ScoreSaberPlayOutcome.Quit : (ScoreSaberPlayOutcome?)null;
        }

        public void Dispose() {
            Plugin.Log.Info("Upload service succesfully deconstructed");
            _scoreSubmissionService.ClearCallbacks();
        }
    }

    internal readonly struct ScoreSubmissionRequest {
        internal ScoreSubmissionRequest(GameMode gameMode, BeatmapLevel beatmapLevel, BeatmapKey beatmapKey, LevelCompletionResults results, bool practicing, float playOutcomeTime) {
            GameMode = gameMode;
            BeatmapLevel = beatmapLevel;
            BeatmapKey = beatmapKey;
            Results = results;
            Practicing = practicing;
            PlayOutcomeTime = playOutcomeTime;
        }

        internal GameMode GameMode { get; }
        internal BeatmapLevel BeatmapLevel { get; }
        internal BeatmapKey BeatmapKey { get; }
        internal LevelCompletionResults Results { get; }
        internal bool Practicing { get; }
        internal float PlayOutcomeTime { get; }
    }
}
