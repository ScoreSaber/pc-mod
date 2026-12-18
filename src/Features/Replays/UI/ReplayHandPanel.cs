using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.FloatingScreen;
using BeatSaberMarkupLanguage.ViewControllers;
using HMUI;
using ScoreSaber.Core.Configuration;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Core.Presentation.BSML;
using ScoreSaber.Features.Leaderboards.UI;
using ScoreSaber.Features.Replays.Playback;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using Zenject;

namespace ScoreSaber.Features.Replays.UI {
    [HotReload(RelativePathToLayout = @"./ReplayHandPanel.bsml")]
    [ViewDefinition("ScoreSaber.Features.Replays.UI.ReplayHandPanel.bsml")]
    internal sealed class ReplayHandPanel : BSMLAutomaticViewController {
        private const float PanelWidth = 64f;
        private const float PanelHeight = 28f;
        private const float Radius = 1.0f;
        private const float PopoverRadius = 1.1f;
        private const float PopoverItemHeight = 3.15f;
        private const float PopoverItemGap = 0.4f;
        private const float PopoverPad = 0.7f;

        private static readonly float[] SlowSpeedPresets = { 0.1f, 0.5f, 0.75f };
        private static readonly float[] FastSpeedPresets = { 1.25f, 1.5f, 2f };
        private static readonly Color PopoverFill = new Color(0.095f, 0.095f, 0.11f, 0.98f);
        private static readonly Color PopoverItemHover = new Color(1f, 1f, 1f, 0.10f);
        private static readonly Color PopoverItemSelected = new Color(1f, 0.824f, 0.039f, 0.16f);

        private enum PopoverKind {
            None,
            More,
            Speed,
            View
        }

        [UIComponent("timeline")]
        private readonly RectTransform _timelineHost = null;
        [UIComponent("title-text")]
        private readonly CurvedTextMeshPro _titleText = null;
        [UIComponent("time-text")]
        private readonly CurvedTextMeshPro _timeText = null;
        [UIComponent("beat-text")]
        private readonly CurvedTextMeshPro _beatText = null;
        [UIComponent("more-button")]
        private readonly ScoreSaberButton _moreButton = null;
        [UIComponent("close-button")]
        private readonly ScoreSaberButton _closeButton = null;
        [UIComponent("exit-button")]
        private readonly ScoreSaberButton _exitButton = null;
        [UIComponent("play-button")]
        private readonly ScoreSaberButton _playButton = null;
        [UIComponent("back-button")]
        private readonly ScoreSaberButton _backButton = null;
        [UIComponent("forward-button")]
        private readonly ScoreSaberButton _forwardButton = null;
        [UIComponent("speed-button")]
        private readonly ScoreSaberButton _speedButton = null;
        [UIComponent("view-button")]
        private readonly ScoreSaberButton _viewButton = null;

        private ReplayTimeSyncController _timeSync;
        private ReplayTimelineData _timeline;
        private ReplayLoop _loop;
        private ReplayUISprites _sprites;
        private ReplayStatsReporter _stats;
        private ScoreSaberUIMaterials _materials;
        private ReplayState _replayState;
        private UIAnimator _animator;
        private FloatingScreen _floatingScreen;
        private TimelineView _timelineView;
        private string[] _viewNames = Array.Empty<string>();
        private string _selectedView;
        private PopoverKind _openPopover;

        private GameObject _popoverBackdrop;
        private RectTransform _morePopover;
        private RectTransform _speedPopover;
        private RectTransform _viewPopover;
        private RectTransform _tooltip;
        private ImageView _tooltipFill;
        private ImageView _tooltipBorder;
        private CurvedTextMeshPro _tooltipText;
        private RectTransform _tooltipTarget;
        private Func<string> _tooltipProvider;
        private PopoverOption _loopOption;
        private CurvedTextMeshPro _fpsText;
        private CurvedTextMeshPro _leftSpeedText;
        private CurvedTextMeshPro _rightSpeedText;
        private CurvedTextMeshPro _stepperSpeedText;
        private readonly List<(float Ratio, PopoverOption Option)> _speedOptions = new List<(float, PopoverOption)>();
        private readonly List<(string Name, PopoverOption Option)> _viewOptions = new List<(string, PopoverOption)>();
        private ScoreSaberButton[] _buttons = Array.Empty<ScoreSaberButton>();

        private int _shownSecond = -1;
        private int _shownBeat = int.MinValue;
        private bool _shownLoop;
        private float _shownSpeed = float.NaN;
        private float _shownFps = float.NaN;
        private float _shownLeft = float.NaN;
        private float _shownRight = float.NaN;
        private bool _visible;

