using HMUI;
using IPA.Utilities;
using ScoreSaber.Core.Presentation.BSML;
using ScoreSaber.Features.Leaderboards.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ScoreSaber.Core.Presentation {
    internal static class SegmentedTabs {
        private static readonly FieldAccessor<ImageView, ImageView.GradientDirection>.Accessor ImageGradientDirection =
            FieldAccessor<ImageView, ImageView.GradientDirection>.GetAccessor("_gradientDirection");
        private static readonly FieldAccessor<TextSegmentedControlCell, TextMeshProUGUI>.Accessor TextCellText =
            FieldAccessor<TextSegmentedControlCell, TextMeshProUGUI>.GetAccessor("_text");
        private static readonly FieldAccessor<TextSegmentedControl, float>.Accessor TextControlFontSize =
            FieldAccessor<TextSegmentedControl, float>.GetAccessor("_fontSize");
        private static readonly FieldAccessor<TextSegmentedControl, bool>.Accessor TextControlOverrideCellSize =
            FieldAccessor<TextSegmentedControl, bool>.GetAccessor("_overrideCellSize");
        private static readonly FieldAccessor<TextSegmentedControl, bool>.Accessor TextControlHideBackground =
            FieldAccessor<TextSegmentedControl, bool>.GetAccessor("_hideCellBackground");
        private static readonly FieldAccessor<SegmentedControl, List<GameObject>>.Accessor ControlSeparators =
            FieldAccessor<SegmentedControl, List<GameObject>>.GetAccessor("_separators");

        private static readonly Color GlassTop = new Color(1f, 1f, 1f, 0.11f);
        private static readonly Color GlassBottom = new Color(1f, 1f, 1f, 0.08f);
        private static readonly Color HoverTop = LeaderboardStyle.WithAlpha(LeaderboardStyle.Primary, 0.28f);
        private static readonly Color HoverBottom = LeaderboardStyle.WithAlpha(LeaderboardStyle.Primary, 0.18f);
        private static readonly Color DisabledTop = new Color(1f, 1f, 1f, 0.05f);
        private static readonly Color DisabledBottom = new Color(1f, 1f, 1f, 0.03f);
        private static readonly Color AccentTop = new Color(1f, 0.85f, 0.12f, 1f);
        private static readonly Color AccentBottom = new Color(0.93f, 0.74f, 0.02f, 1f);
        private static readonly Color SeparatorColor = new Color(1f, 1f, 1f, 0.18f);
        private static readonly Color ContentNormal = new Color(0.95f, 0.97f, 1f, 0.88f);
        private static readonly Color ContentDisabled = new Color(0.66f, 0.72f, 0.82f, 0.40f);

        internal static void Configure(TextSegmentedControl control, IReadOnlyList<string> labels, float fontSize, float width, float height) {
            if (control == null) {
                return;
            }

            control.gameObject.SetActive(true);
            TextControlFontSize(ref control) = fontSize;
            TextControlOverrideCellSize(ref control) = false;
            TextControlHideBackground(ref control) = false;

            if (control.TryGetComponent(out ContentSizeFitter fitter)) {
                UnityEngine.Object.DestroyImmediate(fitter);
            }

            LayoutElement layoutElement = control.GetComponent<LayoutElement>() ?? control.gameObject.AddComponent<LayoutElement>();
            layoutElement.minWidth = width;
            layoutElement.preferredWidth = width;
            layoutElement.flexibleWidth = 0f;
            layoutElement.minHeight = height;
            layoutElement.preferredHeight = height;
            layoutElement.flexibleHeight = 0f;
            if (control.transform is RectTransform rect) {
                rect.sizeDelta = new Vector2(width, height);
            }

            if (control.TryGetComponent(out HorizontalLayoutGroup layout)) {
                layout.childControlWidth = true;
                layout.childControlHeight = true;
                layout.childForceExpandWidth = true;
                layout.childForceExpandHeight = true;
                layout.spacing = 0f;
                layout.childAlignment = TextAnchor.MiddleCenter;
            }

            control.SetTexts(labels);

            IReadOnlyList<SegmentedControlCell> cells = control.cells;
            for (int i = 0; i < cells.Count; i++) {
                SegmentedControlCell cell = cells[i];
                if (cell == null) {
                    continue;
                }

                LayoutElement cellLayout = cell.GetComponent<LayoutElement>() ?? cell.gameObject.AddComponent<LayoutElement>();
                cellLayout.flexibleWidth = 1f;
                cellLayout.flexibleHeight = 1f;
                cellLayout.minWidth = 0f;
                cellLayout.minHeight = 0f;

                CellVisuals visuals = cell.GetComponent<CellVisuals>() ?? cell.gameObject.AddComponent<CellVisuals>();
                visuals.Configure(cell);
            }

            SegmentedControl segmented = control;
            List<GameObject> separators = ControlSeparators(ref segmented);
            if (separators == null) {
                return;
            }

            foreach (GameObject separator in separators) {
                if (separator == null) {
                    continue;
                }

                LayoutElement sepLayout = separator.GetComponent<LayoutElement>() ?? separator.gameObject.AddComponent<LayoutElement>();
                sepLayout.minWidth = 0.2f;
                sepLayout.preferredWidth = 0.2f;
                sepLayout.flexibleWidth = 0f;
                sepLayout.flexibleHeight = 1f;

                foreach (Image image in separator.GetComponentsInChildren<Image>(true)) {
                    image.color = SeparatorColor;
                    if (image is ImageView imageView) {
                        imageView.gradient = false;
                        UIElements.Skew(imageView);
                    }
                }
            }
        }

        internal static void AttachSearch(TextSegmentedControl control, ScoreSaberButton searchButton, ScoreSaberButton clearButton) {
            if (control == null || searchButton == null || control.cells == null || control.cells.Count == 0) {
                return;
            }

            IReadOnlyList<SegmentedControlCell> cells = control.cells;
            ImageView middleSource = cells.Count >= 3 ? FindCellBackground(cells[1]) : null;
            ImageView lastSource = FindCellBackground(cells[cells.Count - 1]);
            SpriteStyle middleStyle = SpriteStyle.Capture(middleSource ?? lastSource);
            SpriteStyle endStyle = SpriteStyle.Capture(lastSource);

            if (cells.Count >= 2 && lastSource != null) {
                middleStyle.Apply(lastSource);
            }

            AttachButton(searchButton, middleStyle, endStyle, italicLabel: true);
            if (clearButton != null) {
                AttachButton(clearButton, endStyle, endStyle, italicLabel: false);
            }
        }

        internal static void UpdateSearch(ScoreSaberButton searchButton, ScoreSaberButton clearButton, bool hasSearch) {
            if (searchButton != null && searchButton.TryGetComponent(out ButtonVisuals searchVisuals)) {
                searchVisuals.SetState(accent: hasSearch, useEndCap: !hasSearch);
            }

            if (clearButton != null && clearButton.TryGetComponent(out ButtonVisuals clearVisuals)) {
                clearVisuals.SetState(accent: false, useEndCap: true);
            }
        }

        private static void AttachButton(ScoreSaberButton button, SpriteStyle middleStyle, SpriteStyle endStyle, bool italicLabel) {
            if (button == null || button.Background == null) {
                return;
            }

            button.Background.DefaultColor = Color.white;
            button.Background.HighlightColor = Color.white;
            if (italicLabel && button.Label != null) {
                button.Label.fontStyle = FontStyles.Bold | FontStyles.Italic;
            }

            if (button.IconLayout != null) {
                button.IconLayout.preferredWidth = 2.4f;
                button.IconLayout.preferredHeight = 2.4f;
            }

            EnsureLeftSeparator((RectTransform)button.transform);
            ButtonVisuals visuals = button.GetComponent<ButtonVisuals>() ?? button.gameObject.AddComponent<ButtonVisuals>();
            visuals.Configure(button, middleStyle, endStyle);
        }

        private static void EnsureLeftSeparator(RectTransform host) {
            Transform existing = host.Find("SegmentSeparator");
            ImageView separator;
            if (existing != null && existing.TryGetComponent(out ImageView existingImage)) {
                separator = existingImage;
            } else {
                separator = UIElements.CreateImage(host, "SegmentSeparator", Vector2.zero, Vector2.zero);
                separator.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            }

            RectTransform rect = separator.rectTransform;
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = new Vector2(0.2f, 0f);
            separator.color = SeparatorColor;
            separator.gradient = false;
            separator.raycastTarget = false;
            UIElements.Skew(separator);
        }

        private static void ApplyVerticalGradient(ImageView image, Color top, Color bottom) {
            if (image == null) {
                return;
            }

            image.color = Color.white;
            image.gradient = true;
            image.color0 = top;
            image.color1 = bottom;
            ImageGradientDirection(ref image) = ImageView.GradientDirection.Vertical;
            image.SetVerticesDirty();
        }

        private static ImageView FindCellBackground(SegmentedControlCell cell) {
            if (cell == null) {
                return null;
            }

            foreach (ImageView image in cell.GetComponentsInChildren<ImageView>(true)) {
                string name = image.gameObject.name;
                if (name.Equals("BG", StringComparison.OrdinalIgnoreCase)
                    || name.IndexOf("Background", StringComparison.OrdinalIgnoreCase) >= 0) {
                    return image;
                }
            }

            return cell.GetComponentsInChildren<ImageView>(true).FirstOrDefault();
        }

        private readonly struct SpriteStyle {
            private readonly Sprite _sprite;
            private readonly Material _material;
            private readonly Image.Type _type;
            private readonly float _pixelsPerUnitMultiplier;
            private readonly bool _fillCenter;

            private SpriteStyle(Sprite sprite, Material material, Image.Type type, float pixelsPerUnitMultiplier, bool fillCenter) {
                _sprite = sprite;
                _material = material;
                _type = type;
                _pixelsPerUnitMultiplier = pixelsPerUnitMultiplier;
                _fillCenter = fillCenter;
            }

            internal static SpriteStyle Capture(ImageView image) => image == null
                ? default
                : new SpriteStyle(image.sprite, image.material, image.type, image.pixelsPerUnitMultiplier, image.fillCenter);

            internal void Apply(ImageView target) {
                if (target == null || _sprite == null) {
                    return;
                }

                target.overrideSprite = null;
                target.sprite = _sprite;
                if (_material != null) {
                    target.material = _material;
                }

                target.type = _type;
                target.pixelsPerUnitMultiplier = _pixelsPerUnitMultiplier;
                target.fillCenter = _fillCenter;
                UIElements.Skew(target);
                target.SetAllDirty();
            }
        }

        private sealed class CellVisuals : MonoBehaviour {
            private SegmentedControlCell _cell;
            private ImageView _background;
            private TextMeshProUGUI _text;
            private bool _subscribed;

            internal void Configure(SegmentedControlCell cell) {
                _cell = cell;
                foreach (SelectableCellStaticAnimations anim in cell.GetComponentsInChildren<SelectableCellStaticAnimations>(true)) {
                    UnityEngine.Object.DestroyImmediate(anim);
                }
                foreach (BaseStateTransition transition in cell.GetComponentsInChildren<BaseStateTransition>(true)) {
                    UnityEngine.Object.DestroyImmediate(transition);
                }
                foreach (SelectableStateController controller in cell.GetComponentsInChildren<SelectableStateController>(true)) {
                    UnityEngine.Object.DestroyImmediate(controller);
                }

                _text = cell is TextSegmentedControlCell textCell ? TextCellText(ref textCell) : null;
                _background = FindCellBackground(cell);
                if (_background != null) {
                    _background.gameObject.SetActive(true);
                    _background.enabled = true;
                }

                foreach (ImageView image in cell.GetComponentsInChildren<ImageView>(true)) {
                    string name = image.gameObject.name;
                    if (name.IndexOf("Underline", StringComparison.OrdinalIgnoreCase) >= 0
                        || name.IndexOf("Highlight", StringComparison.OrdinalIgnoreCase) >= 0) {
                        image.gameObject.SetActive(false);
                    }
                }

                if (_text != null) {
                    _text.fontStyle = FontStyles.Bold | FontStyles.Italic;
                    _text.alignment = TextAlignmentOptions.Center;
                    _text.SetWordWrapping(false);
                    _text.overflowMode = TextOverflowModes.Ellipsis;
                    _text.raycastTarget = false;
                    UIElements.Stretch(_text.rectTransform, 1.2f, 0f);
                }

                if (!_subscribed) {
                    _subscribed = true;
                    _cell.selectionDidChangeEvent += OnSelectionChanged;
                    _cell.highlightDidChangeEvent += OnHighlightChanged;
                    _cell.interactableChangeEvent += OnInteractableChanged;
                }

                ApplyState();
            }

            private void OnEnable() => ApplyState();

            private void OnDestroy() {
                if (_cell != null && _subscribed) {
                    _cell.selectionDidChangeEvent -= OnSelectionChanged;
                    _cell.highlightDidChangeEvent -= OnHighlightChanged;
                    _cell.interactableChangeEvent -= OnInteractableChanged;
                    _subscribed = false;
                }
            }

            private void OnSelectionChanged(SelectableCell _, SelectableCell.TransitionType __, object ___) => ApplyState();

            private void OnHighlightChanged(SelectableCell _, SelectableCell.TransitionType __) => ApplyState();

            private void OnInteractableChanged(Interactable _, bool __) => ApplyState();

            private void ApplyState() {
                if (_cell == null) {
                    return;
                }

                (Color top, Color bottom, Color textColor) = !_cell.interactable
                    ? (DisabledTop, DisabledBottom, ContentDisabled)
                    : _cell.selected && _cell.highlighted
                        ? (LeaderboardStyle.PrimaryHover, LeaderboardStyle.Primary, LeaderboardStyle.Background)
                        : _cell.selected
                            ? (AccentTop, AccentBottom, LeaderboardStyle.Background)
                            : _cell.highlighted
                                ? (HoverTop, HoverBottom, Color.white)
                                : (GlassTop, GlassBottom, ContentNormal);

                ApplyVerticalGradient(_background, top, bottom);
                if (_text != null) {
                    _text.color = textColor;
                }
            }
        }

        private sealed class ButtonVisuals : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler {
            private ScoreSaberButton _button;
            private SpriteStyle _middleStyle;
            private SpriteStyle _endStyle;
            private bool _accent;
            private bool _useEndCap = true;
            private bool _hovered;

            internal void Configure(ScoreSaberButton button, SpriteStyle middleStyle, SpriteStyle endStyle) {
                _button = button;
                _middleStyle = middleStyle;
                _endStyle = endStyle;
                ApplyShape();
                ApplyColors();
            }

            internal void SetState(bool accent, bool useEndCap) {
                bool shapeChanged = _useEndCap != useEndCap;
                _accent = accent;
                _useEndCap = useEndCap;
                if (shapeChanged) {
                    ApplyShape();
                }

                ApplyColors();
            }

            public void OnPointerEnter(PointerEventData eventData) {
                _hovered = true;
                ApplyColors();
            }

            public void OnPointerExit(PointerEventData eventData) {
                _hovered = false;
                ApplyColors();
            }

            private void OnEnable() {
                _hovered = false;
                ApplyShape();
                ApplyColors();
            }

            private void OnDisable() {
                _hovered = false;
                ApplyColors();
            }

            private void ApplyShape() {
                if (_button != null && _button.Background != null) {
                    (_useEndCap ? _endStyle : _middleStyle).Apply(_button.Background);
                }
            }

            private void ApplyColors() {
                if (_button == null || _button.Background == null) {
                    return;
                }

                (Color top, Color bottom, Color content) = _accent && _hovered
                    ? (LeaderboardStyle.PrimaryHover, LeaderboardStyle.Primary, LeaderboardStyle.Background)
                    : _accent
                        ? (AccentTop, AccentBottom, LeaderboardStyle.Background)
                        : _hovered
                            ? (HoverTop, HoverBottom, Color.white)
                            : (GlassTop, GlassBottom, ContentNormal);

                ApplyVerticalGradient(_button.Background, top, bottom);
                if (_button.Icon != null) {
                    _button.Icon.color = content;
                }

                if (_button.Label != null) {
                    _button.Label.color = content;
                }
            }
        }
    }
}
