using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using BeatSaberMarkupLanguage.Parser;
using BeatSaberMarkupLanguage.ViewControllers;
using HMUI;
using ScoreSaber.Core;
using ScoreSaber.Core.Configuration;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Features.Leaderboards.UI;
using ScoreSaber.Features.Live.Ludus.Domain;
using ScoreSaber.Features.Live.Ludus.Services;
using ScoreSaber.Features.Players.Services;
using ScoreSaber.Live.V1;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace ScoreSaber.Features.Live.Ludus.UI {
    [HotReload(RelativePathToLayout = @"./LiveChatFloatingViewController.bsml")]
    internal class LiveChatFloatingViewController : BSMLAutomaticViewController {
        internal const float ChatWidth = 104f;
        internal const float ChatHeight = 82f;

        private const int PooledRowCount = 12;
        private const int ScrollStep = 2;
        private const float ContentWidth = 98.4f;
        private const float RowGap = 1.0f;
        private const float RowTextPadLeft = 2.4f;
        private const float RowTextPadRight = 2.4f;
        private const float MessageTextWidth = ContentWidth - RowTextPadLeft - RowTextPadRight;
        private const float RowTextPadY = 1.2f;
        private const float RowMinHeight = 6.0f;
        private const float MessageBaseFontSize = 2.65f;
        private const float LogBaseFontSize = 2.3f;
        private const float TextLineSpacing = 2.0f;
        private const float FeedTopY = 29.8f;
        private const float FeedBottomMenuY = -30.2f;
        private const float FeedBottomGameplayY = -38.2f;
        private const float KeyboardDistance = 0.92f;
        private const float KeyboardVerticalOffset = -0.26f;
        private const float KeyboardWidth = 74f;
        private const float KeyboardHeight = 40f;
        private const float KeyboardContentScale = 0.66f;
        private const float KeyboardDismissWidth = 180f;
        private const float KeyboardDismissHeight = 110f;
        private const float StatusAutoClearSeconds = 3.2f;
        private const string DefaultStatus = "Spectator chat";
        private const string KeyboardMarkup = "<modal-keyboard id='chat-keyboard' show-event='open-chat-keyboard' hide-event='hide-chat-keyboard' click-off-closes='true' move-to-center='false' value='chat-draft' on-enter='chat-entered' clear-on-open='false' />";
        private const string GlyphWarmupText = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 :.-_!?/[]()";

        private static readonly Color CardFillMenu = LeaderboardStyle.WithAlpha(LeaderboardStyle.Card, 0.88f);
        private static readonly Color CardFillGameplay = LeaderboardStyle.WithAlpha(LeaderboardStyle.Card, 0.62f);
        private static readonly Color ChatRowFill = new Color(0.095f, 0.11f, 0.155f, 0.78f);
        private static readonly Color SelfRowFill = new Color(0.145f, 0.13f, 0.08f, 0.78f);
        private static readonly Color LinkRowFill = new Color(0.075f, 0.145f, 0.21f, 0.84f);
        private static readonly Color LinkRowHoverFill = new Color(0.11f, 0.22f, 0.32f, 0.94f);
        private static readonly Color LogRowFill = new Color(0.07f, 0.08f, 0.115f, 0.56f);
        private static readonly Color ConnectedDotColor = new Color(0.133f, 0.773f, 0.369f, 1f);
        private static readonly Color ToastBackground = new Color(0.075f, 0.09f, 0.135f, 0.96f);

        private const string TimeColorHex = "#848FA4";
        private const string LogNameColorHex = "#9BA5B8";
        private const string LinkTagHex = "#38BDF8";

        private SettingsService _settings;
        private LudusSessionService _ludusSession;
        private LiveChatLinkService _linkService;
        private ScoreSaberUIMaterials _materials;
        private UIAnimator _animator;
        private GameSessionService _gameSessionService;

        private readonly Dictionary<string, (string Text, float Scale, float Height)> _heightCache = new Dictionary<string, (string, float, float)>();
        private readonly Dictionary<string, LiveChatRowModel> _rowModelCache = new Dictionary<string, LiveChatRowModel>();
        private readonly HashSet<string> _seenMessageKeys = new HashSet<string>();
        private readonly ChatRowView[] _rowPool = new ChatRowView[PooledRowCount];
        private readonly VisibleRowLayout[] _visibleScratch = new VisibleRowLayout[PooledRowCount];
        private readonly int[] _visibleSlotIndex = new int[PooledRowCount];
        private readonly bool[] _slotClaimed = new bool[PooledRowCount];

        private IReadOnlyList<LiveChatEntry> _currentMessages = Array.Empty<LiveChatEntry>();
        private string _chatDraft = string.Empty;
        private string _status = DefaultStatus;
        private string _viewerStatus = string.Empty;
        private float _appliedTextScale = -1f;
        private int _scrollOffset;
        private int _unreadWhileScrolled;
        private bool _parsed;
        private bool _connected;
        private bool _locked;
        private bool _hasCustomPose;
        private bool _gameplayMode;
        private bool _statusAutoClear;
        private bool _hasInitializedHistory;
        private bool _controlsApplied;

        private Sprite _logoSprite;
        private Sprite _resetSprite;
        private Sprite _caretUpSprite;
        private Sprite _caretDownSprite;

        private ImageView _cardFill;
        private ImageView _cardBorder;
        private ImageView _gripBar;
        private ImageView _connectionDot;
        private RectTransform _viewerPill;
        private CurvedTextMeshPro _viewerText;
        private ImageView _resetButton;
        private ImageView _lockButton;
        private CurvedTextMeshPro _lockLabel;
        private RectTransform _footerSeparator;
        private RectTransform _footerRoot;
        private ImageView _scrollUpButton;
        private ImageView _scrollUpIcon;
        private ImageView _scrollDownButton;
        private ImageView _scrollDownIcon;
        private ImageView _sendButton;
        private CurvedTextMeshPro _sendLabel;
        private ImageView _jumpLatestButton;
        private CurvedTextMeshPro _jumpLatestLabel;
        private CurvedTextMeshPro _emptyText;
        private RectTransform _toastRoot;
        private CurvedTextMeshPro _toastText;
        private CurvedTextMeshPro _measureText;
        private BSMLParserParams _keyboardParserParams;
        private ModalKeyboard _chatKeyboard;
        private GameObject _keyboardDismissZonesObject;
        private Coroutine _statusClearCoroutine;

        internal event Action LockToggled;
        internal event Action ResetPoseRequested;

        [UIValue("chat-draft")]
        private string ChatDraft {
            get => _chatDraft;
            set { }
        }

        [Inject]
        internal void Construct(
            SettingsService settings,
            LudusSessionService ludusSession,
            LiveChatLinkService linkService,
            ScoreSaberUIMaterials materials,
            UIAnimator animator,
            GameSessionService gameSessionService) {

            _settings = settings;
            _ludusSession = ludusSession;
            _linkService = linkService;
            _materials = materials;
            _animator = animator;
            _gameSessionService = gameSessionService;
            _linkService.StatusChanged += ApplyStatus;
            _linkService.ResolvedTextChanged += RebuildMessages;
        }

        protected override void OnDestroy() {
            if (_linkService != null) {
                _linkService.StatusChanged -= ApplyStatus;
                _linkService.ResolvedTextChanged -= RebuildMessages;
            }

            SpriteFactory.Destroy(_logoSprite);
            SpriteFactory.Destroy(_resetSprite);
            SpriteFactory.Destroy(_caretUpSprite);
            SpriteFactory.Destroy(_caretDownSprite);
            base.OnDestroy();
        }

        internal void ApplyState(
            IReadOnlyList<LiveChatEntry> messages,
            bool updateMessages,
            string statusValue,
            bool updateStatus,
            int viewerCount,
            bool updateViewerCount) {

            if (updateMessages) {
                int previousCount = _currentMessages.Count;
                _currentMessages = messages ?? Array.Empty<LiveChatEntry>();
                int delta = Math.Max(0, _currentMessages.Count - previousCount);
                if (_scrollOffset > 0 && delta > 0) {
                    _scrollOffset += delta;
                    _unreadWhileScrolled += delta;
                }

                RenderVisibleRows(animateNew: _hasInitializedHistory && _scrollOffset == 0 && !_gameplayMode);
                _hasInitializedHistory = true;
            }

            if (updateStatus) {
                ApplyStatus(statusValue, true);
            }

            if (updateViewerCount) {
                string nextViewerStatus = viewerCount < 0
                    ? string.Empty
                    : viewerCount == 1 ? "1 viewer" : $"{viewerCount} viewers";
                if (_viewerStatus != nextViewerStatus) {
                    _viewerStatus = nextViewerStatus;
                    UpdateViewerPill();
                }
            }
        }

        internal void SetConnectionState(bool connected) {
            if (_connected == connected && _parsed) {
                return;
            }

            _connected = connected;
            UpdateHeaderVisuals();
            UpdateSendButtonVisuals();
        }

        internal void SetOverlayControls(bool locked, bool hasCustomPose, bool gameplayMode) {
            if (_parsed && _controlsApplied && _locked == locked && _hasCustomPose == hasCustomPose && _gameplayMode == gameplayMode) {
                return;
            }

            bool layoutChanged = _gameplayMode != gameplayMode;
            _locked = locked;
            _hasCustomPose = hasCustomPose;
            _gameplayMode = gameplayMode;
            if (!_parsed) {
                return;
            }

            _controlsApplied = true;
            UpdateChromeForMode();
            if (layoutChanged) {
                RenderVisibleRows(animateNew: false);
            }
        }

        internal void SetDragging(bool dragging) {
            if (!_parsed) {
                return;
            }

            Color borderTarget = dragging ? LeaderboardStyle.Primary : LeaderboardStyle.Hairline;
            Color gripTarget = dragging ? LeaderboardStyle.Primary : LeaderboardStyle.WithAlpha(LeaderboardStyle.Muted, 0.45f);
            _animator.FadeColor(_cardBorder, borderTarget, UIAnimator.Quick);
            _animator.FadeColor(_gripBar, gripTarget, UIAnimator.Quick);
        }

        internal void ShowTransientStatus(string message, bool autoClear = true) => ApplyStatus(message, autoClear);

        internal void RefreshLayoutSettings() {
            float nextTextScale = CurrentTextScale;
            if (Math.Abs(_appliedTextScale - nextTextScale) < 0.001f) {
                return;
            }

            _appliedTextScale = nextTextScale;
            _heightCache.Clear();
            RenderVisibleRows(animateNew: false);
        }

        internal void RestartStatusAutoClear() {
            if (_statusClearCoroutine != null) {
                StopCoroutine(_statusClearCoroutine);
                _statusClearCoroutine = null;
            }

            if (_statusAutoClear && gameObject.activeInHierarchy) {
                _statusClearCoroutine = StartCoroutine(ClearStatusAfterDelay());
            }
        }

        [UIAction("#post-parse")]
        private void Parsed() {
            _parsed = true;
            _appliedTextScale = CurrentTextScale;

            RectTransform root = (RectTransform)transform;
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;
            root.pivot = new Vector2(0.5f, 0.5f);

            LoadSprites();
            BuildFrame(root);
            BuildHeader(root);
            BuildMessageFeed(root);
            BuildToast(root);
            BuildFooter(root);
            WarmupRendering();

            _controlsApplied = true;
            UpdateChromeForMode();
            UpdateHeaderVisuals();
            UpdateViewerPill();
            UpdateToastVisuals();
            UpdateSendButtonVisuals();
            RenderVisibleRows(animateNew: false);
        }

        private void WarmupRendering() {
            float chatFontSize = MessageFontSize(true);
            string richWarmup = $"<size=82%>00:00</size> <b>{GlyphWarmupText}</b> {GlyphWarmupText}";
            if (_measureText != null) {
                _measureText.fontSize = chatFontSize;
                _measureText.GetPreferredValues(richWarmup, MessageTextWidth, float.PositiveInfinity);
            }

            for (int i = 0; i < PooledRowCount; i++) {
                _rowPool[i].Warmup(chatFontSize, richWarmup);
            }

            Canvas.ForceUpdateCanvases();

            LiveChatEntry warmupEntry = LiveChatEntry.FromProto(new LiveChatMessage {
                MessageId = "__warmup__",
                MatchId = "__warmup__",
                SenderDisplayName = "Warmup",
                SenderPlayerId = "0",
                Kind = LiveChatMessageKind.LiveChatMessageKindChat,
                Text = "bsr 25f warmup",
                CreatedAtUnixMs = 1700000000000L,
                RoomSequence = 1UL
            });
            ApplyState(new[] { warmupEntry }, true, string.Empty, false, 1, true);
            Canvas.ForceUpdateCanvases();

            _currentMessages = Array.Empty<LiveChatEntry>();
            _rowModelCache.Clear();
            _heightCache.Clear();
            _seenMessageKeys.Clear();
            _hasInitializedHistory = false;
            _viewerStatus = string.Empty;
        }

        [UIAction("chat-entered")]
        private void ChatEntered(string value) {
            string message = (value ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(message)) {
                _chatDraft = string.Empty;
                UpdateSendButtonVisuals();
                return;
            }

            if (_ludusSession.SendChatMessage(message)) {
                _chatDraft = string.Empty;
                _scrollOffset = 0;
                _unreadWhileScrolled = 0;
                UpdateSendButtonVisuals();
                ApplyStatus(DefaultStatus, false);
            } else {
                _chatDraft = message;
                UpdateSendButtonVisuals();
                ApplyStatus("Live chat is not connected.", true);
            }
        }

        private void LoadSprites() {
            Assembly assembly = Assembly.GetExecutingAssembly();
            _logoSprite ??= SpriteFactory.Create(EmbeddedResources.Read(assembly, "ScoreSaber.Resources.logo.png"));
            _resetSprite ??= SpriteFactory.Create(EmbeddedResources.Read(assembly, "ScoreSaber.Resources.icons.restart.png"));
            _caretUpSprite ??= SpriteFactory.Create(EmbeddedResources.Read(assembly, "ScoreSaber.Resources.icons.caret-up.png"));
            _caretDownSprite ??= SpriteFactory.Create(EmbeddedResources.Read(assembly, "ScoreSaber.Resources.icons.caret-down.png"));
        }

        private void BuildFrame(RectTransform root) {
            _cardFill = UIElements.CreateImage(root, "CardFill", Vector2.zero, new Vector2(ChatWidth, ChatHeight));
            _materials.ConfigureRoundedRect(_cardFill, 1.6f);
            _cardFill.color = CardFillMenu;

            _cardBorder = UIElements.CreateImage(root, "CardBorder", Vector2.zero, new Vector2(ChatWidth, ChatHeight));
            _materials.ConfigureOutlinedRect(_cardBorder, 1.6f);
            _cardBorder.color = LeaderboardStyle.Hairline;
        }

        private void BuildHeader(RectTransform root) {
            _gripBar = UIElements.CreateImage(root, "GripBar", new Vector2(0f, 39.1f), new Vector2(18f, 0.9f));
            _materials.ConfigureRoundedRect(_gripBar, ScoreSaberUIMaterials.CapsuleRadius(0.9f));
            _gripBar.color = LeaderboardStyle.WithAlpha(LeaderboardStyle.Muted, 0.45f);

            ImageView logo = UIElements.CreateImage(root, "Logo", new Vector2(-47.0f, 35.2f), new Vector2(4.0f, 4.0f));
            logo.sprite = _logoSprite;
            logo.preserveAspect = true;
            logo.color = Color.white;

            CurvedTextMeshPro title = UIElements.CreateText(root, "Title", new Vector2(-34.6f, 35.2f), new Vector2(18.5f, 5.2f), 3.4f, TextAlignmentOptions.CaplineLeft);
            title.fontStyle = FontStyles.Bold;
            title.text = "Live Chat";
            title.color = LeaderboardStyle.Foreground;

            _connectionDot = UIElements.CreateImage(root, "ConnectionDot", new Vector2(-24.0f, 35.2f), new Vector2(1.6f, 1.6f));
            _materials.ConfigureRoundedRect(_connectionDot, ScoreSaberUIMaterials.CapsuleRadius(1.6f));
            _connectionDot.color = ConnectedDotColor;

            _viewerPill = UIElements.CreateRect(root, "ViewerPill", new Vector2(-12.2f, 35.2f), new Vector2(19.5f, 4.2f));
            ImageView viewerBg = UIElements.CreateImage(_viewerPill, "Background", Vector2.zero, new Vector2(19.5f, 4.2f));
            _materials.ConfigureRoundedRect(viewerBg, ScoreSaberUIMaterials.CapsuleRadius(4.2f));
            viewerBg.color = new Color(0.11f, 0.13f, 0.18f, 0.85f);
            _viewerText = UIElements.CreateText(_viewerPill, "Label", Vector2.zero, new Vector2(17.5f, 4.0f), 2.15f, TextAlignmentOptions.Capline);
            _viewerText.fontStyle = FontStyles.Bold;
            _viewerText.color = LeaderboardStyle.Muted;

            _resetButton = CreateHeaderIconButton(root, "ResetPose", new Vector2(32.0f, 35.2f), new Vector2(5.4f, 5.0f), _resetSprite, "Reset chat position", () => {
                UIElements.PlayClickSound();
                ResetPoseRequested?.Invoke();
            });

            _lockButton = UIElements.CreateImage(root, "LockButton", new Vector2(42.5f, 35.2f), new Vector2(13.2f, 5.0f));
            _materials.ConfigureOutlinedRect(_lockButton, 0.85f);
            _lockButton.color = LeaderboardStyle.Control;
            _lockButton.raycastTarget = true;
            _lockLabel = UIElements.CreateText(_lockButton.rectTransform, "Label", Vector2.zero, new Vector2(12.2f, 4.6f), 2.3f, TextAlignmentOptions.Capline);
            _lockLabel.fontStyle = FontStyles.Bold;
            HoverHint lockHint = BeatSaberUI.DiContainer.InstantiateComponent<HoverHint>(_lockButton.gameObject);
            lockHint.text = "Lock or unlock chat dragging";
            PointerTarget lockTarget = _lockButton.gameObject.AddComponent<PointerTarget>();
            lockTarget.Clicked = () => {
                UIElements.PlayClickSound();
                LockToggled?.Invoke();
            };
            lockTarget.Hovered = hovered => _lockButton.color = hovered ? LeaderboardStyle.Primary : (_locked ? LeaderboardStyle.Primary : LeaderboardStyle.Control);

            ImageView headerSeparator = UIElements.CreateImage(root, "HeaderSeparator", new Vector2(0f, 30.8f), new Vector2(ContentWidth, 0.2f));
            headerSeparator.color = LeaderboardStyle.Separator;
        }

        private void BuildMessageFeed(RectTransform root) {
            _emptyText = UIElements.CreateText(root, "EmptyText", Vector2.zero, new Vector2(ContentWidth, 6f), 2.9f, TextAlignmentOptions.Center);
            _emptyText.text = "No messages yet";
            _emptyText.color = LeaderboardStyle.Muted;

            for (int i = 0; i < PooledRowCount; i++) {
                _rowPool[i] = new ChatRowView(root, _materials, _animator, OpenLink);
                _rowPool[i].SetActive(false);
            }

            _jumpLatestButton = UIElements.CreateImage(root, "JumpLatest", new Vector2(0f, -26.8f), new Vector2(24f, 4.8f));
            _materials.ConfigureRoundedRect(_jumpLatestButton, ScoreSaberUIMaterials.CapsuleRadius(4.8f));
            _jumpLatestButton.color = LeaderboardStyle.Primary;
            _jumpLatestButton.raycastTarget = true;
            _jumpLatestLabel = UIElements.CreateText(_jumpLatestButton.rectTransform, "Label", Vector2.zero, new Vector2(22f, 4.4f), 2.3f, TextAlignmentOptions.Capline);
            _jumpLatestLabel.fontStyle = FontStyles.Bold;
            _jumpLatestLabel.color = LeaderboardStyle.Background;
            _jumpLatestLabel.text = "Latest";
            PointerTarget jumpTarget = _jumpLatestButton.gameObject.AddComponent<PointerTarget>();
            jumpTarget.Clicked = JumpToLatest;
            jumpTarget.Hovered = hovered => _jumpLatestButton.color = hovered ? LeaderboardStyle.PrimaryHover : LeaderboardStyle.Primary;
            _jumpLatestButton.gameObject.SetActive(false);

            _measureText = UIElements.CreateText(root, "MeasureText", Vector2.zero, new Vector2(MessageTextWidth, ChatHeight), MessageBaseFontSize, TextAlignmentOptions.TopLeft);
            _measureText.richText = true;
            _measureText.SetWordWrapping(true);
            _measureText.maxVisibleLines = 6;
            _measureText.lineSpacing = TextLineSpacing;
            _measureText.enabled = false;
        }

        private void BuildToast(RectTransform root) {
            _toastRoot = UIElements.CreateRect(root, "Toast", new Vector2(0f, -26.8f), new Vector2(ContentWidth - 2f, 5.4f));
            ImageView toastBg = UIElements.CreateImage(_toastRoot, "Background", Vector2.zero, new Vector2(ContentWidth - 2f, 5.4f));
            _materials.ConfigureRoundedRect(toastBg, 0.85f);
            toastBg.color = ToastBackground;

            _toastText = UIElements.CreateText(_toastRoot, "Text", Vector2.zero, new Vector2(ContentWidth - 6.8f, 4.8f), 2.35f, TextAlignmentOptions.CaplineLeft);
            _toastText.color = LeaderboardStyle.Foreground;
            _toastText.overflowMode = TextOverflowModes.Ellipsis;
            _toastRoot.gameObject.SetActive(false);
        }

        private void BuildFooter(RectTransform root) {
            ImageView footerSep = UIElements.CreateImage(root, "FooterSeparator", new Vector2(0f, -31.2f), new Vector2(ContentWidth, 0.2f));
            footerSep.color = LeaderboardStyle.Separator;
            _footerSeparator = footerSep.rectTransform;

            _footerRoot = UIElements.CreateRect(root, "Footer", new Vector2(0f, -35.8f), new Vector2(ContentWidth, 6.2f));

            _scrollUpButton = CreateFooterIconButton(_footerRoot, "ScrollUp", new Vector2(-46.0f, 0f), new Vector2(6.4f, 5.8f), _caretUpSprite, "Older messages", out _scrollUpIcon, () => ScrollBy(ScrollStep));
            _scrollDownButton = CreateFooterIconButton(_footerRoot, "ScrollDown", new Vector2(-38.6f, 0f), new Vector2(6.4f, 5.8f), _caretDownSprite, "Newer messages", out _scrollDownIcon, () => ScrollBy(-ScrollStep));

            _sendButton = UIElements.CreateImage(_footerRoot, "SendButton", new Vector2(7.6f, 0f), new Vector2(83.2f, 5.8f));
            _materials.ConfigureOutlinedRect(_sendButton, 0.9f);
            _sendButton.color = LeaderboardStyle.Control;
            _sendButton.raycastTarget = true;
            _sendLabel = UIElements.CreateText(_sendButton.rectTransform, "Label", Vector2.zero, new Vector2(78f, 5.2f), 2.6f, TextAlignmentOptions.Capline);
            _sendLabel.fontStyle = FontStyles.Bold;
            _sendLabel.overflowMode = TextOverflowModes.Ellipsis;
            _sendLabel.color = LeaderboardStyle.Foreground;
            PointerTarget sendTarget = _sendButton.gameObject.AddComponent<PointerTarget>();
            sendTarget.Clicked = () => {
                UIElements.PlayClickSound();
                OpenKeyboard();
            };
            sendTarget.Hovered = hovered => _sendButton.color = hovered ? LeaderboardStyle.Primary : LeaderboardStyle.Control;
        }

        private ImageView CreateHeaderIconButton(RectTransform parent, string name, Vector2 pos, Vector2 size, Sprite sprite, string hint, Action onClick) {
            ImageView button = UIElements.CreateImage(parent, name, pos, size);
            _materials.ConfigureOutlinedRect(button, 0.85f);
            button.color = LeaderboardStyle.Control;
            button.raycastTarget = true;

            ImageView icon = UIElements.CreateImage(button.rectTransform, "Icon", Vector2.zero, new Vector2(2.6f, 2.6f));
            icon.sprite = sprite;
            icon.preserveAspect = true;
            icon.color = LeaderboardStyle.Foreground;

            HoverHint hoverHint = BeatSaberUI.DiContainer.InstantiateComponent<HoverHint>(button.gameObject);
            hoverHint.text = hint;

            PointerTarget target = button.gameObject.AddComponent<PointerTarget>();
            target.Clicked = onClick;
            target.Hovered = hovered => button.color = hovered ? LeaderboardStyle.Primary : LeaderboardStyle.Control;
            return button;
        }

        private ImageView CreateFooterIconButton(RectTransform parent, string name, Vector2 pos, Vector2 size, Sprite sprite, string hint, out ImageView icon, Action onClick) {
            ImageView button = UIElements.CreateImage(parent, name, pos, size);
            _materials.ConfigureOutlinedRect(button, 0.85f);
            button.color = LeaderboardStyle.Control;
            button.raycastTarget = true;

            icon = UIElements.CreateImage(button.rectTransform, "Icon", Vector2.zero, new Vector2(2.4f, 2.4f));
            icon.sprite = sprite;
            icon.preserveAspect = true;
            icon.color = LeaderboardStyle.Foreground;

            HoverHint hoverHint = BeatSaberUI.DiContainer.InstantiateComponent<HoverHint>(button.gameObject);
            hoverHint.text = hint;

            PointerTarget target = button.gameObject.AddComponent<PointerTarget>();
            target.Clicked = () => {
                if (button.raycastTarget) {
                    UIElements.PlayClickSound();
                    onClick();
                }
            };
            target.Hovered = hovered => {
                if (button.raycastTarget) {
                    button.color = hovered ? LeaderboardStyle.Primary : LeaderboardStyle.Control;
                }
            };
            return button;
        }

        private void RebuildMessages() {
            _rowModelCache.Clear();
            _heightCache.Clear();
            RenderVisibleRows(animateNew: false);
        }

        private LiveChatRowModel GetOrBuildRowModel(LiveChatEntry entry, string localPlayerId) {
            if (_rowModelCache.TryGetValue(entry.Key, out LiveChatRowModel cached)) {
                return cached;
            }

            if (_rowModelCache.Count > 256) {
                _rowModelCache.Clear();
            }

            var model = new LiveChatRowModel(
                entry,
                _linkService.FirstLink(entry.Text),
                _linkService.DisplaySenderRichName(entry),
                _linkService.DisplayText(entry),
                localPlayerId);
            _rowModelCache[entry.Key] = model;
            return model;
        }

        private void RenderVisibleRows(bool animateNew) {
            if (!_parsed) {
                return;
            }

            ClampScrollOffset();
            int totalCount = _currentMessages.Count;
            bool hasMessages = totalCount > 0;
            _emptyText.gameObject.SetActive(!hasMessages);
            if (!hasMessages) {
                for (int i = 0; i < PooledRowCount; i++) {
                    _rowPool[i].SetActive(false);
                }

                UpdateScrollControls(canScrollUp: false);
                return;
            }

            string localPlayerId = _gameSessionService?.LocalPlayerInfo?.playerId;
            float bottomY = (_gameplayMode ? FeedBottomGameplayY : FeedBottomMenuY) + (HasStatusLine ? 6.4f : 0f);
            float y = bottomY;
            int endIndex = totalCount - 1 - _scrollOffset;
            int visibleCount = 0;
            int oldestRenderedIndex = endIndex + 1;

            for (int i = endIndex; i >= 0 && visibleCount < PooledRowCount; i--) {
                LiveChatRowModel model = GetOrBuildRowModel(_currentMessages[i], localPlayerId);
                float rowHeight = MeasureRowHeight(model);
                if (y + rowHeight > FeedTopY) {
                    break;
                }

                _visibleScratch[visibleCount++] = new VisibleRowLayout(model, y, rowHeight);
                y += rowHeight + RowGap;
                oldestRenderedIndex = i;
            }

            for (int i = 0; i < PooledRowCount; i++) {
                _slotClaimed[i] = false;
            }

            for (int i = 0; i < visibleCount; i++) {
                string key = _visibleScratch[i].Model.Key;
                int matched = -1;
                for (int s = 0; s < PooledRowCount; s++) {
                    if (!_slotClaimed[s] && _rowPool[s].BoundKey == key) {
                        matched = s;
                        _slotClaimed[s] = true;
                        break;
                    }
                }

                _visibleSlotIndex[i] = matched;
            }

            int nextFreeSlot = 0;
            for (int i = 0; i < visibleCount; i++) {
                int slotIdx = _visibleSlotIndex[i];
                if (slotIdx < 0) {
                    while (nextFreeSlot < PooledRowCount && _slotClaimed[nextFreeSlot]) {
                        nextFreeSlot++;
                    }

                    slotIdx = nextFreeSlot++;
                    _slotClaimed[slotIdx] = true;
                }

                VisibleRowLayout layout = _visibleScratch[i];
                ChatRowView slot = _rowPool[slotIdx];
                bool isNew = _seenMessageKeys.Add(layout.Model.Key);
                slot.Bind(layout.Model, layout.Y, layout.Height, MessageFontSize(layout.Model.IsChat));
                if (animateNew && isNew) {
                    _animator.Appear(slot.Root, new Vector2(0f, -1.8f), UIAnimator.Quick);
                } else {
                    _animator.ResetAppear(slot.Root);
                }
            }

            for (int i = 0; i < PooledRowCount; i++) {
                if (!_slotClaimed[i]) {
                    _rowPool[i].SetActive(false);
                }
            }

            if (_seenMessageKeys.Count > 256) {
                _seenMessageKeys.Clear();
                for (int i = oldestRenderedIndex; i <= endIndex; i++) {
                    _seenMessageKeys.Add(_currentMessages[i].Key);
                }
            }

            UpdateScrollControls(canScrollUp: oldestRenderedIndex > 0);
        }

        private void ScrollBy(int delta) {
            int nextOffset = Math.Max(0, Math.Min(_scrollOffset + delta, Math.Max(0, _currentMessages.Count - 1)));
            if (nextOffset == _scrollOffset) {
                return;
            }

            _scrollOffset = nextOffset;
            if (_scrollOffset == 0) {
                _unreadWhileScrolled = 0;
            }

            RenderVisibleRows(animateNew: false);
        }

        private void JumpToLatest() {
            UIElements.PlayClickSound();
            _scrollOffset = 0;
            _unreadWhileScrolled = 0;
            RenderVisibleRows(animateNew: false);
        }

        private void ClampScrollOffset() {
            int maxOffset = Math.Max(0, _currentMessages.Count - 1);
            if (_scrollOffset > maxOffset) {
                _scrollOffset = maxOffset;
            }
            if (_scrollOffset == 0) {
                _unreadWhileScrolled = 0;
            }
        }

        private void UpdateScrollControls(bool canScrollUp) {
            bool canScrollDown = _scrollOffset > 0;
            SetIconButtonEnabled(_scrollUpButton, _scrollUpIcon, canScrollUp);
            SetIconButtonEnabled(_scrollDownButton, _scrollDownIcon, canScrollDown);

            bool showJump = canScrollDown && !_gameplayMode && !HasStatusLine;
            _jumpLatestButton.gameObject.SetActive(showJump);
            if (showJump) {
                _jumpLatestLabel.text = _unreadWhileScrolled > 0
                    ? (_unreadWhileScrolled == 1 ? "1 new message" : $"{_unreadWhileScrolled} new messages")
                    : "Back to latest";
                _jumpLatestButton.transform.SetAsLastSibling();
            }
        }

        private static void SetIconButtonEnabled(ImageView button, ImageView icon, bool enabled) {
            if (button == null || icon == null) {
                return;
            }

            button.raycastTarget = enabled;
            button.color = enabled ? LeaderboardStyle.Control : LeaderboardStyle.WithAlpha(LeaderboardStyle.Control, 0.35f);
            icon.color = enabled ? LeaderboardStyle.Foreground : LeaderboardStyle.WithAlpha(LeaderboardStyle.Muted, 0.3f);
        }

        private void UpdateChromeForMode() {
            if (!_parsed) {
                return;
            }

            _cardFill.color = _gameplayMode ? CardFillGameplay : CardFillMenu;
            _gripBar.gameObject.SetActive(!_locked && !_gameplayMode);
            _lockButton.gameObject.SetActive(!_gameplayMode);
            _resetButton.gameObject.SetActive(!_gameplayMode && !_locked && _hasCustomPose);
            _footerSeparator.gameObject.SetActive(!_gameplayMode);
            _footerRoot.gameObject.SetActive(!_gameplayMode);

            _lockLabel.text = _locked ? "Locked" : "Lock";
            _lockLabel.color = _locked ? LeaderboardStyle.Primary : LeaderboardStyle.Foreground;
            _lockButton.color = _locked ? LeaderboardStyle.Primary : LeaderboardStyle.Control;

            if (_gameplayMode) {
                _jumpLatestButton.gameObject.SetActive(false);
                HideKeyboard();
            }
        }

        private void UpdateHeaderVisuals() {
            if (!_parsed) {
                return;
            }

            _connectionDot.color = _connected ? ConnectedDotColor : LeaderboardStyle.WithAlpha(LeaderboardStyle.Muted, 0.5f);
        }

        private void UpdateViewerPill() {
            if (!_parsed) {
                return;
            }

            bool visible = !string.IsNullOrWhiteSpace(_viewerStatus);
            _viewerPill.gameObject.SetActive(visible);
            if (visible) {
                _viewerText.text = _viewerStatus;
            }
        }

        private void UpdateSendButtonVisuals() {
            if (!_parsed) {
                return;
            }

            if (!string.IsNullOrWhiteSpace(_chatDraft)) {
                _sendLabel.text = "Draft: " + Truncate(_chatDraft, 32);
                _sendLabel.color = LeaderboardStyle.Primary;
            } else if (_connected) {
                _sendLabel.text = "Send message";
                _sendLabel.color = LeaderboardStyle.Foreground;
            } else {
                _sendLabel.text = "Chat disconnected";
                _sendLabel.color = LeaderboardStyle.Muted;
            }
        }

        private void UpdateToastVisuals() {
            if (!_parsed) {
                return;
            }

            bool visible = HasStatusLine;
            _toastRoot.gameObject.SetActive(visible);
            if (visible) {
                float toastY = (_gameplayMode ? FeedBottomGameplayY : FeedBottomMenuY) + 2.7f;
                _toastRoot.anchoredPosition = new Vector2(0f, toastY);
                _toastText.text = _status;
                _toastRoot.SetAsLastSibling();
                _animator.Appear(_toastRoot, new Vector2(0f, -1.2f), UIAnimator.Quick);
            }

            RenderVisibleRows(animateNew: false);
        }

        private void ApplyStatus(string value, bool autoClear) {
            string nextStatus = string.IsNullOrWhiteSpace(value) ? DefaultStatus : value;
            bool changed = _status != nextStatus;
            _status = nextStatus;
            _statusAutoClear = autoClear && HasStatusLine;
            RestartStatusAutoClear();
            if (changed || HasStatusLine) {
                UpdateToastVisuals();
            }
        }

        private IEnumerator ClearStatusAfterDelay() {
            yield return new WaitForSeconds(StatusAutoClearSeconds);
            _statusAutoClear = false;
            _statusClearCoroutine = null;
            if (_status != DefaultStatus) {
                _status = DefaultStatus;
                UpdateToastVisuals();
                RenderVisibleRows(animateNew: false);
            }
        }

        private void OpenLink(LiveChatLinkTarget target) =>
            _linkService.Open(target, CancellationToken.None).RunTask();

        private float CurrentTextScale => Mathf.Clamp(_settings?.Current.liveChatOverlayTextScale ?? 1.25f, 0.9f, 1.8f);

        private float MessageFontSize(bool isChat) => (isChat ? MessageBaseFontSize : LogBaseFontSize) * CurrentTextScale;

        private bool HasStatusLine => !string.IsNullOrWhiteSpace(_status) && _status != DefaultStatus;

        private float MeasureRowHeight(LiveChatRowModel model) {
            float scale = CurrentTextScale;
            if (_heightCache.TryGetValue(model.Key, out (string Text, float Scale, float Height) cached)
                && cached.Text == model.DisplayText
                && Math.Abs(cached.Scale - scale) < 0.001f) {
                return cached.Height;
            }

            float minHeight = (model.IsChat ? RowMinHeight : 4.8f) * scale;
            float measured = minHeight;
            if (_measureText != null) {
                _measureText.fontSize = MessageFontSize(model.IsChat);
                Vector2 preferred = _measureText.GetPreferredValues(model.DisplayText, MessageTextWidth, float.PositiveInfinity);
                if (!float.IsNaN(preferred.y) && !float.IsInfinity(preferred.y) && preferred.y > 0f) {
                    measured = Math.Max(minHeight, preferred.y + RowTextPadY * 2f);
                }
            }

            if (_heightCache.Count > 160) {
                _heightCache.Clear();
            }

            _heightCache[model.Key] = (model.DisplayText, scale, measured);
            return measured;
        }

        private void EnsureKeyboard() {
            if (_chatKeyboard != null) {
                return;
            }

            _keyboardParserParams = BSMLHotReload.ParseMarkup(KeyboardMarkup, gameObject, this);
            _chatKeyboard = GetComponentInChildren<ModalKeyboard>(true);
        }

        private void OpenKeyboard() {
            EnsureKeyboard();
            if (_chatKeyboard == null) {
                return;
            }

            PositionKeyboard();
            EnsureKeyboardDismissZones();
            _keyboardParserParams?.EmitEvent("open-chat-keyboard");
            _chatKeyboard.SetText(_chatDraft);
            StartCoroutine(PositionKeyboardNextFrame());
        }

        private IEnumerator PositionKeyboardNextFrame() {
            yield return null;
            PositionKeyboard();
            EnsureKeyboardDismissZones();
            _chatKeyboard?.SetText(_chatDraft);
        }

        private void PositionKeyboard() {
            if (_chatKeyboard == null) {
                return;
            }

            RectTransform rectTransform = _chatKeyboard.transform as RectTransform;
            if (rectTransform == null) {
                return;
            }

            ApplyKeyboardSizing(rectTransform);

            Camera mainCamera = Camera.main;
            if (mainCamera != null) {
                Transform cameraTransform = mainCamera.transform;
                Vector3 position = cameraTransform.position
                    + (cameraTransform.forward * KeyboardDistance)
                    + (cameraTransform.up * KeyboardVerticalOffset);
                rectTransform.position = position;
                rectTransform.rotation = Quaternion.LookRotation(position - cameraTransform.position, cameraTransform.up);
                rectTransform.localScale = Vector3.one;
                return;
            }

            rectTransform.anchorMin = new Vector2(0.5f, 0f);
            rectTransform.anchorMax = new Vector2(0.5f, 0f);
            rectTransform.pivot = new Vector2(0.5f, 0.5f);
            rectTransform.anchoredPosition = new Vector2(0f, -52f);
            rectTransform.localScale = Vector3.one;
        }

        private void ApplyKeyboardSizing(RectTransform rectTransform) {
            rectTransform.sizeDelta = new Vector2(KeyboardWidth, KeyboardHeight);
            RectTransform background = rectTransform.Find("BG") as RectTransform;
            if (background != null) {
                background.anchorMin = new Vector2(0.5f, 0.5f);
                background.anchorMax = new Vector2(0.5f, 0.5f);
                background.pivot = new Vector2(0.5f, 0.5f);
                background.anchoredPosition = Vector2.zero;
                background.sizeDelta = new Vector2(KeyboardWidth, KeyboardHeight);
                background.localScale = Vector3.one;
                if (background.TryGetComponent(out ImageView bgImage)) {
                    _materials.ConfigureRoundedRect(bgImage, 1.4f);
                    bgImage.color = LeaderboardStyle.WithAlpha(LeaderboardStyle.Card, 0.96f);
                }
            }

            Transform keyboardParent = rectTransform.Find("KeyboardParent");
            if (keyboardParent == null) {
                return;
            }

            if (keyboardParent is RectTransform keyboardParentRect) {
                keyboardParentRect.anchoredPosition = Vector2.zero;
                keyboardParentRect.sizeDelta = new Vector2(KeyboardWidth, KeyboardHeight);
            }

            keyboardParent.localScale = Vector3.one * KeyboardContentScale;
        }

        internal void HideKeyboard() {
            if (_chatKeyboard != null) {
                _keyboardParserParams?.EmitEvent("hide-chat-keyboard");
            }
        }

        private void EnsureKeyboardDismissZones() {
            if (_keyboardDismissZonesObject != null || _chatKeyboard == null) {
                return;
            }

            _keyboardDismissZonesObject = new GameObject("Live Chat Keyboard Outside Dismiss Zones", typeof(RectTransform)) { layer = 5 };
            _keyboardDismissZonesObject.transform.SetParent(_chatKeyboard.transform, false);
            _keyboardDismissZonesObject.transform.SetAsFirstSibling();

            RectTransform root = (RectTransform)_keyboardDismissZonesObject.transform;
            root.anchorMin = new Vector2(0.5f, 0.5f);
            root.anchorMax = new Vector2(0.5f, 0.5f);
            root.pivot = new Vector2(0.5f, 0.5f);
            root.anchoredPosition = Vector2.zero;
            root.sizeDelta = Vector2.zero;
            root.localScale = Vector3.one;

            float sideWidth = (KeyboardDismissWidth - KeyboardWidth) * 0.5f;
            float verticalHeight = (KeyboardDismissHeight - KeyboardHeight) * 0.5f;
            AddKeyboardDismissZone(root, new Vector2(-(KeyboardWidth * 0.5f) - (sideWidth * 0.5f), 0f), new Vector2(sideWidth, KeyboardDismissHeight));
            AddKeyboardDismissZone(root, new Vector2((KeyboardWidth * 0.5f) + (sideWidth * 0.5f), 0f), new Vector2(sideWidth, KeyboardDismissHeight));
            AddKeyboardDismissZone(root, new Vector2(0f, (KeyboardHeight * 0.5f) + (verticalHeight * 0.5f)), new Vector2(KeyboardWidth, verticalHeight));
            AddKeyboardDismissZone(root, new Vector2(0f, -(KeyboardHeight * 0.5f) - (verticalHeight * 0.5f)), new Vector2(KeyboardWidth, verticalHeight));
        }

        private void AddKeyboardDismissZone(Transform parent, Vector2 anchoredPosition, Vector2 sizeDelta) {
            GameObject zoneObject = new GameObject("Dismiss Zone", typeof(RectTransform)) { layer = 5 };
            zoneObject.transform.SetParent(parent, false);

            RectTransform rectTransform = (RectTransform)zoneObject.transform;
            rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            rectTransform.pivot = new Vector2(0.5f, 0.5f);
            rectTransform.anchoredPosition = anchoredPosition;
            rectTransform.sizeDelta = sizeDelta;
            rectTransform.localScale = Vector3.one;

            ImageView image = zoneObject.AddComponent<ImageView>();
            image.material = Utilities.ImageResources.NoGlowMat;
            image.sprite = Utilities.ImageResources.BlankSprite;
            image.color = Color.clear;
            image.raycastTarget = true;

            PointerTarget target = zoneObject.AddComponent<PointerTarget>();
            target.Clicked = HideKeyboard;
        }

        private static string EscapeRichText(string value) => (value ?? string.Empty).Replace("<", "<\u2060");

        private static string Truncate(string value, int maxLength) {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength) {
                return value ?? string.Empty;
            }

            return value.Substring(0, maxLength - 3) + "...";
        }

        private sealed class LiveChatRowModel {
            internal LiveChatRowModel(LiveChatEntry entry, LiveChatLinkTarget linkTarget, string formattedSenderName, string text, string localPlayerId) {
                Key = entry.Key;
                IsChat = entry.IsChat;
                IsSelf = entry.IsChat && !string.IsNullOrEmpty(localPlayerId) && string.Equals(entry.SenderPlayerId, localPlayerId, StringComparison.Ordinal);
                LinkTarget = linkTarget;

                string safeTime = EscapeRichText(entry.DisplayTime);
                string timePrefix = string.IsNullOrEmpty(safeTime) ? string.Empty : $"<size=82%><color={TimeColorHex}>{safeTime}</color></size>  ";
                string detail = EscapeRichText(Truncate(text, 180));
                string linkSuffix = linkTarget == null
                    ? string.Empty
                    : (linkTarget.Kind == LiveChatLinkKind.ExternalUrl ? $"  <size=82%><color={LinkTagHex}><b>[Open link]</b></color></size>" : $"  <size=82%><color={LinkTagHex}><b>[Open map]</b></color></size>");

                if (entry.IsChat) {
                    DisplayText = $"{timePrefix}{formattedSenderName}  {detail}{linkSuffix}";
                } else {
                    DisplayText = $"{timePrefix}<color={LogNameColorHex}>{detail}</color>{linkSuffix}";
                }
            }

            internal string Key { get; }
            internal bool IsChat { get; }
            internal bool IsSelf { get; }
            internal LiveChatLinkTarget LinkTarget { get; }
            internal string DisplayText { get; }
        }

        private readonly struct VisibleRowLayout {
            internal VisibleRowLayout(LiveChatRowModel model, float y, float height) {
                Model = model;
                Y = y;
                Height = height;
            }

            internal LiveChatRowModel Model { get; }
            internal float Y { get; }
            internal float Height { get; }
        }

        private sealed class ChatRowView {
            private readonly ImageView _background;
            private readonly CurvedTextMeshPro _text;
            private readonly HoverHint _hoverHint;
            private readonly UIAnimator _animator;
            private readonly Action<LiveChatLinkTarget> _openLink;

            private LiveChatLinkTarget _linkTarget;
            private Color _restColor;
            private string _boundText;
            private float _boundFontSize = -1f;
            private float _boundHeight = -1f;
            private bool _boundIsChat;
            private bool _boundIsSelf;
            private bool _boundHasLink;

            internal RectTransform Root { get; }
            internal string BoundKey { get; private set; }

            internal ChatRowView(RectTransform parent, ScoreSaberUIMaterials materials, UIAnimator animator, Action<LiveChatLinkTarget> openLink) {
                _animator = animator;
                _openLink = openLink;

                Root = UIElements.CreateRect(parent, "ChatRow", Vector2.zero, new Vector2(ContentWidth, RowMinHeight));
                Root.pivot = new Vector2(0.5f, 0f);

                _background = UIElements.CreateImage(Root, "Background", Vector2.zero, Vector2.zero);
                UIElements.Stretch(_background.rectTransform);
                materials.ConfigureRoundedRect(_background, 0.9f);

                _text = UIElements.CreateText(Root, "Text", Vector2.zero, Vector2.zero, MessageBaseFontSize, TextAlignmentOptions.TopLeft);
                _text.richText = true;
                _text.SetWordWrapping(true);
                _text.maxVisibleLines = 6;
                _text.overflowMode = TextOverflowModes.Ellipsis;
                _text.lineSpacing = TextLineSpacing;
                _text.rectTransform.anchorMin = new Vector2(0f, 1f);
                _text.rectTransform.anchorMax = new Vector2(0f, 1f);
                _text.rectTransform.pivot = new Vector2(0f, 1f);
                _text.rectTransform.anchoredPosition = new Vector2(RowTextPadLeft, -RowTextPadY);
                _text.rectTransform.sizeDelta = new Vector2(ContentWidth - RowTextPadLeft - RowTextPadRight, RowMinHeight - RowTextPadY * 2f);

                _hoverHint = BeatSaberUI.DiContainer.InstantiateComponent<HoverHint>(_background.gameObject);
                _hoverHint.enabled = false;

                PointerTarget pointer = _background.gameObject.AddComponent<PointerTarget>();
                pointer.Clicked = () => {
                    if (_linkTarget != null) {
                        UIElements.PlayClickSound();
                        _openLink(_linkTarget);
                    }
                };
                pointer.Hovered = hovered => {
                    if (_linkTarget != null && Root.gameObject.activeInHierarchy) {
                        _animator.FadeColor(_background, hovered ? LinkRowHoverFill : _restColor, UIAnimator.Quick);
                    }
                };
            }

            internal void SetActive(bool active) {
                if (Root.gameObject.activeSelf != active) {
                    Root.gameObject.SetActive(active);
                }
            }

            internal void Warmup(float fontSize, string text) {
                BoundKey = null;
                _boundText = null;
                _boundFontSize = -1f;
                _boundHeight = -1f;
                SetActive(true);
                _text.fontSize = fontSize;
                _text.text = text;
                _text.ForceMeshUpdate(true);
            }

            internal void Bind(LiveChatRowModel model, float y, float height, float fontSize) {
                SetActive(true);
                Root.anchoredPosition = new Vector2(0f, y);

                bool hasLink = model.LinkTarget != null;
                bool heightChanged = Math.Abs(_boundHeight - height) > 0.01f;
                bool contentSame = BoundKey == model.Key
                    && _boundText == model.DisplayText
                    && Math.Abs(_boundFontSize - fontSize) < 0.001f
                    && _boundIsChat == model.IsChat
                    && _boundIsSelf == model.IsSelf
                    && _boundHasLink == hasLink
                    && !heightChanged;
                if (contentSame) {
                    _linkTarget = model.LinkTarget;
                    return;
                }

                BoundKey = model.Key;
                _boundText = model.DisplayText;
                _boundFontSize = fontSize;
                _boundHeight = height;
                _boundIsChat = model.IsChat;
                _boundIsSelf = model.IsSelf;
                _boundHasLink = hasLink;

                if (heightChanged) {
                    Root.sizeDelta = new Vector2(ContentWidth, height);
                    _text.rectTransform.sizeDelta = new Vector2(ContentWidth - RowTextPadLeft - RowTextPadRight, Math.Max(2f, height - RowTextPadY * 2f));
                }

                _linkTarget = model.LinkTarget;
                _restColor = hasLink
                    ? LinkRowFill
                    : model.IsSelf
                        ? SelfRowFill
                        : model.IsChat
                            ? ChatRowFill
                            : LogRowFill;

                _animator.Kill(_background, "color");
                _background.color = _restColor;
                _background.raycastTarget = hasLink;

                if (_hoverHint.enabled != hasLink) {
                    _hoverHint.enabled = hasLink;
                }
                if (hasLink) {
                    string hint = _linkTarget.Kind == LiveChatLinkKind.ExternalUrl ? "Open link in browser" : "Download and open map";
                    if (_hoverHint.text != hint) {
                        _hoverHint.text = hint;
                    }
                }

                _text.fontSize = fontSize;
                _text.color = model.IsChat ? LeaderboardStyle.Foreground : LeaderboardStyle.Muted;
                _text.text = model.DisplayText;
            }
        }
    }
}
