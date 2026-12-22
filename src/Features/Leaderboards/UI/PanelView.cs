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
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Tweening;
using Zenject;

namespace ScoreSaber.Features.Leaderboards.UI {
    [HotReload(RelativePathToLayout = @"./PanelView.bsml")]
    [ViewDefinition("ScoreSaber.Features.Leaderboards.UI.PanelView.bsml")]
    internal sealed class PanelView : BSMLAutomaticViewController {
        private const float PromptHiddenY = 7.6f;
        private const float PromptVisibleY = 11.2f;
        private const float PromptOverhang = 4f;
        private const float UpdateHeight = 5.2f;
        private const string PromptShow = "prompt-show";
        private const string PromptDismiss = "prompt-dismiss";
        private const string UpdateShow = "update-show";
        private const string UpdateDismiss = "update-dismiss";
        private static readonly Color HeaderFillLeft = new Color(0.07f, 0.205f, 0.36f, 0.66f);
        private static readonly Color HeaderFillRight = new Color(0.05f, 0.10f, 0.18f, 0.64f);
        private static readonly Color HeaderBorderLeft = new Color(0.48f, 0.76f, 0.96f, 0.44f);
        private static readonly Color HeaderBorderRight = new Color(0.72f, 0.88f, 0.98f, 0.38f);
        private static readonly Color MenuButtonIdle = new Color(0.74f, 0.86f, 1f, 0.56f);
        private static Sprite _headerRibbonSprite;
        private static Sprite _menuButtonSprite;

        private static readonly string[] StateBindings = {
            nameof(PlayerActive),
            nameof(PlaceholderActive),
            nameof(SkeletonActive),
            nameof(MessageActive),
            nameof(MessageText),
            nameof(PlayerNameText),
            nameof(PPText),
            nameof(GlobalRankText),
            nameof(CountryRankText),
            nameof(RanksActive),
            nameof(DevicesActive)
        };

        [UIComponent("panel-bar")]
        private readonly RectTransform _panelBar = null;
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
        [UIComponent("player-root")]
        private readonly RectTransform _playerRoot = null;
        [UIComponent("placeholder")]
        private readonly RectTransform _placeholder = null;
        [UIComponent("prompt-root")]
        private readonly RectTransform _promptRoot = null;
        [UIComponent("update-root")]
        private readonly RectTransform _updateRoot = null;
        [UIComponent("menu-button")]
        private readonly ClickableImage _menuButton = null;
        [UIComponent("menu-button-content")]
        private readonly RectTransform _menuButtonContent = null;
        [UIComponent("global-rank-card")]
        private readonly ClickableImage _globalRankCard = null;
        [UIComponent("global-rank-content")]
        private readonly RectTransform _globalRankContent = null;
        [UIComponent("global-rank-change")]
        private readonly RectTransform _globalRankChange = null;
        [UIComponent("global-rank-change-icon")]
        private readonly ImageView _globalRankChangeIcon = null;
        [UIComponent("global-rank-change-text")]
        private readonly CurvedTextMeshPro _globalRankChangeText = null;
        [UIComponent("country-rank-card")]
        private readonly ClickableImage _countryRankCard = null;
        [UIComponent("country-rank-content")]
        private readonly RectTransform _countryRankContent = null;

        internal RectTransform MenuButton => _menuButton != null ? _menuButton.rectTransform : null;

        private SettingsService _settings;
        private RemoteImageService _remoteImageService;
        private ScoreSaberUIMaterials _materials;
        private LeaderboardDeviceIconService _deviceIcons;
        private UIAnimator _animator;
        private RemoteImageBinding _avatarBinding;
        private RemoteImageBinding _countryBinding;
        private RemoteImageBinding _countryRankBinding;
        private CanvasGroup _promptCanvasGroup;
        private CanvasGroup _updateCanvasGroup;
        private Sprite _caretUp;
        private Sprite _caretDown;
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

        [UIValue("ranks-active")]
        private bool RanksActive => _settings.Current.Shows(LeaderboardElement.ProfileRanks);

