using BeatSaberMarkupLanguage.FloatingScreen;
using HMUI;
using ScoreSaber.Core.Configuration;
using ScoreSaber.Features.Live.Compete.Services;
using ScoreSaber.Features.Live.Ludus.Domain;
using ScoreSaber.Features.Live.Ludus.Services;
using ScoreSaber.Live.V1;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRUIControls;
using Zenject;

namespace ScoreSaber.Features.Live.Ludus.UI {
    internal sealed class LiveChatOverlayController : IInitializable, ITickable, IDisposable {
        internal static readonly Vector3 DefaultPosition = new Vector3(0f, 3.55f, 2.65f);
        internal static readonly Quaternion DefaultRotation = Quaternion.Euler(330f, 0f, 0f);

        private readonly SettingsService _settings;
        private readonly LudusSessionService _ludusSession;
        private readonly CompeteGameplayState _competeGameplayState;
        private readonly LiveChatFloatingViewController _viewController;

        private FloatingScreen _screen;
        private Canvas _canvas;
        private VRGraphicRaycaster _raycaster;
        private Vector3 _baseScale = Vector3.one;
        private float _appliedOverlayScale = -1f;
        private IReadOnlyList<LiveChatEntry> _pendingMessages = Array.Empty<LiveChatEntry>();
        private string _pendingStatus;
        private int _pendingViewerCount = int.MinValue;
        private bool _hasChatMessages;
        private bool _visible;
        private bool _gameplaySceneActive;
        private bool _lastLiveGameplayActive;
        private bool _messagesDirty;
        private bool _statusDirty;
        private bool _viewerCountDirty;
        private bool _connectionState;

        internal LiveChatOverlayController(
            SettingsService settings,
            LudusSessionService ludusSession,
            CompeteGameplayState competeGameplayState,
            LiveChatFloatingViewController viewController) {

            _settings = settings;
            _ludusSession = ludusSession;
            _competeGameplayState = competeGameplayState;
            _viewController = viewController;
        }

        public void Initialize() {
            (Vector3 position, Quaternion rotation) = InitialPose();
            _screen = FloatingScreen.CreateFloatingScreen(
                new Vector2(LiveChatFloatingViewController.ChatWidth, LiveChatFloatingViewController.ChatHeight),
                true,
                position,
                rotation);
            _screen.name = "ScoreSaber Live Chat Overlay";
            UnityEngine.Object.DontDestroyOnLoad(_screen.gameObject);
            _canvas = _screen.GetComponent<Canvas>();
            _canvas.sortingOrder = 33;
            _raycaster = _screen.GetComponent<VRGraphicRaycaster>();
            _baseScale = _screen.transform.localScale;
            _screen.HandleGrabbed += OnHandleGrabbed;
            _screen.HandleReleased += OnHandleReleased;

            _gameplaySceneActive = SceneManager.GetSceneByName("GameCore").isLoaded;
            _lastLiveGameplayActive = _competeGameplayState.IsLiveGameplayActive;
            SceneManager.sceneLoaded += OnSceneChanged;
            SceneManager.sceneUnloaded += OnSceneUnloaded;

            _viewController.LockToggled += ToggleLock;
            _viewController.ResetPoseRequested += ResetPose;

            ApplyOverlayScale(true);

            _screen.SetRootViewController(_viewController, ViewController.AnimationType.None);
            _connectionState = _ludusSession.IsConnectedToLudus;
            _viewController.SetConnectionState(_connectionState);
            _viewController.SetOverlayControls(_settings.Current.liveChatOverlayLocked, _settings.Current.hasCustomLiveChatOverlayPose, _gameplaySceneActive);
            Canvas.ForceUpdateCanvases();

            _ludusSession.ChatMessagesChanged += ChatMessagesChanged;
            _ludusSession.StatusChanged += StatusChanged;
            _ludusSession.ViewerListUpdated += ViewerListUpdated;
            _ludusSession.PlayerFollowRequested += PlayerFollowRequested;

            StoreMessages(_ludusSession.CurrentChatMessages);
            StoreViewerCount(_ludusSession.CurrentViewerCount);
            Plugin.Log.Info($"Live chat overlay initialized and pre-warmed. enabled={_settings.Current.liveChatOverlayEnabled} connected={_ludusSession.IsConnectedToLudus}");
            ApplyVisibility(force: true);
        }

        public void Tick() {
            if (_gameplaySceneActive) {
                bool liveGameplayActive = _competeGameplayState.IsLiveGameplayActive;
                if (liveGameplayActive != _lastLiveGameplayActive) {
                    _lastLiveGameplayActive = liveGameplayActive;
                    ApplyVisibility();
                }

                FlushViewStateIfVisible();
                return;
            }

            ApplyOverlayScale(false);
            ApplyVisibility();
            if (!_visible) {
                return;
            }

            _viewController.RefreshLayoutSettings();
            bool connected = _ludusSession.IsConnectedToLudus;
            if (connected != _connectionState) {
                _connectionState = connected;
                _viewController.SetConnectionState(connected);
            }

            StoreViewerCount(_ludusSession.CurrentViewerCount);
            FlushViewStateIfVisible();
        }

