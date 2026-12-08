using ScoreSaber.Core;
using ScoreSaber.Features.Leaderboards.Domain;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace ScoreSaber.Features.Leaderboards.Services {
    internal class LeaderboardScreenSession : IDisposable {
        internal event Action<LeaderboardScreenState> StateChanged;

        private readonly LeaderboardScreenLoader _leaderboardLoader;

        private BeatmapKey? _beatmapKey;
        private LeaderboardScreenScope _scope = LeaderboardScreenScope.Global;
        private LeaderboardScreenState _state = LeaderboardScreenState.Loading();
        private int _page = 1;
        private CancellationTokenSource _refreshCancellation;

        public LeaderboardScreenSession(
            LeaderboardScreenLoader leaderboardLoader) {
            _leaderboardLoader = leaderboardLoader;
        }

        internal void SetBeatmap(BeatmapKey beatmapKey) {
            if (!ScoreSaberBeatmapKey.IsSupported(beatmapKey)) {
                ClearBeatmap();
                return;
            }

            _beatmapKey = beatmapKey;
            _page = 1;
            Refresh();
        }

        internal void ClearBeatmap() {
            _beatmapKey = null;
            _page = 1;
            CancelRefresh();
        }

        internal void SelectScope(LeaderboardScreenScope scope) {
            _scope = scope;
            _page = 1;
            Refresh();
        }

        internal void PageUp() {
            if (_page <= 1 || !_state.CanPageUp) {
                return;
            }

            _page--;
            Refresh();
        }

        internal void PageDown() {
            if (_scope == LeaderboardScreenScope.AroundPlayer || !_state.CanPageDown) {
                return;
            }

            _page++;
            Refresh();
        }

        internal void RefreshFromFirstPage() {
            _page = 1;
            Refresh();
        }

        private void Refresh() => LoadCurrent().RunTask();

        private async Task LoadCurrent() {
            if (!_beatmapKey.HasValue) {
                return;
            }

            CancelRefresh();
            _refreshCancellation = new CancellationTokenSource();
            CancellationToken cancellationToken = _refreshCancellation.Token;

            SetState(LeaderboardScreenState.Loading());

            try {
                LeaderboardScreenState state = await _leaderboardLoader.Load(_beatmapKey.Value, _scope, _page, cancellationToken);
                if (cancellationToken.IsCancellationRequested) {
                    return;
                }

                SetState(state);
            } catch (OperationCanceledException) {
            } catch (Exception) when (cancellationToken.IsCancellationRequested) {
            } catch (Exception ex) {
                Plugin.Log.Error($"Failed to load LeaderboardCore ScoreSaber leaderboard: {ex}");
                SetState(LeaderboardScreenState.Failed(LeaderboardScreenStatus.Error, "Failed to load leaderboard"));
            }
        }

        private void SetState(LeaderboardScreenState state) {
            _state = state;
            StateChanged?.Invoke(state);
        }

        private void CancelRefresh() {
            _refreshCancellation?.Cancel();
            _refreshCancellation?.Dispose();
            _refreshCancellation = null;
        }

        public void Dispose() {
            CancelRefresh();
        }
    }
}
