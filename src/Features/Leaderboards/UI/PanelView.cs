using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using BeatSaberMarkupLanguage.ViewControllers;
using HMUI;
using ScoreSaber.Core;
using ScoreSaber.Core.Configuration;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Features.Players.Domain;
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Tweening;
using Zenject;

namespace ScoreSaber.Features.Leaderboards.UI {
    [HotReload(RelativePathToLayout = @"./PanelView.bsml")]
    [ViewDefinition("ScoreSaber.Features.Leaderboards.UI.PanelView.bsml")]
    internal sealed class PanelView : BSMLAutomaticViewController {
        private const float PromptHiddenY = 6f;
        private const float PromptVisibleY = 9.5f;
        private const float UpdateHeight = 5.2f;
        private const string PromptShow = "prompt-show";
        private const string PromptDismiss = "prompt-dismiss";
        private const string UpdateShow = "update-show";
        private const string UpdateDismiss = "update-dismiss";

        private static readonly string[] StateBindings = {
            nameof(PlayerActive),
            nameof(PlaceholderActive),
            nameof(SkeletonActive),
            nameof(MessageActive),
            nameof(MessageText),
            nameof(PlayerNameText),
            nameof(PPText),
            nameof(FollowersText),
            nameof(GlobalRankText),
            nameof(CountryRankText),
            nameof(FollowersActive),
            nameof(RanksActive),
            nameof(DevicesActive),
            nameof(BadgesActive)
        };

        [UIComponent("avatar-image")]
        private readonly ImageView _avatarImage = null;
        [UIComponent("country-image")]
        private readonly ImageView _countryImage = null;
        [UIComponent("country-rank-image")]
        private readonly ImageView _countryRankImage = null;
        [UIComponent("player-name")]
        private readonly ClickableText _playerName = null;
        [UIComponent("headset-image")]
        private readonly ImageView _headsetImage = null;
        [UIComponent("left-controller-image")]
        private readonly ImageView _leftControllerImage = null;
        [UIComponent("right-controller-image")]
        private readonly ImageView _rightControllerImage = null;
        [UIComponent("badge-one")]
        private readonly ImageView _badgeOne = null;
        [UIComponent("badge-two")]
        private readonly ImageView _badgeTwo = null;
        [UIComponent("badge-three")]
        private readonly ImageView _badgeThree = null;
        [UIComponent("badge-four")]
        private readonly ImageView _badgeFour = null;
        [UIComponent("player-root")]
        private readonly RectTransform _playerRoot = null;
        [UIComponent("placeholder")]
        private readonly RectTransform _placeholder = null;
        [UIComponent("prompt-root")]
        private readonly RectTransform _promptRoot = null;
        [UIComponent("update-root")]
        private readonly RectTransform _updateRoot = null;
        [UIComponent("menu-button")]
        private readonly RectTransform _menuButton = null;
        [UIComponent("global-rank-content")]
        private readonly RectTransform _globalRankContent = null;
        [UIComponent("country-rank-content")]
        private readonly RectTransform _countryRankContent = null;

        internal RectTransform MenuButton => _menuButton;

        private SettingsService _settings;
        private RemoteImageService _remoteImageService;
        private ScoreSaberUIMaterials _materials;
        private LeaderboardDeviceIconService _deviceIcons;
        private UIAnimator _animator;
        private RemoteImageBinding _avatarBinding;
        private RemoteImageBinding _countryBinding;
        private RemoteImageBinding _countryRankBinding;
        private BadgeBinding[] _badgeBindings = Array.Empty<BadgeBinding>();
        private CanvasGroup _promptCanvasGroup;
        private CanvasGroup _updateCanvasGroup;
        private LocalPlayerPanelState _state = LocalPlayerPanelState.Loading;

        private double _shownPP;
        private string _shownPlayerId;
        private PromptState _prompt = PromptState.Hidden;
        private string _promptText = string.Empty;
        private string _updateVersion;
        private bool _updateActive;

        internal event Action Ready;
        internal event Action Disabled;
        internal event Action MenuSelected;
        internal event Action ProfileSelected;
        internal event Action GlobalRankSelected;
        internal event Action CountryRankSelected;
        internal event Action UpdateDismissed;

        [Inject]
        private void Construct(
            SettingsService settings,
            RemoteImageService remoteImageService,
            ScoreSaberUIMaterials materials,
            LeaderboardDeviceIconService deviceIcons,
            UIAnimator animator) {

            _settings = settings;
            _remoteImageService = remoteImageService;
            _materials = materials;
            _deviceIcons = deviceIcons;
            _animator = animator;
        }

