using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using HMUI;
using ScoreSaber.Core;
using ScoreSaber.Core.Api.Paging;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Core.Presentation.BSML;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.Leaderboards.UI;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Players.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Zenject;

namespace ScoreSaber.Features.MainMenu.MainFlow.PlayerProfile {
    [HotReload(RelativePathToLayout = @"./PlayerScoresViewController.bsml")]
    [ViewDefinition("ScoreSaber.Features.MainMenu.MainFlow.PlayerProfile.PlayerScoresViewController.bsml")]
    internal sealed class PlayerScoresViewController : PagedListViewController<PlayerPlay, PlayRowView> {
        [UIComponent("plays-list")]
        private readonly CustomCellListTableData _playsList = null;
        [UIComponent("search-keyboard")]
        private readonly ModalView _searchKeyboard = null;
        [UIComponent("search-button")]
        private readonly ScoreSaberButton _searchButton = null;
        [UIComponent("download-modal")]
        private readonly ModalView _downloadModal = null;
        [UIComponent("download-cover")]
        private readonly ImageView _downloadCoverImage = null;
        [UIComponent("confirm-download-button")]
        private readonly ScoreSaberButton _confirmDownloadButton = null;
        [UIComponent("avatar-image")]
        private readonly ImageView _avatarImage = null;
        [UIComponent("flag-image")]
        private readonly ImageView _flagImage = null;
        [UIComponent("prefix-image")]
        private readonly ImageView _prefixImage = null;
        [UIComponent("name-text")]
        private readonly CurvedTextMeshPro _nameText = null;

        private PlayerPlaysService _playsService;
        private GameSessionService _gameSessionService;
        private RemoteImageService _remoteImageService;
        private ScoreSaberUIMaterials _materials;
        private LeaderboardDeviceIconService _deviceIcons;
        private FilterPill<PlayerPlaysTab>[] _tabPills;
        private RemoteImageBinding _avatarBinding;
        private RemoteImageBinding _flagBinding;
        private RemoteImageBinding _downloadCoverBinding;
        private CancellationTokenSource _actionCancellation;
        private CancellationTokenSource _headerCancellation;
        private CancellationTokenSource _downloadCancellation;
        private Sprite _replayIcon;
        private Material _defaultNameFont;
        private string _crownImage;
        private string _targetPlayerId;
        private Players.Domain.PlayerProfile _profile;
        private PlayerPlaysTab _tab = PlayerPlaysTab.Top;
        private string _searchQuery = string.Empty;
        private string _notice;
        private PlayerPlay _pendingDownloadPlay;
        private bool _pendingDownloadForReplay;
        private string _downloadStatus = string.Empty;
        private bool _downloadInProgress;
        private bool _actionInProgress;
        private bool _pendingRefresh;

        internal event Action<BeatmapLevel, BeatmapKey> MapSelected;

        protected override CustomCellListTableData ListComponent => _playsList;
        protected override string EmptyMessage => HasSearch
            ? $"No scores matching \"{_searchQuery}\""
            : (IsLocalTarget ? "Nothing here yet, go play something" : "No scores here yet");
        protected override string ErrorMessage => IsLocalTarget ? "Couldn't load your scores" : "Couldn't load player scores";
        protected override string LoadErrorLogPrefix => "Failed to load player scores";

        [Inject]
        private void Construct(
            PlayerPlaysService playsService,
            GameSessionService gameSessionService,
            RemoteImageService remoteImageService,
            ScoreSaberUIMaterials materials,
            LeaderboardDeviceIconService deviceIcons,
            UIAnimator animator) {

            Animator = animator;
            _deviceIcons = deviceIcons;
            _playsService = playsService;
            _gameSessionService = gameSessionService;
            _remoteImageService = remoteImageService;
            _materials = materials;
            _tabPills = new[] {
                new FilterPill<PlayerPlaysTab>(PlayerPlaysTab.Top, "Top scores", "ScoreSaber.Resources.light-sabers.png", 21f, SelectTab),
                new FilterPill<PlayerPlaysTab>(PlayerPlaysTab.Recent, "Recent scores", "#PlayerIcon", 24f, SelectTab),
                new FilterPill<PlayerPlaysTab>(PlayerPlaysTab.All, "All plays", "ScoreSaber.Resources.icons.list.png", 19f, SelectTab)
            };
        }

