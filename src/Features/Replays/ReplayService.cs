using ScoreSaber.Features.CustomSabers.Domain;
using ScoreSaber.Features.Replays.Format;
using System;
using System.Threading.Tasks;

namespace ScoreSaber.Features.Replays {

    internal class ReplayService {

        public event Action<byte[]> ReplaySerialized;
        public event Action ReplayCleared;

        private readonly ReplayFileCodec _replayFileCodec;
        private Recorder _replayRecorder;

        public ReplayService(ReplayFileCodec replayFileCodec) {
            _replayFileCodec = replayFileCodec;
        }

        public void NewPlayStarted(Recorder replayRecorder) {
            _replayRecorder = replayRecorder;
            ReplayCleared?.Invoke();
            Plugin.Log.Debug($"New play started with id: {replayRecorder.Id}");
        }

        public void DiscardReplay() {
            ReplayCleared?.Invoke();
            if (_replayRecorder == null) {
                return;
            }

            Plugin.Log.Debug($"Discarding replay with id: {_replayRecorder.Id}");
            _replayRecorder.StopRecording();
            ClearRecorder(_replayRecorder);
        }

        public async Task<ReplaySerializationResult> WriteReplay() {
            Recorder recorder = _replayRecorder;
            if (recorder == null) {
                Plugin.Log.Debug("Skipping replay write because no recorder is active");
                return null;
            }

            string playId = recorder.Id;
            recorder.StopRecording();

            Plugin.Log.Debug($"Writing replay with id: {playId}");
            var replayFile = recorder.Export();
            float failTime = replayFile.metadata.FailTime;
            try {
                byte[] serializedReplay = await _replayFileCodec.Write(replayFile);
                if (serializedReplay == null) {
                    Plugin.Log.Warn($"Replay serialization failed: {playId}");
                    return null;
                }
                Plugin.Log.Debug($"Replay written: {playId}");
                if (ReferenceEquals(_replayRecorder, recorder)) {
                    ReplaySerialized?.Invoke(serializedReplay);
                }
                return new ReplaySerializationResult(serializedReplay, replayFile, failTime, recorder.Saber);
            } finally {
                ClearRecorder(recorder);
            }
        }

        private void ClearRecorder(Recorder recorder) {
            if (ReferenceEquals(_replayRecorder, recorder)) {
                _replayRecorder = null;
            }
        }
    }

    internal class ReplaySerializationResult {
        internal ReplaySerializationResult(byte[] replay, ReplayFile replayFile, float failTime, Task<PlayedSaber> saber) {
            Replay = replay;
            ReplayFile = replayFile;
            FailTime = failTime;
            Saber = saber;
        }

        internal byte[] Replay { get; }
        internal ReplayFile ReplayFile { get; }
        internal float FailTime { get; }
        internal Task<PlayedSaber> Saber { get; }
    }
}
