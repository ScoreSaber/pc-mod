#if BEAT_SABER_1_29_0
using BeatSaberMarkupLanguage;
#endif
using HMUI;
using ScoreSaber.Features.Live.Compete.UI.FlowCoordinators;
using ScoreSaber.Features.MainMenu.MainFlow;
using ScoreSaber.Features.MainMenu.MainFlow.About;
using ScoreSaber.Features.MainMenu.MainFlow.PlayerProfile;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Players.Services;
using System;

namespace ScoreSaber.Features.MainMenu {
    internal class ScoreSaberMenuNavigator : IDisposable {
        private readonly MainFlowCoordinator _mainFlowCoordinator;
        private readonly ScoreSaberFlowCoordinator _scoreSaberFlowCoordinator;
        private readonly PlayerProfileFlowCoordinator _playerProfileFlowCoordinator;
        private readonly AboutFlowCoordinator _aboutFlowCoordinator;
        private readonly CompeteFlowCoordinator _competeFlowCoordinator;
        private FlowCoordinator _competePresenter;

        public ScoreSaberMenuNavigator(
            MainFlowCoordinator mainFlowCoordinator,
            ScoreSaberFlowCoordinator scoreSaberFlowCoordinator,
            PlayerProfileFlowCoordinator playerProfileFlowCoordinator,
            AboutFlowCoordinator aboutFlowCoordinator,
            CompeteFlowCoordinator competeFlowCoordinator) {

            _mainFlowCoordinator = mainFlowCoordinator;
            _scoreSaberFlowCoordinator = scoreSaberFlowCoordinator;
            _playerProfileFlowCoordinator = playerProfileFlowCoordinator;
            _aboutFlowCoordinator = aboutFlowCoordinator;
            _competeFlowCoordinator = competeFlowCoordinator;
            _competeFlowCoordinator.DidFinishEvent += CompeteFlowDidFinish;
            _playerProfileFlowCoordinator.RankingsSelected += ShowMain;
            _scoreSaberFlowCoordinator.PlayerScoresSelected += OnRankingsPlayerScoresSelected;
        }

        internal void ShowMain() => ShowRankings(GlobalPlayerScope.Global);

        internal void ShowGlobalAroundPlayer() => ShowRankings(GlobalPlayerScope.AroundPlayer);

        internal void ShowCountryAroundPlayer(int countryRank) {
            int page = countryRank > 0 ? (countryRank - 1) / GlobalPlayerQueryService.PageSize + 1 : 1;
            ShowRankings(GlobalPlayerScope.Country, page);
        }

        internal void ShowRankings(GlobalPlayerScope scope, int page = 1) {
            _scoreSaberFlowCoordinator.Prepare(scope, page);
            Present(_scoreSaberFlowCoordinator);
        }

        internal void ShowMyProfile() => ShowPlayerProfile(null, PlayerPlaysTab.Top);

        internal void ShowPlayerProfile(string playerId, PlayerPlaysTab initialTab = PlayerPlaysTab.Top) {
            _playerProfileFlowCoordinator.Prepare(playerId, initialTab);
            Present(_playerProfileFlowCoordinator);
        }

        internal void ShowAbout() => Present(_aboutFlowCoordinator);

        internal void ShowCompete() {
            if (_competePresenter != null || IsInFlowHierarchy(_mainFlowCoordinator, _competeFlowCoordinator)) {
                return;
            }

            _competePresenter = DeepestChildFlowCoordinator(_mainFlowCoordinator);
            _competePresenter.PresentFlowCoordinator(_competeFlowCoordinator);
        }

        private void Present(IScoreSaberFlowCoordinator flowCoordinator) {
            FlowCoordinator target = flowCoordinator.FlowCoordinator;
            if (target == null) {
                return;
            }

            if (IsInFlowHierarchy(_mainFlowCoordinator, target)) {
                DismissChildFlowCoordinators(target);
                return;
            }

            FlowCoordinator activeFlow = DeepestChildFlowCoordinator(_mainFlowCoordinator);
            if (activeFlow == target) {
                return;
            }

            activeFlow.PresentFlowCoordinator(target);
            flowCoordinator.SetPresentingFlowCoordinator(activeFlow);
        }

        private void CompeteFlowDidFinish() {
            if (_competePresenter == null) {
                return;
            }

            FlowCoordinator presenter = _competePresenter;
            _competePresenter = null;
            presenter.DismissFlowCoordinator(_competeFlowCoordinator);
        }

        private void OnRankingsPlayerScoresSelected(string playerId) => ShowPlayerProfile(playerId, PlayerPlaysTab.Recent);

        public void Dispose() {
            _competeFlowCoordinator.DidFinishEvent -= CompeteFlowDidFinish;
            _playerProfileFlowCoordinator.RankingsSelected -= ShowMain;
            _scoreSaberFlowCoordinator.PlayerScoresSelected -= OnRankingsPlayerScoresSelected;
        }

        private static bool IsInFlowHierarchy(FlowCoordinator root, FlowCoordinator target) {
            FlowCoordinator current = root;
            while (current != null) {
                if (current == target) {
                    return true;
                }

                FlowCoordinator child = current.childFlowCoordinator;
                if (child == current) {
                    break;
                }

                current = child;
            }

            return false;
        }

        private void DismissChildFlowCoordinators(FlowCoordinator root) {
            while (true) {
                FlowCoordinator parent = root;
                FlowCoordinator child = parent.childFlowCoordinator;
                if (child == null || child == parent) {
                    return;
                }

                while (child.childFlowCoordinator != null && child.childFlowCoordinator != child) {
                    parent = child;
                    child = child.childFlowCoordinator;
                }

                if (child == _competeFlowCoordinator) {
                    _competePresenter = null;
                }

#if BEAT_SABER_1_29_0
                BeatSaberUI.DismissFlowCoordinator(parent, child, immediately: true);
#else
                parent.DismissFlowCoordinator(child, immediately: true);
#endif
            }
        }

        private static FlowCoordinator DeepestChildFlowCoordinator(FlowCoordinator root) {
            FlowCoordinator current = root;
            while (current.childFlowCoordinator != null && current.childFlowCoordinator != current) {
                current = current.childFlowCoordinator;
            }

            return current;
        }
    }

    internal interface IScoreSaberFlowCoordinator {
        FlowCoordinator FlowCoordinator { get; }
        void SetPresentingFlowCoordinator(FlowCoordinator flowCoordinator);
    }
}
