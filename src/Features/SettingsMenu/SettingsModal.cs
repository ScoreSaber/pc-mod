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
        private static readonly PersonalBestRowMode[] PersonalBestModes = {
            PersonalBestRowMode.Always,
            PersonalBestRowMode.HideWhenListed,
            PersonalBestRowMode.Hidden
        };
        private static readonly string[] PersonalBestModeLabels = {
            "Always",
            "If unlisted",
            "Off"
        };

        public event PropertyChangedEventHandler PropertyChanged;

        private readonly SettingsService _settings;
        private readonly LudusSessionService _ludusSession;
        private readonly LeaderboardScreenSession _leaderboardSession;
        private readonly LocalPlayerPanelSession _localPlayerPanelSession;

        [UIComponent("settings-modal")]
        private readonly ModalView _modal = null;
        [UIComponent("personal-best-mode-segments")]
        private readonly TextSegmentedControl _personalBestModeSegments = null;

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
                new ElementToggle(settings, LeaderboardElement.Combo, "Combo"),
                new ElementToggle(settings, LeaderboardElement.Modifiers, "Modifiers"),
                new ElementToggle(settings, LeaderboardElement.ScoreAge, "Score age")
            };
            HeaderElementToggles = new List<object> {
                new ElementToggle(settings, LeaderboardElement.StatusChip, "Ranked status"),
                new ElementToggle(settings, LeaderboardElement.ProfileRanks, "Ranks"),
                new ElementToggle(settings, LeaderboardElement.ProfileDevices, "Your devices")
            };
        }

        internal void Show(Transform parent) {
            if (_modal == null) {
                BSMLHotReload.ParseResource(Assembly.GetExecutingAssembly(), Resource, parent.gameObject, this);
                _modal.blockerClickedEvent += Close;
                SegmentedTabs.Configure(_personalBestModeSegments, PersonalBestModeLabels, 2.75f, width: 46f, height: 5f);
            }

            SyncPersonalBestModeSelection();
            UIElements.ShowModal(_modal);
        }

        internal void Hide(bool animated = false) => UIElements.HideModal(_modal, animated);

        [UIValue("personalBestModeDescription")]
        public string PersonalBestModeDescription => ResolvePersonalBestMode() switch {
            PersonalBestRowMode.HideWhenListed => "Hide when your score is already on this page",
            PersonalBestRowMode.Hidden => "Never show your score row at the bottom",
            _ => "Always show your score row at the bottom"
        };

        [UIAction("personal-best-mode-selected")]
        private void PersonalBestModeSelected(SegmentedControl _, int index) {
            if (index < 0 || index >= PersonalBestModes.Length) {
                return;
            }

            PersonalBestRowMode mode = PersonalBestModes[index];
            _settings.Current.personalBestRowMode = mode;
            if (mode == PersonalBestRowMode.Hidden) {
                _settings.Current.hiddenLeaderboardElements.Add(LeaderboardElement.PersonalBest);
            } else {
                _settings.Current.hiddenLeaderboardElements.Remove(LeaderboardElement.PersonalBest);
            }

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PersonalBestModeDescription)));
        }

        private PersonalBestRowMode ResolvePersonalBestMode() {
            if (!_settings.Current.Shows(LeaderboardElement.PersonalBest)) {
                return PersonalBestRowMode.Hidden;
            }

            return _settings.Current.personalBestRowMode;
        }

        private void SyncPersonalBestModeSelection() {
            PersonalBestRowMode mode = ResolvePersonalBestMode();
            if (_personalBestModeSegments != null && _personalBestModeSegments.cells != null) {
                int index = System.Array.IndexOf(PersonalBestModes, mode);
                if (index >= 0 && index < _personalBestModeSegments.cells.Count) {
                    _personalBestModeSegments.SelectCellWithNumber(index);
                }
            }

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PersonalBestModeDescription)));
        }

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

        [UIValue("showPPPredictor")]
        public bool ShowPPPredictor {
            get => _settings.Current.showPPPredictor;
            set => _settings.Current.showPPPredictor = value;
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

        [UIValue("shareCustomSabers")]
        public bool ShareCustomSabers {
            get => _settings.Current.shareCustomSabers;
            set => _settings.Current.shareCustomSabers = value;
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
