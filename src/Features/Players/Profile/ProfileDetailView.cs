using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using HMUI;
using ScoreSaber.Core;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Features.Leaderboards.UI;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Players.Services;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using Zenject;

namespace ScoreSaber.Features.Players.Profile {
    internal class ProfileDetailView : MonoBehaviour, INotifyPropertyChanged {
        private const int BadgeSlotCount = 6;
        private const float NameMaxWidth = 25f;
        private const float NameHeight = 5.6f;

        public event PropertyChangedEventHandler PropertyChanged;
        internal event Action<string> ScoresSelected;

        [UIComponent("profile-modal-root")]
        public ModalView profileModalRoot = null;
        [UIComponent("avatar-image")]
        private readonly ClickableImage _avatarImage = null;
        [UIComponent("flag-image")]
        private readonly ImageView _flagImage = null;
        [UIComponent("prefix-image")]
        private readonly ImageView _prefixImage = null;
        [UIComponent("name-text")]
        private readonly CurvedTextMeshPro _nameText = null;
        [UIComponent("status-tag")]
        private readonly RectTransform _statusTag = null;
        [UIComponent("status-text")]
        private readonly CurvedTextMeshPro _statusText = null;
        [UIComponent("pp-text")]
        private readonly CurvedTextMeshPro _ppText = null;
        [UIComponent("followers-text")]
        private readonly CurvedTextMeshPro _followersText = null;
        [UIComponent("global-rank-text")]
        private readonly CurvedTextMeshPro _globalRankText = null;
        [UIComponent("rank-change-icon")]
        private readonly ImageView _rankChangeIcon = null;
        [UIComponent("rank-change-text")]
        private readonly CurvedTextMeshPro _rankChangeText = null;
        [UIComponent("country-rank-image")]
        private readonly ImageView _countryRankImage = null;
        [UIComponent("country-rank-text")]
        private readonly CurvedTextMeshPro _countryRankText = null;
        [UIComponent("headset-image")]
        private readonly ImageView _headsetImage = null;
        [UIComponent("left-controller-image")]
        private readonly ImageView _leftControllerImage = null;
        [UIComponent("right-controller-image")]
        private readonly ImageView _rightControllerImage = null;
        [UIComponent("profile-content")]
        private readonly RectTransform _content = null;
        [UIComponent("badges")]
        private readonly RectTransform _badges = null;

        private readonly StatCard _rankedPlaysCard = new StatCard("Ranked plays");
        private readonly StatCard _rankedScoreCard = new StatCard("Ranked score");
        private readonly StatCard _rankedAccuracyCard = new StatCard("Ranked acc");
        private readonly StatCard _weightedAccuracyCard = new StatCard("Weighted acc");
        private readonly StatCard _totalPlaysCard = new StatCard("Total plays");
        private readonly StatCard _totalScoreCard = new StatCard("Total score");
        private readonly StatCard _joinedCard = new StatCard("Joined");
        private readonly StatCard _replaysCard = new StatCard("Replay views");
        private readonly BadgeSlot[] _badgeSlots = Enumerable.Range(0, BadgeSlotCount).Select(_ => new BadgeSlot()).ToArray();
        private StatCard[] _statCards;
        private List<object> _statCardHosts;
        private List<object> _badgeSlotHosts;
        private UnityEngine.Component[] _statCardRoots;

        private PlayerProfileService _playerProfileService;
        private ScoreSaberUIMaterials _materials;
        private RemoteImageService _remoteImageService;
        private LeaderboardDeviceIconService _deviceIcons;
        private UIAnimator _animator;
        private RemoteImageBinding _avatarBinding;
        private RemoteImageBinding _flagBinding;
        private RemoteImageBinding _countryRankBinding;
        private PlayerProfile _player;
        private CancellationTokenSource _loadCancellation;
        private IDisposable _hotReload;
        private bool _loading;
        private Sprite _caretUp;
        private Sprite _caretDown;
        private Material _nameFont;
        private string _crownImage;