        [UIValue("devices-active")]
        private bool DevicesActive => _settings.Current.Shows(LeaderboardElement.ProfileDevices);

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

            ConfigureRankCard(_globalRankCard, _globalRankContent);
            ConfigureRankCard(_countryRankCard, _countryRankContent);
            ConfigureMenuButton();
            if (_caretUp == null) {
                Assembly assembly = Assembly.GetExecutingAssembly();
                _caretUp = SpriteFactory.Create(EmbeddedResources.Read(assembly, "ScoreSaber.Resources.icons.caret-up.png"));
                _caretDown = SpriteFactory.Create(EmbeddedResources.Read(assembly, "ScoreSaber.Resources.icons.caret-down.png"));
            }

            Sprite blankSprite = Utilities.ImageResources.BlankSprite;
            _avatarBinding = new RemoteImageBinding(_avatarImage, _remoteImageService, blankSprite, circular: true);
            _countryBinding = new RemoteImageBinding(_countryImage, _remoteImageService, blankSprite);
            _countryRankBinding = new RemoteImageBinding(_countryRankImage, _remoteImageService, blankSprite);
            _promptCanvasGroup = _promptRoot.gameObject.AddComponent<CanvasGroup>();
            AddHeaderGradientBackground();
            UIElements.AddPillBackground(_updateRoot, UpdateHeight, _materials, LeaderboardStyle.Primary);
            _updateCanvasGroup = _updateRoot.gameObject.AddComponent<CanvasGroup>();

            ApplyState(_state);
            SyncUpdateNotice(animate: false);
            Ready?.Invoke();
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling) {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            RectMask2D screenMask = GetComponentInParent<RectMask2D>();
            if (screenMask != null) {
                screenMask.padding = new Vector4(0f, 0f, 0f, -PromptOverhang);
            }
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
            ApplyGlobalRankChange(player.Stats.RankChange);

            PlayerDevice device = player.Stats.Device;
            _deviceIcons.ShowHeadset(_headsetImage, device.HMD);
            _deviceIcons.ShowController(_leftControllerImage, device.ControllerLeft, device.HMD, true);
            _deviceIcons.ShowController(_rightControllerImage, device.ControllerRight, device.HMD, false);
        }

        private void ConfigureRankCard(ClickableImage card, RectTransform content) {
            if (card != null) {
                LayoutElement layout = card.TryGetComponent(out LayoutElement existing) ? existing : card.gameObject.AddComponent<LayoutElement>();
                layout.ignoreLayout = true;
                UIElements.Stretch(card.rectTransform);
                card.transform.SetAsFirstSibling();
            }

            DisableChildRaycasts(content);
        }

        private void ApplyGlobalRankChange(int rankChange) {
            if (_globalRankChange == null) {
                return;
            }

            bool visible = _settings.Current.showLocalPlayerRank && rankChange != 0;
            _globalRankChange.gameObject.SetActive(visible);
            if (!visible) {
                return;
            }

            Color color = rankChange > 0 ? LeaderboardStyle.PositiveText : LeaderboardStyle.Negative;
            if (_globalRankChangeIcon != null) {
                _globalRankChangeIcon.sprite = rankChange > 0 ? _caretUp : _caretDown;
                _globalRankChangeIcon.color = color;
            }

            if (_globalRankChangeText != null) {
                _globalRankChangeText.color = color;
                _globalRankChangeText.text = LeaderboardFormatting.Number(Math.Abs(rankChange));
            }
        }

        private void ConfigureMenuButton() {
            if (_menuButton != null) {
                _menuButton.sprite = GetMenuButtonSprite();
                _menuButton.material = Utilities.ImageResources.NoGlowMat;
                _menuButton.type = Image.Type.Simple;
                _menuButton.preserveAspect = false;
                _menuButton.DefaultColor = MenuButtonIdle;
                _menuButton.HighlightColor = LeaderboardStyle.Primary;
                _menuButton.color = MenuButtonIdle;
                UIElements.Skew(_menuButton);
                _menuButton.SetAllDirty();
            }

            DisableChildRaycasts(_menuButtonContent);
        }

