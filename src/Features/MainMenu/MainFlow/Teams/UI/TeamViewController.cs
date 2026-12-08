using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using BeatSaberMarkupLanguage.ViewControllers;
using HMUI;
using Newtonsoft.Json;
using ScoreSaber.Core;
using ScoreSaber.Core.Presentation;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Zenject;

namespace ScoreSaber.Features.MainMenu.MainFlow.Teams.UI {
    [HotReload]
    internal class TeamViewController : BSMLAutomaticViewController {
        private const string TeamUrl = "https://raw.githubusercontent.com/Umbranoxio/ScoreSaber-Team/main/team.json";

        [UIComponent("tab-selector")]
        protected readonly TabSelector _tabSelector = null;

        [UIValue("team-hosts")]
        protected readonly List<object> _teamHosts = new List<object>();

        private Http _http;
        private TextSegmentedControl _segmentedControl;
        private CancellationTokenSource _loadCancellation;
        private bool _loaded;

        [Inject]
        internal void Construct(Http http) {
            _http = http;
        }

        [UIAction("#post-parse")]
        protected void Parsed() {
            UnsubscribeTabSelector();
            if (_tabSelector == null) {
                return;
            }

            _tabSelector.transform.localScale *= 0.75f;
            _segmentedControl = _tabSelector.GetTextSegmentedControl();
            if (_segmentedControl != null) {
                _segmentedControl.didSelectCellEvent += DidSelect;
            }
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling) {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            if (!_loaded) {
                LoadTeam().RunTask();
            }
        }

        protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling) {
            CancelLoad();
            base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
        }

        protected override void OnDestroy() {
            CancelLoad();
            UnsubscribeTabSelector();
            base.OnDestroy();
        }

        private async Task LoadTeam() {
            CancelLoad();
            _loadCancellation = new CancellationTokenSource();
            CancellationToken cancellationToken = _loadCancellation.Token;

            try {
                ScoreSaberTeam team = await GetTeam();
                if (cancellationToken.IsCancellationRequested || this == null || team?.TeamMembers == null) {
                    return;
                }

                _teamHosts.Clear();
                foreach (KeyValuePair<TeamType, List<TeamMember>> member in team.TeamMembers) {
                    string teamName = member.Key.ToString();
                    if (teamName == "RT") {
                        teamName = "Ranking Team";
                    }

                    _teamHosts.Add(TeamToProfileHost(member.Value, teamName));
                }

                _loaded = true;
                RebuildView();
                if (_teamHosts.Count > 0 && _teamHosts[0] is TeamHost host) {
                    host.Init();
                }
            } catch (OperationCanceledException) {
            } catch (Exception ex) {
                if (!cancellationToken.IsCancellationRequested) {
                    Plugin.Log.Error($"Failed to load ScoreSaber team: {ex}");
                }
            }
        }

        private void RebuildView() {
            UnsubscribeTabSelector();
#if BEAT_SABER_1_29_0
            BSMLHotReload.ClearChildren(transform);
            BsmlParser.Instance.Parse(Content, gameObject, this);
#else
            ParseWithFallback();
#endif
        }

        private void CancelLoad() {
            _loadCancellation?.Cancel();
            _loadCancellation?.Dispose();
            _loadCancellation = null;
        }

        private void UnsubscribeTabSelector() {
            if (_segmentedControl != null) {
                _segmentedControl.didSelectCellEvent -= DidSelect;
                _segmentedControl = null;
            }
        }

        private void DidSelect(SegmentedControl segmentedControl, int pos) {
            if (pos < 0 || pos >= _teamHosts.Count) {
                return;
            }

            if (_teamHosts[pos] is TeamHost teamHost) {
                teamHost.Init();
            }
        }

        private TeamHost TeamToProfileHost(List<TeamMember> team, string teamName) {
            var host = new List<TeamUserInfo>();
            foreach (TeamMember member in team) {
                host.Add(new TeamUserInfo(member.ProfilePicture, member.Name, member.Discord, member.GitHub, member.Twitch, member.Twitter, member.YouTube));
            }

            return new TeamHost(teamName, host);
        }

        private async Task<ScoreSaberTeam> GetTeam() {
            string response = await _http.GetRawAsync(TeamUrl);
            return JsonConvert.DeserializeObject<ScoreSaberTeam>(response);
        }
    }
}
