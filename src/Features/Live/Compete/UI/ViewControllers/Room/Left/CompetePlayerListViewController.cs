using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using BeatSaberMarkupLanguage.ViewControllers;
using HMUI;
using ScoreSaber.Core;
using ScoreSaber.Features.Live.Compete.Domain;
using ScoreSaber.Features.Live.Compete.UI.Cells;
using ScoreSaber.Features.Players.Profile;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using Zenject;

namespace ScoreSaber.Features.Live.Compete.UI.ViewControllers.Room.Left {
    [HotReload]
    internal class CompetePlayerListViewController : BSMLAutomaticViewController {
        private const float ScrollbarWidth = 8f;
        private static readonly CompeteTeam FallbackTeamOne = new CompeteTeam("team1", "Team 1");
        private static readonly CompeteTeam FallbackTeamTwo = new CompeteTeam("team2", "Team 2");

        [UIComponent("player-list")]
        private readonly CustomCellListTableData _playerList = null;

        [UIComponent("team-one-player-list")]
        private readonly CustomCellListTableData _teamOnePlayerList = null;

        [UIComponent("team-two-player-list")]
        private readonly CustomCellListTableData _teamTwoPlayerList = null;

        [UIComponent("profile-modal")]
        private readonly ProfileDetailView _profileDetailView = null;

        [UIValue("players")]
        private readonly List<object> _players = new List<object>();

        [UIValue("team-one-players")]
        private readonly List<object> _teamOnePlayers = new List<object>();

        [UIValue("team-two-players")]
        private readonly List<object> _teamTwoPlayers = new List<object>();

        private DiContainer _container;
        private CompeteTeam _teamOne = FallbackTeamOne;
        private CompeteTeam _teamTwo = FallbackTeamTwo;
        private bool _hasPlayers;
        private bool _teamMode;

        [Inject]
        private void Construct(DiContainer container) {
            _container = container;
        }

        private bool hasPlayers {
            get => _hasPlayers;
            set {
                if (_hasPlayers == value) {
                    return;
                }

                _hasPlayers = value;
                NotifyPropertyChanged(nameof(playersEmpty));
                NotifyPropertyChanged(nameof(regularPlayersVisible));
                NotifyPropertyChanged(nameof(teamPlayersVisible));
            }
        }

        [UIValue("players-empty")]
        private bool playersEmpty => !hasPlayers;

        [UIValue("regular-players-visible")]
        private bool regularPlayersVisible => hasPlayers && !_teamMode;

        [UIValue("team-players-visible")]
        private bool teamPlayersVisible => hasPlayers && _teamMode;

        [UIValue("team-one-name")]
        private string teamOneName => _teamOne.Name;

        [UIValue("team-two-name")]
        private string teamTwoName => _teamTwo.Name;

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling) {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            ReloadPlayers();
            MoveTeamOneScrollbarToLeft();
        }

        protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling) {
            _profileDetailView?.Hide(false);
            base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
        }

        [UIAction("#post-parse")]
        private void Parsed() {
            if (_profileDetailView != null) {
                _container.Inject(_profileDetailView);
            }
        }

        internal void SetRoom(CompeteRoom room) {
            bool nextTeamMode = room.PlayerListMode == CompetePlayerListMode.Teams;
            CompeteTeam nextTeamOne = room.Teams.Count > 0 ? room.Teams[0] : FallbackTeamOne;
            CompeteTeam nextTeamTwo = room.Teams.Count > 1 ? room.Teams[1] : FallbackTeamTwo;
            CompetePlayer[] nextPlayers = room.Players.Where(player => player.IsActive).ToArray();
            CompetePlayer[] nextRegularPlayers = nextTeamMode ? Array.Empty<CompetePlayer>() : nextPlayers;
            CompetePlayer[] nextTeamOnePlayers = nextTeamMode
                ? nextPlayers.Where(player => player.TeamId == nextTeamOne.Id).ToArray()
                : Array.Empty<CompetePlayer>();
            CompetePlayer[] nextTeamTwoPlayers = nextTeamMode
                ? nextPlayers.Where(player => player.TeamId != nextTeamOne.Id).ToArray()
                : Array.Empty<CompetePlayer>();

            bool needsReload = _teamMode != nextTeamMode ||
                _teamOne.Id != nextTeamOne.Id ||
                _teamTwo.Id != nextTeamTwo.Id;

            if (!needsReload) {
                needsReload =
                    !UpdatePlayerCells(_players, nextRegularPlayers) ||
                    !UpdatePlayerCells(_teamOnePlayers, nextTeamOnePlayers) ||
                    !UpdatePlayerCells(_teamTwoPlayers, nextTeamTwoPlayers);
            }

            _teamMode = nextTeamMode;
            _teamOne = nextTeamOne;
            _teamTwo = nextTeamTwo;

            if (needsReload) {
                RebuildPlayerCells(nextRegularPlayers, nextTeamOnePlayers, nextTeamTwoPlayers);
            }

            hasPlayers = nextPlayers.Length > 0;
            NotifyPropertyChanged(nameof(regularPlayersVisible));
            NotifyPropertyChanged(nameof(teamPlayersVisible));
            NotifyPropertyChanged(nameof(teamOneName));
            NotifyPropertyChanged(nameof(teamTwoName));

            if (needsReload) {
                ReloadPlayers();
            }
        }

        private void RebuildPlayerCells(IReadOnlyList<CompetePlayer> players, IReadOnlyList<CompetePlayer> teamOnePlayers, IReadOnlyList<CompetePlayer> teamTwoPlayers) {
            _players.Clear();
            _teamOnePlayers.Clear();
            _teamTwoPlayers.Clear();

            AddPlayerCells(_players, players);
            AddPlayerCells(_teamOnePlayers, teamOnePlayers);
            AddPlayerCells(_teamTwoPlayers, teamTwoPlayers);
        }

        private void AddPlayerCells(List<object> target, IEnumerable<CompetePlayer> players) {
            foreach (CompetePlayer player in players) {
                target.Add(new CompetePlayerCell(player, playerId => ShowProfile(playerId).RunTask()));
            }
        }

        private static bool UpdatePlayerCells(List<object> cells, IReadOnlyList<CompetePlayer> players) {
            if (cells.Count != players.Count) {
                return false;
            }

            for (int i = 0; i < players.Count; i++) {
                if (!(cells[i] is CompetePlayerCell cell) || !cell.Matches(players[i])) {
                    return false;
                }
            }

            for (int i = 0; i < players.Count; i++) {
                ((CompetePlayerCell)cells[i]).Update(players[i]);
            }

            return true;
        }

        private void ReloadPlayers() {
            ReloadList(_playerList, _players);
            ReloadList(_teamOnePlayerList, _teamOnePlayers);
            ReloadList(_teamTwoPlayerList, _teamTwoPlayers);
            MoveTeamOneScrollbarToLeft();
        }

        private static void ReloadList(CustomCellListTableData list, List<object> players) {
            if (list == null) {
                return;
            }

            list.SetData(players);
            list.GetTableView().ReloadData();
            list.GetTableView().ClearSelection();
        }

        private void MoveTeamOneScrollbarToLeft() {
            if (_teamOnePlayerList == null) {
                return;
            }

            VerticalScrollIndicator indicator = _teamOnePlayerList.GetComponentInChildren<VerticalScrollIndicator>(true);
            RectTransform scrollbar = indicator == null ? null : indicator.transform.parent as RectTransform;
            if (scrollbar == null) {
                return;
            }

            scrollbar.anchorMin = new Vector2(0f, 0f);
            scrollbar.anchorMax = new Vector2(0f, 1f);
            scrollbar.offsetMin = new Vector2(-ScrollbarWidth, 0f);
            scrollbar.offsetMax = Vector2.zero;
        }

        private Task ShowProfile(string playerId) {
            if (_profileDetailView == null || string.IsNullOrEmpty(playerId)) {
                return Task.CompletedTask;
            }

            _profileDetailView.Show();
            return _profileDetailView.ShowProfile(playerId);
        }

    }
}
