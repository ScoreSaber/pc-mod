using BeatSaberMarkupLanguage;
using HarmonyLib;
using IPA;
using IPA.Loader;
using BeatSaberMarkupLanguage.Util;
using ScoreSaber.Core;
using ScoreSaber.Core.Configuration;
using ScoreSaber.Core.Platform;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Core.Presentation.BSML;
using ScoreSaber.Features.Live;
using ScoreSaber.Features.Replays;
using ScoreSaber.Features.Replays.Installers;
using ScoreSaber.Features.ScoreSubmission.Services;
using ScoreSaber.Features.Players.Profile;
using ScoreSaber.Features.Realms;
using SiraUtil.Web;
using SiraUtil.Zenject;
using System.Diagnostics;
using System.Reflection;
using IPALogger = IPA.Logging.Logger;

namespace ScoreSaber {
    [Plugin(RuntimeOptions.DynamicInit)]
    public class Plugin {

        internal static IPALogger Log { get; private set; }
        internal static Plugin Instance { get; private set; }

        internal static SettingsService SettingsService { get; private set; }

        internal Http HttpInstance { get; private set; }
        internal ReplayState ReplayState { get; private set; }
        internal ScoreSaberUIMaterials UIMaterials { get; private set; }

        internal System.Version LibVersion;
        internal Harmony harmony;
        internal PluginMetadata Metadata;
        private BSMLParser _registeredParser;

        [Init]
        public Plugin(IPALogger logger, PluginMetadata metadata, Zenjector zenjector) {

            Log = logger;
            Instance = this;
            Metadata = metadata;
            SettingsService = new SettingsService();
            ReplayState = new ReplayState();
            UIMaterials = new ScoreSaberUIMaterials();
            ReplayStateRegistry.Use(ReplayState);

            zenjector.UseLogger(logger);
            zenjector.ExposeFromContract<ComboUIController>("Environment");
            zenjector.ExposeFromContract<GameEnergyUIPanel>("Environment");
            zenjector.Install<AppInstaller>(Location.App);
            zenjector.Install<MainInstaller>(Location.Menu);
            zenjector.Install<ImberInstaller>(Location.StandardPlayer);
            zenjector.Install<PlaybackInstaller>(Location.StandardPlayer);
            zenjector.Install<RecordInstaller, StandardGameplayInstaller>();
            zenjector.Install<RecordInstaller, MultiplayerLocalActivePlayerInstaller>();
            zenjector.Install<LiveGameplayInstaller, StandardGameplayInstaller>();
            zenjector.Install<LiveGameplayInstaller, MultiplayerLocalActivePlayerInstaller>();
            zenjector.UseHttpService(HttpServiceType.UnityWebRequests);
            zenjector.UseAutoBinder();

            LibVersion = Assembly.GetExecutingAssembly().GetName().Version;
            HttpInstance = new Http(new HttpOptions() { baseURL = ScoreSaberEndpoints.ApiBaseUrl, applicationName = "ScoreSaber-PC", version = LibVersion });
            OpenXRManager.Initialize();
            SteamSettings.Initialize();
        }

        [OnEnable]
        public void OnEnable() {
            MainMenuAwaiter.MainMenuInitializing += MainMenuInit;
            SettingsService.Load();
            ReplayState.Reset();
            if (!SettingsService.Current.disableScoreSaber) {
                harmony = new Harmony("com.umbranox.BeatSaber.ScoreSaber");
                harmony.PatchAll(Assembly.GetExecutingAssembly());
            }
        }

        private void MainMenuInit() {
            BSMLParser parser = BsmlParser.Instance;
            if (ReferenceEquals(_registeredParser, parser)) {
                return;
            }

            _registeredParser = parser;
            parser.RegisterTag(new ProfileDetailViewTag(Metadata.Assembly));
            parser.RegisterTag(new RealmSwitcherTag());
            parser.RegisterTag(new RowTag());
            parser.RegisterTag(new ColumnTag());
            parser.RegisterTag(new PillTag(UIMaterials));
            parser.RegisterTag(new CardTag(UIMaterials));
            parser.RegisterTag(new SeparatorTag());
            parser.RegisterTag(new GridTag());
            parser.RegisterTag(new ButtonTag(UIMaterials));
            parser.RegisterTypeHandler(new ScoreSaberImageHandler(UIMaterials));
            parser.RegisterTypeHandler(new ScoreSaberTextHandler());
            parser.RegisterTypeHandler(new ScoreSaberGridHandler());
            parser.RegisterTypeHandler(new ScoreSaberButtonHandler(UIMaterials));
            parser.RegisterMacro(new PaletteMacro());
            parser.RegisterMacro(new FilterBarMacro());
            parser.RegisterMacro(new PagedListMacro());
        }

        // BS Utils and SiraUtil reflect this property and call SetValue on it, no touchy!
        public static bool ScoreSubmission {
            get => ScoreSubmissionRegistry.IsEnabled;
            set {
                if (!IsLegacyScoreSubmissionCaller()) {
                    return;
                }

                if (ReplayStateRegistry.IsPlaybackEnabled) {
                    return;
                }

                ScoreSubmissionRegistry.SetEnabled(value);
            }
        }

        private static bool IsLegacyScoreSubmissionCaller() {
            var frames = new StackTrace().GetFrames();
            if (frames == null) {
                return false;
            }

            foreach (StackFrame frame in frames) {
                MethodBase method = frame.GetMethod();
                string typeName = method?.DeclaringType?.FullName;
                if (!string.IsNullOrEmpty(typeName) && (typeName.Contains("BS_Utils") || typeName.Contains("SiraUtil"))) {
                    return true;
                }
            }

            return false;
        }
    }
}