        [UIValue("player-active")]
        private bool PlayerActive => _state.Player != null;

        [UIValue("placeholder-active")]
        private bool PlaceholderActive => _state.Player == null;

        [UIValue("skeleton-active")]
        private bool SkeletonActive => _state.Player == null && _state.Message == null;

        [UIValue("message-active")]
        private bool MessageActive => _state.Player == null && _state.Message != null;

        [UIValue("message-text")]
        private string MessageText => _state.Message ?? string.Empty;

        [UIValue("player-name-text")]
        private string PlayerNameText => _state.Player?.Name ?? string.Empty;

        [UIValue("pp-text")]
        private string PPText => _state.Player == null ? string.Empty : LeaderboardFormatting.PPPill(_shownPP);

        [UIValue("followers-text")]
        private string FollowersText {
            get {
                PlayerProfile player = _state.Player;
                if (player == null) {
                    return string.Empty;
                }

                string followers = player.Followers == 1 ? "Follower" : "Followers";
                return $"{LeaderboardFormatting.Number(player.Followers)} {followers} · {LeaderboardFormatting.Number(player.Following)} Following";
            }
        }

        [UIValue("followers-active")]
        private bool FollowersActive => _settings.Current.Shows(LeaderboardElement.ProfileFollowers);

        [UIValue("ranks-active")]
        private bool RanksActive => _settings.Current.Shows(LeaderboardElement.ProfileRanks);

        [UIValue("devices-active")]
        private bool DevicesActive => _settings.Current.Shows(LeaderboardElement.ProfileDevices);

        [UIValue("badges-active")]
        private bool BadgesActive => _settings.Current.Shows(LeaderboardElement.ProfileBadges);

        [UIValue("global-rank-text")]
        private string GlobalRankText => Rank(_state.Player?.Stats.Rank);

        [UIValue("country-rank-text")]
        private string CountryRankText => Rank(_state.Player?.Stats.CountryRank);

        [UIValue("prompt-active")]
        private bool PromptActive => _prompt != PromptState.Hidden;

        [UIValue("prompt-loader-active")]
        private bool PromptLoading => _prompt == PromptState.Loading;

        [UIValue("prompt-text")]
        private string PromptText {
            get => _promptText;
            set {
                _promptText = value;
                NotifyPropertyChanged(nameof(PromptText));
            }
        }

        [UIValue("update-active")]
        private bool UpdateActive => _updateActive;

        [UIValue("update-text")]
        private string UpdateText => string.IsNullOrEmpty(_updateVersion)
            ? string.Empty
            : $"<color=#FFD20A><b>Update available</b></color>  ·  ScoreSaber v{_updateVersion}";

        private string Rank(int? rank) {
            if (rank == null) {
                return string.Empty;
            }

            return _settings.Current.showLocalPlayerRank ? "#" + LeaderboardFormatting.Number(rank.Value) : "Hidden";
        }

        [UIAction("#post-parse")]
        private void Parsed() {
            DisposeImageBindings();

            if (TryGetComponent(out Touchable touchable)) {
                touchable.raycastTarget = false;
            }

            DisableChildRaycasts(_globalRankContent);
            DisableChildRaycasts(_countryRankContent);

            Sprite blankSprite = Utilities.ImageResources.BlankSprite;
            _avatarBinding = new RemoteImageBinding(_avatarImage, _remoteImageService, blankSprite, circular: true);
            _countryBinding = new RemoteImageBinding(_countryImage, _remoteImageService, blankSprite);
            _countryRankBinding = new RemoteImageBinding(_countryRankImage, _remoteImageService, blankSprite);
            _badgeBindings = new[] { _badgeOne, _badgeTwo, _badgeThree, _badgeFour }
                .Select(badge => new BadgeBinding(badge, new RemoteImageBinding(badge, _remoteImageService, fallback: null, animated: true)))
                .ToArray();
            _promptCanvasGroup = _promptRoot.gameObject.AddComponent<CanvasGroup>();
            UIElements.AddPillBackground(_updateRoot, UpdateHeight, _materials, LeaderboardStyle.Primary);
            _updateCanvasGroup = _updateRoot.gameObject.AddComponent<CanvasGroup>();

            ApplyState(_state);
            SyncUpdateNotice(animate: false);
            Ready?.Invoke();
        }

