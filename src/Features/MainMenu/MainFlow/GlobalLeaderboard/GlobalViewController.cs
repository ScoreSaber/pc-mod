using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using HMUI;
using ScoreSaber.Core;
using ScoreSaber.Core.Configuration;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Core.Presentation.BSML;
using ScoreSaber.Features.Leaderboards.UI;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Players.Profile;
using ScoreSaber.Features.Players.Services;
using ScoreSaber.Features.Realms;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Zenject;

namespace ScoreSaber.Features.MainMenu.MainFlow.GlobalLeaderboard {
    [HotReload]
    internal class GlobalViewController : PagedListViewController<GlobalViewController.RankedPlayer, RankingsRowView> {
        private static readonly GlobalPlayerScope[] Scopes = {
            GlobalPlayerScope.Global,
            GlobalPlayerScope.AroundPlayer,
            GlobalPlayerScope.Friends,
            GlobalPlayerScope.Country
        };
        private static readonly string[] ScopeLabels = { "Global", "Around you", "Friends", "Country" };

        [UIComponent("profile-modal")]
        private readonly ProfileDetailView _profileDetailView = null;
        [UIComponent("realm-switcher")]
        private readonly RealmSwitcher _realmSwitcher = null;
        [UIComponent("faq-modal")]
        private readonly ModalView _faqModal = null;
        [UIComponent("search-keyboard")]
        private readonly ModalView _searchKeyboard = null;
        [UIComponent("search-button")]
        private readonly ScoreSaberButton _searchButton = null;
        [UIComponent("clear-search-button")]
        private readonly ScoreSaberButton _clearSearchButton = null;
        [UIComponent("filter-segments")]
        private readonly TextSegmentedControl _scopeSegments = null;
        [UIComponent("rankings-list")]
        private readonly CustomCellListTableData _rankingsList = null;
        [UIComponent("column-header")]
        private readonly RectTransform _columnHeader = null;

        private DiContainer _container;
        private GlobalPlayerQueryService _globalPlayerQueryService;
        private GameSessionService _gameSessionService;
        private RealmSelection _realms;
        private SettingsService _settings;
        private ScoreSaberUIMaterials _materials;
        private RemoteImageService _remoteImageService;
        private GlobalPlayerScope _scope;
        private string _searchQuery = string.Empty;
        private bool _pendingRefresh;

        internal event Action<string> PlayerScoresSelected;

        protected override CustomCellListTableData ListComponent => _rankingsList;
        protected override string EmptyMessage => HasSearch ? $"No players matching \"{_searchQuery}\"" : "No players here yet";
        protected override string ErrorMessage => "Couldn't load the rankings";
        protected override string LoadErrorLogPrefix => "Failed to load global leaderboard";

        [Inject]
        protected void Construct(
            DiContainer container,
            GlobalPlayerQueryService globalPlayerQueryService,
            GameSessionService gameSessionService,
            RealmSelection realms,
            SettingsService settings,
            ScoreSaberUIMaterials materials,
            RemoteImageService remoteImageService,
            UIAnimator animator) {

            _container = container;
            Animator = animator;
            _globalPlayerQueryService = globalPlayerQueryService;
            _gameSessionService = gameSessionService;
            _realms = realms;
            _realms.Changed += RealmChanged;
            _settings = settings;
            _materials = materials;
            _remoteImageService = remoteImageService;
        }

        [UIValue("search-query")]
        private string SearchQuery {
            get => _searchQuery;
            set { }
        }

        [UIValue("has-search")]
        private bool HasSearch => !string.IsNullOrWhiteSpace(_searchQuery);

        [UIValue("search-button-text")]
        private string SearchButtonText {
            get {
                if (!HasSearch) {
                    return "Search";
                }

                return _searchQuery.Length > 11 ? _searchQuery.Substring(0, 10) + "…" : _searchQuery;
            }
        }

        [UIAction("#post-parse")]
        private void Parsed() {
            SegmentedTabs.Configure(_scopeSegments, ScopeLabels, 3.1f, width: 74f, height: 5.2f);
            SegmentedTabs.AttachSearch(_scopeSegments, _searchButton, _clearSearchButton);
            RankingsRowView.CreateHeader(_columnHeader);

            InitializeList(RankingsRowView.RowHeight,
                row => row.Initialize(_remoteImageService, _materials, player => ShowProfile(player.Id), Animator),
                (row, ranked) => row.Bind(ranked.Player, ranked.Rank, ranked.Player.Id == _gameSessionService.LocalPlayerInfo?.playerId));

            _container.Inject(_profileDetailView);
            _container.Inject(_realmSwitcher);
            _profileDetailView.ScoresSelected -= OnPlayerScoresSelected;
            _profileDetailView.ScoresSelected += OnPlayerScoresSelected;
            _pendingRefresh = false;
            ApplyScope();
            UpdateSearchUi();
            Refresh(RevealFromBelow).RunTask();
        }

        private void RealmChanged() {
            Page = 1;
            _profileDetailView?.Hide(false);
            if (TableSource != null && isActivated) {
                Refresh(RevealFromBelow).RunTask();
            } else {
                _pendingRefresh = true;
            }
        }

        internal void Prepare(GlobalPlayerScope scope, int page = 1) {
            _scope = scope;
            _searchQuery = string.Empty;
            Page = Math.Max(1, page);
            if (TableSource == null) {
                return;
            }

            ApplyScope();
            UpdateSearchUi();
            if (isActivated) {
                _pendingRefresh = false;
                Refresh(RevealFromBelow).RunTask();
            } else {
                _pendingRefresh = true;
            }
        }

