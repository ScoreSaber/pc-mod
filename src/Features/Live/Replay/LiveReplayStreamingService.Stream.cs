using Newtonsoft.Json;
using ScoreSaber.Core;
using ScoreSaber.Core.Gameplay;
using ScoreSaber.Features.Replays.Format;
using ScoreSaber.Live.V1;
using System;
using System.Collections.Generic;
using System.Text;

namespace ScoreSaber.Features.Live.Replay {
    internal partial class LiveReplayStreamingService {
        internal void Complete(LevelCompletionResults results, float playOutcomeTime, ScoreSaberPlayOutcome? playOutcomeOverride = null) {
            if (_phase == StreamPhase.Idle) {
                return;
            }

            bool streaming = _phase == StreamPhase.Streaming;
            _phase = StreamPhase.Idle;
            try {
                if (!streaming || _ludus == null) {
                    return;
                }

                if (!Flush()) {
                    return;
                }

                _ludus.SendReplayPacket(new ReplayStreamPacket {
                    StreamId = _streamId,
                    PlayerId = _ludus.LocalPlayerId,
                    MatchId = _ludus.CurrentLudusMatchId,
                    End = new ReplayStreamEnd {
                        Cursor = Cursor(_nextSequence++, playOutcomeTime),
                        Completion = CompletionFromResults(results, playOutcomeOverride),
                        Score = ScoreSummary(results),
                        ChunkCount = _chunkCount,
                        CumulativeEventCounts = CloneCounts(_counts)
                    }
                });
                Plugin.Log.Info($"Live replay: Stream finished ({_chunkCount} chunks).");
            } catch (Exception ex) {
                Plugin.Log.Warn($"Failed to finish live replay stream: {ex.Message}");
            } finally {
                TrySendIdlePresence();
                ResetStream();
            }
        }

        internal void StopPublicPresenceStream() {
            _playerFollowRequested = false;
            _followViewerCount = 0;
            if (_ludus == null || _ludus.IsInTournamentRoom) {
                return;
            }

            if (_phase != StreamPhase.Streaming) {
                _playingPresenceSent = false;
                return;
            }

            try {
                if (!Flush()) {
                    return;
                }
                _ludus.SendReplayPacket(new ReplayStreamPacket {
                    StreamId = _streamId,
                    PlayerId = _ludus.LocalPlayerId,
                    MatchId = _ludus.CurrentLudusMatchId,
                    End = new ReplayStreamEnd {
                        Cursor = Cursor(_nextSequence++, _lastStreamSongTime),
                        Completion = ReplayCompletion.ReplayCompletionAborted,
                        ChunkCount = _chunkCount,
                        CumulativeEventCounts = CloneCounts(_counts)
                    }
                });
                Plugin.Log.Info("Live replay: Public presence stream stopped.");
            } catch (Exception ex) {
                Plugin.Log.Warn($"Failed to stop public presence stream: {ex.Message}");
            } finally {
                ResetActiveStreamState(StreamPhase.Recording);
            }
        }

        private void PlayerFollowWasRequested(int viewerCount) {
            viewerCount = Math.Max(0, viewerCount);
            if (_playerFollowRequested && _followViewerCount == viewerCount) {
                TryStartStreaming();
                return;
            }

            _playerFollowRequested = true;
            _followViewerCount = viewerCount;
            Plugin.Log.Info($"Live replay: Follow requested{FormatViewerCount("by", viewerCount)}.");
            TryStartStreaming();
        }

        private void TryStartStreaming() {
            if (_phase != StreamPhase.Recording || _ludus == null || !_ludus.IsConnectedToLudus) {
                return;
            }

            if (IsWaitingForTournamentMapStart()) {
                return;
            }

            bool canUsePublicPresence = _canUsePublicPresence;
            if (_ludus.IsInPublicPresence && !canUsePublicPresence) {
                return;
            }

            TrySendPlayingPresence();
            bool shouldStream = _ludus.IsInTournamentRoom || (canUsePublicPresence && _playerFollowRequested && _ludus.IsInPublicPresence);
            if (!shouldStream || !_saber.IsCompleted) {
                return;
            }

            string streamId = $"pc-{Guid.NewGuid():N}";
            var startPacket = new ReplayStreamPacket {
                StreamId = streamId,
                PlayerId = _ludus.LocalPlayerId,
                MatchId = _ludus.CurrentLudusMatchId,
                Start = new ReplayStreamStart {
                    ProtocolVersion = 1,
                    Player = PlayerIdentity(),
                    Beatmap = BeatmapIdentity(),
                    PayloadFormat = ReplayPayloadFormat.ReplayPayloadFormatScoresaberStreamV1,
                    PayloadFormatVersion = 1,
                    PayloadCompression = ReplayCompression.ReplayCompressionNone,
                    RecommendedChunkSizeBytes = RecommendedChunkSizeBytes,
                    MaxChunkSizeBytes = MaxChunkSizeBytes,
                    ClientStartTimeUnixMs = UnixNowMs(),
                    GameSessionId = _ludus.GameSessionId,
                    Features = { ReplayFeature.ReplayFeatureSpectatorCatchup },
                    ReplayMetadata = StreamMetadata(),
                    ReplayExtensions = ToReplayExtensions(StartExtensions())
                }
            };
            if (!_ludus.SendReplayPacket(startPacket)) {
                return;
            }

            _streamId = streamId;
            _phase = StreamPhase.Streaming;
            Plugin.Log.Info($"Live replay: Streaming started{FormatViewerCount("for", _followViewerCount)}.");
            if (_paused) {
                PublishPauseState(_lastPauseSongTime);
            }
        }