        internal void ApplyState(LocalPlayerPanelState state) {
            _state = state;
            foreach (string binding in StateBindings) {
                NotifyPropertyChanged(binding);
            }

            if (_avatarBinding == null) {
                return;
            }

            PlayerProfile player = state.Player;
            if (player == null) {
                ClearPlayer();
                if (_shownPlayerId != null || _placeholder.gameObject.activeInHierarchy) {
                    _animator.Settle(_placeholder);
                }

                _shownPlayerId = null;
                return;
            }

            AnimatePlayer(player);

            _playerName.DefaultColor = LeaderboardStyle.PlayerName(player);
            _avatarBinding.Load(player.Avatar);
            string flagUrl = ScoreSaberEndpoints.Flag(player.Country);
            _countryBinding.Load(flagUrl);
            _countryRankBinding.Load(flagUrl);

            PlayerDevice device = player.Stats.Device;
            _deviceIcons.ShowHeadset(_headsetImage, device.HMD);
            _deviceIcons.ShowController(_leftControllerImage, device.ControllerLeft, device.HMD, true);
            _deviceIcons.ShowController(_rightControllerImage, device.ControllerRight, device.HMD, false);

            for (int i = 0; i < _badgeBindings.Length; i++) {
                _badgeBindings[i].Apply(i < player.Badges.Count ? player.Badges[i] : null);
            }
        }

        private void ClearPlayer() {
            _avatarBinding.Clear();
            _countryBinding.Clear();
            _countryRankBinding.Clear();
            foreach (BadgeBinding badgeBinding in _badgeBindings) {
                badgeBinding.Apply(null);
            }
        }

        private void AnimatePlayer(PlayerProfile player) {
            double target = player.Stats.TotalPP;
            bool signedIn = _shownPlayerId != player.Id;
            _shownPlayerId = player.Id;
            if (signedIn) {
                _animator.Settle(_playerRoot);
                _animator.Pop(_avatarImage.transform, 0.85f, UIAnimator.Slow);
                _shownPP = 0d;
            }

            if (_shownPP == target) {
                return;
            }

            _animator.Count(_playerRoot, "pp", _shownPP, target, value => {
                _shownPP = value;
                NotifyPropertyChanged(nameof(PPText));
            }, signedIn ? 0.9f : UIAnimator.Slow, signedIn ? 0.12f : 0f);
        }

        internal void SetPromptInfo(string status, bool showLoadingIndicator, float? dismissAfter = null) =>
            SetPrompt(status, showLoadingIndicator, dismissAfter);

        internal void SetPromptError(string status, bool showLoadingIndicator, float? dismissAfter = null) =>
            SetPrompt($"<color=#fc8181>{status}</color>", showLoadingIndicator, dismissAfter);

        internal void SetPromptSuccess(string status, bool showLoadingIndicator, float? dismissAfter = null) =>
            SetPrompt($"<color=#89fc81>{status}</color>", showLoadingIndicator, dismissAfter);

        private void SetPrompt(string status, bool showLoadingIndicator, float? dismissAfter) {
            if (_promptRoot == null || !_settings.Current.showStatusText) {
                return;
            }

            bool wasShown = _prompt != PromptState.Hidden;
            KillPromptTweens();
            PromptText = status;
            SetPromptState(showLoadingIndicator ? PromptState.Loading : PromptState.Message);
            if (wasShown) {
                PlacePrompt(1f);
            } else {
                _animator.Tween(_promptRoot, PromptShow, 0f, 1f, 0.4f, PlacePrompt, EaseType.OutBack);
            }

            if (dismissAfter is float delay) {
                DismissPrompt(delay);
            }
        }

        private void DismissPrompt(float delay = 0f) {
            if (_prompt == PromptState.Hidden) {
                return;
            }

            bool immediate = delay <= 0f;
            float from = 1f;
            if (immediate) {
                _animator.Kill(_promptRoot, PromptShow);
                from = _promptCanvasGroup.alpha;
            }

            _animator.Tween(_promptRoot, PromptDismiss, from, 0f, 0.5f, PlacePrompt, EaseType.InOutCubic, delay, () => SetPromptState(PromptState.Hidden), startNow: immediate);
        }

        internal void SetUpdateNotice(string version) {
            _updateVersion = version;
            NotifyPropertyChanged(nameof(UpdateText));
            SyncUpdateNotice(animate: true);
        }

        private void SetPromptState(PromptState prompt) {
            _prompt = prompt;
            NotifyPropertyChanged(nameof(PromptLoading));
            NotifyPropertyChanged(nameof(PromptActive));
            SyncUpdateNotice(animate: prompt == PromptState.Hidden);
        }

