using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;
using HMUI;
using ScoreSaber.Core;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Features.Leaderboards.UI;
using ScoreSaber.Features.Players.Domain;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Zenject;

namespace ScoreSaber.Features.MainMenu.MainFlow.PlayerProfile {
    [HotReload(RelativePathToLayout = @"./PlayerOverviewViewController.bsml")]
    [ViewDefinition("ScoreSaber.Features.MainMenu.MainFlow.PlayerProfile.PlayerOverviewViewController.bsml")]
    internal sealed class PlayerOverviewViewController : BSMLAutomaticViewController {
        private const int BadgeSlotCount = 6;

        [UIComponent("overview-content")]
        private readonly RectTransform _content = null;
        [UIComponent("followers-text")]
        private readonly CurvedTextMeshPro _followersText = null;
        [UIComponent("status-tag")]
        private readonly RectTransform _statusTag = null;
        [UIComponent("status-text")]
        private readonly CurvedTextMeshPro _statusText = null;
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

        private RemoteImageService _remoteImageService;
        private LeaderboardDeviceIconService _deviceIcons;
        private UIAnimator _animator;
        private RemoteImageBinding _countryRankBinding;
        private StatCard[] _statCards;
        private List<object> _statCardHosts;
        private List<object> _badgeSlotHosts;
        private Component[] _statCardRoots;
        private Sprite _caretUp;
        private Sprite _caretDown;
        private Players.Domain.PlayerProfile _profile;
        private bool _loading = true;
        private bool _error;

        [Inject]
        private void Construct(RemoteImageService remoteImageService, LeaderboardDeviceIconService deviceIcons, UIAnimator animator) {
            _remoteImageService = remoteImageService;
            _deviceIcons = deviceIcons;
            _animator = animator;
        }

        private StatCard[] AllStatCards => _statCards ??= new[] {
            _rankedPlaysCard, _rankedScoreCard, _rankedAccuracyCard, _weightedAccuracyCard,
            _totalPlaysCard, _totalScoreCard, _joinedCard, _replaysCard
        };

        [UIValue("stat-cards")]
        private List<object> StatCards => _statCardHosts ??= AllStatCards.Cast<object>().ToList();

        [UIValue("badge-slots")]
        private List<object> BadgeSlots => _badgeSlotHosts ??= _badgeSlots.Cast<object>().ToList();

        [UIValue("profile-loaded")]
        private bool ProfileLoaded => !_loading && !_error && _profile != null;

        [UIValue("loading")]
        private bool Loading => _loading;

        [UIValue("error")]
        private bool Error => !_loading && _error;

        internal void SetLoading() {
            _profile = null;
            _loading = true;
            _error = false;
            NotifyStateChanged();
        }

        internal void SetError() {
            _profile = null;
            _loading = false;
            _error = true;
            NotifyStateChanged();
        }

        internal void ApplyProfile(Players.Domain.PlayerProfile profile) {
            _profile = profile;
            _loading = false;
            _error = profile == null;
            NotifyStateChanged();
            RenderProfile(animate: isActiveAndEnabled);
        }

        [UIAction("#post-parse")]
        private void Parsed() {
            DisposeBindings();
            if (_caretUp == null) {
                _caretUp = SpriteFactory.Create(EmbeddedResources.Read(Assembly.GetExecutingAssembly(), "ScoreSaber.Resources.icons.caret-up.png"));
                _caretDown = SpriteFactory.Create(EmbeddedResources.Read(Assembly.GetExecutingAssembly(), "ScoreSaber.Resources.icons.caret-down.png"));
            }

            _countryRankBinding = new RemoteImageBinding(_countryRankImage, _remoteImageService);
            foreach (BadgeSlot slot in _badgeSlots) {
                slot.Bind(_remoteImageService);
            }

            _statCardRoots = AllStatCards.Select(card => card.Card).ToArray();
            RenderProfile(animate: false);
        }

        protected override void OnDestroy() {
            DisposeBindings();
            SpriteFactory.Destroy(_caretUp);
            SpriteFactory.Destroy(_caretDown);
            base.OnDestroy();
        }

        private void RenderProfile(bool animate) {
            if (_profile == null || _countryRankBinding == null) {
                return;
            }

            PlayerStats stats = _profile.Stats;
            string followers = _profile.Followers == 1 ? "follower" : "followers";
            _followersText.text = $"{LeaderboardFormatting.Number(_profile.Followers)} {followers} · {LeaderboardFormatting.Number(_profile.Following)} following";

            string status = _profile.Banned ? "BANNED" : _profile.Inactive ? "INACTIVE" : null;
            _statusTag.gameObject.SetActive(status != null);
            _statusText.text = status ?? string.Empty;
            _statusText.color = _profile.Banned ? LeaderboardStyle.Negative : LeaderboardStyle.Muted;

            _globalRankText.text = "#" + LeaderboardFormatting.Number(stats.Rank);
            _countryRankText.text = "#" + LeaderboardFormatting.Number(stats.CountryRank);
            _countryRankBinding.Load(ScoreSaberEndpoints.Flag(_profile.Country));
            ApplyRanksClimbed(RanksClimbedThisWeek(_profile));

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
            _joinedCard.Set(_profile.CreatedAt == default ? "Unknown" : _profile.CreatedAt.ToLocalTime().ToString("MMM yyyy", CultureInfo.InvariantCulture));

            _badges.gameObject.SetActive(_profile.Badges.Count > 0);
            for (int i = 0; i < _badgeSlots.Length; i++) {
                _badgeSlots[i].Apply(i < _profile.Badges.Count ? _profile.Badges[i] : null);
            }

            if (animate && _content != null) {
                _animator.Settle(_content);
                _animator.SettleAll(_statCardRoots ??= AllStatCards.Select(card => card.Card).ToArray(), 0.08f);
            }
        }

        private static int RanksClimbedThisWeek(Players.Domain.PlayerProfile player) {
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

        private void NotifyStateChanged() {
            NotifyPropertyChanged(nameof(ProfileLoaded));
            NotifyPropertyChanged(nameof(Loading));
            NotifyPropertyChanged(nameof(Error));
        }

        private void DisposeBindings() {
            _countryRankBinding?.Dispose();
            foreach (BadgeSlot slot in _badgeSlots) {
                slot.Dispose();
            }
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