        internal event Action CloseRequested;
        internal event Action ExitRequested;
        internal event Action SwapHandRequested;
        internal event Action<string> ViewPreviewed;
        internal event Action<string> ViewChosen;

        internal Transform Transform => _floatingScreen.transform;

        [Inject]
        private void Construct(ReplayTimeSyncController timeSync, ReplayTimelineData timeline, ReplayLoop loop, ReplayUISprites sprites, ReplayStatsReporter stats, ScoreSaberUIMaterials materials, ReplayState replayState, SettingsService settings, UIAnimator animator) {
            _animator = animator;
            _timeSync = timeSync;
            _timeline = timeline;
            _loop = loop;
            _sprites = sprites;
            _stats = stats;
            _materials = materials;
            _replayState = replayState;
            _viewNames = settings.Current.spectatorPositions.Select(position => position.name).ToArray();
            _selectedView = _viewNames.FirstOrDefault() ?? "Main";

            _floatingScreen = FloatingScreen.CreateFloatingScreen(new Vector2(PanelWidth, PanelHeight), false, Vector3.zero, Quaternion.identity);
            _floatingScreen.GetComponent<Canvas>().sortingOrder = 31;
            _floatingScreen.name = "ScoreSaber Replay Panel";
            _floatingScreen.transform.localScale /= 2f;
            _floatingScreen.gameObject.SetActive(false);
            name = "ScoreSaber Replay Panel View";
        }

        internal bool Visible {
            get => _visible;
            set {
                if (_visible == value) {
                    return;
                }

                _visible = value;
                if (!value) {
                    ClosePopovers();
                    HideTooltip();
                    ResetButtonHighlights();
                    EventSystem.current?.SetSelectedGameObject(null);
                } else {
                    ResetButtonHighlights();
                    if (!_floatingScreen.gameObject.activeSelf) {
                        _floatingScreen.gameObject.SetActive(true);
                    }
                }

                canvasGroup.blocksRaycasts = value;
                _floatingScreen.SetRootViewController(value ? this : null, value ? AnimationType.In : AnimationType.Out);
            }
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling) {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            ResetButtonHighlights();
        }

        protected override void OnDestroy() {
            if (_floatingScreen != null) {
                Destroy(_floatingScreen.gameObject);
                _floatingScreen = null;
            }

            base.OnDestroy();
        }

        [UIAction("#post-parse")]
        private void Parsed() {
            _materials.ConfigureRoundedRect(_playButton.Background, Radius);
            _playButton.Background.DefaultColor = LeaderboardStyle.Primary;
            _playButton.Background.HighlightColor = LeaderboardStyle.PrimaryHover;
            _playButton.Icon.color = LeaderboardStyle.Background;

            ConfigureDropdownButton(_speedButton);
            ConfigureDropdownButton(_viewButton);
            UpdateViewButtonLabel();

            _timelineView = new TimelineView(_timelineHost, 10.4f, 0.14f, Radius, _timeline, _sprites, _materials, _animator);
            _timelineView.Root.gameObject.AddComponent<TimelinePointer>().Bind(new TimelineScrub(_timelineView, _timeSync, _timeline, _loop), _timelineView.Root);

            _titleText.text = $"<b>{_replayState.CurrentPlayerName}</b>  <color={LeaderboardStyle.MutedHex}>{_replayState.CurrentBeatmapLevel.songName}</color>";

            _buttons = GetComponentsInChildren<ScoreSaberButton>(true);
            var root = (RectTransform)transform;
            BuildPopovers(root);
            BuildTooltip(root);
            AttachTooltip(_moreButton, () => "More controls");
            AttachTooltip(_closeButton, () => "Hide panel (double-click trigger)");
            AttachTooltip(_exitButton, () => "Exit replay");
            AttachTooltip(_playButton, () => _timeSync.IsPlaying ? "Pause" : "Play");
            AttachTooltip(_backButton, () => "Back 5 seconds");
            AttachTooltip(_forwardButton, () => "Forward 5 seconds");
            AttachTooltip(_speedButton, () => "Playback speed");
            AttachTooltip(_viewButton, () => "Camera view");
            ClosePopovers();
        }

        private void ResetButtonHighlights() {
            foreach (ScoreSaberButton button in _buttons) {
                button.ResetHighlight();
            }
        }

