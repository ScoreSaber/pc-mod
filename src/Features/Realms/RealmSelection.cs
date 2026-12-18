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
        private int? _ppv3Id;

        internal GameSession Session { get; private set; }
        internal int? Id { get; private set; }
        internal int Revision { get; private set; }
        internal bool CanViewPPv3 => _ppv3Id.HasValue;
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
            int? id = null;
            try {
                var realms = await api.GetRealms(session, token);
                var ppv3 = realms.FirstOrDefault(realm => realm.Name == "PPv3");
                if (ppv3 != null && ppv3.Id > 0 && ppv3.Id <= int.MaxValue && ppv3.Id % 1 == 0) {
                    id = Convert.ToInt32(ppv3.Id);
                }
            } catch (Exception) when (token.IsCancellationRequested) {
                return;
            } catch (ApiException ex) when (ex.StatusCode == 401) {
                Revoke(sessionExpired: true);
                return;
            } catch (Exception ex) {
                Plugin.Log.Warn($"Could not load ScoreSaber realms: {ex.Message}");
            }

            if (!token.IsCancellationRequested) {
                SetAccess(id, notifySelectionChange: notifySelectionChange);
            }
        }

        internal void Select(bool ppv3) {
            if (Session == null || (ppv3 && !CanViewPPv3)) {
                return;
            }

            var players = _settings.Current.ppv3Players;
            if (ppv3 ? players.Add(Session.PlayerId) : players.Remove(Session.PlayerId)) {
                _settings.Save();
            }
            SetAccess(_ppv3Id);
        }

        internal void Revoke(bool sessionExpired = false) {
            CancelDiscovery();
            if (sessionExpired) {
                Session = null;
            }
            SetAccess(null);
        }

        private void SetAccess(int? ppv3Id, bool playerChanged = false, bool notifySelectionChange = true) {
            bool accessChanged = _ppv3Id != ppv3Id;
            _ppv3Id = ppv3Id;
            int? selected = _settings.Current.ppv3Players.Contains(Session?.PlayerId) ? ppv3Id : null;
            if (Id != selected || playerChanged) {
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
