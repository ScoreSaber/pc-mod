using BeatSaberMarkupLanguage;
using HMUI;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace ScoreSaber.Core.Presentation {
    internal class ScoreSaberUIMaterials {
        private const string RoundedImageMaterialName = "UINoGlowRoundEdge";
        private const string FurryMaterialResource = "ScoreSaber.Resources.cyanisa.furry";
        private const string FurryMaterialName = "FurMat";
        private const int RoundedRectTextureSize = 256;
        private const float RoundedRectMarginPixels = 2f;
        private const float RoundedRectCornerRadiusPixels = 48f;
        private const float RoundedRectBorderPixels = 56f;
        private const float DefaultCornerRadius = 0.9f;
        private const float OutlineWidthPixels = 12f;
        private const float OutlineFillAlpha = 0.18f;

        private Material _roundedImageMaterial;
        private Material _furryFontMaterial;
        private Task<Material> _furryFontMaterialLoad;
        private Material _defaultFontMaterial;
        private readonly Dictionary<RoundedRectStyle, Texture2D> _roundedTextures = new Dictionary<RoundedRectStyle, Texture2D>();
        private readonly Dictionary<(RoundedRectStyle Style, int QuantizedPixelsPerUnit), Sprite> _roundedSprites = new Dictionary<(RoundedRectStyle Style, int QuantizedPixelsPerUnit), Sprite>();

        internal Material RoundedImageMaterial {
            get {
                if (_roundedImageMaterial == null) {
                    Material found = Resources.FindObjectsOfTypeAll<Material>()
                        .FirstOrDefault(material => material.name == RoundedImageMaterialName);
                    _roundedImageMaterial = found != null ? found : Utilities.ImageResources.NoGlowMat;
                }

                return _roundedImageMaterial;
            }
        }

        private Material DefaultFontMaterial {
            get {
                if (_defaultFontMaterial == null) {
                    _defaultFontMaterial = BeatSaberUI.MainTextFont.material;
                }

                return _defaultFontMaterial;
            }
        }

        internal static float CapsuleRadius(float height) => height / 2f * RoundedRectCornerRadiusPixels / RoundedRectBorderPixels;

        internal void ConfigureRoundedRect(ImageView image, float cornerRadius = DefaultCornerRadius) =>
            ConfigureRoundedImage(image, RoundedRectStyle.Filled, cornerRadius);

        internal void ConfigureRankCard(ImageView image) =>
            ConfigureRoundedImage(image, RoundedRectStyle.RankCard, DefaultCornerRadius);

        internal void ConfigureOutlinedRect(ImageView image, float cornerRadius = DefaultCornerRadius) =>
            ConfigureRoundedImage(image, RoundedRectStyle.Outlined, cornerRadius);

        internal Task<Material> GetFurryFontMaterial() {
            if (_furryFontMaterial != null) {
                return Task.FromResult(_furryFontMaterial);
            }

            return _furryFontMaterialLoad ??= LoadFurryFontMaterial();
        }

        private async Task<Material> LoadFurryFontMaterial() {
            AssetBundle bundle = null;
            IEnumerator LoadBundle() {
                var bundleContainer = AssetBundle.LoadFromMemoryAsync(EmbeddedResources.Read(Assembly.GetExecutingAssembly(), FurryMaterialResource));
                yield return bundleContainer;
                bundle = bundleContainer.assetBundle;
            }

            try {
                await IPA.Utilities.Async.Coroutines.AsTask(LoadBundle());
                if (bundle == null) {
                    return DefaultFontMaterial;
                }

                Material loaded = bundle.LoadAsset<Material>(FurryMaterialName);
                if (loaded == null) {
                    return DefaultFontMaterial;
                }

                _furryFontMaterial = new Material(loaded);
                _furryFontMaterial.mainTexture = DefaultFontMaterial.mainTexture;
                return _furryFontMaterial;
            } finally {
                bundle?.Unload(false);
                _furryFontMaterialLoad = null;
            }
        }

        private void ConfigureRoundedImage(ImageView image, RoundedRectStyle style, float cornerRadius) {
            Canvas canvas = image.GetComponentsInParent<Canvas>(true).LastOrDefault();
            float referencePixelsPerUnit = canvas != null ? canvas.referencePixelsPerUnit : 100f;
            float pixelsPerUnit = RoundedRectCornerRadiusPixels * referencePixelsPerUnit / cornerRadius;
            int quantizedPixelsPerUnit = Mathf.RoundToInt(pixelsPerUnit * 10f);
            if (!_roundedSprites.TryGetValue((style, quantizedPixelsPerUnit), out Sprite sprite)) {
                if (!_roundedTextures.TryGetValue(style, out Texture2D texture)) {
                    texture = CreateRoundedRectTexture(style);
                    _roundedTextures.Add(style, texture);
                }

                sprite = Sprite.Create(
                    texture,
                    new Rect(0f, 0f, RoundedRectTextureSize, RoundedRectTextureSize),
                    new Vector2(0.5f, 0.5f),
                    pixelsPerUnit,
                    0,
                    SpriteMeshType.FullRect,
                    Vector4.one * RoundedRectBorderPixels);
                sprite.name = "ScoreSaberRoundedRect";
                sprite.hideFlags = HideFlags.HideAndDontSave;
                _roundedSprites.Add((style, quantizedPixelsPerUnit), sprite);
            }

            image.overrideSprite = null;
            image.sprite = sprite;
            image.material = Utilities.ImageResources.NoGlowMat;
            image.type = Image.Type.Sliced;
            image.fillCenter = true;
            image.preserveAspect = false;
            image.SetAllDirty();
        }

        private static Texture2D CreateRoundedRectTexture(RoundedRectStyle style) {
            const int size = RoundedRectTextureSize;
            const float rankCardAccentWidth = 18f;
            float centre = (size - 1f) * 0.5f;
            float innerExtent = size * 0.5f - RoundedRectMarginPixels - RoundedRectCornerRadiusPixels;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++) {
                for (int x = 0; x < size; x++) {
                    float xDistance = Mathf.Abs(x - centre) - innerExtent;
                    float yDistance = Mathf.Abs(y - centre) - innerExtent;
                    float outside = Mathf.Sqrt(
                        Mathf.Max(xDistance, 0f) * Mathf.Max(xDistance, 0f) +
                        Mathf.Max(yDistance, 0f) * Mathf.Max(yDistance, 0f));
                    float signedDistance = outside + Mathf.Min(Mathf.Max(xDistance, yDistance), 0f) - RoundedRectCornerRadiusPixels;
                    float shapeAlpha = Mathf.Clamp01(0.5f - signedDistance);
                    float layerAlpha = style switch {
                        RoundedRectStyle.RankCard => x <= RoundedRectMarginPixels + rankCardAccentWidth ? 0.6f : 0.05f,
                        RoundedRectStyle.Outlined => Mathf.Lerp(OutlineFillAlpha, 1f, Mathf.Clamp01(signedDistance + OutlineWidthPixels + 0.5f)),
                        _ => 1f
                    };
                    byte alpha = (byte)Mathf.RoundToInt(shapeAlpha * layerAlpha * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, false) {
                name = "ScoreSaberRoundedRect",
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private enum RoundedRectStyle {
            Filled,
            RankCard,
            Outlined
        }
    }
}
