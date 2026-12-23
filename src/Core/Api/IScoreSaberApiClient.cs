using ScoreSaber.Core.Api.Paging;
using ScoreSaber.Core.Api.Generated;
using ScoreSaber.Features.CustomSabers.Domain;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.ScoreSubmission.Domain;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ScoreSaber.Core.Api {

    internal interface IScoreSaberApiClient {
        Task<GameAuthenticationResult> AuthenticateGame(GameAuthenticationRequest request, CancellationToken cancellationToken);
        Task<ScoreUploadResult> UploadScore(GameSession session, string uploadData, string uploadVersionHash, byte[] replay, PlayedSaber saber, CancellationToken cancellationToken);
        Task<List<RealmSummary>> GetRealms(GameSession session, CancellationToken cancellationToken);
        Task<LeaderboardSnapshot> GetLeaderboard(LeaderboardQuery query, CancellationToken cancellationToken);
        Task<LeaderboardDetails> GetLeaderboardDetails(LeaderboardQuery query, CancellationToken cancellationToken);
        Task<PPCurve> GetPPCurve(LeaderboardDetails leaderboard, CancellationToken cancellationToken);
        Task<MapDetailsResponse> GetMapById(int mapId, CancellationToken cancellationToken);
        Task<MapDetailsResponse> GetMapByHash(string hash, CancellationToken cancellationToken);
        Task<PagedResult<PlayerSummary>> GetPlayers(PlayerListQuery query, CancellationToken cancellationToken);
        Task<PlayerProfile> GetPlayerProfile(string playerId, CancellationToken cancellationToken, bool full = true);
        Task<byte[]> DownloadReplay(int scoreId, CancellationToken cancellationToken);
        Task<ScoreStatsResponse> GetScoreStats(int scoreId, CancellationToken cancellationToken);
        Task<PagedResult<PlayerPlay>> GetPlayerPlays(string playerId, PlayerPlaysTab tab, int page, int limit, CancellationToken cancellationToken, string search = null);
        Task<PagedResult<PlayerPlay>> GetPlayerLeaderboardPlays(string playerId, int leaderboardId, int page, int limit, CancellationToken cancellationToken);
        Task<bool> AddStoredSaber(GameSession session, string name, string sha256);
        Task UploadSaber(GameSession session, string name, byte[] saber);
        Task<List<LivePlayerTournamentSummary>> ListLivePlayerTournaments(GameSession session, CancellationToken cancellationToken);
        Task<List<LivePlayerRoomSummary>> ListLivePlayerRooms(string tournamentId, GameSession session, CancellationToken cancellationToken);
        Task<LivePlayerRoomDetails> GetLivePlayerRoom(string tournamentId, string matchId, GameSession session, CancellationToken cancellationToken);
        Task<LivePlayerRoomDetails> GetLivePlayerRoomByInviteCode(string inviteCode, GameSession session, CancellationToken cancellationToken);
    }
}