        [Inject]
        private void Construct(PlayerProfileService playerProfileService, ScoreSaberUIMaterials materials, RemoteImageService remoteImageService, LeaderboardDeviceIconService deviceIcons, UIAnimator animator) {
            _animator = animator;
            _playerProfileService = playerProfileService;
            _materials = materials;
            _remoteImageService = remoteImageService;
            _deviceIcons = deviceIcons;
            ConfigureImages();
        }

        private StatCard[] AllStatCards => _statCards ??= new[] {
            _rankedPlaysCard, _rankedScoreCard, _rankedAccuracyCard, _weightedAccuracyCard,
            _totalPlaysCard, _totalScoreCard, _joinedCard, _replaysCard
        };

        [UIValue("stat-cards")]
        private List<object> StatCards => _statCardHosts ??= AllStatCards.Cast<object>().ToList();

        [UIValue("badge-slots")]
        private List<object> BadgeSlots => _badgeSlotHosts ??= _badgeSlots.Cast<object>().ToList();

        [UIValue("profile-set")]
        private bool ProfileSet => !_loading;

        [UIValue("profile-set-loading")]
        private bool Loading => _loading;

        [UIAction("#post-parse")]
        protected void Parsed() {
            _nameFont = _nameText.fontSharedMaterial;
            _crownImage = null;
            _statCardRoots = AllStatCards.Select(card => card.Card).ToArray();
            PointerTarget nameTarget = _nameText.gameObject.GetComponent<PointerTarget>() ?? _nameText.gameObject.AddComponent<PointerTarget>();
            nameTarget.Clicked = OnNameClicked;
            nameTarget.Hovered = hovered => _nameText.fontStyle = hovered && _player != null
                ? (FontStyles.Bold | FontStyles.Italic | FontStyles.Underline)
                : (FontStyles.Bold | FontStyles.Italic);
            UIElements.Skew(_statusTag?.GetComponent<ImageView>());
            foreach (UnityEngine.Component cardRoot in _statCardRoots) {
                UIElements.Skew(cardRoot?.GetComponent<ImageView>());
            }
            ConfigureImages();
        }

        internal void Show() => UIElements.ShowModal(profileModalRoot);

        internal void Hide(bool animated = true) {
            CancelLoad();
            if (_nameText != null) {
                _nameText.fontStyle = FontStyles.Bold | FontStyles.Italic;
            }
            profileModalRoot?.Hide(animated);
        }

        internal void UseHotReload(IDisposable hotReload) {
            _hotReload?.Dispose();
            _hotReload = hotReload;
        }

        private void OnNameClicked() {
            if (_player == null) {
                return;
            }

            UIElements.PlayClickSound();
            OpenScores();
        }

        [UIAction("open-scores")]
        private void OpenScores() {
            if (_player == null) {
                return;
            }

            string playerId = _player.Id;
            Hide(false);
            ScoresSelected?.Invoke(playerId);
        }

        [UIAction("open-profile")]
        private void OpenProfile() {
            if (_player != null) {
                Application.OpenURL(ScoreSaberEndpoints.Player(_player.Id));
            }
        }

        internal async Task ShowProfile(string playerId) {
            CancelLoad();
            _loadCancellation = new CancellationTokenSource();
            CancellationToken cancellationToken = _loadCancellation.Token;
            SetLoadingState(true);

            try {
                PlayerProfile player = await _playerProfileService.GetPlayerProfileWithHistory(playerId, cancellationToken);
                if (cancellationToken.IsCancellationRequested) {
                    return;
                }

                Material nameFont = PlayerPresentation.UsesFurryFont(player.Id) ? await _materials.GetFurryFontMaterial() : _nameFont;
                if (cancellationToken.IsCancellationRequested) {
                    return;
                }

                _nameText.fontSharedMaterial = nameFont;

                Apply(player, cancellationToken);
                SetLoadingState(false);
                _animator.Settle(_content);
                _animator.SettleAll(_statCardRoots ??= AllStatCards.Select(card => card.Card).ToArray(), 0.08f);
            } catch (Exception) when (cancellationToken.IsCancellationRequested) {
            } catch (Exception ex) {
                Plugin.Log.Error($"Failed to load player profile {playerId}: {ex}");
                SetLoadingState(false);
                profileModalRoot?.Hide(true);
            }
        }

