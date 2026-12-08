using ScoreSaber.Core.Api;
using ScoreSaber.Core.Api.Paging;
using ScoreSaber.Features.Players.Domain;
using System.Threading;
using System.Threading.Tasks;

namespace ScoreSaber.Features.Players.Services {

    internal class GlobalPlayerQueryService {
        internal const int PageSize = 8;

        private readonly IScoreSaberApiClient _apiClient;
        private readonly GameSessionService _gameSessionService;

        public GlobalPlayerQueryService(IScoreSaberApiClient apiClient, GameSessionService gameSessionService) {
            _apiClient = apiClient;
            _gameSessionService = gameSessionService;
            Plugin.Log.Debug("GlobalPlayerQueryService Setup");
        }

        public async Task<GlobalPlayerPage> GetPlayerPage(GlobalPlayerScope scope, int page, CancellationToken cancellationToken, string search = null) {
            var query = new PlayerListQuery {
                Page = page,
                Limit = PageSize,
                Scope = scope switch {
                    GlobalPlayerScope.AroundPlayer => PlayerQueryScope.AroundPlayer,
                    GlobalPlayerScope.Friends => PlayerQueryScope.Friends,
                    GlobalPlayerScope.Country => PlayerQueryScope.Country,
                    GlobalPlayerScope.Region => PlayerQueryScope.Region,
                    _ => PlayerQueryScope.Global
                },
                Search = search ?? string.Empty
            };
            PagedResult<PlayerSummary> players = await _apiClient.GetPlayers(query, _gameSessionService.GameSession, cancellationToken);
            return new GlobalPlayerPage {
                Scope = scope,
                Page = page,
                TotalPages = players.Metadata.TotalPages,
                Players = players.Items.ToArray()
            };
        }
    }
}
