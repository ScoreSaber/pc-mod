using System;
using UnityEngine;
using UnityEngine.XR;
using Zenject;

namespace ScoreSaber.Features.Live.Compete.Services {
    internal class CompeteFpsStabilityStartGate : IInitializable, ITickable, IDisposable {
        private const float StabilityDurationSeconds = 0.3f;
        private const float MaxWaitSeconds = 5f;
        private const float FallbackRefreshRate = 80f;

        private enum GatePhase {
            AwaitingStart,
            InitialPausePending,
            WaitingForStableFps,
            Done
        }

        private readonly CompeteGameplayState _gameplayState;
        private readonly AudioTimeSyncController _audioTimeSyncController;
        private readonly SongController _songController;
        private readonly ScoreController _scoreController;
        private readonly IGamePause _gamePause;

        private GatePhase _phase = GatePhase.AwaitingStart;
        private bool? _capturedScoreControllerEnabled;
        private int _initialPauseFrame;
        private float _stableSeconds;
        private float _waitSeconds;
        private float _fpsThreshold;

        internal CompeteFpsStabilityStartGate(
            CompeteGameplayState gameplayState,
            AudioTimeSyncController audioTimeSyncController,
            SongController songController,
            [InjectOptional] ScoreController scoreController,
            [InjectOptional] IGamePause gamePause) {

            _gameplayState = gameplayState;
            _audioTimeSyncController = audioTimeSyncController;
            _songController = songController;
            _scoreController = scoreController;
            _gamePause = gamePause;
        }

        public void Initialize() {
            _fpsThreshold = RecommendedFpsThreshold();
            _audioTimeSyncController.stateChangedEvent += AudioTimeSyncControllerStateChangedEvent;
            if (_gamePause != null) {
                _gamePause.didPauseEvent += GamePauseDidPauseEvent;
            }
        }

        public void Tick() {
            switch (_phase) {
                case GatePhase.InitialPausePending:
                    if (Time.frameCount > _initialPauseFrame) {
                        StartStableFpsWait();
                    }
                    return;
                case GatePhase.WaitingForStableFps:
                    TickStableFpsWait();
                    return;
            }
        }

        public void Dispose() {
            _audioTimeSyncController.stateChangedEvent -= AudioTimeSyncControllerStateChangedEvent;
            if (_gamePause != null) {
                _gamePause.didPauseEvent -= GamePauseDidPauseEvent;
            }

            RestoreScoreController();
        }

        private void AudioTimeSyncControllerStateChangedEvent() {
            if (_phase != GatePhase.AwaitingStart || !_gameplayState.IsLiveGameplayActive || !_audioTimeSyncController.IsPlaying()) {
                return;
            }

            _initialPauseFrame = Time.frameCount;
            _phase = GatePhase.InitialPausePending;
        }

        private void GamePauseDidPauseEvent() {
            if (_phase == GatePhase.InitialPausePending || _phase == GatePhase.WaitingForStableFps) {
                CancelStableFpsWait("game was paused before FPS stabilized.");
            }
        }

        private void StartStableFpsWait() {
            _phase = GatePhase.Done;
            if (!_gameplayState.IsLiveGameplayActive || !_audioTimeSyncController.IsPlaying() || _gamePause?.isPaused == true) {
                Plugin.Log.Info("Ludus: Skipping FPS start gate because playback is no longer starting.");
                _gameplayState.MarkMapStartReady();
                return;
            }

            _stableSeconds = 0f;
            _waitSeconds = 0f;
            if (_scoreController != null) {
                _capturedScoreControllerEnabled = _scoreController.enabled;
                _scoreController.enabled = false;
            }

            _songController.PauseSong();
            if (!_audioTimeSyncController.IsPaused()) {
                RestoreScoreController();
                Plugin.Log.Warn("Ludus: Skipping FPS start gate because the start pause did not take.");
                _gameplayState.MarkMapStartReady();
                return;
            }

            _phase = GatePhase.WaitingForStableFps;
            Plugin.Log.Info($"Ludus: Waiting for stable FPS before live map start (target {_fpsThreshold:0}+ FPS).");
        }

        private void TickStableFpsWait() {
            if (!_gameplayState.IsLiveGameplayActive) {
                CancelStableFpsWait("live gameplay ended before FPS stabilized.");
                return;
            }

            if (_gamePause?.isPaused == true) {
                CancelStableFpsWait("game was paused before FPS stabilized.");
                return;
            }

            if (!_audioTimeSyncController.IsPaused()) {
                CancelStableFpsWait("playback state changed before FPS stabilized; leaving song alone.");
                return;
            }

            float deltaTime = Time.unscaledDeltaTime;
            if (deltaTime <= 0f) {
                return;
            }

            _waitSeconds += deltaTime;
            float fps = 1f / deltaTime;
            if (fps >= _fpsThreshold) {
                _stableSeconds += deltaTime;
            } else {
                _stableSeconds = 0f;
            }

            if (_stableSeconds >= StabilityDurationSeconds) {
                ResumeSong($"FPS stabilized at {fps:0}.");
            } else if (_waitSeconds >= MaxWaitSeconds) {
                ResumeSong($"FPS did not stabilize within {MaxWaitSeconds:0.#}s; starting anyway.");
            }
        }

        private void ResumeSong(string reason) {
            _phase = GatePhase.Done;
            RestoreScoreController();
            _songController.ResumeSong();
            _gameplayState.MarkMapStartReady();
            Plugin.Log.Info($"Ludus: {reason}");
        }

        private void CancelStableFpsWait(string reason) {
            _phase = GatePhase.Done;
            RestoreScoreController();
            _gameplayState.MarkMapStartReady();
            Plugin.Log.Warn($"Ludus: Canceling FPS start gate: {reason}");
        }

        private void RestoreScoreController() {
            if (_scoreController != null && _capturedScoreControllerEnabled.HasValue) {
                _scoreController.enabled = _capturedScoreControllerEnabled.Value;
                _capturedScoreControllerEnabled = null;
            }
        }

        private static float RecommendedFpsThreshold() {
            float refreshRate = GetDisplayRefreshRate();
            if (refreshRate <= 0f) {
                refreshRate = FallbackRefreshRate;
            }

            return Mathf.Max(1f, Mathf.Round(Mathf.Round(refreshRate) / 5f) * 5f - 5f);
        }

        private static float GetDisplayRefreshRate() {
#if !BEAT_SABER_1_29_0
            XRDisplaySubsystem display = XRSubsystemHelper.GetCurrentDisplaySubsystem();
            if (display != null && display.TryGetDisplayRefreshRate(out float displayRefreshRate) && displayRefreshRate > 0f) {
                return displayRefreshRate;
            }
#endif
            return XRDevice.refreshRate;
        }
    }
}