        private void Update() {
            if (_timelineView == null || !Visible) {
                return;
            }

            float time = _timeSync.SongTime;
            _timelineView.SetTime(time);
            _timelineView.SetLoop(_loop);

            int second = (int)time;
            if (second != _shownSecond) {
                _shownSecond = second;
                _timeText.text = $"{ReplayTimelineData.Clock(time)} <color={LeaderboardStyle.MutedHex}>/ {ReplayTimelineData.Clock(_timeline.Duration)}</color>";
            }

            int beat = _timeline.Beat(time);
            bool loopActive = _loop.Active;
            if (beat != _shownBeat || loopActive != _shownLoop) {
                _shownBeat = beat;
                _shownLoop = loopActive;
                _beatText.text = loopActive
                    ? $"{ReplayTimelineData.BeatLabel(beat)}  <color=#{ColorUtility.ToHtmlStringRGB(LeaderboardStyle.Primary)}>Loop</color>"
                    : ReplayTimelineData.BeatLabel(beat);
                UpdateLoopVisuals(loopActive);
            }

            float speed = _timeSync.SpeedRatio;
            if (speed != _shownSpeed) {
                _shownSpeed = speed;
                UpdateSpeedVisuals(speed);
            }

            Sprite playIcon = _timeSync.IsPlaying ? _sprites.Pause : _sprites.Play;
            if (_playButton.Icon.sprite != playIcon) {
                _playButton.Icon.sprite = playIcon;
                _animator.Pop(_playButton.Icon.transform, 0.7f);
                RefreshTooltipText();
            }

            if (_openPopover == PopoverKind.More) {
                UpdateStatsReadout();
            }
        }

        [UIAction("close")]
        private void Close() => CloseRequested?.Invoke();

        [UIAction("exit")]
        private void Exit() => ExitRequested?.Invoke();

        [UIAction("toggle-play")]
        private void TogglePlay() => _timeSync.TogglePause();

        [UIAction("seek-back")]
        private void SeekBack() => _timeSync.SeekBy(-ReplayTimeSyncController.SeekSeconds);

        [UIAction("seek-forward")]
        private void SeekForward() => _timeSync.SeekBy(ReplayTimeSyncController.SeekSeconds);

        [UIAction("toggle-more")]
        private void ToggleMore() => TogglePopover(PopoverKind.More);

        [UIAction("toggle-speed")]
        private void ToggleSpeed() => TogglePopover(PopoverKind.Speed);

        [UIAction("toggle-view")]
        private void ToggleView() => TogglePopover(PopoverKind.View);

        private void TogglePopover(PopoverKind kind) {
            if (_openPopover == kind || kind == PopoverKind.None) {
                ClosePopovers();
                return;
            }

            ClosePopovers();
            _openPopover = kind;
            _popoverBackdrop.SetActive(true);
            _popoverBackdrop.transform.SetAsLastSibling();

            RectTransform popover = kind switch {
                PopoverKind.More => _morePopover,
                PopoverKind.Speed => _speedPopover,
                PopoverKind.View => _viewPopover,
                _ => null
            };
            if (popover == null) {
                return;
            }

            popover.gameObject.SetActive(true);
            popover.SetAsLastSibling();

            if (kind == PopoverKind.More) {
                UpdateLoopVisuals(_loop.Active);
                UpdateStatsReadout();
            } else if (kind == PopoverKind.Speed) {
                UpdateSpeedVisuals(_timeSync.SpeedRatio);
            } else if (kind == PopoverKind.View) {
                UpdateViewOptions();
            }

            UpdateTriggerHighlights();
        }

        private void ClosePopovers() {
            _openPopover = PopoverKind.None;
            HideTooltip();
            if (_popoverBackdrop != null) {
                _popoverBackdrop.SetActive(false);
            }
            if (_morePopover != null) {
                _morePopover.gameObject.SetActive(false);
            }
            if (_speedPopover != null) {
                _speedPopover.gameObject.SetActive(false);
            }
            if (_viewPopover != null) {
                _viewPopover.gameObject.SetActive(false);
            }

            UpdateTriggerHighlights();
        }

        private void ConfigureDropdownButton(ScoreSaberButton button) {
            button.Content.padding = new RectOffset(2, 2, 0, 0);
            button.Content.spacing = 0.6f;
            button.Icon.color = LeaderboardStyle.Muted;
            button.Icon.transform.SetAsLastSibling();
            button.Label.overflowMode = TextOverflowModes.Ellipsis;
        }

