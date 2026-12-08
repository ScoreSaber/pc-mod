using ScoreSaber.Core.Api;
using ScoreSaber.Features.Players.Domain;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ScoreSaber.Features.Players.Services {
    internal class PlayerProfileService {
        private readonly IScoreSaberApiClient _apiClient;

        public PlayerProfileService(IScoreSaberApiClient apiClient) {
            _apiClient = apiClient;
        }

        internal Task<PlayerProfile> GetPlayerProfile(string playerId, CancellationToken cancellationToken) {
            return _apiClient.GetPlayerProfile(playerId, true, null, cancellationToken);
        }

        internal async Task<PlayerProfile> GetPlayerProfileWithHistory(string playerId, CancellationToken cancellationToken) {
            Task<PlayerProfile> profileTask = GetPlayerProfile(playerId, cancellationToken);
            Task<List<PlayerHistoryPoint>> historyTask = GetGlobalPlayerHistoryOrEmpty(playerId, cancellationToken);
            await Task.WhenAll(profileTask, historyTask);

            PlayerProfile player = profileTask.Result;
            player.GlobalHistory = historyTask.Result;
            return player;
        }

        private async Task<List<PlayerHistoryPoint>> GetGlobalPlayerHistoryOrEmpty(string playerId, CancellationToken cancellationToken) {
            try {
                return await _apiClient.GetGlobalPlayerHistory(playerId, cancellationToken);
            } catch (Exception ex) when (!cancellationToken.IsCancellationRequested && !(ex is OperationCanceledException)) {
                Plugin.Log.Debug($"Failed to load global history for player {playerId}: {ex.Message}");
                return new List<PlayerHistoryPoint>();
            }
        }
    }
}
