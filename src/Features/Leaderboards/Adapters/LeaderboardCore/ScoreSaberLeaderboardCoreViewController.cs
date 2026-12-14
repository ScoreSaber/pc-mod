using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using BeatSaberMarkupLanguage.ViewControllers;
using HMUI;
using IPA.Utilities;
using ScoreSaber.Core;
using ScoreSaber.Core.Configuration;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Core.Presentation.BSML;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.Leaderboards.UI;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Players.Profile;
using ScoreSaber.Features.Players.Services;
using ScoreSaber.Features.Realms;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace ScoreSaber.Features.Leaderboards.Adapters.LeaderboardCore {
    [HotReload(RelativePathToLayout = @"./ScoreSaberLeaderboardCoreViewController.bsml")]
    [ViewDefinition("ScoreSaber.Features.Leaderboards.Adapters.LeaderboardCore.ScoreSaberLeaderboardCoreViewController.bsml")]
    internal sealed class ScoreSaberLeaderboardCoreViewController : BSMLAutomaticViewController {
        private static readonly FieldAccessor<PlatformLeaderboardViewController, LoadingControl>.Accessor PlatformLoadingControl = FieldAccessor<PlatformLeaderboardViewController, LoadingControl>.GetAccessor("_loadingControl");
        private static readonly FieldAccessor<PlatformLeaderboardViewController, IconSegmentedControl>.Accessor PlatformScopeSegmentedControl = FieldAccessor<PlatformLeaderboardViewController, IconSegmentedControl>.GetAccessor("_scopeSegmentedControl");
        private static readonly FieldAccessor<PlatformLeaderboardViewController, LeaderboardTableView>.Accessor PlatformLeaderboardTableView = FieldAccessor<PlatformLeaderboardViewController, LeaderboardTableView>.GetAccessor("_leaderboardTableView");
        private static readonly FieldAccessor<PlatformLeaderboardViewController, LevelStatsView>.Accessor PlatformLevelStatsView = FieldAccessor<PlatformLeaderboardViewController, LevelStatsView>.GetAccessor("_levelStatsView");
        private static readonly FieldAccessor<PlatformLeaderboardViewController, Sprite>.Accessor PlatformGlobalLeaderboardIcon = FieldAccessor<PlatformLeaderboardViewController, Sprite>.GetAccessor("_globalLeaderboardIcon");
        private static readonly FieldAccessor<PlatformLeaderboardViewController, Sprite>.Accessor PlatformAroundPlayerLeaderboardIcon = FieldAccessor<PlatformLeaderboardViewController, Sprite>.GetAccessor("_aroundPlayerLeaderboardIcon");
        private static readonly FieldAccessor<PlatformLeaderboardViewController, Sprite>.Accessor PlatformFriendsLeaderboardIcon = FieldAccessor<PlatformLeaderboardViewController, Sprite>.GetAccessor("_friendsLeaderboardIcon");
        private const string CountryIconResource = "ScoreSaber.Resources.country.png";

        private static readonly string[] StateBindings = {
            nameof(ScoresActive),
            nameof(LoadingActive),
            nameof(ErrorActive),
            nameof(FooterActive),
            nameof(PersonalBestActive),
            nameof(MyPlaysEntryActive),
            nameof(MyPlaysControlsActive),
            nameof(StatusChipActive),
            nameof(UpEnabled),
            nameof(DownEnabled),
            nameof(ErrorTitle),
            nameof(ErrorText),
            nameof(LeaderboardStatusText)
        };

        private static readonly LeaderboardScreenScope[] Scopes = {
            LeaderboardScreenScope.Global,
            LeaderboardScreenScope.AroundPlayer,
            LeaderboardScreenScope.Friends,
            LeaderboardScreenScope.Country
        };

        private static ScoreSaberLeaderboardCoreViewController _activeViewController;
        private static PlatformLeaderboardViewController _currentPlatformLeaderboardViewController;
        private static LoadingControl _activePlatformLoadingControl;
        private static string _suppressedPlatformCustomLevelWarningText = string.Empty;

        [UIComponent("content-root")]
        private readonly RectTransform _contentRoot = null;
        [UIComponent("leaderboard-list")]
        private readonly CustomCellListTableData _leaderboardList = null;
        [UIComponent("personal-best-row")]
        private readonly RectTransform _personalBestRow = null;
        [UIComponent("sort-accuracy-button")]
        private readonly ScoreSaberButton _sortAccuracyButton = null;
        [UIComponent("sort-time-button")]
        private readonly ScoreSaberButton _sortTimeButton = null;
        [UIComponent("filter-plays-button")]
        private readonly ScoreSaberButton _filterPlaysButton = null;
        [UIComponent("error-state")]
        private readonly RectTransform _errorState = null;
        [UIComponent("status-chip-background")]
        private readonly ImageView _statusChipBackground = null;
        [UIComponent("profile-detail-view")]
        private readonly ProfileDetailView _profileDetailView = null;
        [UIComponent("realm-switcher")]
        private readonly RealmSwitcher _realmSwitcher = null;
        [UIComponent("scope-segmented-control")]
        private readonly IconSegmentedControl _scopeSegmentedControl = null;
        [UIComponent("page-up-button")]
        private readonly Button _pageUpButton = null;
        [UIComponent("page-down-button")]
        private readonly Button _pageDownButton = null;

        private PlatformLeaderboardViewController _platformLeaderboardViewController;
        private SettingsService _settings;
        private RemoteImageService _remoteImageService;
        private ScoreSaberUIMaterials _materials;
        private LeaderboardDeviceIconService _deviceIcons;
        private UIAnimator _animator;
        private float _revealFrom = -1f;
        private bool _hasShownStatus;
        private LeaderboardStatus? _shownStatus;
        private LeaderboardScreenStatus _shownScreenStatus;
        private LeaderboardModalFlow _modalFlow;
        private GameSessionService _gameSessionService;
        private DiContainer _container;
        private TableView _tableView;
        private RecycledRowTableSource<ScoreMap, LeaderboardScoreRowView> _tableDataSource;
        private bool _ranked;
        private LeaderboardScoreRowView _personalBestView;
        private List<IconSegmentedControl.DataItem> _scopeItems;
        private Sprite _countryIcon;
        private readonly HashSet<GameObject> _hiddenPlatformObjects = new HashSet<GameObject>();
        private readonly HashSet<Touchable> _disabledNavTouchables = new HashSet<Touchable>();
        private LeaderboardScreenState _state = LeaderboardScreenState.Loading();
        private LeaderboardScreenScope _scope = LeaderboardScreenScope.Global;
        private PlayerPlaysViewOptions? _shownPlayerPlaysOptions;

        internal event Action<ScoreMap> ScoreSelected;
        internal event Action<string> PlayerSelected;
        internal event Action<LeaderboardScreenScope> ScopeSelected;
        internal event Action MyPlaysToggled;
        internal event Action<PlayerPlaysSortField> PlayerPlaysSortToggled;
        internal event Action PlayerPlaysFilterClicked;
        internal event Action PageUpRequested;
        internal event Action PageDownRequested;

        [Inject]
        private void Construct(
            SettingsService settings,
            PlatformLeaderboardViewController platformLeaderboardViewController,
            RemoteImageService remoteImageService,
            ScoreSaberUIMaterials materials,
            LeaderboardDeviceIconService deviceIcons,
            UIAnimator animator,
            LeaderboardModalFlow modalFlow,
            GameSessionService gameSessionService,
            DiContainer container) {

            _settings = settings;
            _platformLeaderboardViewController = platformLeaderboardViewController;
            _currentPlatformLeaderboardViewController = platformLeaderboardViewController;
            _remoteImageService = remoteImageService;
            _materials = materials;
            _deviceIcons = deviceIcons;
            _animator = animator;
            _modalFlow = modalFlow;
            _gameSessionService = gameSessionService;
            _container = container;

            _countryIcon = SpriteFactory.Create(EmbeddedResources.Read(Assembly.GetExecutingAssembly(), CountryIconResource));
            _scopeItems = new List<IconSegmentedControl.DataItem> {
                new IconSegmentedControl.DataItem(PlatformGlobalLeaderboardIcon(ref _platformLeaderboardViewController), "Global"),
                new IconSegmentedControl.DataItem(PlatformAroundPlayerLeaderboardIcon(ref _platformLeaderboardViewController), "Around you"),
                new IconSegmentedControl.DataItem(PlatformFriendsLeaderboardIcon(ref _platformLeaderboardViewController), "Friends"),
                new IconSegmentedControl.DataItem(_countryIcon, "Country")
            };
        }

        [UIValue("scopes")]
        private List<IconSegmentedControl.DataItem> ScopeItems => _scopeItems;

        [UIValue("scores-active")]
        private bool ScoresActive => _state.Status == LeaderboardScreenStatus.Loaded;

        [UIValue("loading-active")]
        private bool LoadingActive => _state.Status == LeaderboardScreenStatus.Loading;

        [UIValue("error-active")]
        private bool ErrorActive => !ScoresActive && !LoadingActive;

        [UIValue("footer-active")]
        private bool FooterActive => PersonalBestActive || MyPlaysEntryActive || MyPlaysControlsActive;

        [UIValue("personal-best-active")]
        private bool PersonalBestActive => !MyPlaysEntryActive && !MyPlaysControlsActive && _state.Leaderboard?.PlayerScore != null && _settings.Current.Shows(LeaderboardElement.PersonalBest);

        [UIValue("my-plays-entry-active")]
        private bool MyPlaysEntryActive => _scope == LeaderboardScreenScope.AroundPlayer && !_state.ViewingPlayerPlays;

        [UIValue("my-plays-controls-active")]
        private bool MyPlaysControlsActive => _scope == LeaderboardScreenScope.AroundPlayer && _state.ViewingPlayerPlays;

        [UIValue("status-chip-active")]
        private bool StatusChipActive => _state.Status != LeaderboardScreenStatus.Loading && _settings.Current.Shows(LeaderboardElement.StatusChip);

        [UIValue("up-enabled")]
        private bool UpEnabled => _state.CanPageUp;

        [UIValue("down-enabled")]
        private bool DownEnabled => _state.CanPageDown;

        [UIValue("error-title")]
        private string ErrorTitle => _state.Status switch {
            LeaderboardScreenStatus.Empty when _state.ViewingPlayerPlays && _state.HasFilteredOutPlays => "No matching plays",
            LeaderboardScreenStatus.Empty when _state.ViewingPlayerPlays => "No plays yet",
            LeaderboardScreenStatus.Empty => "No scores",
            LeaderboardScreenStatus.NoLeaderboard => "No leaderboard yet",
            LeaderboardScreenStatus.NoPlayerScore => "No score yet",
            _ => "ScoreSaber unavailable"
        };

        [UIValue("error-text")]
        private string ErrorText => _state.ErrorText;

        [UIValue("leaderboard-status-text")]
        private string LeaderboardStatusText {
            get {
                if (_state.Status == LeaderboardScreenStatus.Loading) {
                    return string.Empty;
                }

                LeaderboardDetails details = _state.Leaderboard?.LeaderboardInfo.Leaderboard;
                if (details == null) {
                    return _state.Status == LeaderboardScreenStatus.Error ? "UNAVAILABLE" : "UNRANKED";
                }

                return details.Status switch {
                    LeaderboardStatus.Ranked when details.Stars > 0 => "RANKED  ★  " + details.Stars.ToString("0.00", CultureInfo.InvariantCulture),
                    LeaderboardStatus.Ranked => "RANKED",
                    LeaderboardStatus.Qualified => "QUALIFIED",
                    LeaderboardStatus.Loved => "LOVED",
                    _ => "UNRANKED"
                };
            }
        }

        private void OnEnable() {
            if (isActivated) {
                HidePlatformControls();
            }
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling) {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            ApplyCanvasRaycastPadding();
            HidePlatformControls();
        }

        private static void DisableHoverScale(Component button) {
            if (button == null) {
                return;
            }

            foreach (ScaleRectTransformViewStateTransition scaleTransition in button.GetComponentsInChildren<ScaleRectTransformViewStateTransition>(true)) {
                UnityEngine.Object.DestroyImmediate(scaleTransition);
            }

            Transform icon = button.transform.Find("Icon");
            if (icon != null) {
                icon.localScale = Vector3.one;
            }
        }

        private void ApplyCanvasRaycastPadding() {
            const float padding = 12f;
            var rect = (RectTransform)transform;
            rect.sizeDelta = new Vector2(padding * 2f, padding * 2f);
            if (_contentRoot != null && _contentRoot != rect) {
                _contentRoot.anchoredPosition = Vector2.zero;
                _contentRoot.sizeDelta = new Vector2(-padding * 2f, -padding * 2f);
            }
        }

        [UIAction("#post-parse")]
        private void Parsed() {
            ApplyCanvasRaycastPadding();
            _statusChipBackground.color = LeaderboardStyle.WithAlpha(LeaderboardStyle.Panel, 0.96f);
            DisableHoverScale(_pageUpButton);
            DisableHoverScale(_pageDownButton);

            if (_scopeSegmentedControl != null) {
                _scopeSegmentedControl.gameObject.SetActive(true);
                RectTransform scopeRect = (RectTransform)_scopeSegmentedControl.transform;
                RectTransform platformScopeRect = (RectTransform)PlatformScopeSegmentedControl(ref _platformLeaderboardViewController).transform;
                Vector2 baseSize = platformScopeRect != null ? platformScopeRect.rect.size : Vector2.zero;
                if (baseSize.x <= 0f || baseSize.y <= 0f) {
                    baseSize = platformScopeRect != null ? platformScopeRect.sizeDelta : Vector2.zero;
                }

                if (baseSize.x > 0f && baseSize.y > 0f) {
                    scopeRect.sizeDelta = new Vector2(baseSize.x, baseSize.y * Scopes.Length / 3f);
                } else {
                    scopeRect.sizeDelta = new Vector2(8f, 28f);
                }

                scopeRect.anchoredPosition = Vector2.zero;
            }

            _tableDataSource = new RecycledRowTableSource<ScoreMap, LeaderboardScoreRowView>(6.6f, InitializeRow,
                (row, score, index) => {
                    if (score.IsPlayerPlayHistory) {
                        row.Bind(score, _ranked, score.Score.PersonalBest, rankOverride: _state.PageStartRank + index);
                    } else {
                        row.Bind(score, _ranked, score.Score.Player.Id == _gameSessionService.LocalPlayerInfo?.playerId);
                    }
                });
            _tableView = _leaderboardList.GetTableView();
            _tableView.selectionType = TableViewSelectionType.None;
            _tableView.SetDataSource(_tableDataSource, true);

            var personalBest = new GameObject("ScoreSaberPersonalBestRow", typeof(RectTransform)) { layer = 5 };
            personalBest.transform.SetParent(_personalBestRow, false);
            _personalBestView = personalBest.AddComponent<LeaderboardScoreRowView>();
            InitializeRow(_personalBestView);

            _container.Inject(_profileDetailView);
            _container.Inject(_realmSwitcher);
            _modalFlow.Bind(_profileDetailView, _realmSwitcher, transform);
            SelectScopeIcon();
            ApplyState(_state);
        }

        internal void ApplyState(LeaderboardScreenState state) {
            _state = state;
            foreach (string binding in StateBindings) {
                NotifyPropertyChanged(binding);
            }

            if (_tableView == null) {
                return;
            }

            LeaderboardMap leaderboard = state.Leaderboard;
            LeaderboardStatus? status = leaderboard?.LeaderboardInfo.Leaderboard.Status;
            Color chipColor = LeaderboardStyle.WithAlpha(status switch {
                LeaderboardStatus.Ranked => LeaderboardStyle.Positive,
                LeaderboardStatus.Qualified => LeaderboardStyle.Qualified,
                LeaderboardStatus.Loved => LeaderboardStyle.Loved,
                _ => LeaderboardStyle.Panel
            }, 0.96f);
            if (state.Status != LeaderboardScreenStatus.Loading && (!_hasShownStatus || status != _shownStatus)) {
                _hasShownStatus = true;
                _shownStatus = status;
                _animator.FadeColor(_statusChipBackground, chipColor, UIAnimator.Standard);
                _animator.Pop(_statusChipBackground.transform.parent);
            }

            _ranked = status == LeaderboardStatus.Ranked;
            _tableDataSource.Items = ScoresActive ? leaderboard.Scores : Array.Empty<ScoreMap>();
            _tableView.ReloadData();
            int revealed = 0;
            var offset = new Vector2(0f, 1.6f * _revealFrom);
            if (ScoresActive) {
                _tableView.ScrollToCellWithIdx(0, TableView.ScrollPositionType.Beginning, false);
                revealed = _tableView.Reveal(_animator, offset);
            }

            if (PersonalBestActive) {
                _personalBestView.Bind(leaderboard.PlayerScore, _ranked, false, showSeparator: false);
                if (ScoresActive) {
                    _animator.Appear(_personalBestView.Content, new Vector2(0f, -1.6f), UIAnimator.Standard, revealed * UIAnimator.Step + 0.06f);
                } else {
                    _animator.ResetAppear(_personalBestView.Content);
                }
            } else {
                _personalBestView.Clear();
            }

            UpdatePlayerPlaysControls(state.PlayerPlaysOptions);

            if (ErrorActive && state.Status != _shownScreenStatus) {
                _animator.Settle(_errorState);
            }

            _shownScreenStatus = state.Status;
            _revealFrom = -1f;

            if (isActivated) {
                HidePlatformControls();
            }
        }

        [UIAction("my-plays-clicked")]
        private void MyPlaysClicked() {
            _revealFrom = -1f;
            MyPlaysToggled?.Invoke();
        }

        [UIAction("sort-accuracy-clicked")]
        private void SortAccuracyClicked() {
            _revealFrom = -1f;
            PlayerPlaysSortToggled?.Invoke(PlayerPlaysSortField.Accuracy);
        }

        [UIAction("sort-time-clicked")]
        private void SortTimeClicked() {
            _revealFrom = -1f;
            PlayerPlaysSortToggled?.Invoke(PlayerPlaysSortField.Time);
        }

        [UIAction("filter-plays-clicked")]
        private void FilterPlaysClicked() => PlayerPlaysFilterClicked?.Invoke();

        private void UpdatePlayerPlaysControls(PlayerPlaysViewOptions options) {
            if (_sortAccuracyButton == null || _sortTimeButton == null || _filterPlaysButton == null) {
                return;
            }

            if (_shownPlayerPlaysOptions.HasValue && _shownPlayerPlaysOptions.Value.Equals(options)) {
                return;
            }

            _shownPlayerPlaysOptions = options;
            ApplySortButtonVisuals(_sortAccuracyButton, options.SortField == PlayerPlaysSortField.Accuracy, options.SortDescending);
            ApplySortButtonVisuals(_sortTimeButton, options.SortField == PlayerPlaysSortField.Time, options.SortDescending);

            int enabledFilters = options.Filter.EnabledCount;
            bool filtered = enabledFilters < 4;
            _filterPlaysButton.ApplyText(filtered ? $"Filters ({enabledFilters}/4)" : "Filters");
            ApplyControlButtonColors(_filterPlaysButton, filtered);
        }

        private static void ApplySortButtonVisuals(ScoreSaberButton button, bool active, bool descending) {
            string icon = active
                ? (descending ? "ScoreSaber.Resources.icons.caret-down.png" : "ScoreSaber.Resources.icons.caret-up.png")
                : "ScoreSaber.Resources.icons.chevrons-up-down.png";
            button.ApplyIcon(icon);
            ApplyControlButtonColors(button, active, mutedIconWhenInactive: true);
        }

        private static void ApplyControlButtonColors(ScoreSaberButton button, bool active, bool mutedIconWhenInactive = false) {
            Color borderColor = active ? LeaderboardStyle.Primary : LeaderboardStyle.Control;
            button.Background.DefaultColor = borderColor;
            button.Background.color = borderColor;
            button.Icon.color = active ? LeaderboardStyle.Primary : (mutedIconWhenInactive ? LeaderboardStyle.Muted : LeaderboardStyle.Foreground);
            button.Label.color = active ? LeaderboardStyle.Primary : LeaderboardStyle.Foreground;
        }

        [UIAction("up-clicked")]
        private void UpClicked() {
            _revealFrom = 1f;
            PageUpRequested?.Invoke();
        }

        [UIAction("down-clicked")]
        private void DownClicked() {
            _revealFrom = -1f;
            PageDownRequested?.Invoke();
        }

        [UIAction("scope-selected")]
        private void ScopeCellSelected(SegmentedControl _, int index) {
            if (index >= 0 && index < Scopes.Length) {
                SelectScope(Scopes[index]);
            }
        }

        private void SelectScope(LeaderboardScreenScope scope) {
            _scope = scope;
            SelectScopeIcon();
            ScopeSelected?.Invoke(scope);
        }

        protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling) {
            RestorePlatformControls();
            base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
        }

        protected override void OnDestroy() {
            if (_activeViewController == this) {
                _activeViewController = null;
            }

            if (_currentPlatformLeaderboardViewController == _platformLeaderboardViewController) {
                _currentPlatformLeaderboardViewController = null;
                _activePlatformLoadingControl = null;
            }

            SpriteFactory.Destroy(_countryIcon);
            base.OnDestroy();
        }

        private void HidePlatformControls() {
            _activeViewController = this;
            _activePlatformLoadingControl = PlatformLoadingControl(ref _platformLeaderboardViewController);
            _activePlatformLoadingControl.Hide();

            foreach (GameObject platformObject in PlatformObjects()) {
                if (platformObject != null && platformObject.activeSelf) {
                    _hiddenPlatformObjects.Add(platformObject);
                    platformObject.SetActive(false);
                }
            }

            DisableNavigationBackdropRaycasts();
        }

        private void DisableNavigationBackdropRaycasts() {
            if (_platformLeaderboardViewController.TryGetComponent(out Touchable platformTouchable) && platformTouchable.raycastTarget) {
                platformTouchable.raycastTarget = false;
                _disabledNavTouchables.Add(platformTouchable);
            }

            Transform navPanel = _platformLeaderboardViewController.transform.Find("LeaderboardNavigationButtonsPanel");
            if (navPanel == null) {
                return;
            }

            foreach (ViewController controller in navPanel.GetComponentsInChildren<ViewController>(true)) {
                if (controller.TryGetComponent(out Touchable touchable) && touchable.raycastTarget) {
                    touchable.raycastTarget = false;
                    _disabledNavTouchables.Add(touchable);
                }
            }
        }

        private IEnumerable<GameObject> PlatformObjects() {
            LeaderboardTableView leaderboardTableView = PlatformLeaderboardTableView(ref _platformLeaderboardViewController);
            yield return PlatformScopeSegmentedControl(ref _platformLeaderboardViewController).gameObject;
            yield return leaderboardTableView.gameObject;
            yield return PlatformLevelStatsView(ref _platformLeaderboardViewController).gameObject;
            yield return FindEnglishHighscoresHeader()?.gameObject;
            yield return FindPlatformContentRoot(leaderboardTableView)?.gameObject;
        }

        private Transform FindEnglishHighscoresHeader() {
            Transform platformRoot = _platformLeaderboardViewController.transform;
            TMP_Text label = platformRoot.GetComponentsInChildren<TMP_Text>(true)
                .FirstOrDefault(text => string.Equals(text.text?.Trim(), "HIGHSCORES", StringComparison.OrdinalIgnoreCase));
            Transform header = label != null ? label.transform.parent : null;
            return header != platformRoot ? header : null;
        }

        private Transform FindPlatformContentRoot(LeaderboardTableView leaderboardTableView) {
            Transform platformRoot = _platformLeaderboardViewController.transform;
            Transform namedContainer = platformRoot.Find("Container");
            if (namedContainer != null && leaderboardTableView.transform.IsChildOf(namedContainer)) {
                return namedContainer;
            }

            Transform contentRoot = leaderboardTableView.transform;
            while (contentRoot.parent != null && contentRoot.parent != platformRoot) {
                contentRoot = contentRoot.parent;
            }

            return contentRoot.parent == platformRoot ? contentRoot : null;
        }

        private void InitializeRow(LeaderboardScoreRowView row) =>
            row.Initialize(_settings, _remoteImageService, _materials, _deviceIcons, score => ScoreSelected?.Invoke(score), playerId => PlayerSelected?.Invoke(playerId), _animator);

        private void SelectScopeIcon() {
            if (_scopeSegmentedControl == null) {
                return;
            }

            int index = Array.IndexOf(Scopes, _scope);
            if (index >= 0 && index < _scopeSegmentedControl.cells.Count) {
                _scopeSegmentedControl.SelectCellWithNumber(index);
            }
        }

        private void RestorePlatformControls() {
            if (_activeViewController == this) {
                _activeViewController = null;
            }

            foreach (Touchable touchable in _disabledNavTouchables) {
                if (touchable != null) {
                    touchable.raycastTarget = true;
                }
            }
            _disabledNavTouchables.Clear();

            if (_hiddenPlatformObjects.Count == 0 && _activePlatformLoadingControl == null) {
                return;
            }

            foreach (GameObject platformObject in _hiddenPlatformObjects) {
                if (platformObject != null) {
                    platformObject.SetActive(true);
                }
            }
            _hiddenPlatformObjects.Clear();

            LoadingControl loadingControl = _activePlatformLoadingControl;
            _activePlatformLoadingControl = null;
            if (loadingControl != null
                && TryGetCurrentCustomBeatmapKey(out BeatmapKey beatmapKey)
                && !ScoreSaberBeatmapKey.IsSupported(beatmapKey)
                && IsCustomLevelWarningText(_suppressedPlatformCustomLevelWarningText)) {
                loadingControl.ShowText(_suppressedPlatformCustomLevelWarningText, false);
            }
            _suppressedPlatformCustomLevelWarningText = string.Empty;
        }

        internal static void OnPlatformLevelStatsRefreshed(PlatformLeaderboardViewController platformLeaderboardViewController) {
            ScoreSaberLeaderboardCoreViewController activeViewController = _activeViewController;
            if (activeViewController == null
                || platformLeaderboardViewController == null
                || activeViewController._platformLeaderboardViewController != platformLeaderboardViewController
                || !activeViewController.isActivated) {
                return;
            }

            LevelStatsView levelStatsView = PlatformLevelStatsView(ref platformLeaderboardViewController);
            if (levelStatsView != null && levelStatsView.gameObject.activeSelf) {
                activeViewController._hiddenPlatformObjects.Add(levelStatsView.gameObject);
                levelStatsView.Hide();
            }
        }

        internal static bool ShouldSuppressPlatformCustomLevelWarning(LoadingControl loadingControl, string text) {
            if (loadingControl == null
                || loadingControl != _activePlatformLoadingControl
                || !IsCustomLevelWarningText(text)
                || !TryGetCurrentCustomBeatmapKey(out BeatmapKey beatmapKey)
                || !ScoreSaberBeatmapKey.IsSupported(beatmapKey)) {
                return false;
            }

            _suppressedPlatformCustomLevelWarningText = text;
            loadingControl.Hide();
            return true;
        }

        private static bool IsCustomLevelWarningText(string text) =>
            !string.IsNullOrEmpty(text) && text.IndexOf("custom levels", StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool TryGetCurrentCustomBeatmapKey(out BeatmapKey beatmapKey) {
            PlatformLeaderboardViewController platformLeaderboardViewController = _currentPlatformLeaderboardViewController;
            if (platformLeaderboardViewController != null
                && platformLeaderboardViewController.TryGetBeatmapKey(out beatmapKey)
                && ScoreSaberBeatmapKey.IsCustomLevel(beatmapKey)) {
                return true;
            }

            beatmapKey = default;
            return false;
        }
    }
}
