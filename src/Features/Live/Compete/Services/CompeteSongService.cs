using ScoreSaber.Core.Api;
using ScoreSaber.Core.Api.Generated;
using ScoreSaber.Core.BeatSaver;
using ScoreSaber.Features.Live.Compete.Domain;
using ScoreSaber.Live.V1;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ScoreSaber.Features.Live.Compete.Services {
    internal class CompeteSongService {
        private readonly BeatSaverService _beatSaver;
        private readonly IScoreSaberApiClient _apiClient;
        private readonly BeatmapLevelsModel _beatmapLevelsModel;

        internal CompeteSongService(BeatSaverService beatSaver, IScoreSaberApiClient apiClient, BeatmapLevelsModel beatmapLevelsModel) {
            _beatSaver = beatSaver;
            _apiClient = apiClient;
            _beatmapLevelsModel = beatmapLevelsModel;
        }

        internal async Task<CompeteSongSelection> ResolveOrDownload(LiveSongCommand song, CancellationToken cancellationToken) {
            LiveSongDetails scoreSaberDetails = await TryFetchScoreSaberSongDetails(song, cancellationToken);
            CompeteSongSelection installed = await ResolveInstalled(song, scoreSaberDetails, cancellationToken);
            if (installed != null) {
                return installed;
            }

            BeatSaverMap map = await TryFetchBeatSaverMap(song, cancellationToken);
            string hash = song?.Hash?.Trim() ?? string.Empty;
            BeatSaverVersion version = _beatSaver.SelectVersion(map, hash);
            LiveSongDetails details = MergeSongDetails(scoreSaberDetails, BuildBeatSaverSongDetails(song, map, version));
            await _beatSaver.DownloadAndRefresh(hash, version, cancellationToken);

            CompeteSongSelection resolved = await ResolveInstalled(song, details, cancellationToken);
            if (resolved != null) {
                return resolved;
            }

            await _beatSaver.RefreshSongs(cancellationToken);
            resolved = await ResolveInstalled(song, details, cancellationToken);
            if (resolved == null) {
                throw new InvalidOperationException("SongCore could not resolve the downloaded song");
            }

            return resolved;
        }

        internal async Task<CompeteSongSelection> ResolveInstalled(LiveSongCommand song, CancellationToken cancellationToken) {
            LiveSongDetails scoreSaberDetails = await TryFetchScoreSaberSongDetails(song, cancellationToken);
            return await ResolveInstalled(song, scoreSaberDetails, cancellationToken);
        }

        internal async Task<CompeteSongSelection> ResolveInstalledAfterRefresh(LiveSongCommand song, CancellationToken cancellationToken) {
            LiveSongDetails scoreSaberDetails = await TryFetchScoreSaberSongDetails(song, cancellationToken);
            return await ResolveInstalledAfterRefresh(song, scoreSaberDetails, cancellationToken);
        }

        private async Task<CompeteSongSelection> ResolveInstalled(LiveSongCommand song, LiveSongDetails scoreSaberDetails, CancellationToken cancellationToken) {
            string hash = song?.Hash?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(hash)) {
                return null;
            }

            BeatmapLevel level = await _beatmapLevelsModel.GetLevelByHash(hash, cancellationToken);
            if (level == null) {
                return null;
            }

            BeatmapKey? key = FindBeatmapKey(level, song);
            if (!key.HasValue) {
                return null;
            }

            return CreateSongSelection(level, key.Value, song, scoreSaberDetails);
        }

        private async Task<CompeteSongSelection> ResolveInstalledAfterRefresh(LiveSongCommand song, LiveSongDetails scoreSaberDetails, CancellationToken cancellationToken) {
            await _beatSaver.RefreshSongs(cancellationToken);
            return await ResolveInstalled(song, scoreSaberDetails, cancellationToken);
        }

        internal async Task<CompeteSongSelection> CreatePreview(LiveSongCommand song, CancellationToken cancellationToken) {
            if (song == null) {
                return null;
            }

            LiveSongDetails scoreSaberDetails = await TryFetchScoreSaberSongDetails(song, cancellationToken);
            BeatSaverMap map = await TryFetchBeatSaverMap(song, cancellationToken);
            BeatSaverVersion version = _beatSaver.SelectVersion(map, song.Hash?.Trim() ?? string.Empty);
            return CreatePreview(song, MergeSongDetails(scoreSaberDetails, BuildBeatSaverSongDetails(song, map, version)));
        }

        private async Task<LiveSongDetails> TryFetchScoreSaberSongDetails(LiveSongCommand song, CancellationToken cancellationToken) {
            string hash = song?.Hash?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(hash)) {
                return null;
            }

            try {
                MapDetailsResponse map = await _apiClient.GetMapByHash(hash, cancellationToken);
                return BuildScoreSaberSongDetails(song, map);
            } catch (OperationCanceledException) {
                throw;
            } catch (Exception ex) {
                Plugin.Log.Warn($"Unable to fetch ScoreSaber live song details: {ex.Message}");
                return null;
            }
        }

        private async Task<BeatSaverMap> TryFetchBeatSaverMap(LiveSongCommand song, CancellationToken cancellationToken) {
            try {
                return await _beatSaver.GetMapByHash(song?.Hash?.Trim() ?? string.Empty, cancellationToken);
            } catch (OperationCanceledException) {
                throw;
            } catch (Exception ex) {
                Plugin.Log.Warn($"Unable to fetch BeatSaver live song details: {ex.Message}");
                return null;
            }
        }

        private LiveSongDetails BuildBeatSaverSongDetails(LiveSongCommand song, BeatSaverMap map, BeatSaverVersion version) {
            string hash = song?.Hash?.Trim() ?? string.Empty;
            BeatSaverDifficulty diff = _beatSaver.SelectDifficulty(version, song?.Difficulty);
            BeatSaverMapMetadata metadata = map?.Metadata;

            string name = DisplaySongName(metadata?.SongName, metadata?.SongSubName);
            if (string.IsNullOrEmpty(name)) {
                name = FirstNonEmpty(map?.Name, hash);
            }

            return new LiveSongDetails {
                Hash = FirstNonEmpty(version?.Hash, hash).ToUpperInvariant(),
                Name = name,
                Mapper = FirstNonEmpty(metadata?.LevelAuthorName, map?.Uploader?.Name, metadata?.SongAuthorName, "Unknown"),
                Difficulty = diff?.Difficulty ?? string.Empty,
                Characteristic = diff?.Characteristic ?? string.Empty,
                CoverUrl = version?.CoverUrl ?? string.Empty,
                DownloadUrl = version?.DownloadUrl ?? string.Empty,
                Duration = metadata?.Duration.HasValue == true ? FormatDuration(metadata.Duration.Value) : "--",
                Bpm = FormatNumber(metadata?.Bpm, "0"),
                Nps = FormatNumber(diff?.Nps, "0.00"),
                Notes = FormatInt(diff?.Notes),
                Obstacles = FormatInt(diff?.Obstacles),
                Bombs = FormatInt(diff?.Bombs),
                Njs = FormatNumber(diff?.Njs, "0.0#"),
                JumpDistance = PreviewJumpDistance(metadata, diff),
                Stars = "--"
            };
        }

        private static LiveSongDetails BuildScoreSaberSongDetails(LiveSongCommand song, MapDetailsResponse map) {
            if (map == null) {
                return null;
            }

            string hash = FirstNonEmpty(map.Hash, song?.Hash?.Trim()).ToUpperInvariant();
            MapDetailsResponseLeaderboardsItem leaderboard = SelectLeaderboard(map, song);
            string name = DisplaySongName(map.SongName, map.SongSubName);

            return new LiveSongDetails {
                Hash = hash,
                Name = FirstNonEmpty(name, hash),
                Mapper = FirstNonEmpty(map.LevelAuthorName, map.SongAuthorName, "Unknown"),
                Difficulty = DifficultyName(leaderboard),
                Characteristic = CharacteristicName(leaderboard),
                CoverUrl = map.CoverUrl ?? string.Empty,
                Duration = "--",
                Bpm = FormatNumber(map.Bpm, "0"),
                Nps = "--",
                Notes = "--",
                Obstacles = "--",
                Bombs = "--",
                Njs = "--",
                JumpDistance = "--",
                Stars = leaderboard?.Realm?.Stars is double stars && stars > 0d ? stars.ToString("0.00", CultureInfo.InvariantCulture) : "--"
            };
        }

        private static LiveSongDetails MergeSongDetails(LiveSongDetails scoreSaber, LiveSongDetails beatSaver) {
            if (scoreSaber == null) {
                return beatSaver;
            }

            if (beatSaver == null) {
                return scoreSaber;
            }

            return new LiveSongDetails {
                Hash = FirstNonEmpty(scoreSaber.Hash, beatSaver.Hash),
                Name = FirstNonEmpty(scoreSaber.Name, beatSaver.Name),
                Mapper = FirstNonEmpty(scoreSaber.Mapper, beatSaver.Mapper),
                Difficulty = FirstNonEmpty(scoreSaber.Difficulty, beatSaver.Difficulty),
                Characteristic = FirstNonEmpty(scoreSaber.Characteristic, beatSaver.Characteristic),
                CoverUrl = FirstNonEmpty(scoreSaber.CoverUrl, beatSaver.CoverUrl),
                DownloadUrl = FirstNonEmpty(beatSaver.DownloadUrl, scoreSaber.DownloadUrl),
                Duration = FirstDetailValue(scoreSaber.Duration, beatSaver.Duration),
                Bpm = FirstDetailValue(scoreSaber.Bpm, beatSaver.Bpm),
                Nps = FirstDetailValue(scoreSaber.Nps, beatSaver.Nps),
                Notes = FirstDetailValue(scoreSaber.Notes, beatSaver.Notes),
                Obstacles = FirstDetailValue(scoreSaber.Obstacles, beatSaver.Obstacles),
                Bombs = FirstDetailValue(scoreSaber.Bombs, beatSaver.Bombs),
                Njs = FirstDetailValue(scoreSaber.Njs, beatSaver.Njs),
                JumpDistance = FirstDetailValue(scoreSaber.JumpDistance, beatSaver.JumpDistance),
                Stars = FirstDetailValue(scoreSaber.Stars, beatSaver.Stars)
            };
        }

        private static CompeteSongSelection CreatePreview(LiveSongCommand song, LiveSongDetails details) {
            if (song == null) {
                return null;
            }

            string hash = (song.Hash?.Trim() ?? string.Empty).ToUpperInvariant();
            return new CompeteSongSelection(
                null,
                default,
                FirstNonEmpty(details?.Name, hash),
                FirstNonEmpty(details?.Mapper, "Unknown"),
                FirstNonEmpty(FormatDifficulty(song.Difficulty), FormatDifficulty(details?.Difficulty)),
                details?.Characteristic ?? string.Empty,
                details?.CoverUrl ?? string.Empty,
                details?.Duration ?? "--",
                details?.Bpm ?? "--",
                details?.Nps ?? "--",
                details?.Notes ?? "--",
                details?.Obstacles ?? "--",
                details?.Bombs ?? "--",
                details?.Njs ?? "--",
                details?.JumpDistance ?? "--",
                details?.Stars ?? "--",
                FirstNonEmpty(details?.Hash, hash),
                details?.DownloadUrl ?? string.Empty);
        }

        private static CompeteSongSelection CreateSongSelection(BeatmapLevel level, BeatmapKey key, LiveSongCommand song, LiveSongDetails scoreSaberDetails) {
            if (!level.TryGetDifficultyDetails(key, out BeatmapDifficultyDetails difficultyDetails)) {
                return null;
            }

            float njs = key.difficulty.NoteJumpMovementSpeed(difficultyDetails.NoteJumpMovementSpeed, false);

            return new CompeteSongSelection(
                level,
                key,
                DisplaySongName(level.songName, level.songSubName),
                MapperName(difficultyDetails.Mappers),
                key.difficulty.ToString().Replace("Plus", "+"),
                key.CharacteristicSerializedName(),
                string.Empty,
                FormatDuration(level.songDuration),
                Math.Round(level.beatsPerMinute).ToString(CultureInfo.InvariantCulture),
                NotesPerSecond(difficultyDetails.CuttableObjectsCount, level.songDuration),
                FormatInt(difficultyDetails.NotesCount),
                FormatInt(difficultyDetails.ObstaclesCount),
                FormatInt(difficultyDetails.BombsCount),
                njs.ToString("0.0#", CultureInfo.InvariantCulture),
                JumpDistance(level.beatsPerMinute, njs, difficultyDetails.NoteJumpStartBeatOffset).ToString("0.0#", CultureInfo.InvariantCulture),
                FirstDetailValue(scoreSaberDetails?.Stars, "--"),
                song?.Hash?.Trim() ?? string.Empty,
                string.Empty);
        }

        private static BeatmapKey? FindBeatmapKey(BeatmapLevel level, LiveSongCommand song) {
            bool hasDifficulty = Enum.TryParse(song?.Difficulty?.Replace("+", "Plus") ?? string.Empty, true, out BeatmapDifficulty difficulty);
            string characteristic = CharacteristicKey(song?.Characteristic);
            BeatmapKey? difficultyMatch = null;

            foreach (BeatmapKey key in level.GetBeatmapKeys()) {
                if (hasDifficulty && key.difficulty != difficulty) {
                    continue;
                }

                if (!difficultyMatch.HasValue) {
                    difficultyMatch = key;
                }

                string keyCharacteristic = key.CharacteristicSerializedName();
                if (string.IsNullOrEmpty(characteristic) || CharacteristicKey(keyCharacteristic) == characteristic) {
                    return key;
                }
            }

            return difficultyMatch ?? level.GetBeatmapKeys().FirstOrDefault();
        }

        private static MapDetailsResponseLeaderboardsItem SelectLeaderboard(MapDetailsResponse map, LiveSongCommand song) {
            if (map?.Leaderboards == null || map.Leaderboards.Count == 0) {
                return null;
            }

            string difficulty = DifficultyKey(song?.Difficulty);
            string characteristic = CharacteristicKey(song?.Characteristic);
            List<MapDetailsResponseLeaderboardsItem> leaderboards = map.Leaderboards
                .Where(leaderboard => string.IsNullOrEmpty(difficulty) || DifficultyKey(DifficultyName(leaderboard)) == difficulty)
                .ToList();

            if (leaderboards.Count == 0) {
                leaderboards = map.Leaderboards;
            }

            if (!string.IsNullOrEmpty(characteristic)) {
                MapDetailsResponseLeaderboardsItem characteristicMatch = leaderboards.FirstOrDefault(
                    leaderboard => CharacteristicKey(CharacteristicName(leaderboard)) == characteristic);
                if (characteristicMatch != null) {
                    return characteristicMatch;
                }
            }

            return leaderboards.FirstOrDefault();
        }

        private static string DisplaySongName(string songName, string songSubName) {
            return string.IsNullOrEmpty(songSubName) ? songName ?? string.Empty : $"{songName} {songSubName}";
        }

        private static string MapperName(IEnumerable<string> mappers) {
            string[] names = mappers.Where(mapper => !string.IsNullOrWhiteSpace(mapper)).ToArray();
            return names.Length == 0 ? "Unknown" : string.Join(", ", names);
        }

        private static string FormatDifficulty(string difficulty) {
            return string.Equals(difficulty, "ExpertPlus", StringComparison.OrdinalIgnoreCase) ? "Expert+" : difficulty ?? string.Empty;
        }

        internal static string DifficultyName(MapDetailsResponseLeaderboardsItem leaderboard) {
            string rawDifficulty = RawDifficultyPart(leaderboard?.RawDifficulty, 0);
            if (!string.IsNullOrEmpty(rawDifficulty)) {
                return rawDifficulty;
            }

            switch ((int)(leaderboard?.Difficulty ?? 0)) {
                case 1:
                    return "Easy";
                case 3:
                    return "Normal";
                case 5:
                    return "Hard";
                case 7:
                    return "Expert";
                case 9:
                    return "ExpertPlus";
                default:
                    return string.Empty;
            }
        }

        internal static string CharacteristicName(MapDetailsResponseLeaderboardsItem leaderboard) {
            string gameMode = leaderboard?.GameMode;
            if (string.IsNullOrWhiteSpace(gameMode)) {
                gameMode = RawDifficultyPart(leaderboard?.RawDifficulty, 1);
            }

            if (string.IsNullOrWhiteSpace(gameMode)) {
                return string.Empty;
            }

            return gameMode.StartsWith("Solo", StringComparison.OrdinalIgnoreCase)
                ? gameMode.Substring(4)
                : gameMode;
        }

        private static string RawDifficultyPart(string rawDifficulty, int index) {
            if (string.IsNullOrWhiteSpace(rawDifficulty)) {
                return string.Empty;
            }

            string[] parts = rawDifficulty.Trim('_').Split('_');
            return index >= 0 && index < parts.Length ? parts[index] : string.Empty;
        }

        private static string DifficultyKey(string difficulty) =>
            (difficulty ?? string.Empty).Replace("+", "Plus").Replace("_", string.Empty).Replace(" ", string.Empty).ToLowerInvariant();

        private static string CharacteristicKey(string characteristic) {
            string key = (characteristic ?? string.Empty).Replace("_", string.Empty).Replace(" ", string.Empty).ToLowerInvariant();
            if (key.StartsWith("solo", StringComparison.Ordinal)) {
                key = key.Substring(4);
            }

            return key switch {
                "90degree" or "generated90degree" => "ninetydegree",
                "360degree" or "generated360degree" => "threesixtydegree",
                _ => key
            };
        }

        private static string FormatDuration(float duration) {
            if (duration <= 0f) {
                return "--";
            }

            TimeSpan time = TimeSpan.FromSeconds(duration);
            return $"{(int)time.TotalMinutes}:{time.Seconds:00}";
        }

        private static string FormatNumber(float? value, string format) {
            return value.HasValue && value.Value > 0f ? value.Value.ToString(format, CultureInfo.InvariantCulture) : "--";
        }

        private static string FormatNumber(double value, string format) {
            return value > 0d ? value.ToString(format, CultureInfo.InvariantCulture) : "--";
        }

        private static string FormatInt(int? value) {
            return value.HasValue && value.Value > 0 ? value.Value.ToString(CultureInfo.InvariantCulture) : "--";
        }

        private static string NotesPerSecond(int? cuttableObjectsCount, float duration) {
            return duration <= 0f || !cuttableObjectsCount.HasValue ? "--" : (cuttableObjectsCount.Value / duration).ToString("0.00", CultureInfo.InvariantCulture);
        }

        private static string PreviewJumpDistance(BeatSaverMapMetadata metadata, BeatSaverDifficulty diff) {
            if (metadata == null || diff == null || !metadata.Bpm.HasValue || !diff.Njs.HasValue || metadata.Bpm.Value <= 0f || diff.Njs.Value <= 0f) {
                return "--";
            }

            return JumpDistance(metadata.Bpm.Value, diff.Njs.Value, diff.Offset ?? 0f).ToString("0.0#", CultureInfo.InvariantCulture);
        }

        private static float JumpDistance(float bpm, float njs, float offset) {
            float oneBeatDuration = 60f / bpm;
            float halfJumpDuration = 4f;
            while (njs * oneBeatDuration * halfJumpDuration > 17.999f) {
                halfJumpDuration /= 2f;
            }

            halfJumpDuration += offset;
            return njs * oneBeatDuration * Math.Max(halfJumpDuration, 0.25f) * 2f;
        }

        private static string FirstNonEmpty(params string[] values) {
            foreach (string value in values) {
                if (!string.IsNullOrWhiteSpace(value)) {
                    return value;
                }
            }

            return string.Empty;
        }

        private static string FirstDetailValue(params string[] values) {
            foreach (string value in values) {
                if (!string.IsNullOrWhiteSpace(value) && value != "--") {
                    return value;
                }
            }

            return FirstNonEmpty(values);
        }

        private sealed class LiveSongDetails {
            internal string Hash { get; set; } = "";
            internal string Name { get; set; } = "";
            internal string Mapper { get; set; } = "";
            internal string Difficulty { get; set; } = "";
            internal string Characteristic { get; set; } = "";
            internal string CoverUrl { get; set; } = "";
            internal string DownloadUrl { get; set; } = "";
            internal string Duration { get; set; } = "--";
            internal string Bpm { get; set; } = "--";
            internal string Nps { get; set; } = "--";
            internal string Notes { get; set; } = "--";
            internal string Obstacles { get; set; } = "--";
            internal string Bombs { get; set; } = "--";
            internal string Njs { get; set; } = "--";
            internal string JumpDistance { get; set; } = "--";
            internal string Stars { get; set; } = "--";
        }
    }
}
