using Newtonsoft.Json;
using ScoreSaber.Core.Configuration;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HiveVersion = Hive.Versioning.Version;

namespace ScoreSaber.Core {
    internal sealed class ModUpdateService {
        private const string PackageId = "scoresaber";
        private const string PlatformId = "universalpc";

        private readonly Http _http;
        private readonly ScoreSaberRuntimeInfo _runtimeInfo;
        private readonly SettingsService _settings;

        private bool _checked;

        internal event Action<string> UpdateAvailableChanged;

        internal string AvailableVersion { get; private set; }

        public ModUpdateService(Http http, ScoreSaberRuntimeInfo runtimeInfo, SettingsService settings) {
            _http = http;
            _runtimeInfo = runtimeInfo;
            _settings = settings;
        }

        internal void CheckForUpdate() {
            if (_checked) {
                return;
            }

            _checked = true;
            CheckForUpdateAsync().RunTask();
        }

        internal void DismissCurrentUpdate() {
            if (string.IsNullOrEmpty(AvailableVersion)) {
                return;
            }

            _settings.Current.dismissedUpdateVersion = AvailableVersion;
            _settings.Save();
            AvailableVersion = null;
            UpdateAvailableChanged?.Invoke(null);
        }

        private async Task CheckForUpdateAsync() {
            try {
                string json = await _http.GetRawAsync(ScoreSaberEndpoints.EncoreRepositoryUrl);
                EncoreRepository repository = JsonConvert.DeserializeObject<EncoreRepository>(json);
                HiveVersion latest = FindLatestNewerVersion(repository, _runtimeInfo.PluginSemVer, _runtimeInfo.GameVersion);
                if (latest == null) {
                    return;
                }

                string latestVersion = latest.ToString();
                if (string.Equals(_settings.Current.dismissedUpdateVersion, latestVersion, StringComparison.OrdinalIgnoreCase)) {
                    Plugin.Log.Debug($"ScoreSaber update v{latestVersion} was previously dismissed");
                    return;
                }

                Plugin.Log.Info($"ScoreSaber update available: v{latestVersion} (current v{_runtimeInfo.PluginSemVer})");
                AvailableVersion = latestVersion;
                UpdateAvailableChanged?.Invoke(AvailableVersion);
            } catch (Exception ex) {
                Plugin.Log.Warn($"Failed to check for ScoreSaber updates: {ex.Message}");
            }
        }

        private static HiveVersion FindLatestNewerVersion(EncoreRepository repository, HiveVersion currentModVersion, HiveVersion currentGameVersion) {
            if (repository?.Packages == null || currentModVersion == null || currentGameVersion == null) {
                return null;
            }

            EncorePackage package = repository.Packages.FirstOrDefault(item =>
                item != null && string.Equals(item.Id, PackageId, StringComparison.OrdinalIgnoreCase));
            if (package?.Versions == null) {
                return null;
            }

            HiveVersion latest = null;
            foreach (EncorePackageVersion entry in package.Versions) {
                if (entry == null
                    || !MatchesPlatform(entry.Platforms)
                    || !MatchesGameVersion(entry.GameVersions, currentGameVersion)
                    || string.IsNullOrWhiteSpace(entry.Version)
                    || !HiveVersion.TryParse(entry.Version.Trim(), out HiveVersion candidate)) {
                    continue;
                }

                if (candidate.CompareTo(currentModVersion) > 0 && (latest == null || candidate.CompareTo(latest) > 0)) {
                    latest = candidate;
                }
            }

            return latest;
        }

        private static bool MatchesPlatform(List<string> platforms) =>
            platforms == null
            || platforms.Count == 0
            || platforms.Any(platform => string.Equals(platform, PlatformId, StringComparison.OrdinalIgnoreCase));

        private static bool MatchesGameVersion(List<string> gameVersions, HiveVersion currentGameVersion) {
            if (gameVersions == null) {
                return false;
            }

            string currentTriplet = $"{currentGameVersion.Major}.{currentGameVersion.Minor}.{currentGameVersion.Patch}";
            foreach (string gameVersion in gameVersions) {
                if (string.IsNullOrWhiteSpace(gameVersion)) {
                    continue;
                }

                string trimmed = gameVersion.Trim();
                if (string.Equals(trimmed, currentTriplet, StringComparison.OrdinalIgnoreCase)) {
                    return true;
                }

                if (HiveVersion.TryParse(trimmed, out HiveVersion parsed)
                    && parsed.Major == currentGameVersion.Major
                    && parsed.Minor == currentGameVersion.Minor
                    && parsed.Patch == currentGameVersion.Patch) {
                    return true;
                }
            }

            return false;
        }

        private sealed class EncoreRepository {
            [JsonProperty("packages")]
            public List<EncorePackage> Packages { get; set; }
        }

        private sealed class EncorePackage {
            [JsonProperty("id")]
            public string Id { get; set; }

            [JsonProperty("versions")]
            public List<EncorePackageVersion> Versions { get; set; }
        }

        private sealed class EncorePackageVersion {
            [JsonProperty("version")]
            public string Version { get; set; }

            [JsonProperty("gameVersions")]
            public List<string> GameVersions { get; set; }

            [JsonProperty("platforms")]
            public List<string> Platforms { get; set; }
        }
    }
}