        private void UpdateTriggerHighlights() {
            if (_moreButton == null) {
                return;
            }

            bool moreHighlighted = _openPopover == PopoverKind.More || _loop.Active;
            _moreButton.Background.DefaultColor = moreHighlighted ? LeaderboardStyle.Primary : LeaderboardStyle.Control;
            _moreButton.Label.color = moreHighlighted ? LeaderboardStyle.Primary : LeaderboardStyle.Foreground;

            _speedButton.Background.DefaultColor = _openPopover == PopoverKind.Speed ? LeaderboardStyle.Primary : LeaderboardStyle.Control;
            _viewButton.Background.DefaultColor = _openPopover == PopoverKind.View ? LeaderboardStyle.Primary : LeaderboardStyle.Control;
        }

        private void UpdateLoopVisuals(bool active) {
            if (_loopOption != null) {
                _loopOption.SetSelected(active);
                _loopOption.SetSuffix(active ? "On" : "Off", active ? LeaderboardStyle.Primary : LeaderboardStyle.Muted);
            }

            UpdateTriggerHighlights();
        }

        private void UpdateSpeedVisuals(float speed) {
            _speedButton.ApplyText(FormatSpeedMultiplier(speed));
            if (_stepperSpeedText != null) {
                _stepperSpeedText.text = speed.ToString("0%", CultureInfo.InvariantCulture);
            }

            foreach ((float ratio, PopoverOption option) in _speedOptions) {
                option.SetSelected(Math.Abs(speed - ratio) < 0.025f);
            }
        }

        private void UpdateViewButtonLabel() {
            string label = _selectedView ?? "Main";
            if (label.Length > 7) {
                label = label.Substring(0, 6).TrimEnd() + "…";
            }

            _viewButton.ApplyText(label);
        }

        private void UpdateViewOptions() {
            foreach ((string name, PopoverOption option) in _viewOptions) {
                option.SetSelected(name == _selectedView);
            }
        }

        private void UpdateStatsReadout() {
            if (_fpsText == null) {
                return;
            }

            if (_stats.Fps != _shownFps) {
                _shownFps = _stats.Fps;
                _fpsText.text = $"<color={LeaderboardStyle.MutedHex}>FPS</color> {_stats.Fps.ToString("0", CultureInfo.InvariantCulture)}";
                _fpsText.color = _stats.FpsColor;
            }
            if (_stats.LeftSaberSpeed != _shownLeft) {
                _shownLeft = _stats.LeftSaberSpeed;
                _leftSpeedText.text = $"<color={LeaderboardStyle.MutedHex}>L</color> {_stats.LeftSaberSpeed.ToString("0.0", CultureInfo.InvariantCulture)}";
                _leftSpeedText.color = LeaderboardStyle.LeftHand;
            }
            if (_stats.RightSaberSpeed != _shownRight) {
                _shownRight = _stats.RightSaberSpeed;
                _rightSpeedText.text = $"<color={LeaderboardStyle.MutedHex}>R</color> {_stats.RightSaberSpeed.ToString("0.0", CultureInfo.InvariantCulture)}";
                _rightSpeedText.color = LeaderboardStyle.RightHand;
            }
        }

        private void BuildPopovers(RectTransform root) {
            _popoverBackdrop = new GameObject("PopoverBackdrop", typeof(RectTransform)) { layer = 5 };
            RectTransform backdropRect = (RectTransform)_popoverBackdrop.transform;
            backdropRect.SetParent(root, false);
            UIElements.Stretch(backdropRect);
            ImageView backdropImage = _popoverBackdrop.AddComponent<ImageView>();
            backdropImage.material = Utilities.ImageResources.NoGlowMat;
            backdropImage.sprite = Utilities.ImageResources.BlankSprite;
            backdropImage.color = Color.clear;
            backdropImage.raycastTarget = true;
            backdropImage.gameObject.AddComponent<PointerTarget>().Clicked = ClosePopovers;

            BuildMorePopover(root);
            BuildSpeedPopover(root);
            BuildViewPopover(root);
        }

