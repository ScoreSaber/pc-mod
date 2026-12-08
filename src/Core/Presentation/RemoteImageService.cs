using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using Zenject;

namespace ScoreSaber.Core.Presentation {

    internal class RemoteImageService : IDisposable {
        private const int MaxSpriteCacheSize = 150;
        private const int RequestTimeoutSeconds = 15;

        private readonly Dictionary<string, Sprite> _cachedSprites = new Dictionary<string, Sprite>();
        private readonly LinkedList<string> _lruOrder = new LinkedList<string>();
        private readonly Dictionary<string, LinkedListNode<string>> _lruNodes = new Dictionary<string, LinkedListNode<string>>();
        private readonly Dictionary<string, List<Action<Sprite>>> _pendingLoads = new Dictionary<string, List<Action<Sprite>>>();
        private readonly Dictionary<Sprite, int> _retainCounts = new Dictionary<Sprite, int>();
        private ICoroutineStarter _coroutineStarter;

        [Inject]
        public void Init(ICoroutineStarter coroutineStarter) {
            _coroutineStarter = coroutineStarter;
        }

        internal void LoadSprite(string url, bool circular, Action<Sprite> onLoaded) {
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out _)) {
                InvokeCallback(onLoaded, null);
                return;
            }

            string cacheKey = circular ? "circle:" + url : url;
            if (_cachedSprites.TryGetValue(cacheKey, out Sprite sprite)) {
                if (sprite != null && sprite.texture != null) {
                    TouchCacheKey(cacheKey);
                    InvokeCallback(onLoaded, sprite);
                    return;
                }

                RemoveCacheEntry(cacheKey);
                if (sprite != null) {
                    _retainCounts.Remove(sprite);
                    SpriteFactory.Destroy(sprite);
                }
            }

            if (_pendingLoads.TryGetValue(cacheKey, out List<Action<Sprite>> pending)) {
                pending.Add(onLoaded);
                return;
            }

