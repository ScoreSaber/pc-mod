using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Animations;
using HMUI;
using ScoreSaber.Core;
using ScoreSaber.Core.Presentation;
using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace ScoreSaber.Features.Leaderboards.UI {
    internal sealed class RemoteImageBinding : IDisposable {
        private readonly ImageView _image;
        private readonly RemoteImageService _remoteImageService;
        private readonly Sprite _fallback;
        private readonly bool _circular;
        private readonly bool _animated;
        private readonly Action<bool> _onLoadedChanged;

        private CancellationTokenSource _cancellation;
        private Sprite _retainedSprite;
        private string _loadedUrl;
        private bool _hasLoaded;

        internal RemoteImageBinding(ImageView image, RemoteImageService remoteImageService, Sprite fallback = null, bool circular = false, bool animated = false, Action<bool> onLoadedChanged = null) {
            _image = image;
            _remoteImageService = remoteImageService;
            _fallback = fallback;
            _circular = circular;
            _animated = animated;
            _onLoadedChanged = onLoadedChanged;
            Clear();
        }

        internal void Load(string url) {
            string normalizedUrl = string.IsNullOrEmpty(url) ? null : url;
            if (_hasLoaded && string.Equals(_loadedUrl, normalizedUrl, StringComparison.Ordinal)) {
                return;
            }

            Clear();
            _loadedUrl = normalizedUrl;
            _hasLoaded = true;
            if (normalizedUrl == null) {
                return;
            }

            _cancellation = new CancellationTokenSource();
            CancellationToken cancellationToken = _cancellation.Token;
            if (_animated && IsAnimated(normalizedUrl)) {
#if BEAT_SABER_1_29_0
                _image.SetImage(normalizedUrl, false, new BeatSaberUI.ScaleOptions(), () => ShowAnimated(cancellationToken));
#else
                LoadAnimated(normalizedUrl, cancellationToken).RunTask();
#endif
                return;
            }

            _remoteImageService.LoadSprite(normalizedUrl, _circular, sprite => {
                if (cancellationToken.IsCancellationRequested) {
                    return;
                }

                if (sprite == null) {
                    _loadedUrl = null;
                    _hasLoaded = false;
                    return;
                }

                _remoteImageService.Retain(sprite);
                _retainedSprite = sprite;
                _image.sprite = sprite;
                _image.gameObject.SetActive(true);
                _onLoadedChanged?.Invoke(true);
            });
        }

        internal void Clear() {
            Dispose();
            if (_animated && _image.TryGetComponent(out AnimationStateUpdater animationStateUpdater)) {
                UnityEngine.Object.DestroyImmediate(animationStateUpdater);
            }

            _image.sprite = _fallback;
            _image.gameObject.SetActive(_fallback != null);
            _onLoadedChanged?.Invoke(false);
        }

        public void Dispose() {
            _cancellation?.Cancel();
            _cancellation?.Dispose();
            _cancellation = null;
            _loadedUrl = null;
            _hasLoaded = false;
            if (_retainedSprite != null) {
                _remoteImageService.Release(_retainedSprite);
                _retainedSprite = null;
            }
        }

#if !BEAT_SABER_1_29_0
        private async Task LoadAnimated(string url, CancellationToken cancellationToken) {
            try {
                await _image.SetImageAsync(url, false);
                ShowAnimated(cancellationToken);
            } catch (Exception exception) {
                if (!cancellationToken.IsCancellationRequested) {
                    _loadedUrl = null;
                    _hasLoaded = false;
                }

                Plugin.Log.Warn($"Remote animated image failed: {url} ({exception.Message})");
            }
        }
#endif

        private void ShowAnimated(CancellationToken cancellationToken) {
            if (!cancellationToken.IsCancellationRequested) {
                _image.gameObject.SetActive(true);
            }
        }

        private static bool IsAnimated(string url) {
            string path = Uri.TryCreate(url, UriKind.Absolute, out Uri uri) ? uri.LocalPath : url;
            return path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".apng", StringComparison.OrdinalIgnoreCase);
        }
    }
}