        public void Dispose() {
            SceneManager.sceneLoaded -= OnSceneChanged;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            _ludusSession.ChatMessagesChanged -= ChatMessagesChanged;
            _ludusSession.StatusChanged -= StatusChanged;
            _ludusSession.ViewerListUpdated -= ViewerListUpdated;
            _ludusSession.PlayerFollowRequested -= PlayerFollowRequested;
            _viewController.LockToggled -= ToggleLock;
            _viewController.ResetPoseRequested -= ResetPose;
            if (_screen != null) {
                _screen.HandleGrabbed -= OnHandleGrabbed;
                _screen.HandleReleased -= OnHandleReleased;
                UnityEngine.Object.Destroy(_screen.gameObject);
                _screen = null;
            }
        }

        internal void ToggleLock() {
            Settings current = _settings.Current;
            current.liveChatOverlayLocked = !current.liveChatOverlayLocked;
            _settings.Save();
            ApplyHandleState();
            _viewController.SetOverlayControls(current.liveChatOverlayLocked, current.hasCustomLiveChatOverlayPose, _gameplaySceneActive);
            _viewController.ShowTransientStatus(current.liveChatOverlayLocked ? "Chat locked in place" : "Chat unlocked · drag anywhere to move");
        }

        internal void ResetPose() {
            if (_screen == null) {
                return;
            }

            _screen.ScreenPosition = DefaultPosition;
            _screen.ScreenRotation = DefaultRotation;
            Settings current = _settings.Current;
            current.hasCustomLiveChatOverlayPose = false;
            current.liveChatOverlayPosX = DefaultPosition.x;
            current.liveChatOverlayPosY = DefaultPosition.y;
            current.liveChatOverlayPosZ = DefaultPosition.z;
            Vector3 euler = DefaultRotation.eulerAngles;
            current.liveChatOverlayRotX = euler.x;
            current.liveChatOverlayRotY = euler.y;
            current.liveChatOverlayRotZ = euler.z;
            _settings.Save();
            _viewController.SetOverlayControls(current.liveChatOverlayLocked, false, _gameplaySceneActive);
            _viewController.ShowTransientStatus("Chat position reset");
        }

        private void OnHandleGrabbed(object sender, FloatingScreenHandleEventArgs args) {
            _viewController.SetDragging(true);
        }

        private void OnHandleReleased(object sender, FloatingScreenHandleEventArgs args) {
            _viewController.SetDragging(false);
            if (_screen == null) {
                return;
            }

            Vector3 pos = _screen.ScreenPosition;
            Vector3 rot = _screen.ScreenRotation.eulerAngles;
            if (!IsValidVector(pos) || !IsValidVector(rot)) {
                return;
            }

            Settings current = _settings.Current;
            current.hasCustomLiveChatOverlayPose = true;
            current.liveChatOverlayPosX = pos.x;
            current.liveChatOverlayPosY = pos.y;
            current.liveChatOverlayPosZ = pos.z;
            current.liveChatOverlayRotX = rot.x;
            current.liveChatOverlayRotY = rot.y;
            current.liveChatOverlayRotZ = rot.z;
            _settings.Save();
            _viewController.SetOverlayControls(current.liveChatOverlayLocked, true, _gameplaySceneActive);
        }

        private void OnSceneChanged(Scene scene, LoadSceneMode mode) => RefreshSceneState();

        private void OnSceneUnloaded(Scene scene) => RefreshSceneState();

        private void RefreshSceneState() {
            bool gameplayActive = SceneManager.GetSceneByName("GameCore").isLoaded;
            if (_gameplaySceneActive == gameplayActive) {
                return;
            }

            _gameplaySceneActive = gameplayActive;
            _lastLiveGameplayActive = _competeGameplayState.IsLiveGameplayActive;
            if (_raycaster != null) {
                _raycaster.enabled = _visible && !_gameplaySceneActive;
            }
            ApplyHandleState();
            _viewController.SetOverlayControls(_settings.Current.liveChatOverlayLocked, _settings.Current.hasCustomLiveChatOverlayPose, _gameplaySceneActive);
            ApplyVisibility();
        }

        private void ChatMessagesChanged(IReadOnlyList<LiveChatEntry> messages) {
            StoreMessages(messages);
            ApplyVisibility();
        }

        private void StatusChanged(string status) {
            if (_pendingStatus == status) {
                return;
            }

            _pendingStatus = status;
            _statusDirty = true;
            FlushViewStateIfVisible();
        }

        private void ViewerListUpdated(IReadOnlyList<LiveRoomViewerState> viewers) {
            StoreViewerCount(viewers?.Count ?? 0);
        }

        private void PlayerFollowRequested(int viewerCount) {
            StoreViewerCount(viewerCount);
        }

        private void StoreMessages(IReadOnlyList<LiveChatEntry> messages) {
            _pendingMessages = messages ?? Array.Empty<LiveChatEntry>();
            _hasChatMessages = HasChatMessages(_pendingMessages);
            _messagesDirty = true;
            FlushViewStateIfVisible();
        }

