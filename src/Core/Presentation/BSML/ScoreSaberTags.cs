using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Components;
using BeatSaberMarkupLanguage.Tags;
using HMUI;
using ScoreSaber.Features.Leaderboards.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ScoreSaber.Core.Presentation.BSML {
    internal sealed class RowTag : HorizontalLayoutTag {
        public override string[] Aliases => new[] { "ss-row" };

        public override GameObject CreateObject(Transform parent) {
            GameObject gameObject = base.CreateObject(parent);
            HorizontalLayoutGroup layout = gameObject.GetComponent<HorizontalLayoutGroup>();
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            return gameObject;
        }
    }

    internal sealed class ColumnTag : VerticalLayoutTag {
        public override string[] Aliases => new[] { "ss-col" };

        public override GameObject CreateObject(Transform parent) {
            GameObject gameObject = base.CreateObject(parent);
            VerticalLayoutGroup layout = gameObject.GetComponent<VerticalLayoutGroup>();
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            return gameObject;
        }
    }

    internal sealed class PillTag : HorizontalLayoutTag {
        private const float DefaultHeight = 4.4f;
        private readonly ScoreSaberUIMaterials _materials;

        public override string[] Aliases => new[] { "ss-pill" };

        internal PillTag(ScoreSaberUIMaterials materials) {
            _materials = materials;
        }

        public override GameObject CreateObject(Transform parent) {
            GameObject gameObject = base.CreateObject(parent);
            HorizontalLayoutGroup layout = gameObject.GetComponent<HorizontalLayoutGroup>();
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.padding = new RectOffset(2, 2, 0, 0);

            ContentSizeFitter fitter = gameObject.GetComponent<ContentSizeFitter>() ?? gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

            LayoutElement layoutElement = gameObject.GetComponent<LayoutElement>() ?? gameObject.AddComponent<LayoutElement>();
            layoutElement.preferredHeight = DefaultHeight;

            UIElements.AddPillBackground((RectTransform)gameObject.transform, DefaultHeight, _materials, LeaderboardStyle.Primary);
            return gameObject;
        }
    }

    internal sealed class CardTag : VerticalLayoutTag {
        private const float DefaultRadius = 1.2f;
        private readonly ScoreSaberUIMaterials _materials;

        public override string[] Aliases => new[] { "ss-card" };

        internal CardTag(ScoreSaberUIMaterials materials) {
            _materials = materials;
        }

        public override GameObject CreateObject(Transform parent) {
            GameObject gameObject = base.CreateObject(parent);
            VerticalLayoutGroup layout = gameObject.GetComponent<VerticalLayoutGroup>();
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            UIElements.AddCardBackground((RectTransform)gameObject.transform, _materials, DefaultRadius);
            return gameObject;
        }
    }

    internal sealed class SeparatorTag : ImageTag {
        private const string PixelResource = "ScoreSaber.Resources.pixel.png";

        public override string[] Aliases => new[] { "ss-separator" };

        public override GameObject CreateObject(Transform parent) {
            GameObject gameObject = base.CreateObject(parent);
            ImageView image = gameObject.GetComponent<ImageView>();
            BsmlExtensions.SetImageResource(image, PixelResource);
            image.color = LeaderboardStyle.Separator;
            image.raycastTarget = false;
            LayoutElement layout = gameObject.GetComponent<LayoutElement>() ?? gameObject.AddComponent<LayoutElement>();
            layout.preferredHeight = 0.18f;
            return gameObject;
        }
    }

    internal sealed class ScoreSaberGrid : MonoBehaviour { }

    internal sealed class GridTag : GridLayoutTag {
        public override string[] Aliases => new[] { "ss-grid" };

        public override GameObject CreateObject(Transform parent) {
            GameObject gameObject = base.CreateObject(parent);
            gameObject.AddComponent<ScoreSaberGrid>();
            return gameObject;
        }
    }

    internal sealed class ScoreSaberButton : MonoBehaviour {
        internal ClickableImage Background { get; set; }
        internal HorizontalLayoutGroup Content { get; set; }
        internal ImageView Icon { get; set; }
        internal LayoutElement IconLayout { get; set; }
        internal CurvedTextMeshPro Label { get; set; }
        internal bool HasCustomAlignment { get; set; }

        internal void ApplyText(string text) {
            bool active = !string.IsNullOrEmpty(text);
            Label.text = text ?? string.Empty;
            Label.gameObject.SetActive(active);
            UpdateDefaultAlignment();
        }

        internal void ApplyIcon(string resource) {
            bool active = !string.IsNullOrEmpty(resource);
            Icon.gameObject.SetActive(active);
            if (active) {
                BsmlExtensions.SetImageResource(Icon, resource);
            }

            UpdateDefaultAlignment();
        }

        internal void ResetHighlight() => Background?.OnPointerExit(null);

        private void OnDisable() => ResetHighlight();

        private void UpdateDefaultAlignment() {
            if (!HasCustomAlignment) {
                Label.alignment = Icon.gameObject.activeSelf ? TextAlignmentOptions.CaplineLeft : TextAlignmentOptions.Capline;
            }
        }
    }

    internal sealed class ButtonTag : ClickableImageTag {
        private readonly ScoreSaberUIMaterials _materials;
        private readonly ImageTag _imageTag = new ImageTag();
        private readonly TextTag _textTag = new TextTag();

        public override string[] Aliases => new[] { "ss-button" };
        public override bool AddChildren => false;

        internal ButtonTag(ScoreSaberUIMaterials materials) {
            _materials = materials;
        }

        public override GameObject CreateObject(Transform parent) {
            GameObject gameObject = base.CreateObject(parent);
            ClickableImage background = gameObject.GetComponent<ClickableImage>();
            background.DefaultColor = LeaderboardStyle.Control;
            background.HighlightColor = LeaderboardStyle.Primary;
            _materials.ConfigureOutlinedRect(background);

            var contentObject = new GameObject("Content", typeof(RectTransform)) { layer = 5 };
            RectTransform contentRect = (RectTransform)contentObject.transform;
            contentRect.SetParent(gameObject.transform, false);
            UIElements.Stretch(contentRect);

            HorizontalLayoutGroup content = contentObject.AddComponent<HorizontalLayoutGroup>();
            content.childAlignment = TextAnchor.MiddleCenter;
            content.childControlWidth = true;
            content.childControlHeight = true;
            content.childForceExpandWidth = false;
            content.childForceExpandHeight = false;
            content.spacing = 0.8f;

            GameObject iconObject = _imageTag.CreateObject(contentRect);
            ImageView icon = iconObject.GetComponent<ImageView>();
            icon.preserveAspect = true;
            icon.color = LeaderboardStyle.Foreground;
            icon.raycastTarget = false;
            LayoutElement iconLayout = iconObject.GetComponent<LayoutElement>() ?? iconObject.AddComponent<LayoutElement>();
            iconLayout.preferredWidth = 2.2f;
            iconLayout.preferredHeight = 2.2f;
            iconObject.SetActive(false);

            GameObject labelObject = _textTag.CreateObject(contentRect);
            CurvedTextMeshPro label = labelObject.GetComponent<CurvedTextMeshPro>();
            label.fontSize = 2.4f;
            label.fontStyle = FontStyles.Bold;
            label.color = LeaderboardStyle.Foreground;
            label.alignment = TextAlignmentOptions.Capline;
            label.SetWordWrapping(false);
            label.raycastTarget = false;
            labelObject.SetActive(false);

            ScoreSaberButton button = gameObject.AddComponent<ScoreSaberButton>();
            button.Background = background;
            button.Content = content;
            button.Icon = icon;
            button.IconLayout = iconLayout;
            button.Label = label;
            return gameObject;
        }
    }

    internal static class BsmlExtensions {
        internal static void SetImageResource(ImageView image, string resource) {
#if BEAT_SABER_1_29_0
            image.SetImage(resource);
#else
            image.SetImageAsync(resource).RunTask();
#endif
        }

        internal static bool TryParseColor(string value, out Color color) =>
            ColorUtility.TryParseHtmlString(value, out color);
    }
}