        private void BuildMorePopover(RectTransform root) {
            const float width = 27f;
            const float statsHeight = 3.2f;
            float height = PopoverPad * 2f + PopoverItemHeight * 3f + PopoverItemGap * 3f + 0.3f + statsHeight;
            _morePopover = CreatePopoverCard(root, "MorePopover", new Vector2(16.2f, 7.6f - height * 0.5f), new Vector2(width, height));

            float itemWidth = width - PopoverPad * 2f;
            float y = height * 0.5f - PopoverPad - PopoverItemHeight * 0.5f;

            _loopOption = CreatePopoverOption(_morePopover, itemWidth, y, "Loop section", () => _loop.Toggle(), suffix: "Off");
            y -= PopoverItemHeight + PopoverItemGap;

            CreatePopoverOption(_morePopover, itemWidth, y, "Restart song", () => {
                _timeSync.OverrideTime(0f);
                ClosePopovers();
            });
            y -= PopoverItemHeight + PopoverItemGap;

            CreatePopoverOption(_morePopover, itemWidth, y, "Switch hand", () => {
                ClosePopovers();
                SwapHandRequested?.Invoke();
            });
            y -= PopoverItemHeight * 0.5f + PopoverItemGap * 0.6f;

            ImageView sep = UIElements.CreateImage(_morePopover, "Sep", new Vector2(0f, y), new Vector2(itemWidth, 0.2f));
            sep.color = LeaderboardStyle.Separator;
            y -= 0.2f + PopoverItemGap * 0.6f + statsHeight * 0.5f;

            float colWidth = itemWidth / 3f;
            _fpsText = UIElements.CreateText(_morePopover, "Fps", new Vector2(-colWidth, y), new Vector2(colWidth, statsHeight), 2.4f, TextAlignmentOptions.Capline);
            _fpsText.fontStyle = FontStyles.Bold;
            _leftSpeedText = UIElements.CreateText(_morePopover, "Left", new Vector2(0f, y), new Vector2(colWidth, statsHeight), 2.4f, TextAlignmentOptions.Capline);
            _leftSpeedText.fontStyle = FontStyles.Bold;
            _rightSpeedText = UIElements.CreateText(_morePopover, "Right", new Vector2(colWidth, y), new Vector2(colWidth, statsHeight), 2.4f, TextAlignmentOptions.Capline);
            _rightSpeedText.fontStyle = FontStyles.Bold;
        }

        private void BuildSpeedPopover(RectTransform root) {
            const float width = 25f;
            const float stepperHeight = 3.3f;
            float height = PopoverPad * 2f + PopoverItemHeight * 3f + PopoverItemGap * 3f + 0.3f + stepperHeight;
            _speedPopover = CreatePopoverCard(root, "SpeedPopover", new Vector2(10.8f, 2.0f - height * 0.5f), new Vector2(width, height));

            float itemWidth = width - PopoverPad * 2f;
            float colWidth = (itemWidth - PopoverItemGap * 2f) / 3f;
            float y = height * 0.5f - PopoverPad - PopoverItemHeight * 0.5f;
            _speedOptions.Clear();

            for (int i = 0; i < SlowSpeedPresets.Length; i++) {
                float ratio = SlowSpeedPresets[i];
                float x = (i - 1) * (colWidth + PopoverItemGap);
                PopoverOption option = CreateSpeedGridOption(_speedPopover, x, y, colWidth, FormatSpeedMultiplier(ratio), ratio);
                _speedOptions.Add((ratio, option));
            }

            y -= PopoverItemHeight + PopoverItemGap;
            PopoverOption defaultOption = CreatePopoverOption(_speedPopover, itemWidth, y, "1×", () => {
                _timeSync.SetSpeed(1f);
                ClosePopovers();
            }, suffix: "Default");
            _speedOptions.Add((1f, defaultOption));

            y -= PopoverItemHeight + PopoverItemGap;
            for (int i = 0; i < FastSpeedPresets.Length; i++) {
                float ratio = FastSpeedPresets[i];
                float x = (i - 1) * (colWidth + PopoverItemGap);
                PopoverOption option = CreateSpeedGridOption(_speedPopover, x, y, colWidth, FormatSpeedMultiplier(ratio), ratio);
                _speedOptions.Add((ratio, option));
            }

            y -= PopoverItemHeight * 0.5f + PopoverItemGap * 0.6f;
            ImageView sep = UIElements.CreateImage(_speedPopover, "Sep", new Vector2(0f, y), new Vector2(itemWidth, 0.2f));
            sep.color = LeaderboardStyle.Separator;
            y -= 0.2f + PopoverItemGap * 0.6f + stepperHeight * 0.5f;

            CreateStepperButton(_speedPopover, new Vector2(-itemWidth * 0.5f + 2.4f, y), new Vector2(4.8f, stepperHeight), "−", "Decrease speed", () => _timeSync.StepSpeed(-ReplayTimeSyncController.SpeedStep));
            ImageView resetHit = UIElements.CreateImage(_speedPopover, "ResetSpeed", new Vector2(0f, y), new Vector2(itemWidth - 10.2f, stepperHeight));
            resetHit.color = Color.clear;
            resetHit.raycastTarget = true;
            _stepperSpeedText = UIElements.CreateText(resetHit.rectTransform, "Label", Vector2.zero, new Vector2(itemWidth - 10.2f, stepperHeight), 2.45f, TextAlignmentOptions.Capline);
            _stepperSpeedText.fontStyle = FontStyles.Bold;
            _stepperSpeedText.color = LeaderboardStyle.Foreground;
            PointerTarget resetTarget = resetHit.gameObject.AddComponent<PointerTarget>();
            resetTarget.Clicked = () => {
                UIElements.PlayClickSound();
                _timeSync.ResetSpeed();
            };
            resetTarget.Hovered = hovered => {
                _stepperSpeedText.color = hovered ? LeaderboardStyle.Primary : LeaderboardStyle.Foreground;
                if (hovered) {
                    ShowTooltip(resetHit.rectTransform, () => "Reset to 100%");
                } else {
                    HideTooltip(resetHit.rectTransform);
                }
            };
            CreateStepperButton(_speedPopover, new Vector2(itemWidth * 0.5f - 2.4f, y), new Vector2(4.8f, stepperHeight), "+", "Increase speed", () => _timeSync.StepSpeed(ReplayTimeSyncController.SpeedStep));
        }

