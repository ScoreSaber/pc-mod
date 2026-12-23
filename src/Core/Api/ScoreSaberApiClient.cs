using Newtonsoft.Json;
using ScoreSaber.Core;
using ScoreSaber.Core.Api.UploadTrust;
using ScoreSaber.Core.Api.Generated;
using ScoreSaber.Core.Api.Paging;
using ScoreSaber.Core.Timing;
using ScoreSaber.Features.CustomSabers.Domain;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.Realms;
using ScoreSaber.Features.ScoreSubmission.Domain;
using SiraUtil.Web;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using GeneratedApiException = ScoreSaber.Core.Api.Generated.ApiException;

namespace ScoreSaber.Core.Api {

    internal class ScoreSaberApiClient : IScoreSaberApiClient, IDisposable {
        private readonly HttpClient _httpClient;
        private readonly ScoreSaberApiGeneratedClient _client;
        private readonly Http _http;
        private readonly UploadTrustClient _uploadTrustClient;
        private readonly ScoreSaberClock _clock;
        private readonly RealmSelection _realms;

        public ScoreSaberApiClient(IHttpService httpService, Http http, ScoreSaberRuntimeInfo runtimeInfo, ScoreSaberClock clock, RealmSelection realms) {
            _realms = realms;
            _httpClient = new HttpClient(new SiraUtilHttpMessageHandler(httpService));
            _client = new ScoreSaberApiGeneratedClient(ScoreSaberEndpoints.ApiBaseUrl + "/", _httpClient);
            _http = http;
            _uploadTrustClient = new UploadTrustClient(runtimeInfo);
            _clock = clock;
        }

        public async Task<GameAuthenticationResult> AuthenticateGame(GameAuthenticationRequest request, CancellationToken cancellationToken) {
            try {
                var generatedRequest = new GameAuthenticateRequest {
                    At = request.AuthType,
                    PlayerId = request.PlayerId,
                    Nonce = request.Nonce,
                    Friends = request.FriendIds,
                    Name = request.PlayerName
                };
                _uploadTrustClient.ApplyAuthMetadata(generatedRequest);

                GameAuthenticateResponse response = await _client.AuthenticateGameAsync(generatedRequest, cancellationToken);

                if (string.IsNullOrEmpty(response.SessionId) || string.IsNullOrEmpty(response.Key)) {
                    return GameAuthenticationResult.Failure(
                        "ScoreSaber authentication did not return a game session",
                        ScoreSaberApiError.FromMessage("Missing sessionId or key"));
                }

                var session = new GameSession {
                    PlayerId = request.PlayerId,
                    PlayerName = request.PlayerName,
                    SessionId = response.SessionId,
                    SessionKey = response.Key,
                    UploadTrust = _uploadTrustClient.CreateSession(response),
                    Player = new PlayerSummary {
                        Id = request.PlayerId,
                        Name = request.PlayerName
                    }
                };

                return GameAuthenticationResult.Success(session);
            } catch (GeneratedApiException ex) {
                return GameAuthenticationResult.Failure(ex.Message, MapError(ex));
            } catch (Exception ex) {
                return GameAuthenticationResult.Failure(ex.Message, ScoreSaberApiError.FromMessage(ex.Message));
            }
        }