        private bool IsLocalTarget =>
            string.IsNullOrEmpty(_targetPlayerId)
            || string.Equals(_targetPlayerId, _gameSessionService.LocalPlayerInfo?.playerId, StringComparison.Ordinal);

        [UIValue("tab-pills")]
        private List<object> TabPills => _tabPills.Cast<object>().ToList();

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

        [UIValue("download-title")]
        private string DownloadTitle {
            get {
                string name = _pendingDownloadPlay?.Leaderboard?.SongName ?? string.Empty;
                return name.Length > 34 ? name.Substring(0, 33) + "…" : name;
            }
        }

        [UIValue("download-subtitle")]
        private string DownloadSubtitle {
            get {
                LeaderboardDetails board = _pendingDownloadPlay?.Leaderboard;
                if (board == null) {
                    return string.Empty;
                }

                string difficulty = LeaderboardStyle.DifficultyLabel(board.BeatmapDifficulty, board.CharacteristicName);
                string text = $"{difficulty}  ·  {board.SongAuthorName}  ·  {board.LevelAuthorName}";
                return text.Length > 48 ? text.Substring(0, 47) + "…" : text;
            }
        }

        [UIValue("download-prompt")]
        private string DownloadPrompt => _pendingDownloadForReplay
            ? "You don't have this map installed. Download it from BeatSaver to watch this replay?"
            : "You don't have this map installed. Download it from BeatSaver?";

        [UIValue("download-status")]
        private string DownloadStatus => _downloadStatus ?? string.Empty;

        [UIValue("download-in-progress")]
        private bool DownloadInProgress => _downloadInProgress;

        [UIValue("can-start-download")]
        private bool CanStartDownload => !_downloadInProgress;

        [UIValue("profile-loaded")]
        private bool ProfileLoaded => _profile != null;

        [UIValue("header-title")]
        private string HeaderTitle => _profile?.Name ?? (IsLocalTarget ? "My profile" : "Player profile");

        [UIValue("pp-text")]
        private string PPText => _profile == null ? string.Empty : LeaderboardFormatting.PPPill(_profile.Stats.TotalPP);

        [UIValue("rank-summary")]
        private string RankSummary {
            get {
                if (_profile == null) {
                    return string.Empty;
                }

                PlayerStats stats = _profile.Stats;
                string global = stats.Rank > 0 ? "#" + LeaderboardFormatting.Number(stats.Rank) : "Unranked";
                string country = stats.CountryRank > 0 ? $"  ·  #{LeaderboardFormatting.Number(stats.CountryRank)} {_profile.Country}" : string.Empty;
                return global + country;
            }
        }

        [UIValue("notice-text")]
        private string NoticeText => _notice ?? string.Empty;

        internal void Prepare(string playerId, PlayerPlaysTab initialTab) {
            _targetPlayerId = playerId;
            _tab = initialTab;
            _profile = null;
            _searchQuery = string.Empty;
            Page = 1;
            _pendingRefresh = true;
            CancelDownload();
            NotifyHeaderChanged();
            UpdateSearchUi();
            ApplyHeaderProfile();
            if (TableSource != null) {
                ApplyTab();
                if (isActivated) {
                    _pendingRefresh = false;
                    Refresh(RevealFromBelow).RunTask();
                }
            }
        }

        internal void ApplyProfile(Players.Domain.PlayerProfile profile) {
            _profile = profile;
            NotifyHeaderChanged();
            ApplyHeaderProfile();
        }

        [UIAction("#post-parse")]
        private void Parsed() {
            if (_replayIcon == null) {
                _replayIcon = SpriteFactory.Create(EmbeddedResources.Read(Assembly.GetExecutingAssembly(), "ScoreSaber.Resources.replay.png"));
            }

            _defaultNameFont = _nameText.fontSharedMaterial;
            _crownImage = null;
            _avatarBinding?.Dispose();
            _flagBinding?.Dispose();
            _downloadCoverBinding?.Dispose();
            _avatarBinding = new RemoteImageBinding(_avatarImage, _remoteImageService, Utilities.ImageResources.BlankSprite, circular: true);
            _flagBinding = new RemoteImageBinding(_flagImage, _remoteImageService);
            _downloadCoverBinding = new RemoteImageBinding(_downloadCoverImage, _remoteImageService);
            if (_confirmDownloadButton != null) {
                _confirmDownloadButton.Background.DefaultColor = LeaderboardStyle.Primary;
                _confirmDownloadButton.Background.HighlightColor = LeaderboardStyle.PrimaryHover;
            }

            foreach (FilterPill<PlayerPlaysTab> pill in _tabPills) {
                pill.Configure(_materials);
            }

            InitializeList(PlayRowView.RowHeight,
                row => row.Initialize(_remoteImageService, _materials, _deviceIcons, _replayIcon, play => OpenMap(play).RunTask(), play => StartReplay(play).RunTask(), Animator),
                (row, play) => row.Bind(play, _playsService.ReplaySource(play, _targetPlayerId)));
            ApplyTab();
            UpdateSearchUi();
            ApplyHeaderProfile();
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling) {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            if (_pendingRefresh || addedToHierarchy) {
                _pendingRefresh = false;
                Page = 1;
                ApplyTab();
                Refresh(RevealFromBelow).RunTask();
            } else if (!firstActivation && (Status == ListStatus.Loading || Status == ListStatus.Error)) {
                Refresh(RevealFromBelow).RunTask();
            }
        }

        protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling) {
            CancelAction();
            CancelHeaderLoad();
            CancelDownload();
            _searchKeyboard?.Hide(false);
            _downloadModal?.Hide(false);
            base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
        }

        protected override void OnDestroy() {
            CancelAction();
            CancelHeaderLoad();
            CancelDownload();
            _avatarBinding?.Dispose();
            _flagBinding?.Dispose();
            _downloadCoverBinding?.Dispose();
            SpriteFactory.Destroy(_replayIcon);
            base.OnDestroy();
        }

        [UIAction("open-search")]
        private void OpenSearch() {
            _downloadModal?.Hide(false);
            UIElements.ShowModal(_searchKeyboard);
            _searchKeyboard.GetComponent<ModalKeyboard>()?.SetText(_searchQuery);
        }

        [UIAction("search-entered")]
        private void SearchEntered(string value) => ApplySearch(value);

        [UIAction("clear-search")]
        private void ClearSearch() => ApplySearch(string.Empty);

        internal void ApplySearch(string value) {
            string normalized = value?.Trim() ?? string.Empty;
            if (string.Equals(_searchQuery, normalized, StringComparison.Ordinal)) {
                return;
            }

            _searchQuery = normalized;
            Page = 1;
            UpdateSearchUi();
            Refresh(RevealFromBelow).RunTask();
        }

        [UIAction("confirm-download")]
        private void ConfirmDownload() {
            if (_downloadInProgress || _pendingDownloadPlay == null) {
                return;
            }

            DownloadAndOpen(_pendingDownloadPlay, _pendingDownloadForReplay).RunTask();
        }

        [UIAction("cancel-download")]
        private void CancelDownloadClicked() {
            CancelDownload();
            _downloadModal?.Hide(true);
        }

        [UIAction("open-web")]
        private void OpenWeb() {
            string id = _profile?.Id ?? _targetPlayerId ?? _gameSessionService.LocalPlayerInfo?.playerId;
            if (!string.IsNullOrEmpty(id)) {
                Application.OpenURL(ScoreSaberEndpoints.Player(id));
            }
        }

        protected override async Task<(IReadOnlyList<PlayerPlay> Items, int TotalPages)> FetchPage(CancellationToken cancellationToken) {
            PagedResult<PlayerPlay> page = await _playsService.GetPage(_targetPlayerId, _tab, Page, cancellationToken, _searchQuery);
            return (page.Items, page.Metadata.TotalPages);
        }

        private void SelectTab(PlayerPlaysTab tab) {
            if (tab == _tab) {
                return;
            }

            _tab = tab;
            Page = 1;
            ApplyTab();
            Refresh(RevealFromBelow).RunTask();
        }

        private void ApplyHeaderProfile() {
            if (_nameText == null || _avatarBinding == null) {
                return;
            }

            CancelHeaderLoad();
            if (_profile == null) {
                _nameText.color = LeaderboardStyle.Foreground;
                if (_defaultNameFont != null) {
                    _nameText.fontSharedMaterial = _defaultNameFont;
                }
                _avatarBinding.Clear();
                _flagBinding.Clear();
                _prefixImage.gameObject.SetActive(false);
                return;
            }

            _nameText.color = LeaderboardStyle.PlayerName(_profile);
            _avatarBinding.Load(_profile.Avatar);
            _flagBinding.Load(ScoreSaberEndpoints.Flag(_profile.Country));

            _headerCancellation = new CancellationTokenSource();
            CancellationToken cancellationToken = _headerCancellation.Token;
            ApplyHeaderExtras(_profile.Id, cancellationToken).RunTask();
        }