        private PopoverOption CreateSpeedGridOption(RectTransform parent, float x, float y, float width, string label, float ratio) {
            ImageView bg = UIElements.CreateImage(parent, "SpeedOption", new Vector2(x, y), new Vector2(width, PopoverItemHeight));
            _materials.ConfigureRoundedRect(bg, 0.7f);
            bg.color = Color.clear;
            bg.raycastTarget = true;

            CurvedTextMeshPro text = UIElements.CreateText(bg.rectTransform, "Label", Vector2.zero, new Vector2(width, PopoverItemHeight), 2.45f, TextAlignmentOptions.Capline);
            text.fontStyle = FontStyles.Bold;
            text.SetWordWrapping(false);
            text.text = label;
            text.color = LeaderboardStyle.Foreground;

            var option = new PopoverOption(bg, text, null);
            PointerTarget target = bg.gameObject.AddComponent<PointerTarget>();
            target.Clicked = () => {
                UIElements.PlayClickSound();
                _timeSync.SetSpeed(ratio);
                ClosePopovers();
            };
            target.Hovered = option.SetHovered;
            return option;
        }

        private void BuildViewPopover(RectTransform root) {
            const float width = 20f;
            int count = Math.Max(1, _viewNames.Length);
            float height = PopoverPad * 2f + count * PopoverItemHeight + Math.Max(0, count - 1) * PopoverItemGap;
            _viewPopover = CreatePopoverCard(root, "ViewPopover", new Vector2(19.6f, 2.0f - height * 0.5f), new Vector2(width, height));

            float itemWidth = width - PopoverPad * 2f;
            float y = height * 0.5f - PopoverPad - PopoverItemHeight * 0.5f;
            _viewOptions.Clear();

            foreach (string viewName in _viewNames) {
                PopoverOption option = CreatePopoverOption(
                    _viewPopover,
                    itemWidth,
                    y,
                    viewName,
                    onClick: () => {
                        _selectedView = viewName;
                        UpdateViewButtonLabel();
                        ClosePopovers();
                        ViewChosen?.Invoke(viewName);
                    },
                    onHover: hovered => {
                        if (hovered) {
                            ViewPreviewed?.Invoke(viewName);
                        }
                    });
                _viewOptions.Add((viewName, option));
                y -= PopoverItemHeight + PopoverItemGap;
            }
        }

        private RectTransform CreatePopoverCard(RectTransform parent, string name, Vector2 position, Vector2 size) {
            RectTransform card = UIElements.CreateRect(parent, name, position, size);
            ImageView fill = UIElements.CreateImage(card, "Fill", Vector2.zero, size);
            _materials.ConfigureRoundedRect(fill, PopoverRadius);
            fill.color = PopoverFill;
            fill.raycastTarget = true;

            ImageView border = UIElements.CreateImage(card, "Border", Vector2.zero, size);
            _materials.ConfigureOutlinedRect(border, PopoverRadius);
            border.color = LeaderboardStyle.WithAlpha(LeaderboardStyle.Muted, 0.45f);
            return card;
        }