        public void SetLoadingState(bool loading) {
            _loading = loading;
            NotifyPropertyChanged(nameof(ProfileSet));
            NotifyPropertyChanged(nameof(Loading));
        }

        private void OnDestroy() {
            CancelLoad();
            _hotReload?.Dispose();
            DisposeBindings();
            SpriteFactory.Destroy(_caretUp);
            SpriteFactory.Destroy(_caretDown);
        }

        private void CancelLoad() {
            _loadCancellation?.Cancel();
            _loadCancellation?.Dispose();
            _loadCancellation = null;
        }

        private void NotifyPropertyChanged(string propertyName) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        private void ConfigureImages() {
            if (_materials == null || _avatarImage == null) {
                return;
            }

            DisposeBindings();
            if (_caretUp == null) {
                _caretUp = SpriteFactory.Create(EmbeddedResources.Read(Assembly.GetExecutingAssembly(), "ScoreSaber.Resources.icons.caret-up.png"));
                _caretDown = SpriteFactory.Create(EmbeddedResources.Read(Assembly.GetExecutingAssembly(), "ScoreSaber.Resources.icons.caret-down.png"));
            }
            _avatarBinding = new RemoteImageBinding(_avatarImage, _remoteImageService, Utilities.ImageResources.BlankSprite, circular: true);
            _flagBinding = new RemoteImageBinding(_flagImage, _remoteImageService);
            _countryRankBinding = new RemoteImageBinding(_countryRankImage, _remoteImageService);
            foreach (BadgeSlot slot in _badgeSlots) {
                slot.Bind(_remoteImageService);
            }
        }

        private void DisposeBindings() {
            _avatarBinding?.Dispose();
            _flagBinding?.Dispose();
            _countryRankBinding?.Dispose();
            foreach (BadgeSlot slot in _badgeSlots) {
                slot.Dispose();
            }
        }

        private void Apply(PlayerProfile player, CancellationToken cancellationToken) {
            _player = player;
            PlayerStats stats = player.Stats;

            _avatarBinding.Load(player.Avatar);
            string flag = ScoreSaberEndpoints.Flag(player.Country);
            _flagBinding.Load(flag);
            _countryRankBinding.Load(flag);
            ApplyCrown(player.Id, cancellationToken);

            _nameText.fontStyle = FontStyles.Bold | FontStyles.Italic;
            _nameText.raycastTarget = true;
            _nameText.text = player.Name;
            float preferred = _nameText.GetPreferredValues(player.Name).x;
            UIElements.FixTextSize(_nameText, preferred > 0f ? Mathf.Min(preferred + 0.4f, NameMaxWidth) : NameMaxWidth, NameHeight);
            _nameText.color = LeaderboardStyle.PlayerName(player);
            string status = player.Banned ? "BANNED" : player.Inactive ? "INACTIVE" : null;
            _statusTag.gameObject.SetActive(status != null);
            _statusText.text = status ?? string.Empty;
            _statusText.color = player.Banned ? LeaderboardStyle.Negative : LeaderboardStyle.Muted;

            _ppText.text = LeaderboardFormatting.PPPill(stats.TotalPP);
            string followers = player.Followers == 1 ? "follower" : "followers";
            _followersText.text = $"{LeaderboardFormatting.Number(player.Followers)} {followers} · {LeaderboardFormatting.Number(player.Following)} following";

            _globalRankText.text = "#" + LeaderboardFormatting.Number(stats.Rank);
            _countryRankText.text = "#" + LeaderboardFormatting.Number(stats.CountryRank);
            ApplyRanksClimbed(RanksClimbedThisWeek(player));

            _deviceIcons.ShowHeadset(_headsetImage, stats.Device.HMD);
            _deviceIcons.ShowController(_leftControllerImage, stats.Device.ControllerLeft, stats.Device.HMD, true);
            _deviceIcons.ShowController(_rightControllerImage, stats.Device.ControllerRight, stats.Device.HMD, false);

            _rankedPlaysCard.Set(LeaderboardFormatting.Number(stats.TotalPlayedRankedLeaderboards));
            _rankedScoreCard.Set(LeaderboardFormatting.Compact(stats.TotalRankedScore));
            _rankedAccuracyCard.Set(Percent(stats.AverageAccuracy), LeaderboardStyle.Accuracy);
            _weightedAccuracyCard.Set(Percent(stats.WeightedAverageAccuracy));
            _totalPlaysCard.Set(LeaderboardFormatting.Number(stats.TotalPlayedLeaderboards));
            _totalScoreCard.Set(LeaderboardFormatting.Compact(stats.TotalScore));
            _replaysCard.Set(LeaderboardFormatting.Number(stats.TotalReplayViews));
            _joinedCard.Set(player.CreatedAt == default ? "Unknown" : player.CreatedAt.ToLocalTime().ToString("MMM yyyy", CultureInfo.InvariantCulture));

            _badges.gameObject.SetActive(player.Badges.Count > 0);
            for (int i = 0; i < _badgeSlots.Length; i++) {
                _badgeSlots[i].Apply(i < player.Badges.Count ? player.Badges[i] : null);
            }
        }

