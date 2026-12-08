using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using HMUI;
using ScoreSaber.Core.Presentation;
using System;
using UnityEngine;

namespace ScoreSaber.Features.Leaderboards.UI {
    internal sealed class FilterPill<TKey> {
        [UIComponent("pill")]
        private readonly ClickableImage _pill = null;
        [UIComponent("icon")]
        private readonly ImageView _icon = null;
        [UIComponent("label")]
        private readonly CurvedTextMeshPro _label = null;

        private readonly Action<TKey> _selected;
        private ScoreSaberUIMaterials _materials;
        private bool? _isSelected;

        internal FilterPill(TKey key, string label, string icon, float width, Action<TKey> selected) {
            Key = key;
            Label = label;
            Icon = icon;
            Width = width;
            _selected = selected;
        }

        internal TKey Key { get; }

        [UIValue("label")]
        private string Label { get; }

        [UIValue("icon")]
        private string Icon { get; }

        [UIValue("width")]
        private float Width { get; }

        [UIAction("clicked")]
        private void Clicked() => _selected(Key);

        internal void Configure(ScoreSaberUIMaterials materials) {
            _materials = materials;
            _isSelected = null;
        }

        internal void SetSelected(bool selected) {
            if (_isSelected == selected) {
                return;
            }

            _isSelected = selected;
            if (selected) {
                _materials.ConfigureRoundedRect(_pill);
            } else {
                _materials.ConfigureOutlinedRect(_pill);
            }

            Color content = selected ? LeaderboardStyle.Background : LeaderboardStyle.Foreground;
            _pill.DefaultColor = selected ? LeaderboardStyle.Primary : LeaderboardStyle.Control;
            _pill.HighlightColor = LeaderboardStyle.Primary;
            _label.color = content;
            _icon.color = content;
        }
    }
}
