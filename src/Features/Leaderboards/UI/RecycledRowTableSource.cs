using HMUI;
using ScoreSaber.Core.Presentation;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScoreSaber.Features.Leaderboards.UI {
    internal interface IRecycledRow {
        RectTransform Content { get; }

        void Clear();
    }

    internal abstract class RecycledRowView : MonoBehaviour, IRecycledRow {
        private UIAnimator _animator;
        private ImageView _background;

        public RectTransform Content { get; private set; }

        protected UIAnimator Animator => _animator;
        protected ImageView Background => _background;

        protected RectTransform InitializeContent(UIAnimator animator) {
            _animator = animator;
            var root = (RectTransform)transform;
            UIElements.Stretch(root);
            Content = UIElements.CreateFreeRect(root, "Content");
            return Content;
        }

        protected ImageView InitializeHoverBackground(ScoreSaberUIMaterials materials, float insetX = 1.1f) {
            _background = UIElements.CreateImage(Content, "Background", Vector2.zero, Vector2.zero);
            materials.ConfigureRoundedRect(_background);
            UIElements.Skew(_background);
            UIElements.Stretch(_background.rectTransform, insetX, 0.4f);
            _background.color = Color.clear;
            _background.raycastTarget = true;
            return _background;
        }

        protected void ResetBackground(Color color) {
            if (_background != null) {
                _animator?.Kill(_background, "color");
                _background.color = color;
            }
        }

        public virtual void Clear() {
            if (_background != null) {
                _animator?.Kill(_background, "color");
            }

            if (Content != null) {
                _animator?.ResetAppear(Content);
            }
        }
    }

    internal static class TableReveal {
        internal static int Reveal(this TableView table, UIAnimator animator, Vector2 offset) {
            RectTransform[] rows = table.visibleCells
                .OrderBy(cell => cell.idx)
                .OfType<RecycledRowCell>()
                .Select(cell => cell.Row.Content)
                .ToArray();
            for (int i = 0; i < rows.Length; i++) {
                animator.Appear(rows[i], offset, UIAnimator.Standard, i * UIAnimator.Step);
            }

            return rows.Length;
        }
    }

    internal sealed class RecycledRowTableSource<TItem, TRow> : TableView.IDataSource where TRow : MonoBehaviour, IRecycledRow {
        private readonly string _reuseIdentifier = "ScoreSaber" + typeof(TRow).Name;
        private readonly float _rowHeight;
        private readonly Action<TRow> _initialize;
        private readonly Action<TRow, TItem, int> _bind;

        internal IReadOnlyList<TItem> Items { get; set; } = Array.Empty<TItem>();

        internal RecycledRowTableSource(float rowHeight, Action<TRow> initialize, Action<TRow, TItem> bind)
            : this(rowHeight, initialize, (row, item, _) => bind(row, item)) {
        }

        internal RecycledRowTableSource(float rowHeight, Action<TRow> initialize, Action<TRow, TItem, int> bind) {
            _rowHeight = rowHeight;
            _initialize = initialize;
            _bind = bind;
        }

        public int NumberOfCells() => Items.Count;

        public float CellSize() => _rowHeight;

        public float CellSize(int index) => _rowHeight;

        public TableCell CellForIdx(TableView tableView, int index) {
            if (!(tableView.DequeueReusableCellForIdentifier(_reuseIdentifier) is RecycledRowCell cell)) {
                cell = new GameObject(_reuseIdentifier) { layer = 5 }.AddComponent<RecycledRowCell>();
                cell.reuseIdentifier = _reuseIdentifier;
                cell.interactable = false;
                cell.transform.SetParent(tableView.contentTransform, false);
                TRow row = cell.gameObject.AddComponent<TRow>();
                cell.Row = row;
                _initialize(row);
            }

            _bind((TRow)cell.Row, Items[index], index);
            return cell;
        }
    }

    internal sealed class RecycledRowCell : TableCell {
        internal IRecycledRow Row { get; set; }

        protected override void WasPreparedForReuse() {
            Row.Clear();
            base.WasPreparedForReuse();
        }
    }
}
