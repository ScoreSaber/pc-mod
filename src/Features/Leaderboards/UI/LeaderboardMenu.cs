using BeatSaberMarkupLanguage.Attributes;
using HMUI;
using ScoreSaber.Core.Presentation;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace ScoreSaber.Features.Leaderboards.UI {
    internal sealed class LeaderboardMenu {
        private const string Resource = "ScoreSaber.Features.Leaderboards.UI.LeaderboardMenu.bsml";
        private const float ItemHeight = 5.6f;
        private const float ItemSpacing = 0.8f;
        private const float Padding = 2f;
        private const float ButtonOverlap = 4f;
        private const float DepthBiasZ = -0.1f;
        private const int SortingOrder = 10;

        private readonly UIAnimator _animator;
        private readonly MenuItem _compete;
        private readonly MenuItem[] _items;

        [UIComponent("menu-modal")]
        private readonly ModalView _modal = null;

        internal event Action ProfileSelected;
        internal event Action RankingsSelected;
        internal event Action CompeteSelected;
        internal event Action SettingsSelected;
        internal event Action AboutSelected;

        public LeaderboardMenu(UIAnimator animator) {
            _animator = animator;
            _compete = new MenuItem("Compete", "ScoreSaber.Resources.light-sabers.png", Choose(() => CompeteSelected), tinted: false);
            _items = new[] {
                new MenuItem("My profile", "#PlayerIcon", Choose(() => ProfileSelected)),
                new MenuItem("Rankings", "#GlobalIcon", Choose(() => RankingsSelected)),
                _compete,
                new MenuItem("Settings", "#SettingsIcon", Choose(() => SettingsSelected)),
                new MenuItem("About", "ScoreSaber.Resources.info.png", Choose(() => AboutSelected))
            };
        }

        [UIValue("items")]
        private List<object> Items => new List<object>(_items);

        internal void Show(RectTransform button, bool competeVisible) {
            RectTransform parent = (RectTransform)button.GetComponentInParent<ViewController>().transform;
            if (_modal == null) {
                BSMLHotReload.ParseResource(Assembly.GetExecutingAssembly(), Resource, parent.gameObject, this);
                foreach (MenuItem item in _items) {
                    item.DisableChildRaycasts();
                }
            }

            _compete.Visible = competeVisible;
            MenuItem[] visible = _items.Where(item => item.Visible).ToArray();
            int count = visible.Length;
            var rect = (RectTransform)_modal.transform;
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, Padding * 2f + count * ItemHeight + (count - 1) * ItemSpacing);

            UIElements.ShowModal(_modal, animated: true, moveToCenter: false, minSortingOrder: SortingOrder, position: () => {
                var corners = new Vector3[4];
                button.GetWorldCorners(corners);
                Vector3 buttonBottomRight = rect.parent.InverseTransformPoint(corners[3]);
                rect.pivot = Vector2.one;
                rect.localPosition = new Vector3(buttonBottomRight.x, buttonBottomRight.y + ButtonOverlap, DepthBiasZ);
            });

            _animator.SettleAll(visible.Select(item => item.Row).ToArray(), 0.04f, 0.035f);
        }

        internal void Hide(bool animated = false) => UIElements.HideModal(_modal, animated);

        private Action Choose(Func<Action> selected) => () => {
            UIElements.HideModal(_modal);
            selected()?.Invoke();
        };

        private sealed class MenuItem : INotifyPropertyChanged {
            private static readonly string RowHighlightColor = "#" + ColorUtility.ToHtmlStringRGBA(LeaderboardStyle.WithAlpha(LeaderboardStyle.Primary, 0.16f));
            private static readonly string MutedColor = "#" + ColorUtility.ToHtmlStringRGBA(LeaderboardStyle.Muted);
            private static readonly string WhiteColor = "#" + ColorUtility.ToHtmlStringRGBA(Color.white);

            [UIComponent("row")]
            private readonly RectTransform _row = null;

            private readonly Action _clicked;
            private bool _visible = true;

            public event PropertyChangedEventHandler PropertyChanged;

            internal MenuItem(string label, string icon, Action clicked, bool tinted = true) {
                Label = label;
                Icon = icon;
                IconColor = tinted ? MutedColor : WhiteColor;
                _clicked = clicked;
            }

            [UIValue("label")]
            private string Label { get; }

            [UIValue("icon")]
            private string Icon { get; }

            [UIValue("icon-color")]
            private string IconColor { get; }

            [UIValue("row-highlight")]
            private string RowHighlight => RowHighlightColor;

            [UIValue("visible")]
            internal bool Visible {
                get => _visible;
                set {
                    _visible = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Visible)));
                }
            }

            [UIAction("clicked")]
            private void Clicked() => _clicked();

            internal void DisableChildRaycasts() {
                if (_row == null) {
                    return;
                }

                foreach (Graphic graphic in _row.GetComponentsInChildren<Graphic>(true)) {
                    if (graphic.transform != _row) {
                        graphic.raycastTarget = false;
                    }
                }
            }

            internal UnityEngine.Component Row => _row;
        }
    }
}