        internal void ApplySearch(string value) {
            string normalized = value?.Trim() ?? string.Empty;
            if (string.Equals(_searchQuery, normalized, StringComparison.Ordinal)) {
                return;
            }

            _searchQuery = normalized;
            if (HasSearch && _scope == GlobalPlayerScope.AroundPlayer) {
                _scope = GlobalPlayerScope.Global;
                ApplyScope();
            }

            Page = 1;
            UpdateSearchUi();
            Refresh(RevealFromBelow).RunTask();
        }

        [UIAction("open-search")]
        private void OpenSearch() {
            UIElements.HideModal(_faqModal);
            UIElements.ShowModal(_searchKeyboard);
            _searchKeyboard.GetComponent<ModalKeyboard>()?.SetText(_searchQuery);
        }

        [UIAction("search-entered")]
        private void SearchEntered(string value) => ApplySearch(value);

        [UIAction("clear-search")]
        private void ClearSearch() => ApplySearch(string.Empty);

        [UIAction("show-faq-click")]
        private void ShowFaq() {
            UIElements.HideModal(_searchKeyboard);
            UIElements.ShowModal(_faqModal);
        }

        [UIAction("dismiss-faq-click")]
        private void DismissFaq() => _faqModal.Hide(true);

        [UIAction("more-info-click")]
        private void MoreInfoClicked() => Application.OpenURL(ScoreSaberEndpoints.RankingSystemWikiUrl);

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling) {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            if (_pendingRefresh) {
                _pendingRefresh = false;
                ApplyScope();
                Refresh(RevealFromBelow).RunTask();
            } else if (!firstActivation && (Status == ListStatus.Loading || Status == ListStatus.Error)) {
                Refresh(RevealFromBelow).RunTask();
            }
        }

        protected override bool CanMove(int delta) => _scope != GlobalPlayerScope.AroundPlayer && base.CanMove(delta);

        protected override async Task<(IReadOnlyList<RankedPlayer> Items, int TotalPages)> FetchPage(CancellationToken cancellationToken) {
            await _gameSessionService.EnsureAuthenticated(false, CancellationToken.None);
            cancellationToken.ThrowIfCancellationRequested();
            GlobalPlayerPage page = await _globalPlayerQueryService.GetPlayerPage(_scope, Page, cancellationToken, _searchQuery);
            RankedPlayer[] items = page.Players
                .Select((player, index) => new RankedPlayer(player, FormatRank(page, index, player.Stats.Rank)))
                .ToArray();
            return (items, page.TotalPages);
        }

        [UIAction("filter-selected")]
        private void FilterSelected(SegmentedControl _, int index) {
            if (index >= 0 && index < Scopes.Length) {
                SelectScope(Scopes[index]);
            }
        }

        private void SelectScope(GlobalPlayerScope scope) {
            if (scope == GlobalPlayerScope.Country) {
                scope = LocationScope();
            }

            if (scope == _scope) {
                return;
            }

            _scope = scope;
            if (_scope == GlobalPlayerScope.AroundPlayer && HasSearch) {
                _searchQuery = string.Empty;
                UpdateSearchUi();
            }

            Page = 1;
            ApplyScope();
            Refresh(RevealFromBelow).RunTask();
        }

        private void OnPlayerScoresSelected(string playerId) => PlayerScoresSelected?.Invoke(playerId);

        protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling) {
            UIElements.HideModal(_faqModal);
            UIElements.HideModal(_searchKeyboard);
            _profileDetailView?.Hide(false);
            _realmSwitcher?.Hide(false);
            base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
        }

        protected override void OnDestroy() {
            _realms.Changed -= RealmChanged;
            if (_profileDetailView != null) {
                _profileDetailView.ScoresSelected -= OnPlayerScoresSelected;
            }

            base.OnDestroy();
        }

        private void ShowProfile(string playerId) {
            UIElements.HideModal(_faqModal);
            UIElements.HideModal(_searchKeyboard);
            _profileDetailView.Show();
            _profileDetailView.ShowProfile(playerId).RunTask();
        }

        private void UpdateSearchUi() {
            NotifyPropertyChanged(nameof(SearchQuery));
            NotifyPropertyChanged(nameof(HasSearch));
            NotifyPropertyChanged(nameof(SearchButtonText));
            SegmentedTabs.UpdateSearch(_searchButton, _clearSearchButton, HasSearch);
        }

        private void ApplyScope() {
            if (_scopeSegments == null) {
                return;
            }

            GlobalPlayerScope scope = _scope == GlobalPlayerScope.Region ? GlobalPlayerScope.Country : _scope;
            int index = Array.IndexOf(Scopes, scope);
            if (index >= 0 && index < _scopeSegments.cells.Count) {
                _scopeSegments.SelectCellWithNumber(index);
            }
        }

        private static string FormatRank(GlobalPlayerPage page, int index, int globalRank) {
            string global = "#" + LeaderboardFormatting.Number(globalRank);
            if (page.Scope == GlobalPlayerScope.Global || page.Scope == GlobalPlayerScope.AroundPlayer) {
                return global;
            }

            int position = index + 1 + (page.Page - 1) * GlobalPlayerQueryService.PageSize;
            return $"#{LeaderboardFormatting.Number(position)} <size=70%><color={LeaderboardStyle.MutedHex}>{global}</color></size>";
        }

        private GlobalPlayerScope LocationScope() =>
            string.Equals(_settings.Current.locationFilterMode, "Region", StringComparison.OrdinalIgnoreCase) ? GlobalPlayerScope.Region : GlobalPlayerScope.Country;

        internal readonly struct RankedPlayer {
            internal RankedPlayer(PlayerSummary player, string rank) {
                Player = player;
                Rank = rank;
            }

            internal PlayerSummary Player { get; }
            internal string Rank { get; }
        }
    }
}
