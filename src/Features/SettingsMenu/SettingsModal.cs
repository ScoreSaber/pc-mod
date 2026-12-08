using BeatSaberMarkupLanguage.Attributes;
using HMUI;
using ScoreSaber.Core.Configuration;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Features.Leaderboards.Services;
using ScoreSaber.Features.Leaderboards.UI;
using ScoreSaber.Features.Live.Ludus.Services;
using ScoreSaber.Features.Players.Services;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using UnityEngine;

namespace ScoreSaber.Features.SettingsMenu {
    internal sealed partial class SettingsModal : INotifyPropertyChanged {
        private const string Resource = "ScoreSaber.Features.SettingsMenu.SettingsModal.bsml";

        public event PropertyChangedEventHandler PropertyChanged;

        private readonly SettingsService _settings;
        private readonly LudusSessionService _ludusSession;
        private readonly LeaderboardScreenSession _leaderboardSession;
        private readonly LocalPlayerPanelSession _localPlayerPanelSession;

        [UIComponent("settings-modal")]
        private readonly ModalView _modal = null;

        public SettingsModal(SettingsService settings, LudusSessionService ludusSession, LeaderboardScreenSession leaderboardSession, LocalPlayerPanelSession localPlayerPanelSession) {
            _settings = settings;
            _ludusSession = ludusSession;
            _leaderboardSession = leaderboardSession;
            _localPlayerPanelSession = localPlayerPanelSession;
            RowElementToggles = new List<object> {
                new ElementToggle(settings, LeaderboardElement.Flags, "Flags"),
                new ElementToggle(settings, LeaderboardElement.Avatars, "Avatars"),
                new ElementToggle(settings, LeaderboardElement.Devices, "Devices"),
                new ElementToggle(settings, LeaderboardElement.Score, "Score"),
                new ElementToggle(settings, LeaderboardElement.Accuracy, "Accuracy"),
                new ElementToggle(settings, LeaderboardElement.PP, "PP"),
                new ElementToggle(settings, LeaderboardElement.Combo, "Combo")
            };
            HeaderElementToggles = new List<object> {
                new ElementToggle(settings, LeaderboardElement.StatusChip, "Ranked status"),
                new ElementToggle(settings, LeaderboardElement.PersonalBest, "Your score row"),
                new ElementToggle(settings, LeaderboardElement.ProfileRanks, "Ranks"),
                new ElementToggle(settings, LeaderboardElement.ProfileDevices, "Your devices"),
                new ElementToggle(settings, LeaderboardElement.ProfileFollowers, "Followers"),
                new ElementToggle(settings, LeaderboardElement.ProfileBadges, "Badges")
            };
        }

        internal void Show(Transform parent) {
            if (_modal == null) {
                BSMLHotReload.ParseResource(Assembly.GetExecutingAssembly(), Resource, parent.gameObject, this);
                _modal.blockerClickedEvent += Close;
            }

            UIElements.ShowModal(_modal);
        }

        internal void Hide(bool animated = false) => _modal?.Hide(animated);

        [UIAction("close")]
        private void Close() {
            _modal.Hide(true);
            _settings.Save();
            _leaderboardSession.RefreshFromFirstPage();
            _localPlayerPanelSession.ApplyCurrentSettings();
        }

        [UIValue("row-element-toggles")]
        private List<object> RowElementToggles { get; }

        [UIValue("header-element-toggles")]
        private List<object> HeaderElementToggles { get; }

        [UIValue("showLocalPlayerRank")]
        public bool ShowLocalPlayerRank {
            get => _settings.Current.showLocalPlayerRank;
            set => _settings.Current.showLocalPlayerRank = value;
        }

        [UIValue("hideNAScores")]
        public bool HideNAScores {
            get => _settings.Current.hideNAScoresFromLeaderboard;
            set => _settings.Current.hideNAScoresFromLeaderboard = value;
        }

        [UIValue("locationFilterMode")]
        public string LocationFilterMode {
            get => _settings.Current.locationFilterMode;
            set => _settings.Current.locationFilterMode = value;
        }

        [UIValue("enableCountryLeaderboards")]
        public bool EnableCountryLeaderboards {
            get => _settings.Current.enableCountryLeaderboards;
            set => _settings.Current.enableCountryLeaderboards = value;
        }

        [UIValue("publicLivePresenceEnabled")]
        public bool PublicLivePresenceEnabled {
            get => !_settings.Current.publicLivePresenceOptOut;
            set {
                bool optOut = !value;
                if (_settings.Current.publicLivePresenceOptOut == optOut) {
                    return;
                }

                _settings.Current.publicLivePresenceOptOut = optOut;
                _ludusSession.ApplyPublicLivePresencePreference();
            }
        }