        private List<ReplayExtensionEntry> StartExtensions() {
            List<ReplayExtensionEntry> extensions = ReplayExtensionPayloads.CreateStartExtensions(_metadata, _hsvConfig);
            if (_saber.Result != null) {
                extensions.Add(new ReplayExtensionEntry(ReplayExtensionPayloads.CustomSaberExtension, 1, Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(_saber.Result))));
            }

            return extensions;
        }

        private void TrySendPlayingPresence() {
            if (_playingPresenceSent || _phase == StreamPhase.Idle || _ludus == null || !_ludus.IsConnectedToLudus) {
                return;
            }

            if (IsWaitingForTournamentMapStart()) {
                return;
            }

            if (!_ludus.IsInTournamentRoom && !_ludus.IsInPublicPresence) {
                return;
            }

            if (_ludus.IsInPublicPresence && !_canUsePublicPresence) {
                return;
            }

            _playingPresenceSent = true;
            _ludus.SendPresence(LudusPlayState.LudusPlayStateInGame, LudusDownloadState.LudusDownloadStateNone, ExtractMapHash(_metadata.LevelID));
            Plugin.Log.Info("Live replay: Playing presence sent.");
        }

        private void TrySendIdlePresence() {
            if (!_playingPresenceSent || _ludus == null) {
                return;
            }

            _ludus.SendPresence(LudusPlayState.LudusPlayStateInMenus, LudusDownloadState.LudusDownloadStateNone, string.Empty);
            Plugin.Log.Info("Live replay: Idle presence sent.");
        }

        private void FlushIfFull() {
            if (_pendingEventCount >= MaxEventsPerChunk) {
                Flush();
            }
        }

        private void FlushIfStale() {
            if (_pendingEventCount == 0 || _pendingBatchStartedAt <= 0f) {
                return;
            }

            if (UnityEngine.Time.realtimeSinceStartup - _pendingBatchStartedAt >= MaxChunkAgeSeconds) {
                Flush();
            }
        }

        private void PublishPauseState(float songTime) {
            if (_phase != StreamPhase.Streaming || _ludus == null) {
                return;
            }

            if (_publishedPaused == _paused) {
                return;
            }

            if (!Flush()) {
                return;
            }
            _pendingBatch.PauseEvents.Add(new ReplayPauseEvent {
                Paused = _paused,
                TimeSeconds = songTime,
                ClientTimeUnixMs = UnixNowMs()
            });
            _counts.PauseEvents++;
            MarkEventTime(songTime);
            if (!Flush()) {
                return;
            }
            _publishedPaused = _paused;
            Plugin.Log.Info(_paused ? "Live replay: Pause event sent." : "Live replay: Resume event sent.");
        }

        private bool Flush() {
            if (_pendingEventCount == 0) {
                return true;
            }

            if (_ludus == null || !_ludus.IsConnectedToLudus || string.IsNullOrEmpty(_streamId)) {
                return false;
            }

            ulong sequence = _nextSequence;
            var packet = new ReplayStreamPacket {
                StreamId = _streamId,
                PlayerId = _ludus.LocalPlayerId,
                MatchId = _ludus.CurrentLudusMatchId,
                Chunk = new ReplayChunk {
                    Cursor = Cursor(sequence, _pendingBatch.MaxTimeSeconds),
                    Events = _pendingBatch,
                    CumulativeEventCounts = CloneCounts(_counts),
                    ReplayExtensions = _pendingExtensions
                }
            };

            if (!_ludus.SendReplayPacket(packet)) {
                return false;
            }

            _nextSequence++;
            _chunkCount++;
            ResetBatch();
            return true;
        }

        private void RestartStreamAfterConnectionLoss() {
            ResetActiveStreamState(StreamPhase.Recording);
            Plugin.Log.Info("Live replay: Stream interrupted; waiting for Ludus reconnect.");
        }

        private static string FormatViewerCount(string preposition, int viewerCount) {
            if (viewerCount <= 0) {
                return string.Empty;
            }

            return viewerCount == 1 ? $" {preposition} 1 viewer" : $" {preposition} {viewerCount} viewers";
        }

        private void MarkEventTime(float time) {
            if (_pendingEventCount == 0) {
                _pendingBatch.MinTimeSeconds = time;
                _pendingBatch.MaxTimeSeconds = time;
                _pendingBatchStartedAt = UnityEngine.Time.realtimeSinceStartup;
            } else {
                _pendingBatch.MinTimeSeconds = Math.Min(_pendingBatch.MinTimeSeconds, time);
                _pendingBatch.MaxTimeSeconds = Math.Max(_pendingBatch.MaxTimeSeconds, time);
            }

            _pendingEventCount++;
            _lastStreamSongTime = Math.Max(_lastStreamSongTime, time);
        }
    }
}
