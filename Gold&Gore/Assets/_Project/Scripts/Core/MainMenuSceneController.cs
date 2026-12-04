using GoldAndGore.Persistence;
using GoldAndGore.Presentation;
using GoldAndGore.Settings;
using GoldAndGore.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace GoldAndGore.Core
{
    /// <summary>
    /// Standalone controller for a dedicated <c>MainMenu.unity</c> scene (Skill 03: Multi-Scene Architecture).
    /// Renders the stylized Gold &amp; Gore Main Menu, Settings, Save/Load Ledger, and async Loading Bar
    /// before transitioning cleanly into <c>Slavica Free 2022 Version</c> via <see cref="GameSessionManager"/>.
    /// </summary>
    public sealed class MainMenuSceneController : MonoBehaviour
    {
        [SerializeField] private InputActionAsset _inputActionsAsset;
        [SerializeField] private string _arenaSceneName = GameSessionManager.DefaultArenaSceneName;

        private MainMenuView _mainMenuView;
        private SettingsMenuView _settingsMenuView;
        private SaveLoadMenuView _saveLoadMenuView;
        private GameObject _loadingOverlay;
        private Image _loadingBarFill;
        private Text _loadingStatusText;

        private void Awake()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Time.timeScale = 1f;

            _ = GameSessionManager.Instance;
            GameAudioPresenter audioPresenter = GetComponent<GameAudioPresenter>() ?? gameObject.AddComponent<GameAudioPresenter>();
            audioPresenter.Initialize();

            BuildStandaloneMenuCanvas();
            GameSessionManager.Instance.SceneLoadProgressChanged += OnSceneLoadProgress;
        }

        private void OnDestroy()
        {
            if (GameSessionManager.HasInstance)
            {
                GameSessionManager.Instance.SceneLoadProgressChanged -= OnSceneLoadProgress;
            }
        }

        private void BuildStandaloneMenuCanvas()
        {
            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var esGo = new GameObject("EventSystem");
                esGo.AddComponent<EventSystem>();
                esGo.AddComponent<InputSystemUIInputModule>();
            }

            var canvasGo = new GameObject("GoldAndGore_MainMenuCanvas");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            GameObject mainMenuRoot = MedievalUiTheme.CreatePlainPanel("MainMenuRoot", canvasGo.transform, new Color(0.08f, 0.04f, 0.04f, 1f), Vector2.zero, Vector2.one);
            _mainMenuView = mainMenuRoot.AddComponent<MainMenuView>();

            GameObject titlePlaque = MedievalUiTheme.CreateGoreBannerPanel("TitleGoreCrest", mainMenuRoot.transform, new Vector2(0.18f, 0.70f), new Vector2(0.82f, 0.94f));
            Text titleText = MedievalUiTheme.CreateStyledText(
                "GameTitleText",
                titlePlaque.transform,
                "<color=#F5CF58><b>GOLD</b></color>  <color=#EFE3C8>&amp;</color>  <color=#D62822><b>GORE</b></color>",
                66,
                TextAnchor.MiddleCenter,
                MedievalUiTheme.BrightCoinGold,
                new Vector2(0.05f, 0.36f),
                new Vector2(0.95f, 0.90f),
                addOutline: true);
            titleText.gameObject.AddComponent<UiGoldShimmer>();
            MedievalUiTheme.CreateStyledText(
                "GameSubtitleText",
                titlePlaque.transform,
                "✦  THE CURSED WHEEL OF SLAVICA — 100 WAVES OF BLOOD &amp; FORTUNE  ✦",
                20,
                TextAnchor.MiddleCenter,
                MedievalUiTheme.ParchmentCream,
                new Vector2(0.06f, 0.12f),
                new Vector2(0.94f, 0.36f),
                addOutline: true);

            GameObject menuButtonsPlaque = MedievalUiTheme.CreateGildedPanel("MainMenuButtonsPlaque", mainMenuRoot.transform, new Vector2(0.06f, 0.14f), new Vector2(0.42f, 0.66f));
            Button continueBtn = MedievalUiTheme.CreateMedievalButton("ContinueRunButton", menuButtonsPlaque.transform, "CONTINUE RUN", new Color(0.72f, 0.52f, 0.15f, 1f), new Vector2(0.08f, 0.78f), new Vector2(0.92f, 0.92f), 19);
            Button newRunBtn = MedievalUiTheme.CreateMedievalButton("NewRunButton", menuButtonsPlaque.transform, "⚔  NEW RUN (STORY INTRO)", new Color(0.64f, 0.15f, 0.12f, 1f), new Vector2(0.08f, 0.60f), new Vector2(0.92f, 0.74f), 20);
            Button loadGameBtn = MedievalUiTheme.CreateMedievalButton("LoadGameButton", menuButtonsPlaque.transform, "LOAD SAVED RUN", new Color(0.36f, 0.27f, 0.18f, 1f), new Vector2(0.08f, 0.42f), new Vector2(0.92f, 0.56f), 19);
            Button settingsBtn = MedievalUiTheme.CreateMedievalButton("SettingsButton", menuButtonsPlaque.transform, "SETTINGS & CONTROLS", new Color(0.30f, 0.24f, 0.18f, 1f), new Vector2(0.08f, 0.24f), new Vector2(0.92f, 0.38f), 19);
            Button quitBtn = MedievalUiTheme.CreateMedievalButton("QuitButton", menuButtonsPlaque.transform, "ABANDON PIT (QUIT)", new Color(0.24f, 0.12f, 0.11f, 1f), new Vector2(0.08f, 0.07f), new Vector2(0.92f, 0.20f), 18);

            GameObject chroniclePlaque = MedievalUiTheme.CreateIronPanel("CareerChroniclePlaque", mainMenuRoot.transform, new Vector2(0.56f, 0.14f), new Vector2(0.94f, 0.42f));
            Text careerLedgerText = MedievalUiTheme.CreateStyledText("CareerLedgerText", chroniclePlaque.transform, string.Empty, 18, TextAnchor.UpperLeft, MedievalUiTheme.ParchmentCream, new Vector2(0.06f, 0.08f), new Vector2(0.94f, 0.92f));
            careerLedgerText.lineSpacing = 1.25f;

            _settingsMenuView = SettingsMenuView.BuildRuntimeView(canvasGo.transform);
            _settingsMenuView.Bind(GameSettingsService.Shared, _inputActionsAsset);

            var saveHost = new GameObject("SaveLoadHost");
            saveHost.transform.SetParent(canvasGo.transform, worldPositionStays: false);
            _saveLoadMenuView = saveHost.AddComponent<SaveLoadMenuView>();
            _saveLoadMenuView.BuildAndBind(
                canvasGo.transform,
                SaveLoadService.Shared,
                onSaveToSlotRequested: null,
                onLoadFromSlotRequested: slot =>
                {
                    GameSessionManager.Instance.RequestLoadSaveSlot(slot, _arenaSceneName);
                    return true;
                },
                onClosed: () => _mainMenuView?.RefreshMenuData());

            _mainMenuView.Bind(
                mainMenuRoot,
                continueBtn,
                newRunBtn,
                loadGameBtn,
                settingsBtn,
                quitBtn,
                careerLedgerText,
                SaveLoadService.Shared,
                onContinueSlotRequested: slot => GameSessionManager.Instance.RequestLoadSaveSlot(slot, _arenaSceneName),
                onNewRunRequested: () => GameSessionManager.Instance.RequestNewRun(playIntroCinematic: true, _arenaSceneName),
                onOpenLoadMenuRequested: () => _saveLoadMenuView.Open(allowSaving: false),
                onOpenSettingsRequested: () => _settingsMenuView.Open(),
                onQuitRequested: QuitApplication);

            // Async Loading Overlay
            _loadingOverlay = MedievalUiTheme.CreatePlainPanel("LoadingOverlay", canvasGo.transform, new Color(0.04f, 0.02f, 0.02f, 0.96f), Vector2.zero, Vector2.one);
            GameObject loadingBox = MedievalUiTheme.CreateGildedPanel("LoadingPlaque", _loadingOverlay.transform, new Vector2(0.24f, 0.38f), new Vector2(0.76f, 0.62f));
            _loadingStatusText = MedievalUiTheme.CreateStyledText("LoadingStatusText", loadingBox.transform, "ENTERING SLAVICA...", 26, TextAnchor.MiddleCenter, MedievalUiTheme.BrightCoinGold, new Vector2(0.06f, 0.48f), new Vector2(0.94f, 0.88f), addOutline: true);
            GameObject barBg = MedievalUiTheme.CreatePlainPanel("LoadingBarBg", loadingBox.transform, new Color(0.14f, 0.04f, 0.04f, 1f), new Vector2(0.08f, 0.20f), new Vector2(0.92f, 0.40f));
            GameObject barFill = MedievalUiTheme.CreatePlainPanel("LoadingBarFill", barBg.transform, MedievalUiTheme.AntiqueGold, Vector2.zero, new Vector2(0f, 1f));
            _loadingBarFill = barFill.GetComponent<Image>();
            _loadingOverlay.SetActive(false);
        }

        private void OnSceneLoadProgress(string sceneName, float progress)
        {
            if (_loadingOverlay != null) _loadingOverlay.SetActive(true);
            if (_loadingStatusText != null) _loadingStatusText.text = $"MARCHING TO {sceneName.ToUpperInvariant()}... {Mathf.RoundToInt(progress * 100f)}%";
            if (_loadingBarFill != null)
            {
                RectTransform rt = _loadingBarFill.rectTransform;
                rt.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);
            }
        }

        private static void QuitApplication()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
