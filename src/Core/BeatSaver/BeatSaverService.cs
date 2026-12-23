using IPA.Utilities.Async;
using Newtonsoft.Json;
using SongCore;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace ScoreSaber.Core.BeatSaver {
    internal class BeatSaverService {
        private const int DownloadAttemptCount = 3;
        private const int DownloadRetryDelayMs = 750;
        private const int DownloadTimeoutSeconds = 45;
        private const int SongRefreshTimeoutMs = 30000;
        private static readonly TimeSpan DownloadStallTimeout = TimeSpan.FromSeconds(30);
        private static readonly object SongsLoadedLock = new object();
        private static readonly List<TaskCompletionSource<bool>> SongsLoadedCompletions = new List<TaskCompletionSource<bool>>();
        private static readonly object MapDownloadsLock = new object();
        private static readonly Dictionary<string, Task> MapDownloadsByHash = new Dictionary<string, Task>(StringComparer.OrdinalIgnoreCase);

        private readonly Http _http;

        internal BeatSaverService(Http http) {
            _http = http;
        }

        internal async Task<BeatSaverMap> GetMapByHash(string hash, CancellationToken cancellationToken) {
            string trimmedHash = hash?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(trimmedHash)) {
                throw new ArgumentException("BeatSaver hash is required", nameof(hash));
            }

            string response = await _http.GetRawAsync($"https://api.beatsaver.com/maps/hash/{trimmedHash.ToLowerInvariant()}");
            cancellationToken.ThrowIfCancellationRequested();
            return JsonConvert.DeserializeObject<BeatSaverMap>(response);
        }

        internal async Task<BeatSaverMap> GetMapById(string id, CancellationToken cancellationToken) {
            if (string.IsNullOrWhiteSpace(id)) {
                throw new ArgumentException("BeatSaver id is required", nameof(id));
            }

            string response = await _http.GetRawAsync($"https://api.beatsaver.com/maps/id/{id.Trim()}");
            cancellationToken.ThrowIfCancellationRequested();
            return JsonConvert.DeserializeObject<BeatSaverMap>(response);
        }

        internal async Task DownloadMapByHash(string hash, BeatSaverVersion version, CancellationToken cancellationToken) {
            string trimmedHash = hash?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(trimmedHash)) {
                throw new ArgumentException("BeatSaver hash is required", nameof(hash));
            }

            if (!IsDownloadableHash(trimmedHash)) {
                throw new ArgumentException("BeatSaver hash must be a 40-character SHA1", nameof(hash));
            }

            string lowerHash = trimmedHash.ToLowerInvariant();
            string cdnUrl = $"https://cdn.beatsaver.com/{lowerHash}.zip";
            var urls = new List<string>(2);
            if (!string.IsNullOrWhiteSpace(version?.DownloadUrl)) {
                urls.Add(version.DownloadUrl.Trim());
            }
            if (!urls.Any(existing => string.Equals(existing, cdnUrl, StringComparison.OrdinalIgnoreCase))) {
                urls.Add(cdnUrl);
            }

            string customSongsPath = Path.GetFullPath(CustomLevelPathHelper.customLevelsDirectoryPath);
            string customSongPath = Path.Combine(customSongsPath, lowerHash);
            string tempRootPath = Path.Combine(customSongsPath, $".ss-{lowerHash.Substring(0, 8)}-{Guid.NewGuid():N}");
            string tempSongPath = Path.Combine(tempRootPath, "song");
            string zipPath = Path.Combine(tempRootPath, $"{lowerHash}.zip");

            try {
                Directory.CreateDirectory(customSongsPath);
                Directory.CreateDirectory(tempRootPath);
                TrySetHidden(tempRootPath, true);

                await DownloadAndExtractMap(urls, zipPath, tempSongPath, cancellationToken);
                TrySetHidden(tempRootPath, false);
                ReplaceDirectory(tempSongPath, customSongPath);
            } finally {
                TryDelete(zipPath);
                TryDeleteDirectory(tempRootPath);
            }
        }

        internal static bool IsDownloadableHash(string hash) {
            string trimmed = hash?.Trim();
            return trimmed != null && trimmed.Length == 40 && trimmed.All(Uri.IsHexDigit);
        }

        internal async Task DownloadAndRefresh(string hash, BeatSaverVersion version, CancellationToken cancellationToken, Action onRefreshing = null) {
            string trimmedHash = hash?.Trim() ?? string.Empty;
            while (true) {
                Task downloadTask;
                bool joined;
                lock (MapDownloadsLock) {
                    joined = MapDownloadsByHash.TryGetValue(trimmedHash, out downloadTask);
                    if (!joined) {
                        downloadTask = DownloadAndRefreshCore(trimmedHash, version, onRefreshing, cancellationToken);
                        MapDownloadsByHash[trimmedHash] = downloadTask;
                    }
                }

                try {
                    await downloadTask;
                    return;
                } catch (OperationCanceledException) when (joined && !cancellationToken.IsCancellationRequested) {
                    // the caller that started this download cancelled it, so go again with our own token
                } finally {
                    lock (MapDownloadsLock) {
                        if (MapDownloadsByHash.TryGetValue(trimmedHash, out Task currentTask) && ReferenceEquals(currentTask, downloadTask)) {
                            MapDownloadsByHash.Remove(trimmedHash);
                        }
                    }
                }
            }
        }

        internal async Task RefreshSongs(CancellationToken cancellationToken) {
            await WaitForCurrentSongRefresh(cancellationToken);
            await StartSongRefresh(cancellationToken);
        }

        private async Task DownloadAndRefreshCore(string hash, BeatSaverVersion version, Action onRefreshing, CancellationToken cancellationToken) {
            await DownloadMapByHash(hash, version, cancellationToken);
            onRefreshing?.Invoke();
            await RefreshSongs(cancellationToken);
        }

        private static async Task WaitForCurrentSongRefresh(CancellationToken cancellationToken) {
            if (!Loader.AreSongsLoading) {
                return;
            }

            var songsLoaded = new TaskCompletionSource<bool>();
            EventInfo songsLoadedEvent = RegisterSongsLoadedWait(songsLoaded, out Delegate handler);
            try {
                if (Loader.AreSongsLoading) {
                    await WaitForSongsLoaded(songsLoaded, cancellationToken);
                }
            } finally {
                UnregisterSongsLoadedWait(songsLoadedEvent, handler, songsLoaded);
            }
        }

        private static async Task StartSongRefresh(CancellationToken cancellationToken) {
            var songsLoaded = new TaskCompletionSource<bool>();
            EventInfo songsLoadedEvent = RegisterSongsLoadedWait(songsLoaded, out Delegate handler);
            try {
                await UnityMainThreadTaskScheduler.Factory.StartNew(() => Loader.Instance.RefreshSongs(false));
                await WaitForSongsLoaded(songsLoaded, cancellationToken);
            } finally {
                UnregisterSongsLoadedWait(songsLoadedEvent, handler, songsLoaded);
            }
        }

        private static async Task WaitForSongsLoaded(TaskCompletionSource<bool> songsLoaded, CancellationToken cancellationToken) {
            Task timeout = Task.Delay(SongRefreshTimeoutMs, cancellationToken);
            Task completed = await Task.WhenAny(songsLoaded.Task, timeout);
            if (completed != songsLoaded.Task) {
                cancellationToken.ThrowIfCancellationRequested();
                throw new TimeoutException("Timed out waiting for SongCore to refresh songs");
            }
        }

        private static EventInfo RegisterSongsLoadedWait(TaskCompletionSource<bool> songsLoaded, out Delegate handler) {
            EventInfo songsLoadedEvent = typeof(Loader).GetEvent("SongsLoadedEvent");
            MethodInfo handlerMethod = typeof(BeatSaverService).GetMethod(nameof(SongsLoaded), BindingFlags.NonPublic | BindingFlags.Static);
            handler = Delegate.CreateDelegate(songsLoadedEvent.EventHandlerType, handlerMethod);
            lock (SongsLoadedLock) {
                SongsLoadedCompletions.Add(songsLoaded);
            }
            songsLoadedEvent.AddEventHandler(null, handler);
            return songsLoadedEvent;
        }

        private static void UnregisterSongsLoadedWait(EventInfo songsLoadedEvent, Delegate handler, TaskCompletionSource<bool> songsLoaded) {
            songsLoadedEvent.RemoveEventHandler(null, handler);
            lock (SongsLoadedLock) {
                SongsLoadedCompletions.Remove(songsLoaded);
            }
        }

        private static void SongsLoaded(object loader, object songs) {
            TaskCompletionSource<bool>[] completions;
            lock (SongsLoadedLock) {
                completions = SongsLoadedCompletions.ToArray();
            }

            foreach (TaskCompletionSource<bool> completion in completions) {
                completion.TrySetResult(true);
            }
        }

        internal BeatSaverVersion SelectVersion(BeatSaverMap map, string hash) {
            string trimmedHash = hash?.Trim() ?? string.Empty;
            BeatSaverVersion[] versions = map?.Versions ?? Array.Empty<BeatSaverVersion>();
            return versions.FirstOrDefault(version => string.Equals(version.Hash, trimmedHash, StringComparison.OrdinalIgnoreCase)) ??
                versions.FirstOrDefault();
        }

        internal BeatSaverDifficulty SelectDifficulty(BeatSaverVersion version, string difficulty) {
            BeatSaverDifficulty[] diffs = version?.Diffs ?? Array.Empty<BeatSaverDifficulty>();
            string target = difficulty?.Replace("+", "Plus") ?? string.Empty;
            return diffs.FirstOrDefault(diff => string.Equals(diff.Difficulty?.Replace("+", "Plus") ?? string.Empty, target, StringComparison.OrdinalIgnoreCase)) ??
                diffs.FirstOrDefault();
        }

        private async Task DownloadAndExtractMap(IReadOnlyList<string> urls, string zipPath, string tempSongPath, CancellationToken cancellationToken) {
            Exception lastError = null;

            foreach (string url in urls) {
                for (int attempt = 1; attempt <= DownloadAttemptCount; attempt++) {
                    cancellationToken.ThrowIfCancellationRequested();
                    TryDelete(zipPath);
                    TryDeleteDirectory(tempSongPath);

                    try {
                        await DownloadZipToFile(url, zipPath, cancellationToken);
                        var zipFile = new FileInfo(zipPath);
                        if (!zipFile.Exists || zipFile.Length == 0) {
                            throw new BeatSaverDownloadException("downloaded zip was empty", true);
                        }
                        Directory.CreateDirectory(tempSongPath);
                        ExtractZip(zipPath, tempSongPath, cancellationToken);
                        TryDelete(zipPath);
                        return;
                    } catch (OperationCanceledException) {
                        throw;
                    } catch (Exception ex) {
                        lastError = ex;
                        Plugin.Log.Warn($"BeatSaver map download failed from {url} (attempt {attempt}/{DownloadAttemptCount}): {ex.Message}");
                        TryDelete(zipPath);
                        TryDeleteDirectory(tempSongPath);

                        bool retryable = ex is BeatSaverDownloadException downloadEx
                            ? downloadEx.Retryable
                            : ex is IOException || ex is InvalidDataException;
                        if (attempt >= DownloadAttemptCount || !retryable) {
                            break;
                        }

                        await Task.Delay(DownloadRetryDelayMs * attempt, cancellationToken);
                    }
                }
            }

            throw new IOException("Failed to download BeatSaver map zip", lastError);
        }

        private async Task DownloadZipToFile(string url, string zipPath, CancellationToken cancellationToken) {
            using (UnityWebRequest request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET)) {
                foreach (var header in _http.PersistentRequestHeaders) {
                    request.SetRequestHeader(header.Key, header.Value);
                }

                request.timeout = DownloadTimeoutSeconds;
                request.downloadHandler = new DownloadHandlerFile(zipPath) {
                    removeFileOnAbort = true
                };

                AsyncOperation asyncOperation = request.SendWebRequest();
                ulong downloadedBytes = 0;
                DateTime lastProgressAt = DateTime.UtcNow;

                try {
                    while (!asyncOperation.isDone) {
                        cancellationToken.ThrowIfCancellationRequested();

                        if (request.downloadedBytes > downloadedBytes) {
                            downloadedBytes = request.downloadedBytes;
                            lastProgressAt = DateTime.UtcNow;
                        } else if (DateTime.UtcNow - lastProgressAt > DownloadStallTimeout) {
                            request.Abort();
                            throw new BeatSaverDownloadException("download stalled", true);
                        }

                        await Task.Delay(100, cancellationToken);
                    }
                } catch (OperationCanceledException) {
                    request.Abort();
                    throw;
                }

                if (request.IsConnectionError() || request.IsProtocolError()) {
                    throw CreateDownloadException(request);
                }
            }
        }

        private static void ExtractZip(string zipPath, string tempSongPath, CancellationToken cancellationToken) {
            int extractedFiles = 0;
            string rootPath = Path.GetFullPath(tempSongPath);
            if (!rootPath.EndsWith(Path.DirectorySeparatorChar.ToString())) {
                rootPath += Path.DirectorySeparatorChar;
            }

            using (ZipArchive archive = ZipFile.OpenRead(zipPath)) {
                foreach (ZipArchiveEntry entry in archive.Entries) {
                    cancellationToken.ThrowIfCancellationRequested();

                    string destinationPath = Path.GetFullPath(Path.Combine(tempSongPath, entry.FullName));
                    if (!destinationPath.StartsWith(rootPath, StringComparison.OrdinalIgnoreCase)) {
                        throw new BeatSaverDownloadException("downloaded zip contained an unsafe path", false);
                    }

                    if (string.IsNullOrEmpty(entry.Name)) {
                        Directory.CreateDirectory(destinationPath);
                        continue;
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(destinationPath));
                    entry.ExtractToFile(destinationPath);
                    extractedFiles++;
                }
            }

            if (extractedFiles == 0) {
                throw new BeatSaverDownloadException("downloaded zip did not contain map files", true);
            }
        }

        private static void ReplaceDirectory(string sourcePath, string destinationPath) {
            string backupPath = null;
            bool replaced = false;

            if (Directory.Exists(destinationPath)) {
                backupPath = $"{destinationPath}.{Guid.NewGuid():N}.backup";
                Directory.Move(destinationPath, backupPath);
            }

            try {
                Directory.Move(sourcePath, destinationPath);
                replaced = true;
            } catch {
                TryRestoreDirectory(backupPath, destinationPath);
                throw;
            } finally {
                if (replaced && backupPath != null) {
                    TryDeleteDirectory(backupPath);
                }
            }
        }

        private static void TryRestoreDirectory(string backupPath, string destinationPath) {
            if (backupPath == null || Directory.Exists(destinationPath) || !Directory.Exists(backupPath)) {
                return;
            }

            try {
                Directory.Move(backupPath, destinationPath);
            } catch (IOException ex) {
                Plugin.Log.Warn($"Unable to restore previous BeatSaver map folder: {ex.Message}");
            } catch (UnauthorizedAccessException ex) {
                Plugin.Log.Warn($"Unable to restore previous BeatSaver map folder: {ex.Message}");
            }
        }

        private static BeatSaverDownloadException CreateDownloadException(UnityWebRequest request) {
            int statusCode = (int)request.responseCode;
            string message = !string.IsNullOrEmpty(request.error)
                ? request.error
                : statusCode > 0
                    ? $"HTTP {statusCode}"
                    : "download request failed";
            bool retryable = request.IsConnectionError() || statusCode == 0 || statusCode == 408 || statusCode == 429 || statusCode >= 500;

            return new BeatSaverDownloadException(message, retryable);
        }

        private static void TryDelete(string path) {
            try {
                File.Delete(path);
            } catch (IOException ex) {
                Plugin.Log.Warn($"Unable to delete BeatSaver map zip: {ex.Message}");
            } catch (UnauthorizedAccessException ex) {
                Plugin.Log.Warn($"Unable to delete BeatSaver map zip: {ex.Message}");
            }
        }

        private static void TrySetHidden(string path, bool hidden) {
            try {
                FileAttributes attributes = File.GetAttributes(path);
                File.SetAttributes(path, hidden ? attributes | FileAttributes.Hidden : attributes & ~FileAttributes.Hidden);
            } catch (IOException ex) {
                Plugin.Log.Warn($"Unable to update BeatSaver map temp folder attributes: {ex.Message}");
            } catch (UnauthorizedAccessException ex) {
                Plugin.Log.Warn($"Unable to update BeatSaver map temp folder attributes: {ex.Message}");
            }
        }

        private static void TryDeleteDirectory(string path) {
            try {
                if (Directory.Exists(path)) {
                    Directory.Delete(path, true);
                }
            } catch (IOException ex) {
                Plugin.Log.Warn($"Unable to delete BeatSaver map folder: {ex.Message}");
            } catch (UnauthorizedAccessException ex) {
                Plugin.Log.Warn($"Unable to delete BeatSaver map folder: {ex.Message}");
            }
        }

        private sealed class BeatSaverDownloadException : Exception {
            internal bool Retryable { get; }

            internal BeatSaverDownloadException(string message, bool retryable) : base(message) {
                Retryable = retryable;
            }
        }
    }
}