        [UIValue("liveChatOverlayEnabled")]
        public bool LiveChatOverlayEnabled {
            get => _settings.Current.liveChatOverlayEnabled;
            set => _settings.Current.liveChatOverlayEnabled = value;
        }

        [UIValue("liveChatOverlayAlwaysShow")]
        public bool LiveChatOverlayAlwaysShow {
            get => _settings.Current.liveChatOverlayAlwaysShow;
            set => _settings.Current.liveChatOverlayAlwaysShow = value;
        }

        [UIValue("liveChatOverlayGameplayEnabled")]
        public bool LiveChatOverlayGameplayEnabled {
            get => _settings.Current.liveChatOverlayGameplayEnabled;
            set => _settings.Current.liveChatOverlayGameplayEnabled = value;
        }

        [UIValue("liveChatOverlayScale")]
        public float LiveChatOverlayScale {
            get => _settings.Current.liveChatOverlayScale;
            set => _settings.Current.liveChatOverlayScale = Mathf.Clamp(value, 0.85f, 1.75f);
        }

        [UIValue("liveChatOverlayTextScale")]
        public float LiveChatOverlayTextScale {
            get => _settings.Current.liveChatOverlayTextScale;
            set => _settings.Current.liveChatOverlayTextScale = Mathf.Clamp(value, 0.9f, 1.8f);
        }

        [UIValue("shareHsvProfiles")]
        public bool ShareHsvProfiles {
            get => _settings.Current.shareHsvProfiles;
            set {
                if (_settings.Current.shareHsvProfiles == value) {
                    return;
                }

                _settings.Current.shareHsvProfiles = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShareHsvProfiles)));
            }
        }

        [UIValue("locationFilterOptions")]
        public List<object> LocationFilterOptions { get; } = new List<object> {
            "Country",
            "Region"
        };

        [UIValue("saveLocalReplays")]
        public bool SaveLocalReplays {
            get => _settings.Current.saveLocalReplays;
            set => _settings.Current.saveLocalReplays = value;
        }

        [UIValue("replayCameraSmoothing")]
        public bool ReplayCameraSmoothing {
            get => _settings.Current.replayCameraSmoothing;
            set => _settings.Current.replayCameraSmoothing = value;
        }

        [UIValue("replayOverrideHandedness")]
        public bool ReplayOverrideHandedness {
            get => _settings.Current.replayOverrideHandedness;
            set => _settings.Current.replayOverrideHandedness = value;
        }

        [UIValue("useRecordedPlayerSettings")]
        public bool UseRecordedPlayerSettings {
            get => _settings.Current.useRecordedPlayerSettings;
            set => _settings.Current.useRecordedPlayerSettings = value;
        }

        [UIValue("replayCameraFOV")]
        public float ReplayCameraFOV {
            get => _settings.Current.replayCameraFOV;
            set => _settings.Current.replayCameraFOV = value;
        }

        [UIValue("currentXValueRotation")]
        public float CurrentXValueRotation {
            get => _settings.Current.replayCameraXRotation;
            set => _settings.Current.replayCameraXRotation = value;
        }

        [UIValue("currentYValueRotation")]
        public float CurrentYValueRotation {
            get => _settings.Current.replayCameraYRotation;
            set => _settings.Current.replayCameraYRotation = value;
        }

        [UIValue("currentZValueRotation")]
        public float CurrentZValueRotation {
            get => _settings.Current.replayCameraZRotation;
            set => _settings.Current.replayCameraZRotation = value;
        }

        [UIValue("currentXValueOffset")]
        public float CurrentXValueOffset {
            get => _settings.Current.replayCameraXOffset;
            set => _settings.Current.replayCameraXOffset = value;
        }

        [UIValue("currentYValueOffset")]
        public float CurrentYValueOffset {
            get => _settings.Current.replayCameraYOffset;
            set => _settings.Current.replayCameraYOffset = value;
        }

        [UIValue("currentZValueOffset")]
        public float CurrentZValueOffset {
            get => _settings.Current.replayCameraZOffset;
            set => _settings.Current.replayCameraZOffset = value;
        }

        private sealed class ElementToggle {
            private readonly SettingsService _settings;
            private readonly LeaderboardElement _element;

            internal ElementToggle(SettingsService settings, LeaderboardElement element, string label) {
                _settings = settings;
                _element = element;
                Label = label;
            }

            [UIValue("label")]
            private string Label { get; }

            [UIValue("shown")]
            private bool Shown {
                get => _settings.Current.Shows(_element);
                set {
                    if (value) {
                        _settings.Current.hiddenLeaderboardElements.Remove(_element);
                    } else {
                        _settings.Current.hiddenLeaderboardElements.Add(_element);
                    }
                }
            }
        }
    }
}
