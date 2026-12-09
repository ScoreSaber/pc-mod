using ScoreSaber.Features.Replays.Format;
using ScoreSaber.Features.Replays.Playback;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace ScoreSaber.Features.Replays.UI {
    internal enum TimelineMarkerKind {
        Miss,
        BadCut,
        Pause
    }

    internal readonly struct TimelineMarker {
        internal TimelineMarker(TimelineMarkerKind kind, float time, int lane) {
            Kind = kind;
            Time = time;
            Lane = lane;
        }

        internal TimelineMarkerKind Kind { get; }
        internal float Time { get; }
        internal int Lane { get; }
    }

    internal sealed class ReplayTimelineData {
        private readonly ReplayTimeSyncController _timeSync;
        private readonly bool _canPlayPastFail;
        private readonly float _recordedEndTime;

        public ReplayTimelineData(ReplayFile file, ReplayTimeSyncController timeSync, ReplayState replayState) {
            _timeSync = timeSync;
            FailTime = file.metadata.FailTime;
            _canPlayPastFail = file.metadata.Modifiers?.Contains("NF") == true;
            _recordedEndTime = file.poseKeyframes != null && file.poseKeyframes.Count > 0
                ? file.poseKeyframes[file.poseKeyframes.Count - 1].Time
                : 0f;
            BeatsPerMinute = replayState.CurrentBeatmapLevel.beatsPerMinute;
            Markers = file.noteKeyframes
                .Where(note => note.EventType == NoteEventType.Miss || note.EventType == NoteEventType.BadCut)
                .Select(note => new TimelineMarker(
                    note.EventType == NoteEventType.Miss ? TimelineMarkerKind.Miss : TimelineMarkerKind.BadCut,
                    note.Time,
                    Mathf.Clamp(note.NoteID.LineIndex, 0, 3) + 1))
                .Concat(file.pauseKeyframes.Select(pause => new TimelineMarker(TimelineMarkerKind.Pause, pause.Time, 0)))
                .OrderBy(marker => marker.Time)
                .ToArray();
        }

        internal IReadOnlyList<TimelineMarker> Markers { get; }
        internal float BeatsPerMinute { get; }
        internal float FailTime { get; }

        internal float Duration => _timeSync.SongLength;

        internal float Limit {
            get {
                if (FailTime > 0f && !_canPlayPastFail) {
                    return FailTime;
                }

                if (_recordedEndTime > 0f && _recordedEndTime < Duration - 0.5f) {
                    return _recordedEndTime;
                }

                return Duration;
            }
        }

        internal int Beat(float time) => Mathf.FloorToInt(time * BeatsPerMinute / 60f);

        internal static string BeatLabel(int beat) => "Beat " + beat.ToString(CultureInfo.InvariantCulture);

        internal static string Clock(float seconds) {
            int total = Mathf.Max(0, (int)seconds);
            return $"{total / 60}:{total % 60:00}";
        }
    }
}
