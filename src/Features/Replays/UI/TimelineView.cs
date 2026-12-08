using BeatSaberMarkupLanguage;
using HMUI;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Features.Leaderboards.UI;
using ScoreSaber.Features.Replays.Playback;
using UnityEngine;

namespace ScoreSaber.Features.Replays.UI {
    internal enum TimelineGrab {
        Seek,
        LoopStart,
        LoopEnd
    }

    internal sealed class TimelineView {
        private const int Lanes = 4;
        private static readonly Color Playhead = new Color(0.3f, 0.86f, 0.42f);
        private static readonly Color MissColor = Color.white;
        private static readonly Color BadCutColor = new Color(1f, 0.25f, 0.25f);
        private static readonly Color PauseColor = new Color(0.2f, 0.95f, 0.95f);

        private readonly RectTransform _root;
        private readonly RectTransform _played;
        private readonly RectTransform _playhead;
        private readonly RectTransform _loopRegion;
        private readonly RectTransform _loopStart;
        private readonly RectTransform _loopEnd;
        private readonly RectTransform[] _loopParts;
        private readonly ReplayTimelineData _data;
        private readonly float _handleGrab;
        private readonly UIAnimator _animator;
        private bool _loopShown;
        private float _shownProgress = float.NaN;
        private (float Start, float End)? _shownLoop;

        internal TimelineView(RectTransform host, float height, float line, float radius, ReplayTimelineData data, ReplayUISprites sprites, ScoreSaberUIMaterials materials, UIAnimator animator) {
            _data = data;
            _animator = animator;
            _root = UIElements.CreateFreeRect(host, "Timeline");
            _handleGrab = height * 0.45f;

            ImageView track = Fill(_root, "Track", new Color(0.2f, 0.2f, 0.21f, 0.45f));
            materials.ConfigureRoundedRect(track, radius);
            track.raycastTarget = true;
            ImageView border = Fill(_root, "Border", LeaderboardStyle.Hairline);
            materials.ConfigureOutlinedRect(border, radius);

            _played = Fill(_root, "Played", new Color(1f, 1f, 1f, 0.05f)).rectTransform;
            for (int lane = 1; lane < Lanes; lane++) {
                RectTransform divider = Fill(_root, "Lane", LeaderboardStyle.Hairline).rectTransform;
                divider.anchorMin = new Vector2(0f, (float)lane / Lanes);
                divider.anchorMax = new Vector2(1f, (float)lane / Lanes);
                divider.sizeDelta = new Vector2(-radius, line);
            }

            RectTransform failShade = Fill(_root, "FailShade", new Color(0.6f, 0.08f, 0.1f, 0.28f)).rectTransform;
            RectTransform failLine = Fill(failShade, "FailLine", LeaderboardStyle.Negative).rectTransform;
            failLine.anchorMax = new Vector2(0f, 1f);
            failLine.sizeDelta = new Vector2(line * 2f, 0f);

            _loopRegion = Fill(_root, "Loop", LeaderboardStyle.WithAlpha(LeaderboardStyle.Primary, 0.14f)).rectTransform;
            _loopStart = Handle("LoopStart", height, line);
            _loopEnd = Handle("LoopEnd", height, line);
            _loopParts = new[] { _loopRegion, _loopStart, _loopEnd };
            foreach (RectTransform part in _loopParts) {
                part.gameObject.SetActive(false);
            }

            RectTransform markerLayer = UIElements.CreateFreeRect(_root, "Markers");
            float markerSize = height / Lanes * 0.9f;
            foreach (TimelineMarker marker in data.Markers) {
                ImageView dot = UIElements.CreateImage(markerLayer, "Marker", Vector2.zero, Vector2.one * markerSize);
                dot.sprite = Utilities.ImageResources.WhitePixel;
                materials.ConfigureRoundedRect(dot, ScoreSaberUIMaterials.CapsuleRadius(markerSize));
                dot.color = new Color(0.16f, 0.16f, 0.17f, 0.95f);
                float y = marker.Lane == 0 ? 0.5f : 1f - (Mathf.Clamp(marker.Lane, 1, Lanes) - 0.5f) / Lanes;
                dot.rectTransform.anchorMin = dot.rectTransform.anchorMax = new Vector2(Progress(marker.Time), y);
                dot.rectTransform.anchoredPosition = Vector2.zero;

                ImageView glyph = UIElements.CreateImage(dot.rectTransform, "Glyph", Vector2.zero, Vector2.one * markerSize * 0.72f);
                (glyph.sprite, glyph.color) = marker.Kind switch {
                    TimelineMarkerKind.Miss => (sprites.Miss, MissColor),
                    TimelineMarkerKind.BadCut => (sprites.BadCut, BadCutColor),
                    _ => (sprites.PauseMarker, PauseColor)
                };
                glyph.preserveAspect = true;
            }

            _playhead = Fill(_root, "Playhead", Playhead).rectTransform;
            _playhead.sizeDelta = new Vector2(line * 2f, 0f);

            bool failed = data.FailTime > 0f;
            failShade.gameObject.SetActive(failed);
            if (failed) {
                failShade.anchorMin = new Vector2(Progress(data.FailTime), 0f);
            }
        }

