using Newtonsoft.Json;
using ScoreSaber.Core.Api;
using ScoreSaber.Core.Api.Generated;
using ScoreSaber.Core.Configuration;
using ScoreSaber.Core.Gameplay;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.LocalPlays.Domain;
using ScoreSaber.Features.Replays;
using ScoreSaber.Features.Replays.Format;
using ScoreSaber.Features.Replays.Stats;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ScoreSaber.Features.LocalPlays.Services {
    internal sealed class LocalPlaySaveRequest {
        internal string PlayerId { get; set; } = string.Empty;
        internal string PlayerName { get; set; } = string.Empty;
        internal string SongHash { get; set; } = string.Empty;
        internal int Difficulty { get; set; }
        internal string GameMode { get; set; } = string.Empty;
        internal string SongName { get; set; } = string.Empty;
        internal string SongSubName { get; set; } = string.Empty;
        internal string SongAuthorName { get; set; } = string.Empty;
        internal string LevelAuthorName { get; set; } = string.Empty;
        internal int Bpm { get; set; }
        internal int UnmodifiedScore { get; set; }
        internal int ModifiedScore { get; set; }
        internal int FullMapMaxScore { get; set; }
        internal int MaxScoreAtOutcome { get; set; }
        internal List<string> Mods { get; set; } = new List<string>();
        internal int BadCuts { get; set; }
        internal int MissedNotes { get; set; }
        internal int MaxCombo { get; set; }
        internal bool FullCombo { get; set; }
        internal ScoreSaberPlayOutcome PlayOutcome { get; set; }
        internal double PlayOutcomeTime { get; set; }
        internal string DeviceHmd { get; set; } = string.Empty;
        internal string DeviceControllerLeft { get; set; } = string.Empty;
        internal string DeviceControllerRight { get; set; } = string.Empty;
        internal byte[] SerializedReplay { get; set; }
    }

    internal sealed class LocalPlayStore {
        private static readonly JsonSerializerSettings CompactJsonSettings = new JsonSerializerSettings {
            Formatting = Formatting.None,
            NullValueHandling = NullValueHandling.Ignore
        };

        private static readonly JsonSerializerSettings PrettyJsonSettings = new JsonSerializerSettings {
            Formatting = Formatting.Indented,
            NullValueHandling = NullValueHandling.Ignore
        };

        private readonly SettingsService _settings;
        private readonly ReplayFileCodec _replayFileCodec;
        private readonly object _sync = new object();
        private readonly Dictionary<string, List<LocalPlayRecord>> _leaderboardCache = new Dictionary<string, List<LocalPlayRecord>>(StringComparer.OrdinalIgnoreCase);

        internal event Action<LocalPlayRecord> PlaySaved;

        public LocalPlayStore(SettingsService settings, ReplayFileCodec replayFileCodec) {
            _settings = settings;
            _replayFileCodec = replayFileCodec;
        }

        private string LocalPlaysRoot => Path.Combine(_settings.ConfigPath, "LocalPlays");
        private string LeaderboardsDir => Path.Combine(LocalPlaysRoot, "Leaderboards");
        private string StatsDir => Path.Combine(LocalPlaysRoot, "Stats");
        private string LegacyPlayReplaysDir => Path.Combine(_settings.ReplayPath, "Plays");

        internal Task<LocalPlayRecord> SavePlayAsync(LocalPlaySaveRequest request) {
            if (request == null || string.IsNullOrEmpty(request.SongHash)) {
                return Task.FromResult<LocalPlayRecord>(null);
            }

            return Task.Run(() => SavePlaySync(request));
        }

        internal void MarkUploaded(LocalPlayRecord record) {
            if (record == null || record.Uploaded) {
                return;
            }

            Task.Run(() => {
                lock (_sync) {
                    record.Uploaded = true;
                    PersistCachedLeaderboardLocked(record);
                }
            });
        }

        internal Task<IReadOnlyList<LocalPlayRecord>> GetLeaderboardPlaysAsync(string songHash, int difficulty, string gameMode, string playerId = null) {
            if (string.IsNullOrEmpty(songHash) || string.IsNullOrEmpty(gameMode)) {
                return Task.FromResult<IReadOnlyList<LocalPlayRecord>>(Array.Empty<LocalPlayRecord>());
            }

            string key = BuildLeaderboardKey(songHash, difficulty, gameMode);
            lock (_sync) {
                if (_leaderboardCache.TryGetValue(key, out List<LocalPlayRecord> cached)) {
                    return Task.FromResult<IReadOnlyList<LocalPlayRecord>>(FilterByPlayer(cached, playerId));
                }
            }

            return Task.Run<IReadOnlyList<LocalPlayRecord>>(() => {
                lock (_sync) {
                    return FilterByPlayer(LoadLeaderboardLocked(songHash, difficulty, gameMode), playerId);
                }
            });
        }

        internal async Task<LocalPlayRecord> TryFindMatchAsync(string songHash, int difficulty, string gameMode, LeaderboardScore score) {
            if (score == null || string.IsNullOrEmpty(songHash) || string.IsNullOrEmpty(gameMode)) {
                return null;
            }

            IReadOnlyList<LocalPlayRecord> candidates = await GetLeaderboardPlaysAsync(songHash, difficulty, gameMode, score.Player?.Id);
            return MatchInCandidates(candidates, score);
        }

        internal LocalPlayRecord TryFindMatchCached(string songHash, int difficulty, string gameMode, LeaderboardScore score) {
            if (score == null || string.IsNullOrEmpty(songHash) || string.IsNullOrEmpty(gameMode)) {
                return null;
            }

            string key = BuildLeaderboardKey(songHash, difficulty, gameMode);
            LocalPlayRecord[] candidates;
            lock (_sync) {
                if (!_leaderboardCache.TryGetValue(key, out List<LocalPlayRecord> cached)) {
                    return null;
                }

                candidates = FilterByPlayer(cached, score.Player?.Id);
            }

            return MatchInCandidates(candidates, score);
        }

        internal bool HasReplay(LocalPlayRecord record) => ResolveReplayPath(record) != null;

        internal bool HasCachedStats(LocalPlayRecord record) =>
            record != null && !string.IsNullOrEmpty(record.StatsFileName) && File.Exists(Path.Combine(StatsDir, record.StatsFileName));

        internal bool HasStats(LocalPlayRecord record) => HasCachedStats(record) || HasReplay(record);

        internal Task<ScoreStatsResponse> ReadCachedStatsAsync(LocalPlayRecord record, CancellationToken cancellationToken = default) {
            if (!HasCachedStats(record)) {
                return Task.FromResult<ScoreStatsResponse>(null);
            }

            string statsPath = Path.Combine(StatsDir, record.StatsFileName);
            return Task.Run(() => {
                cancellationToken.ThrowIfCancellationRequested();
                try {
                    return JsonConvert.DeserializeObject<ScoreStatsResponse>(File.ReadAllText(statsPath));
                } catch (Exception ex) {
                    Plugin.Log.Warn($"Failed to read local score stats '{statsPath}': {ex.Message}");
                    return null;
                }
            }, cancellationToken);
        }

        internal async Task<ScoreStatsResponse> ResolveScoreStatsAsync(LeaderboardScore score, LocalPlayRecord localRecord, IScoreSaberApiClient apiClient, CancellationToken cancellationToken) {
            if (localRecord != null) {
                ScoreStatsResponse cached = await ReadCachedStatsAsync(localRecord, cancellationToken);
                if (cached != null) {
                    return cached;
                }
            }

            if (score != null && score.Id > 0 && score.HasReplay) {
                try {
                    ScoreStatsResponse remote = await apiClient.GetScoreStats(score.Id, cancellationToken);
                    if (remote != null) {
                        return remote;
                    }
                } catch (Exception ex) when (!cancellationToken.IsCancellationRequested && !(ex is OperationCanceledException)) {
                    if (localRecord == null) {
                        throw;
                    }

                    Plugin.Log.Debug($"Failed to load remote score stats for {score.Id}, computing from local replay: {ex.Message}");
                }
            }

            return localRecord != null ? await ReadOrComputeStatsAsync(localRecord, cancellationToken) : null;
        }

        internal Task<byte[]> ReadReplayAsync(LocalPlayRecord record, CancellationToken cancellationToken = default) {
            string path = ResolveReplayPath(record);
            if (path == null) {
                return Task.FromResult<byte[]>(null);
            }

            return Task.Run(() => {
                cancellationToken.ThrowIfCancellationRequested();
                if (!File.Exists(path)) {
                    return null;
                }

                try {
                    return File.ReadAllBytes(path);
                } catch (Exception ex) {
                    Plugin.Log.Warn($"Failed to read local play replay '{path}': {ex.Message}");
                    return null;
                }
            }, cancellationToken);
        }

        internal async Task<ScoreStatsResponse> ReadOrComputeStatsAsync(LocalPlayRecord record, CancellationToken cancellationToken = default) {
            if (record == null) {
                return null;
            }

            ScoreStatsResponse cached = await ReadCachedStatsAsync(record, cancellationToken);
            if (cached != null) {
                return cached;
            }

            byte[] replayBytes = await ReadReplayAsync(record, cancellationToken);
            if (replayBytes == null) {
                return null;
            }

            ReplayFile replayFile = await _replayFileCodec.Read(replayBytes);
            cancellationToken.ThrowIfCancellationRequested();
            if (replayFile == null) {
                return null;
            }

            return await Task.Run(() => {
                cancellationToken.ThrowIfCancellationRequested();
                ScoreStatsResponse computed = ReplayStatsCalculator.Calculate(replayFile);
                if (!string.IsNullOrEmpty(record.PlayId)) {
                    string statsFileName = record.PlayId + ".json";
                    if (TryWriteStatsBlob(statsFileName, computed)) {
                        lock (_sync) {
                            record.StatsFileName = statsFileName;
                            PersistCachedLeaderboardLocked(record);
                        }
                    }
                }

                return computed;
            }, cancellationToken);
        }

        private LocalPlayRecord SavePlaySync(LocalPlaySaveRequest request) {
            string playId = Guid.NewGuid().ToString("N");
            DateTime createdAtUtc = DateTime.UtcNow;

            string replayFileName = null;
            if (_settings.Current.saveLocalReplays && request.SerializedReplay != null && request.SerializedReplay.Length > 0) {
                try {
                    Directory.CreateDirectory(_settings.ReplayPath);
                    replayFileName = BuildReplayFileName(request, createdAtUtc, playId);
                    WriteBytesAtomic(Path.Combine(_settings.ReplayPath, replayFileName), request.SerializedReplay);
                } catch (Exception ex) {
                    Plugin.Log.Error($"Failed to write local play replay '{playId}': {ex}");
                    replayFileName = null;
                }
            }

            int maxScoreAtOutcome = request.MaxScoreAtOutcome > 0 ? request.MaxScoreAtOutcome : request.FullMapMaxScore;
            double fullMapAccuracy = ComputeFullMapAccuracy(request);
            double? partialAccuracy = request.PlayOutcome != ScoreSaberPlayOutcome.Clear && maxScoreAtOutcome > 0
                ? Math.Max(0d, Math.Min(1d, (double)request.UnmodifiedScore / maxScoreAtOutcome))
                : (double?)null;

            var record = new LocalPlayRecord {
                PlayId = playId,
                PlayerId = request.PlayerId ?? string.Empty,
                PlayerName = request.PlayerName ?? string.Empty,
                CreatedAtUtc = createdAtUtc,
                SongHash = request.SongHash ?? string.Empty,
                Difficulty = request.Difficulty,
                GameMode = request.GameMode ?? string.Empty,
                SongName = request.SongName ?? string.Empty,
                SongSubName = request.SongSubName ?? string.Empty,
                SongAuthorName = request.SongAuthorName ?? string.Empty,
                LevelAuthorName = request.LevelAuthorName ?? string.Empty,
                Bpm = request.Bpm,
                UnmodifiedScore = request.UnmodifiedScore,
                ModifiedScore = request.ModifiedScore,
                FullMapMaxScore = request.FullMapMaxScore,
                MaxScoreAtOutcome = maxScoreAtOutcome,
                FullMapAccuracy = fullMapAccuracy,
                PartialAccuracy = partialAccuracy,
                Mods = request.Mods != null ? new List<string>(request.Mods) : new List<string>(),
                BadCuts = request.BadCuts,
                MissedNotes = request.MissedNotes,
                MaxCombo = request.MaxCombo,
                FullCombo = request.FullCombo,
                PlayOutcome = request.PlayOutcome,
                PlayOutcomeTime = request.PlayOutcomeTime,
                DeviceHmd = request.DeviceHmd ?? string.Empty,
                DeviceControllerLeft = request.DeviceControllerLeft ?? string.Empty,
                DeviceControllerRight = request.DeviceControllerRight ?? string.Empty,
                ReplayFileName = replayFileName,
                StatsFileName = null,
                Uploaded = false
            };

            lock (_sync) {
                List<LocalPlayRecord> plays = LoadLeaderboardLocked(record.SongHash, record.Difficulty, record.GameMode);
                plays.Insert(0, record);
                PersistLeaderboardLocked(record.SongHash, record.Difficulty, record.GameMode, plays);
            }

            Plugin.Log.Debug($"Saved local play {playId} ({record.PlayOutcome}, acc={record.DisplayAccuracy * 100d:0.00}%, replay={replayFileName != null})");
            PlaySaved?.Invoke(record);
            return record;
        }

        private static LocalPlayRecord MatchInCandidates(IReadOnlyList<LocalPlayRecord> candidates, LeaderboardScore score) {
            if (candidates.Count == 0) {
                return null;
            }

            if (score.Id > 0) {
                for (int i = 0; i < candidates.Count; i++) {
                    if (candidates[i].ServerScoreId == score.Id) {
                        return candidates[i];
                    }
                }
            }

            LocalPlayRecord bestMatch = null;
            double bestDeltaSeconds = double.MaxValue;
            LocalPlayRecord uniqueExact = null;
            int exactCount = 0;

            for (int i = 0; i < candidates.Count; i++) {
                LocalPlayRecord candidate = candidates[i];
                if (candidate.UnmodifiedScore != score.UnmodifiedScore
                    || candidate.PlayOutcome != score.PlayOutcome
                    || candidate.MaxCombo != score.MaxCombo
                    || candidate.MissedNotes != score.MissedNotes
                    || candidate.BadCuts != score.BadCuts) {
                    continue;
                }

                exactCount++;
                uniqueExact = candidate;

                double deltaSeconds = score.CreatedAt != default
                    ? Math.Abs((candidate.CreatedAtUtc - score.CreatedAt).TotalSeconds)
                    : 0d;
                if (deltaSeconds <= 600d && deltaSeconds < bestDeltaSeconds) {
                    bestDeltaSeconds = deltaSeconds;
                    bestMatch = candidate;
                }
            }

            if (bestMatch == null && exactCount == 1) {
                bestMatch = uniqueExact;
            }

            if (bestMatch != null && score.Id > 0 && !bestMatch.ServerScoreId.HasValue) {
                bestMatch.ServerScoreId = score.Id;
            }

            return bestMatch;
        }

        private static LocalPlayRecord[] FilterByPlayer(List<LocalPlayRecord> plays, string playerId) {
            if (string.IsNullOrEmpty(playerId)) {
                return plays.ToArray();
            }

            return plays.Where(p => string.IsNullOrEmpty(p.PlayerId) || string.Equals(p.PlayerId, playerId, StringComparison.Ordinal)).ToArray();
        }

        private static double ComputeFullMapAccuracy(LocalPlaySaveRequest request) {
            if (request.FullMapMaxScore <= 0) {
                return 0d;
            }

            double modMultiplier = request.Mods != null && request.Mods.Count > 0
                ? ScoreSaberGameplayModifiers.FromCodes(request.Mods.ToArray(), false).TotalMultiplier
                : 1d;
            double adjustedMax = request.FullMapMaxScore * modMultiplier;
            if (adjustedMax <= 0d) {
                return 0d;
            }

            int score = request.ModifiedScore > 0 ? request.ModifiedScore : request.UnmodifiedScore;
            return score / adjustedMax;
        }

        private bool TryWriteStatsBlob(string statsFileName, ScoreStatsResponse stats) {
            try {
                Directory.CreateDirectory(StatsDir);
                WriteTextAtomic(Path.Combine(StatsDir, statsFileName), JsonConvert.SerializeObject(stats, CompactJsonSettings));
                return true;
            } catch (Exception ex) {
                Plugin.Log.Warn($"Failed to write local score stats '{statsFileName}': {ex.Message}");
                return false;
            }
        }

        private List<LocalPlayRecord> LoadLeaderboardLocked(string songHash, int difficulty, string gameMode) {
            string key = BuildLeaderboardKey(songHash, difficulty, gameMode);
            if (_leaderboardCache.TryGetValue(key, out List<LocalPlayRecord> cached)) {
                return cached;
            }

            string path = Path.Combine(LeaderboardsDir, key + ".json");
            var list = new List<LocalPlayRecord>();
            if (File.Exists(path)) {
                try {
                    LocalLeaderboardPlaysFile file = JsonConvert.DeserializeObject<LocalLeaderboardPlaysFile>(File.ReadAllText(path));
                    if (file?.Plays != null) {
                        list = file.Plays.OrderByDescending(p => p.CreatedAtUtc).ToList();
                    }
                } catch (Exception ex) {
                    Plugin.Log.Warn($"Failed to load local plays file '{path}': {ex.Message}");
                }
            }

            _leaderboardCache[key] = list;
            return list;
        }

        private void PersistCachedLeaderboardLocked(LocalPlayRecord record) {
            string key = BuildLeaderboardKey(record.SongHash, record.Difficulty, record.GameMode);
            if (_leaderboardCache.TryGetValue(key, out List<LocalPlayRecord> plays)) {
                PersistLeaderboardLocked(record.SongHash, record.Difficulty, record.GameMode, plays);
            }
        }

        private void PersistLeaderboardLocked(string songHash, int difficulty, string gameMode, List<LocalPlayRecord> plays) {
            try {
                Directory.CreateDirectory(LeaderboardsDir);
                string key = BuildLeaderboardKey(songHash, difficulty, gameMode);
                var payload = new LocalLeaderboardPlaysFile {
                    Version = 1,
                    SongHash = songHash,
                    Difficulty = difficulty,
                    GameMode = gameMode,
                    Plays = plays
                };

                WriteTextAtomic(Path.Combine(LeaderboardsDir, key + ".json"), JsonConvert.SerializeObject(payload, PrettyJsonSettings));
            } catch (Exception ex) {
                Plugin.Log.Error($"Failed to persist local plays for {songHash}: {ex}");
            }
        }

        private string ResolveReplayPath(LocalPlayRecord record) {
            if (record == null || string.IsNullOrEmpty(record.ReplayFileName)) {
                return null;
            }

            string directPath = Path.Combine(_settings.ReplayPath, record.ReplayFileName);
            if (File.Exists(directPath)) {
                return directPath;
            }

            string legacySubfolderPath = Path.Combine(LegacyPlayReplaysDir, record.ReplayFileName);
            return File.Exists(legacySubfolderPath) ? legacySubfolderPath : null;
        }

        private static string BuildReplayFileName(LocalPlaySaveRequest request, DateTime createdAtUtc, string playId) {
            string playerId = string.IsNullOrEmpty(request.PlayerId) ? "local" : request.PlayerId.ReplaceInvalidChars();
            string songHash = (request.SongHash ?? string.Empty).ReplaceInvalidChars();
            BeatmapDifficulty difficulty = ScoreSaberBeatmapKey.ToBeatmapDifficulty(request.Difficulty);
            string characteristic = ScoreSaberBeatmapKey.ToCharacteristicName(request.GameMode);
            characteristic = string.IsNullOrEmpty(characteristic) ? "Standard" : characteristic.ReplaceInvalidChars();
            string timestamp = createdAtUtc.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture);
            string shortId = playId.Length > 8 ? playId.Substring(0, 8) : playId;
            return SettingsService.ReplayFileNameFor(playerId, songHash, difficulty, characteristic, $"{timestamp}-{shortId}");
        }

        private static string BuildLeaderboardKey(string songHash, int difficulty, string gameMode) =>
            $"{(songHash ?? string.Empty).ToLowerInvariant().ReplaceInvalidChars()}-{difficulty}-{(gameMode ?? string.Empty).ReplaceInvalidChars()}";

        private static void WriteTextAtomic(string path, string content) {
            string tempPath = path + ".tmp";
            File.WriteAllText(tempPath, content);
            ReplaceFile(tempPath, path);
        }

        private static void WriteBytesAtomic(string path, byte[] content) {
            string tempPath = path + ".tmp";
            File.WriteAllBytes(tempPath, content);
            ReplaceFile(tempPath, path);
        }

        private static void ReplaceFile(string tempPath, string destinationPath) {
            if (File.Exists(destinationPath)) {
                File.Replace(tempPath, destinationPath, destinationBackupFileName: null);
            } else {
                File.Move(tempPath, destinationPath);
            }
        }
    }
}
