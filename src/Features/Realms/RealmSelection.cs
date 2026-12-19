using ScoreSaber.Core.Api;
using ScoreSaber.Core.Api.Generated;
using ScoreSaber.Core.Configuration;
using ScoreSaber.Features.Players.Domain;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ScoreSaber.Features.Realms {
    internal sealed class RealmSelection : IDisposable {
        private readonly SettingsService _settings;
        private CancellationTokenSource _discovery;
        private int? _mainId;
        private int? _ppv3Id;
        private bool _publicPPv3;

        internal GameSession Session { get; private set; }
        internal int? Id { get; private set; }
        internal int Revision { get; private set; }
        internal bool CanViewPPv3 => _ppv3Id.HasValue;
        internal bool IsPPv3 => CanViewPPv3 && Id == _ppv3Id;
        internal bool RequiresSession => IsPPv3 && !_publicPPv3;
        internal event Action Changed;
        internal event Action AccessChanged;

        public RealmSelection(SettingsService settings) {
            _settings = settings;
        }

        internal async Task Refresh(IScoreSaberApiClient api, GameSession session, bool notifySelectionChange = true) {
            CancelDiscovery();
            bool playerChanged = Session != null && Session.PlayerId != session?.PlayerId;
            Session = session;
            if (playerChanged) {
                SetAccess(null, playerChanged: true, notifySelectionChange: notifySelectionChange);
            }
            if (session == null) {
                return;
            }

            _discovery = new CancellationTokenSource();
            CancellationToken token = _discovery.Token;
            int? mainId = _mainId;
            int? ppv3Id = null;
            bool publicPPv3 = false;
            try {
                var realms = await api.GetRealms(null, token);
                token.ThrowIfCancellationRequested();
                mainId = RealmId(realms
                    .Where(realm => realm.Name != "PPv3" && realm.EndDate == null)
                    .OrderBy(realm => realm.StartDate, StringComparer.Ordinal)
                    .FirstOrDefault());
                var ppv3 = realms.FirstOrDefault(realm => realm.Name == "PPv3");
                publicPPv3 = ppv3 != null;
                if (!publicPPv3) {
                    realms = await api.GetRealms(session, token);
                    ppv3 = realms.FirstOrDefault(realm => realm.Name == "PPv3");
                }
                if (ppv3?.IsAcceptingScores == true) {
                    ppv3Id = RealmId(ppv3);
                }
            } catch (Exception) when (token.IsCancellationRequested) {
                return;
            } catch (ApiException ex) when (ex.StatusCode == 401) {
                _mainId = mainId;
                Revoke(sessionExpired: true);
                return;
            } catch (Exception ex) {
                Plugin.Log.Warn($"Could not load ScoreSaber realms: {ex.Message}");
            }

            if (!token.IsCancellationRequested) {
                _mainId = mainId;
                SetAccess(ppv3Id, publicPPv3, notifySelectionChange: notifySelectionChange);
            }
        }

        private static int? RealmId(RealmSummary realm) =>
            realm != null && realm.Id > 0 && realm.Id <= int.MaxValue && realm.Id % 1 == 0 ? (int?)realm.Id : null;

        internal void Select(bool ppv3) {
            if (Session == null || (ppv3 && !CanViewPPv3)) {
                return;
            }

            var settings = _settings.Current;
            var chosen = ppv3 ? settings.ppv3Players : settings.mainRealmPlayers;
            var other = ppv3 ? settings.mainRealmPlayers : settings.ppv3Players;
            if (chosen.Add(Session.PlayerId)) {
                other.Remove(Session.PlayerId);
                _settings.Save();
            }
            SetAccess(_ppv3Id, _publicPPv3);
        }

        internal void Revoke(bool sessionExpired = false) {
            CancelDiscovery();
            bool signedOut = sessionExpired && Session != null;
            if (signedOut) {
                Session = null;
            }
            SetAccess(null, playerChanged: signedOut);
        }

        private void SetAccess(int? ppv3Id, bool publicPPv3 = false, bool playerChanged = false, bool notifySelectionChange = true) {
            bool accessChanged = _ppv3Id != ppv3Id;
            bool visibilityChanged = IsPPv3 && _publicPPv3 != publicPPv3;
            _ppv3Id = ppv3Id;
            _publicPPv3 = publicPPv3;
            var settings = _settings.Current;
            bool usePPv3 = CanViewPPv3 && Session != null && !settings.mainRealmPlayers.Contains(Session.PlayerId)
                && (publicPPv3 || settings.ppv3Players.Contains(Session.PlayerId));
            int? selected = usePPv3 ? ppv3Id : _mainId;
            if (Id != selected || playerChanged || visibilityChanged) {
                Id = selected;
                Revision++;
                if (notifySelectionChange) {
                    Changed?.Invoke();
                } else {
                    AccessChanged?.Invoke();
                }
            } else if (accessChanged) {
                AccessChanged?.Invoke();
            }
        }

        private void CancelDiscovery() {
            _discovery?.Cancel();
            _discovery?.Dispose();
            _discovery = null;
        }

        public void Dispose() => CancelDiscovery();
    }
}