        private void StoreViewerCount(int viewerCount) {
            int nextViewerCount = _ludusSession.IsInPublicPresence ? viewerCount : -1;
            if (_pendingViewerCount == nextViewerCount) {
                return;
            }

            _pendingViewerCount = nextViewerCount;
            _viewerCountDirty = true;
            FlushViewStateIfVisible();
        }

        private void FlushViewStateIfVisible() {
            if (!_visible || (!_messagesDirty && !_statusDirty && !_viewerCountDirty)) {
                return;
            }

            _viewController.ApplyState(
                _pendingMessages,
                _messagesDirty,
                _pendingStatus,
                _statusDirty,
                _pendingViewerCount,
                _viewerCountDirty);
            _messagesDirty = false;
            _statusDirty = false;
            _viewerCountDirty = false;
        }

        private void ApplyOverlayScale(bool force) {
            if (_screen == null) {
                return;
            }

            float nextScale = Mathf.Clamp(_settings.Current.liveChatOverlayScale, 0.85f, 1.75f);
            if (!force && Math.Abs(_appliedOverlayScale - nextScale) < 0.001f) {
                return;
            }

            _appliedOverlayScale = nextScale;
            _screen.transform.localScale = _baseScale * nextScale;
        }

        private void ApplyVisibility(bool force = false) {
            bool shouldShow = ShouldShowOverlay();
            if (_screen == null || _canvas == null || (!force && _visible == shouldShow)) {
                return;
            }

            _visible = shouldShow;
            if (_visible) {
                _viewController.SetConnectionState(_ludusSession.IsConnectedToLudus);
                _viewController.SetOverlayControls(_settings.Current.liveChatOverlayLocked, _settings.Current.hasCustomLiveChatOverlayPose, _gameplaySceneActive);
                FlushViewStateIfVisible();
                _canvas.enabled = true;
                if (_raycaster != null) {
                    _raycaster.enabled = !_gameplaySceneActive;
                }
                ApplyHandleState();
                _viewController.RestartStatusAutoClear();
                return;
            }

            _viewController.HideKeyboard();
            _canvas.enabled = false;
            if (_raycaster != null) {
                _raycaster.enabled = false;
            }
            ApplyHandleState();
        }

        private bool ShouldShowOverlay() {
            if (!_settings.Current.liveChatOverlayEnabled) {
                return false;
            }

            if (_competeGameplayState.IsLiveGameplayActive) {
                return false;
            }

            if (_ludusSession.IsInTournamentRoom) {
                return !_gameplaySceneActive;
            }

            if (!_settings.Current.liveChatOverlayAlwaysShow && !_hasChatMessages) {
                return false;
            }

            return !_gameplaySceneActive || _settings.Current.liveChatOverlayGameplayEnabled;
        }

        private static bool HasChatMessages(IReadOnlyList<LiveChatEntry> messages) {
            if (messages == null) {
                return false;
            }

            for (int i = messages.Count - 1; i >= 0; i--) {
                if (messages[i]?.IsChat == true) {
                    return true;
                }
            }

            return false;
        }

        private (Vector3 Position, Quaternion Rotation) InitialPose() {
            Settings current = _settings.Current;
            if (!current.hasCustomLiveChatOverlayPose) {
                return (DefaultPosition, DefaultRotation);
            }

            var position = new Vector3(current.liveChatOverlayPosX, current.liveChatOverlayPosY, current.liveChatOverlayPosZ);
            var rotation = new Vector3(current.liveChatOverlayRotX, current.liveChatOverlayRotY, current.liveChatOverlayRotZ);
            if (!IsValidVector(position) || !IsValidVector(rotation) || position.sqrMagnitude > 144f) {
                return (DefaultPosition, DefaultRotation);
            }

            return (position, Quaternion.Euler(rotation));
        }

        private static bool IsValidVector(Vector3 value) =>
            !float.IsNaN(value.x) && !float.IsInfinity(value.x)
            && !float.IsNaN(value.y) && !float.IsInfinity(value.y)
            && !float.IsNaN(value.z) && !float.IsInfinity(value.z);

        private void ApplyHandleState() {
            if (_screen == null) {
                return;
            }

            bool canDrag = _visible && !_settings.Current.liveChatOverlayLocked && !_gameplaySceneActive;
            _screen.ShowHandle = canDrag;
            if (canDrag) {
                StyleFloatingScreenHandle();
            }
        }

        private void StyleFloatingScreenHandle() {
            GameObject handleObject = _screen?.GetHandle();
            if (handleObject == null) {
                return;
            }

            Transform handle = handleObject.transform;
            handle.localScale = new Vector3(LiveChatFloatingViewController.ChatWidth + 4f, LiveChatFloatingViewController.ChatHeight + 4f, 2f);
            handle.localPosition = new Vector3(0f, 0f, 1.5f);
            handle.localRotation = Quaternion.identity;

            Renderer renderer = handleObject.GetComponent<Renderer>();
            if (renderer != null) {
                renderer.enabled = false;
            }
        }
    }
}
