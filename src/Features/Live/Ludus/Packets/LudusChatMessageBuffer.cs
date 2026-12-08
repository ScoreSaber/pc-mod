using ScoreSaber.Features.Live.Ludus.Domain;
using ScoreSaber.Live.V1;
using System;
using System.Collections.Generic;

namespace ScoreSaber.Features.Live.Ludus.Packets {
    internal sealed class LudusChatMessageBuffer {
        private const int MaxMessages = 200;
        private readonly List<LiveChatEntry> _messages = new List<LiveChatEntry>();

        internal IReadOnlyList<LiveChatEntry> MessagesFor(string matchId) {
            if (string.IsNullOrEmpty(matchId) || _messages.Count == 0) {
                return Array.Empty<LiveChatEntry>();
            }

            var matching = new List<LiveChatEntry>(_messages.Count);
            for (int i = 0; i < _messages.Count; i++) {
                LiveChatEntry entry = _messages[i];
                if (string.Equals(entry.MatchId, matchId, StringComparison.Ordinal)) {
                    matching.Add(entry);
                }
            }

            return matching;
        }

        internal bool Apply(LiveChatMessage message, string currentMatchId) {
            LiveChatEntry entry = EntryForCurrentMatch(message, currentMatchId);
            if (entry == null) {
                return false;
            }

            bool needsSort = Upsert(entry);
            if (needsSort) {
                _messages.Sort(CompareEntries);
            }

            Trim();
            return true;
        }

        internal void Replace(LiveChatSnapshot snapshot, string currentMatchId) {
            if (string.IsNullOrEmpty(currentMatchId)) {
                return;
            }

            if (snapshot?.Messages == null) {
                return;
            }

            foreach (LiveChatMessage message in snapshot.Messages) {
                LiveChatEntry entry = EntryForCurrentMatch(message, currentMatchId);
                if (entry != null) {
                    Upsert(entry);
                }
            }

            _messages.Sort(CompareEntries);
            Trim();
        }

        internal bool Clear() {
            if (_messages.Count == 0) {
                return false;
            }

            _messages.Clear();
            return true;
        }

        private static LiveChatEntry EntryForCurrentMatch(LiveChatMessage message, string currentMatchId) {
            if (message == null || string.IsNullOrEmpty(message.MatchId) || !string.Equals(message.MatchId, currentMatchId, StringComparison.Ordinal)) {
                return null;
            }

            return LiveChatEntry.FromProto(message);
        }

        private bool Upsert(LiveChatEntry entry) {
            string entryKey = entry.Key;
            for (int i = _messages.Count - 1; i >= 0; i--) {
                if (_messages[i].Key == entryKey) {
                    _messages[i] = entry;
                    return true;
                }
            }

            bool inOrder = _messages.Count == 0 || CompareEntries(_messages[_messages.Count - 1], entry) <= 0;
            _messages.Add(entry);
            return !inOrder;
        }

        private void Trim() {
            if (_messages.Count > MaxMessages) {
                _messages.RemoveRange(0, _messages.Count - MaxMessages);
            }
        }

        private static int CompareEntries(LiveChatEntry left, LiveChatEntry right) {
            if (left.CreatedAtUnixMs > 0 && right.CreatedAtUnixMs > 0 && left.CreatedAtUnixMs != right.CreatedAtUnixMs) {
                return left.CreatedAtUnixMs.CompareTo(right.CreatedAtUnixMs);
            }

            int matchComparison = string.CompareOrdinal(left.MatchId, right.MatchId);
            if (matchComparison != 0) {
                return matchComparison;
            }

            int sequenceComparison = left.RoomSequence.CompareTo(right.RoomSequence);
            if (sequenceComparison != 0) {
                return sequenceComparison;
            }

            return string.CompareOrdinal(left.Key, right.Key);
        }
    }
}
