using ScoreSaber.Core.Api;
using ScoreSaber.Core.Gameplay;
using ScoreSaber.Core.Platform;
using ScoreSaber.Features.CustomSabers.Domain;
using ScoreSaber.Features.CustomSabers.Services;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.Leaderboards.Services;
using ScoreSaber.Features.LocalPlays.Domain;
using ScoreSaber.Features.LocalPlays.Services;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Players.Services;
using ScoreSaber.Features.Replays;
using ScoreSaber.Features.ScoreSubmission.Domain;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace ScoreSaber.Features.ScoreSubmission.Services {

    internal class ScoreSubmissionWorkflow {
        private const int MaxUploadAttempts = 3;

        private readonly GameSessionService _gameSessionService;
        private readonly ReplayService _replayService;
        private readonly LocalPlayStore _localPlayStore;
        private readonly BeatmapMaxScoreCache _maxScoreCache;
        private readonly BeatmapScoreTimelineService _beatmapScoreTimelineService;
        private readonly ScoreUploadPayloadBuilder _payloadBuilder;
        private readonly IScoreSaberApiClient _apiClient;
        private readonly CustomSaberSharingService _customSaberSharing;

        public ScoreSubmissionWorkflow(
            GameSessionService gameSessionService,
            ReplayService replayService,
            LocalPlayStore localPlayStore,
            BeatmapMaxScoreCache maxScoreCache,
            BeatmapScoreTimelineService beatmapScoreTimelineService,
            ScoreUploadPayloadBuilder payloadBuilder,
            IScoreSaberApiClient apiClient,
            CustomSaberSharingService customSaberSharing) {
            _gameSessionService = gameSessionService;
            _replayService = replayService;
            _localPlayStore = localPlayStore;
            _maxScoreCache = maxScoreCache;
            _beatmapScoreTimelineService = beatmapScoreTimelineService;
            _payloadBuilder = payloadBuilder;
            _apiClient = apiClient;
            _customSaberSharing = customSaberSharing;
        }

        internal async Task<ScoreUploadResult> SubmitScore(BeatmapLevel beatmapLevel, BeatmapKey beatmapKey, LevelCompletionResults results, float playOutcomeTime, ScoreSaberPlayOutcome? playOutcomeOverride, Action<ScoreSubmissionStatus> statusChanged) {
            Report(statusChanged, ScoreUploadStatus.Packaging, "Packaging score...");
            ReplaySerializationResult replay = await WriteSerializedReplay(statusChanged);
            if (replay == null || replay.Replay == null) {
                return Error("Failed to upload (failed to serialize replay)");
            }

            float outcomeTime = GetPlayOutcomeTime(results, playOutcomeTime, replay.FailTime);
            LocalPlayRecord localRecord = await SavePlayLocally(beatmapLevel, beatmapKey, results, outcomeTime, playOutcomeOverride, replay);

            if (!await EnsureScoreUploadSession()) {
                return Error("ScoreSaber is not authenticated");
            }

            ScoreUploadPayload payload = _payloadBuilder.Build(beatmapLevel, beatmapKey, results, _gameSessionService.LocalPlayerInfo, outcomeTime, playOutcomeOverride);

            Plugin.Log.Debug($"Upload payload size: data={payload.EncryptedScoreData.Length} chars, replay={replay.Replay.Length} bytes");
            PlayedSaber saber = await replay.Saber;
            ScoreUploadResult result = await UploadWithRetries(payload.EncryptedScoreData, payload.ScoreData.InfoHash, replay.Replay, saber, statusChanged);
            if (result.Success) {
                _localPlayStore.MarkUploaded(localRecord);
                _ = _customSaberSharing.EnsureUploaded(saber);
            }

            return result;
        }

        internal async Task SaveLocalPlayOnly(BeatmapLevel beatmapLevel, BeatmapKey beatmapKey, LevelCompletionResults results, float playOutcomeTime, ScoreSaberPlayOutcome? playOutcomeOverride) {
            ReplaySerializationResult replay = await _replayService.WriteReplay();
            if (replay == null) {
                return;
            }

            float outcomeTime = GetPlayOutcomeTime(results, playOutcomeTime, replay.FailTime);
            await SavePlayLocally(beatmapLevel, beatmapKey, results, outcomeTime, playOutcomeOverride, replay);
        }

        internal void DiscardReplay() => _replayService.DiscardReplay();

        private async Task<LocalPlayRecord> SavePlayLocally(
            BeatmapLevel beatmapLevel,
            BeatmapKey beatmapKey,
            LevelCompletionResults results,
            float outcomeTime,
            ScoreSaberPlayOutcome? playOutcomeOverride,
            ReplaySerializationResult replay) {
            try {
                if (beatmapLevel == null || string.IsNullOrEmpty(beatmapKey.levelId)) {
                    return null;
                }

                string songHash = ResolveLocalSongHash(beatmapKey);
                if (string.IsNullOrEmpty(songHash)) {
                    return null;
                }

                ScoreSaberPlayOutcome outcome = playOutcomeOverride ?? ScoreSaberPlayOutcomes.FromLevelCompletionResults(results);
                int maxScoreAtOutcome = 0;

                if (replay.ReplayFile?.scoreKeyframes != null) {
                    for (int i = replay.ReplayFile.scoreKeyframes.Count - 1; i >= 0; i--) {
                        int? immediateMax = replay.ReplayFile.scoreKeyframes[i].ImmediateMaxPossibleScore;
                        if (immediateMax.HasValue && immediateMax.Value > 0) {
                            maxScoreAtOutcome = immediateMax.Value;
                            break;
                        }
                    }
                }

                int fullMapMaxScore = 0;
                if (outcome != ScoreSaberPlayOutcome.Clear && maxScoreAtOutcome <= 0) {
                    BeatmapScoreTimeline timeline = await _beatmapScoreTimelineService.GetTimeline(beatmapLevel, beatmapKey);
                    if (timeline != null) {
                        fullMapMaxScore = timeline.FullMapMaxScore;
                        maxScoreAtOutcome = timeline.GetMaxScoreAtTime(outcomeTime, results.GetMultipliedScore());
                    }
                }

                if (fullMapMaxScore <= 0) {
                    try {
                        fullMapMaxScore = await _maxScoreCache.GetMaxScore(beatmapLevel, beatmapKey);
                    } catch (Exception ex) {
                        Plugin.Log.Debug($"Failed to resolve max score for local play {songHash}: {ex.Message}");
                    }
                }

                LocalPlayerInfo playerInfo = _gameSessionService.LocalPlayerInfo;
                string playerId = _gameSessionService.GameSession?.PlayerId ?? playerInfo?.playerId ?? string.Empty;
                string playerName = _gameSessionService.GameSession?.PlayerName ?? playerInfo?.playerName ?? string.Empty;

                var request = new LocalPlaySaveRequest {
                    PlayerId = playerId,
                    PlayerName = playerName,
                    SongHash = songHash,
                    Difficulty = ScoreSaberBeatmapKey.ToDifficultyRating(beatmapKey),
                    GameMode = ScoreSaberBeatmapKey.ToGameMode(beatmapKey),
                    SongName = beatmapLevel.songName ?? string.Empty,
                    SongSubName = beatmapLevel.songSubName ?? string.Empty,
                    SongAuthorName = beatmapLevel.songAuthorName ?? string.Empty,
                    LevelAuthorName = ScoreSaberUploadData.FriendlyLevelAuthorName(beatmapLevel.allMappers, beatmapLevel.allLighters),
                    Bpm = Convert.ToInt32(beatmapLevel.beatsPerMinute),
                    UnmodifiedScore = results.GetMultipliedScore(),
                    ModifiedScore = results.GetModifiedScore(),
                    FullMapMaxScore = fullMapMaxScore,
                    MaxScoreAtOutcome = maxScoreAtOutcome,
                    Mods = ScoreSaberGameplayModifiers.ToCodeList(results),
                    BadCuts = results.badCutsCount,
                    MissedNotes = results.GetMissedCount(),
                    MaxCombo = results.maxCombo,
                    FullCombo = results.fullCombo,
                    PlayOutcome = outcome,
                    PlayOutcomeTime = outcomeTime,
                    DeviceHmd = VRDevices.GetDeviceHMD(),
                    DeviceControllerLeft = VRDevices.GetDeviceControllerLeft(),
                    DeviceControllerRight = VRDevices.GetDeviceControllerRight(),
                    SerializedReplay = replay.Replay
                };

                return await _localPlayStore.SavePlayAsync(request);
            } catch (Exception ex) {
                Plugin.Log.Error($"Failed to save local play record: {ex}");
                return null;
            }
        }

        private static string ResolveLocalSongHash(BeatmapKey beatmapKey) {
            if (ScoreSaberBeatmapKey.TryGetSongHash(beatmapKey, out string songHash)) {
                return songHash;
            }

            if (string.IsNullOrEmpty(beatmapKey.levelId)) {
                return string.Empty;
            }

            return beatmapKey.levelId.StartsWith("custom_level_", StringComparison.Ordinal)
                ? beatmapKey.levelId.Substring("custom_level_".Length)
                : beatmapKey.levelId;
        }

        private async Task<ReplaySerializationResult> WriteSerializedReplay(Action<ScoreSubmissionStatus> statusChanged) {
            Report(statusChanged, ScoreUploadStatus.Packaging, "Packaging replay...");
            ReplaySerializationResult replay = await _replayService.WriteReplay();
            if (replay == null || replay.Replay == null) {
                return null;
            }

            Plugin.Log.Debug($"Replay size: {replay.Replay.Length}");
            return replay;
        }

        private static float GetPlayOutcomeTime(LevelCompletionResults results, float playOutcomeTime, float recordedFailTime) => results.levelEndStateType == LevelCompletionResults.LevelEndStateType.Failed && recordedFailTime > 0f ? recordedFailTime : playOutcomeTime;

        private async Task<ScoreUploadResult> UploadWithRetries(string uploadData, string uploadVersionHash, byte[] replay, PlayedSaber saber, Action<ScoreSubmissionStatus> statusChanged) {
            for (int attempt = 1; attempt <= MaxUploadAttempts; attempt++) {
                Report(statusChanged, ScoreUploadStatus.Uploading, "Uploading score...");
                Plugin.Log.Info("Attempting score upload...");

                ScoreUploadResult result = await _apiClient.UploadScore(_gameSessionService.GameSession, uploadData, uploadVersionHash, replay, saber, CancellationToken.None);
                if (result.Success) {
                    return result;
                }

                if (attempt < MaxUploadAttempts && IsRetryable(result)) {
                    if (RequiresAuthenticationRefresh(result) && !_gameSessionService.CanUseUploadProtocolV2) {
                        return result;
                    }

                    Plugin.Log.Warn($"Score upload attempt {attempt} failed, retrying: {result.Message}");
                    Report(statusChanged, ScoreUploadStatus.Retrying, $"Failed, attempting again ({attempt} of {MaxUploadAttempts} tries...)");
                    await Task.Delay(1000, CancellationToken.None);
                    if (RequiresAuthenticationRefresh(result) && !await RefreshUploadTrust()) {
                        return result;
                    }
                    continue;
                }

                return result;
            }

            return Error("Failed to upload score");
        }

        private Task<bool> EnsureScoreUploadSession() {
            if (!_gameSessionService.CanUseUploadProtocolV2) {
                return _gameSessionService.EnsureAuthenticated(false, CancellationToken.None, false);
            }

            if (!_gameSessionService.HasAuthenticatedSession || !_gameSessionService.GameSession.UsesUploadProtocolV2) {
                return _gameSessionService.EnsureAuthenticated(_gameSessionService.HasAuthenticatedSession, CancellationToken.None, false);
            }

            return Task.FromResult(true);
        }

        private Task<bool> RefreshUploadTrust() => _gameSessionService.CanUseUploadProtocolV2 ? _gameSessionService.RefreshUploadTrust(CancellationToken.None) : Task.FromResult(false);

        private static bool IsRetryable(ScoreUploadResult result) {
            int statusCode = result?.Error?.StatusCode ?? 0;
            return statusCode == 0 || statusCode == 401 || statusCode >= 500 || IsUploadTrustError(result) || IsNonceError(result);
        }

        private static bool RequiresAuthenticationRefresh(ScoreUploadResult result) => (result?.Error?.StatusCode ?? 0) == 401 || IsUploadTrustError(result);

        private static bool IsUploadTrustError(ScoreUploadResult result) =>
            ContainsMessage(result, "upload protocol") ||
            ContainsMessage(result, "upload trust") ||
            ContainsMessage(result, "trusted for uploads") ||
            ContainsMessage(result, "upload version") ||
            ContainsMessage(result, "upload timestamp") ||
            ContainsMessage(result, "upload signature") ||
            ContainsMessage(result, "upload build") ||
            ContainsMessage(result, "official build");

        private static bool IsNonceError(ScoreUploadResult result) => ContainsMessage(result, "nonce");

        private static bool ContainsMessage(ScoreUploadResult result, string value) => (result?.Error?.Message ?? result?.Message ?? string.Empty).IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;

        private static void Report(Action<ScoreSubmissionStatus> statusChanged, ScoreUploadStatus status, string message) {
            statusChanged?.Invoke(ScoreSubmissionStatus.Progress(status, message));
        }

        private static ScoreUploadResult Error(string message) {
            return new ScoreUploadResult {
                Status = ScoreUploadStatus.Error,
                Message = message,
                Error = ScoreSaberApiError.FromMessage(message)
            };
        }
    }
}
