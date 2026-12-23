using IPA.Loader;
using IPA.Utilities;
using Newtonsoft.Json.Linq;
using ScoreSaber.Features.CustomSabers.Domain;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Zenject;

namespace ScoreSaber.Features.CustomSabers.Services {
    internal class SelectedSaberResolver {
        private const int MaxNameLength = 128;
        private const float CustomSabersLiteTrailSeconds = 0.4f;
        private const float CustomSabersLiteWhiteSeconds = 0.03f;
        private const float SaberFactoryTrailSamplesPerSecond = 90f;

        private readonly DiContainer _container;
        private readonly Dictionary<string, string> _hashes = new Dictionary<string, string>();

        public SelectedSaberResolver(DiContainer container) {
            _container = container;
        }

        internal Task<PlayedSaber> Identify() {
            JObject customSabersLite = null;
            try {
                customSabersLite = CustomSabersLiteConfig();
            } catch (Exception ex) {
                Plugin.Log.Debug($"Failed to read the CustomSabersLite settings: {ex.Message}");
            }

            return Task.Run(() => {
                try {
                    return SelectedByCustomSabersLite(customSabersLite) ?? SelectedBySaberFactory();
                } catch (Exception ex) {
                    Plugin.Log.Debug($"Failed to resolve the selected custom saber: {ex.Message}");
                    return null;
                }
            });
        }

        private JObject CustomSabersLiteConfig() {
            Type configType = PluginManager.EnabledPlugins.FirstOrDefault(plugin => plugin.Id == "CustomSabersLite")?.Assembly.GetType("CustomSabersLite.Configuration.PluginConfig");
            object config = configType == null ? null : _container.TryResolve(configType);
            if (config == null) {
                return ReadConfig("CustomSabersLite", "CustomSabersLite.json");
            }

            var values = new JObject();
            foreach (PropertyInfo property in configType.GetProperties()) {
                object value = property.GetValue(config);
                if (property.Name == "CurrentlySelectedSaber" || property.Name == "CurrentlySelectedTrail") {
                    values[property.Name] = SelectionName(value);
                } else if (value is bool || value is float) {
                    values[property.Name] = JToken.FromObject(value);
                }
            }

            return values;
        }

        private static string SelectionName(object selection) {
            switch (selection?.GetType().Name) {
                case "CustomTrailValue":
                    return "customTrail";
                case "NoTrailValue":
                    return "noTrail";
                default:
                    return selection?.GetType().GetProperty("Hash")?.GetValue(selection) as string;
            }
        }

        private PlayedSaber SelectedByCustomSabersLite(JObject config) {
            if (config == null || config.Value<bool?>("Enabled") == false) {
                return null;
            }

            SaberFile file = FindByMd5(config.Value<string>("CurrentlySelectedSaber"));
            if (file == null) {
                return null;
            }

            float? Override(string name) => config.Value<bool?>("Override" + name) == true ? config.Value<float?>(name) : null;

            string trail = config.Value<string>("CurrentlySelectedTrail");
            return new PlayedSaber {
                File = file,
                Length = Override("SaberLength") ?? 1f,
                Width = Override("SaberWidth") ?? 1f,
                Trail = trail == "noTrail" ? null : new PlayedTrail {
                    File = trail == "customTrail" ? file : FindByMd5(trail),
                    Duration = Override("TrailDuration") * CustomSabersLiteTrailSeconds,
                    Width = Override("TrailWidth"),
                    White = config.Value<bool?>("DisableWhiteTrail") == true ? 0f : CustomSabersLiteWhiteSeconds
                }
            };
        }

        private PlayedSaber SelectedBySaberFactory() {
            JObject config = ReadConfig("SaberFactory", "Saber Factory.json");
            string preset = Path.Combine(UnityGame.UserDataPath, "Saber Factory", "Presets", "default");
            if (config == null || config.Value<bool?>("Enabled") == false || config.Value<bool?>("RandomSaber") == true || !File.Exists(preset)) {
                return null;
            }

            JToken saber = JObject.Parse(File.ReadAllText(preset))["LeftSaber"];
            JToken piece = saber?.SelectToken("PieceCollection[0]");
            SaberFile file = InstalledSaber(piece?.Value<string>("Path"));
            if (file == null) {
                return null;
            }

            var trail = piece["TrailModel"] as JObject;
            float duration = (trail?.Value<int?>("Length") ?? 15) / SaberFactoryTrailSamplesPerSecond;
            string origin = trail?.Value<string>("TrailOrigin");
            return new PlayedSaber {
                File = file,
                Length = saber.Value<float?>("SaberLength") ?? 1f,
                Width = saber.Value<float?>("SaberWidth") ?? 1f,
                Trail = new PlayedTrail {
                    File = trail == null ? null : string.IsNullOrEmpty(origin) ? file : InstalledSaber(origin),
                    Duration = trail != null && trail.Value<int?>("Length") == trail.Value<int?>("OriginalLength") ? (float?)null : duration,
                    Width = trail?.Value<float?>("Width"),
                    White = (trail?.Value<float?>("Whitestep") ?? 0.02f) * duration
                }
            };
        }

        private SaberFile FindByMd5(string md5) {
            string directory = Path.Combine(UnityGame.InstallPath, "CustomSabers");
            if (md5 == null || md5.Length != 32 || !Directory.Exists(directory)) {
                return null;
            }

            FileInfo match = new DirectoryInfo(directory)
                .EnumerateFiles("*.saber", SearchOption.AllDirectories)
                .FirstOrDefault(file => string.Equals(Hash(file, MD5.Create), md5, StringComparison.OrdinalIgnoreCase));
            return match == null ? null : Describe(match);
        }

        private SaberFile InstalledSaber(string relativePath) {
            if (string.IsNullOrEmpty(relativePath)) {
                return null;
            }

            string root = Path.GetFullPath(UnityGame.InstallPath).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var file = new FileInfo(Path.GetFullPath(Path.Combine(root, relativePath)));
            return file.Exists && file.FullName.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? Describe(file) : null;
        }

        private SaberFile Describe(FileInfo file) {
            if (!string.Equals(file.Extension, ".saber", StringComparison.OrdinalIgnoreCase)) {
                return null;
            }

            string name = Path.GetFileNameWithoutExtension(file.Name);
            return new SaberFile(file.FullName, name.Length > MaxNameLength ? name.Substring(0, MaxNameLength) : name, Hash(file, SHA256.Create), file.Length);
        }

        private static JObject ReadConfig(string pluginId, string fileName) {
            string path = Path.Combine(UnityGame.UserDataPath, fileName);
            return PluginManager.EnabledPlugins.Any(plugin => plugin.Id == pluginId) && File.Exists(path) ? JObject.Parse(File.ReadAllText(path)) : null;
        }

        private string Hash(FileInfo file, Func<HashAlgorithm> create) {
            using (HashAlgorithm algorithm = create()) {
                string key = $"{algorithm.HashSize}|{file.Length}|{file.LastWriteTimeUtc.Ticks}|{file.FullName}";
                lock (_hashes) {
                    if (_hashes.TryGetValue(key, out string known)) {
                        return known;
                    }
                }

                using (FileStream stream = file.OpenRead()) {
                    string hash = BitConverter.ToString(algorithm.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
                    lock (_hashes) {
                        _hashes[key] = hash;
                    }

                    return hash;
                }
            }
        }
    }
}