        private async Task ApplyHeaderExtras(string playerId, CancellationToken cancellationToken) {
            Material nameFont = PlayerPresentation.UsesFurryFont(playerId) ? await _materials.GetFurryFontMaterial() : _defaultNameFont;
            if (!cancellationToken.IsCancellationRequested && _nameText != null && nameFont != null) {
                _nameText.fontSharedMaterial = nameFont;
            }

            Tuple<string, string> crown = PlayerPresentation.GetCrownDetails(playerId);
            bool hasCrown = !string.IsNullOrEmpty(crown.Item1);
            if (_prefixImage != null) {
                _prefixImage.gameObject.SetActive(hasCrown);
                _prefixImage.GetComponent<HoverHint>().text = crown.Item2;
            }

            if (!hasCrown || crown.Item1 == _crownImage) {
                return;
            }

            _crownImage = null;
            try {
                await _prefixImage.SetImageAsync(crown.Item1);
                if (!cancellationToken.IsCancellationRequested && _prefixImage != null) {
                    _crownImage = crown.Item1;
                }
            } catch (Exception ex) when (!cancellationToken.IsCancellationRequested) {
                Plugin.Log.Warn($"Failed to load crown image {crown.Item1}: {ex.Message}");
            }
        }

        private async Task OpenMap(PlayerPlay play) {
            if (_actionInProgress) {
                return;
            }

            CancelAction();
            _actionCancellation = new CancellationTokenSource();
            CancellationToken cancellationToken = _actionCancellation.Token;
            _actionInProgress = true;
            try {
                (BeatmapLevel Level, BeatmapKey Key)? map = await _playsService.ResolveMap(play.Leaderboard, cancellationToken);
                if (cancellationToken.IsCancellationRequested || !isActiveAndEnabled) {
                    return;
                }

                if (map == null) {
                    if (_playsService.CanDownload(play.Leaderboard)) {
                        PromptDownload(play, forReplay: false);
                    } else {
                        SetNotice($"Install {play.Leaderboard.SongName} to play this map");
                    }
                    return;
                }

                SetNotice(null);
                MapSelected?.Invoke(map.Value.Level, map.Value.Key);
            } catch (Exception) when (cancellationToken.IsCancellationRequested) {
            } catch (OperationCanceledException) {
            } catch (Exception ex) {
                Plugin.Log.Error($"Failed to open map {play.Leaderboard.SongName}: {ex}");
                if (!cancellationToken.IsCancellationRequested && isActiveAndEnabled) {
                    SetNotice("Couldn't open this map, error written to log");
                }
            } finally {
                _actionInProgress = false;
            }
        }

        private async Task StartReplay(PlayerPlay play) {
            if (_actionInProgress) {
                return;
            }

            CancelAction();
            _actionCancellation = new CancellationTokenSource();
            CancellationToken cancellationToken = _actionCancellation.Token;
            _actionInProgress = true;
            try {
                (BeatmapLevel Level, BeatmapKey Key)? map = await _playsService.ResolveMap(play.Leaderboard, cancellationToken);
                if (cancellationToken.IsCancellationRequested || !isActiveAndEnabled) {
                    return;
                }

                if (map == null) {
                    if (_playsService.CanDownload(play.Leaderboard)) {
                        PromptDownload(play, forReplay: true);
                    } else {
                        SetNotice($"Install {play.Leaderboard.SongName} to watch this replay");
                    }
                    return;
                }

                SetNotice("Loading replay...");
                await _playsService.StartReplay(play, map.Value, cancellationToken);
                if (!cancellationToken.IsCancellationRequested && isActiveAndEnabled) {
                    SetNotice(null);
                }
            } catch (Exception) when (cancellationToken.IsCancellationRequested) {
            } catch (OperationCanceledException) {
            } catch (Exception ex) {
                Plugin.Log.Error($"Failed to start replay: {ex}");
                if (!cancellationToken.IsCancellationRequested && isActiveAndEnabled) {
                    SetNotice("Couldn't start the replay, error written to log");
                }
            } finally {
                _actionInProgress = false;
            }
        }

