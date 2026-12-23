using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using HMUI;
using IPA.Utilities;
using ScoreSaber.Core.Presentation;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ScoreSaber.Features.Leaderboards.UI {
    internal static class UIElements {
        internal const float DigitBaselineOffset = -0.088f;
        internal const float DefaultSkew = 0.18f;
        private const float BlockerWidth = 860f;
        private const float BlockerHeight = 600f;

        private static readonly FieldAccessor<ModalView, GameObject>.Accessor ModalBlocker =
            FieldAccessor<ModalView, GameObject>.GetAccessor("_blockerGO");
        private static readonly FieldAccessor<ModalView, bool>.Accessor ModalShown =
            FieldAccessor<ModalView, bool>.GetAccessor("_isShown");
        private static readonly FieldAccessor<ImageView, float>.Accessor ImageSkew =
            FieldAccessor<ImageView, float>.GetAccessor("_skew");

        internal static void Skew(ImageView image, float skew = DefaultSkew) {
            if (image == null) {
                return;
            }

            ImageSkew(ref image) = skew;
            image.SetVerticesDirty();
        }

        internal static RectTransform CreateRect(RectTransform parent, string name, Vector2 position, Vector2 size) {
            var rectTransform = new GameObject(name, typeof(RectTransform)) { layer = 5 }.GetComponent<RectTransform>();
            rectTransform.SetParent(parent, false);
            rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            rectTransform.anchoredPosition = position;
            rectTransform.sizeDelta = size;
            return rectTransform;
        }

        internal static RectTransform CreateFreeRect(RectTransform stack, string name) {
            RectTransform rect = CreateRect(stack, name, Vector2.zero, Vector2.zero);
            Stretch(rect);
            return rect;
        }

        internal static void Stretch(RectTransform rect, float inset = 0f) => Stretch(rect, inset, inset);

        internal static void Stretch(RectTransform rect, float insetX, float insetY) {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(insetX, insetY);
            rect.offsetMax = new Vector2(-insetX, -insetY);
        }

        internal static void ShowModal(ModalView modal, bool animated = true, bool moveToCenter = true, int? minSortingOrder = null, Action position = null) {
            if (modal == null) {
                return;
            }

            if (modal.TryGetComponent(out PanelAnimation animation)) {
                UnityEngine.Object.DestroyImmediate(animation);
            }

            modal.Show(animated, moveToCenter);
            position?.Invoke();

            GameObject blocker = ModalBlocker(ref modal);
            if (blocker != null) {
                var blockerRect = (RectTransform)blocker.transform;
                blockerRect.anchorMin = new Vector2(0.5f, 0.5f);
                blockerRect.anchorMax = new Vector2(0.5f, 0.5f);
                blockerRect.pivot = new Vector2(0.5f, 0.5f);
                blockerRect.anchoredPosition = Vector2.zero;
                blockerRect.sizeDelta = new Vector2(BlockerWidth, BlockerHeight);
            }

            if (minSortingOrder is int order) {
                Canvas modalCanvas = modal.GetComponent<Canvas>();
                if (modalCanvas != null) {
                    modalCanvas.overrideSorting = true;
                    modalCanvas.sortingOrder = Math.Max(modalCanvas.sortingOrder, order);
                    if (blocker != null && blocker.TryGetComponent(out Canvas blockerCanvas)) {
                        blockerCanvas.overrideSorting = true;
                        blockerCanvas.sortingOrder = modalCanvas.sortingOrder - 1;
                    }
                }
            }
        }

        internal static void HideModal(ModalView modal, bool animated = false) {
            if (modal == null || !modal.gameObject.activeSelf) {
                return;
            }

            if (!animated) {
                // Hide ignores modals that are already fading out, so an interrupted fade would leave them stuck on screen
                ModalShown(ref modal) = true;
            }

            modal.Hide(animated);
        }

        internal static bool TryGetPointerPoint(RectTransform rect, PointerEventData eventData, out Vector2 point) {
            point = Vector2.zero;
            GameObject hit = eventData.pointerCurrentRaycast.gameObject;
            return hit != null && hit.transform is RectTransform
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, eventData.position, null, out point)
                && !float.IsNaN(point.x) && !float.IsNaN(point.y);
        }

        internal static ImageView CreateImage(RectTransform parent, string name, Vector2 position, Vector2 size) {
            ImageView image = CreateRect(parent, name, position, size).gameObject.AddComponent<ImageView>();
            image.material = Utilities.ImageResources.NoGlowMat;
            image.sprite = Utilities.ImageResources.BlankSprite;
            image.raycastTarget = false;
            return image;
        }

        internal static CurvedTextMeshPro CreateText(RectTransform parent, string name, Vector2 position, Vector2 size, float fontSize, TextAlignmentOptions alignment) {
            CurvedTextMeshPro text = CurvedTextFactory.Create(parent, string.Empty, position);
            text.name = name;
            text.rectTransform.sizeDelta = size;
            text.fontSize = fontSize;
            text.color = LeaderboardStyle.Foreground;
            text.alignment = alignment;
            text.maxVisibleLines = 1;
            text.SetWordWrapping(false);
            text.raycastTarget = false;
            return text;
        }

        internal static CurvedTextMeshPro CreateNumber(RectTransform parent, string name, Vector2 position, Vector2 size, float fontSize, TextAlignmentOptions alignment) =>
            CreateText(parent, name, position + new Vector2(0f, fontSize * DigitBaselineOffset), size, fontSize, alignment);

        internal static void FixTextSize(CurvedTextMeshPro text, float width, float height) {
            LayoutElement layout = text.TryGetComponent(out LayoutElement existing) ? existing : text.gameObject.AddComponent<LayoutElement>();
            layout.preferredWidth = width;
            layout.preferredHeight = height;
        }

        internal static void AddCardBackground(RectTransform host, ScoreSaberUIMaterials materials, float radius, Color? fillColor = null) {
            ImageView border = AddBackgroundLayer(host, "CardBorder", 0f);
            ImageView fill = AddBackgroundLayer(host, "CardFill", 0f);
            materials.ConfigureRoundedRect(fill, radius);
            materials.ConfigureOutlinedRect(border, radius);
            fill.color = fillColor ?? LeaderboardStyle.Card;
            border.color = LeaderboardStyle.Hairline;
        }

        internal static void AddPillBackground(RectTransform host, float height, ScoreSaberUIMaterials materials, Color accent) {
            const float cornerRadius = 0.85f;
            const float borderWidth = 0.14f;
            ImageView fill = AddBackgroundLayer(host, "PillFill", borderWidth);
            ImageView border = AddBackgroundLayer(host, "PillBorder", 0f);
            materials.ConfigureRoundedRect(border, cornerRadius);
            materials.ConfigureRoundedRect(fill, Mathf.Max(0.4f, cornerRadius - borderWidth));
            Skew(border);
            Skew(fill);
            border.color = LeaderboardStyle.WithAlpha(accent, 0.26f);
            fill.color = LeaderboardStyle.WithAlpha(Color.Lerp(new Color(0.03f, 0.05f, 0.09f, 1f), accent, 0.09f), 0.68f);
        }

        private static ImageView AddBackgroundLayer(RectTransform host, string name, float inset) {
            ImageView layer = CreateImage(host, name, Vector2.zero, Vector2.zero);
            Stretch(layer.rectTransform, inset);
            layer.transform.SetAsFirstSibling();
            layer.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            return layer;
        }

        internal static ImageView CreateDeviceImage(RectTransform parent, string name, Vector2 size) {
            ImageView image = CreateImage(parent, name, Vector2.zero, size);
            image.preserveAspect = true;
            image.color = LeaderboardStyle.Muted;
            image.raycastTarget = true;
            Skew(image);
            BeatSaberUI.DiContainer.InstantiateComponent<HoverHint>(image.gameObject);
            return image;
        }

        internal static ImageView CreateAvatar(RectTransform parent, Vector2 position, float size) {
            ImageView avatar = CreateImage(parent, "Avatar", position, new Vector2(size, size));
            Skew(avatar);
            Outline outline = avatar.gameObject.AddComponent<Outline>();
            outline.effectColor = LeaderboardStyle.WithAlpha(LeaderboardStyle.Border, 0.8f);
            outline.effectDistance = new Vector2(0.08f, -0.08f);
            outline.useGraphicAlpha = false;
            return avatar;
        }
    }

    internal sealed class PointerTarget : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler {
        internal Action Clicked { get; set; }
        internal Action<bool> Hovered { get; set; }

        public void OnPointerClick(PointerEventData eventData) => Clicked?.Invoke();

        public void OnPointerEnter(PointerEventData eventData) => Hovered?.Invoke(true);

        public void OnPointerExit(PointerEventData eventData) => Hovered?.Invoke(false);
    }

    internal sealed class PointerTracker : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler {
        private PointerEventData _pointer;

        internal Action<Vector2?> Moved { get; set; }

        public void OnPointerEnter(PointerEventData eventData) => _pointer = eventData;

        public void OnPointerExit(PointerEventData eventData) => Stop();

        private void OnDisable() => Stop();

        private void Update() {
            if (_pointer != null && UIElements.TryGetPointerPoint((RectTransform)transform, _pointer, out Vector2 point)) {
                Moved?.Invoke(point);
            }
        }

        private void Stop() {
            _pointer = null;
            Moved?.Invoke(null);
        }
    }

    internal sealed class SliderDrag : MonoBehaviour, IPointerDownHandler, IInitializePotentialDragHandler, IDragHandler {
        private float? _lastX;

        internal Action<float> Dragged { get; set; }

        public void OnPointerDown(PointerEventData eventData) => _lastX = PointerX(eventData);

        public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;

        public void OnDrag(PointerEventData eventData) {
            float? x = PointerX(eventData);
            if (x is float current && _lastX is float last) {
                Dragged?.Invoke(current - last);
            }

            _lastX = x ?? _lastX;
        }

        private float? PointerX(PointerEventData eventData) =>
            UIElements.TryGetPointerPoint((RectTransform)transform, eventData, out Vector2 point) ? point.x : (float?)null;
    }

    internal sealed class Tooltip {
        private const float Height = 4.4f;
        private const float HorizontalPadding = 1.6f;
        private const float FontSize = 2.9f;

        private readonly RectTransform _root;
        private readonly CurvedTextMeshPro _text;

        internal Tooltip(RectTransform parent, ScoreSaberUIMaterials materials) {
            _root = UIElements.CreateRect(parent, "Tooltip", Vector2.zero, new Vector2(Height, Height));
            _root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            _text = UIElements.CreateNumber(_root, "Text", Vector2.zero, new Vector2(Height, Height), FontSize, TextAlignmentOptions.Center);
            _text.fontStyle = FontStyles.Bold | FontStyles.Italic;
            UIElements.AddCardBackground(_root, materials, 0.8f, LeaderboardStyle.Background);
            Hide();
        }

        internal float Width => _root.sizeDelta.x;

        internal void Show(string text) {
            _root.gameObject.SetActive(true);
            _text.text = text;
            _root.sizeDelta = new Vector2(_text.GetPreferredValues(text).x + HorizontalPadding * 2f, Height);
        }

        internal void SetPosition(Vector2 position) => _root.anchoredPosition = position;

        internal void Hide() => _root.gameObject.SetActive(false);
    }

    internal sealed class StatCard {
        [UIComponent("value")]
        private readonly CurvedTextMeshPro _value = null;

        internal StatCard(string label) => Label = label;

        internal Component Card => _value.transform.parent;

        [UIValue("label")]
        private string Label { get; }

        internal void Set(string value, Color? color = null) {
            _value.text = value;
            _value.color = color ?? LeaderboardStyle.Foreground;
        }
    }

    internal sealed class StatChip {
        private const float HorizontalPadding = 0.7f;

        private readonly RectTransform _root;
        private readonly CurvedTextMeshPro _text;
        private readonly LayoutElement _layout;
        private readonly float? _fixedWidth;
        private readonly float? _maxWidth;
        private PointerTarget _pointerTarget;

        internal StatChip(RectTransform parent, string name, float height, float fontSize, float? width = null, TextAlignmentOptions alignment = TextAlignmentOptions.Center, float? maxWidth = null) {
            _fixedWidth = width;
            _maxWidth = maxWidth;
            var size = new Vector2(width ?? height, height);
            _root = UIElements.CreateRect(parent, name, Vector2.zero, size);
            _layout = _root.gameObject.AddComponent<LayoutElement>();
            _text = UIElements.CreateText(_root, "Text", Vector2.zero, size, fontSize, alignment);
            UIElements.Stretch(_text.rectTransform);
            _text.rectTransform.anchoredPosition = new Vector2(0f, fontSize * UIElements.DigitBaselineOffset);
            _text.fontStyle = FontStyles.Bold | FontStyles.Italic;
            if (maxWidth.HasValue) {
                _text.overflowMode = TextOverflowModes.Ellipsis;
            }
            SetSize(size);
        }

        internal float Width => _root.sizeDelta.x;

        internal RectTransform Root => _root;

        internal void SetLabelled(string label, string value, Color accent) {
            if (accent == LeaderboardStyle.Border) {
                Set($"<color={LeaderboardStyle.MutedHex}>{label}</color>  {value}", LeaderboardStyle.Foreground);
                return;
            }

            string valueColor = "#" + ColorUtility.ToHtmlStringRGB(accent);
            Set($"<color={LeaderboardStyle.MutedHex}>{label}</color>  <color={valueColor}>{value}</color>", accent, LeaderboardStyle.Foreground);
        }

        internal void SetPosition(Vector2 position) => _root.anchoredPosition = position;

        internal void Set(string text, Color accent, Color? textColor = null) {
            _text.text = text;
            _text.color = textColor ?? accent;
            if (_fixedWidth == null) {
                float preferred = _text.GetPreferredValues(text).x + HorizontalPadding * 2f;
                float clamped = _maxWidth.HasValue ? Mathf.Min(preferred, _maxWidth.Value) : preferred;
                SetSize(new Vector2(clamped, _root.sizeDelta.y));
            }
        }

        internal void SetHovered(Action<bool> hovered) {
            _text.raycastTarget = hovered != null;
            if (_pointerTarget == null) {
                if (hovered == null) {
                    return;
                }

                _pointerTarget = _text.gameObject.AddComponent<PointerTarget>();
            }

            _pointerTarget.Hovered = hovered;
        }

        internal void SetX(float x) => _root.anchoredPosition = new Vector2(x, _root.anchoredPosition.y);

        internal void SetActive(bool active) => _root.gameObject.SetActive(active);

        private void SetSize(Vector2 size) {
            _root.sizeDelta = size;
            _layout.preferredWidth = size.x;
            _layout.preferredHeight = size.y;
        }
    }
}
