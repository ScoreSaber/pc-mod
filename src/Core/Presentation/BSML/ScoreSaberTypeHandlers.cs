using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Parser;
using BeatSaberMarkupLanguage.TypeHandlers;
using HMUI;
using ScoreSaber.Features.Leaderboards.UI;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ScoreSaber.Core.Presentation.BSML {
    [ComponentHandler(typeof(ImageView))]
    internal sealed class ScoreSaberImageHandler : TypeHandler<ImageView> {
        private readonly ScoreSaberUIMaterials _materials;

        internal ScoreSaberImageHandler(ScoreSaberUIMaterials materials) {
            _materials = materials;
        }

        public override Dictionary<string, string[]> Props => new Dictionary<string, string[]> {
            { "ssShape", new[] { "ss-shape" } },
            { "ssSkew", new[] { "ss-skew" } },
            { "ssOutlineColor", new[] { "ss-outline-color" } }
        };

        public override Dictionary<string, Action<ImageView, string>> Setters => new Dictionary<string, Action<ImageView, string>>();

        public override void HandleType(BSMLParser.ComponentTypeWithData componentType, BSMLParserParams parserParams) {
            base.HandleType(componentType, parserParams);
#if BEAT_SABER_1_29_0 || BEAT_SABER_1_37_1
            var image = (ImageView)componentType.component;
            Dictionary<string, string> data = componentType.data;
#else
            var image = (ImageView)componentType.Component;
            Dictionary<string, string> data = componentType.Data;
#endif
            if (data.TryGetValue("ssShape", out string shape)) {
                ApplyShape(image, shape);
            }

            if (data.TryGetValue("ssSkew", out string skewValue)) {
                UIElements.Skew(image, Parse.Bool(skewValue) ? UIElements.DefaultSkew : 0f);
            }

            if (data.TryGetValue("ssOutlineColor", out string outlineColorText) && BsmlExtensions.TryParseColor(outlineColorText, out Color outlineColor)) {
                Outline outline = image.GetComponent<Outline>() ?? image.gameObject.AddComponent<Outline>();
                outline.effectColor = outlineColor;
                outline.effectDistance = new Vector2(0.16f, -0.16f);
                outline.useGraphicAlpha = false;
            }
        }

        private void ApplyShape(ImageView image, string shape) {
            switch (shape) {
                case "rounded":
                    _materials.ConfigureRoundedRect(image);
                    UIElements.Skew(image);
                    break;
                case "outlined":
                    _materials.ConfigureOutlinedRect(image);
                    break;
                case "rank-card":
                    _materials.ConfigureRankCard(image);
                    UIElements.Skew(image);
                    break;
                case "capsule": {
                    float height = image.GetComponent<LayoutElement>()?.preferredHeight ?? 4f;
                    _materials.ConfigureRoundedRect(image, ScoreSaberUIMaterials.CapsuleRadius(height));
                    break;
                }
                case "round-edge":
                    image.material = _materials.RoundedImageMaterial;
                    break;
            }
        }
    }

    [ComponentHandler(typeof(CurvedTextMeshPro))]
    internal sealed class ScoreSaberTextHandler : TypeHandler<CurvedTextMeshPro> {
        public override Dictionary<string, string[]> Props => new Dictionary<string, string[]> {
            { "ssPrefWidth", new[] { "ss-pref-width" } },
            { "ssPrefHeight", new[] { "ss-pref-height" } },
            { "ssAutoSize", new[] { "ss-auto-size" } },
            { "ssFontMin", new[] { "ss-font-min" } },
            { "ssFontMax", new[] { "ss-font-max" } }
        };

        public override Dictionary<string, Action<CurvedTextMeshPro, string>> Setters => new Dictionary<string, Action<CurvedTextMeshPro, string>> {
            { "ssPrefWidth", (text, value) => GetLayout(text).preferredWidth = Parse.Float(value) },
            { "ssPrefHeight", (text, value) => GetLayout(text).preferredHeight = Parse.Float(value) },
            { "ssAutoSize", (text, value) => text.enableAutoSizing = Parse.Bool(value) },
            { "ssFontMin", (text, value) => text.fontSizeMin = Parse.Float(value) },
            { "ssFontMax", (text, value) => text.fontSizeMax = Parse.Float(value) }
        };

        private static LayoutElement GetLayout(CurvedTextMeshPro text) =>
            text.GetComponent<LayoutElement>() ?? text.gameObject.AddComponent<LayoutElement>();
    }

    [ComponentHandler(typeof(ScoreSaberGrid))]
    internal sealed class ScoreSaberGridHandler : TypeHandler<ScoreSaberGrid> {
        public override Dictionary<string, string[]> Props => new Dictionary<string, string[]> {
            { "columns", new[] { "columns" } }
        };

        public override Dictionary<string, Action<ScoreSaberGrid, string>> Setters => new Dictionary<string, Action<ScoreSaberGrid, string>> {
            {
                "columns",
                (grid, value) => {
                    GridLayoutGroup layout = grid.GetComponent<GridLayoutGroup>();
                    layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                    layout.constraintCount = Parse.Int(value);
                }
            }
        };
    }

    [ComponentHandler(typeof(ScoreSaberButton))]
    internal sealed class ScoreSaberButtonHandler : TypeHandler<ScoreSaberButton> {
        private readonly ScoreSaberUIMaterials _materials;

        internal ScoreSaberButtonHandler(ScoreSaberUIMaterials materials) {
            _materials = materials;
        }

        public override Dictionary<string, string[]> Props => new Dictionary<string, string[]> {
            { "text", new[] { "text" } },
            { "icon", new[] { "icon" } },
            { "iconSize", new[] { "icon-size" } },
            { "fontSize", new[] { "font-size" } },
            { "textAlign", new[] { "text-align" } },
            { "textColor", new[] { "text-color" } },
            { "iconColor", new[] { "icon-color" } },
            { "spacing", new[] { "spacing" } },
            { "variant", new[] { "variant" } },
            { "radius", new[] { "radius" } }
        };

        public override Dictionary<string, Action<ScoreSaberButton, string>> Setters => new Dictionary<string, Action<ScoreSaberButton, string>> {
            { "text", (button, value) => button.ApplyText(value) },
            { "icon", (button, value) => button.ApplyIcon(value) },
            {
                "iconSize",
                (button, value) => {
                    float size = Parse.Float(value);
                    button.IconLayout.preferredWidth = size;
                    button.IconLayout.preferredHeight = size;
                }
            },
            { "fontSize", (button, value) => button.Label.fontSize = Parse.Float(value) },
            {
                "textAlign",
                (button, value) => {
                    button.HasCustomAlignment = true;
                    button.Label.alignment = (TextAlignmentOptions)Enum.Parse(typeof(TextAlignmentOptions), value);
                }
            },
            {
                "textColor",
                (button, value) => {
                    if (BsmlExtensions.TryParseColor(value, out Color color)) {
                        button.Label.color = color;
                    }
                }
            },
            {
                "iconColor",
                (button, value) => {
                    if (BsmlExtensions.TryParseColor(value, out Color color)) {
                        button.Icon.color = color;
                    }
                }
            },
            { "spacing", (button, value) => button.Content.spacing = Parse.Float(value) }
        };

        public override void HandleType(BSMLParser.ComponentTypeWithData componentType, BSMLParserParams parserParams) {
            base.HandleType(componentType, parserParams);
#if BEAT_SABER_1_29_0 || BEAT_SABER_1_37_1
            var button = (ScoreSaberButton)componentType.component;
            Dictionary<string, string> data = componentType.data;
#else
            var button = (ScoreSaberButton)componentType.Component;
            Dictionary<string, string> data = componentType.Data;
#endif
            bool hasVariant = data.TryGetValue("variant", out string variant);
            bool hasRadius = data.TryGetValue("radius", out string radiusText);
            if (!hasRadius) {
                UIElements.Skew(button.Background);
                UIElements.Skew(button.Icon);
                button.Label.fontStyle = FontStyles.Bold | FontStyles.Italic;
            }

            if (!hasVariant && !hasRadius) {
                return;
            }

            float? radius = hasRadius ? Parse.Float(radiusText) : (float?)null;
            switch (variant ?? "outlined") {
                case "filled":
                    if (radius.HasValue) {
                        _materials.ConfigureRoundedRect(button.Background, radius.Value);
                    } else {
                        _materials.ConfigureRoundedRect(button.Background);
                    }
                    break;
                case "outlined":
                    if (radius.HasValue) {
                        _materials.ConfigureOutlinedRect(button.Background, radius.Value);
                    } else {
                        _materials.ConfigureOutlinedRect(button.Background);
                    }
                    break;
            }
        }
    }
}
