using ScoreSaber.Core;
using ScoreSaber.Core.Timing;
using ScoreSaber.Features.CustomSabers.Domain;
using ScoreSaber.Features.Live.Compete.Services;
using ScoreSaber.Features.Live.Ludus.Services;
using ScoreSaber.Features.Replays.Format;
using ScoreSaber.Live.V1;
using System.Collections.Generic;
using System.Threading.Tasks;
using Zenject;
using ReplayMetadataSource = ScoreSaber.Features.Replays.Format.Metadata;

namespace ScoreSaber.Features.Live.Replay {
    internal partial class LiveReplayStreamingService : ITickable {
        private const int MaxEventsPerChunk = 64;
        private const float MaxChunkAgeSeconds = 0.25f;
        private const uint RecommendedChunkSizeBytes = 64 * 1024;
        private const uint MaxChunkSizeBytes = 256 * 1024;

        private enum StreamPhase {
            Idle,
            Recording,
            Streaming
        }

        private readonly ScoreSaberRuntimeInfo _runtimeInfo;
        private readonly CompeteGameplayState _competeGameplayState;
        private readonly ScoreSaberClock _clock;

        private LudusSessionService _ludus;
        private ReplayMetadataSource _metadata;
        private bool _canUsePublicPresence;
        private byte[] _hsvConfig;
        private Task<PlayedSaber> _saber;
        private StreamReplayEventBatch _pendingBatch;
        private List<ReplayExtension> _pendingExtensions;
        private ReplayEventCounts _counts;
        private string _streamId;
        private StreamPhase _phase = StreamPhase.Idle;
        private bool _playerFollowRequested;
        private int _followViewerCount;
        private bool _playingPresenceSent;
        private bool _paused;
        private bool? _publishedPaused;
        private float _lastPauseSongTime;
        private float _lastStreamSongTime;
        private ulong _nextSequence;
        private ulong _chunkCount;
        private int _pendingEventCount;
        private float _pendingBatchStartedAt;
        private uint _lastMaxScore;

        internal LiveReplayStreamingService(ScoreSaberRuntimeInfo runtimeInfo, CompeteGameplayState competeGameplayState, ScoreSaberClock clock) {
            _runtimeInfo = runtimeInfo;
            _competeGameplayState = competeGameplayState;
            _clock = clock;
            ResetBatch();
            ResetCounts();
        }

        internal void AttachLudus(LudusSessionService ludus) {
            if (_ludus != null) {
                _ludus.PlayerFollowRequested -= PlayerFollowWasRequested;
                _ludus.ViewerListUpdated -= ViewerListWasUpdated;
            }

            _ludus = ludus;
            if (_ludus != null) {
                _ludus.PlayerFollowRequested += PlayerFollowWasRequested;
                _ludus.ViewerListUpdated += ViewerListWasUpdated;
            }
        }

        public void Tick() {
            _ludus?.Tick();
            if (_phase == StreamPhase.Idle) {
                return;
            }

            if (_phase == StreamPhase.Streaming && (_ludus == null || !_ludus.IsConnectedToLudus)) {
                RestartStreamAfterConnectionLoss();
            }

            if (_phase != StreamPhase.Streaming) {
                TryStartStreaming();
                return;
            }

            FlushIfStale();
        }

        private void ResetStream() {
            ResetActiveStreamState(StreamPhase.Idle);
            _metadata = default;
            _canUsePublicPresence = false;
            _hsvConfig = null;
            _saber = null;
            _playerFollowRequested = false;
            _followViewerCount = 0;
            _paused = false;
            _lastPauseSongTime = 0f;
            _lastStreamSongTime = 0f;
            _lastMaxScore = 0;
        }

        private void ResetActiveStreamState(StreamPhase nextPhase) {
            _phase = nextPhase;
            _playingPresenceSent = false;
            _publishedPaused = null;
            _streamId = string.Empty;
            _nextSequence = 1;
            _chunkCount = 0;
            ResetBatch();
            ResetCounts();
        }

        private void ViewerListWasUpdated(IReadOnlyList<LiveRoomViewerState> viewers) {
            _followViewerCount = viewers?.Count ?? 0;
        }

        private void ResetBatch() {
            _pendingBatch = new StreamReplayEventBatch();
            _pendingExtensions = new List<ReplayExtension>();
            _pendingEventCount = 0;
            _pendingBatchStartedAt = 0f;
        }

        private void ResetCounts() {
            _counts = new ReplayEventCounts();
        }

        private bool IsWaitingForTournamentMapStart() {
            return _ludus != null && _ludus.IsInTournamentRoom && _competeGameplayState.IsWaitingForMapStartReady;
        }
    }
}