        private void SyncUpdateNotice(bool animate) {
            if (_updateRoot == null) {
                return;
            }

            bool shouldShow = !string.IsNullOrEmpty(_updateVersion) && _prompt == PromptState.Hidden;
            if (shouldShow) {
                bool wasShown = _updateActive;
                KillUpdateTweens();
                SetUpdateActive(true);
                if (wasShown || !animate) {
                    PlaceUpdate(1f);
                } else {
                    _animator.Tween(_updateRoot, UpdateShow, 0f, 1f, 0.4f, PlaceUpdate, EaseType.OutBack);
                }

                return;
            }

            if (!_updateActive) {
                return;
            }

            KillUpdateTweens();
            if (!animate) {
                SetUpdateActive(false);
                return;
            }

            float from = _updateCanvasGroup.alpha;
            _animator.Tween(_updateRoot, UpdateDismiss, from, 0f, 0.3f, PlaceUpdate, EaseType.InOutCubic, 0f, () => SetUpdateActive(false), startNow: true);
        }

        private void SetUpdateActive(bool active) {
            if (_updateActive == active) {
                return;
            }

            _updateActive = active;
            NotifyPropertyChanged(nameof(UpdateActive));
        }

        private void PlacePrompt(float visibility) {
            Vector3 position = _promptRoot.localPosition;
            position.y = Mathf.LerpUnclamped(PromptHiddenY, PromptVisibleY, visibility);
            _promptRoot.localPosition = position;
            _promptCanvasGroup.alpha = Mathf.Clamp01(visibility);
        }

        private void PlaceUpdate(float visibility) {
            Vector3 position = _updateRoot.localPosition;
            position.y = Mathf.LerpUnclamped(PromptHiddenY, PromptVisibleY, visibility);
            _updateRoot.localPosition = position;
            _updateCanvasGroup.alpha = Mathf.Clamp01(visibility);
        }

        private void KillPromptTweens() {
            _animator.Kill(_promptRoot, PromptShow);
            _animator.Kill(_promptRoot, PromptDismiss);
        }

        private void KillUpdateTweens() {
            _animator.Kill(_updateRoot, UpdateShow);
            _animator.Kill(_updateRoot, UpdateDismiss);
        }

        [UIAction("dismiss-update")]
        private void DismissUpdate() {
            if (UpdateDismissed != null) {
                UpdateDismissed.Invoke();
            } else {
                SetUpdateNotice(null);
            }
        }

        [UIAction("clicked-menu")]
        private void ClickedMenu() => MenuSelected?.Invoke();

        [UIAction("clicked-profile")]
        private void ClickedProfile() => ProfileSelected?.Invoke();

        [UIAction("clicked-global-rank")]
        private void ClickedGlobalRank() => GlobalRankSelected?.Invoke();

        [UIAction("clicked-country-rank")]
        private void ClickedCountryRank() => CountryRankSelected?.Invoke();

        private static void DisableChildRaycasts(RectTransform root) {
            if (root == null) {
                return;
            }

            foreach (Graphic graphic in root.GetComponentsInChildren<Graphic>(true)) {
                graphic.raycastTarget = false;
            }
        }

        private void OnDisable() => Disabled?.Invoke();

        protected override void OnDestroy() {
            KillPromptTweens();
            KillUpdateTweens();
            DisposeImageBindings();
            base.OnDestroy();
        }

        private void DisposeImageBindings() {
            _avatarBinding?.Dispose();
            _countryBinding?.Dispose();
            _countryRankBinding?.Dispose();
            foreach (BadgeBinding badgeBinding in _badgeBindings) {
                badgeBinding.Dispose();
            }
        }

        private enum PromptState {
            Hidden,
            Message,
            Loading
        }

        private sealed class BadgeBinding : IDisposable {
            private readonly ImageView _image;
            private readonly HoverHint _hoverHint;
            private readonly RemoteImageBinding _binding;

            internal BadgeBinding(ImageView image, RemoteImageBinding binding) {
                _image = image;
                _hoverHint = image.GetComponent<HoverHint>();
                _binding = binding;
            }

            internal void Apply(PlayerBadge badge) {
                _binding.Load(badge?.Image);
                _image.raycastTarget = badge != null;
                _hoverHint.text = badge?.Description ?? string.Empty;
            }

            public void Dispose() => _binding.Dispose();
        }
    }
}