        private PopoverOption CreatePopoverOption(RectTransform parent, float width, float y, string label, Action onClick, string suffix = null, Action<bool> onHover = null) {
            ImageView bg = UIElements.CreateImage(parent, "Option", new Vector2(0f, y), new Vector2(width, PopoverItemHeight));
            _materials.ConfigureRoundedRect(bg, 0.7f);
            bg.color = Color.clear;
            bg.raycastTarget = true;

            CurvedTextMeshPro text = UIElements.CreateText(bg.rectTransform, "Label", new Vector2(1.1f, 0f), new Vector2(width - 2.2f, PopoverItemHeight), 2.5f, TextAlignmentOptions.CaplineLeft);
            text.fontStyle = FontStyles.Bold;
            text.SetWordWrapping(false);
            text.text = label;
            text.color = LeaderboardStyle.Foreground;

            CurvedTextMeshPro suffixText = null;
            if (suffix != null) {
                suffixText = UIElements.CreateText(bg.rectTransform, "Suffix", new Vector2(-1.1f, 0f), new Vector2(width - 2.2f, PopoverItemHeight), 2.3f, TextAlignmentOptions.CaplineRight);
                suffixText.SetWordWrapping(false);
                suffixText.text = suffix;
                suffixText.color = LeaderboardStyle.Muted;
            }

            var option = new PopoverOption(bg, text, suffixText);
            PointerTarget target = bg.gameObject.AddComponent<PointerTarget>();
            target.Clicked = () => {
                UIElements.PlayClickSound();
                onClick();
            };
            target.Hovered = hovered => {
                option.SetHovered(hovered);
                onHover?.Invoke(hovered);
            };
            return option;
        }

        private void CreateStepperButton(RectTransform parent, Vector2 position, Vector2 size, string label, string tooltip, Action onClick) {
            ImageView bg = UIElements.CreateImage(parent, "Stepper", position, size);
            _materials.ConfigureOutlinedRect(bg, 0.7f);
            bg.color = LeaderboardStyle.Control;
            bg.raycastTarget = true;

            CurvedTextMeshPro text = UIElements.CreateText(bg.rectTransform, "Label", Vector2.zero, size, 2.8f, TextAlignmentOptions.Midline);
            text.fontStyle = FontStyles.Bold;
            text.color = LeaderboardStyle.Foreground;
            text.text = label;

            PointerTarget target = bg.gameObject.AddComponent<PointerTarget>();
            target.Clicked = () => {
                UIElements.PlayClickSound();
                onClick();
            };
            target.Hovered = hovered => {
                bg.color = hovered ? LeaderboardStyle.Primary : LeaderboardStyle.Control;
                if (hovered) {
                    ShowTooltip(bg.rectTransform, () => tooltip);
                } else {
                    HideTooltip(bg.rectTransform);
                }
            };
        }

        private void BuildTooltip(RectTransform root) {
            var initialSize = new Vector2(16f, 3.6f);
            _tooltip = UIElements.CreateRect(root, "Tooltip", Vector2.zero, initialSize);
            _tooltipFill = UIElements.CreateImage(_tooltip, "Fill", Vector2.zero, initialSize);
            _materials.ConfigureRoundedRect(_tooltipFill, 0.85f);
            _tooltipFill.color = PopoverFill;
            _tooltipBorder = UIElements.CreateImage(_tooltip, "Border", Vector2.zero, initialSize);
            _materials.ConfigureOutlinedRect(_tooltipBorder, 0.85f);
            _tooltipBorder.color = LeaderboardStyle.WithAlpha(LeaderboardStyle.Muted, 0.55f);
            _tooltipText = UIElements.CreateText(_tooltip, "Text", Vector2.zero, new Vector2(14f, 3f), 2.2f, TextAlignmentOptions.Capline);
            _tooltipText.fontStyle = FontStyles.Bold;
            _tooltipText.color = LeaderboardStyle.Foreground;
            _tooltip.gameObject.SetActive(false);
        }

        private void AttachTooltip(ScoreSaberButton button, Func<string> provider) {
            if (button == null) {
                return;
            }

            RectTransform targetRect = (RectTransform)button.transform;
            HoverListener listener = button.gameObject.AddComponent<HoverListener>();
            listener.Hovered = hovered => {
                if (hovered) {
                    ShowTooltip(targetRect, provider);
                } else {
                    HideTooltip(targetRect);
                }
            };
        }

        private void ShowTooltip(RectTransform target, Func<string> provider) {
            if (_tooltip == null || target == null || provider == null) {
                return;
            }

            _tooltipTarget = target;
            _tooltipProvider = provider;
            RefreshTooltipText();
        }

