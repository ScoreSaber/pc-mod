using ScoreSaber.Core.Configuration;
using ScoreSaber.Features.CustomSabers.Domain;
using ScoreSaber.Features.CustomSabers.Services;
using ScoreSaber.Features.Live.Replay;
using ScoreSaber.Features.Replays.Format;
using ScoreSaber.Features.Replays.Recorders;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Zenject;

namespace ScoreSaber.Features.Replays {
    internal class Recorder : IInitializable, IDisposable {
        private readonly PoseRecorder _poseRecorder;
        private readonly ReplayService _replayService;
        private readonly MetadataRecorder _metadataRecorder;
        private readonly NoteEventRecorder _noteEventRecorder;
        private readonly ScoreEventRecorder _scoreEventRecorder;
        private readonly HeightEventRecorder _heightEventRecorder;
        private readonly EnergyEventRecorder _energyEventRecorder;
        private readonly PauseEventRecorder _pauseEventRecorder;
        private readonly WallEventRecorder _wallEventRecorder;
        private readonly HsvConfigRecorder _hsvConfigRecorder;
        private readonly SelectedSaberResolver _selectedSaber;
        private readonly LiveReplayStreamingService _liveReplayStreamingService;
        private readonly SettingsService _settings;
        private readonly IGamePause _gamePause;
        private readonly AudioTimeSyncController _audioTimeSyncController;
        private byte[] _hsvConfig;

        internal string Id { get; }
        internal Task<PlayedSaber> Saber { get; private set; }

        public Recorder(PoseRecorder poseRecorder, MetadataRecorder metadataRecorder, NoteEventRecorder noteEventRecorder, ScoreEventRecorder scoreEventRecorder, HeightEventRecorder heightEventRecorder, EnergyEventRecorder energyEventRecorder, PauseEventRecorder pauseEventRecorder, WallEventRecorder wallEventRecorder, HsvConfigRecorder hsvConfigRecorder, SelectedSaberResolver selectedSaber, ReplayService replayService, LiveReplayStreamingService liveReplayStreamingService, SettingsService settings, [InjectOptional] IGamePause gamePause, [InjectOptional] AudioTimeSyncController audioTimeSyncController) {

            _poseRecorder = poseRecorder;
            _replayService = replayService;
            _metadataRecorder = metadataRecorder;
            _noteEventRecorder = noteEventRecorder;
            _scoreEventRecorder = scoreEventRecorder;
            _heightEventRecorder = heightEventRecorder;
            _energyEventRecorder = energyEventRecorder;
            _pauseEventRecorder = pauseEventRecorder;
            _wallEventRecorder = wallEventRecorder;
            _hsvConfigRecorder = hsvConfigRecorder;
            _selectedSaber = selectedSaber;
            _liveReplayStreamingService = liveReplayStreamingService;
            _settings = settings;
            _gamePause = gamePause;
            _audioTimeSyncController = audioTimeSyncController;

            Id = Guid.NewGuid().ToString();
            Plugin.Log.Debug("Main replay recorder installed");
        }

        public void Initialize() {

            _replayService.NewPlayStarted(this);
            Saber = _settings.Current.shareCustomSabers ? _selectedSaber.Identify() : Task.FromResult<PlayedSaber>(null);
            _hsvConfig = _settings.Current.shareHsvProfiles ? _hsvConfigRecorder.Export() : null;
            _liveReplayStreamingService.Begin(_metadataRecorder.Export(), _hsvConfig, Saber);
            if (_gamePause != null) {
                _gamePause.didPauseEvent += GamePauseDidPauseEvent;
                _gamePause.didResumeEvent += GamePauseDidResumeEvent;
            }
        }

        public bool HasRecordedData => _poseRecorder.PoseCount > 1;

        public void StopRecording() {
            _poseRecorder.StopRecording();
        }

        public ReplayFile Snapshot() => BuildReplayFile(_pauseEventRecorder.Snapshot());

        public ReplayFile Export() => BuildReplayFile(new List<PauseEvent>(_pauseEventRecorder.Export()));

        private ReplayFile BuildReplayFile(List<PauseEvent> pauseKeyframes) {
            return new ReplayFile() {
                metadata = _metadataRecorder.Export(),
                poseKeyframes = new List<VRPoseGroup>(_poseRecorder.Export()),
                heightKeyframes = new List<HeightEvent>(_heightEventRecorder.Export()),
                noteKeyframes = new List<NoteEvent>(_noteEventRecorder.Export()),
                scoreKeyframes = new List<ScoreEvent>(_scoreEventRecorder.ExportScoreKeyframes()),
                comboKeyframes = new List<ComboEvent>(_scoreEventRecorder.ExportComboKeyframes()),
                multiplierKeyframes = new List<MultiplierEvent>(_scoreEventRecorder.ExportMultiplierKeyframes()),
                energyKeyframes = new List<EnergyEvent>(_energyEventRecorder.Export()),
                pauseKeyframes = pauseKeyframes,
                wallKeyframes = new List<WallEvent>(_wallEventRecorder.Export()),
                hsvConfig = _hsvConfig
            };
        }

        public void Dispose() {
            if (_gamePause != null) {
                _gamePause.didPauseEvent -= GamePauseDidPauseEvent;
                _gamePause.didResumeEvent -= GamePauseDidResumeEvent;
            }
        }

        private void GamePauseDidPauseEvent() => _liveReplayStreamingService.SetPaused(true, CurrentSongTime());

        private void GamePauseDidResumeEvent() => _liveReplayStreamingService.SetPaused(false, CurrentSongTime());

        private float CurrentSongTime() => _audioTimeSyncController != null ? _audioTimeSyncController.songTime : 0f;
    }
}
