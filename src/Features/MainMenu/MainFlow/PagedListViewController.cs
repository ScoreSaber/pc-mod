using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using BeatSaberMarkupLanguage.ViewControllers;
using HMUI;
using ScoreSaber.Core;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Features.Leaderboards.UI;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace ScoreSaber.Features.MainMenu.MainFlow {
    internal abstract class PagedListViewController<TItem, TRow> : BSMLAutomaticViewController where TRow : MonoBehaviour, IRecycledRow {
        protected enum ListStatus {
            Loading,
            Loaded,
            Empty,
            Error
        }

        protected static readonly Vector2 RevealFromBelow = new Vector2(0f, -1.6f);

        private CancellationTokenSource _refreshCancellation;
        private ListStatus _status = ListStatus.Loading;

        protected UIAnimator Animator { get; set; }
        protected RecycledRowTableSource<TItem, TRow> TableSource { get; private set; }
        protected ListStatus Status => _status;
        protected int Page { get; set; } = 1;
        protected int TotalPages { get; set; }

        protected abstract CustomCellListTableData ListComponent { get; }
        protected abstract string EmptyMessage { get; }
        protected abstract string ErrorMessage { get; }
        protected abstract string LoadErrorLogPrefix { get; }

        [UIValue("list-active")]
        protected bool ListActive => _status == ListStatus.Loaded;

        [UIValue("loading-active")]
        protected bool LoadingActive => _status == ListStatus.Loading;

        [UIValue("message-active")]
        protected bool MessageActive => _status == ListStatus.Empty || _status == ListStatus.Error;

        [UIValue("message-text")]
        protected string MessageText => _status == ListStatus.Error ? ErrorMessage : EmptyMessage;

        [UIValue("previous-page-enabled")]
        protected bool PreviousPageEnabled => CanMove(-1);

        [UIValue("next-page-enabled")]
        protected bool NextPageEnabled => CanMove(1);

        [UIAction("previous-page")]
        protected void PreviousPage() => MovePage(-1);

        [UIAction("next-page")]
        protected void NextPage() => MovePage(1);

        protected void InitializeList(float rowHeight, Action<TRow> initializeRow, Action<TRow, TItem> bindRow) {
            TableSource = new RecycledRowTableSource<TItem, TRow>(rowHeight, initializeRow, bindRow);
            TableView tableView = ListComponent.GetTableView();
            tableView.selectionType = TableViewSelectionType.None;
            tableView.SetDataSource(TableSource, true);
        }

        protected abstract Task<(IReadOnlyList<TItem> Items, int TotalPages)> FetchPage(CancellationToken cancellationToken);

        protected virtual bool CanMove(int delta) => _status != ListStatus.Loading && (delta < 0 ? Page > 1 : Page < TotalPages);

        protected void MovePage(int delta) {
            if (!CanMove(delta)) {
                return;
            }

            Page += delta;
            Refresh(new Vector2(0f, delta > 0 ? -1.6f : 1.6f)).RunTask();
        }

        protected async Task Refresh(Vector2 revealFrom) {
            CancelRefresh();
            _refreshCancellation = new CancellationTokenSource();
            CancellationToken cancellationToken = _refreshCancellation.Token;
            SetStatus(ListStatus.Loading);

            try {
                (IReadOnlyList<TItem> items, int totalPages) = await FetchPage(cancellationToken);
                if (cancellationToken.IsCancellationRequested) {
                    return;
                }

                TotalPages = totalPages;
                TableSource.Items = items;
                SetStatus(items.Count > 0 ? ListStatus.Loaded : ListStatus.Empty);
                TableView table = ListComponent.GetTableView();
                table.ReloadData();
                table.Reveal(Animator, revealFrom);
            } catch (Exception) when (cancellationToken.IsCancellationRequested) {
            } catch (OperationCanceledException) {
            } catch (Exception ex) {
                Plugin.Log.Error($"{LoadErrorLogPrefix}: {ex}");
                if (!cancellationToken.IsCancellationRequested) {
                    SetStatus(ListStatus.Error);
                }
            }
        }

        protected void SetStatus(ListStatus status) {
            _status = status;
            NotifyPropertyChanged(nameof(ListActive));
            NotifyPropertyChanged(nameof(LoadingActive));
            NotifyPropertyChanged(nameof(MessageActive));
            NotifyPropertyChanged(nameof(MessageText));
            NotifyPropertyChanged(nameof(PreviousPageEnabled));
            NotifyPropertyChanged(nameof(NextPageEnabled));
        }

        protected void CancelRefresh() {
            _refreshCancellation?.Cancel();
            _refreshCancellation?.Dispose();
            _refreshCancellation = null;
        }

        protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling) {
            CancelRefresh();
            base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
        }

        protected override void OnDestroy() {
            CancelRefresh();
            base.OnDestroy();
        }
    }
}
