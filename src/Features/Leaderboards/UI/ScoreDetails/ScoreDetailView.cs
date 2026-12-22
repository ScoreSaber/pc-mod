using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using HMUI;
using ScoreSaber.Core;
using ScoreSaber.Core.Api;
using ScoreSaber.Core.Api.Generated;
using ScoreSaber.Core.Gameplay;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Core.Presentation.BSML;
using ScoreSaber.Features.Leaderboards.Domain;
using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace ScoreSaber.Features.Leaderboards.UI.ScoreDetails {
    internal sealed class ScoreDetailView : IDisposable {
        private const float ModalWidth = 88f;
        private const float ChromeHeight = 19.1f;
        private const float EmptyStatsHeight = 7f;
        private const float LoadingStatsHeight = 14f;
        private const float HandsHeight = 20.2f;
        private const float ChartTabsHeight = 5f;
        private const float ChartHeight = 16.4f;
        private const float StatsSpacing = 0.8f;
        private const float NameMaxWidth = 37f;
        private const float NameHeight = 5f;
        private const float ChipHeight = 4.8f;
        private const float ChipFontSize = 3.05f;
        private static readonly string[] NoPPMods = { "NF", "NO", "NB", "NA", "SS" };
        private const string Resource = "ScoreSaber.Features.Leaderboards.UI.ScoreDetails.ScoreDetailModal.bsml";

        [UIComponent("modal")]
        internal ModalView detailModalRoot = null;
        [UIComponent("modal-body")]
        private readonly RectTransform _modalBody = null;
        [UIComponent("avatar-image")]
        private readonly ImageView _avatarImage = null;
        [UIComponent("flag-image")]
        private readonly ImageView _flagImage = null;
        [UIComponent("prefix-image")]
        private readonly ImageView _prefixImage = null;
        [UIComponent("name-text")]
        private readonly ClickableText _nameText = null;
        [UIComponent("subtitle-text")]
        private readonly CurvedTextMeshPro _subtitleText = null;
        [UIComponent("headset-image")]
        private readonly ImageView _headsetImage = null;
        [UIComponent("left-controller-image")]
        private readonly ImageView _leftControllerImage = null;
        [UIComponent("right-controller-image")]
        private readonly ImageView _rightControllerImage = null;
        [UIComponent("watch-replay-button")]
        private readonly ScoreSaberButton _replayButton = null;
        [UIComponent("chip-row")]
        private readonly RectTransform _chipRow = null;
        [UIComponent("stats-stack")]
        private readonly RectTransform _statsStack = null;
        [UIComponent("stats-content")]
        private readonly RectTransform _statsContent = null;
        [UIComponent("stats-loading")]
        private readonly RectTransform _statsLoading = null;
        [UIComponent("stats-message")]
        private readonly RectTransform _statsMessage = null;
        [UIComponent("stats-message-text")]
        private readonly CurvedTextMeshPro _statsMessageText = null;
        [UIComponent("hands")]
        private readonly RectTransform _hands = null;
        [UIComponent("stat-chips")]
        private readonly RectTransform _statChips = null;
        [UIComponent("chart")]
        private readonly RectTransform _chart = null;
        [UIComponent("chart-tabs")]
        private readonly TextSegmentedControl _chartTabs = null;

        private readonly RemoteImageService _remoteImageService;
        private readonly ScoreSaberUIMaterials _materials;
        private readonly LeaderboardDeviceIconService _deviceIcons;
        private readonly IScoreSaberApiClient _apiClient;
        private readonly UIAnimator _animator;
        private RemoteImageBinding _avatarBinding;
        private RemoteImageBinding _flagBinding;
        private StatChip _accuracyChip;
        private StatChip _ppChip;
        private StatChip _comboChip;
        private StatChip _scoreChip;
        private StatChip _maxComboChip;
        private StatChip _modifiersChip;
        private ScoreStatsView _statsView;
        private ScoreChartView _chartView;
        private Sprite _ring;
        private CancellationTokenSource _statsCancellation;
        private LeaderboardScore _score;
        private Action _watchReplay;
        private string _crownImage;
        private int _crownGeneration;
        private bool _replayDownloading;
        private bool _allowReplayWatching = true;

        internal event Action<string> showProfile;

        internal ScoreDetailView(RemoteImageService remoteImageService, ScoreSaberUIMaterials materials, LeaderboardDeviceIconService deviceIcons, IScoreSaberApiClient apiClient, UIAnimator animator) {
            _animator = animator;
            _remoteImageService = remoteImageService;
            _materials = materials;
            _deviceIcons = deviceIcons;
            _apiClient = apiClient;
        }

        internal void Attach(Transform parent) {
            if (detailModalRoot == null) {
                BSMLHotReload.ParseResource(Assembly.GetExecutingAssembly(), Resource, parent.gameObject, this, "ScoreDetailModal.bsml");
            }
        }

        [UIAction("#post-parse")]
        private void Parsed() {
            _avatarBinding = new RemoteImageBinding(_avatarImage, _remoteImageService, circular: true);
            _flagBinding = new RemoteImageBinding(_flagImage, _remoteImageService);

            _accuracyChip = new StatChip(_chipRow, "Accuracy", ChipHeight, ChipFontSize);
            _ppChip = new StatChip(_chipRow, "PP", ChipHeight, ChipFontSize);
            _comboChip = new StatChip(_chipRow, "Combo", ChipHeight, ChipFontSize);
            _scoreChip = new StatChip(_chipRow, "Score", ChipHeight, ChipFontSize);
            _maxComboChip = new StatChip(_chipRow, "MaxCombo", ChipHeight, ChipFontSize);
            _modifiersChip = new StatChip(_chipRow, "Modifiers", ChipHeight, ChipFontSize);

            _ring = SpriteFactory.Create(EmbeddedResources.Read(Assembly.GetExecutingAssembly(), "ScoreSaber.Resources.icons.ring.png"));
            _statsView = new ScoreStatsView(_hands, _statChips, _ring, _materials, _animator);
            _chartView = new ScoreChartView(_chart, _materials, _animator);
            SegmentedTabs.Configure(_chartTabs, new[] { "Accuracy", "Per hand" }, 2.85f, width: 36f, height: 4.8f);
            ApplyChartTab();
        }

        internal void Show() => UIElements.ShowModal(detailModalRoot);

        internal void Hide(bool animated = true) {
            CancelStats();
            if (detailModalRoot != null) {
                detailModalRoot.Hide(animated);
            }
        }

        internal void SetScoreInfo(LeaderboardScore score, LeaderboardDetails leaderboard, double accuracy, Action watchReplay, bool replayDownloading, Func<CancellationToken, Task<ScoreStatsResponse>> statsLoader = null) {
            _score = score;
            _watchReplay = watchReplay;
            _replayDownloading = replayDownloading;
            bool legacy = score.MaxCombo == 0 && score.MissedNotes == 0 && score.BadCuts == 0;

            _avatarBinding.Load(score.Player.Avatar);
            _flagBinding.Load(ScoreSaberEndpoints.Flag(score.Player.Country));
            ApplyCrown(score.Player.Id);
            _nameText.text = score.Player.Name;
            float preferred = _nameText.GetPreferredValues(score.Player.Name).x;
            UIElements.FixTextSize(_nameText, preferred > 0f ? Mathf.Min(preferred + 0.4f, NameMaxWidth) : NameMaxWidth, NameHeight);
            _nameText.DefaultColor = LeaderboardStyle.PlayerName(score.Player);
            string rankLabel = score.Rank > 0 ? $"#{LeaderboardFormatting.Number(score.Rank)}  ·  " : string.Empty;
            string outcomeLabel = FormatOutcomeSubtitle(score);
            _subtitleText.text = $"{rankLabel}{outcomeLabel}{ScoreAgeFormatter.FormatAgo(score.CreatedAt)}";

            _deviceIcons.ShowDevices(_headsetImage, _leftControllerImage, _rightControllerImage, score);

            _accuracyChip.Set(LeaderboardFormatting.Percent(accuracy), LeaderboardStyle.Accuracy);

            bool ranked = leaderboard.Status == LeaderboardStatus.Ranked;
            bool hasPP = ranked && score.PP > 0;
            _ppChip.SetActive(hasPP);
            if (hasPP) {
                _ppChip.Set(LeaderboardFormatting.PP(score.PP), LeaderboardStyle.PP);
            }

            _comboChip.SetActive(!legacy);
            if (!legacy) {
                int mistakes = score.MissedNotes + score.BadCuts;
                bool showFc = score.FullCombo && score.PlayOutcome == ScoreSaberPlayOutcome.Clear;
                _comboChip.Set(
                    showFc ? "Full combo" : (mistakes == 0 ? "No misses" : LeaderboardFormatting.Number(mistakes) + (mistakes == 1 ? " miss" : " misses")),
                    showFc || mistakes == 0 ? LeaderboardStyle.PositiveText : LeaderboardStyle.Negative);
            }

            _scoreChip.SetLabelled("Score", LeaderboardFormatting.Number(score.ModifiedScore), LeaderboardStyle.Border);

            _maxComboChip.SetActive(!legacy);
            if (!legacy) {
                _maxComboChip.SetLabelled("Max combo", LeaderboardFormatting.Number(score.MaxCombo), LeaderboardStyle.Border);
            }

            bool hasMods = score.Mods.Count > 0;
            _modifiersChip.SetActive(hasMods);
            if (hasMods) {
                _modifiersChip.SetLabelled("Mods", string.Join(", ", score.Mods), LeaderboardStyle.Primary);
            }

            UpdateReplayButton();
            LoadStats(score, ranked ? leaderboard : null, statsLoader).RunTask();
        }

        private static string FormatOutcomeSubtitle(LeaderboardScore score) {
            if (score.PlayOutcome == ScoreSaberPlayOutcome.Clear) {
                return string.Empty;
            }

            string verb = score.PlayOutcome switch {
                ScoreSaberPlayOutcome.Fail => "Failed",
                ScoreSaberPlayOutcome.Quit => "Quit",
                _ => "Restarted"
            };
            return $"{verb} at {LeaderboardFormatting.Duration(score.PlayOutcomeTime ?? 0d)}  ·  ";
        }

        internal void AllowReplayWatching(bool value) {
            _allowReplayWatching = value;
            UpdateReplayButton();
        }

        internal void SetReplayDownloading(bool downloading) {
            _replayDownloading = downloading;
            UpdateReplayButton();
        }

        private void ApplyCrown(string playerId) {
            Tuple<string, string> crown = PlayerPresentation.GetCrownDetails(playerId);
            string crownImage = crown.Item1;
            bool hasCrown = !string.IsNullOrEmpty(crownImage);
            _prefixImage.gameObject.SetActive(hasCrown);
            _prefixImage.GetComponent<HoverHint>().text = crown.Item2;
            if (!hasCrown) {
                _crownGeneration++;
                _crownImage = null;
                return;
            }

            if (crownImage == _crownImage) {
                return;
            }

            _crownImage = crownImage;
            int generation = ++_crownGeneration;
            LoadCrownAsync(crownImage, generation).RunTask();
        }

        private async Task LoadCrownAsync(string crownImage, int generation) {
            try {
                await _prefixImage.SetImageAsync(crownImage);
            } catch (Exception ex) {
                Plugin.Log.Warn($"Failed to load crown image '{crownImage}': {ex.Message}");
                if (generation == _crownGeneration) {
                    _crownImage = null;
                }

                return;
            }

            if (generation != _crownGeneration && _prefixImage != null) {
                if (!string.IsNullOrEmpty(_crownImage)) {
                    string current = _crownImage;
                    int currentGeneration = ++_crownGeneration;
                    await LoadCrownAsync(current, currentGeneration);
                } else {
                    _prefixImage.sprite = null;
                }
            }
        }

        private void UpdateReplayButton() {
            if (_replayButton == null) {
                return;
            }

            bool enabled = CanWatchReplay;
            Color content = enabled ? LeaderboardStyle.Foreground : LeaderboardStyle.WithAlpha(LeaderboardStyle.Muted, 0.45f);
            _replayButton.Background.raycastTarget = enabled;
            _replayButton.Background.DefaultColor = LeaderboardStyle.WithAlpha(LeaderboardStyle.Muted, enabled ? 0.55f : 0.2f);
            _replayButton.Icon.color = content;
            _replayButton.Label.color = content;
            _replayButton.Label.text = _replayDownloading ? "Loading" : "Replay";
        }

        private bool CanWatchReplay => _score != null && _watchReplay != null && _allowReplayWatching && !_replayDownloading;

        private async Task LoadStats(LeaderboardScore score, LeaderboardDetails rankedLeaderboard, Func<CancellationToken, Task<ScoreStatsResponse>> statsLoader) {
            CancelStats();
            _statsCancellation = new CancellationTokenSource();
            CancellationToken cancellationToken = _statsCancellation.Token;
            if (statsLoader == null && (!score.HasReplay || score.Id <= 0)) {
                ShowStatsMessage("This score has no replay, so there are no detailed stats");
                return;
            }

            ShowStatsPane(StatsPane.Loading);
            ApplyStatsHeight(LoadingStatsHeight);
            bool cleared = score.PlayOutcome == ScoreSaberPlayOutcome.Clear;
            bool fullCombo = score.FullCombo && cleared;
            bool showFCPP = rankedLeaderboard != null && cleared && !fullCombo && !score.Mods.Intersect(NoPPMods).Any();
            Task<PPCurve> curveTask = showFCPP ? LoadPPCurve(rankedLeaderboard, cancellationToken) : Task.FromResult<PPCurve>(null);
            try {
                ScoreStatsResponse stats = statsLoader != null
                    ? await statsLoader(cancellationToken)
                    : await _apiClient.GetScoreStats(score.Id, cancellationToken);
                if (cancellationToken.IsCancellationRequested) {
                    return;
                }

                if (stats == null) {
                    ShowStatsMessage("This score has no replay, so there are no detailed stats");
                    return;
                }

                ShowStatsPane(StatsPane.Content);
                float chipsHeight = _statsView.Set(stats, fullCombo);
                bool hasChips = chipsHeight > 0f;
                _statChips.gameObject.SetActive(hasChips);
                if (hasChips) {
                    SetPreferredHeight(_statChips, chipsHeight);
                }

                float contentHeight = HandsHeight + ChartTabsHeight + ChartHeight + (hasChips ? chipsHeight + StatsSpacing * 3f : StatsSpacing * 2f);
                ApplyStatsHeight(contentHeight);
                _chartView.Set(stats);
                _animator.Settle(_statsContent);
                PPCurve curve = await curveTask;
                if (curve != null && !cancellationToken.IsCancellationRequested) {
                    _statsView.SetFCPP(curve.PP(stats.FcAcc));
                }
            } catch (Exception) when (cancellationToken.IsCancellationRequested) {
            } catch (OperationCanceledException) {
            } catch (Exception ex) {
                if (!cancellationToken.IsCancellationRequested) {
                    Plugin.Log.Warn($"Failed to load score stats for {score.Id}: {ex.Message}");
                    ShowStatsMessage("Couldn't load the detailed stats");
                }
            }
        }

        private async Task<PPCurve> LoadPPCurve(LeaderboardDetails leaderboard, CancellationToken cancellationToken) {
            try {
                return await _apiClient.GetPPCurve(leaderboard, cancellationToken);
            } catch (Exception ex) {
                if (!cancellationToken.IsCancellationRequested) {
                    Plugin.Log.Warn($"Failed to load the PP curve for {leaderboard.Id}: {ex.Message}");
                }

                return null;
            }
        }

        private void CancelStats() {
            _statsCancellation?.Cancel();
            _statsCancellation?.Dispose();
            _statsCancellation = null;
        }

        private void ShowStatsMessage(string message) {
            ShowStatsPane(StatsPane.Message);
            _statsMessageText.text = message;
            ApplyStatsHeight(EmptyStatsHeight);
            _animator.Settle(_statsMessage);
        }

        private void ShowStatsPane(StatsPane pane) {
            _statsLoading.gameObject.SetActive(pane == StatsPane.Loading);
            _statsContent.gameObject.SetActive(pane == StatsPane.Content);
            _statsMessage.gameObject.SetActive(pane == StatsPane.Message);
        }

        private void ApplyStatsHeight(float statsHeight) {
            SetPreferredHeight(_statsStack, statsHeight);
            SetPreferredHeight(_statsContent, statsHeight);
            SetPreferredHeight(_statsLoading, statsHeight);
            SetPreferredHeight(_statsMessage, statsHeight);

            float modalHeight = ChromeHeight + statsHeight;
            SetPreferredHeight(_modalBody, modalHeight);

            if (detailModalRoot != null) {
                var modalRect = (RectTransform)detailModalRoot.transform;
                modalRect.sizeDelta = new Vector2(ModalWidth, modalHeight);
                LayoutRebuilder.ForceRebuildLayoutImmediate(modalRect);
            }
        }

        private static void SetPreferredHeight(RectTransform target, float height) {
            if (target == null) {
                return;
            }

            LayoutElement layout = target.TryGetComponent(out LayoutElement existing) ? existing : target.gameObject.AddComponent<LayoutElement>();
            layout.preferredHeight = height;
        }

        [UIAction("show-profile-click")]
        private void ShowProfileClicked() {
            if (_score != null) {
                showProfile?.Invoke(_score.Player.Id);
            }
        }

        [UIAction("replay-click")]
        private void ReplayClicked() {
            if (!CanWatchReplay) {
                return;
            }

            _replayDownloading = true;
            UpdateReplayButton();
            _watchReplay();
        }

        [UIAction("chart-tab-selected")]
        private void ChartTabSelected(SegmentedControl _, int index) {
            if (index == 1) {
                HandsTabClicked();
            } else {
                AccuracyTabClicked();
            }
        }

        private void AccuracyTabClicked() {
            _chartView.ShowHands(false);
            ApplyChartTab();
        }

        private void HandsTabClicked() {
            _chartView.ShowHands(true);
            ApplyChartTab();
        }

        private void ApplyChartTab() {
            if (_chartTabs != null && _chartTabs.cells.Count >= 2) {
                _chartTabs.SelectCellWithNumber(_chartView.ShowingHands ? 1 : 0);
            }
        }

        public void Dispose() {
            _crownGeneration++;
            _crownImage = null;
            CancelStats();
            _avatarBinding?.Dispose();
            _flagBinding?.Dispose();
            SpriteFactory.Destroy(_ring);
            _ring = null;
        }

        private enum StatsPane {
            Loading,
            Content,
            Message
        }
    }
}