        public async Task<ScoreUploadResult> UploadScore(GameSession session, string uploadData, string uploadVersionHash, byte[] replay, PlayedSaber saber, CancellationToken cancellationToken) {
            cancellationToken.ThrowIfCancellationRequested();

            if (session == null || !session.IsAuthenticated) {
                return ErrorUploadResult("ScoreSaber is not authenticated", "Missing game session");
            }

            if (replay == null) {
                return ErrorUploadResult("Failed to serialize replay", "Replay payload was null");
            }

            Guid sessionId;
            if (!Guid.TryParse(session.SessionId, out sessionId)) {
                return ErrorUploadResult("ScoreSaber game session is invalid", "x-session-id was not a GUID");
            }

            if (session.UploadTrust == null || !session.UploadTrust.IsUploadProtocolV2) {
                return ErrorUploadResult("ScoreSaber upload trust is unavailable", "Current game session does not include v2 upload trust");
            }

            try {
                var form = new WWWForm();
                form.AddField("data", uploadData);
                form.AddBinaryData("zr", replay, "replay.dat", "application/octet-stream");
                if (saber != null) {
                    form.AddField("saber", JsonConvert.SerializeObject(saber));
                }

                Dictionary<string, string> headers = UploadTrustHeaderBuilder.BuildUploadHeaders(
                    sessionId.ToString(),
                    session.SessionKey,
                    session.PlayerId,
                    uploadVersionHash,
                    uploadData,
                    replay,
                    session.UploadTrust,
                    _clock.UnixTimeMilliseconds() / 1000L);

                Plugin.Log.Debug("ScoreSaber API POST /api/v2/game/upload using Unity multipart");
                cancellationToken.ThrowIfCancellationRequested();
                string responseBody = await _http.PostAsync(
                    "/api/v2/game/upload",
                    form,
                    headers);

                GameUploadResponse response = JsonConvert.DeserializeObject<GameUploadResponse>(responseBody);
                bool success = response != null && response.Success;
                return new ScoreUploadResult {
                    Status = success ? ScoreUploadStatus.Success : ScoreUploadStatus.Error,
                    Message = success ? "Score uploaded!" : "Failed to upload score"
                };
            } catch (OperationCanceledException) {
                throw;
            } catch (HttpErrorException ex) {
                string message = GetHttpErrorMessage(ex);
                return new ScoreUploadResult {
                    Status = ScoreUploadStatus.Error,
                    Message = message,
                    Error = new ScoreSaberApiError {
                        StatusCode = ex.statusCode,
                        NetworkError = ex.isNetworkError,
                        Message = message,
                        RawBody = ex.errorBody ?? string.Empty
                    }
                };
            } catch (Exception ex) {
                return new ScoreUploadResult {
                    Status = ScoreUploadStatus.Error,
                    Message = ex.Message,
                    Error = ScoreSaberApiError.FromMessage(ex.Message)
                };
            }
        }

        public Task<List<RealmSummary>> GetRealms(GameSession session, CancellationToken cancellationToken) =>
            _client.GetRealmsAsync(GetSessionId(session), GetSessionKey(session), cancellationToken);

