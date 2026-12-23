using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScoreSaber.Core.Configuration {
    internal class Settings {
        public bool pinDesktopReplayUI { get; set; } = false;

        public int fileVersion { get; set; }
        public HashSet<string> ppv3Players { get; } = new HashSet<string>();
        public HashSet<string> mainRealmPlayers { get; } = new HashSet<string>();
        public bool disableScoreSaber { get; set; }
        public bool showLocalPlayerRank { get; set; }
        [JsonConverter(typeof(LeaderboardElementSetConverter))]
        public HashSet<LeaderboardElement> hiddenLeaderboardElements { get; set; }
        [JsonConverter(typeof(StringEnumConverter))]
        public PersonalBestRowMode personalBestRowMode { get; set; } = PersonalBestRowMode.Always;
        private bool? _legacyShowScorePP;
        [JsonProperty("showScorePP")]
        private bool? legacyShowScorePP { set => _legacyShowScorePP = value; }
        public bool showStatusText { get; set; }
        public bool showPPPredictor { get; set; }
        public string dismissedUpdateVersion { get; set; }
        public bool saveLocalReplays { get; set; }
        public bool enableCountryLeaderboards { get; set; }
        public string locationFilterMode { get; set; }
        public bool replayCameraSmoothing { get; set; }
        public bool replayOverrideHandedness { get; set; }
        public bool useRecordedPlayerSettings { get; set; }
        public bool shareHsvProfiles { get; set; } = true;
        public bool shareCustomSabers { get; set; } = false;
        public bool publicLivePresenceOptOut { get; set; } = false;
        public bool liveChatOverlayEnabled { get; set; } = true;
        public bool liveChatOverlayAlwaysShow { get; set; } = false;
        public bool liveChatOverlayGameplayEnabled { get; set; } = true;
        public float liveChatOverlayScale { get; set; } = 1.15f;
        public float liveChatOverlayTextScale { get; set; } = 1.25f;
        public bool liveChatOverlayLocked { get; set; } = false;
        public bool hasCustomLiveChatOverlayPose { get; set; } = false;
        public float liveChatOverlayPosX { get; set; }
        public float liveChatOverlayPosY { get; set; }
        public float liveChatOverlayPosZ { get; set; }
        public float liveChatOverlayRotX { get; set; }
        public float liveChatOverlayRotY { get; set; }
        public float liveChatOverlayRotZ { get; set; }
        public float replayCameraFOV { get; set; }
        public float replayCameraXOffset { get; set; }
        public float replayCameraYOffset { get; set; }
        public float replayCameraZOffset { get; set; }
        public float replayCameraXRotation { get; set; }
        public float replayCameraYRotation { get; set; }
        public float replayCameraZRotation { get; set; }
        public bool enableReplayFrameRenderer { get; set; }
        public string replayFramePath { get; set; }
        public bool hideNAScoresFromLeaderboard { get; set; }
        public bool hasOpenedReplayUI { get; set; }
        public bool leftHandedReplayUI { get; set; }
        public bool lockedReplayUIMode { get; set; }
        public List<SpectatorPoseRoot> spectatorPositions { get; set; }

        public void SetDefaults() {
            pinDesktopReplayUI = false;
            disableScoreSaber = false;
            showLocalPlayerRank = true;
            hiddenLeaderboardElements = DefaultHiddenLeaderboardElements();
            personalBestRowMode = PersonalBestRowMode.Always;
            showStatusText = true;
            showPPPredictor = false;
            dismissedUpdateVersion = null;
            saveLocalReplays = true;
            enableCountryLeaderboards = true;
            locationFilterMode = "Country";
            replayCameraSmoothing = true;
            replayOverrideHandedness = false;
            useRecordedPlayerSettings = true;
            shareHsvProfiles = true;
            shareCustomSabers = false;
            publicLivePresenceOptOut = false;
            liveChatOverlayEnabled = true;
            liveChatOverlayAlwaysShow = false;
            liveChatOverlayGameplayEnabled = true;
            liveChatOverlayScale = 1.15f;
            liveChatOverlayTextScale = 1.25f;
            liveChatOverlayLocked = false;
            hasCustomLiveChatOverlayPose = false;
            liveChatOverlayPosX = 0f;
            liveChatOverlayPosY = 0f;
            liveChatOverlayPosZ = 0f;
            liveChatOverlayRotX = 0f;
            liveChatOverlayRotY = 0f;
            liveChatOverlayRotZ = 0f;
            replayCameraFOV = 70f;
            replayCameraXOffset = 0.0f;
            replayCameraYOffset = 0.0f;
            replayCameraZOffset = 0.0f;
            replayCameraXRotation = 0.0f;
            replayCameraYRotation = 0.0f;
            replayCameraZRotation = 0.0f;
            enableReplayFrameRenderer = false;
            replayFramePath = "Z:\\Example\\Directory\\";
            hideNAScoresFromLeaderboard = false;
            hasOpenedReplayUI = false;
            leftHandedReplayUI = false;
            lockedReplayUIMode = false;
            SetDefaultSpectatorPositions();
        }

        internal bool Migrate() {
            bool migrated = false;
            if (hiddenLeaderboardElements == null) {
                hiddenLeaderboardElements = DefaultHiddenLeaderboardElements();
                personalBestRowMode = PersonalBestRowMode.Always;
                if (_legacyShowScorePP == false) {
                    hiddenLeaderboardElements.Add(LeaderboardElement.PP);
                }
                migrated = true;
            }
            if (spectatorPositions == null || spectatorPositions.Count == 0) {
                SetDefaultSpectatorPositions();
            }
            if (string.IsNullOrEmpty(locationFilterMode)) {
                locationFilterMode = "Country";
            }

            return migrated;
        }

        internal bool Shows(LeaderboardElement element) => !hiddenLeaderboardElements.Contains(element);

        private static HashSet<LeaderboardElement> DefaultHiddenLeaderboardElements() =>
            new HashSet<LeaderboardElement> { LeaderboardElement.Score };

        public void SetDefaultSpectatorPositions() {

            spectatorPositions = new List<SpectatorPoseRoot> {
                new SpectatorPoseRoot(new SpectatorPose(new Vector3(0f, 0f, -2f)), "Main"),
                new SpectatorPoseRoot(new SpectatorPose(new Vector3(0f, 4f, 0f)), "Bird's Eye"),
                new SpectatorPoseRoot(new SpectatorPose(new Vector3(-3f, 0f, 0f)), "Left"),
                new SpectatorPoseRoot(new SpectatorPose(new Vector3(3f, 0f, 0f)), "Right")
            };
        }

        internal struct SpectatorPoseRoot {
            [JsonProperty("name")]
            internal string name { get; set; }
            [JsonProperty("spectatorPose")]
            internal SpectatorPose spectatorPose { get; set; }

            internal SpectatorPoseRoot(SpectatorPose spectatorPose, string name) {
                this.name = name;
                this.spectatorPose = spectatorPose;
            }
        }

        internal struct SpectatorPose {
            [JsonProperty("x")]
            internal float x { get; set; }
            [JsonProperty("y")]
            internal float y { get; set; }
            [JsonProperty("z")]
            internal float z { get; set; }

            internal SpectatorPose(Vector3 position) {
                x = position.x;
                y = position.y;
                z = position.z;
            }

            internal Vector3 ToVector3() {
                return new Vector3(x, y, z);
            }
        }
    }

    internal enum PersonalBestRowMode {
        Always,
        HideWhenListed,
        Hidden
    }

    internal enum LeaderboardElement {
        Flags,
        Avatars,
        Devices,
        Accuracy,
        PP,
        Combo,
        PersonalBest,
        StatusChip,
        ProfileRanks,
        ProfileDevices,
        Score,
        Modifiers,
        ScoreAge
    }

    internal sealed class LeaderboardElementSetConverter : JsonConverter<HashSet<LeaderboardElement>> {
        public override HashSet<LeaderboardElement> ReadJson(JsonReader reader, Type objectType, HashSet<LeaderboardElement> existingValue, bool hasExistingValue, JsonSerializer serializer) {
            if (reader.TokenType == JsonToken.Null) {
                return null;
            }

            var result = new HashSet<LeaderboardElement>();
            if (reader.TokenType == JsonToken.StartArray) {
                while (reader.Read() && reader.TokenType != JsonToken.EndArray) {
                    if (reader.TokenType == JsonToken.String && Enum.TryParse((string)reader.Value, ignoreCase: true, out LeaderboardElement element)) {
                        result.Add(element);
                    } else if (reader.TokenType == JsonToken.Integer) {
                        int raw = Convert.ToInt32(reader.Value);
                        if (Enum.IsDefined(typeof(LeaderboardElement), raw)) {
                            result.Add((LeaderboardElement)raw);
                        }
                    }
                }
            }

            return result;
        }

        public override void WriteJson(JsonWriter writer, HashSet<LeaderboardElement> value, JsonSerializer serializer) {
            writer.WriteStartArray();
            if (value != null) {
                foreach (LeaderboardElement element in value) {
                    writer.WriteValue(element.ToString());
                }
            }
            writer.WriteEndArray();
        }
    }
}