        private void PromptDownload(PlayerPlay play, bool forReplay) {
            CancelDownload();
            _pendingDownloadPlay = play;
            _pendingDownloadForReplay = forReplay;
            _downloadStatus = string.Empty;
            _downloadInProgress = false;
            _downloadCoverBinding?.Load(play.Leaderboard.CoverImage);
            NotifyDownloadChanged();
            _searchKeyboard?.Hide(false);
            UIElements.ShowModal(_downloadModal);
        }

        private async Task DownloadAndOpen(PlayerPlay play, bool forReplay) {
            CancelDownload();
            _downloadCancellation = new CancellationTokenSource();
            CancellationToken cancellationToken = _downloadCancellation.Token;
            _downloadInProgress = true;
            _downloadStatus = "Downloading from BeatSaver...";
            NotifyDownloadChanged();

            try {
                (BeatmapLevel Level, BeatmapKey Key)? map = await _playsService.DownloadAndResolveMap(
                    play.Leaderboard,
                    status => {
                        if (!cancellationToken.IsCancellationRequested && isActiveAndEnabled) {
                            _downloadStatus = status;
                            NotifyPropertyChanged(nameof(DownloadStatus));
                        }
                    },
                    cancellationToken);

                if (cancellationToken.IsCancellationRequested || !isActiveAndEnabled) {
                    return;
                }

                bool modalStillOpen = _downloadModal != null && _downloadModal.gameObject.activeInHierarchy;
                _downloadInProgress = false;
                if (map == null) {
                    _downloadStatus = "Downloaded map couldn't be loaded for this difficulty.";
                    NotifyDownloadChanged();
                    return;
                }

                _downloadStatus = string.Empty;
                NotifyDownloadChanged();
                _downloadModal?.Hide(true);
                if (!modalStillOpen) {
                    return;
                }

                SetNotice(null);
                if (forReplay) {
                    StartReplay(play).RunTask();
                } else {
                    MapSelected?.Invoke(map.Value.Level, map.Value.Key);
                }
            } catch (Exception) when (cancellationToken.IsCancellationRequested) {
            } catch (OperationCanceledException) {
            } catch (Exception ex) {
                Plugin.Log.Error($"Failed to download map {play.Leaderboard.SongName}: {ex}");
                if (!cancellationToken.IsCancellationRequested && isActiveAndEnabled) {
                    _downloadInProgress = false;
                    _downloadStatus = "Couldn't download this map from BeatSaver.";
                    NotifyDownloadChanged();
                }
            }
        }

        private void CancelDownload() {
            _downloadCancellation?.Cancel();
            _downloadCancellation?.Dispose();
            _downloadCancellation = null;
            if (_downloadInProgress) {
                _downloadInProgress = false;
                NotifyDownloadChanged();
            }
        }

        private void UpdateSearchUi() {
            NotifyPropertyChanged(nameof(SearchQuery));
            NotifyPropertyChanged(nameof(HasSearch));
            NotifyPropertyChanged(nameof(SearchButtonText));
            if (_searchButton != null) {
                _searchButton.Background.DefaultColor = HasSearch ? LeaderboardStyle.Primary : LeaderboardStyle.Control;
            }
        }

        private void NotifyDownloadChanged() {
            NotifyPropertyChanged(nameof(DownloadTitle));
            NotifyPropertyChanged(nameof(DownloadSubtitle));
            NotifyPropertyChanged(nameof(DownloadPrompt));
            NotifyPropertyChanged(nameof(DownloadStatus));
            NotifyPropertyChanged(nameof(DownloadInProgress));
            NotifyPropertyChanged(nameof(CanStartDownload));
        }

        private void CancelAction() {
            _actionCancellation?.Cancel();
            _actionCancellation?.Dispose();
            _actionCancellation = null;
        }

        private void CancelHeaderLoad() {
            _headerCancellation?.Cancel();
            _headerCancellation?.Dispose();
            _headerCancellation = null;
        }

        private void NotifyHeaderChanged() {
            NotifyPropertyChanged(nameof(ProfileLoaded));
            NotifyPropertyChanged(nameof(HeaderTitle));
            NotifyPropertyChanged(nameof(PPText));
            NotifyPropertyChanged(nameof(RankSummary));
        }

        private void ApplyTab() {
            foreach (FilterPill<PlayerPlaysTab> pill in _tabPills) {
                pill.SetSelected(pill.Key == _tab);
            }

            SetNotice(null);
        }

        private void SetNotice(string notice) {
            _notice = notice;
            NotifyPropertyChanged(nameof(NoticeText));
        }
    }
}
