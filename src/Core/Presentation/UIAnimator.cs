using System;
using System.Collections.Generic;
using Tweening;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ScoreSaber.Core.Presentation {
    internal sealed class UIAnimator : IDisposable {
        internal const float Quick = 0.16f;
        internal const float Standard = 0.3f;
        internal const float Slow = 0.65f;
        internal const float Step = 0.028f;

        private readonly TimeTweeningManager _tweeningManager;
        private readonly Dictionary<(Object Target, string Channel), Tween> _active = new Dictionary<(Object, string), Tween>();
        private readonly Dictionary<RectTransform, (Vector2 Position, Tween Tween)> _appearRest = new Dictionary<RectTransform, (Vector2, Tween)>();

        public UIAnimator(TimeTweeningManager tweeningManager) {
            _tweeningManager = tweeningManager;
        }

        internal void Tween(Object target, string channel, float from, float to, float duration, Action<float> update, EaseType ease = EaseType.OutCubic, float delay = 0f, Action completed = null, bool startNow = true) =>
            StartTween(target, channel, from, to, duration, update, ease, delay, completed, startNow);

        internal void Kill(Object target, string channel) {
            if (_active.TryGetValue((target, channel), out Tween tween)) {
                _active.Remove((target, channel));
                tween.Kill();
            }
        }

        internal void ResetAppear(RectTransform target) {
            if (target == null) {
                return;
            }

            if (_appearRest.TryGetValue(target, out (Vector2 Position, Tween Tween) entry)) {
                _appearRest.Remove(target);
                Kill(target, "appear");
                target.anchoredPosition = entry.Position;
            }
            if (target.TryGetComponent(out CanvasGroup group)) {
                group.alpha = 1f;
            }
        }

        internal void Fade(Component target, float from, float to, float duration = Standard, float delay = 0f, Action completed = null) {
            if (target == null) {
                return;
            }

            if (target is RectTransform rectTransform) {
                Kill(rectTransform, "appear");
            } else if (target.transform is RectTransform transformRect) {
                Kill(transformRect, "appear");
            }
            Kill(target, "settle");

            CanvasGroup group = Group(target);
            StartTween(target.gameObject, "fade", from, to, duration, value => group.alpha = value, EaseType.OutCubic, delay, completed);
        }

        internal void Appear(RectTransform target, Vector2 offset, float duration = Standard, float delay = 0f) {
            if (target == null) {
                return;
            }

            Vector2 rest = _appearRest.TryGetValue(target, out (Vector2 Position, Tween Tween) entry) ? entry.Position : target.anchoredPosition;
            Kill(target.gameObject, "fade");
            Kill(target, "settle");
            CanvasGroup group = Group(target);
            StartTween(target, "appear", 0f, 1f, duration, value => {
                group.alpha = value;
                target.anchoredPosition = rest + offset * (1f - value);
            }, EaseType.OutQuart, delay, beforeAdd: tween => {
                _appearRest[target] = (rest, tween);
                tween.onCompleted += () => ForgetAppear(target, tween);
                tween.onKilled += () => ForgetAppear(target, tween);
            });
        }

        internal void Settle(Component target, float delay = 0f) {
            if (target == null) {
                return;
            }

            Kill(target.gameObject, "fade");
            if (target is RectTransform rectTransform) {
                Kill(rectTransform, "appear");
            }

            CanvasGroup group = Group(target);
            Transform transform = target.transform;
            StartTween(target, "settle", 0f, 1f, Standard, value => {
                group.alpha = value;
                transform.localScale = Vector3.one * Mathf.LerpUnclamped(0.96f, 1f, value);
            }, EaseType.OutQuart, delay);
        }

        internal void SettleAll(IReadOnlyList<Component> targets, float delay = 0f, float step = Step) {
            for (int i = 0; i < targets.Count; i++) {
                Settle(targets[i], delay + i * step);
            }
        }

        internal void Pop(Transform target, float from = 0.88f, float duration = Standard) {
            if (target == null) {
                return;
            }

            StartTween(target, "pop", from, 1f, duration, value => target.localScale = Vector3.one * value, EaseType.OutBack);
        }

        internal void FadeColor(Graphic target, Color to, float duration = Quick) {
            if (target == null) {
                return;
            }

            Color from = target.color;
            StartTween(target, "color", 0f, 1f, duration, value => target.color = Color.LerpUnclamped(from, to, value));
        }

        internal void Count(Object target, string channel, double from, double to, Action<double> update, float duration = Slow, float delay = 0f) =>
            StartTween(target, channel, 0f, 1f, duration, value => update(from + (to - from) * value), EaseType.OutQuart, delay);

        public void Dispose() {
            var tweens = new List<Tween>(_active.Values);
            _active.Clear();
            _appearRest.Clear();
            foreach (Tween tween in tweens) {
                tween.Kill();
            }
        }

        private void StartTween(Object target, string channel, float from, float to, float duration, Action<float> update, EaseType ease = EaseType.OutCubic, float delay = 0f, Action completed = null, bool startNow = true, Action<Tween> beforeAdd = null) {
            if (target == null) {
                return;
            }

            Kill(target, channel);
            if (startNow) {
                update(from);
            }

            var key = (target, channel);
            var tween = new FloatTween(from, to, value => {
                if (target != null) {
                    update(value);
                }
            }, duration, ease, delay);
            tween.onCompleted += () => {
                Forget(key, tween);
                if (target != null) {
                    completed?.Invoke();
                }
            };
            tween.onKilled += () => Forget(key, tween);
            _active[key] = tween;
            beforeAdd?.Invoke(tween);
            _tweeningManager.AddTween(tween, target);
        }

        private static CanvasGroup Group(Component target) =>
            target.TryGetComponent(out CanvasGroup group) ? group : target.gameObject.AddComponent<CanvasGroup>();

        private void Forget((Object, string) key, Tween tween) {
            if (_active.TryGetValue(key, out Tween active) && active == tween) {
                _active.Remove(key);
            }
        }

        private void ForgetAppear(RectTransform target, Tween tween) {
            if (_appearRest.TryGetValue(target, out (Vector2 Position, Tween Tween) entry) && entry.Tween == tween) {
                _appearRest.Remove(target);
            }
        }
    }
}
