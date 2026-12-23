using ScoreSaber.Core.Api;
using ScoreSaber.Features.CustomSabers.Domain;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Players.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace ScoreSaber.Features.CustomSabers.Services {
    internal class CustomSaberSharingService {
        private const long MaxUploadBytes = 30L * 1024L * 1024L;

        private readonly GameSessionService _gameSession;
        private readonly IScoreSaberApiClient _apiClient;
        private readonly HashSet<string> _handled = new HashSet<string>();

        public CustomSaberSharingService(GameSessionService gameSession, IScoreSaberApiClient apiClient) {
            _gameSession = gameSession;
            _apiClient = apiClient;
        }

        internal async Task EnsureUploaded(PlayedSaber saber) {
            if (saber != null) {
                await EnsureUploaded(saber.File);
                await EnsureUploaded(saber.Trail?.File);
            }
        }

        private async Task EnsureUploaded(SaberFile saber) {
            if (saber == null || !_handled.Add(saber.Sha256)) {
                return;
            }

            try {
                GameSession session = _gameSession.GameSession;
                if (await _apiClient.AddStoredSaber(session, saber.Name, saber.Sha256)) {
                    return;
                }

                if (saber.SizeBytes > MaxUploadBytes) {
                    Plugin.Log.Info($"Custom saber {saber.Name} is over 30 MB and can't be shown on replays");
                    return;
                }

                byte[] data = await Task.Run(() => File.ReadAllBytes(saber.Path));
                await _apiClient.UploadSaber(session, saber.Name, data);
                Plugin.Log.Info($"Uploaded custom saber {saber.Name} for replays");
            } catch (Exception ex) {
                if (!(ex is ScoreSaberRejectedException)) {
                    _handled.Remove(saber.Sha256);
                }

                Plugin.Log.Warn($"Failed to share custom saber {saber.Name}: {ex.Message}");
            }
        }
    }
}