        private void ApplyCrown(string playerId, CancellationToken cancellationToken) {
            Tuple<string, string> crown = PlayerPresentation.GetCrownDetails(playerId);
            bool hasCrown = !string.IsNullOrEmpty(crown.Item1);
            _prefixImage.gameObject.SetActive(hasCrown);
            _prefixImage.GetComponent<HoverHint>().text = crown.Item2;
            if (!hasCrown || crown.Item1 == _crownImage) {
                return;
            }

            _crownImage = null;
            LoadCrownImage(crown.Item1, cancellationToken).RunTask();
        }

        private async Task LoadCrownImage(string image, CancellationToken cancellationToken) {
            try {
                await _prefixImage.SetImageAsync(image);
                if (!cancellationToken.IsCancellationRequested && _prefixImage != null) {
                    _crownImage = image;
                }
            } catch (Exception ex) when (!cancellationToken.IsCancellationRequested) {
                Plugin.Log.Warn($"Failed to load crown image {image}: {ex.Message}");
            }
        }

        private static int RanksClimbedThisWeek(PlayerProfile player) {
            DateTimeOffset weekAgo = DateTimeOffset.UtcNow.AddDays(-7);
            PlayerHistoryPoint then = player.GlobalHistory
                .Where(point => point.CreatedAt <= weekAgo && point.Rank > 0)
                .OrderByDescending(point => point.CreatedAt)
                .FirstOrDefault();
            return then == null || player.Stats.Rank == 0 ? 0 : then.Rank - player.Stats.Rank;
        }

        private void ApplyRanksClimbed(int ranksClimbed) {
            bool visible = ranksClimbed != 0;
            _rankChangeIcon.gameObject.SetActive(visible);
            _rankChangeText.gameObject.SetActive(visible);
            if (!visible) {
                return;
            }

            Color color = ranksClimbed > 0 ? LeaderboardStyle.Positive : LeaderboardStyle.Negative;
            _rankChangeIcon.sprite = ranksClimbed > 0 ? _caretUp : _caretDown;
            _rankChangeIcon.color = color;
            _rankChangeText.color = color;
            _rankChangeText.text = LeaderboardFormatting.Number(Math.Abs(ranksClimbed));
        }

        private static string Percent(double value) => value.ToString("0.00", CultureInfo.InvariantCulture) + "%";

        private sealed class BadgeSlot : IDisposable {
            [UIComponent("image")]
            private readonly ImageView _image = null;

            private RemoteImageBinding _binding;

            internal void Bind(RemoteImageService remoteImageService) {
                _binding?.Dispose();
                _binding = new RemoteImageBinding(_image, remoteImageService, animated: true);
            }

            internal void Apply(PlayerBadge badge) {
                _binding.Load(badge?.Image);
                _image.GetComponent<HoverHint>().text = badge?.Description ?? string.Empty;
            }

            public void Dispose() => _binding?.Dispose();
        }
    }
}
