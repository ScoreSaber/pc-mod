using Newtonsoft.Json;
using System;
using System.IO;

namespace ScoreSaber.Core.Configuration {
    internal class SettingsService {
        private const int CurrentVersion = 14;
        private static readonly JsonSerializerSettings SerializerSettings = new JsonSerializerSettings {
            ReferenceLoopHandling = ReferenceLoopHandling.Ignore,
            Formatting = Formatting.Indented
        };

        internal string DataPath => "UserData";
        internal string ConfigPath => DataPath + @"\ScoreSaber";
        internal string ReplayPath => ConfigPath + @"\Replays";
        private string SettingsPath => ConfigPath + @"\ScoreSaber.json";

        internal Settings Current { get; private set; } = CreateDefaultSettings();

        internal void Load() {
            try {
                EnsureDirectories();

                if (!File.Exists(SettingsPath)) {
                    Current = CreateDefaultSettings();
                    Save();
                    return;
                }

                Current = JsonConvert.DeserializeObject<Settings>(File.ReadAllText(SettingsPath)) ?? CreateDefaultSettings();
                bool migrated = Current.Migrate();
                if (Current.fileVersion < CurrentVersion) {
                    Upgrade(Current);
                    Save();
                } else if (migrated) {
                    Save();
                }
            } catch (Exception ex) {
                Plugin.Log.Error("Failed to load settings " + ex.ToString());
                Current = CreateDefaultSettings();
            }
        }

        internal void Save() {
            try {
                EnsureDirectories();
                Current.fileVersion = CurrentVersion;

                string serialized = JsonConvert.SerializeObject(Current, SerializerSettings);
                string tempPath = SettingsPath + ".tmp";
                File.WriteAllText(tempPath, serialized);
                if (File.Exists(SettingsPath)) {
                    File.Replace(tempPath, SettingsPath, destinationBackupFileName: null);
                } else {
                    File.Move(tempPath, SettingsPath);
                }
            } catch (Exception ex) {
                Plugin.Log.Error("Failed to save settings " + ex.ToString());
            }
        }

        internal string ReplayPathFor(string playerId, string songHash, BeatmapKey beatmapKey) =>
            ReplayPathFor(playerId, songHash, beatmapKey.difficulty, beatmapKey.CharacteristicSerializedName());

        internal string ReplayPathFor(string playerId, string songHash, BeatmapDifficulty difficulty, string characteristic) =>
            Path.Combine(ReplayPath, ReplayFileNameFor(playerId, songHash, difficulty, characteristic));

        internal static string ReplayFileNameFor(string playerId, string songHash, BeatmapDifficulty difficulty, string characteristic, string suffix = null) =>
            string.IsNullOrEmpty(suffix)
                ? $"{playerId}-{songHash}-{difficulty.SerializedName()}-{characteristic}.dat"
                : $"{playerId}-{songHash}-{difficulty.SerializedName()}-{characteristic}-{suffix}.dat";

        internal string LegacyReplayPathFor(string playerId, string songName, string difficulty, string characteristic, string songHash) => $@"{ReplayPath}\{playerId}-{songName}-{difficulty}-{characteristic}-{songHash}.dat";

        internal string LegacyReplayPathFor(string playerId, string songName, string songHash) => $@"{ReplayPath}\{playerId}-{songName}-{songHash}.dat";

        private void EnsureDirectories() => Directory.CreateDirectory(ReplayPath);

        private static Settings CreateDefaultSettings() {
            var settings = new Settings();
            settings.SetDefaults();
            return settings;
        }

        private static void Upgrade(Settings settings) {
            if (settings.fileVersion < 8) {
                settings.replayCameraSmoothing = true;
            }
            if (settings.fileVersion < 9) {
                settings.replayOverrideHandedness = false;
            }
            if (settings.fileVersion < 10) {
                settings.publicLivePresenceOptOut = false;
                settings.liveChatOverlayEnabled = true;
                settings.liveChatOverlayGameplayEnabled = true;
                settings.liveChatOverlayScale = 1.15f;
                settings.liveChatOverlayTextScale = 1.25f;
            }
            if (settings.fileVersion < 11) {
                settings.useRecordedPlayerSettings = true;
            }
            if (settings.fileVersion < 12) {
                settings.shareHsvProfiles = false;
            }
            if (settings.fileVersion < 13) {
                settings.personalBestRowMode = settings.hiddenLeaderboardElements.Contains(LeaderboardElement.PersonalBest)
                    ? PersonalBestRowMode.Hidden
                    : PersonalBestRowMode.Always;
            }
            if (settings.fileVersion < 14) {
                settings.hiddenLeaderboardElements.Remove(LeaderboardElement.Modifiers);
                settings.hiddenLeaderboardElements.Remove(LeaderboardElement.ScoreAge);
            }
        }
    }
}
