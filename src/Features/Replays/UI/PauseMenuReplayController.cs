using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.FloatingScreen;
using HMUI;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Features.Leaderboards.UI;
using ScoreSaber.Features.Live.Compete.Services;
using ScoreSaber.Features.Replays.Format;
using System;
using System.ComponentModel;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace ScoreSaber.Features.Replays.UI {
    internal sealed class PauseMenuReplayController : IInitializable, IDisposable, INotifyPropertyChanged {
        private const string ConfirmModalResource = "ScoreSaber.Features.Replays.UI.PauseReplayConfirmModal.bsml";
        private const float DefaultButtonWidth = 28f;
        private const float DefaultButtonHeight = 10f;
        private const float ButtonGapBelowRow = 2.5f;
        private const float ModalWidth = 66f;
        private const float ModalHeight = 30f;
        private const float ModalWorldGapBelowButton = 0.04f;
        private const float ModalForwardOffset = 0.03f;
        private const int ModalSortingOrder = 35;

        public event PropertyChangedEventHandler PropertyChanged;

        private readonly Recorder _recorder;
        private readonly GameplayCoreSceneSetupData _gameplayCoreSceneSetupData;
        private readonly PendingReplayLaunchService _pendingReplayLaunchService;
        private readonly CompeteGameplayState _competeGameplayState;
        private readonly PauseController _pauseController;
        private readonly PauseMenuManager _pauseMenuManager;
        private readonly IReturnToMenuController _returnToMenuController;
        private readonly AudioTimeSyncController _audioTimeSyncController;

        [UIComponent("confirm-modal")]
        private readonly ModalView _confirmModal = null;

        private RectTransform _buttonsRow;
        private RectTransform _templateButtonRect;
        private GameObject _watchRowObject;
        private RectTransform _watchRowRect;
        private LayoutElement _watchRowLayoutElement;
        private Button _watchButton;
        private RectTransform _watchButtonRect;
        private bool _watchButtonHasNativeClickSound;
        private FloatingScreen _modalScreen;

        private float _pausedSongTime;
        private string _confirmBody = string.Empty;
        private bool _confirmVisible;
        private bool _launching;

        public PauseMenuReplayController(
            Recorder recorder,
            GameplayCoreSceneSetupData gameplayCoreSceneSetupData,
            PendingReplayLaunchService pendingReplayLaunchService,
            CompeteGameplayState competeGameplayState,
            [InjectOptional] PauseController pauseController,
            [InjectOptional] PauseMenuManager pauseMenuManager,
            [InjectOptional] IReturnToMenuController returnToMenuController,
            [InjectOptional] AudioTimeSyncController audioTimeSyncController) {
            _recorder = recorder;
            _gameplayCoreSceneSetupData = gameplayCoreSceneSetupData;
            _pendingReplayLaunchService = pendingReplayLaunchService;
            _competeGameplayState = competeGameplayState;
            _pauseController = pauseController;
            _pauseMenuManager = pauseMenuManager;
            _returnToMenuController = returnToMenuController;
            _audioTimeSyncController = audioTimeSyncController;
        }

        [UIValue("confirm-body")]
        private string ConfirmBody {
            get => _confirmBody;
            set {
                if (_confirmBody == value) {
                    return;
                }

                _confirmBody = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ConfirmBody)));
            }
        }

        public void Initialize() {
            if (_pauseController == null || _pauseMenuManager == null || _returnToMenuController == null || _competeGameplayState.IsLiveGameplayActive) {
                return;
            }

            _pauseController.didPauseEvent += HandleDidPause;
            _pauseController.didResumeEvent += HandleDidResume;
            _pauseMenuManager.didPressContinueButtonEvent += HandlePauseAction;
            _pauseMenuManager.didPressRestartButtonEvent += HandlePauseAction;
            _pauseMenuManager.didPressMenuButtonEvent += HandlePauseAction;

            BuildWatchButton();
        }

        public void Dispose() {
            if (_pauseController != null) {
                _pauseController.didPauseEvent -= HandleDidPause;
                _pauseController.didResumeEvent -= HandleDidResume;
            }

            if (_pauseMenuManager != null) {
                _pauseMenuManager.didPressContinueButtonEvent -= HandlePauseAction;
                _pauseMenuManager.didPressRestartButtonEvent -= HandlePauseAction;
                _pauseMenuManager.didPressMenuButtonEvent -= HandlePauseAction;
            }

            if (_confirmModal != null) {
                _confirmModal.blockerClickedEvent -= CancelClicked;
            }

            if (_watchRowObject != null) {
                UnityEngine.Object.Destroy(_watchRowObject);
                _watchRowObject = null;
                _watchRowRect = null;
                _watchRowLayoutElement = null;
                _watchButton = null;
                _watchButtonRect = null;
            }

            if (_modalScreen != null) {
                UnityEngine.Object.Destroy(_modalScreen.gameObject);
                _modalScreen = null;
            }
        }

        private bool CanWatchCurrentReplay => !_launching && _recorder.HasRecordedData;

        private void HandleDidPause() {
            if (_competeGameplayState.IsLiveGameplayActive) {
                return;
            }

            _launching = false;
            _pausedSongTime = _audioTimeSyncController != null ? _audioTimeSyncController.songTime : 0f;
            HideConfirmation(restorePauseMenu: false);
            SyncWatchButtonLayout();
            UpdateWatchButtonVisuals();
        }

        private void HandleDidResume() => HideConfirmation(restorePauseMenu: false);

        private void HandlePauseAction() => HideConfirmation(restorePauseMenu: false);

        private void BuildWatchButton() {
            Button templateButton = _pauseMenuManager._backButton ?? _pauseMenuManager._restartButton ?? _pauseMenuManager._continueButton;
            if (templateButton == null) {
                return;
            }

            RectTransform buttonsRow = templateButton.transform.parent as RectTransform;
            RectTransform menuRoot = buttonsRow != null ? buttonsRow.parent as RectTransform : null;
            if (buttonsRow == null || menuRoot == null) {
                return;
            }

            _buttonsRow = buttonsRow;
            _templateButtonRect = (RectTransform)templateButton.transform;

            var rowObject = new GameObject("ScoreSaberWatchReplayRow", typeof(RectTransform)) { layer = 5 };
            RectTransform rowRect = (RectTransform)rowObject.transform;
            rowRect.SetParent(menuRoot, false);

            HorizontalLayoutGroup rowLayout = rowObject.AddComponent<HorizontalLayoutGroup>();
            rowLayout.childAlignment = TextAnchor.MiddleCenter;
            rowLayout.childControlWidth = false;
            rowLayout.childControlHeight = false;
            rowLayout.childForceExpandWidth = false;
            rowLayout.childForceExpandHeight = false;

            if (menuRoot.GetComponent<VerticalLayoutGroup>() != null) {
                _watchRowLayoutElement = rowObject.AddComponent<LayoutElement>();
                rowRect.SetSiblingIndex(buttonsRow.GetSiblingIndex() + 1);
            }

            Button watchButton = UnityEngine.Object.Instantiate(templateButton, rowRect, false);
            watchButton.name = "ScoreSaberWatchReplayButton";
            watchButton.gameObject.SetActive(true);

            StripLocalizationComponents(watchButton.gameObject);
            if (watchButton.TryGetComponent(out ContentSizeFitter fitter)) {
                UnityEngine.Object.DestroyImmediate(fitter);
            }

            watchButton.onClick = new Button.ButtonClickedEvent();
            watchButton.onClick.AddListener(OnWatchButtonClicked);
            _watchButtonHasNativeClickSound = watchButton.GetComponent<SignalOnUIButtonClick>() != null;

            ConfigureButtonLabel(watchButton);

            _watchRowObject = rowObject;
            _watchRowRect = rowRect;
            _watchButton = watchButton;
            _watchButtonRect = (RectTransform)watchButton.transform;

            SyncWatchButtonLayout();
            UpdateWatchButtonVisuals();
        }

        private void SyncWatchButtonLayout() {
            if (_watchButtonRect == null || _watchRowRect == null || _templateButtonRect == null || _buttonsRow == null) {
                return;
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(_buttonsRow);
            Vector2 buttonSize = _templateButtonRect.rect.size;
            if (buttonSize.x <= 0.1f || buttonSize.y <= 0.1f) {
                buttonSize = _templateButtonRect.sizeDelta;
            }

            if (buttonSize.x <= 0.1f || buttonSize.y <= 0.1f) {
                buttonSize = new Vector2(DefaultButtonWidth, DefaultButtonHeight);
            }

            _watchRowRect.localScale = _buttonsRow.localScale;
            _watchButtonRect.localScale = _templateButtonRect.localScale;
            _watchButtonRect.anchorMin = new Vector2(0.5f, 0.5f);
            _watchButtonRect.anchorMax = new Vector2(0.5f, 0.5f);
            _watchButtonRect.pivot = new Vector2(0.5f, 0.5f);
            _watchButtonRect.sizeDelta = buttonSize;
            _watchButtonRect.anchoredPosition = Vector2.zero;

            if (_watchRowLayoutElement != null) {
                _watchRowLayoutElement.preferredHeight = buttonSize.y;
                _watchRowLayoutElement.minHeight = buttonSize.y;
            } else {
                _watchRowRect.anchorMin = new Vector2(0.5f, 0.5f);
                _watchRowRect.anchorMax = new Vector2(0.5f, 0.5f);
                _watchRowRect.pivot = new Vector2(0.5f, 0.5f);
                _watchRowRect.sizeDelta = buttonSize;

                Vector3 rowLocalPos = _buttonsRow.localPosition;
                float rowScaleY = _buttonsRow.localScale.y != 0f ? _buttonsRow.localScale.y : 1f;
                float rowBottomY = _buttonsRow.rect.height > 0.1f
                    ? rowLocalPos.y + _buttonsRow.rect.yMin * rowScaleY
                    : rowLocalPos.y - (buttonSize.y * 0.5f) * rowScaleY;
                float scaledButtonHalfH = buttonSize.y * 0.5f * rowScaleY;
                float scaledGap = ButtonGapBelowRow * rowScaleY;
                _watchRowRect.localPosition = new Vector3(rowLocalPos.x, rowBottomY - scaledButtonHalfH - scaledGap, rowLocalPos.z);
            }
        }

        private static void StripLocalizationComponents(GameObject root) {
            foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true)) {
                if (behaviour == null) {
                    continue;
                }

                string typeName = behaviour.GetType().Name;
                if (typeName.IndexOf("LocalizedText", StringComparison.Ordinal) >= 0) {
                    UnityEngine.Object.DestroyImmediate(behaviour);
                }
            }
        }

        private static void ConfigureButtonLabel(Button button) {
            TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
            if (label == null) {
                return;
            }

            string existing = label.text;
            bool uppercase = !string.IsNullOrEmpty(existing) && string.Equals(existing, existing.ToUpperInvariant(), StringComparison.Ordinal);
            float baseFontSize = label.fontSize > 0f ? label.fontSize : 4f;
            label.text = uppercase ? "WATCH REPLAY" : "Watch Replay";
            label.enableAutoSizing = true;
            label.fontSizeMax = baseFontSize;
            label.fontSizeMin = Mathf.Max(2.2f, baseFontSize * 0.65f);
            label.overflowMode = TextOverflowModes.Ellipsis;
            if (label is CurvedTextMeshPro curved) {
                curved.SetWordWrapping(false);
            }
        }

        private void EnsureConfirmModalCreated() {
            if (_modalScreen != null) {
                return;
            }

            _modalScreen = FloatingScreen.CreateFloatingScreen(new Vector2(ModalWidth, ModalHeight), false, Vector3.zero, Quaternion.identity);
            _modalScreen.name = "ScoreSaberPauseReplayConfirmScreen";
            if (_modalScreen.TryGetComponent(out RectMask2D mask)) {
                UnityEngine.Object.Destroy(mask);
            }

            Canvas screenCanvas = _modalScreen.GetComponent<Canvas>();
            if (screenCanvas != null) {
                screenCanvas.sortingOrder = ModalSortingOrder;
            }

            BSMLHotReload.ParseResource(Assembly.GetExecutingAssembly(), ConfirmModalResource, _modalScreen.gameObject, this);
            if (_confirmModal != null) {
                _confirmModal.blockerClickedEvent += CancelClicked;
            }

            _modalScreen.gameObject.SetActive(false);
        }

        private void OnWatchButtonClicked() {
            if (!CanWatchCurrentReplay) {
                return;
            }

            if (!_watchButtonHasNativeClickSound) {
                UIElements.PlayClickSound();
            }

            ShowConfirmation();
        }

        private void ShowConfirmation() {
            if (_watchButtonRect == null || !CanWatchCurrentReplay) {
                return;
            }

            EnsureConfirmModalCreated();
            if (_modalScreen == null || _confirmModal == null) {
                return;
            }

            _confirmVisible = true;
            ConfirmBody = $"This ends your current run and watches the replay up to {LeaderboardFormatting.Duration(_pausedSongTime)}.";

            PositionModalScreenBelowButton();
            _modalScreen.gameObject.SetActive(true);
            UIElements.ShowModal(_confirmModal, animated: false, moveToCenter: true, minSortingOrder: ModalSortingOrder);
            _pauseMenuManager.enabled = false;
        }

        private void PositionModalScreenBelowButton() {
            var corners = new Vector3[4];
            _watchButtonRect.GetWorldCorners(corners);
            Vector3 bottomCenter = (corners[0] + corners[3]) * 0.5f;
            Vector3 downDirection = -(corners[1] - corners[0]).normalized;
            if (downDirection.sqrMagnitude < 0.001f) {
                downDirection = -_watchButtonRect.up;
            }

            Vector3 forwardDirection = _watchButtonRect.forward;
            float modalHalfHeightWorld = ModalHeight * 0.5f * _modalScreen.transform.localScale.y;

            _modalScreen.transform.SetPositionAndRotation(
                bottomCenter + downDirection * (modalHalfHeightWorld + ModalWorldGapBelowButton) - forwardDirection * ModalForwardOffset,
                _watchButtonRect.rotation);
        }

        [UIAction("cancel")]
        private void CancelClicked() => HideConfirmation(restorePauseMenu: true);

        [UIAction("confirm")]
        private void ConfirmClicked() => ConfirmWatchReplay();

        private void HideConfirmation(bool restorePauseMenu) {
            if (!_confirmVisible) {
                return;
            }

            _confirmVisible = false;
            if (_confirmModal != null) {
                _confirmModal.Hide(false);
            }

            if (_modalScreen != null) {
                _modalScreen.gameObject.SetActive(false);
            }

            if (restorePauseMenu && _pauseMenuManager != null && !_launching) {
                _pauseMenuManager.enabled = true;
            }
        }

        private void ConfirmWatchReplay() {
            if (!CanWatchCurrentReplay) {
                HideConfirmation(restorePauseMenu: true);
                return;
            }

            _launching = true;
            ReplayFile replayFile = _recorder.Snapshot();
            HideConfirmation(restorePauseMenu: false);

            _pendingReplayLaunchService.Queue(
                replayFile,
                _gameplayCoreSceneSetupData.GetBeatmapLevel(),
                _gameplayCoreSceneSetupData.GetBeatmapKey(),
                _gameplayCoreSceneSetupData.gameplayModifiers);

            _returnToMenuController.ReturnToMenu();
        }

        private void UpdateWatchButtonVisuals() {
            if (_watchButton == null) {
                return;
            }

            _watchButton.interactable = CanWatchCurrentReplay;
        }
    }
}
