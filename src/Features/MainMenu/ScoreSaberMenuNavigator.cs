#if BEAT_SABER_1_29_0
using BeatSaberMarkupLanguage;
#endif
using HMUI;
using IPA.Utilities;
using ScoreSaber.Core;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.Live.Compete.UI.FlowCoordinators;
using ScoreSaber.Features.MainMenu.MainFlow;
using ScoreSaber.Features.MainMenu.MainFlow.About;
using ScoreSaber.Features.MainMenu.MainFlow.PlayerProfile;
using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Players.Services;
using System;
using System.Reflection;

namespace ScoreSaber.Features.MainMenu {
    internal class ScoreSaberMenuNavigator : IDisposable {
        private static readonly FieldAccessor<LevelFilteringNavigationController, SelectLevelCategoryViewController>.Accessor FilteringCategoryController =
            FieldAccessor<LevelFilteringNavigationController, SelectLevelCategoryViewController>.GetAccessor("_selectLevelCategoryViewController");
        private static readonly FieldAccessor<LevelFilteringNavigationController, SelectLevelCategoryViewController.LevelCategory[]>.Accessor FilteringEnabledCategories =
            FieldAccessor<LevelFilteringNavigationController, SelectLevelCategoryViewController.LevelCategory[]>.GetAccessor("_enabledLevelCategories");
        private static readonly FieldAccessor<LevelFilteringNavigationController, string>.Accessor FilteringPendingPackId =
            FieldAccessor<LevelFilteringNavigationController, string>.GetAccessor("_levelPackIdToBeSelectedAfterPresent");
        private static readonly MethodInfo FilteringUpdateContent =
            typeof(LevelFilteringNavigationController).GetMethod("UpdateSecondChildControllerContent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private readonly MainFlowCoordinator _mainFlowCoordinator;
        private readonly SoloFreePlayFlowCoordinator _soloFreePlayFlowCoordinator;
        private readonly LevelFilteringNavigationController _levelFilteringNavigationController;
        private readonly LevelCollectionNavigationController _levelCollectionNavigationController;
        private readonly PlayerDataModel _playerDataModel;
        private readonly BeatmapLevelsModel _beatmapLevelsModel;
        private readonly ScoreSaberFlowCoordinator _scoreSaberFlowCoordinator;
        private readonly PlayerProfileFlowCoordinator _playerProfileFlowCoordinator;
        private readonly AboutFlowCoordinator _aboutFlowCoordinator;
        private readonly CompeteFlowCoordinator _competeFlowCoordinator;
        private FlowCoordinator _competePresenter;

        public ScoreSaberMenuNavigator(
            MainFlowCoordinator mainFlowCoordinator,
            SoloFreePlayFlowCoordinator soloFreePlayFlowCoordinator,
            LevelFilteringNavigationController levelFilteringNavigationController,
            LevelCollectionNavigationController levelCollectionNavigationController,
            PlayerDataModel playerDataModel,
            BeatmapLevelsModel beatmapLevelsModel,
            ScoreSaberFlowCoordinator scoreSaberFlowCoordinator,
            PlayerProfileFlowCoordinator playerProfileFlowCoordinator,
            AboutFlowCoordinator aboutFlowCoordinator,
            CompeteFlowCoordinator competeFlowCoordinator) {

            _mainFlowCoordinator = mainFlowCoordinator;
            _soloFreePlayFlowCoordinator = soloFreePlayFlowCoordinator;
            _levelFilteringNavigationController = levelFilteringNavigationController;
            _levelCollectionNavigationController = levelCollectionNavigationController;
            _playerDataModel = playerDataModel;
            _beatmapLevelsModel = beatmapLevelsModel;
            _scoreSaberFlowCoordinator = scoreSaberFlowCoordinator;
            _playerProfileFlowCoordinator = playerProfileFlowCoordinator;
            _aboutFlowCoordinator = aboutFlowCoordinator;
            _competeFlowCoordinator = competeFlowCoordinator;
            _competeFlowCoordinator.DidFinishEvent += CompeteFlowDidFinish;
            _playerProfileFlowCoordinator.MapSelected += ShowMap;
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

        internal void ShowMap(BeatmapLevel level, BeatmapKey key) {
            if (level == null) {
                return;
            }

            _playerDataModel.playerData.SetLastSelectedBeatmapDifficulty(key.difficulty);
            if (key.beatmapCharacteristic != null) {
                _playerDataModel.playerData.SetLastSelectedBeatmapCharacteristic(key.beatmapCharacteristic);
            }

            bool isCustom = ScoreSaberBeatmapKey.IsCustomLevel(key);
            SelectLevelCategoryViewController.LevelCategory category = isCustom
                ? SelectLevelCategoryViewController.LevelCategory.CustomSongs
                : SelectLevelCategoryViewController.LevelCategory.MusicPacks;
#if BEAT_SABER_1_29_0
            IBeatmapLevelPack pack = _beatmapLevelsModel.GetLevelPackForLevelId(level.levelID)
                ?? (isCustom ? (IBeatmapLevelPack)SongCore.Loader.CustomLevelsPack : null);
            string packId = pack?.packID;
#else
            BeatmapLevelPack pack = _beatmapLevelsModel.GetLevelPackForLevelId(level.levelID)
                ?? (isCustom ? SongCore.Loader.CustomLevelsRepository?.GetBeatmapLevelPackByBeatmapLevelId(level.levelID) ?? SongCore.Loader.CustomLevelsPack : null);
            string packId = pack?.packID;
#endif

            if (IsInFlowHierarchy(_mainFlowCoordinator, _soloFreePlayFlowCoordinator)) {
                DismissChildFlowCoordinators(_soloFreePlayFlowCoordinator);
                SelectLevelInActiveSolo(category, packId, level);
                return;
            }

#if BEAT_SABER_1_29_0
            LevelSelectionFlowCoordinator.State state = key.difficultyBeatmap != null
                ? new LevelSelectionFlowCoordinator.State(category, pack, key.difficultyBeatmap)
                : new LevelSelectionFlowCoordinator.State(pack, level.previewBeatmapLevel);
#else
            var state = new LevelSelectionFlowCoordinator.State(category, pack, in key, level);
#endif

            DismissChildFlowCoordinators(_mainFlowCoordinator);
            _soloFreePlayFlowCoordinator.Setup(state);
#if BEAT_SABER_1_29_0
            BeatSaberUI.PresentFlowCoordinator(_mainFlowCoordinator, _soloFreePlayFlowCoordinator, immediately: true);
#else
            _mainFlowCoordinator.PresentFlowCoordinator(_soloFreePlayFlowCoordinator, immediately: true);
#endif
        }

        private void SelectLevelInActiveSolo(SelectLevelCategoryViewController.LevelCategory category, string packId, BeatmapLevel level) {
            LevelFilteringNavigationController filtering = _levelFilteringNavigationController;
            bool categoryChanged = filtering.selectedLevelCategory != category;
            string currentPackId = filtering.selectedBeatmapLevelPack?.packID;
            bool packChanged = !string.IsNullOrEmpty(packId) && !string.Equals(currentPackId, packId, StringComparison.Ordinal);

            if (categoryChanged || packChanged) {
                FilteringPendingPackId(ref filtering) = packId;
                SelectLevelCategoryViewController categoryController = FilteringCategoryController(ref filtering);
                SelectLevelCategoryViewController.LevelCategory[] enabledCategories = FilteringEnabledCategories(ref filtering);
                if (categoryController != null && enabledCategories != null) {
                    categoryController.Setup(category, enabledCategories);
                }

                FilteringUpdateContent?.Invoke(filtering, new object[] { category });
            }

#if BEAT_SABER_1_29_0
            _levelCollectionNavigationController.SelectLevel(level.previewBeatmapLevel);
#else
            _levelCollectionNavigationController.SelectLevel(level);
#endif
        }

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
            _playerProfileFlowCoordinator.MapSelected -= ShowMap;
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
