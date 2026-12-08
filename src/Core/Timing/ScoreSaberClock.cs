using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Zenject;

namespace ScoreSaber.Core.Timing {
    internal sealed class ScoreSaberClock : IInitializable, IDisposable {
        private const int NtpPort = 123;
        private const int NtpPacketSize = 48;
        private const int NtpTimeoutMs = 1500;
        private const int MaxAcceptedRoundTripMs = 5000;
        private const long NtpUnixEpochOffsetSeconds = 2208988800L;
        private const long LudusServerTimeAccuracyMs = 1000;
        private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(10);
        private static readonly TimeSpan StaleNtpThreshold = TimeSpan.FromTicks(RefreshInterval.Ticks * 3);
        private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(30);
        private static readonly string[] NtpServers = {
            "time.cloudflare.com",
            "time.google.com",
            "pool.ntp.org",
            "time.windows.com"
        };

        private readonly object _lock = new object();
        private CancellationTokenSource _cancellation;
        private ClockSample _networkAnchor;

        public void Initialize() {
            _cancellation = new CancellationTokenSource();
            RefreshLoop(_cancellation.Token).RunTask();
        }

        public void Dispose() {
            try {
                _cancellation?.Cancel();
                _cancellation?.Dispose();
            } catch (Exception ex) {
                Plugin.Log.Warn($"ScoreSaber clock: failed to stop sync loop: {ex.Message}");
            }

            _cancellation = null;
        }

        internal long UnixTimeMilliseconds() {
            ClockSample anchor;
            lock (_lock) {
                anchor = _networkAnchor;
            }

            if (anchor == null) {
                return LocalUnixTimeMilliseconds();
            }

            return anchor.UnixMs + ElapsedMilliseconds(anchor.StopwatchTicks, Stopwatch.GetTimestamp());
        }

        internal long MonotonicMilliseconds() {
            return StopwatchTicksToMilliseconds(Stopwatch.GetTimestamp());
        }

        internal void RecordLudusServerTime(long serverTimeUnixMs) {
            if (serverTimeUnixMs <= 0) {
                return;
            }

            long localUnixMs = LocalUnixTimeMilliseconds();
            var sample = new ClockSample(
                serverTimeUnixMs,
                Stopwatch.GetTimestamp(),
                LudusServerTimeAccuracyMs,
                serverTimeUnixMs - localUnixMs,
                "Ludus server",
                isNtp: false);
            ApplySample(sample, false);
        }

        private async Task RefreshLoop(CancellationToken cancellationToken) {
            bool failureLogged = false;

            try {
                while (!cancellationToken.IsCancellationRequested) {
                    bool synchronized = await TrySynchronize(cancellationToken).ConfigureAwait(false);
                    if (synchronized) {
                        failureLogged = false;
                    } else if (!failureLogged) {
                        failureLogged = true;
                        Plugin.Log.Warn("ScoreSaber clock: NTP sync failed; using local clock until retry.");
                    }

                    TimeSpan delay = synchronized ? RefreshInterval : RetryInterval;
                    await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                }
            } catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
            }
        }

        private async Task<bool> TrySynchronize(CancellationToken cancellationToken) {
            try {
                Task<ClockSample>[] tasks = NtpServers.Select(server => QueryNtpServerAsync(server, cancellationToken)).ToArray();
                ClockSample[] samples = await Task.WhenAll(tasks).ConfigureAwait(false);
                ClockSample bestSample = samples
                    .Where(sample => sample != null)
                    .OrderBy(sample => sample.AccuracyMs)
                    .FirstOrDefault();

                if (bestSample == null) {
                    return false;
                }

                ApplySample(bestSample, true);
                return true;
            } catch (OperationCanceledException) {
                throw;
            } catch (Exception ex) {
                Plugin.Log.Debug($"ScoreSaber clock: NTP sync failed: {ex.Message}");
                return false;
            }
        }

