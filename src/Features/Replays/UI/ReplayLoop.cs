using ScoreSaber.Features.Replays.Playback;
using UnityEngine;
using Zenject;

namespace ScoreSaber.Features.Replays.UI {
    internal sealed class ReplayLoop : ITickable {
        private const float DefaultLength = 10f;
        private const float MinLength = 1f;

        private readonly ReplayTimeSyncController _timeSync;
        private readonly ReplayTimelineData _timeline;

        public ReplayLoop(ReplayTimeSyncController timeSync, ReplayTimelineData timeline) {
            _timeSync = timeSync;
            _timeline = timeline;
        }

        internal bool Active { get; private set; }
        internal float Start { get; private set; }
        internal float End { get; private set; }

        public void Tick() {
            if (Active && _timeSync.SongTime >= End) {
                _timeSync.OverrideTime(Start);
            }
        }

        internal void Toggle() {
            if (Active) {
                Active = false;
                return;
            }

            if (_timeline.Limit <= MinLength) {
                return;
            }

            Active = true;
            Start = Mathf.Clamp(_timeSync.SongTime, 0f, _timeline.Limit - MinLength);
            End = Mathf.Min(Start + DefaultLength, _timeline.Limit);
        }

        internal void SetStart(float time) {
            float max = Mathf.Max(0f, Mathf.Min(End, _timeline.Limit) - MinLength);
            Start = Mathf.Clamp(time, 0f, max);
        }

        internal void SetEnd(float time) {
            float limit = Mathf.Max(0f, _timeline.Limit);
            float min = Mathf.Min(Start + MinLength, limit);
            End = Mathf.Clamp(time, min, limit);
        }
    }
}