        internal RectTransform Root => _root;

        internal void SetTime(float time) {
            float progress = Progress(time);
            if (progress == _shownProgress) {
                return;
            }

            _shownProgress = progress;
            _played.anchorMax = new Vector2(progress, 1f);
            _playhead.anchorMin = new Vector2(progress, 0f);
            _playhead.anchorMax = new Vector2(progress, 1f);
        }

        internal void SetLoop(ReplayLoop loop) {
            bool active = loop.Active;
            if (active != _loopShown) {
                foreach (RectTransform part in _loopParts) {
                    part.gameObject.SetActive(active);
                    if (active) {
                        _animator.Fade(part, 0f, 1f, UIAnimator.Standard, part == _loopRegion ? 0f : 0.08f);
                    }
                }

                _loopShown = active;
            }

            if (!active || _shownLoop == (loop.Start, loop.End)) {
                return;
            }

            _shownLoop = (loop.Start, loop.End);
            float start = Progress(loop.Start);
            float end = Progress(loop.End);
            _loopRegion.anchorMin = new Vector2(start, 0f);
            _loopRegion.anchorMax = new Vector2(end, 1f);
            _loopStart.anchorMin = _loopStart.anchorMax = new Vector2(start, 0.5f);
            _loopEnd.anchorMin = _loopEnd.anchorMax = new Vector2(end, 0.5f);
        }

        internal float TimeAt(Vector2 local) {
            Rect rect = _root.rect;
            return Mathf.InverseLerp(rect.xMin, rect.xMax, local.x) * _data.Duration;
        }

        internal bool Contains(Vector2 local) => _root.rect.Contains(local);

        internal TimelineGrab GrabAt(Vector2 local, ReplayLoop loop) {
            if (!loop.Active) {
                return TimelineGrab.Seek;
            }

            float startX = XAt(loop.Start);
            float endX = XAt(loop.End);
            float toStart = Mathf.Abs(local.x - startX);
            float toEnd = Mathf.Abs(local.x - endX);
            if (Mathf.Min(toStart, toEnd) > _handleGrab) {
                return TimelineGrab.Seek;
            }

            return toStart <= toEnd ? TimelineGrab.LoopStart : TimelineGrab.LoopEnd;
        }

        private static ImageView Fill(RectTransform parent, string name, Color color) {
            ImageView image = UIElements.CreateImage(parent, name, Vector2.zero, Vector2.zero);
            image.sprite = Utilities.ImageResources.WhitePixel;
            image.color = color;
            RectTransform rect = image.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            return image;
        }

        private RectTransform Handle(string name, float height, float line) {
            RectTransform handle = UIElements.CreateRect(_root, name, Vector2.zero, new Vector2(line * 3f, height * 1.12f));
            ImageView bar = Fill(handle, "Bar", LeaderboardStyle.Primary);
            bar.raycastTarget = false;
            return handle;
        }

        private float Progress(float time) => _data.Duration <= 0f ? 0f : Mathf.Clamp01(time / _data.Duration);

        private float XAt(float time) {
            Rect rect = _root.rect;
            return Mathf.Lerp(rect.xMin, rect.xMax, Progress(time));
        }
    }

    internal sealed class TimelineScrub {
        private readonly TimelineView _view;
        private readonly ReplayTimeSyncController _timeSync;
        private readonly ReplayTimelineData _data;
        private readonly ReplayLoop _loop;
        private TimelineGrab? _grab;

        internal TimelineScrub(TimelineView view, ReplayTimeSyncController timeSync, ReplayTimelineData data, ReplayLoop loop) {
            _view = view;
            _timeSync = timeSync;
            _data = data;
            _loop = loop;
        }

        internal bool Dragging => _grab.HasValue;

        internal void Press(Vector2 local) {
            _grab = _view.GrabAt(local, _loop);
            Drag(local);
        }

        internal void Drag(Vector2 local) {
            if (!_grab.HasValue) {
                return;
            }

            float time = Mathf.Min(_view.TimeAt(local), _data.Limit);
            switch (_grab.Value) {
                case TimelineGrab.LoopStart:
                    _loop.SetStart(time);
                    break;
                case TimelineGrab.LoopEnd:
                    _loop.SetEnd(time);
                    break;
                default:
                    _timeSync.OverrideTime(time);
                    break;
            }
        }

        internal void Release() => _grab = null;
    }
}
