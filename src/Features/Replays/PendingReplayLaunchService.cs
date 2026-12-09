using ScoreSaber.Features.Replays.Format;

namespace ScoreSaber.Features.Replays {
    internal readonly struct PendingReplayLaunch {
        internal PendingReplayLaunch(ReplayFile replayFile, BeatmapLevel beatmapLevel, BeatmapKey beatmapKey, GameplayModifiers gameplayModifiers) {
            ReplayFile = replayFile;
            BeatmapLevel = beatmapLevel;
            BeatmapKey = beatmapKey;
            GameplayModifiers = gameplayModifiers;
        }

        internal ReplayFile ReplayFile { get; }
        internal BeatmapLevel BeatmapLevel { get; }
        internal BeatmapKey BeatmapKey { get; }
        internal GameplayModifiers GameplayModifiers { get; }
    }

    internal sealed class PendingReplayLaunchService {
        private readonly object _sync = new object();
        private PendingReplayLaunch? _pending;

        internal void Queue(ReplayFile replayFile, BeatmapLevel beatmapLevel, BeatmapKey beatmapKey, GameplayModifiers gameplayModifiers) {
            if (replayFile == null || beatmapLevel == null) {
                return;
            }

            lock (_sync) {
                _pending = new PendingReplayLaunch(replayFile, beatmapLevel, beatmapKey, gameplayModifiers);
            }
        }

        internal bool TryTake(out PendingReplayLaunch pending) {
            lock (_sync) {
                if (!_pending.HasValue) {
                    pending = default;
                    return false;
                }

                pending = _pending.Value;
                _pending = null;
                return true;
            }
        }
    }
}
