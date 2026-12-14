using ScoreSaber.Core.Api;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Realms;
using ScoreSaber.Core;
using System;
using System.Threading;
using System.Threading.Tasks;
using Zenject;
using GeneratedApiException = ScoreSaber.Core.Api.Generated.ApiException;

namespace ScoreSaber.Features.Players.Services {
    internal class LocalPlayerPanelSession : IInitializable, IDisposable {
        private const int RefreshIntervalMilliseconds = 240000;

        internal event Action<LocalPlayerPanelState> StateChanged;
        internal event Action<string> RefreshFailed;

        private readonly GameSessionService _gameSessionService;
        private readonly IScoreSaberApiClient _apiClient;
        private readonly RealmSelection _realms;

        private CancellationTokenSource _refreshLoopCancellation;
        private CancellationTokenSource _refreshCancellation;
        private bool _disposed;

        internal LocalPlayerPanelState CurrentState { get; private set; } = LocalPlayerPanelState.Loading;

        public LocalPlayerPanelSession(GameSessionService gameSessionService, IScoreSaberApiClient apiClient, RealmSelection realms) {
            _realms = realms;
            _gameSessionService = gameSessionService;
            _apiClient = apiClient;
        }

        public void Initialize() {
            if (_disposed) {
                return;
            }

            _gameSessionService.LoginStatusChanged += GameSessionServiceLoginStatusChanged;
            _realms.Changed += RealmChanged;
            if (_gameSessionService.Status == GameSessionService.LoginStatus.Success) {
                StartRefreshLoop();
            }
        }

        private void RealmChanged() => Refresh(_refreshLoopCancellation?.Token ?? CancellationToken.None, clearPlayer: true).RunTask();

        internal Task Refresh() {
            if (_disposed) {
                return Task.CompletedTask;
            }

            return Refresh(_refreshLoopCancellation?.Token ?? CancellationToken.None);
        }

        internal void ApplyCurrentSettings() {
            if (!_disposed) {
                StateChanged?.Invoke(CurrentState);
            }
        }

        private void GameSessionServiceLoginStatusChanged(GameSessionService.LoginStatus loginStatus, string status) {
            if (_disposed) {
                return;
            }

            if (loginStatus == GameSessionService.LoginStatus.Success) {
                StartRefreshLoop();
                return;
            }

            if (loginStatus == GameSessionService.LoginStatus.Error) {
                _refreshCancellation?.Cancel();
                Publish(LocalPlayerPanelState.Unavailable());
            }
        }

        private void StartRefreshLoop() {
            if (_disposed || _refreshLoopCancellation != null) {
                return;
            }

            _refreshLoopCancellation = new CancellationTokenSource();
            RefreshLoop(_refreshLoopCancellation.Token).RunTask();
        }

        private async Task RefreshLoop(CancellationToken cancellationToken) {
            try {
                while (!cancellationToken.IsCancellationRequested) {
                    await Refresh(cancellationToken);
                    await Task.Delay(RefreshIntervalMilliseconds, cancellationToken);
                }
            } catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
            }
        }

        private async Task Refresh(CancellationToken cancellationToken, bool clearPlayer = false) {
            if (_disposed || cancellationToken.IsCancellationRequested) {
                return;
            }

            _refreshCancellation?.Cancel();
            _refreshCancellation?.Dispose();
            _refreshCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            CancellationToken refreshToken = _refreshCancellation.Token;

            if (clearPlayer || CurrentState.Player == null) {
                Publish(LocalPlayerPanelState.Loading);
            }

            try {
                PlayerProfile player = await GetLocalPlayerProfile(refreshToken);
                if (!refreshToken.IsCancellationRequested && !_disposed) {
                    Publish(player != null ? LocalPlayerPanelState.Loaded(player) : LocalPlayerPanelState.Unavailable());
                }
            } catch (Exception) when (refreshToken.IsCancellationRequested || _disposed) {
            } catch (GeneratedApiException ex) when (ex.StatusCode == 404) {
                Publish(LocalPlayerPanelState.Unavailable("Welcome to ScoreSaber! Set a score to create a profile"));
            } catch (Exception ex) {
                Plugin.Log.Error($"Failed to update local player ranking {ex}");
                RefreshFailed?.Invoke("Failed to update local player ranking");
                if (CurrentState.Player == null) {
                    Publish(LocalPlayerPanelState.Unavailable());
                }
            }
        }

        private async Task<PlayerProfile> GetLocalPlayerProfile(CancellationToken cancellationToken) {
            await ScoreSaber.Core.TaskExtensions.WaitUntil(
                () => _gameSessionService.Status == GameSessionService.LoginStatus.Success
                    || _gameSessionService.Status == GameSessionService.LoginStatus.Error,
                cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            if (_gameSessionService.Status != GameSessionService.LoginStatus.Success || _gameSessionService.LocalPlayerInfo == null) {
                return null;
            }

            string playerId = _gameSessionService.LocalPlayerInfo.playerId;
            return await _apiClient.GetPlayerProfile(playerId, cancellationToken);
        }

        private void Publish(LocalPlayerPanelState state) {
            if (_disposed) {
                return;
            }

            CurrentState = state;
            StateChanged?.Invoke(state);
        }

        public void Dispose() {
            if (_disposed) {
                return;
            }

            _disposed = true;
            _gameSessionService.LoginStatusChanged -= GameSessionServiceLoginStatusChanged;
            _realms.Changed -= RealmChanged;
            _refreshLoopCancellation?.Cancel();
            _refreshLoopCancellation?.Dispose();
            _refreshLoopCancellation = null;
            _refreshCancellation?.Cancel();
            _refreshCancellation?.Dispose();
            _refreshCancellation = null;
        }
    }
}
