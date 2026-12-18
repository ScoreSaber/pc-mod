using BeatSaberMarkupLanguage;
using HMUI;
using IPA.Utilities;
using ScoreSaber.Core;
using ScoreSaber.Core.Configuration;
using ScoreSaber.Core.Gameplay;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.Leaderboards.UI.ScoreDetails;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ScoreSaber.Features.Leaderboards.UI {
    internal sealed class LeaderboardScoreRowView : RecycledRowView, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler {
        private static readonly FieldAccessor<ImageView, ImageView.GradientDirection>.Accessor ImageGradientDirection =
            FieldAccessor<ImageView, ImageView.GradientDirection>.GetAccessor("_gradientDirection");

        private const float ChipHeight = 4.8f;
        private const float ChipFontSize = 3.25f;
        private const float SecondaryChipFontSize = 2.95f;
        private const float ChipGap = 1.5f;
        private const float RankRight = -36.2f;
        private const float ContentRight = 42.6f;
        private const float FlagSize = 3.2f;
        private const float AvatarSize = 4.8f;
        private const float DeviceGap = 1.4f;
        private const float DeviceSpacing = 0.5f;

        private SettingsService _settings;
        private ImageView _separator;
        private CurvedTextMeshPro _rankText;
        private ImageView _flagImage;
        private ImageView _avatarImage;
        private CurvedTextMeshPro _nameText;
        private ImageView _headsetImage;
        private ImageView _leftControllerImage;
        private ImageView _rightControllerImage;
        private StatChip _modifiersChip;
        private StatChip _ageChip;
        private StatChip _scoreChip;
        private StatChip _accuracyChip;
        private StatChip _ppChip;
        private StatChip _comboChip;
        private RemoteImageBinding _avatarBinding;
        private RemoteImageBinding _flagBinding;
        private LeaderboardDeviceIconService _deviceIcons;
        private Action<ScoreMap> _selected;
        private Action<string> _playerSelected;
        private ScoreMap _score;
        private bool _highlighted;
        private Color _restingBackgroundColor = Color.clear;

        internal void Initialize(
            SettingsService settings,
            RemoteImageService remoteImageService,
            ScoreSaberUIMaterials materials,
            LeaderboardDeviceIconService deviceIcons,
            Action<ScoreMap> selected,
            Action<string> playerSelected,
            UIAnimator animator,
            Image separatorTemplate = null) {

            _settings = settings;
            _deviceIcons = deviceIcons;
            _selected = selected;
            _playerSelected = playerSelected;

            RectTransform root = InitializeContent(animator);
            InitializeHoverBackground(materials, 0.9f);

            _separator = UIElements.CreateImage(root, "Separator", new Vector2(0f, -3.25f), new Vector2(86f, 0.15f));
            ApplySeparatorStyle(_separator, separatorTemplate);

            _rankText = UIElements.CreateNumber(root, "Rank", new Vector2(RankRight - 4.2f, 0f), new Vector2(8.4f, 5.8f), 3.4f, TextAlignmentOptions.Right);
            _rankText.fontStyle = FontStyles.Bold | FontStyles.Italic;
            _rankText.fontSizeMin = 2.2f;
            _rankText.fontSizeMax = 3.4f;
            _rankText.enableAutoSizing = true;

            _flagImage = UIElements.CreateImage(root, "Flag", Vector2.zero, new Vector2(FlagSize, FlagSize));
            _flagImage.preserveAspect = true;
            UIElements.Skew(_flagImage);
            _flagBinding = new RemoteImageBinding(_flagImage, remoteImageService);

            _avatarImage = UIElements.CreateAvatar(root, Vector2.zero, AvatarSize);
            _avatarBinding = new RemoteImageBinding(_avatarImage, remoteImageService, circular: true);

            _nameText = UIElements.CreateText(root, "PlayerName", Vector2.zero, new Vector2(29f, 5.8f), 3.4f, TextAlignmentOptions.CaplineLeft);
            _nameText.fontStyle = FontStyles.Italic;
            _nameText.overflowMode = TextOverflowModes.Ellipsis;
            _nameText.raycastTarget = true;
            PointerTarget nameTarget = _nameText.gameObject.AddComponent<PointerTarget>();
            nameTarget.Clicked = NameClicked;
            nameTarget.Hovered = hovered => _nameText.fontStyle = hovered && _score != null ? (FontStyles.Italic | FontStyles.Underline) : FontStyles.Italic;

            _headsetImage = UIElements.CreateDeviceImage(root, "Headset", new Vector2(4.2f, 2.1f));
            _leftControllerImage = UIElements.CreateDeviceImage(root, "LeftController", new Vector2(2.6f, 2f));
            _rightControllerImage = UIElements.CreateDeviceImage(root, "RightController", new Vector2(2.6f, 2f));

            _modifiersChip = new StatChip(root, "Modifiers", ChipHeight, SecondaryChipFontSize, alignment: TextAlignmentOptions.Center, maxWidth: 10.8f);
            _ageChip = new StatChip(root, "ScoreAge", ChipHeight, SecondaryChipFontSize, 4.6f, TextAlignmentOptions.Left);
            _scoreChip = new StatChip(root, "Score", ChipHeight, ChipFontSize, 10.6f, TextAlignmentOptions.Right);
            _accuracyChip = new StatChip(root, "Accuracy", ChipHeight, ChipFontSize, 8.6f, TextAlignmentOptions.Right);
            _ppChip = new StatChip(root, "PP", ChipHeight, ChipFontSize, 10.0f, TextAlignmentOptions.Right);
            _comboChip = new StatChip(root, "Combo", ChipHeight, ChipFontSize, 4.6f, TextAlignmentOptions.Center);
        }

        internal void Bind(ScoreMap score, bool ranked, bool highlighted, bool showSeparator = true, int? rankOverride = null, bool showBackground = false) {
            LeaderboardScore value = score.Score;
            Settings settings = _settings.Current;
            _score = score;
            _highlighted = highlighted;
            _restingBackgroundColor = highlighted
                ? LeaderboardStyle.WithAlpha(LeaderboardStyle.Primary, 0.1f)
                : showBackground
                    ? LeaderboardStyle.Surface
                    : Color.clear;
            ResetBackground(_restingBackgroundColor);
            _separator.gameObject.SetActive(showSeparator);
            _nameText.fontStyle = FontStyles.Italic;
            _nameText.raycastTarget = !string.IsNullOrEmpty(value.Player?.Id);

            int rank = rankOverride ?? value.Rank;
            _rankText.text = "#" + LeaderboardFormatting.Number(rank);
            _rankText.color = highlighted ? LeaderboardStyle.Primary : LeaderboardStyle.Foreground;

            string playerName = value.Player?.Name ?? string.Empty;
            _nameText.text = score.IsPlayerPlayHistory && value.PlayOutcome != ScoreSaberPlayOutcome.Clear
                ? FormatNameWithOutcome(playerName, value)
                : playerName;
            _nameText.color = highlighted ? LeaderboardStyle.Primary : LeaderboardStyle.PlayerName(value.Player);

            bool showFlag = settings.Shows(LeaderboardElement.Flags);
            bool showAvatar = settings.Shows(LeaderboardElement.Avatars);
            bool showDevices = settings.Shows(LeaderboardElement.Devices);
            _flagBinding.Load(showFlag ? ScoreSaberEndpoints.Flag(value.Player?.Country) : null);
            _avatarBinding.Load(showAvatar ? value.Player?.Avatar : null);
            _deviceIcons.ShowDevices(_headsetImage, _leftControllerImage, _rightControllerImage, value, showDevices);

            bool hasModifiers = settings.Shows(LeaderboardElement.Modifiers) && value.Mods != null && value.Mods.Count > 0;
            _modifiersChip.SetActive(hasModifiers);
            if (hasModifiers) {
                _modifiersChip.Set(string.Join(",", value.Mods), LeaderboardStyle.Qualified);
            }

            bool hasAge = settings.Shows(LeaderboardElement.ScoreAge);
            _ageChip.SetActive(hasAge);
            if (hasAge) {
                _ageChip.Set(ScoreAgeFormatter.FormatCompactAge(value.CreatedAt), LeaderboardStyle.Muted);
            }

            bool hasScore = settings.Shows(LeaderboardElement.Score);
            _scoreChip.SetActive(hasScore);
            if (hasScore) {
                _scoreChip.Set(LeaderboardFormatting.Number(value.ModifiedScore), LeaderboardStyle.Foreground);
            }

            bool hasPP = ranked && settings.Shows(LeaderboardElement.PP) && value.PP > 0;
            _ppChip.SetActive(hasPP);
            if (hasPP) {
                _ppChip.Set(LeaderboardFormatting.PP(value.PP), LeaderboardStyle.PP);
            }

            bool hasAccuracy = settings.Shows(LeaderboardElement.Accuracy);
            _accuracyChip.SetActive(hasAccuracy);
            if (hasAccuracy) {
                _accuracyChip.Set(LeaderboardFormatting.Percent(score.Accuracy), LeaderboardStyle.Accuracy);
            }

            bool hasCombo = settings.Shows(LeaderboardElement.Combo);
            _comboChip.SetActive(hasCombo);
            if (hasCombo) {
                if (value.MaxCombo == 0 && (!score.IsPlayerPlayHistory || (value.MissedNotes == 0 && value.BadCuts == 0))) {
                    _comboChip.Set("-", LeaderboardStyle.Muted);
                } else if (value.FullCombo && value.PlayOutcome == ScoreSaberPlayOutcome.Clear) {
                    _comboChip.Set("FC", LeaderboardStyle.PositiveText);
                } else {
                    int mistakes = value.MissedNotes + value.BadCuts;
                    _comboChip.Set(mistakes > 0 ? "x " + LeaderboardFormatting.Number(mistakes) : "FC", mistakes > 0 ? LeaderboardStyle.Negative : LeaderboardStyle.PositiveText);
                }
            }

            LayOut(showFlag, showAvatar, showDevices, hasModifiers, hasAge, hasScore, hasAccuracy, hasPP, hasCombo);
        }

        private static void ApplySeparatorStyle(ImageView target, Image template) {
            if (template != null) {
                target.sprite = template.sprite != null ? template.sprite : Utilities.ImageResources.WhitePixel;
                target.material = template.material != null ? template.material : Utilities.ImageResources.NoGlowMat;
                target.type = template.type;
                target.pixelsPerUnitMultiplier = template.pixelsPerUnitMultiplier;
                target.fillCenter = template.fillCenter;
                target.color = template.color;
                if (template is ImageView templateView) {
                    target.gradient = templateView.gradient;
                    target.color0 = templateView.color0;
                    target.color1 = templateView.color1;
                    ImageGradientDirection(ref target) = ImageGradientDirection(ref templateView);
                }

                float height = template.rectTransform != null ? template.rectTransform.rect.height : 0f;
                if (height <= 0f && template.rectTransform != null) {
                    height = template.rectTransform.sizeDelta.y;
                }
                if (height > 0.05f && height <= 1.5f) {
                    target.rectTransform.sizeDelta = new Vector2(target.rectTransform.sizeDelta.x, height);
                }
                target.SetVerticesDirty();
            } else {
                target.sprite = Utilities.ImageResources.WhitePixel;
                target.color = LeaderboardStyle.WithAlpha(Color.white, 0.10f);
            }
        }

        private static string FormatNameWithOutcome(string playerName, LeaderboardScore value) {
            string outcomeLabel;
            Color outcomeColor;
            switch (value.PlayOutcome) {
                case ScoreSaberPlayOutcome.Fail:
                    outcomeLabel = "Fail " + LeaderboardFormatting.Duration(value.PlayOutcomeTime ?? 0d);
                    outcomeColor = LeaderboardStyle.Negative;
                    break;
                case ScoreSaberPlayOutcome.Quit:
                    outcomeLabel = "Quit " + LeaderboardFormatting.Duration(value.PlayOutcomeTime ?? 0d);
                    outcomeColor = LeaderboardStyle.Quit;
                    break;
                default:
                    outcomeLabel = "Restart " + LeaderboardFormatting.Duration(value.PlayOutcomeTime ?? 0d);
                    outcomeColor = LeaderboardStyle.Restart;
                    break;
            }

            string suffix = $"<color=#{ColorUtility.ToHtmlStringRGB(outcomeColor)}>· {outcomeLabel}</color>";
            return string.IsNullOrEmpty(playerName) ? suffix : $"{playerName}  {suffix}";
        }

        private void LayOut(bool showFlag, bool showAvatar, bool showDevices, bool hasModifiers, bool hasAge, bool hasScore, bool hasAccuracy, bool hasPP, bool hasCombo) {
            float x = RankRight;
            if (showAvatar) {
                x += 1.2f;
                _avatarImage.rectTransform.anchoredPosition = new Vector2(x + AvatarSize / 2f, 0f);
                x += AvatarSize;
            }

            if (showFlag) {
                x += 1f;
                _flagImage.rectTransform.anchoredPosition = new Vector2(x + FlagSize / 2f, 0f);
                x += FlagSize;
            }

            float nameLeft = x + 1.1f;
            float chipsLeft = ContentRight;
            PlaceChip(_ageChip, hasAge, ref chipsLeft);
            PlaceChip(_comboChip, hasCombo, ref chipsLeft);
            PlaceChip(_ppChip, hasPP, ref chipsLeft);
            PlaceChip(_accuracyChip, hasAccuracy, ref chipsLeft);
            PlaceChip(_scoreChip, hasScore, ref chipsLeft);
            PlaceChip(_modifiersChip, hasModifiers, ref chipsLeft);

            float rowWidth = showDevices ? LeaderboardDeviceIconService.MeasureRow(_headsetImage, _leftControllerImage, _rightControllerImage, DeviceSpacing) : 0f;
            float devicesWidth = rowWidth > 0f ? DeviceGap + rowWidth : 0f;
            float available = Mathf.Max(6f, chipsLeft - 2.4f - nameLeft - devicesWidth);

            float preferred = _nameText.GetPreferredValues(_nameText.text).x;
            float nameWidth = preferred > 0f ? Mathf.Min(preferred + 0.4f, available) : available;
            _nameText.rectTransform.sizeDelta = new Vector2(nameWidth, 5.8f);
            _nameText.rectTransform.anchoredPosition = new Vector2(nameLeft + nameWidth / 2f, 0f);

            if (rowWidth > 0f) {
                LeaderboardDeviceIconService.LayOutRow(_headsetImage, _leftControllerImage, _rightControllerImage, nameLeft + nameWidth + DeviceGap, 0f, DeviceSpacing);
            }
        }

        private static void PlaceChip(StatChip chip, bool active, ref float right) {
            if (!active) {
                return;
            }

            chip.SetX(right - chip.Width / 2f);
            right -= chip.Width + ChipGap;
        }

        public override void Clear() {
            base.Clear();
            _restingBackgroundColor = Color.clear;
            ResetBackground(Color.clear);
            _nameText.fontStyle = FontStyles.Italic;
            _score = null;
            _avatarBinding.Clear();
            _flagBinding.Clear();
        }

        public void OnPointerClick(PointerEventData eventData) {
            if (_score == null) {
                return;
            }

            UIElements.PlayClickSound();
            _selected(_score);
        }

        private void NameClicked() {
            if (_score == null) {
                return;
            }

            UIElements.PlayClickSound();
            _playerSelected(_score.Score.Player.Id);
        }

        public void OnPointerEnter(PointerEventData eventData) {
            if (_score != null) {
                Animator.FadeColor(Background, LeaderboardStyle.WithAlpha(_highlighted ? LeaderboardStyle.Primary : LeaderboardStyle.Foreground, 0.16f));
            }
        }

        public void OnPointerExit(PointerEventData eventData) {
            if (_score != null) {
                Animator.FadeColor(Background, _restingBackgroundColor, UIAnimator.Standard);
            }
        }

        private void OnDestroy() {
            _avatarBinding.Dispose();
            _flagBinding.Dispose();
        }
    }
}