        private async Task<T> ReadRealm<T>(Func<int?, GameSession, Task<T>> read, CancellationToken token, bool includeViewer = false) {
            while (true) {
                token.ThrowIfCancellationRequested();
                int revision = _realms.Revision;
                int? id = _realms.Id;
                bool ppv3 = _realms.IsPPv3;
                GameSession viewer = _realms.Session;
                GameSession session = id.HasValue && (includeViewer || _realms.RequiresSession) ? viewer : null;
                try {
                    T result = await read(id, session);
                    token.ThrowIfCancellationRequested();
                    if (_realms.Revision == revision && _realms.Session == viewer) {
                        return result;
                    }
                } catch (GeneratedApiException ex) {
                    token.ThrowIfCancellationRequested();
                    if (_realms.Revision != revision || _realms.Session != viewer) {
                        continue;
                    }

                    bool expired = session != null && ex.StatusCode == 401;
                    bool missing = ex.StatusCode == 404 && ex.Response?.IndexOf("Realm not found", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool unavailable = ppv3 && (ex.StatusCode == 401 || ex.StatusCode == 403 || missing);
                    if (!expired && !unavailable) {
                        throw;
                    }
                    _realms.Revoke(sessionExpired: expired);
                }
            }
        }

        public async Task<LeaderboardSnapshot> GetLeaderboard(LeaderboardQuery query, CancellationToken cancellationToken) {
            Task<LeaderboardDetails> leaderboardTask = GetLeaderboardDetails(query, cancellationToken);
            Task<LeaderboardScoresSnapshot> scoresTask = GetLeaderboardScoresOrEmpty(query, cancellationToken);

            await Task.WhenAll(leaderboardTask, scoresTask);

            LeaderboardScoresSnapshot scores = scoresTask.Result;
            return new LeaderboardSnapshot {
                Leaderboard = leaderboardTask.Result,
                Scores = scores.Scores,
                PlayerScore = scores.PlayerScore
            };
        }

        private async Task<LeaderboardScoresSnapshot> GetLeaderboardScoresOrEmpty(LeaderboardQuery query, CancellationToken cancellationToken) {
            try {
                return await GetLeaderboardScores(query, cancellationToken);
            } catch (GeneratedApiException ex) when (IsNoPlayerScoreResponse(query, ex)) {
                return new LeaderboardScoresSnapshot();
            }
        }

        private static string GetHttpErrorMessage(HttpErrorException exception) {
            if (exception.scoreSaberError != null && !string.IsNullOrEmpty(exception.scoreSaberError.ErrorMessage)) {
                return exception.scoreSaberError.ErrorMessage;
            }

            if (exception.scoreSaberError != null && !string.IsNullOrEmpty(exception.scoreSaberError.Message)) {
                return exception.scoreSaberError.Message;
            }

            return "ScoreSaber upload failed";
        }

        private static bool IsNoPlayerScoreResponse(LeaderboardQuery query, GeneratedApiException exception) {
            if (query.Scope != LeaderboardQueryScope.AroundPlayer || exception.StatusCode != 404) {
                return false;
            }

            string errorText = $"{exception.Response} {exception.Message}";
            return errorText.IndexOf("hasn't set a score", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public async Task<LeaderboardDetails> GetLeaderboardDetails(LeaderboardQuery query, CancellationToken cancellationToken) {
            LeaderboardResponse response = await ReadRealm((id, session) => _client.GetLeaderboardAsync(
                query.SongHash,
                query.GameMode,
                query.Difficulty,
                id,
                session?.SessionId,
                session?.SessionKey,
                cancellationToken), cancellationToken);

            return GeneratedModelMapper.ToDomain(response);
        }

        public async Task<PPCurve> GetPPCurve(LeaderboardDetails leaderboard, CancellationToken cancellationToken) {
            RealmPPCurveResponse response = await ReadRealm((id, session) => _client.GetRealmPPCurveAsync(
                id ?? leaderboard.RealmId,
                leaderboard.Id,
                session?.SessionId,
                session?.SessionKey,
                cancellationToken), cancellationToken);

            return GeneratedModelMapper.ToDomain(response, leaderboard);
        }

        public Task<MapDetailsResponse> GetMapById(int mapId, CancellationToken cancellationToken) {
            return ReadRealm((id, session) => _client.GetMapByIdAsync(mapId, id, session?.SessionId, session?.SessionKey, cancellationToken), cancellationToken);
        }

        public Task<MapDetailsResponse> GetMapByHash(string hash, CancellationToken cancellationToken) {
            return ReadRealm((id, session) => _client.GetMapByHashAsync(hash, id, session?.SessionId, session?.SessionKey, cancellationToken), cancellationToken);
        }

        public async Task<PagedResult<PlayerSummary>> GetPlayers(PlayerListQuery query, CancellationToken cancellationToken) {
            PlayerListResponse response = await ReadRealm((id, session) => _client.GetPlayersAsync(
                query.Page,
                query.Limit,
                GetCountries(query),
                GetPlayerScope(query.Scope),
                string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(),
                id,
                includeInactive: null,
                live: null,
                sort: null,
                sortDirection: null,
                pivot: GetPlayerPivot(query.Scope),
                x_session_id: GetSessionId(session),
                x_session_key: GetSessionKey(session),
                cancellationToken: cancellationToken), cancellationToken, includeViewer: true);

            return new PagedResult<PlayerSummary> {
                Items = response.Data.Select(player => GeneratedModelMapper.ToDomain(player)).ToList(),
                Metadata = GeneratedModelMapper.ToDomain(response.Metadata)
            };
        }

        public async Task<PlayerProfile> GetPlayerProfile(string playerId, CancellationToken cancellationToken, bool full = true) {
            if (full) {
                PlayerProfileResponse response = await ReadRealm((id, session) =>
                    _client.GetPlayerAsync(playerId, id, session?.SessionId, session?.SessionKey, cancellationToken), cancellationToken);
                return GeneratedModelMapper.ToDomain(response);
            }

            PlayerBasicProfileResponse basicResponse = await ReadRealm((id, session) =>
                _client.GetPlayerBasicAsync(playerId, id, session?.SessionId, session?.SessionKey, cancellationToken), cancellationToken);
            return GeneratedModelMapper.ToDomain(basicResponse);
        }

        public async Task<PagedResult<PlayerPlay>> GetPlayerPlays(string playerId, PlayerPlaysTab tab, int page, int limit, CancellationToken cancellationToken, string search = null) {
            PlayerScoresResponse response = await ReadRealm((id, session) => _client.GetPlayerScoresAsync(
                playerId,
                page,
                limit,
                tab == PlayerPlaysTab.Top ? Sort3.Top : Sort3.Recent,
                search: string.IsNullOrWhiteSpace(search) ? null : search.Trim(),
                personalBest: tab == PlayerPlaysTab.All ? "all" : "true",
                realmId: id,
                x_session_id: session?.SessionId,
                x_session_key: session?.SessionKey,
                cancellationToken: cancellationToken), cancellationToken);

            return new PagedResult<PlayerPlay> {
                Items = response.Data.Select(play => GeneratedModelMapper.ToDomain(play)).ToList(),
                Metadata = GeneratedModelMapper.ToDomain(response.Metadata)
            };
        }

        public async Task<PagedResult<PlayerPlay>> GetPlayerLeaderboardPlays(string playerId, int leaderboardId, int page, int limit, CancellationToken cancellationToken) {
            PlayerScoresResponse response = await ReadRealm((id, session) => _client.GetPlayerScoresAsync(
                playerId,
                page,
                limit,
                Sort3.Recent,
                personalBest: "all",
                leaderboardId: leaderboardId,
                realmId: id,
                x_session_id: session?.SessionId,
                x_session_key: session?.SessionKey,
                cancellationToken: cancellationToken), cancellationToken);

            return new PagedResult<PlayerPlay> {
                Items = response.Data.Select(play => GeneratedModelMapper.ToDomain(play)).ToList(),
                Metadata = GeneratedModelMapper.ToDomain(response.Metadata)
            };
        }

        public Task<ScoreStatsResponse> GetScoreStats(int scoreId, CancellationToken cancellationToken) => _client.GetScoreStatsAsync(scoreId, cancellationToken);

        public async Task<byte[]> DownloadReplay(int scoreId, CancellationToken cancellationToken) {
            using (FileResponse response = await _client.DownloadReplayAsync(scoreId, cancellationToken)) {
                using (var memoryStream = new MemoryStream()) {
                    await response.Stream.CopyToAsync(memoryStream, 81920, cancellationToken);
                    return memoryStream.ToArray();
                }
            }
        }

        public async Task<bool> AddStoredSaber(GameSession session, string name, string sha256) {
            try {
                await _client.AddStoredSaberAsync(sha256, new AddStoredSaberRequest { Name = name }, session.SessionId, session.SessionKey);
                return true;
            } catch (GeneratedApiException ex) when (ex.StatusCode == 404) {
                return false;
            } catch (GeneratedApiException ex) when (ex.StatusCode == 400) {
                throw new ScoreSaberRejectedException(MapError(ex).Message, ex);
            }
        }

        public async Task UploadSaber(GameSession session, string name, byte[] saber) {
            var form = new WWWForm();
            form.AddField("name", name);
            form.AddBinaryData("saber", saber, "upload.saber", "application/octet-stream");

            try {
                await _http.PostAsync("/api/v2/sabers", form, new Dictionary<string, string> {
                    { "x-session-id", session.SessionId },
                    { "x-session-key", session.SessionKey }
                });
            } catch (HttpErrorException ex) when (ex.statusCode == 400) {
                throw new ScoreSaberRejectedException(GetHttpErrorMessage(ex), ex);
            } catch (HttpErrorException ex) {
                throw new InvalidOperationException(GetHttpErrorMessage(ex), ex);
            }
        }

        public Task<List<LivePlayerTournamentSummary>> ListLivePlayerTournaments(GameSession session, CancellationToken cancellationToken) {
            return _client.ListLivePlayerTournamentsAsync(GetSessionKey(session), GetSessionId(session), cancellationToken);
        }

        public Task<List<LivePlayerRoomSummary>> ListLivePlayerRooms(string tournamentId, GameSession session, CancellationToken cancellationToken) {
            return _client.ListLivePlayerRoomsAsync(tournamentId, GetSessionKey(session), GetSessionId(session), cancellationToken);
        }

        public Task<LivePlayerRoomDetails> GetLivePlayerRoom(string tournamentId, string matchId, GameSession session, CancellationToken cancellationToken) {
            return _client.GetLivePlayerRoomAsync(tournamentId, matchId, GetSessionKey(session), GetSessionId(session), cancellationToken);
        }

        public Task<LivePlayerRoomDetails> GetLivePlayerRoomByInviteCode(string inviteCode, GameSession session, CancellationToken cancellationToken) {
            return _client.GetLivePlayerRoomByInviteCodeAsync(inviteCode, GetSessionKey(session), GetSessionId(session), cancellationToken);
        }

        public void Dispose() {
            _httpClient.Dispose();
        }

        private async Task<LeaderboardScoresSnapshot> GetLeaderboardScores(LeaderboardQuery query, CancellationToken cancellationToken) {
            LeaderboardScoresResponse response = await ReadRealm((id, session) => _client.GetLeaderboardScoresAsync(
                query.SongHash,
                query.GameMode,
                query.Difficulty,
                query.Page,
                query.Limit,
                GetLeaderboardPivot(query.Scope),
                GetLeaderboardScope(query),
                GetQueryFlag(query.HideNoArrows),
                null,
                null,
                null,
                id,
                GetIncludePlayerScore(session),
                GetSessionId(session),
                GetSessionKey(session),
                cancellationToken), cancellationToken, includeViewer: true);

            return new LeaderboardScoresSnapshot {
                Scores = new PagedResult<LeaderboardScore> {
                    Items = response.Data.Select(score => GeneratedModelMapper.ToDomain(score)).ToList(),
                    Metadata = GeneratedModelMapper.ToDomain(response.Metadata)
                },
                PlayerScore = GeneratedModelMapper.ToDomain(response.PlayerScore)
            };
        }

        private static ScoreUploadResult ErrorUploadResult(string message, string errorMessage) {
            return new ScoreUploadResult {
                Status = ScoreUploadStatus.Error,
                Message = message,
                Error = ScoreSaberApiError.FromMessage(errorMessage)
            };
        }

        private static Pivot? GetLeaderboardPivot(LeaderboardQueryScope scope) {
            switch (scope) {
                case LeaderboardQueryScope.AroundPlayer:
                    return Pivot.Player;
                case LeaderboardQueryScope.Friends:
                    return Pivot.Friends;
                default:
                    return null;
            }
        }

        private static string GetLeaderboardScope(LeaderboardQuery query) {
            switch (query.Scope) {
                case LeaderboardQueryScope.Country:
                    return "country";
                case LeaderboardQueryScope.Region:
                    return "region";
                case LeaderboardQueryScope.Countries:
                    return query.Countries;
                default:
                    return null;
            }
        }

        private static Pivot2? GetPlayerPivot(PlayerQueryScope scope) {
            switch (scope) {
                case PlayerQueryScope.AroundPlayer:
                    return Pivot2.Player;
                case PlayerQueryScope.Friends:
                    return Pivot2.Friends;
                default:
                    return null;
            }
        }

        private static Scope? GetPlayerScope(PlayerQueryScope scope) {
            switch (scope) {
                case PlayerQueryScope.Country:
                    return Scope.Country;
                case PlayerQueryScope.Region:
                    return Scope.Region;
                default:
                    return null;
            }
        }

        private static string GetCountries(PlayerListQuery query) {
            return query.Scope == PlayerQueryScope.Countries ? query.Countries : null;
        }

        private static string GetSessionId(GameSession session) {
            return session != null && session.IsAuthenticated ? session.SessionId : null;
        }

        private static string GetSessionKey(GameSession session) {
            return session != null && session.IsAuthenticated ? session.SessionKey : null;
        }

        private static string GetIncludePlayerScore(GameSession session) {
            return GetQueryFlag(session != null && session.IsAuthenticated);
        }

        private static string GetQueryFlag(bool enabled) {
            return enabled ? "true" : null;
        }

        private static ScoreSaberApiError MapError(GeneratedApiException exception) {
            return new ScoreSaberApiError {
                StatusCode = exception.StatusCode,
                RawBody = exception.Response ?? string.Empty,
                Message = !string.IsNullOrEmpty(exception.Response) ? exception.Response : exception.Message
            };
        }

        private class LeaderboardScoresSnapshot {
            internal PagedResult<LeaderboardScore> Scores { get; set; } = new PagedResult<LeaderboardScore>();
            internal LeaderboardScore PlayerScore { get; set; }
        }
    }
}
