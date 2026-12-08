using BeatSaberMarkupLanguage;
using HMUI;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ScoreSaber.Features.Leaderboards.UI.ScoreDetails {
    internal sealed class LineChartGraphic : MaskableGraphic {
        private const float MaxPieceWidth = 1f;
        private const float FillAlpha = 0.16f;

        private readonly CurvedCanvasSettingsHelper _curvedCanvasSettingsHelper = new CurvedCanvasSettingsHelper();
        private readonly List<Series> _series = new List<Series>();
        private float _reveal = 1f;

        internal readonly struct Series {
            internal Series(IReadOnlyList<float> values, Color color, bool filled, float width = 0.32f, bool grid = false) {
                Values = values;
                Color = color;
                Filled = filled;
                Width = width;
                Grid = grid;
            }

            internal IReadOnlyList<float> Values { get; }
            internal Color Color { get; }
            internal bool Filled { get; }
            internal float Width { get; }

            internal bool Grid { get; }
        }

        protected override void Awake() {
            base.Awake();
            material = Utilities.ImageResources.NoGlowMat;
            raycastTarget = false;
        }

        internal float Reveal {
            set {
                float clamped = Mathf.Clamp01(value);
                if (Mathf.Approximately(_reveal, clamped)) {
                    return;
                }

                _reveal = clamped;
                SetVerticesDirty();
            }
        }

        internal void SetSeries(IEnumerable<Series> series) {
            _series.Clear();
            _series.AddRange(series);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vertexHelper) {
            vertexHelper.Clear();
            CurvedCanvasSettings curvedCanvasSettings = _curvedCanvasSettingsHelper.GetCurvedCanvasSettings(canvas);
            var radius = new Vector2(curvedCanvasSettings == null ? 0f : curvedCanvasSettings.radius, 0f);
            Rect rect = rectTransform.rect;

            float revealX = rect.xMin + rect.width * _reveal;
            foreach (Series series in _series) {
                if (series.Values.Count < 2) {
                    continue;
                }

                float limit = series.Grid ? rect.xMax : revealX;

                Vector2 Point(int index) {
                    float raw = series.Values[index];
                    float normalized = !float.IsNaN(raw) && !float.IsInfinity(raw) ? Mathf.Clamp01(raw) : 0f;
                    return new Vector2(
                        rect.xMin + rect.width * index / (series.Values.Count - 1),
                        rect.yMin + rect.height * normalized);
                }

                for (int i = 0; i < series.Values.Count - 1; i++) {
                    Vector2 from = Point(i);
                    Vector2 to = Point(i + 1);
                    int pieces = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(to.x - from.x) / MaxPieceWidth));
                    for (int piece = 0; piece < pieces; piece++) {
                        Vector2 start = Vector2.Lerp(from, to, (float)piece / pieces);
                        Vector2 end = Vector2.Lerp(from, to, (float)(piece + 1) / pieces);
                        if (start.x >= limit) {
                            break;
                        }

                        if (end.x > limit) {
                            end = Vector2.Lerp(start, end, (limit - start.x) / (end.x - start.x));
                        }
                        if (series.Filled) {
                            AddFill(vertexHelper, start, end, rect.yMin, series.Color, radius);
                        }

                        AddLine(vertexHelper, start, end, series.Width, series.Color, radius);
                    }
                }
            }
        }

        private static void AddLine(VertexHelper vertexHelper, Vector2 start, Vector2 end, float width, Color color, Vector2 radius) {
            Vector2 direction = (end - start).normalized;
            Vector2 normal = new Vector2(-direction.y, direction.x) * (width / 2f);
            Vector2 extend = direction * (width / 4f);
            AddQuad(vertexHelper, start - extend - normal, start - extend + normal, end + extend + normal, end + extend - normal, color, color, radius);
        }

        private static void AddFill(VertexHelper vertexHelper, Vector2 start, Vector2 end, float bottom, Color color, Vector2 radius) {
            Color top = color;
            top.a *= FillAlpha;
            Color fade = color;
            fade.a = 0f;
            AddQuad(vertexHelper, new Vector2(start.x, bottom), start, end, new Vector2(end.x, bottom), fade, top, radius);
        }

        private static void AddQuad(VertexHelper vertexHelper, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color lower, Color upper, Vector2 radius) {
            int index = vertexHelper.currentVertCount;
            AddVertex(vertexHelper, a, lower, radius);
            AddVertex(vertexHelper, b, upper, radius);
            AddVertex(vertexHelper, c, upper, radius);
            AddVertex(vertexHelper, d, lower, radius);
            vertexHelper.AddTriangle(index, index + 1, index + 2);
            vertexHelper.AddTriangle(index + 2, index + 3, index);
        }

        private static void AddVertex(VertexHelper vertexHelper, Vector2 position, Color color, Vector2 radius) =>
            vertexHelper.AddVert(position, color, Vector2.zero, Vector2.zero, radius, Vector2.zero, Vector3.zero, Vector4.zero);
    }
}
