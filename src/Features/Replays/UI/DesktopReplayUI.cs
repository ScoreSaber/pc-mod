using BeatSaberMarkupLanguage;
using HMUI;
using IPA.Utilities;
using ScoreSaber.Core;
using ScoreSaber.Core.Configuration;
using ScoreSaber.Core.Gameplay;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Features.Leaderboards.UI;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Replays.Playback;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace ScoreSaber.Features.Replays.UI {
    internal sealed class DesktopReplayUI : MonoBehaviour {
        private const float BarWidth = 1068f;
        private const float BarHeight = 64f;
        private const float TimelineHeight = 44f;
        private const float ButtonSize = 40f;
        private const float FloatingGap = 8f;
        private const float Radius = 8f;
        private const float CardInset = 8f;
        private const float MapHeight = 124f;
        private const float PlayerWidth = 330f;
        private const float PlayerHeight = 64f;
        private const float StatsHeight = 38f;
        private const float AutoHideSeconds = 2.5f;
        private const float MouseMoveIgnoreSeconds = 0.35f;

        private static readonly Color FloatingActiveFill = new Color(0.16f, 0.14f, 0.07f, 0.95f);
        private static readonly Color FloatingHoverFill = new Color(0.15f, 0.14f, 0.09f, 0.96f);
        private static readonly Color FloatingDangerFill = new Color(0.22f, 0.08f, 0.09f, 0.96f);

        private enum ButtonStyle {
            Outlined,
            Filled,
            Floating
        }

        [Inject] private readonly ReplayTimeSyncController _timeSync = null;
        [Inject] private readonly ReplayTimelineData _timeline = null;
        [Inject] private readonly ReplayLoop _loop = null;
        [Inject] private readonly ReplayUISprites _sprites = null;
        [Inject] private readonly ReplayStatsReporter _stats = null;
        [Inject] private readonly ReplayState _replayState = null;
        [Inject] private readonly ScoreSaberUIMaterials _materials = null;
        [Inject] private readonly SettingsService _settings = null;
        [Inject] private readonly UIAnimator _animator = null;
        [Inject] private readonly PauseMenuManager _pauseMenu = null;

        private readonly List<OverlayButton> _buttons = new List<OverlayButton>();
        private readonly List<RectTransform> _cards = new List<RectTransform>();
        private RectTransform _bar;
        private RectTransform _topRight;
        private CanvasGroup _group;
        private bool _entered;
        private bool _uiVisible;
        private bool _manuallyHidden;
        private bool _wasPlaying;
        private float _hideAt;
        private float _ignoreMouseMoveUntil;
        private Vector2 _lastMousePosition;
        private Canvas _canvas;
        private TimelineView _timelineView;
        private TimelineScrub _scrub;
        private OverlayButton _playButton;
        private OverlayButton _loopButton;
        private OverlayButton _pinButton;
        private CurvedTextMeshPro _timeText;
        private CurvedTextMeshPro _beatText;
        private CurvedTextMeshPro _speedText;
        private CurvedTextMeshPro _statsText;
        private CurvedTextMeshPro _playerName;
        private RectTransform _player;
        private float _playerLeft;
        private float _playerTextWidth;
        private ImageView _avatar;
        private ImageView _flag;
        private RectTransform _preview;
        private CurvedTextMeshPro _previewTime;
        private CurvedTextMeshPro _previewBeat;
        private RectTransform _tooltip;
        private ImageView _tooltipBackground;
        private ImageView _tooltipBorder;
        private CurvedTextMeshPro _tooltipText;
        private OverlayButton _tooltipButton;
        private string _shownTooltipText;
        private int _shownSecond = -1;
        private int _shownBeat = int.MinValue;
        private float _shownSpeed = float.NaN;
        private (int Fps, float Left, float Right)? _shownStats;
        private int _previewSecond = int.MinValue;
        private int _previewBeatShown = int.MinValue;

        private bool Pinned => _settings.Current.pinDesktopReplayUI;

        private void Start() {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 100;
            _canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2;
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            _group = gameObject.AddComponent<CanvasGroup>();
            var root = (RectTransform)transform;

            BuildBar(root);
            BuildPreview();
            BuildMapCard(root);
            BuildPlayerCard(root);
            BuildStatsCard(root);
            BuildTopRightControls(root);
            BuildTooltip(root);
            _pinButton.SetActive(Pinned);
            _canvas.enabled = true;
            _group.alpha = 0f;
            _lastMousePosition = Input.mousePosition;
        }

        private void Update() {
            if (!_entered) {
                if (_timeSync.SongTime > 0f) {
                    Enter();
                }

                return;
            }

            bool isPlaying = _timeSync.IsPlaying;
            if (isPlaying != _wasPlaying) {
                _wasPlaying = isPlaying;
                if (!isPlaying) {
                    Show();
                } else if (!Pinned && _uiVisible) {
                    Hide(manual: false);
                }
            }

            if (Input.GetKeyDown(KeyCode.C)) {
                if (_uiVisible) {
                    Hide(manual: true);
                } else {
                    Show();
                }
            }

            Vector2 mouse = Input.mousePosition;
            bool mouseMoved = (mouse - _lastMousePosition).sqrMagnitude > 9f;
            if (mouseMoved) {
                _lastMousePosition = mouse;
            }

            if (!_uiVisible) {
                if (Input.GetMouseButtonDown(0)) {
                    _lastMousePosition = mouse;
                    Show();
                    return;
                }

                if (mouseMoved && !_manuallyHidden && Time.unscaledTime >= _ignoreMouseMoveUntil) {
                    Show();
                }

                return;
            }

            Refresh();
            bool interactive = HandleMouse(mouse);
            if (!_uiVisible) {
                return;
            }

            if (Pinned || !isPlaying || mouseMoved || interactive || _scrub.Dragging || Input.GetMouseButton(0)) {
                _hideAt = Time.unscaledTime + AutoHideSeconds;
            } else if (Time.unscaledTime >= _hideAt) {
                Hide(manual: false);
            }
        }

        private void BuildBar(RectTransform root) {
            RectTransform bar = Card(root, "Bar", new Vector2(BarWidth, BarHeight));
            bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(0.5f, 0f);
            bar.anchoredPosition = new Vector2(0f, 18f);
            _bar = bar;

            float x = -BarWidth / 2f + 12f;
            _playButton = Button(bar, new Vector2(x + ButtonSize / 2f, 0f), _sprites.Pause, _timeSync.TogglePause, ButtonStyle.Filled, tooltip: () => _timeSync.IsPlaying ? "Pause (Space)" : "Play (Space)");
            _playButton.OnIconChanged(icon => _animator.Pop(icon, 0.7f));
            x += ButtonSize + 12f;

            const float rightWidth = 316f;
            float timelineWidth = BarWidth - 24f - (x + BarWidth / 2f - 12f) - rightWidth;
            RectTransform timelineHost = UIElements.CreateRect(bar, "TimelineHost", new Vector2(x + timelineWidth / 2f, 0f), new Vector2(timelineWidth, TimelineHeight));
            _timelineView = new TimelineView(timelineHost, TimelineHeight, 1.5f, Radius, _timeline, _sprites, _materials, _animator);
            _scrub = new TimelineScrub(_timelineView, _timeSync, _timeline, _loop);
            x += timelineWidth + 14f;

            ImageView separator = UIElements.CreateImage(bar, "Separator", new Vector2(x, 0f), new Vector2(1.5f, 36f));
            separator.sprite = BeatSaberMarkupLanguage.Utilities.ImageResources.WhitePixel;
            separator.color = LeaderboardStyle.Hairline;
            x += 12f;

            _timeText = Text(bar, new Vector2(x + 52f, 9f), new Vector2(104f, 24f), 21f, TextAlignmentOptions.Capline);
            _beatText = Text(bar, new Vector2(x + 52f, -12f), new Vector2(104f, 20f), 16f, TextAlignmentOptions.Capline);
            _beatText.color = LeaderboardStyle.Muted;
            x += 112f;

            Button(bar, new Vector2(x + 14f, 0f), null, () => _timeSync.StepSpeed(-ReplayTimeSyncController.SpeedStep), label: "−", size: 28f, tooltip: () => "Slower (-)");
            _speedText = Text(bar, new Vector2(x + 58f, 0f), new Vector2(56f, 26f), 20f, TextAlignmentOptions.Capline);
            Button(bar, new Vector2(x + 102f, 0f), null, () => _timeSync.StepSpeed(ReplayTimeSyncController.SpeedStep), label: "+", size: 28f, tooltip: () => "Faster (=)");
            x += 126f;

            _loopButton = Button(bar, new Vector2(x + 20f, 0f), _sprites.Loop, _loop.Toggle, tooltip: () => _loop.Active ? "Disable loop" : "Loop section");
        }

        private void BuildTopRightControls(RectTransform root) {
            float width = ButtonSize * 3f + FloatingGap * 2f;
            RectTransform controls = UIElements.CreateRect(root, "Controls", new Vector2(-18f, -18f), new Vector2(width, ButtonSize));
            controls.anchorMin = controls.anchorMax = controls.pivot = new Vector2(1f, 1f);
            _topRight = controls;

            float step = ButtonSize + FloatingGap;
            _pinButton = Button(controls, new Vector2(-step, 0f), _sprites.Pin, TogglePin, ButtonStyle.Floating, tooltip: () => Pinned ? "Unpin controls" : "Pin controls", tooltipBelow: true);
            Button(controls, Vector2.zero, _sprites.Minus, () => Hide(manual: true), ButtonStyle.Floating, tooltip: () => "Hide controls (C)", tooltipBelow: true);
            Button(controls, new Vector2(step, 0f), _sprites.Close, () => _pauseMenu.InvokeMethod<object, PauseMenuManager>("MenuButtonPressed"), ButtonStyle.Floating, danger: true, tooltip: () => "Exit replay", tooltipBelow: true);
        }

        private void BuildTooltip(RectTransform root) {
            var initialSize = new Vector2(140f, 34f);
            _tooltip = UIElements.CreateRect(root, "Tooltip", Vector2.zero, initialSize);
            _tooltipBackground = UIElements.CreateImage(_tooltip, "Background", Vector2.zero, initialSize);
            _materials.ConfigureRoundedRect(_tooltipBackground, Radius);
            _tooltipBackground.color = LeaderboardStyle.Card;
            _tooltipBorder = UIElements.CreateImage(_tooltip, "Border", Vector2.zero, initialSize);
            _materials.ConfigureOutlinedRect(_tooltipBorder, Radius);
            _tooltipBorder.color = LeaderboardStyle.Hairline;
            _tooltipText = Text(_tooltip, Vector2.zero, new Vector2(120f, 26f), 17f, TextAlignmentOptions.Capline);
            _tooltipText.color = LeaderboardStyle.Foreground;
            _tooltip.gameObject.SetActive(false);
        }

        private void BuildPreview() {
            _preview = Card(_bar, "Preview", new Vector2(92f, 50f));
            _previewTime = Text(_preview, new Vector2(0f, 9f), new Vector2(88f, 22f), 19f, TextAlignmentOptions.Capline);
            _previewBeat = Text(_preview, new Vector2(0f, -11f), new Vector2(88f, 18f), 15f, TextAlignmentOptions.Capline);
            _previewBeat.color = LeaderboardStyle.Muted;
            _preview.gameObject.SetActive(false);
        }

        private void BuildMapCard(RectTransform root) {
            const float mapWidth = 470f;
            const float coverSize = MapHeight - CardInset * 2f;
            RectTransform map = Corner(Card(root, "Map", new Vector2(mapWidth, MapHeight)), new Vector2(18f, -18f));
            ImageView cover = UIElements.CreateImage(map, "Cover", new Vector2(-mapWidth / 2f + CardInset + coverSize / 2f, 0f), Vector2.one * coverSize);
            cover.material = _materials.RoundedImageMaterial;
            LoadCover(cover).RunTask();

            BeatmapLevel level = _replayState.CurrentBeatmapLevel;
            float textLeft = -mapWidth / 2f + CardInset + coverSize + 14f;
            float textWidth = mapWidth / 2f - 14f - textLeft;
            CurvedTextMeshPro title = Line(map, textLeft, textWidth, 38f, 26f);
            title.fontStyle = FontStyles.Bold;
            title.text = string.IsNullOrEmpty(level.songSubName) ? level.songName : $"{level.songName} <size=75%><color={LeaderboardStyle.MutedHex}>{level.songSubName}</color></size>";
            Line(map, textLeft, textWidth, 15f, 18f).text = $"<color={LeaderboardStyle.MutedHex}>by</color> {level.songAuthorName}";
            Line(map, textLeft, textWidth, -6f, 18f).text = $"<color={LeaderboardStyle.MutedHex}>mapped by</color> {string.Join(" & ", level.allMappers)}";

            const float chipHeight = 30f;
            RectTransform chip = UIElements.CreateRect(map, "Difficulty", new Vector2(textLeft + textWidth / 2f, -MapHeight / 2f + CardInset + chipHeight / 2f + 2f), new Vector2(textWidth, chipHeight));
            ImageView chipBorder = UIElements.CreateImage(chip, "Border", Vector2.zero, new Vector2(textWidth, chipHeight));
            _materials.ConfigureOutlinedRect(chipBorder, Radius);
            chipBorder.color = LeaderboardStyle.Hairline;
            ImageView edge = UIElements.CreateImage(chip, "Edge", new Vector2(-textWidth / 2f + 12f, 0f), new Vector2(3f, chipHeight - 12f));
            edge.sprite = BeatSaberMarkupLanguage.Utilities.ImageResources.WhitePixel;
            edge.color = LeaderboardStyle.Difficulty(_replayState.CurrentBeatmapKey.difficulty);
            string modifiers = _replayState.CurrentModifiers == null ? string.Empty : string.Join(", ", ScoreSaberGameplayModifiers.ToCodeList(_replayState.CurrentModifiers, true));
            CurvedTextMeshPro difficulty = Text(chip, new Vector2(10f, 0f), new Vector2(textWidth - 20f, chipHeight + 6f), 18f, TextAlignmentOptions.CaplineLeft);
            difficulty.overflowMode = TextOverflowModes.Ellipsis;
            difficulty.text = DifficultyLabel(level, _replayState.CurrentBeatmapKey) + (modifiers.Length > 0 ? $"  <color={LeaderboardStyle.MutedHex}>{modifiers}</color>" : string.Empty);
        }

        private void BuildPlayerCard(RectTransform root) {
            const float avatarSize = PlayerHeight - CardInset * 2f;
            RectTransform player = Corner(Card(root, "Player", new Vector2(PlayerWidth, PlayerHeight)), new Vector2(18f, -18f - MapHeight - 10f));
            _avatar = UIElements.CreateImage(player, "Avatar", new Vector2(-PlayerWidth / 2f + CardInset + avatarSize / 2f, 0f), Vector2.one * avatarSize);
            _avatar.material = _materials.RoundedImageMaterial;
            _avatar.gameObject.SetActive(false);
            _playerLeft = -PlayerWidth / 2f + CardInset + avatarSize + 12f;
            _playerTextWidth = PlayerWidth / 2f - 12f - _playerLeft;
            _flag = UIElements.CreateImage(player, "Flag", new Vector2(_playerLeft + 11f, 11f), new Vector2(22f, 15f));
            _flag.preserveAspect = true;
            _flag.gameObject.SetActive(false);
            _playerName = Line(player, _playerLeft, _playerTextWidth, 11f, 22f);
            _playerName.fontStyle = FontStyles.Bold;
            _playerName.text = _replayState.CurrentPlayerName;
            _player = player;
            ShowPlayer().RunTask();
        }

        private void BuildStatsCard(RectTransform root) {
            RectTransform stats = Corner(Card(root, "Stats", new Vector2(PlayerWidth, StatsHeight)), new Vector2(18f, -18f - MapHeight - 10f - PlayerHeight - 10f));
            _statsText = Line(stats, -PlayerWidth / 2f + 14f, PlayerWidth - 28f, 0f, 18f);
        }

        private static string DifficultyLabel(BeatmapLevel level, BeatmapKey key) {
            string characteristic = key.CharacteristicSerializedName();
            string custom = CustomDifficultyLabel(level, key);
            if (custom != null) {
                return characteristic == "Standard" ? custom : $"{characteristic} {custom}";
            }

            return LeaderboardStyle.DifficultyLabel(key.difficulty, characteristic);
        }

        private static string CustomDifficultyLabel(BeatmapLevel level, BeatmapKey key) {
            string label = null;
#if BEAT_SABER_1_29_0
            if (key.difficultyBeatmap != null) {
                label = SongCore.Collections.RetrieveDifficultyData(key.difficultyBeatmap)?._difficultyLabel;
            }
#elif BEAT_SABER_1_37_1 || BEAT_SABER_1_38_0
            if (level != null) {
                label = SongCore.Collections.RetrieveDifficultyData(level, key)?._difficultyLabel;
            }
#else
            if (!string.IsNullOrEmpty(key.levelId)) {
                label = SongCore.Collections.GetCustomLevelSongDifficultyData(key)?._difficultyLabel;
            }
#endif
            return string.IsNullOrWhiteSpace(label) ? null : label.Trim();
        }

        private void TogglePin() {
            _settings.Current.pinDesktopReplayUI = !_settings.Current.pinDesktopReplayUI;
            _settings.Save();
            _pinButton.SetActive(Pinned);
            if (!Pinned) {
                _hideAt = Time.unscaledTime + AutoHideSeconds;
            }
        }

        private void Show() {
            _manuallyHidden = false;
            _uiVisible = true;
            _canvas.enabled = true;
            _hideAt = Time.unscaledTime + AutoHideSeconds;
            _animator.Fade(_group, _group.alpha, 1f, UIAnimator.Quick);
        }

        private void Hide(bool manual) {
            _manuallyHidden = manual;
            _uiVisible = false;
            _ignoreMouseMoveUntil = Time.unscaledTime + MouseMoveIgnoreSeconds;
            _lastMousePosition = Input.mousePosition;
            _scrub.Release();
            _preview.gameObject.SetActive(false);
            HideTooltip();
            foreach (OverlayButton button in _buttons) {
                button.SetHovered(false);
            }

            _animator.Fade(_group, _group.alpha, 0f, UIAnimator.Quick, completed: () => {
                if (!_uiVisible && _canvas != null) {
                    _canvas.enabled = false;
                }
            });
        }

        private async Task LoadCover(ImageView cover) {
            Sprite sprite = await _replayState.CurrentBeatmapLevel.previewMediaData.GetCoverSpriteAsync();
            if (cover != null) {
                cover.sprite = sprite;
            }
        }

        private async Task ShowPlayer() {
            PlayerProfile profile;
            try {
                profile = await _replayState.CurrentPlayerProfile;
            } catch (Exception ex) {
                Plugin.Log.Debug($"Replay player profile unavailable: {ex.Message}");
                return;
            }

            if (profile == null || _playerName == null) {
                return;
            }

            const float flagOffset = 28f;
            float nameWidth = _playerTextWidth - flagOffset;
            _playerName.text = profile.Name;
            _playerName.color = LeaderboardStyle.PlayerName(profile);
            _playerName.rectTransform.anchoredPosition = new Vector2(_playerLeft + flagOffset + nameWidth / 2f, _playerName.rectTransform.anchoredPosition.y);
            _playerName.rectTransform.sizeDelta = new Vector2(nameWidth, _playerName.rectTransform.sizeDelta.y);
            _avatar.gameObject.SetActive(true);
            _animator.Pop(_avatar.transform, 0.85f, UIAnimator.Slow);
            _avatar.SetImageAsync(profile.Avatar).RunTask();
            _flag.gameObject.SetActive(true);
            _flag.SetImageAsync(ScoreSaberEndpoints.Flag(profile.Country)).RunTask();
            ShowRanks(profile);
            if (_entered && (!_player.TryGetComponent(out CanvasGroup playerGroup) || playerGroup.alpha >= 0.99f)) {
                _animator.Fade(_player, 0.5f, 1f, UIAnimator.Standard);
            }
        }

        private void ShowRanks(PlayerProfile profile) {
            const float y = -12f;
            const float gap = 5f;
            float x = _playerLeft;
            void Icon(string source, Vector2 size, Color color) {
                ImageView icon = UIElements.CreateImage(_player, "RankIcon", new Vector2(x + size.x / 2f, y), size);
                icon.preserveAspect = true;
                icon.color = color;
                icon.SetImageAsync(source).RunTask();
                x += size.x + gap;
            }

            void Label(string value, Color color) {
                CurvedTextMeshPro text = Text(_player, Vector2.zero, new Vector2(120f, 30f), 17f, TextAlignmentOptions.CaplineLeft);
                text.text = value;
                text.color = color;
                float width = text.GetPreferredValues(value).x;
                text.rectTransform.sizeDelta = new Vector2(width + 2f, 30f);
                text.rectTransform.anchoredPosition = new Vector2(x + width / 2f + 1f, y);
                x += width + gap;
            }

            Icon("#GlobalIcon", Vector2.one * 15f, LeaderboardStyle.Muted);
            Label("#" + LeaderboardFormatting.Number(profile.Stats.Rank), LeaderboardStyle.Foreground);
            Label("·", LeaderboardStyle.Muted);
            Icon(ScoreSaberEndpoints.Flag(profile.Country), new Vector2(20f, 14f), Color.white);
            Label("#" + LeaderboardFormatting.Number(profile.Stats.CountryRank), LeaderboardStyle.Foreground);
        }

        private void Enter() {
            _entered = true;
            _uiVisible = true;
            _manuallyHidden = false;
            _wasPlaying = _timeSync.IsPlaying;
            _lastMousePosition = Input.mousePosition;
            _hideAt = Time.unscaledTime + AutoHideSeconds;
            _canvas.enabled = true;
            _animator.Kill(_group.gameObject, "fade");
            _group.alpha = 1f;

            for (int i = 0; i < _cards.Count; i++) {
                _animator.Kill(_cards[i].gameObject, "fade");
                _animator.Appear(_cards[i], new Vector2(-40f, 0f), 0.5f, i * 0.07f);
            }

            _animator.Appear(_topRight, new Vector2(40f, 0f), 0.5f, 0.03f);
            _animator.Appear(_bar, new Vector2(0f, -40f), 0.5f, 0.05f);
        }

        private void Refresh() {
            float time = _timeSync.SongTime;
            _timelineView.SetTime(time);
            _timelineView.SetLoop(_loop);

            int second = (int)time;
            if (second != _shownSecond) {
                _shownSecond = second;
                _timeText.text = $"{ReplayTimelineData.Clock(time)} <color={LeaderboardStyle.MutedHex}>/ {ReplayTimelineData.Clock(_timeline.Duration)}</color>";
            }

            int beat = _timeline.Beat(time);
            if (beat != _shownBeat) {
                _shownBeat = beat;
                _beatText.text = ReplayTimelineData.BeatLabel(beat);
            }

            float speed = _timeSync.SpeedRatio;
            if (speed != _shownSpeed) {
                _shownSpeed = speed;
                _speedText.text = speed.ToString("0%", CultureInfo.InvariantCulture);
            }

            _playButton.SetIcon(_timeSync.IsPlaying ? _sprites.Pause : _sprites.Play);
            _loopButton.SetActive(_loop.Active);
            _pinButton.SetActive(Pinned);

            var stats = (_stats.Fps, _stats.LeftSaberSpeed, _stats.RightSaberSpeed);
            if (_shownStats != stats) {
                _shownStats = stats;
                _statsText.text = Stats();
            }
        }

        private string Stats() {
            string Value(string label, string value, Color color) =>
                $"<color={LeaderboardStyle.MutedHex}>{label}</color> <color=#{ColorUtility.ToHtmlStringRGB(color)}>{value}</color>";

            Color fps = _stats.FpsColor;
            return Value("FPS", _stats.Fps.ToString(CultureInfo.InvariantCulture), fps) + "     "
                + Value("Left", _stats.LeftSaberSpeed.ToString("0.0", CultureInfo.InvariantCulture) + " m/s", LeaderboardStyle.LeftHand) + "     "
                + Value("Right", _stats.RightSaberSpeed.ToString("0.0", CultureInfo.InvariantCulture) + " m/s", LeaderboardStyle.RightHand);
        }

        private bool HandleMouse(Vector2 mouse) {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_timelineView.Root, mouse, null, out Vector2 local);
            bool overTimeline = _timelineView.Contains(local);

            if (Input.GetMouseButtonDown(0)) {
                if (overTimeline) {
                    _scrub.Press(local);
                } else {
                    foreach (OverlayButton button in _buttons) {
                        if (button.Contains(mouse)) {
                            button.Click();
                            break;
                        }
                    }
                }
            } else if (Input.GetMouseButton(0)) {
                _scrub.Drag(local);
            } else {
                _scrub.Release();
            }

            if (!_uiVisible) {
                return false;
            }

            float scroll = Input.mouseScrollDelta.y;
            if (overTimeline && scroll != 0f) {
                _timeSync.SeekBy(Mathf.Sign(scroll) * 60f / _timeline.BeatsPerMinute);
            }

            OverlayButton hoveredButton = null;
            foreach (OverlayButton button in _buttons) {
                bool hovered = button.Contains(mouse);
                if (hovered) {
                    hoveredButton = button;
                }
                button.SetHovered(hovered);
            }

            UpdatePreview(overTimeline || _scrub.Dragging, local);
            UpdateTooltip(_scrub.Dragging ? null : hoveredButton);
            return overTimeline || hoveredButton != null;
        }

        private void HideTooltip() {
            _tooltipButton = null;
            _shownTooltipText = null;
            if (_tooltip != null) {
                _tooltip.gameObject.SetActive(false);
            }
        }

        private void UpdateTooltip(OverlayButton hovered) {
            if (_tooltip == null) {
                return;
            }

            string text = hovered?.TooltipText;
            if (hovered == null || string.IsNullOrEmpty(text)) {
                HideTooltip();
                return;
            }

            bool newlyShown = !_tooltip.gameObject.activeSelf;
            if (newlyShown) {
                _tooltip.gameObject.SetActive(true);
                _tooltip.SetAsLastSibling();
                _animator.Fade(_tooltip, 0f, 1f, UIAnimator.Quick);
            }

            if (text != _shownTooltipText) {
                _shownTooltipText = text;
                _tooltipText.text = text;
                float textWidth = Mathf.Ceil(_tooltipText.GetPreferredValues(text).x);
                var size = new Vector2(Mathf.Max(64f, textWidth + 24f), 34f);
                _tooltip.sizeDelta = size;
                _tooltipBackground.rectTransform.sizeDelta = size;
                _tooltipBorder.rectTransform.sizeDelta = size;
                _tooltipText.rectTransform.sizeDelta = new Vector2(size.x - 16f, 26f);
            }

            if (newlyShown || hovered != _tooltipButton) {
                _tooltipButton = hovered;
                RectTransform root = (RectTransform)transform;
                RectTransform buttonRect = hovered.Rect;
                float edgeY = hovered.TooltipBelow ? buttonRect.rect.yMin : buttonRect.rect.yMax;
                Vector3 world = buttonRect.TransformPoint(new Vector3(0f, edgeY, 0f));
                Vector3 local = root.InverseTransformPoint(world);
                float halfWidth = _tooltip.sizeDelta.x * 0.5f;
                float minX = root.rect.xMin + halfWidth + 14f;
                float maxX = root.rect.xMax - halfWidth - 14f;
                float clampedX = minX <= maxX ? Mathf.Clamp(local.x, minX, maxX) : 0f;
                float offsetY = hovered.TooltipBelow ? -(_tooltip.sizeDelta.y * 0.5f + 10f) : (_tooltip.sizeDelta.y * 0.5f + 12f);
                _tooltip.localPosition = new Vector3(clampedX, local.y + offsetY, 0f);
            }
        }

        private void UpdatePreview(bool previewing, Vector2 local) {
            if (!previewing) {
                _preview.gameObject.SetActive(false);
                return;
            }

            if (!_preview.gameObject.activeSelf) {
                _preview.gameObject.SetActive(true);
                _animator.Fade(_preview, 0f, 1f, UIAnimator.Quick);
            }

            RectTransform timeline = _timelineView.Root;
            float time = Mathf.Clamp(_timelineView.TimeAt(local), 0f, _timeline.Duration);
            Vector3 world = timeline.TransformPoint(new Vector3(Mathf.Clamp(local.x, timeline.rect.xMin, timeline.rect.xMax), timeline.rect.yMax, 0f));
            Vector3 anchor = ((RectTransform)_preview.parent).InverseTransformPoint(world);
            _preview.localPosition = new Vector3(anchor.x, anchor.y + 34f, 0f);
            int second = (int)time;
            if (second != _previewSecond) {
                _previewSecond = second;
                _previewTime.text = ReplayTimelineData.Clock(time);
            }

            int beat = _timeline.Beat(time);
            if (beat != _previewBeatShown) {
                _previewBeatShown = beat;
                _previewBeat.text = ReplayTimelineData.BeatLabel(beat);
            }
        }

        private RectTransform Card(RectTransform parent, string name, Vector2 size) {
            RectTransform card = UIElements.CreateRect(parent, name, Vector2.zero, size);
            ImageView background = UIElements.CreateImage(card, "Background", Vector2.zero, size);
            _materials.ConfigureRoundedRect(background, Radius);
            background.color = LeaderboardStyle.Card;
            ImageView border = UIElements.CreateImage(card, "Border", Vector2.zero, size);
            _materials.ConfigureOutlinedRect(border, Radius);
            border.color = LeaderboardStyle.Hairline;
            return card;
        }

        private RectTransform Corner(RectTransform card, Vector2 position) {
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0f, 1f);
            card.anchoredPosition = position;
            _cards.Add(card);
            return card;
        }

        private static CurvedTextMeshPro Line(RectTransform parent, float left, float width, float y, float fontSize) {
            CurvedTextMeshPro text = Text(parent, new Vector2(left + width / 2f, y), new Vector2(width, fontSize * 1.8f), fontSize, TextAlignmentOptions.CaplineLeft);
            text.overflowMode = TextOverflowModes.Ellipsis;
            return text;
        }

        private static CurvedTextMeshPro Text(RectTransform parent, Vector2 position, Vector2 size, float fontSize, TextAlignmentOptions alignment) {
            CurvedTextMeshPro text = UIElements.CreateText(parent, "Text", position, size, fontSize, alignment);
            text.richText = true;
            return text;
        }

        private OverlayButton Button(RectTransform parent, Vector2 position, Sprite icon, Action clicked, ButtonStyle style = ButtonStyle.Outlined, string label = null, float size = ButtonSize, bool danger = false, Func<string> tooltip = null, bool tooltipBelow = false) {
            var button = new OverlayButton(parent, position, size, icon, label, clicked, style, danger, _materials, tooltip, tooltipBelow);
            _buttons.Add(button);
            return button;
        }

        private sealed class OverlayButton {
            private readonly RectTransform _rect;
            private readonly ImageView _fill;
            private readonly ImageView _background;
            private readonly ImageView _icon;
            private readonly CurvedTextMeshPro _label;
            private readonly Action _clicked;
            private readonly ButtonStyle _style;
            private readonly bool _danger;
            private readonly Func<string> _tooltip;
            private readonly bool _tooltipBelow;
            private Action<Transform> _iconChanged;
            private bool _hovered;
            private bool _active;

            internal OverlayButton(RectTransform parent, Vector2 position, float size, Sprite icon, string label, Action clicked, ButtonStyle style, bool danger, ScoreSaberUIMaterials materials, Func<string> tooltip, bool tooltipBelow) {
                _clicked = clicked;
                _style = style;
                _danger = danger;
                _tooltip = tooltip;
                _tooltipBelow = tooltipBelow;
                _rect = UIElements.CreateRect(parent, "Button", position, Vector2.one * size);
                if (style == ButtonStyle.Floating) {
                    _fill = UIElements.CreateImage(_rect, "Fill", Vector2.zero, Vector2.one * size);
                    materials.ConfigureRoundedRect(_fill, Radius);
                }

                _background = UIElements.CreateImage(_rect, "Background", Vector2.zero, Vector2.one * size);
                if (style == ButtonStyle.Filled) {
                    materials.ConfigureRoundedRect(_background, Radius);
                } else {
                    materials.ConfigureOutlinedRect(_background, Radius);
                }

                if (icon != null) {
                    _icon = UIElements.CreateImage(_rect, "Icon", Vector2.zero, Vector2.one * size * 0.46f);
                    _icon.sprite = icon;
                    _icon.preserveAspect = true;
                } else {
                    _label = UIElements.CreateText(_rect, "Label", new Vector2(0f, size * 0.04f), Vector2.one * size, size * 0.8f, TextAlignmentOptions.Midline);
                    _label.text = label;
                    _label.fontStyle = FontStyles.Bold;
                }

                Apply();
            }

            internal RectTransform Rect => _rect;

            internal bool TooltipBelow => _tooltipBelow;

            internal string TooltipText => _tooltip?.Invoke();

            internal void OnIconChanged(Action<Transform> changed) => _iconChanged = changed;

            internal bool Contains(Vector2 screenPoint) => RectTransformUtility.RectangleContainsScreenPoint(_rect, screenPoint, null);

            internal void Click() => _clicked();

            internal void SetIcon(Sprite sprite) {
                if (_icon != null && _icon.sprite != sprite) {
                    _icon.sprite = sprite;
                    _iconChanged?.Invoke(_icon.transform);
                }
            }

            internal void SetHovered(bool hovered) {
                if (hovered != _hovered) {
                    _hovered = hovered;
                    Apply();
                }
            }

            internal void SetActive(bool active) {
                if (active != _active) {
                    _active = active;
                    Apply();
                }
            }

            private void Apply() {
                if (_style == ButtonStyle.Filled) {
                    _background.color = _hovered ? LeaderboardStyle.PrimaryHover : LeaderboardStyle.Primary;
                    SetForeground(LeaderboardStyle.Background);
                    return;
                }

                if (_style == ButtonStyle.Floating) {
                    if (_danger && _hovered) {
                        _fill.color = FloatingDangerFill;
                        _background.color = LeaderboardStyle.Negative;
                        SetForeground(LeaderboardStyle.Negative);
                    } else if (_active) {
                        _fill.color = FloatingActiveFill;
                        _background.color = LeaderboardStyle.Primary;
                        SetForeground(LeaderboardStyle.Primary);
                    } else if (_hovered) {
                        _fill.color = FloatingHoverFill;
                        _background.color = LeaderboardStyle.Primary;
                        SetForeground(LeaderboardStyle.Primary);
                    } else {
                        _fill.color = LeaderboardStyle.Card;
                        _background.color = LeaderboardStyle.Hairline;
                        SetForeground(LeaderboardStyle.Foreground);
                    }

                    return;
                }

                bool lit = _hovered || _active;
                _background.color = _active ? LeaderboardStyle.Primary : LeaderboardStyle.WithAlpha(LeaderboardStyle.Muted, _hovered ? 0.8f : 0.45f);
                SetForeground(lit ? LeaderboardStyle.Primary : LeaderboardStyle.Foreground);
            }

            private void SetForeground(Color color) {
                if (_icon != null) {
                    _icon.color = color;
                }
                if (_label != null) {
                    _label.color = color;
                }
            }
        }
    }
}
