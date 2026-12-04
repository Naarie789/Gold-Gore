using System;
using GoldAndGore.Core;
using GoldAndGore.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace GoldAndGore.UI
{
    /// <summary>
    /// Displays Pause, Game Over, and Victory overlays with Resume, Save/Load, Settings,
    /// Restart Run, and Main Menu actions.
    /// </summary>
    public sealed class RunEndOverlayView : MonoBehaviour
    {
        [SerializeField] private GameObject _overlayPanel;
        [SerializeField] private Text _titleText;
        [SerializeField] private Text _subtitleText;
        [SerializeField] private Button _resumeButton;
        [SerializeField] private Button _saveLoadButton;
        [SerializeField] private Button _settingsButton;
        [SerializeField] private Button _restartButton;
        [SerializeField] private Button _mainMenuButton;

        private RunStateController _runStateController;
        private Action _onRestartRequested;
        private Action _onSaveLoadRequested;
        private Action _onSettingsRequested;
        private Action _onMainMenuRequested;

        public bool IsOverlayVisible => _overlayPanel != null ? _overlayPanel.activeSelf : gameObject.activeSelf;
        public string CurrentTitle => _titleText != null ? _titleText.text : string.Empty;

        private void OnDestroy()
        {
            UnsubscribeEvents();
        }

        public void Bind(
            RunStateController runStateController,
            Action onRestartRequested,
            GameObject overlayPanel = null,
            Text titleText = null,
            Text subtitleText = null,
            Button resumeButton = null,
            Button restartButton = null,
            Button saveLoadButton = null,
            Button settingsButton = null,
            Button mainMenuButton = null,
            Action onSaveLoadRequested = null,
            Action onSettingsRequested = null,
            Action onMainMenuRequested = null)
        {
            UnsubscribeEvents();

            _runStateController = runStateController;
            _onRestartRequested = onRestartRequested;
            _onSaveLoadRequested = onSaveLoadRequested;
            _onSettingsRequested = onSettingsRequested;
            _onMainMenuRequested = onMainMenuRequested;

            if (overlayPanel != null) _overlayPanel = overlayPanel;
            if (_overlayPanel == null) _overlayPanel = gameObject;

            if (titleText != null) _titleText = titleText;
            if (subtitleText != null) _subtitleText = subtitleText;
            if (resumeButton != null) _resumeButton = resumeButton;
            if (restartButton != null) _restartButton = restartButton;
            if (saveLoadButton != null) _saveLoadButton = saveLoadButton;
            if (settingsButton != null) _settingsButton = settingsButton;
            if (mainMenuButton != null) _mainMenuButton = mainMenuButton;

            if (_resumeButton != null) _resumeButton.onClick.AddListener(OnResumeClicked);
            if (_restartButton != null) _restartButton.onClick.AddListener(OnRestartClicked);
            if (_saveLoadButton != null) _saveLoadButton.onClick.AddListener(OnSaveLoadClicked);
            if (_settingsButton != null) _settingsButton.onClick.AddListener(OnSettingsClicked);
            if (_mainMenuButton != null) _mainMenuButton.onClick.AddListener(OnMainMenuClicked);

            if (_runStateController != null)
            {
                _runStateController.StateChanged += OnRunStateChanged;
                ApplyState(_runStateController.CurrentState);
            }
        }

        public void OnResumeClicked()
        {
            GameAudioPresenter.Instance?.PlayUiClick();
            _runStateController?.TryResume();
        }

        public void OnRestartClicked()
        {
            GameAudioPresenter.Instance?.PlayUiClick();
            _onRestartRequested?.Invoke();
        }

        public void OnSaveLoadClicked()
        {
            GameAudioPresenter.Instance?.PlayUiClick();
            _onSaveLoadRequested?.Invoke();
        }

        public void OnSettingsClicked()
        {
            GameAudioPresenter.Instance?.PlayUiClick();
            _onSettingsRequested?.Invoke();
        }

        public void OnMainMenuClicked()
        {
            GameAudioPresenter.Instance?.PlayUiClick();
            _onMainMenuRequested?.Invoke();
        }

        private void OnRunStateChanged(RunState previous, RunState current)
        {
            ApplyState(current);
        }

        private void ApplyState(RunState state)
        {
            bool visible = state == RunState.Paused || state == RunState.GameOver || state == RunState.Victory;
            if (_overlayPanel != null)
            {
                _overlayPanel.SetActive(visible);
            }

            if (!visible)
            {
                return;
            }

            bool isPaused = state == RunState.Paused;
            if (_resumeButton != null) _resumeButton.gameObject.SetActive(isPaused);
            if (_saveLoadButton != null) _saveLoadButton.gameObject.SetActive(isPaused || state == RunState.GameOver);
            if (_settingsButton != null) _settingsButton.gameObject.SetActive(isPaused);

            if (_titleText != null)
            {
                switch (state)
                {
                    case RunState.Paused:
                        _titleText.text = "⚔  PAUSED  ⚔";
                        _titleText.color = MedievalUiTheme.BrightCoinGold;
                        break;
                    case RunState.GameOver:
                        _titleText.text = "☠  YOU FELL IN THE PIT  ☠";
                        _titleText.color = MedievalUiTheme.ArterialRed;
                        break;
                    case RunState.Victory:
                        _titleText.text = "✦  CROWN OF GOLD & GORE  ✦";
                        _titleText.color = MedievalUiTheme.BrightCoinGold;
                        break;
                }
            }

            if (_subtitleText != null)
            {
                switch (state)
                {
                    case RunState.Paused:
                        _subtitleText.text = "Catch your breath, challenger. Adjust your gear, save your spoils, or return to the slaughter.";
                        break;
                    case RunState.GameOver:
                        _subtitleText.text = "The Wheel collects its debt. Load a prior wave checkpoint or rise again from Wave 1.";
                        break;
                    case RunState.Victory:
                        _subtitleText.text = "You survived all 100 waves and broke the Usurper King's curse over Slavica!";
                        break;
                }
            }
        }

        private void UnsubscribeEvents()
        {
            if (_resumeButton != null) _resumeButton.onClick.RemoveListener(OnResumeClicked);
            if (_restartButton != null) _restartButton.onClick.RemoveListener(OnRestartClicked);
            if (_saveLoadButton != null) _saveLoadButton.onClick.RemoveListener(OnSaveLoadClicked);
            if (_settingsButton != null) _settingsButton.onClick.RemoveListener(OnSettingsClicked);
            if (_mainMenuButton != null) _mainMenuButton.onClick.RemoveListener(OnMainMenuClicked);

            if (_runStateController != null)
            {
                _runStateController.StateChanged -= OnRunStateChanged;
            }
        }
    }
}
