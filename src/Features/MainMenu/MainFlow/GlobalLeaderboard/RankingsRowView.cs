using HMUI;
using ScoreSaber.Core;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Features.Leaderboards.UI;
using ScoreSaber.Features.Players.Domain;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ScoreSaber.Features.MainMenu.MainFlow.GlobalLeaderboard {
    internal sealed class RankingsRowView : RecycledRowView, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler {
        internal const float RowHeight = 6.6f;
        private const float ChipHeight = 4.8f;
        private const float ChipFontSize = 3.1f;

        private static class Columns {
            internal const float RankRight = -48f;
            internal const float AvatarX = -44f;
            internal const float FlagX = -38.4f;
            internal const float NameLeft = -35.4f;
            internal const float NameRight = 2f;
            internal const float PPX = 11.5f;
            internal const float PlaysX = 25.5f;
            internal const float RankedPlaysX = 36.5f;
            internal const float AccuracyX = 51.6f;
        }

        private CanvasGroup _canvasGroup;
        private CurvedTextMeshPro _rankText;
        private CurvedTextMeshPro _nameText;
        private CurvedTextMeshPro _playsText;
        private CurvedTextMeshPro _rankedPlaysText;
        private StatChip _ppChip;
        private StatChip _accuracyChip;
        private RemoteImageBinding _avatarBinding;
        private RemoteImageBinding _flagBinding;
        private Action<PlayerSummary> _selected;
        private PlayerSummary _player;
        private bool _highlighted;

        private Color RestingBackgroundColor => _highlighted ? LeaderboardStyle.WithAlpha(LeaderboardStyle.Primary, 0.1f) : LeaderboardStyle.WithAlpha(LeaderboardStyle.Panel, 0.4f);

        internal static void CreateHeader(RectTransform stack) {
            RectTransform header = UIElements.CreateFreeRect(stack, "ColumnHeader");
            void Label(string text, float x, float width, TextAlignmentOptions alignment) {
                CurvedTextMeshPro label = UIElements.CreateText(header, text, new Vector2(x, 0f), new Vector2(width, 3.5f), 2.4f, alignment);
                label.text = text;
                label.color = LeaderboardStyle.Muted;
            }

            Label("Rank", Columns.RankRight - 6f, 12f, TextAlignmentOptions.Right);
            Label("Player", Columns.AvatarX + 10f, 25f, TextAlignmentOptions.Left);
            Label("PP", Columns.PPX, 16f, TextAlignmentOptions.Center);
            Label("Plays", Columns.PlaysX, 11f, TextAlignmentOptions.Center);
            Label("Ranked", Columns.RankedPlaysX, 11f, TextAlignmentOptions.Center);
            Label("Ranked acc", Columns.AccuracyX, 14f, TextAlignmentOptions.Center);
        }

        internal void Initialize(RemoteImageService remoteImageService, ScoreSaberUIMaterials materials, Action<PlayerSummary> selected, UIAnimator animator) {
            _selected = selected;
            _canvasGroup = gameObject.AddComponent<CanvasGroup>();

            RectTransform root = InitializeContent(animator);
            InitializeHoverBackground(materials);

            _rankText = UIElements.CreateNumber(root, "Rank", new Vector2(Columns.RankRight - 6f, 0f), new Vector2(12f, 5.8f), 3.7f, TextAlignmentOptions.Right);
            _rankText.fontSizeMin = 2.4f;
            _rankText.fontSizeMax = 3.7f;
            _rankText.enableAutoSizing = true;
            _rankText.fontStyle = FontStyles.Bold | FontStyles.Italic;

            _avatarBinding = new RemoteImageBinding(UIElements.CreateAvatar(root, new Vector2(Columns.AvatarX, 0f), 4.8f), remoteImageService, circular: true);
            ImageView flag = UIElements.CreateImage(root, "Flag", new Vector2(Columns.FlagX, 0f), new Vector2(3.4f, 3.4f));
            flag.preserveAspect = true;
            UIElements.Skew(flag);
            _flagBinding = new RemoteImageBinding(flag, remoteImageService);

            float nameWidth = Columns.NameRight - Columns.NameLeft;
            _nameText = UIElements.CreateText(root, "PlayerName", new Vector2(Columns.NameLeft + nameWidth / 2f, 0f), new Vector2(nameWidth, 5.8f), 3.6f, TextAlignmentOptions.Left);
            _nameText.fontStyle = FontStyles.Italic;
            _nameText.overflowMode = TextOverflowModes.Ellipsis;

            _ppChip = new StatChip(root, "PP", ChipHeight, ChipFontSize, 16f);
            _ppChip.SetX(Columns.PPX);
            _playsText = UIElements.CreateNumber(root, "Plays", new Vector2(Columns.PlaysX, 0f), new Vector2(11f, 5f), 3.2f, TextAlignmentOptions.Center);
            _playsText.fontStyle = FontStyles.Italic;
            _playsText.color = LeaderboardStyle.Muted;
            _rankedPlaysText = UIElements.CreateNumber(root, "RankedPlays", new Vector2(Columns.RankedPlaysX, 0f), new Vector2(11f, 5f), 3.2f, TextAlignmentOptions.Center);
            _rankedPlaysText.fontStyle = FontStyles.Italic;
            _accuracyChip = new StatChip(root, "Accuracy", ChipHeight, ChipFontSize, 12.6f);
            _accuracyChip.SetX(Columns.AccuracyX);
        }

        internal void Bind(PlayerSummary player, string rank, bool highlighted) {
            _player = player;
            _highlighted = highlighted;
            ResetBackground(RestingBackgroundColor);
            _canvasGroup.alpha = player.Inactive ? 0.6f : 1f;

            _rankText.text = rank;
            _nameText.text = player.Name;
            _nameText.color = highlighted ? LeaderboardStyle.Primary : LeaderboardStyle.PlayerName(player);
            _avatarBinding.Load(player.Avatar);
            _flagBinding.Load(ScoreSaberEndpoints.Flag(player.Country));

            PlayerStats stats = player.Stats;
            _ppChip.Set(LeaderboardFormatting.PP(stats.TotalPP), LeaderboardStyle.PP);
            _playsText.text = LeaderboardFormatting.Number(stats.TotalPlayedLeaderboards);
            _rankedPlaysText.text = LeaderboardFormatting.Number(stats.TotalPlayedRankedLeaderboards);
            _accuracyChip.Set(LeaderboardFormatting.Percent(stats.AverageAccuracy), LeaderboardStyle.Accuracy);
        }

        public override void Clear() {
            base.Clear();
            _player = null;
            _avatarBinding.Clear();
            _flagBinding.Clear();
        }

        public void OnPointerClick(PointerEventData eventData) {
            if (_player == null) {
                return;
            }

            UIElements.PlayClickSound();
            _selected(_player);
        }

        public void OnPointerEnter(PointerEventData eventData) {
            if (_player != null) {
                Animator.FadeColor(Background, LeaderboardStyle.WithAlpha(_highlighted ? LeaderboardStyle.Primary : LeaderboardStyle.Foreground, 0.16f));
            }
        }

        public void OnPointerExit(PointerEventData eventData) {
            if (_player != null) {
                Animator.FadeColor(Background, RestingBackgroundColor, UIAnimator.Standard);
            }
        }

        private void OnDestroy() {
            _avatarBinding.Dispose();
            _flagBinding.Dispose();
        }
    }
}
