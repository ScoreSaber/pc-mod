using ScoreSaber.Core.Api;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.LocalPlays.Services;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace ScoreSaber.Features.Replays.Services {
    internal class ReplayQueryService {
        private readonly IScoreSaberApiClient _apiClient;
        private readonly ReplayStorageService _replayStorageService;
        private readonly RecentReplayCache _recentReplayCache;
        private readonly LocalPlayStore _localPlayStore;

        public ReplayQueryService(IScoreSaberApiClient apiClient, ReplayStorageService replayStorageService, RecentReplayCache recentReplayCache, LocalPlayStore localPlayStore) {
            _apiClient = apiClient;
            _replayStorageService = replayStorageService;
            _recentReplayCache = recentReplayCache;
            _localPlayStore = localPlayStore;
        }

        public async Task<byte[]> GetReplayData(ScoreMap scoreMap) {
            if (scoreMap.LocalRecord != null) {
                byte[] localPlayReplay = await _localPlayStore.ReadReplayAsync(scoreMap.LocalRecord);
                if (localPlayReplay != null) {
                    return localPlayReplay;
                }
            }

            Exception downloadError = null;
            if (scoreMap.Score.Id > 0) {
                try {
                    byte[] response = await _apiClient.DownloadReplay(scoreMap.Score.Id, CancellationToken.None);
                    if (response != null) {
                        return response;
                    }
                } catch (Exception ex) {
                    downloadError = ex;
                    Plugin.Log.Debug($"Failed to download ScoreSaber replay, checking local fallback: {ex.Message}");
                }
            }

            if (scoreMap.Parent?.Leaderboard != null) {
                byte[] recent = _recentReplayCache.Read(scoreMap.Parent.Leaderboard, scoreMap.Score);
                if (recent != null) {
                    return recent;
                }
            }

            if (scoreMap.HasLocalReplay) {
                byte[] replay = _replayStorageService.ReadLocalReplay(scoreMap.Score.Player.Id, scoreMap.Parent.SongHash, scoreMap.Parent.BeatmapLevel, scoreMap.Parent.BeatmapKey);
                if (replay != null) {
                    return replay;
                }
            }

            throw new Exception("Failed to download replay", downloadError);
        }
    }
}