        private static async Task<ClockSample> QueryNtpServerAsync(string server, CancellationToken cancellationToken) {
            try {
                IPAddress[] addresses = await ResolveAddressesAsync(server, cancellationToken).ConfigureAwait(false);
                foreach (IPAddress address in addresses) {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (address.AddressFamily != AddressFamily.InterNetwork && address.AddressFamily != AddressFamily.InterNetworkV6) {
                        continue;
                    }

                    ClockSample sample = await QueryNtpAddressAsync(server, address, cancellationToken).ConfigureAwait(false);
                    if (sample != null) {
                        return sample;
                    }
                }
            } catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
                throw;
            } catch (Exception ex) {
                Plugin.Log.Debug($"ScoreSaber clock: {server} did not answer NTP: {ex.Message}");
            }

            return null;
        }

        private static async Task<IPAddress[]> ResolveAddressesAsync(string server, CancellationToken cancellationToken) {
            Task<IPAddress[]> dnsTask = Dns.GetHostAddressesAsync(server);
            using (var delayCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)) {
                Task delayTask = Task.Delay(NtpTimeoutMs, delayCts.Token);
                Task completed = await Task.WhenAny(dnsTask, delayTask).ConfigureAwait(false);
                if (completed != dnsTask) {
                    _ = dnsTask.ContinueWith(task => _ = task.Exception, TaskContinuationOptions.OnlyOnFaulted);
                    cancellationToken.ThrowIfCancellationRequested();
                    return Array.Empty<IPAddress>();
                }

                delayCts.Cancel();
            }

            return await dnsTask.ConfigureAwait(false);
        }

        private static async Task<ClockSample> QueryNtpAddressAsync(string server, IPAddress address, CancellationToken cancellationToken) {
            try {
                using (var client = new UdpClient(address.AddressFamily))
                using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)) {
                    timeoutCts.CancelAfter(NtpTimeoutMs);
                    using (timeoutCts.Token.Register(client.Close)) {
                        byte[] request = new byte[NtpPacketSize];
                        request[0] = 0x23;
                        long t1UnixMs = LocalUnixTimeMilliseconds();
                        WriteNtpTimestamp(request, 40, t1UnixMs);

                        await client.SendAsync(request, request.Length, new IPEndPoint(address, NtpPort)).ConfigureAwait(false);
                        UdpReceiveResult result = await client.ReceiveAsync().ConfigureAwait(false);
                        long t4UnixMs = LocalUnixTimeMilliseconds();
                        long t4StopwatchTicks = Stopwatch.GetTimestamp();

                        if (!result.RemoteEndPoint.Address.Equals(address) || result.RemoteEndPoint.Port != NtpPort) {
                            return null;
                        }

                        byte[] response = result.Buffer;
                        if (!IsValidNtpResponse(response, request)) {
                            return null;
                        }

                        long t2UnixMs = ReadNtpTimestamp(response, 32);
                        long t3UnixMs = ReadNtpTimestamp(response, 40);
                        long roundTripMs = (t4UnixMs - t1UnixMs) - (t3UnixMs - t2UnixMs);
                        if (roundTripMs < 0 || roundTripMs > MaxAcceptedRoundTripMs) {
                            return null;
                        }

                        long offsetMs = ((t2UnixMs - t1UnixMs) + (t3UnixMs - t4UnixMs)) / 2;
                        return new ClockSample(t4UnixMs + offsetMs, t4StopwatchTicks, roundTripMs, offsetMs, $"NTP {server}", isNtp: true);
                    }
                }
            } catch (SocketException) {
                cancellationToken.ThrowIfCancellationRequested();
            } catch (ObjectDisposedException) {
                cancellationToken.ThrowIfCancellationRequested();
            } catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) {
            }

            return null;
        }

        private void ApplySample(ClockSample sample, bool logSync) {
            bool applied = false;
            lock (_lock) {
                if (ShouldReplaceAnchor(_networkAnchor, sample)) {
                    _networkAnchor = sample;
                    applied = true;
                }
            }

            if (applied && logSync) {
                Plugin.Log.Info($"ScoreSaber clock: synchronized with {sample.Source} (offset {sample.OffsetMs:+0;-0;0}ms, accuracy ~= {sample.AccuracyMs}ms).");
            }
        }

        private static bool ShouldReplaceAnchor(ClockSample current, ClockSample candidate) {
            if (current == null || candidate.IsNtp) {
                return true;
            }

            long elapsedMs = ElapsedMilliseconds(current.StopwatchTicks, candidate.StopwatchTicks);
            if (current.IsNtp) {
                return elapsedMs > (long)StaleNtpThreshold.TotalMilliseconds;
            }

            return candidate.AccuracyMs < current.AccuracyMs || elapsedMs >= (long)RefreshInterval.TotalMilliseconds;
        }

        private static bool IsValidNtpResponse(byte[] response, byte[] request) {
            if (response == null || response.Length < NtpPacketSize) {
                return false;
            }

            int leapIndicator = (response[0] >> 6) & 0x3;
            int mode = response[0] & 0x7;
            int stratum = response[1];
            if (leapIndicator == 3 || (mode != 4 && mode != 5) || stratum == 0) {
                return false;
            }

            for (int i = 0; i < 8; i++) {
                if (response[24 + i] != request[40 + i]) {
                    return false;
                }
            }

            return HasNonZeroTimestamp(response, 32) && HasNonZeroTimestamp(response, 40);
        }

        private static bool HasNonZeroTimestamp(byte[] bytes, int offset) {
            for (int i = 0; i < 8; i++) {
                if (bytes[offset + i] != 0) {
                    return true;
                }
            }

            return false;
        }

        private static long LocalUnixTimeMilliseconds() {
            return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        private static long ReadNtpTimestamp(byte[] bytes, int offset) {
            ulong seconds =
                ((ulong)bytes[offset] << 24) |
                ((ulong)bytes[offset + 1] << 16) |
                ((ulong)bytes[offset + 2] << 8) |
                bytes[offset + 3];
            ulong fraction =
                ((ulong)bytes[offset + 4] << 24) |
                ((ulong)bytes[offset + 5] << 16) |
                ((ulong)bytes[offset + 6] << 8) |
                bytes[offset + 7];

            long unixSeconds = (long)seconds - NtpUnixEpochOffsetSeconds;
            long fractionMs = (long)((fraction * 1000UL) >> 32);
            return unixSeconds * 1000L + fractionMs;
        }

        private static void WriteNtpTimestamp(byte[] bytes, int offset, long unixMs) {
            ulong seconds = (ulong)(unixMs / 1000L + NtpUnixEpochOffsetSeconds);
            ulong fraction = (ulong)((unixMs % 1000L) * 0x100000000L / 1000L);

            bytes[offset] = (byte)(seconds >> 24);
            bytes[offset + 1] = (byte)(seconds >> 16);
            bytes[offset + 2] = (byte)(seconds >> 8);
            bytes[offset + 3] = (byte)seconds;
            bytes[offset + 4] = (byte)(fraction >> 24);
            bytes[offset + 5] = (byte)(fraction >> 16);
            bytes[offset + 6] = (byte)(fraction >> 8);
            bytes[offset + 7] = (byte)fraction;
        }

        private static long ElapsedMilliseconds(long startTicks, long endTicks) {
            long elapsedTicks = endTicks - startTicks;
            return elapsedTicks / Stopwatch.Frequency * 1000L + elapsedTicks % Stopwatch.Frequency * 1000L / Stopwatch.Frequency;
        }

        private static long StopwatchTicksToMilliseconds(long ticks) {
            return ticks / Stopwatch.Frequency * 1000L + ticks % Stopwatch.Frequency * 1000L / Stopwatch.Frequency;
        }

        private sealed class ClockSample {
            internal ClockSample(long unixMs, long stopwatchTicks, long accuracyMs, long offsetMs, string source, bool isNtp) {
                UnixMs = unixMs;
                StopwatchTicks = stopwatchTicks;
                AccuracyMs = Math.Max(0, accuracyMs);
                OffsetMs = offsetMs;
                Source = source;
                IsNtp = isNtp;
            }

            internal long UnixMs { get; }
            internal long StopwatchTicks { get; }
            internal long AccuracyMs { get; }
            internal long OffsetMs { get; }
            internal string Source { get; }
            internal bool IsNtp { get; }
        }
    }
}
