using BeatSaberMarkupLanguage;
using HMUI;
using ScoreSaber.Core.Gameplay;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.Leaderboards.UI;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Players.Services;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ScoreSaber.Features.MainMenu.MainFlow.PlayerProfile {
    internal sealed class PlayRowView : RecycledRowView, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler {
        internal const float RowHeight = 8.8f;
        private const float LeftColumnX = -54f;
        private const float DeviceSpacing = 0.5f;
        private const float ChipHeight = 4.6f;
        private const float ChipFontSize = 2.9f;
        private const float ChipGap = 1.2f;
        private const float RightEdge = 59f;
        private const float CoverSize = 6f;
        private const float TextLeft = -40.6f;
        private const float ReplaySize = 5.4f;

        private static readonly Color Quit = new Color(0.96f, 0.62f, 0.04f);
        private static readonly Color Restart = new Color(0.05f, 0.65f, 0.91f);

        private CurvedTextMeshPro _rankText;
        private CurvedTextMeshPro _ageText;
        private CurvedTextMeshPro _songText;
        private CurvedTextMeshPro _detailText;
        private StatChip _outcomeChip;
        private StatChip _accuracyChip;
        private StatChip _ppChip;
        private ImageView _replayButton;
        private Color _replayButtonDefaultColor;
        private HoverHint _replayHint;
        private ImageView _replayIcon;
        private ImageView _headsetImage;
        private ImageView _leftControllerImage;
        private ImageView _rightControllerImage;
        private LeaderboardDeviceIconService _deviceIcons;
        private RemoteImageBinding _coverBinding;
        private Action<PlayerPlay> _mapSelected;
        private Action<PlayerPlay> _replaySelected;
        private PlayerPlay _play;
        private PlayerPlay _replayablePlay;

        internal void Initialize(RemoteImageService remoteImageService, ScoreSaberUIMaterials materials, LeaderboardDeviceIconService deviceIcons, Sprite replayIcon, Action<PlayerPlay> mapSelected, Action<PlayerPlay> replaySelected, UIAnimator animator) {
            _mapSelected = mapSelected;
            _replaySelected = replaySelected;
            _deviceIcons = deviceIcons;

            RectTransform root = InitializeContent(animator);
            InitializeHoverBackground(materials);

            _rankText = UIElements.CreateNumber(root, "Rank", new Vector2(LeftColumnX, 2.6f), new Vector2(10f, 4f), 3.1f, TextAlignmentOptions.Center);
            _rankText.fontStyle = FontStyles.Bold;
            _ageText = UIElements.CreateText(root, "Age", new Vector2(LeftColumnX, -0.1f), new Vector2(11f, 3f), 2f, TextAlignmentOptions.Capline);
            _ageText.color = LeaderboardStyle.Muted;
            _headsetImage = UIElements.CreateDeviceImage(root, "Headset", new Vector2(3.6f, 1.8f));
            _leftControllerImage = UIElements.CreateDeviceImage(root, "LeftController", new Vector2(2.2f, 1.7f));
            _rightControllerImage = UIElements.CreateDeviceImage(root, "RightController", new Vector2(2.2f, 1.7f));

            ImageView cover = UIElements.CreateImage(root, "Cover", new Vector2(TextLeft - 1.4f - CoverSize / 2f, 0f), new Vector2(CoverSize, CoverSize));
            cover.material = materials.RoundedImageMaterial;
            _coverBinding = new RemoteImageBinding(cover, remoteImageService);

            _songText = UIElements.CreateText(root, "Song", Vector2.zero, Vector2.zero, 3.2f, TextAlignmentOptions.CaplineLeft);
            _songText.fontStyle = FontStyles.Bold;
            _songText.overflowMode = TextOverflowModes.Ellipsis;
            _detailText = UIElements.CreateText(root, "Detail", Vector2.zero, Vector2.zero, 2.3f, TextAlignmentOptions.CaplineLeft);
            _detailText.color = LeaderboardStyle.Muted;
            _detailText.overflowMode = TextOverflowModes.Ellipsis;

            _outcomeChip = new StatChip(root, "Outcome", ChipHeight, ChipFontSize, materials, 17f);
            _accuracyChip = new StatChip(root, "Accuracy", ChipHeight, ChipFontSize, materials, 11.6f);
            _ppChip = new StatChip(root, "PP", ChipHeight, ChipFontSize, materials, 13f);

            _replayButton = UIElements.CreateImage(root, "Replay", new Vector2(RightEdge - ReplaySize / 2f, 0f), new Vector2(ReplaySize, ReplaySize));
            materials.ConfigureOutlinedRect(_replayButton);
            _replayButton.raycastTarget = true;
            PointerTarget replayTarget = _replayButton.gameObject.AddComponent<PointerTarget>();
            replayTarget.Clicked = ReplayClicked;
            replayTarget.Hovered = hovered => _replayButton.color = hovered && _replayablePlay != null ? LeaderboardStyle.Primary : _replayButtonDefaultColor;
            _replayHint = BeatSaberUI.DiContainer.InstantiateComponent<HoverHint>(_replayButton.gameObject);
            _replayIcon = UIElements.CreateImage(_replayButton.rectTransform, "Icon", Vector2.zero, new Vector2(2.8f, 2.8f));
            _replayIcon.sprite = replayIcon;
            _replayIcon.preserveAspect = true;
        }

        internal void Bind(PlayerPlay play, PlayReplaySource replaySource) {
            _play = play;
            ResetBackground(Color.clear);
            LeaderboardScore score = play.Score;
            LeaderboardDetails leaderboard = play.Leaderboard;

            _rankText.text = score.Rank > 0 ? "#" + LeaderboardFormatting.Number(score.Rank) : "–";
            _rankText.color = score.PersonalBest ? LeaderboardStyle.Foreground : LeaderboardStyle.Muted;
            _ageText.text = Age(score.CreatedAt);
            ShowDevices(score);
            _coverBinding.Load(leaderboard.CoverImage);

            _songText.text = string.IsNullOrEmpty(leaderboard.SongSubName)
                ? leaderboard.SongName
                : $"{leaderboard.SongName} <size=80%><color={LeaderboardStyle.MutedHex}>{leaderboard.SongSubName}</color></size>";
            BeatmapDifficulty difficulty = leaderboard.BeatmapDifficulty;
            string difficultyLabel = LeaderboardStyle.DifficultyLabel(difficulty, leaderboard.CharacteristicName);
            Color difficultyColor = LeaderboardStyle.Difficulty(difficulty);
            _detailText.text = $"<color=#{ColorUtility.ToHtmlStringRGB(difficultyColor)}>{difficultyLabel}</color>  ·  {leaderboard.SongAuthorName}  ·  {leaderboard.LevelAuthorName}";

            float x = RightEdge - ReplaySize - ChipGap;
            bool hasPP = leaderboard.Status == LeaderboardStatus.Ranked && score.PP > 0;
            _ppChip.SetActive(hasPP);
            if (hasPP) {
                _ppChip.Set(LeaderboardFormatting.PP(score.PP), LeaderboardStyle.PP, LeaderboardStyle.ChipText);
                x = Place(_ppChip, x);
            }

            _accuracyChip.Set(LeaderboardFormatting.Percent(score.Accuracy * 100d), LeaderboardStyle.Accuracy, LeaderboardStyle.ChipText);
            x = Place(_accuracyChip, x);

            bool cleared = score.PlayOutcome == ScoreSaberPlayOutcome.Clear;
            _outcomeChip.SetActive(!cleared);
            if (!cleared) {
                (string verb, Color color) = score.PlayOutcome switch {
                    ScoreSaberPlayOutcome.Fail => ("Failed", LeaderboardStyle.Negative),
                    ScoreSaberPlayOutcome.Quit => ("Quit", Quit),
                    _ => ("Restarted", Restart)
                };
                _outcomeChip.Set($"{verb} at {LeaderboardFormatting.Duration(score.PlayOutcomeTime ?? 0d)}", color);
                x = Place(_outcomeChip, x);
            }

            float textWidth = x - 1f - TextLeft;
            PlaceText(_songText, textWidth, 1.4f);
            PlaceText(_detailText, textWidth, -1.8f);

            bool canReplay = replaySource != PlayReplaySource.None;
            _replayablePlay = canReplay ? play : null;
            _replayButtonDefaultColor = LeaderboardStyle.WithAlpha(LeaderboardStyle.Muted, canReplay ? 0.55f : 0.2f);
            _replayButton.color = _replayButtonDefaultColor;
            _replayIcon.color = canReplay ? LeaderboardStyle.Foreground : LeaderboardStyle.WithAlpha(LeaderboardStyle.Muted, 0.4f);
            _replayHint.text = replaySource switch {
                PlayReplaySource.Server => "Watch replay",
                PlayReplaySource.Local => "Watch replay saved on this PC",
                _ => "No replay saved for this play"
            };
        }

        public override void Clear() {
            base.Clear();
            _play = null;
            _replayablePlay = null;
            ResetBackground(Color.clear);
            _replayButton.color = _replayButtonDefaultColor;
            _coverBinding.Clear();
        }

        public void OnPointerClick(PointerEventData eventData) {
            if (_play == null) {
                return;
            }

            UIElements.PlayClickSound();
            _mapSelected?.Invoke(_play);
        }

        public void OnPointerEnter(PointerEventData eventData) {
            if (_play != null && isActiveAndEnabled && Background != null) {
                Animator.FadeColor(Background, LeaderboardStyle.WithAlpha(LeaderboardStyle.Foreground, 0.14f));
            }
        }

        public void OnPointerExit(PointerEventData eventData) {
            if (_play != null && isActiveAndEnabled && Background != null) {
                Animator.FadeColor(Background, Color.clear, UIAnimator.Standard);
            }
        }

        private void OnDestroy() => _coverBinding.Dispose();

        private void ReplayClicked() {
            if (_replayablePlay == null) {
                return;
            }

            UIElements.PlayClickSound();
            _replaySelected(_replayablePlay);
        }

        private static string Age(DateTime createdAt) {
            TimeSpan age = DateTime.UtcNow - createdAt;
            return age.TotalMinutes < 1 ? "just now"
                : age.TotalHours < 1 ? $"{(int)age.TotalMinutes}m ago"
                : age.TotalDays < 1 ? $"{(int)age.TotalHours}h ago"
                : age.TotalDays < 30 ? $"{(int)age.TotalDays}d ago"
                : age.TotalDays < 365 ? $"{(int)(age.TotalDays / 30)}mo ago"
                : $"{(int)(age.TotalDays / 365)}y ago";
        }

        private void ShowDevices(LeaderboardScore score) {
            _deviceIcons.ShowDevices(_headsetImage, _leftControllerImage, _rightControllerImage, score);
            float width = LeaderboardDeviceIconService.MeasureRow(_headsetImage, _leftControllerImage, _rightControllerImage, DeviceSpacing);
            LeaderboardDeviceIconService.LayOutRow(_headsetImage, _leftControllerImage, _rightControllerImage, LeftColumnX - width / 2f, -2.8f, DeviceSpacing);
        }

        private static void PlaceText(CurvedTextMeshPro text, float width, float y) {
            text.rectTransform.sizeDelta = new Vector2(width, 6f);
            text.rectTransform.anchoredPosition = new Vector2(TextLeft + width / 2f, y);
        }

        private float Place(StatChip chip, float right) {
            chip.SetX(right - chip.Width / 2f);
            return right - chip.Width - ChipGap;
        }
    }
}