        private void RefreshTooltipText() {
            if (_tooltip == null || _tooltipTarget == null || _tooltipProvider == null) {
                return;
            }

            string text = _tooltipProvider();
            if (string.IsNullOrEmpty(text)) {
                HideTooltip();
                return;
            }

            bool newlyShown = !_tooltip.gameObject.activeSelf;
            if (newlyShown) {
                _tooltip.gameObject.SetActive(true);
                _animator.Fade(_tooltip, 0f, 1f, UIAnimator.Quick);
            }

            _tooltip.SetAsLastSibling();
            _tooltipText.text = text;
            float width = Mathf.Max(8f, _tooltipText.GetPreferredValues(text).x + 2.6f);
            var size = new Vector2(width, 3.6f);
            _tooltip.sizeDelta = size;
            _tooltipFill.rectTransform.sizeDelta = size;
            _tooltipBorder.rectTransform.sizeDelta = size;
            _tooltipText.rectTransform.sizeDelta = new Vector2(width - 1.6f, 3f);

            var root = (RectTransform)transform;
            Vector3 topCenter = _tooltipTarget.TransformPoint(new Vector3(0f, _tooltipTarget.rect.yMax, 0f));
            Vector3 bottomCenter = _tooltipTarget.TransformPoint(new Vector3(0f, _tooltipTarget.rect.yMin, 0f));
            Vector3 localTop = root.InverseTransformPoint(topCenter);
            Vector3 localBottom = root.InverseTransformPoint(bottomCenter);
            float halfWidth = width * 0.5f;
            float maxX = PanelWidth * 0.5f - halfWidth - 1f;
            float clampedX = maxX > 0f ? Mathf.Clamp(localTop.x, -maxX, maxX) : 0f;
            bool placeBelow = localTop.y + size.y + 1.1f > PanelHeight * 0.5f - 0.8f;
            float y = placeBelow
                ? localBottom.y - size.y * 0.5f - 0.9f
                : localTop.y + size.y * 0.5f + 0.9f;
            _tooltip.localPosition = new Vector3(clampedX, y, -0.1f);
        }

        private void HideTooltip(RectTransform target = null) {
            if (target != null && _tooltipTarget != target) {
                return;
            }

            _tooltipTarget = null;
            _tooltipProvider = null;
            if (_tooltip != null) {
                _tooltip.gameObject.SetActive(false);
            }
        }

        private sealed class HoverListener : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler {
            internal Action<bool> Hovered { get; set; }

            public void OnPointerEnter(PointerEventData eventData) => Hovered?.Invoke(true);

            public void OnPointerExit(PointerEventData eventData) => Hovered?.Invoke(false);

            private void OnDisable() => Hovered?.Invoke(false);
        }

        private static string FormatSpeedMultiplier(float ratio) => ratio.ToString("0.##", CultureInfo.InvariantCulture) + "×";

        private sealed class PopoverOption {
            private readonly ImageView _background;
            private readonly CurvedTextMeshPro _label;
            private readonly CurvedTextMeshPro _suffix;
            private bool _selected;
            private bool _hovered;

            internal PopoverOption(ImageView background, CurvedTextMeshPro label, CurvedTextMeshPro suffix) {
                _background = background;
                _label = label;
                _suffix = suffix;
            }

            internal void SetSelected(bool selected) {
                _selected = selected;
                Apply();
            }

            internal void SetHovered(bool hovered) {
                _hovered = hovered;
                Apply();
            }

            internal void SetSuffix(string text, Color color) {
                if (_suffix != null) {
                    _suffix.text = text;
                    _suffix.color = color;
                }
            }

            private void Apply() {
                _background.color = _hovered
                    ? PopoverItemHover
                    : _selected
                        ? PopoverItemSelected
                        : Color.clear;
                _label.color = _selected ? LeaderboardStyle.Primary : LeaderboardStyle.Foreground;
            }
        }
    }

    internal sealed class TimelinePointer : MonoBehaviour, IPointerDownHandler, IInitializePotentialDragHandler, IDragHandler, IPointerUpHandler {
        private TimelineScrub _scrub;
        private RectTransform _rect;

        internal void Bind(TimelineScrub scrub, RectTransform rect) {
            _scrub = scrub;
            _rect = rect;
        }

        public void OnPointerDown(PointerEventData eventData) {
            if (TryLocal(eventData, out Vector2 local)) {
                _scrub.Press(local);
            }
        }

        public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;

        public void OnDrag(PointerEventData eventData) {
            if (TryLocal(eventData, out Vector2 local)) {
                _scrub.Drag(local);
            }
        }

        public void OnPointerUp(PointerEventData eventData) => _scrub.Release();

        private void OnDisable() => _scrub?.Release();

        private bool TryLocal(PointerEventData eventData, out Vector2 local) {
            if (!eventData.pointerCurrentRaycast.isValid) {
                local = default;
                return false;
            }

            local = _rect.InverseTransformPoint(eventData.pointerCurrentRaycast.worldPosition);
            return true;
        }
    }
}
