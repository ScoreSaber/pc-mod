using ScoreSaber.Core;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.LocalPlays.Domain;
using ScoreSaber.Features.LocalPlays.Services;
using ScoreSaber.Features.Realms;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace ScoreSaber.Features.Leaderboards.Services {
    internal class LeaderboardScreenSession : IDisposable {
        internal event Action<LeaderboardScreenState> StateChanged;

        private readonly LeaderboardScreenLoader _leaderboardLoader;
        private readonly LocalPlayStore _localPlayStore;
        private readonly RealmSelection _realms;

        private BeatmapKey? _beatmapKey;
        private LeaderboardScreenScope _scope = LeaderboardScreenScope.Global;
        private bool _viewingPlayerPlays;
        private PlayerPlaysViewOptions _playerPlaysOptions = PlayerPlaysViewOptions.Default;
        private LeaderboardScreenState _state = LeaderboardScreenState.Loading();
        private int _page = 1;
        private CancellationTokenSource _refreshCancellation;

        internal PlayerPlaysViewOptions PlayerPlaysOptions => _playerPlaysOptions;

        private bool IsViewingPlayerPlays => _scope == LeaderboardScreenScope.AroundPlayer && _viewingPlayerPlays;

        public LeaderboardScreenSession(
            LeaderboardScreenLoader leaderboardLoader,
            RealmSelection realms,
            LocalPlayStore localPlayStore) {
            _realms = realms;
            _realms.Changed += RefreshFromFirstPage;
            _leaderboardLoader = leaderboardLoader;
            _localPlayStore = localPlayStore;
            _localPlayStore.PlaySaved += HandleLocalPlaySaved;
        }

        internal void SetBeatmap(BeatmapKey beatmapKey) {
            if (!ScoreSaberBeatmapKey.IsSupported(beatmapKey)) {
                ClearBeatmap();
                return;
            }

            bool beatmapChanged = !_beatmapKey.HasValue || !_beatmapKey.Value.Equals(beatmapKey);
            _beatmapKey = beatmapKey;
            if (beatmapChanged) {
                _leaderboardLoader.InvalidatePlayerPlaysCache();
            }
            _page = 1;
            Refresh();
        }

        internal void ClearBeatmap() {
            _beatmapKey = null;
            _leaderboardLoader.InvalidatePlayerPlaysCache();
            _page = 1;
            CancelRefresh();
        }

        internal void SelectScope(LeaderboardScreenScope scope) {
            _scope = scope;
            _page = 1;
            Refresh();
        }

        internal void TogglePlayerPlays() {
            if (_scope != LeaderboardScreenScope.AroundPlayer) {
                return;
            }

            _viewingPlayerPlays = !_viewingPlayerPlays;
            if (_viewingPlayerPlays) {
                _leaderboardLoader.InvalidatePlayerPlaysCache();
            }

            _page = 1;
            Refresh();
        }

        internal void TogglePlayerPlaysSort(PlayerPlaysSortField field) {
            bool descending = _playerPlaysOptions.SortField == field ? !_playerPlaysOptions.SortDescending : true;
            _playerPlaysOptions = new PlayerPlaysViewOptions(field, descending, _playerPlaysOptions.Filter);
            if (!IsViewingPlayerPlays) {
                return;
            }

            _page = 1;
            ApplyPlayerPlaysOptionsOrRefresh();
        }

        internal void SetPlayerPlaysFilter(PlayerPlaysFilter filter) {
            if (_playerPlaysOptions.Filter.Equals(filter)) {
                return;
            }

            _playerPlaysOptions = new PlayerPlaysViewOptions(_playerPlaysOptions.SortField, _playerPlaysOptions.SortDescending, filter);
            if (!IsViewingPlayerPlays) {
                return;
            }

            _page = 1;
            ApplyPlayerPlaysOptionsOrRefresh();
        }

        internal void PageUp() {
            if (_page <= 1 || !_state.CanPageUp) {
                return;
            }

            _page--;
            if (IsViewingPlayerPlays) {
                ApplyPlayerPlaysOptionsOrRefresh();
                return;
            }

            Refresh();
        }

        internal void PageDown() {
            if ((_scope == LeaderboardScreenScope.AroundPlayer && !_viewingPlayerPlays) || !_state.CanPageDown) {
                return;
            }

            _page++;
            if (IsViewingPlayerPlays) {
                ApplyPlayerPlaysOptionsOrRefresh();
                return;
            }

            Refresh();
        }

        internal void RefreshFromFirstPage() {
            _leaderboardLoader.InvalidatePlayerPlaysCache();
            _page = 1;
            Refresh();
        }

        private void ApplyPlayerPlaysOptionsOrRefresh() {
            if (_beatmapKey.HasValue
                && _leaderboardLoader.TryBuildCachedPlayerPlaysState(_beatmapKey.Value, _page, _playerPlaysOptions, out LeaderboardScreenState cachedState)) {
                CancelRefresh();
                SetState(cachedState);
                return;
            }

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

            bool viewingPlayerPlays = IsViewingPlayerPlays;
            SetState(LeaderboardScreenState.Loading(_scope, viewingPlayerPlays, _playerPlaysOptions));

            try {
                LeaderboardScreenState state = await _leaderboardLoader.Load(_beatmapKey.Value, _scope, _page, viewingPlayerPlays, _playerPlaysOptions, cancellationToken);
                if (cancellationToken.IsCancellationRequested) {
                    return;
                }

                SetState(state);
            } catch (OperationCanceledException) {
            } catch (Exception) when (cancellationToken.IsCancellationRequested) {
            } catch (Exception ex) {
                Plugin.Log.Error($"Failed to load LeaderboardCore ScoreSaber leaderboard: {ex}");
                SetState(LeaderboardScreenState.Failed(LeaderboardScreenStatus.Error, "Failed to load leaderboard", scope: _scope, viewingPlayerPlays: viewingPlayerPlays, playerPlaysOptions: _playerPlaysOptions));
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

        private void HandleLocalPlaySaved(LocalPlayRecord record) {
            if (record == null) {
                return;
            }

            RefreshAfterLocalPlaySaved(record).RunTask();
        }

        private async Task RefreshAfterLocalPlaySaved(LocalPlayRecord record) {
            await IPA.Utilities.UnityGame.SwitchToMainThreadAsync();
            _leaderboardLoader.InvalidatePlayerPlaysCache();
            if (!IsViewingPlayerPlays || !_beatmapKey.HasValue) {
                return;
            }

            BeatmapKey currentKey = _beatmapKey.Value;
            if (!ScoreSaberBeatmapKey.TryGetSongHash(currentKey, out string songHash)) {
                return;
            }

            int difficulty = ScoreSaberBeatmapKey.ToDifficultyRating(currentKey);
            string gameMode = ScoreSaberBeatmapKey.ToGameMode(currentKey);
            if (string.Equals(songHash, record.SongHash, StringComparison.OrdinalIgnoreCase)
                && difficulty == record.Difficulty
                && string.Equals(gameMode, record.GameMode, StringComparison.OrdinalIgnoreCase)) {
                RefreshFromFirstPage();
            }
        }

        public void Dispose() {
            _realms.Changed -= RefreshFromFirstPage;
            _localPlayStore.PlaySaved -= HandleLocalPlaySaved;
            CancelRefresh();
        }
    }
}
