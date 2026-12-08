using IPA.Utilities.Async;
using ScoreSaber.Core.Api;
using ScoreSaber.Core.Api.Generated;
using ScoreSaber.Core.BeatSaver;
using ScoreSaber.Features.Leaderboards.UI;
using ScoreSaber.Features.Live.Compete.Domain;
using ScoreSaber.Features.Live.Compete.Services;
using ScoreSaber.Features.Live.Ludus.Domain;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Players.Services;
using ScoreSaber.Live.V1;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace ScoreSaber.Features.Live.Ludus.Services {
    internal enum LiveChatLinkKind {
        ExternalUrl,
        BeatSaverId,
        BeatSaverHash,
        ScoreSaberMapId,
        ScoreSaberLeaderboardId
    }

    internal sealed class LiveChatLinkTarget {
        internal LiveChatLinkKind Kind { get; set; }
        internal string Value { get; set; }
        internal string SecondaryValue { get; set; }
        internal string Url { get; set; }
    }

    internal sealed class LiveChatLinkService {
        private static readonly char[] TokenTrimChars = { '.', ',', ';', ':', ')', ']', '}', '>', '"' };
        private static readonly char[] WhitespaceChars = { ' ', '\n', '\r', '\t' };
        private static readonly char[] UrlSegmentSeparators = { '/', '?', '&', '=', '#' };
        private static readonly string DefaultNameColorHex = "#" + ColorUtility.ToHtmlStringRGB(LeaderboardStyle.Foreground);

        private readonly BeatSaverService _beatSaver;
        private readonly IScoreSaberApiClient _apiClient;
        private readonly CompeteSongService _songService;
        private readonly LiveChatSongNavigator _songNavigator;
        private readonly LudusSessionService _ludusSession;
        private readonly LocalPlayerPanelSession _localPlayerPanelSession;
        private readonly Dictionary<string, ResolvedPlayerIdentity> _players = new Dictionary<string, ResolvedPlayerIdentity>();
        private readonly Dictionary<string, string> _mapNames = new Dictionary<string, string>();
        private readonly HashSet<string> _pendingPlayerNames = new HashSet<string>();
        private readonly HashSet<string> _pendingMapNames = new HashSet<string>();

        internal event Action<string, bool> StatusChanged;
        internal event Action ResolvedTextChanged;

        internal LiveChatLinkService(
            BeatSaverService beatSaver,
            IScoreSaberApiClient apiClient,
            CompeteSongService songService,
            LiveChatSongNavigator songNavigator,
            LudusSessionService ludusSession,
            LocalPlayerPanelSession localPlayerPanelSession) {

            _beatSaver = beatSaver;
            _apiClient = apiClient;
            _songService = songService;
            _songNavigator = songNavigator;
            _ludusSession = ludusSession;
            _localPlayerPanelSession = localPlayerPanelSession;
        }

        internal LiveChatLinkTarget FirstLink(string text) {
            if (string.IsNullOrWhiteSpace(text)) {
                return null;
            }

            string[] tokens = text.Split(WhitespaceChars, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < tokens.Length; i++) {
                string token = tokens[i].TrimStart('<', '"', '(', '[').TrimEnd(TokenTrimChars);
                if ((token.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                    || token.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                    && TryResolveUrl(token, out LiveChatLinkTarget urlTarget)) {
                    return urlTarget;
                }

                if (TryExtractBeatSaverId(tokens, i, out string bsrId)) {
                    return new LiveChatLinkTarget {
                        Kind = LiveChatLinkKind.BeatSaverId,
                        Value = bsrId,
                        Url = $"https://beatsaver.com/maps/{bsrId}"
                    };
                }
            }

            return null;
        }

        internal string DisplaySenderRichName(LiveChatEntry entry) {
            string playerId = entry?.SenderPlayerId;
            if (TryGetResolvedPlayer(playerId, out ResolvedPlayerIdentity identity) && !string.IsNullOrWhiteSpace(identity.PlainName)) {
                return FormatSafeColoredName(identity.RawName, identity.RoleColorHex);
            }

            string rawSender = CollapseSpaces(entry?.SenderName);
            string plainSender = StripDisplayMarkup(rawSender);
            if (!string.IsNullOrWhiteSpace(plainSender) && plainSender != "Player") {
                return FormatSafeColoredName(rawSender, DefaultNameColorHex);
            }

            string fallback = string.IsNullOrWhiteSpace(playerId) || playerId.Length < 6 || !IsDigits(playerId) ? "Unknown" : "Loading player";
            return FormatSafeColoredName(fallback, DefaultNameColorHex);
        }

        internal string DisplayText(LiveChatEntry entry) {
            if (entry == null || entry.IsChat) {
                return entry?.Text ?? string.Empty;
            }

            string text = entry.Text ?? string.Empty;
            string roomSuffix = text.EndsWith(" joined the room", StringComparison.Ordinal)
                ? " joined the room"
                : text.EndsWith(" left the room", StringComparison.Ordinal)
                    ? " left the room"
                    : null;
            if (roomSuffix != null) {
                string subject = text.Substring(0, text.Length - roomSuffix.Length);
                if (!string.IsNullOrEmpty(subject)) {
                    bool isRawId = subject.Length >= 15 && subject.Length <= 20 && IsDigits(subject);
                    string playerName = LogPlayerName(entry, isRawId ? string.Empty : subject, isRawId ? subject : string.Empty);
                    return playerName + roomSuffix;
                }
            }

            if (text.StartsWith("Loaded map", StringComparison.OrdinalIgnoreCase) && text.Length > 10 && char.IsWhiteSpace(text[10])) {
                string remainder = text.Substring(10).TrimStart();
                if (remainder.Length >= 40 && IsHex(remainder, 0, 40) && (remainder.Length == 40 || char.IsWhiteSpace(remainder[40]))) {
                    string hash = remainder.Substring(0, 40).ToUpperInvariant();
                    string mapName = ResolvedMapName(hash);
                    if (string.IsNullOrWhiteSpace(mapName)) {
                        mapName = "map";
                    }

                    string suffix = CollapseSpaces(remainder.Substring(40));
                    return string.IsNullOrEmpty(suffix) ? $"Loaded {mapName}" : $"Loaded {mapName} {suffix}";
                }
            }

            return StripDisplayMarkup(text);
        }

        internal async Task Open(LiveChatLinkTarget target, CancellationToken cancellationToken) {
            if (target == null) {
                return;
            }

            if (target.Kind == LiveChatLinkKind.ExternalUrl) {
                Application.OpenURL(target.Url);
                return;
            }

            try {
                StatusChanged?.Invoke("Resolving linked map...", false);
                LiveSongCommand song = target.Kind switch {
                    LiveChatLinkKind.BeatSaverId => await SongFromBeatSaverId(target.Value, cancellationToken),
                    LiveChatLinkKind.ScoreSaberMapId => await SongFromScoreSaberMap(target, cancellationToken),
                    LiveChatLinkKind.ScoreSaberLeaderboardId => await SongFromScoreSaberMap(target, cancellationToken),
                    _ => new LiveSongCommand { Hash = target.Value }
                };
                if (string.IsNullOrEmpty(song?.Hash)) {
                    StatusChanged?.Invoke("Could not resolve linked map.", true);
                    return;
                }

                StatusChanged?.Invoke("Checking linked map...", false);
                CompeteSongSelection selection = await _songService.ResolveInstalled(song, cancellationToken);
                if (selection == null) {
                    StatusChanged?.Invoke("Downloading linked map...", false);
                    selection = await _songService.ResolveOrDownload(song, cancellationToken);
                }

                if (selection == null) {
                    StatusChanged?.Invoke("Linked map downloaded.", true);
                    return;
                }

                bool roomUpdated = _ludusSession.TrySetLinkedSong(selection);
                bool focused = await _songNavigator.TryFocusSong(selection, cancellationToken);
                if (focused) {
                    StatusChanged?.Invoke($"Opened linked map: {selection.Name}", true);
                } else if (roomUpdated) {
                    StatusChanged?.Invoke($"Linked map ready in room: {selection.Name}", true);
                } else {
                    StatusChanged?.Invoke($"Linked map ready: {selection.Name}", true);
                }
            } catch (OperationCanceledException) {
                throw;
            } catch (Exception ex) {
                Plugin.Log.Warn("Failed to open live chat map link:");
                Plugin.Log.Warn(ex);
                string failure = ex is IOException || ex is UnauthorizedAccessException
                    ? "Could not install the downloaded map."
                    : string.IsNullOrWhiteSpace(ex.Message) ? "Unknown error." : ex.Message;
                StatusChanged?.Invoke($"Map link failed: {failure}", true);
            }
        }

        internal static string StripDisplayMarkup(string value) {
            if (string.IsNullOrEmpty(value)) {
                return string.Empty;
            }

            if (value.IndexOf('<') < 0) {
                return CollapseSpaces(value);
            }

            var builder = new StringBuilder(value.Length);
            int index = 0;
            while (index < value.Length) {
                int lt = value.IndexOf('<', index);
                if (lt < 0) {
                    builder.Append(value, index, value.Length - index);
                    break;
                }

                if (lt > index) {
                    builder.Append(value, index, lt - index);
                }

                int gt = value.IndexOf('>', lt + 1);
                if (gt > lt + 1 && gt - lt <= 129 && value.IndexOf('\n', lt, gt - lt) < 0 && value.IndexOf('\r', lt, gt - lt) < 0) {
                    index = gt + 1;
                    continue;
                }

                builder.Append('<');
                index = lt + 1;
            }

            return CollapseSpaces(builder.ToString());
        }

        private string LogPlayerName(LiveChatEntry entry, string fallbackName, string fallbackPlayerId) {
            string senderName = StripDisplayMarkup(entry?.SenderName);
            if (!string.IsNullOrWhiteSpace(senderName) && senderName != "Ludus" && senderName != "Player") {
                return senderName;
            }

            string playerId = !string.IsNullOrWhiteSpace(fallbackPlayerId) ? fallbackPlayerId : entry?.SenderPlayerId;
            if (!string.IsNullOrWhiteSpace(playerId)) {
                return TryGetResolvedPlayer(playerId, out ResolvedPlayerIdentity identity) && !string.IsNullOrWhiteSpace(identity.PlainName)
                    ? identity.PlainName
                    : "Loading player";
            }

            string fallback = StripDisplayMarkup(fallbackName);
            return !string.IsNullOrWhiteSpace(fallback) && fallback != "Player" ? fallback : "Unknown player";
        }

        private async Task<LiveSongCommand> SongFromBeatSaverId(string id, CancellationToken cancellationToken) {
            BeatSaverMap map = await _beatSaver.GetMapById(id, cancellationToken);
            BeatSaverVersion version = map?.Versions?.FirstOrDefault();
            BeatSaverDifficulty diff = version?.Diffs?.FirstOrDefault();
            return new LiveSongCommand {
                Hash = version?.Hash ?? string.Empty,
                Difficulty = diff?.Difficulty ?? string.Empty,
                Characteristic = diff?.Characteristic ?? string.Empty
            };
        }

        private async Task<LiveSongCommand> SongFromScoreSaberMap(LiveChatLinkTarget target, CancellationToken cancellationToken) {
            if (!int.TryParse(target.Value, out int mapId)) {
                return null;
            }

            MapDetailsResponse map = await _apiClient.GetMapById(mapId, cancellationToken);
            MapDetailsResponseLeaderboardsItem leaderboard = map?.Leaderboards != null && int.TryParse(target.SecondaryValue, out int leaderboardId)
                ? map.Leaderboards.FirstOrDefault(item => Math.Abs(item.Id - leaderboardId) < 0.5d)
                : null;
            if (!string.IsNullOrWhiteSpace(map?.Hash)) {
                return new LiveSongCommand {
                    Hash = map.Hash,
                    Difficulty = CompeteSongService.DifficultyName(leaderboard),
                    Characteristic = CompeteSongService.CharacteristicName(leaderboard)
                };
            }

            return string.IsNullOrWhiteSpace(map?.Bsid)
                ? null
                : await SongFromBeatSaverId(map.Bsid, cancellationToken);
        }

        private bool TryGetResolvedPlayer(string playerId, out ResolvedPlayerIdentity identity) {
            identity = default;
            if (string.IsNullOrWhiteSpace(playerId)) {
                return false;
            }

            if (_players.TryGetValue(playerId, out identity)) {
                return true;
            }

            PlayerProfile localProfile = _localPlayerPanelSession?.CurrentState.Player;
            if (localProfile != null && string.Equals(localProfile.Id, playerId, StringComparison.Ordinal)) {
                identity = CreatePlayerIdentity(localProfile);
                _players[playerId] = identity;
                return true;
            }

            if (playerId.Length >= 6 && IsDigits(playerId) && _pendingPlayerNames.Add(playerId)) {
                _ = Task.Run(() => ResolvePlayerName(playerId));
            }

            return false;
        }

        private string ResolvedMapName(string hash) {
            if (string.IsNullOrWhiteSpace(hash)) {
                return string.Empty;
            }

            if (_mapNames.TryGetValue(hash, out string name)) {
                return name;
            }

            if (_pendingMapNames.Add(hash)) {
                _ = ResolveMapName(hash);
            }

            return string.Empty;
        }

        private async Task ResolvePlayerName(string playerId) {
            PlayerProfile player = null;
            try {
                player = await _apiClient.GetPlayerProfile(playerId, false, null, CancellationToken.None).ConfigureAwait(false);
            } catch (Exception ex) {
                Plugin.Log.Warn($"Failed to resolve live chat player {playerId}: {ex.Message}");
            }

            await UnityMainThreadTaskScheduler.Factory.StartNew(() => {
                _pendingPlayerNames.Remove(playerId);
                _players[playerId] = player != null ? CreatePlayerIdentity(player) : default;
                ResolvedTextChanged?.Invoke();
            });
        }

        private async Task ResolveMapName(string hash) {
            string name = string.Empty;
            try {
                MapDetailsResponse map = await _apiClient.GetMapByHash(hash, CancellationToken.None);
                string songName = string.IsNullOrWhiteSpace(map?.SongName) ? "map" : map.SongName;
                name = string.IsNullOrWhiteSpace(map?.SongAuthorName) ? songName : $"{songName} by {map.SongAuthorName}";
            } catch (Exception ex) {
                Plugin.Log.Warn($"Failed to resolve live chat map {hash}: {ex.Message}");
            }

            await UnityMainThreadTaskScheduler.Factory.StartNew(() => {
                _pendingMapNames.Remove(hash);
                _mapNames[hash] = name;
                ResolvedTextChanged?.Invoke();
            });
        }

        private static ResolvedPlayerIdentity CreatePlayerIdentity(PlayerSummary player) {
            string rawName = CollapseSpaces(player?.Name);
            string plainName = StripDisplayMarkup(rawName);
            string roleColorHex = "#" + ColorUtility.ToHtmlStringRGB(LeaderboardStyle.PlayerName(player));
            return new ResolvedPlayerIdentity(plainName, rawName, roleColorHex);
        }

        private static string FormatSafeColoredName(string rawName, string fallbackColorHex) {
            string baseHex = string.IsNullOrEmpty(fallbackColorHex) ? DefaultNameColorHex : fallbackColorHex;
            if (string.IsNullOrEmpty(rawName)) {
                return $"<color={baseHex}><b>Unknown</b></color>";
            }

            if (rawName.IndexOf('<') < 0) {
                return $"<color={baseHex}><b>{rawName}</b></color>";
            }

            var builder = new StringBuilder(rawName.Length + 32);
            builder.Append("<color=").Append(baseHex).Append("><b>");

            int openColors = 0;
            int index = 0;
            while (index < rawName.Length) {
                int lt = rawName.IndexOf('<', index);
                if (lt < 0) {
                    builder.Append(rawName, index, rawName.Length - index);
                    break;
                }

                if (lt > index) {
                    builder.Append(rawName, index, lt - index);
                }

                int gt = rawName.IndexOf('>', lt + 1);
                if (gt > lt && gt - lt < 32) {
                    string tag = rawName.Substring(lt, gt - lt + 1);
                    if (IsSafeColorTag(tag)) {
                        if (tag[1] == '/') {
                            if (openColors > 0) {
                                builder.Append("</color>");
                                openColors--;
                            }
                        } else {
                            builder.Append(tag);
                            openColors++;
                        }

                        index = gt + 1;
                        continue;
                    }
                }

                builder.Append("<\u2060");
                index = lt + 1;
            }

            while (openColors > 0) {
                builder.Append("</color>");
                openColors--;
            }

            builder.Append("</b></color>");
            return builder.ToString();
        }

        private static bool IsSafeColorTag(string tag) {
            if (tag.Equals("</color>", StringComparison.OrdinalIgnoreCase)) {
                return true;
            }

            if (tag.Length < 6 || tag[0] != '<' || tag[tag.Length - 1] != '>') {
                return false;
            }

            int hexStart;
            if (tag.StartsWith("<color=#", StringComparison.OrdinalIgnoreCase)) {
                hexStart = 8;
            } else if (tag[1] == '#') {
                hexStart = 2;
            } else {
                return false;
            }

            int hexLength = tag.Length - 1 - hexStart;
            return (hexLength == 3 || hexLength == 4 || hexLength == 6 || hexLength == 8) && IsHex(tag, hexStart, hexLength);
        }

        private static bool TryExtractBeatSaverId(string[] tokens, int index, out string id) {
            id = null;
            string raw = tokens[index].TrimStart('(', '[');
            string candidate = null;

            if (raw.Equals("bsr", StringComparison.OrdinalIgnoreCase) || raw.Equals("bsid", StringComparison.OrdinalIgnoreCase)) {
                if (index + 1 < tokens.Length) {
                    candidate = tokens[index + 1].TrimStart(':', '#', '-').TrimEnd(TokenTrimChars);
                }
            } else if (raw.StartsWith("bsr", StringComparison.OrdinalIgnoreCase) && raw.Length > 3 && (raw[3] == ':' || raw[3] == '#' || raw[3] == '-')) {
                candidate = raw.Substring(3).TrimStart(':', '#', '-').TrimEnd(TokenTrimChars);
            } else if (raw.StartsWith("bsid", StringComparison.OrdinalIgnoreCase) && raw.Length > 4 && (raw[4] == ':' || raw[4] == '#' || raw[4] == '-')) {
                candidate = raw.Substring(4).TrimStart(':', '#', '-').TrimEnd(TokenTrimChars);
            }

            if (candidate != null && candidate.Length >= 1 && candidate.Length <= 8 && IsHex(candidate, 0, candidate.Length)) {
                id = candidate;
                return true;
            }

            return false;
        }

        private static bool TryResolveUrl(string token, out LiveChatLinkTarget target) {
            target = null;
            if (!Uri.TryCreate(token, UriKind.Absolute, out Uri uri)) {
                return false;
            }

            string host = uri.Host.ToLowerInvariant();
            if (host.EndsWith("beatsaver.com", StringComparison.Ordinal)) {
                return TryResolveBeatSaverUri(uri, out target);
            }

            if (!host.EndsWith("scoresaber.com", StringComparison.Ordinal)) {
                return false;
            }

            if (TryResolveScoreSaberUri(uri, out target)) {
                return true;
            }

            string[] segments = uri.ToString().Split(UrlSegmentSeparators, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < segments.Length; i++) {
                if (segments[i].Length == 40 && IsHex(segments[i], 0, 40)) {
                    target = new LiveChatLinkTarget {
                        Kind = LiveChatLinkKind.BeatSaverHash,
                        Value = segments[i],
                        Url = token
                    };
                    return true;
                }
            }

            target = new LiveChatLinkTarget {
                Kind = LiveChatLinkKind.ExternalUrl,
                Value = token,
                Url = token
            };
            return true;
        }

        private static bool TryResolveScoreSaberUri(Uri uri, out LiveChatLinkTarget target) {
            target = null;
            string[] parts = uri.AbsolutePath.Trim('/').Split('/');
            for (int i = 0; i < parts.Length; i++) {
                if (!parts[i].Equals("map", StringComparison.OrdinalIgnoreCase) || i + 1 >= parts.Length || !IsDigits(parts[i + 1])) {
                    continue;
                }

                for (int j = i + 2; j + 1 < parts.Length; j++) {
                    if (parts[j].Equals("difficulty", StringComparison.OrdinalIgnoreCase) && IsDigits(parts[j + 1])) {
                        target = new LiveChatLinkTarget {
                            Kind = LiveChatLinkKind.ScoreSaberLeaderboardId,
                            Value = parts[i + 1],
                            SecondaryValue = parts[j + 1],
                            Url = uri.ToString()
                        };
                        return true;
                    }
                }

                target = new LiveChatLinkTarget {
                    Kind = LiveChatLinkKind.ScoreSaberMapId,
                    Value = parts[i + 1],
                    Url = uri.ToString()
                };
                return true;
            }

            return false;
        }

        private static bool TryResolveBeatSaverUri(Uri uri, out LiveChatLinkTarget target) {
            target = null;
            string[] parts = uri.AbsolutePath.Trim('/').Split('/');
            for (int i = 0; i < parts.Length; i++) {
                if ((!parts[i].Equals("maps", StringComparison.OrdinalIgnoreCase) && !parts[i].Equals("map", StringComparison.OrdinalIgnoreCase)) || i + 1 >= parts.Length) {
                    continue;
                }

                if (parts[i + 1].Equals("hash", StringComparison.OrdinalIgnoreCase) && i + 2 < parts.Length) {
                    target = new LiveChatLinkTarget {
                        Kind = LiveChatLinkKind.BeatSaverHash,
                        Value = parts[i + 2],
                        Url = uri.ToString()
                    };
                    return true;
                }

                target = new LiveChatLinkTarget {
                    Kind = LiveChatLinkKind.BeatSaverId,
                    Value = parts[i + 1],
                    Url = uri.ToString()
                };
                return true;
            }

            return false;
        }

        private static string CollapseSpaces(string value) =>
            string.IsNullOrWhiteSpace(value)
                ? string.Empty
                : string.Join(" ", value.Split(WhitespaceChars, StringSplitOptions.RemoveEmptyEntries));

        private static bool IsDigits(string value) {
            if (string.IsNullOrEmpty(value)) {
                return false;
            }

            for (int i = 0; i < value.Length; i++) {
                if (!char.IsDigit(value[i])) {
                    return false;
                }
            }

            return true;
        }

        private static bool IsHex(string value, int start, int length) {
            for (int i = start; i < start + length; i++) {
                if (!Uri.IsHexDigit(value[i])) {
                    return false;
                }
            }

            return true;
        }

        private readonly struct ResolvedPlayerIdentity {
            internal ResolvedPlayerIdentity(string plainName, string rawName, string roleColorHex) {
                PlainName = plainName ?? string.Empty;
                RawName = rawName ?? string.Empty;
                RoleColorHex = roleColorHex ?? DefaultNameColorHex;
            }

            internal string PlainName { get; }
            internal string RawName { get; }
            internal string RoleColorHex { get; }
        }
    }
}