            _pendingLoads.Add(cacheKey, new List<Action<Sprite>> { onLoaded });
            _coroutineStarter.StartCoroutine(GetSprite(url, cacheKey, circular));
        }

        internal void Retain(Sprite sprite) {
            if (sprite == null) {
                return;
            }

            _retainCounts.TryGetValue(sprite, out int count);
            _retainCounts[sprite] = count + 1;
        }

        internal void Release(Sprite sprite) {
            if (sprite == null || !_retainCounts.TryGetValue(sprite, out int count)) {
                return;
            }

            if (count > 1) {
                _retainCounts[sprite] = count - 1;
                return;
            }

            _retainCounts.Remove(sprite);
            if (_cachedSprites.Count > MaxSpriteCacheSize) {
                EvictUnusedSprites();
            }
        }

        private IEnumerator GetSprite(string url, string cacheKey, bool circular) {
            try {
                using (var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET)) {
                    var handler = new DownloadHandlerTexture(readable: circular);
                    request.downloadHandler = handler;
                    request.disposeDownloadHandlerOnDispose = true;
                    request.timeout = RequestTimeoutSeconds;
                    yield return request.SendWebRequest();

                    if (!_pendingLoads.TryGetValue(cacheKey, out List<Action<Sprite>> callbacks)) {
                        yield break;
                    }

                    _pendingLoads.Remove(cacheKey);
                    Sprite sprite = CreateSprite(url, request, handler, circular);
                    if (sprite == null) {
                        yield break;
                    }

                    AddCacheEntry(cacheKey, sprite);
                    foreach (Action<Sprite> callback in callbacks) {
                        InvokeCallback(callback, sprite);
                    }

                    EvictUnusedSprites();
                }
            } finally {
                _pendingLoads.Remove(cacheKey);
            }
        }

        private static Sprite CreateSprite(string url, UnityWebRequest request, DownloadHandlerTexture handler, bool circular) {
            if (request.IsProtocolError() || request.IsConnectionError() || !string.IsNullOrEmpty(request.error)) {
                Plugin.Log.Warn($"Remote image failed: {url} ({request.error})");
                return null;
            }

            Texture2D texture = handler.texture;
            if (texture == null) {
                Plugin.Log.Warn($"Remote image failed: {url} (response was not a supported image)");
                return null;
            }

            if (circular) {
                Texture2D circularTexture = CreateCircularTexture(texture);
                UnityEngine.Object.Destroy(texture);
                texture = circularTexture;
            } else {
                texture.hideFlags = HideFlags.HideAndDontSave;
            }

            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        private static Texture2D CreateCircularTexture(Texture2D source) {
            int size = Math.Min(source.width, source.height);
            int xOffset = (source.width - size) / 2;
            int yOffset = (source.height - size) / 2;
            Color32[] sourcePixels = source.GetPixels32();
            var pixels = new Color32[size * size];
            float centre = (size - 1f) * 0.5f;
            float radius = size * 0.5f - 1.5f;
            const float edgeSoftness = 1.5f;
            for (int y = 0; y < size; y++) {
                int sourceRow = (y + yOffset) * source.width + xOffset;
                int destinationRow = y * size;
                for (int x = 0; x < size; x++) {
                    Color32 pixel = sourcePixels[sourceRow + x];
                    float xDistance = x - centre;
                    float yDistance = y - centre;
                    float distance = Mathf.Sqrt(xDistance * xDistance + yDistance * yDistance);
                    float coverage = Mathf.Clamp01((radius - distance) / edgeSoftness + 0.5f);
                    pixel.a = (byte)Mathf.RoundToInt(pixel.a * coverage);
                    pixels[destinationRow + x] = pixel;
                }
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, false) {
                name = source.name + "Circle",
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private void AddCacheEntry(string cacheKey, Sprite sprite) {
            if (_cachedSprites.TryGetValue(cacheKey, out Sprite existing)) {
                RemoveCacheEntry(cacheKey);
                SpriteFactory.Destroy(existing);
            }

            _cachedSprites.Add(cacheKey, sprite);
            _lruNodes[cacheKey] = _lruOrder.AddLast(cacheKey);
        }

        private void TouchCacheKey(string cacheKey) {
            if (_lruNodes.TryGetValue(cacheKey, out LinkedListNode<string> node)) {
                _lruOrder.Remove(node);
                _lruOrder.AddLast(node);
            }
        }

        private void RemoveCacheEntry(string cacheKey) {
            _cachedSprites.Remove(cacheKey);
            if (_lruNodes.TryGetValue(cacheKey, out LinkedListNode<string> node)) {
                _lruOrder.Remove(node);
                _lruNodes.Remove(cacheKey);
            }
        }

        private void EvictUnusedSprites() {
            LinkedListNode<string> node = _lruOrder.First;
            while (_cachedSprites.Count > MaxSpriteCacheSize && node != null) {
                LinkedListNode<string> next = node.Next;
                string key = node.Value;
                Sprite sprite = _cachedSprites[key];
                if (sprite != null && _retainCounts.ContainsKey(sprite)) {
                    node = next;
                    continue;
                }

                RemoveCacheEntry(key);
                SpriteFactory.Destroy(sprite);
                node = next;
            }
        }

        private static void InvokeCallback(Action<Sprite> callback, Sprite sprite) {
            if (callback == null) {
                return;
            }

            try {
                callback(sprite);
            } catch (Exception ex) {
                Plugin.Log.Warn($"Remote image callback failed: {ex.Message}");
            }
        }

        public void Dispose() {
            foreach (Sprite sprite in _cachedSprites.Values) {
                SpriteFactory.Destroy(sprite);
            }

            _cachedSprites.Clear();
            _lruOrder.Clear();
            _lruNodes.Clear();
            _pendingLoads.Clear();
            _retainCounts.Clear();
        }
    }
}
