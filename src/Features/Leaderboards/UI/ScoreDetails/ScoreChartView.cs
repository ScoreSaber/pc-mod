using HMUI;
using ScoreSaber.Core.Api.Generated;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using ScoreSaber.Core.Presentation;
using Tweening;
using UnityEngine;

namespace ScoreSaber.Features.Leaderboards.UI.ScoreDetails {
    internal sealed class ScoreChartView {
        private const int MaxPoints = 160;
        private const float PlotLeft = -31.2f;
        private const float PlotRight = 41.0f;
        private const float PlotBottom = -4.6f;
        private const float PlotTop = 7.2f;
        private const int GridLines = 3;

        private readonly LineChartGraphic _graphic;
        private readonly CurvedTextMeshPro[] _valueLabels;
        private readonly CurvedTextMeshPro _startLabel;
        private readonly CurvedTextMeshPro _endLabel;
        private readonly UIAnimator _animator;
        private ScoreStatsResponse _stats;

        internal ScoreChartView(RectTransform stack, UIAnimator animator) {
            _animator = animator;
            RectTransform root = UIElements.CreateFreeRect(stack, "Chart");
            float plotWidth = PlotRight - PlotLeft;
            float plotHeight = PlotTop - PlotBottom;
            var plotCentre = new Vector2((PlotLeft + PlotRight) / 2f, (PlotBottom + PlotTop) / 2f);

            _valueLabels = new CurvedTextMeshPro[GridLines];
            for (int i = 0; i < GridLines; i++) {
                float y = PlotBottom + plotHeight * i / (GridLines - 1);
                _valueLabels[i] = UIElements.CreateNumber(root, "ValueLabel", new Vector2(PlotLeft - 5.1f, y), new Vector2(9.2f, 3f), 2.4f, TextAlignmentOptions.Right);
                _valueLabels[i].color = LeaderboardStyle.Muted;
            }

            _graphic = UIElements.CreateRect(root, "Line", plotCentre, new Vector2(plotWidth, plotHeight)).gameObject.AddComponent<LineChartGraphic>();
            _startLabel = UIElements.CreateNumber(root, "Start", new Vector2(PlotLeft + 4.6f, PlotBottom - 2.3f), new Vector2(9.2f, 2.8f), 2.4f, TextAlignmentOptions.Left);
            _endLabel = UIElements.CreateNumber(root, "End", new Vector2(PlotRight - 4.6f, PlotBottom - 2.3f), new Vector2(9.2f, 2.8f), 2.4f, TextAlignmentOptions.Right);
            _startLabel.color = LeaderboardStyle.Muted;
            _endLabel.color = LeaderboardStyle.Muted;
        }

        internal bool ShowingHands { get; private set; }

        internal void Set(ScoreStatsResponse stats) {
            _stats = stats;
            Render();
        }

        internal void ShowHands(bool hands) {
            if (ShowingHands == hands) {
                return;
            }

            ShowingHands = hands;
            Render();
        }

        private void Render() {
            if (_stats == null) {
                return;
            }

            _startLabel.text = LeaderboardFormatting.Duration(0d);
            _endLabel.text = LeaderboardFormatting.Duration(_stats.EndTime);
            _animator.Tween(_graphic, "reveal", 0f, 1f, 0.75f, value => _graphic.Reveal = value, EaseType.OutCubic);
            if (ShowingHands) {
                ScoreStatsResponseAccuracyTimeline timeline = _stats.AccuracyTimeline;
                Plot(value => value.ToString("0.0", CultureInfo.InvariantCulture), 115d,
                    (timeline.Left.Actual, LeaderboardStyle.LeftHand, false),
                    (timeline.Right.Actual, LeaderboardStyle.RightHand, false));
            } else {
                Plot(value => (value * 100d).ToString("0.0", CultureInfo.InvariantCulture) + "%", 1d,
                    (_stats.ScoreGraph, LeaderboardStyle.Accuracy, true));
            }
        }

        private void Plot(Func<double, string> format, double ceiling, params (List<double> Values, Color Color, bool Filled)[] series) {
            List<double>[] sampled = series.Select(entry => Sample(entry.Values)).ToArray();
            double[] all = sampled.SelectMany(values => values).ToArray();
            if (all.Length == 0) {
                _graphic.SetSeries(Array.Empty<LineChartGraphic.Series>());
                foreach (CurvedTextMeshPro label in _valueLabels) {
                    label.text = string.Empty;
                }

                return;
            }

            double min = all.Min();
            double max = all.Max();
            double padding = Math.Max(Math.Max((max - min) * 0.08d, Math.Abs(max) * 0.002d), 1e-4d);
            min -= padding;
            max = Math.Min(max + padding, ceiling);
            if (max <= min) {
                min = max - padding;
            }

            double range = max - min;
            if (range <= 0d) {
                range = 1d;
            }

            Color gridColor = LeaderboardStyle.WithAlpha(LeaderboardStyle.Muted, 0.22f);
            IEnumerable<LineChartGraphic.Series> gridLines = Enumerable.Range(0, GridLines)
                .Select(i => (float)i / (GridLines - 1))
                .Select(y => new LineChartGraphic.Series(new[] { y, y }, gridColor, false, 0.14f, grid: true));
            _graphic.SetSeries(gridLines.Concat(series.Select((entry, index) => new LineChartGraphic.Series(
                sampled[index].Select(value => (float)((value - min) / range)).ToArray(), entry.Color, entry.Filled))));
            for (int i = 0; i < _valueLabels.Length; i++) {
                _valueLabels[i].text = format(min + range * i / (_valueLabels.Length - 1));
            }
        }

        private static List<double> Sample(List<double> values) {
            if (values.Count <= MaxPoints) {
                return values;
            }

            return Enumerable.Range(0, MaxPoints).Select(i => values[(int)((long)i * (values.Count - 1) / (MaxPoints - 1))]).ToList();
        }
    }
}
