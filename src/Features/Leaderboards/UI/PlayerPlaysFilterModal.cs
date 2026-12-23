using BeatSaberMarkupLanguage.Attributes;
using HMUI;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.Leaderboards.Services;
using System.ComponentModel;
using System.Reflection;
using UnityEngine;

namespace ScoreSaber.Features.Leaderboards.UI {
    internal sealed class PlayerPlaysFilterModal : INotifyPropertyChanged {
        private const string Resource = "ScoreSaber.Features.Leaderboards.UI.PlayerPlaysFilterModal.bsml";

        public event PropertyChangedEventHandler PropertyChanged;

        private readonly LeaderboardScreenSession _leaderboardSession;

        [UIComponent("plays-filter-modal")]
        private readonly ModalView _modal = null;

        public PlayerPlaysFilterModal(LeaderboardScreenSession leaderboardSession) {
            _leaderboardSession = leaderboardSession;
        }

        internal void Show(Transform parent) {
            if (_modal == null) {
                BSMLHotReload.ParseResource(Assembly.GetExecutingAssembly(), Resource, parent.gameObject, this);
            }

            NotifyFilterProperties();
            UIElements.ShowModal(_modal);
        }

        internal void Hide(bool animated = false) => UIElements.HideModal(_modal, animated);

        [UIAction("close")]
        private void Close() => _modal?.Hide(true);

        [UIValue("show-clears")]
        public bool ShowClears {
            get => _leaderboardSession.PlayerPlaysOptions.Filter.Clears;
            set => UpdateFilter(_leaderboardSession.PlayerPlaysOptions.Filter.With(clears: value), nameof(ShowClears));
        }

        [UIValue("show-restarts")]
        public bool ShowRestarts {
            get => _leaderboardSession.PlayerPlaysOptions.Filter.Restarts;
            set => UpdateFilter(_leaderboardSession.PlayerPlaysOptions.Filter.With(restarts: value), nameof(ShowRestarts));
        }

        [UIValue("show-quits")]
        public bool ShowQuits {
            get => _leaderboardSession.PlayerPlaysOptions.Filter.Quits;
            set => UpdateFilter(_leaderboardSession.PlayerPlaysOptions.Filter.With(quits: value), nameof(ShowQuits));
        }

        [UIValue("show-fails")]
        public bool ShowFails {
            get => _leaderboardSession.PlayerPlaysOptions.Filter.Fails;
            set => UpdateFilter(_leaderboardSession.PlayerPlaysOptions.Filter.With(fails: value), nameof(ShowFails));
        }

        private void UpdateFilter(PlayerPlaysFilter next, string propertyName) {
            _leaderboardSession.SetPlayerPlaysFilter(next);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private void NotifyFilterProperties() {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowClears)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowRestarts)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowQuits)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowFails)));
        }
    }
}
