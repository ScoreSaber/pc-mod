using ScoreSaber.Core.Api;
using ScoreSaber.Core.Api.Generated;
using ScoreSaber.Core.Api.Paging;
using ScoreSaber.Core.BeatSaver;
using ScoreSaber.Core.Gameplay;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.Leaderboards.Services;
using ScoreSaber.Features.LocalPlays.Domain;
using ScoreSaber.Features.LocalPlays.Services;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Replays;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ScoreSaber.Features.Players.Services {
    internal enum PlayReplaySource {
        None,
        Server,
        Local
    }

    internal sealed class PlayerPlaysService {
        private const int PageSize = 6;

        private readonly IScoreSaberApiClient _apiClient;
        private readonly BeatSaverService _beatSaver;
        private readonly GameSessionService _gameSessionService;
        private readonly RecentReplayCache _recentReplayCache;
        private readonly ReplayStorageService _replayStorageService;
        private readonly LocalPlayStore _localPlayStore;
        private readonly BeatmapScoreTimelineService _timelineService;
        private readonly ReplayLoader _replayLoader;

        public PlayerPlaysService(
            IScoreSaberApiClient apiClient,
            BeatSaverService beatSaver,
            GameSessionService gameSessionService,
            RecentReplayCache recentReplayCache,
            ReplayStorageService replayStorageService,
            LocalPlayStore localPlayStore,
            BeatmapScoreTimelineService timelineService,
            ReplayLoader replayLoader) {
            _apiClient = apiClient;
            _beatSaver = beatSaver;
            _gameSessionService = gameSessionService;
            _recentReplayCache = recentReplayCache;
            _replayStorageService = replayStorageService;
            _localPlayStore = localPlayStore;
            _timelineService = timelineService;
            _replayLoader = replayLoader;
        }

        internal Task<PagedResult<PlayerPlay>> GetPage(PlayerPlaysTab tab, int page, CancellationToken cancellationToken, string search = null) =>
            GetPage(null, tab, page, cancellationToken, search);

        internal async Task<PagedResult<PlayerPlay>> GetPage(string playerId, PlayerPlaysTab tab, int page, CancellationToken cancellationToken, string search = null) {
            string targetId = string.IsNullOrEmpty(playerId) ? _gameSessionService.LocalPlayerInfo?.playerId : playerId;
            if (string.IsNullOrEmpty(targetId)) {
                throw new InvalidOperationException("Not signed in to ScoreSaber");
            }

            PagedResult<PlayerPlay> result = await _apiClient.GetPlayerPlays(targetId, tab, page, PageSize, cancellationToken, search);
            bool isLocal = IsLocalPlayer(targetId);

            if (result.Items.Count > 0) {
                await Task.WhenAll(result.Items.Select(play => EnrichPlayAsync(play, isLocal, cancellationToken)));
            }

            return result;
        }

        internal PlayReplaySource ReplaySource(PlayerPlay play, string targetPlayerId = null) {
            if (play.LocalRecord != null && _localPlayStore.HasReplay(play.LocalRecord)) {
                return PlayReplaySource.Local;
            }

            if (play.Score.HasReplay) {
                return PlayReplaySource.Server;
            }

            string playerId = ResolvePlayerId(play, targetPlayerId);
            if (IsLocalPlayer(playerId)) {
                LocalPlayRecord matched = _localPlayStore.TryFindMatchCached(play.Leaderboard.SongHash, play.Leaderboard.Difficulty, play.Leaderboard.GameMode, play.Score);
                if (matched != null && _localPlayStore.HasReplay(matched)) {
                    play.LocalRecord = matched;
                    return PlayReplaySource.Local;
                }

                if (_recentReplayCache.Has(play.Leaderboard, play.Score)) {
                    return PlayReplaySource.Local;
                }
            }

            if (play.Score.PersonalBest && !string.IsNullOrEmpty(playerId) && _replayStorageService.LocalReplayExists(playerId, play.Leaderboard)) {
                return PlayReplaySource.Local;
            }

            return PlayReplaySource.None;
        }

        internal bool HasStats(PlayerPlay play) =>
            (play.LocalRecord != null && _localPlayStore.HasStats(play.LocalRecord))
            || (play.Score.Id > 0 && play.Score.HasReplay);

        internal Task<ScoreStatsResponse> GetScoreStats(PlayerPlay play, CancellationToken cancellationToken) =>
            _localPlayStore.ResolveScoreStatsAsync(play.Score, play.LocalRecord, _apiClient, cancellationToken);

        internal bool CanDownload(LeaderboardDetails leaderboard) =>
            leaderboard != null && BeatSaverService.IsDownloadableHash(leaderboard.SongHash);

        internal async Task<(BeatmapLevel Level, BeatmapKey Key)?> DownloadAndResolveMap(LeaderboardDetails leaderboard, Action<string> reportStatus, CancellationToken cancellationToken) {
            string hash = leaderboard.SongHash?.Trim() ?? string.Empty;
            BeatSaverVersion version = null;
            reportStatus?.Invoke("Downloading from BeatSaver...");
            try {
                BeatSaverMap map = await _beatSaver.GetMapByHash(hash, cancellationToken);
                version = _beatSaver.SelectVersion(map, hash);
            } catch (OperationCanceledException) {
                throw;
            } catch (Exception ex) {
                Plugin.Log.Debug($"BeatSaver metadata lookup failed for {hash}, falling back to CDN zip: {ex.Message}");
            }

            await _beatSaver.DownloadAndRefresh(hash, version, cancellationToken, () => reportStatus?.Invoke("Refreshing songs..."));
            (BeatmapLevel Level, BeatmapKey Key)? resolved = await ResolveMap(leaderboard, cancellationToken);
            if (resolved != null) {
                return resolved;
            }

            reportStatus?.Invoke("Refreshing songs...");
            await _beatSaver.RefreshSongs(cancellationToken);
            return await ResolveMap(leaderboard, cancellationToken);
        }

        internal Task<(BeatmapLevel Level, BeatmapKey Key)?> ResolveMap(LeaderboardDetails leaderboard, CancellationToken cancellationToken = default) =>
            _timelineService.ResolveMap(leaderboard.SongHash, leaderboard.BeatmapDifficulty, leaderboard.CharacteristicName, cancellationToken);

        internal async Task StartReplay(PlayerPlay play, (BeatmapLevel Level, BeatmapKey Key) map, CancellationToken cancellationToken = default) {
            byte[] replay = await ReadReplay(play, map, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (replay == null) {
                throw new InvalidOperationException("Replay is no longer available");
            }

            GameplayModifiers modifiers = ScoreSaberGameplayModifiers.FromCodes(play.Score.Mods.ToArray(), play.Leaderboard.PositiveModifiers).GameplayModifiers;
            await _replayLoader.Load(replay, map.Level, map.Key, modifiers, play.Score.Player.Id, play.Score.Player.Name);
        }

        private async Task EnrichPlayAsync(PlayerPlay play, bool isLocal, CancellationToken cancellationToken) {
            if (play?.Score == null || play.Leaderboard == null) {
                return;
            }

            if (isLocal) {
                LocalPlayRecord matched = await _localPlayStore.TryFindMatchAsync(play.Leaderboard.SongHash, play.Leaderboard.Difficulty, play.Leaderboard.GameMode, play.Score);
                if (matched != null) {
                    play.LocalRecord = matched;
                    if (play.Score.PlayOutcome != ScoreSaberPlayOutcome.Clear && matched.PartialAccuracy.HasValue) {
                        play.DisplayAccuracy = matched.PartialAccuracy.Value;
                        return;
                    }
                }
            }

            if (BeatmapScoreTimelineService.NeedsPartialAccuracy(play.Score)) {
                try {
                    double? partial = await _timelineService.ComputePartialAccuracy(play.Score, play.Leaderboard, cancellationToken);
                    if (partial.HasValue) {
                        play.DisplayAccuracy = partial.Value;
                    }
                } catch (OperationCanceledException) {
                    throw;
                } catch (Exception ex) {
                    Plugin.Log.Debug($"Failed to compute partial accuracy for {play.Leaderboard.SongHash}: {ex.Message}");
                }
            }
        }

        private async Task<byte[]> ReadReplay(PlayerPlay play, (BeatmapLevel Level, BeatmapKey Key) map, CancellationToken cancellationToken) {
            if (play.LocalRecord != null) {
                byte[] localPlayReplay = await _localPlayStore.ReadReplayAsync(play.LocalRecord, cancellationToken);
                if (localPlayReplay != null) {
                    return localPlayReplay;
                }
            }

            if (play.Score.HasReplay && play.Score.Id > 0) {
                try {
                    return await _apiClient.DownloadReplay(play.Score.Id, cancellationToken);
                } catch (Exception ex) when (!cancellationToken.IsCancellationRequested && !(ex is OperationCanceledException)) {
                    Plugin.Log.Debug($"Failed to download replay {play.Score.Id}, checking this PC: {ex.Message}");
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            string playerId = ResolvePlayerId(play, null);
            byte[] recent = IsLocalPlayer(playerId) ? _recentReplayCache.Read(play.Leaderboard, play.Score) : null;
            return recent
                ?? (play.Score.PersonalBest && !string.IsNullOrEmpty(playerId) ? _replayStorageService.ReadLocalReplay(playerId, play.Leaderboard.SongHash, map.Level, map.Key) : null);
        }

        private string ResolvePlayerId(PlayerPlay play, string targetPlayerId) {
            if (!string.IsNullOrEmpty(play.Score.Player?.Id)) {
                return play.Score.Player.Id;
            }

            return !string.IsNullOrEmpty(targetPlayerId) ? targetPlayerId : _gameSessionService.LocalPlayerInfo?.playerId;
        }

        private bool IsLocalPlayer(string playerId) =>
            !string.IsNullOrEmpty(playerId) && string.Equals(playerId, _gameSessionService.LocalPlayerInfo?.playerId, StringComparison.Ordinal);
    }
}
