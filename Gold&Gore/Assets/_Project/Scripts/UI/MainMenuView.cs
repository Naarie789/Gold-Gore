using System;
using GoldAndGore.Persistence;
using GoldAndGore.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace GoldAndGore.UI
{
    /// <summary>
    /// Stylized medieval Starting Main Menu displayed over the live 3D rotating camera vista of Slavica.
    /// Supports Continue (most recent save), New Run (with Story Intro), Load Saved Run,
    /// Settings &amp; Controls, Persistent Career Chronicle / Achievements, and Quit.
    /// </summary>
    public sealed class MainMenuView : MonoBehaviour
    {
        private GameObject _rootPanel;
        private Button _continueButton;
        private Text _continueButtonLabel;
        private Button _newRunButton;
        private Button _loadGameButton;
        private Button _settingsButton;
        private Button _quitButton;
        private Text _careerLedgerText;

        private SaveLoadService _saveService;
        private Action<int> _onContinueSlotRequested;
        private Action _onNewRunRequested;
        private Action _onOpenLoadMenuRequested;
        private Action _onOpenSettingsRequested;
        private Action _onQuitRequested;

        public bool IsMenuVisible => _rootPanel != null ? _rootPanel.activeSelf : gameObject.activeSelf;

        private void OnDestroy()
        {
            UnsubscribeButtons();
        }

        public void Bind(
            GameObject rootPanel,
            Button continueButton,
            Button newRunButton,
            Button loadGameButton,
            Button settingsButton,
            Button quitButton,
            Text careerLedgerText,
            SaveLoadService saveService,
            Action<int> onContinueSlotRequested,
            Action onNewRunRequested,
            Action onOpenLoadMenuRequested,
            Action onOpenSettingsRequested,
            Action onQuitRequested)
        {
            UnsubscribeButtons();

            _rootPanel = rootPanel != null ? rootPanel : gameObject;
            _continueButton = continueButton;
            _continueButtonLabel = continueButton != null ? continueButton.GetComponentInChildren<Text>() : null;
            _newRunButton = newRunButton;
            _loadGameButton = loadGameButton;
            _settingsButton = settingsButton;
            _quitButton = quitButton;
            _careerLedgerText = careerLedgerText;

            _saveService = saveService ?? SaveLoadService.Shared;
            _onContinueSlotRequested = onContinueSlotRequested;
            _onNewRunRequested = onNewRunRequested;
            _onOpenLoadMenuRequested = onOpenLoadMenuRequested;
            _onOpenSettingsRequested = onOpenSettingsRequested;
            _onQuitRequested = onQuitRequested;

            if (_continueButton != null) _continueButton.onClick.AddListener(OnContinueClicked);
            if (_newRunButton != null) _newRunButton.onClick.AddListener(OnNewRunClicked);
            if (_loadGameButton != null) _loadGameButton.onClick.AddListener(OnLoadMenuClicked);
            if (_settingsButton != null) _settingsButton.onClick.AddListener(OnSettingsClicked);
            if (_quitButton != null) _quitButton.onClick.AddListener(OnQuitClicked);

            RefreshMenuData();
        }

        public void SetVisible(bool visible)
        {
            if (_rootPanel != null)
            {
                _rootPanel.SetActive(visible);
            }

            if (visible)
            {
                RefreshMenuData();
            }
        }

        public void RefreshMenuData()
        {
            if (_saveService == null)
            {
                _saveService = SaveLoadService.Shared;
            }

            int latestSlot = _saveService.GetMostRecentSlotIndex();
            RunSaveData latest = null;
            bool hasSave = latestSlot >= 0 && _saveService.TryLoadRun(latestSlot, out latest);

            if (_continueButton != null)
            {
                _continueButton.interactable = hasSave;
            }

            if (_continueButtonLabel != null)
            {
                _continueButtonLabel.text = hasSave && latest != null
                    ? $"✦  CONTINUE — WAVE {latest.ClearedWaveNumber + 1} ({latest.CurrentGold}g)  ✦"
                    : "CONTINUE (NO SAVED RUN)";
            }

            if (_careerLedgerText != null)
            {
                CareerProfileData career = _saveService.LoadCareerProfile();
                int achCount = career.UnlockedAchievements != null ? career.UnlockedAchievements.Count : 0;
                _careerLedgerText.text =
                    "<color=#F2C95A><b>CHALLENGER CHRONICLE</b></color>\n" +
                    $"Best Wave Cleared: <b>{career.HighestWaveReached} / 100</b>   |   Victories: <b>{career.TotalVictories}</b>\n" +
                    $"Total Foes Slain: <b>{career.TotalKillsLifetime}</b>   |   Roulette Spins: <b>{career.TotalGamblesLifetime}</b>\n" +
                    $"Largest Purse: <b>{career.HighestGoldHeld} Gold</b>   |   Honors: <b>{achCount} / 7</b>\n" +
                    "<color=#C9B89A><i>Tip: Approach the Gilded Table or War Bell in the courtyard and press [E].</i></color>";
            }
        }

        private void OnContinueClicked()
        {
            GameAudioPresenter.Instance?.PlayUiClick();
            int latestSlot = _saveService != null ? _saveService.GetMostRecentSlotIndex() : -1;
            if (latestSlot >= 0)
            {
                _onContinueSlotRequested?.Invoke(latestSlot);
            }
        }

        private void OnNewRunClicked()
        {
            GameAudioPresenter.Instance?.PlayUiClick();
            _onNewRunRequested?.Invoke();
        }

        private void OnLoadMenuClicked()
        {
            GameAudioPresenter.Instance?.PlayUiClick();
            _onOpenLoadMenuRequested?.Invoke();
        }

        private void OnSettingsClicked()
        {
            GameAudioPresenter.Instance?.PlayUiClick();
            _onOpenSettingsRequested?.Invoke();
        }

        private void OnQuitClicked()
        {
            GameAudioPresenter.Instance?.PlayUiClick();
            _onQuitRequested?.Invoke();
        }

        private void UnsubscribeButtons()
        {
            if (_continueButton != null) _continueButton.onClick.RemoveListener(OnContinueClicked);
            if (_newRunButton != null) _newRunButton.onClick.RemoveListener(OnNewRunClicked);
            if (_loadGameButton != null) _loadGameButton.onClick.RemoveListener(OnLoadMenuClicked);
            if (_settingsButton != null) _settingsButton.onClick.RemoveListener(OnSettingsClicked);
            if (_quitButton != null) _quitButton.onClick.RemoveListener(OnQuitClicked);
        }
    }
}
