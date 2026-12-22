using HMUI;
using ScoreSaber.Core.Api.Generated;
using ScoreSaber.Core.Presentation;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ScoreSaber.Features.Leaderboards.UI.ScoreDetails {
    internal sealed class ScoreStatsView {
        private const int GridColumns = 4;
        private const int GridRows = 3;
        private const float ChipHeight = 4.2f;
        private const float ChipFontSize = 2.75f;
        private const float ChipGap = 0.8f;
        private const float DefaultChipAreaWidth = 84f;

        private readonly HandAccuracyView _left;
        private readonly HandAccuracyView _right;
        private readonly (ImageView Background, CurvedTextMeshPro Text)[] _cells;
        private readonly ImageView[] _cellBackgrounds;
        private readonly RectTransform _chipArea;
        private readonly StatChip[] _chips;
        private readonly UIAnimator _animator;
        private readonly Tooltip _fcPPTooltip;
        private StatChip _fcAccuracyChip;

        internal ScoreStatsView(RectTransform hands, RectTransform chips, Sprite ring, ScoreSaberUIMaterials materials, UIAnimator animator) {
            _animator = animator;
            RectTransform handsRoot = UIElements.CreateFreeRect(hands, "Hands");
            _left = new HandAccuracyView(handsRoot, "Left hand", -26.2f, LeaderboardStyle.LeftHand, ring, outerSide: -1f, animator);
            _right = new HandAccuracyView(handsRoot, "Right hand", 26.2f, LeaderboardStyle.RightHand, ring, outerSide: 1f, animator);

            const float cellWidth = 6.3f;
            const float cellHeight = 4.1f;
            const float cellGap = 0.45f;
            _cells = new (ImageView, CurvedTextMeshPro)[GridColumns * GridRows];
            _cellBackgrounds = new ImageView[_cells.Length];
            for (int i = 0; i < _cells.Length; i++) {
                int column = i % GridColumns;
                int row = i / GridColumns;
                var position = new Vector2(
                    (column - (GridColumns - 1) / 2f) * (cellWidth + cellGap),
                    -(row - (GridRows - 1) / 2f) * (cellHeight + cellGap));
                ImageView background = UIElements.CreateImage(handsRoot, "Cell", position, new Vector2(cellWidth, cellHeight));
                materials.ConfigureRoundedRect(background, 0.45f);
                UIElements.Skew(background);
                CurvedTextMeshPro text = UIElements.CreateNumber(background.rectTransform, "CellScore", Vector2.zero, new Vector2(cellWidth, cellHeight), 2.55f, TextAlignmentOptions.Center);
                text.fontStyle = FontStyles.Bold | FontStyles.Italic;
                _cells[i] = (background, text);
                _cellBackgrounds[i] = background;
            }

            _chipArea = UIElements.CreateFreeRect(chips, "Chips");
            _chips = Enumerable.Range(0, 8).Select(_ => new StatChip(_chipArea, "Stat", ChipHeight, ChipFontSize)).ToArray();
            _fcPPTooltip = new Tooltip(_chipArea, materials);
        }

        internal float Set(ScoreStatsResponse stats, bool fullCombo) {
            _left.Set(stats.AccLeft, stats.LeftAverageCut, stats.LeftTimeDependence);
            _right.Set(stats.AccRight, stats.RightAverageCut, stats.RightTimeDependence);
            _animator.SettleAll(_cellBackgrounds, 0.12f, 0.022f);
            SetGrid(stats.GridCutDetails.Grid);
            return SetChips(stats, fullCombo);
        }

        internal void SetFCPP(double pp) {
            StatChip chip = _fcAccuracyChip;
            chip?.SetHovered(hovered => {
                if (!hovered) {
                    _fcPPTooltip.Hide();
                    return;
                }

                _fcPPTooltip.Show($"<color=#{ColorUtility.ToHtmlStringRGB(LeaderboardStyle.PP)}>{LeaderboardFormatting.PP(pp)}</color> with an FC");
                _fcPPTooltip.SetPosition(chip.Root.anchoredPosition + new Vector2(0f, ChipHeight + 0.6f));
            });
        }

        private void SetGrid(List<ScoreStatsResponseGridCutDetailsGridItem> grid) {
            double min = double.MaxValue;
            double max = double.MinValue;
            int count = Math.Min(grid.Count, _cells.Length);
            for (int i = 0; i < count; i++) {
                ScoreStatsResponseGridCutDetailsGridItem cell = grid[i];
                if (cell.Count > 0) {
                    if (cell.AvgScore < min) {
                        min = cell.AvgScore;
                    }
                    if (cell.AvgScore > max) {
                        max = cell.AvgScore;
                    }
                }
            }

            double range = max > min ? max - min : 1d;
            for (int i = 0; i < _cells.Length; i++) {
                (ImageView background, CurvedTextMeshPro text) = _cells[i];
                ScoreStatsResponseGridCutDetailsGridItem cell = i < grid.Count ? grid[i] : null;
                if (cell == null || cell.Count == 0) {
                    background.color = LeaderboardStyle.WithAlpha(LeaderboardStyle.Border, 0.25f);
                    text.text = "–";
                    text.color = LeaderboardStyle.WithAlpha(LeaderboardStyle.Muted, 0.5f);
                    continue;
                }

                float weight = (float)((cell.AvgScore - min) / range);
                background.color = new Color((180f - weight * 130f) / 255f, (80f + weight * 120f) / 255f, (80f - weight * 30f) / 255f, 0.85f);
                text.text = cell.AvgScore.ToString("0.0", CultureInfo.InvariantCulture);
                text.color = Color.white;
            }
        }

        private float SetChips(ScoreStatsResponse stats, bool fullCombo) {
            var entries = new List<(string Label, string Value, Color Accent)>();
            void HandPair(string label, double left, double right, Color accent) {
                if (left + right > 0) {
                    entries.Add((label, $"{left.ToString("0", CultureInfo.InvariantCulture)}L / {right.ToString("0", CultureInfo.InvariantCulture)}R", accent));
                }
            }

            HandPair("Misses", stats.LeftMiss, stats.RightMiss, LeaderboardStyle.Negative);
            HandPair("Bad cuts", stats.LeftBadCuts, stats.RightBadCuts, LeaderboardStyle.Negative);
            HandPair("Bombs", stats.LeftBombs, stats.RightBombs, LeaderboardStyle.Negative);
            _fcAccuracyChip = null;
            _fcPPTooltip.Hide();
            if (!fullCombo) {
                _fcAccuracyChip = _chips[entries.Count];
                entries.Add(("FC acc", LeaderboardFormatting.Percent(stats.FcAcc * 100d), LeaderboardStyle.Accuracy));
            }

            if (stats.Max115Streak is double streak) {
                entries.Add(("115 streak", streak.ToString("0", CultureInfo.InvariantCulture), LeaderboardStyle.Border));
            }

            if (stats.JumpDistance > 0) {
                entries.Add(("Jump distance", stats.JumpDistance.ToString("0.##", CultureInfo.InvariantCulture) + "m", LeaderboardStyle.Border));
            }

            entries.Add(("Pauses", stats.PauseCount.ToString("0", CultureInfo.InvariantCulture), LeaderboardStyle.Border));
            if (stats.PauseCount > 0) {
                entries.Add(("Paused", LeaderboardFormatting.Duration(stats.PauseTotalDurationSeconds), LeaderboardStyle.Border));
            }

            int shown = Math.Min(entries.Count, _chips.Length);
            for (int i = 0; i < _chips.Length; i++) {
                bool active = i < shown;
                if (!active) {
                    _animator.Kill(_chips[i].Root, "settle");
                }

                _chips[i].SetActive(active);
                _chips[i].SetHovered(null);
                if (active) {
                    _chips[i].SetLabelled(entries[i].Label, entries[i].Value, entries[i].Accent);
                }
            }

            float height = LayOutChips(shown);
            for (int i = 0; i < shown; i++) {
                _animator.Settle(_chips[i].Root, 0.3f + i * UIAnimator.Step);
            }

            return height;
        }

        private float LayOutChips(int count) {
            if (count == 0) {
                return 0f;
            }

            float width = _chipArea.rect.width;
            if (width <= 0f) {
                width = _chipArea.parent != null && _chipArea.parent.TryGetComponent(out LayoutElement layout) && layout.preferredWidth > 0f
                    ? layout.preferredWidth
                    : DefaultChipAreaWidth;
            }

            var rows = new List<List<StatChip>> { new List<StatChip>() };
            float rowWidth = 0f;
            for (int i = 0; i < count; i++) {
                StatChip chip = _chips[i];
                if (rows[rows.Count - 1].Count > 0 && rowWidth + ChipGap + chip.Width > width) {
                    rows.Add(new List<StatChip>());
                    rowWidth = 0f;
                }

                rowWidth += (rows[rows.Count - 1].Count > 0 ? ChipGap : 0f) + chip.Width;
                rows[rows.Count - 1].Add(chip);
            }

            float top = (rows.Count - 1) * (ChipHeight + ChipGap) / 2f;
            for (int row = 0; row < rows.Count; row++) {
                float total = rows[row].Sum(chip => chip.Width) + ChipGap * (rows[row].Count - 1);
                float x = -total / 2f;
                foreach (StatChip chip in rows[row]) {
                    chip.SetPosition(new Vector2(x + chip.Width / 2f, top - row * (ChipHeight + ChipGap)));
                    x += chip.Width + ChipGap;
                }
            }

            return rows.Count * ChipHeight + (rows.Count - 1) * ChipGap;
        }

        private static string Tabular(string number) {
            var builder = new StringBuilder(number.Length + 32);
            bool inDigits = false;
            for (int i = 0; i < number.Length; i++) {
                char c = number[i];
                bool isDigit = char.IsDigit(c);
                if (isDigit && !inDigits) {
                    builder.Append("<mspace=0.47em>");
                    inDigits = true;
                } else if (!isDigit && inDigits) {
                    builder.Append("</mspace>");
                    inDigits = false;
                }
                builder.Append(c);
            }
            if (inDigits) {
                builder.Append("</mspace>");
            }
            return builder.ToString();
        }

        private sealed class HandAccuracyView {
            private const float RingSize = 14.2f;
            private const float RingY = 3.0f;
            private const float ScoreFontSize = 3.6f;
            private const float PercentFontSize = 3.15f;

            private readonly ImageView _fill;
            private readonly CurvedTextMeshPro _score;
            private readonly CurvedTextMeshPro _outOf;
            private readonly CurvedTextMeshPro[] _cuts;
            private readonly StatChip _timeDependence;
            private readonly UIAnimator _animator;
            private double _currentAccuracy;
            private bool _hovered;

            internal HandAccuracyView(RectTransform parent, string label, float x, Color color, Sprite ring, float outerSide, UIAnimator animator) {
                _animator = animator;
                ImageView track = UIElements.CreateImage(parent, "Track", new Vector2(x, RingY), new Vector2(RingSize, RingSize));
                track.sprite = ring;
                track.color = LeaderboardStyle.WithAlpha(LeaderboardStyle.Muted, 0.16f);
                track.raycastTarget = true;
                PointerTarget hoverTarget = track.gameObject.AddComponent<PointerTarget>();
                hoverTarget.Hovered = SetHovered;

                _fill = UIElements.CreateImage(parent, "Fill", new Vector2(x, RingY), new Vector2(RingSize, RingSize));
                _fill.sprite = ring;
                _fill.color = color;
                _fill.type = Image.Type.Filled;
                _fill.fillMethod = Image.FillMethod.Radial360;
                _fill.fillOrigin = (int)Image.Origin360.Top;
                _fill.fillClockwise = true;

                _score = UIElements.CreateNumber(parent, "Score", new Vector2(x, RingY + 0.8f), new Vector2(RingSize, 4f), ScoreFontSize, TextAlignmentOptions.Center);
                _score.fontStyle = FontStyles.Bold | FontStyles.Italic;
                _outOf = UIElements.CreateText(parent, "OutOf", new Vector2(x, RingY - 2.3f), new Vector2(RingSize, 2.6f), 2.15f, TextAlignmentOptions.Center);
                _outOf.fontStyle = FontStyles.Italic;
                _outOf.text = "/ 115";
                _outOf.color = LeaderboardStyle.Muted;

                float cutsX = x + outerSide * (RingSize / 2f + 4.9f);
                TextAlignmentOptions alignment = outerSide < 0 ? TextAlignmentOptions.Right : TextAlignmentOptions.Left;
                _cuts = new[] { 6.0f, 3.0f, 0f }.Select(y => {
                    CurvedTextMeshPro cut = UIElements.CreateNumber(parent, "Cut", new Vector2(cutsX, RingY + y - 3.0f), new Vector2(8.4f, 3.0f), 2.7f, alignment);
                    cut.fontStyle = FontStyles.Italic;
                    cut.color = LeaderboardStyle.Muted;
                    return cut;
                }).ToArray();

                CurvedTextMeshPro name = UIElements.CreateText(parent, "Hand", new Vector2(x, -5.6f), new Vector2(RingSize + 4f, 2.6f), 2.45f, TextAlignmentOptions.Center);
                name.fontStyle = FontStyles.Italic;
                name.text = label;
                name.color = LeaderboardStyle.Muted;

                _timeDependence = new StatChip(parent, "TimeDependence", 3.6f, 2.5f);
                _timeDependence.SetPosition(new Vector2(x, -8.4f));
            }

            internal void Set(double accuracy, List<double> averageCut, double timeDependence) {
                _hovered = false;
                _currentAccuracy = 0d;
                float fill = 1f - Mathf.Pow(1f - Mathf.Min((float)accuracy / 115f, 1f), 0.8f);
                _animator.Count(_fill, "fill", 0d, accuracy, value => {
                    _currentAccuracy = value;
                    _fill.fillAmount = accuracy > 0d ? fill * (float)(value / accuracy) : 0f;
                    UpdateScoreDisplay();
                }, 0.9f);
                for (int i = 0; i < _cuts.Length; i++) {
                    _cuts[i].text = i < averageCut.Count ? Tabular(averageCut[i].ToString("0.00", CultureInfo.InvariantCulture)) : "–";
                }

                _timeDependence.SetLabelled("TD", timeDependence.ToString("0.000", CultureInfo.InvariantCulture), _fill.color);
            }

            private void SetHovered(bool hovered) {
                if (_hovered == hovered) {
                    return;
                }

                _hovered = hovered;
                UpdateScoreDisplay();
            }

            private void UpdateScoreDisplay() {
                if (_hovered) {
                    _score.fontSize = PercentFontSize;
                    _score.text = LeaderboardFormatting.Percent(_currentAccuracy / 115d * 100d);
                    _outOf.text = "FC acc";
                } else {
                    _score.fontSize = ScoreFontSize;
                    _score.text = _currentAccuracy.ToString("0.00", CultureInfo.InvariantCulture);
                    _outOf.text = "/ 115";
                }
            }
        }
    }
}