        private void AddHeaderGradientBackground() {
            if (_panelBar == null) {
                return;
            }

            ImageView ribbon = UIElements.CreateImage(_panelBar, "HeaderGradientRibbon", Vector2.zero, Vector2.zero);
            RectTransform rect = ribbon.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(-2.4f, -0.55f);
            rect.offsetMax = new Vector2(4.2f, 0.55f);
            ribbon.transform.SetAsFirstSibling();
            ribbon.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            ribbon.sprite = GetHeaderRibbonSprite();
            ribbon.type = Image.Type.Simple;
            ribbon.preserveAspect = false;
            ribbon.color = Color.white;
            UIElements.Skew(ribbon);
            ribbon.SetAllDirty();
        }

        private static Sprite GetMenuButtonSprite() {
            if (_menuButtonSprite != null) {
                return _menuButtonSprite;
            }

            const int size = 128;
            const float margin = 2f;
            const float cornerRadius = 20f;
            const float borderWidth = 2.2f;
            float centre = (size - 1f) * 0.5f;
            float halfSize = size * 0.5f;
            float innerExtent = halfSize - margin - cornerRadius;
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++) {
                float ny = (y - centre) / halfSize;
                for (int x = 0; x < size; x++) {
                    float nx = (x - centre) / halfSize;
                    float xDistance = Mathf.Abs(x - centre) - innerExtent;
                    float yDistance = Mathf.Abs(y - centre) - innerExtent;
                    float outside = Mathf.Sqrt(
                        Mathf.Max(xDistance, 0f) * Mathf.Max(xDistance, 0f) +
                        Mathf.Max(yDistance, 0f) * Mathf.Max(yDistance, 0f));
                    float signedDistance = outside + Mathf.Min(Mathf.Max(xDistance, yDistance), 0f) - cornerRadius;
                    float shapeAlpha = Mathf.Clamp01(0.5f - signedDistance);
                    float edgeFactor = Mathf.Clamp01(signedDistance + borderWidth + 0.5f);

                    float diag = (-nx + ny) * 0.70710678f;
                    float topLeft = Mathf.Pow(Mathf.Clamp01(diag * 0.85f), 1.6f);
                    float bottomRight = Mathf.Pow(Mathf.Clamp01(-diag * 0.85f), 1.8f);
                    float rimLight = Mathf.Clamp01(topLeft * 0.90f + bottomRight * 0.65f);
                    float borderFade = Mathf.Lerp(0.14f, 0.44f, rimLight);
                    const float fillFade = 0.12f;

                    float alpha = shapeAlpha * Mathf.Lerp(fillFade, borderFade, edgeFactor);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f));
                }
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, false) {
                name = "ScoreSaberHeaderMenuButton",
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);

            _menuButtonSprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect);
            _menuButtonSprite.name = "ScoreSaberHeaderMenuButton";
            _menuButtonSprite.hideFlags = HideFlags.HideAndDontSave;
            return _menuButtonSprite;
        }

        private static Sprite GetHeaderRibbonSprite() {
            if (_headerRibbonSprite != null) {
                return _headerRibbonSprite;
            }

            const int width = 1024;
            const int height = 192;
            const float widthUnits = 92.1f;
            const float heightUnits = 16.1f;
            const float edgeMargin = 0.22f;
            const float cornerRadius = 2.6f;
            const float borderThickness = 0.13f;
            const float aaWidth = 0.11f;
            float leftEdge = edgeMargin;
            float centerY = heightUnits * 0.5f;
            float halfHeight = centerY - edgeMargin;
            float halfInnerY = halfHeight - cornerRadius;
            var pixels = new Color32[width * height];

            for (int x = 0; x < width; x++) {
                float u = (x + 0.5f) / width;
                float ux = u * widthUnits;
                float topFade = Mathf.Pow(1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.58f) / 0.42f)), 1.15f);
                float bottomBorderFade = Mathf.Pow(1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.08f) / 0.32f)), 1.25f);
                float bottomFillFade = Mathf.Pow(1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.48f) / 0.50f)), 1.15f);

                float tint = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.32f) / 0.56f));
                Color fillColor = Color.Lerp(HeaderFillLeft, HeaderFillRight, tint);
                Color borderColor = Color.Lerp(HeaderBorderLeft, HeaderBorderRight, tint);

                float topGlow = Mathf.Exp(-Mathf.Pow((u - 0.14f) / 0.17f, 2f));
                float bottomGlow = Mathf.Exp(-Mathf.Pow((u - 0.06f) / 0.11f, 2f));

                float dx = (leftEdge + cornerRadius) - ux;
                for (int y = 0; y < height; y++) {
                    float v = (y + 0.5f) / height;
                    float uy = v * heightUnits;
                    float absY = Mathf.Abs(uy - centerY);
                    float dy = absY - halfInnerY;

                    float signedDist = dx > 0f && dy > 0f
                        ? Mathf.Sqrt(dx * dx + dy * dy) - cornerRadius
                        : Mathf.Max(leftEdge - ux, absY - halfHeight);
                    float shapeMask = Mathf.Clamp01(0.5f - signedDist / aaWidth);
                    float borderMask = shapeMask * Mathf.Clamp01(1f - (-signedDist - borderThickness) / aaWidth);

                    float topWeight = Mathf.SmoothStep(0.30f, 0.85f, v);
                    float bottomWeight = 1f - Mathf.SmoothStep(0.15f, 0.65f, v);
                    float sideDip = 1f - 0.48f * Mathf.Exp(-Mathf.Pow((v - 0.46f) / 0.24f, 2f));
                    float borderLight = Mathf.Lerp(0.32f, 1.0f, Mathf.Clamp01(topWeight * (0.42f + 0.58f * topGlow) + bottomWeight * (0.34f + 0.42f * bottomGlow))) * sideDip;

                    float borderHorizontalFade = Mathf.Lerp(bottomBorderFade, topFade, Mathf.SmoothStep(0.25f, 0.75f, v));
                    float fillHorizontalFade = Mathf.Lerp(bottomFillFade, topFade, Mathf.SmoothStep(0f, 1f, v));

                    float fillAlpha = fillColor.a * shapeMask * fillHorizontalFade;
                    float borderAlpha = borderColor.a * borderMask * borderHorizontalFade * borderLight;
                    float outAlpha = borderAlpha + fillAlpha * (1f - borderAlpha);

                    if (outAlpha <= 0.0005f) {
                        pixels[y * width + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    float fillWeight = fillAlpha * (1f - borderAlpha);
                    float r = (borderColor.r * borderAlpha + fillColor.r * fillWeight) / outAlpha;
                    float g = (borderColor.g * borderAlpha + fillColor.g * fillWeight) / outAlpha;
                    float b = (borderColor.b * borderAlpha + fillColor.b * fillWeight) / outAlpha;
                    pixels[y * width + x] = new Color32(
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(r) * 255f),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(g) * 255f),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(b) * 255f),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(outAlpha) * 255f));
                }
            }

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true, false) {
                name = "ScoreSaberHeaderRibbon",
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);

            _headerRibbonSprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, width, height),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect);
            _headerRibbonSprite.name = "ScoreSaberHeaderRibbon";
            _headerRibbonSprite.hideFlags = HideFlags.HideAndDontSave;
            return _headerRibbonSprite;
        }

        private void ClearPlayer() {
            _avatarBinding.Clear();
            _countryBinding.Clear();
            _countryRankBinding.Clear();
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
            SpriteFactory.Destroy(_caretUp);
            SpriteFactory.Destroy(_caretDown);
            _caretUp = null;
            _caretDown = null;
            base.OnDestroy();
        }

        private void DisposeImageBindings() {
            _avatarBinding?.Dispose();
            _countryBinding?.Dispose();
            _countryRankBinding?.Dispose();
        }

        private enum PromptState {
            Hidden,
            Message,
            Loading
        }
    }
}
