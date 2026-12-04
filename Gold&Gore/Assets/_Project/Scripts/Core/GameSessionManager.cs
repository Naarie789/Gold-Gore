using System;
using System.Collections;
using GoldAndGore.Persistence;
using GoldAndGore.Settings;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GoldAndGore.Core
{
    public enum PendingSessionAction
    {
        None = 0,
        StartNewRunWithIntro = 1,
        StartNewRunImmediate = 2,
        LoadSaveSlot = 3
    }

    /// <summary>
    /// Persistent cross-scene session manager (<c>DontDestroyOnLoad</c>) supporting multi-scene transitions
    /// (MainMenu <-> Arena), async loading progress, save-slot load handoffs, and global settings initialization.
    /// </summary>
    public sealed class GameSessionManager : MonoBehaviour
    {
        public const string DefaultArenaSceneName = "Slavica Free 2022 Version";
        public const string MainMenuSceneName = "MainMenu";

        private static GameSessionManager _instance;

        private PendingSessionAction _pendingAction = PendingSessionAction.None;
        private int _pendingLoadSlotIndex = -1;
        private bool _isLoadingScene;

        public static GameSessionManager Instance
        {
            get
            {
                if (_instance == null && Application.isPlaying)
                {
                    _instance = FindAnyObjectByType<GameSessionManager>();
                    if (_instance == null)
                    {
                        var go = new GameObject("GoldAndGore_SessionManager");
                        _instance = go.AddComponent<GameSessionManager>();
                    }
                }

                return _instance;
            }
        }

        public static bool HasInstance => _instance != null;

        public PendingSessionAction PendingAction => _pendingAction;
        public int PendingLoadSlotIndex => _pendingLoadSlotIndex;
        public bool IsLoadingScene => _isLoadingScene;

        public event Action<string, float> SceneLoadProgressChanged;
        public event Action<string> SceneLoadCompleted;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            if (Application.isPlaying)
            {
                DontDestroyOnLoad(gameObject);
                // Ensure settings are loaded once at startup
                _ = GameSettingsService.Shared;
                _ = SaveLoadService.Shared;
            }
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        public void RequestNewRun(bool playIntroCinematic, string targetArenaScene = DefaultArenaSceneName)
        {
            _pendingAction = playIntroCinematic
                ? PendingSessionAction.StartNewRunWithIntro
                : PendingSessionAction.StartNewRunImmediate;
            _pendingLoadSlotIndex = -1;

            if (IsSceneLoadedAndActive(targetArenaScene))
            {
                return;
            }

            LoadSceneAsyncSafe(targetArenaScene);
        }

        public void RequestLoadSaveSlot(int slotIndex, string targetArenaScene = DefaultArenaSceneName)
        {
            _pendingAction = PendingSessionAction.LoadSaveSlot;
            _pendingLoadSlotIndex = slotIndex;

            if (IsSceneLoadedAndActive(targetArenaScene))
            {
                return;
            }

            LoadSceneAsyncSafe(targetArenaScene);
        }

        public void RequestReturnToMainMenu()
        {
            _pendingAction = PendingSessionAction.None;
            _pendingLoadSlotIndex = -1;

            if (CanLoadSceneByName(MainMenuSceneName) && !IsSceneLoadedAndActive(MainMenuSceneName))
            {
                LoadSceneAsyncSafe(MainMenuSceneName);
            }
        }

        public PendingSessionAction ConsumePendingAction(out int loadSlotIndex)
        {
            PendingSessionAction action = _pendingAction;
            loadSlotIndex = _pendingLoadSlotIndex;
            _pendingAction = PendingSessionAction.None;
            _pendingLoadSlotIndex = -1;
            return action;
        }

        public bool CanLoadSceneByName(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName))
            {
                return false;
            }

            return Application.CanStreamedLevelBeLoaded(sceneName);
        }

        public void LoadSceneAsyncSafe(string sceneName)
        {
            if (_isLoadingScene || string.IsNullOrEmpty(sceneName))
            {
                return;
            }

            if (!CanLoadSceneByName(sceneName))
            {
                Debug.LogWarning($"[Gold & Gore] Scene '{sceneName}' is not in Build Settings; staying in active scene.");
                return;
            }

            StartCoroutine(LoadSceneCoroutine(sceneName));
        }

        private IEnumerator LoadSceneCoroutine(string sceneName)
        {
            _isLoadingScene = true;
            Time.timeScale = 1f;
            SceneLoadProgressChanged?.Invoke(sceneName, 0f);

            AsyncOperation op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            if (op == null)
            {
                _isLoadingScene = false;
                yield break;
            }

            while (!op.isDone)
            {
                float progress = Mathf.Clamp01(op.progress / 0.9f);
                SceneLoadProgressChanged?.Invoke(sceneName, progress);
                yield return null;
            }

            _isLoadingScene = false;
            SceneLoadProgressChanged?.Invoke(sceneName, 1f);
            SceneLoadCompleted?.Invoke(sceneName);
        }

        private static bool IsSceneLoadedAndActive(string sceneName)
        {
            Scene active = SceneManager.GetActiveScene();
            return active.IsValid() && string.Equals(active.name, sceneName, StringComparison.OrdinalIgnoreCase);
        }
    }
}
