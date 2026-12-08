using ScoreSaber.Core.Api;
using ScoreSaber.Core.Api.Paging;
using ScoreSaber.Core.BeatSaver;
using ScoreSaber.Core.Gameplay;
using ScoreSaber.Features.Leaderboards.Domain;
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
        private const string OstHashPrefix = "ost_";

        private readonly IScoreSaberApiClient _apiClient;
        private readonly BeatSaverService _beatSaver;
        private readonly GameSessionService _gameSessionService;
        private readonly BeatmapLevelsModel _beatmapLevelsModel;
        private readonly RecentReplayCache _recentReplayCache;
        private readonly ReplayStorageService _replayStorageService;
        private readonly ReplayLoader _replayLoader;

        public PlayerPlaysService(IScoreSaberApiClient apiClient, BeatSaverService beatSaver, GameSessionService gameSessionService, BeatmapLevelsModel beatmapLevelsModel, RecentReplayCache recentReplayCache, ReplayStorageService replayStorageService, ReplayLoader replayLoader) {
            _apiClient = apiClient;
            _beatSaver = beatSaver;
            _gameSessionService = gameSessionService;
            _beatmapLevelsModel = beatmapLevelsModel;
            _recentReplayCache = recentReplayCache;
            _replayStorageService = replayStorageService;
            _replayLoader = replayLoader;
        }

        internal Task<PagedResult<PlayerPlay>> GetPage(PlayerPlaysTab tab, int page, CancellationToken cancellationToken, string search = null) =>
            GetPage(null, tab, page, cancellationToken, search);

        internal Task<PagedResult<PlayerPlay>> GetPage(string playerId, PlayerPlaysTab tab, int page, CancellationToken cancellationToken, string search = null) {
            string targetId = string.IsNullOrEmpty(playerId) ? _gameSessionService.LocalPlayerInfo?.playerId : playerId;
            if (string.IsNullOrEmpty(targetId)) {
                throw new InvalidOperationException("Not signed in to ScoreSaber");
            }

            return _apiClient.GetPlayerPlays(targetId, tab, page, PageSize, cancellationToken, search);
        }

        internal PlayReplaySource ReplaySource(PlayerPlay play, string targetPlayerId = null) {
            if (play.Score.HasReplay) {
                return PlayReplaySource.Server;
            }

            string playerId = ResolvePlayerId(play, targetPlayerId);
            if (IsLocalPlayer(playerId) && _recentReplayCache.Has(play.Leaderboard, play.Score)) {
                return PlayReplaySource.Local;
            }

            if (play.Score.PersonalBest && !string.IsNullOrEmpty(playerId) && _replayStorageService.LocalReplayExists(playerId, play.Leaderboard)) {
                return PlayReplaySource.Local;
            }

            return PlayReplaySource.None;
        }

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

        internal async Task<(BeatmapLevel Level, BeatmapKey Key)?> ResolveMap(LeaderboardDetails leaderboard, CancellationToken cancellationToken = default) {
            string hash = leaderboard.SongHash;
            BeatmapLevel level = hash.StartsWith(OstHashPrefix, StringComparison.OrdinalIgnoreCase)
                ? _beatmapLevelsModel.GetBeatmapLevel(hash.Substring(OstHashPrefix.Length))
                : await _beatmapLevelsModel.GetLevelByHash(hash, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (level == null) {
                return null;
            }

            BeatmapDifficulty difficulty = leaderboard.BeatmapDifficulty;
            string characteristic = leaderboard.CharacteristicName;
            BeatmapKey[] keys = level.GetBeatmapKeys()
                .Where(key => key.difficulty == difficulty && string.Equals(key.CharacteristicSerializedName(), characteristic, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            return keys.Length == 0 ? null : (level, keys[0]);
        }

        internal async Task StartReplay(PlayerPlay play, (BeatmapLevel Level, BeatmapKey Key) map, CancellationToken cancellationToken = default) {
            byte[] replay = await ReadReplay(play, map, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (replay == null) {
                throw new InvalidOperationException("Replay is no longer available");
            }

            GameplayModifiers modifiers = ScoreSaberGameplayModifiers.FromCodes(play.Score.Mods.ToArray(), play.Leaderboard.PositiveModifiers).GameplayModifiers;
            await _replayLoader.Load(replay, map.Level, map.Key, modifiers, play.Score.Player.Id, play.Score.Player.Name);
        }

        private async Task<byte[]> ReadReplay(PlayerPlay play, (BeatmapLevel Level, BeatmapKey Key) map, CancellationToken cancellationToken) {
            if (play.Score.HasReplay) {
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
