using System;
using GoldAndGore.Core;
using UnityEngine;
using UnityEngine.UI;

namespace GoldAndGore.UI
{
    /// <summary>
    /// Displays Pause, Game Over, and Victory overlays and forwards Resume / Restart actions.
    /// </summary>
    public sealed class RunEndOverlayView : MonoBehaviour
    {
        [SerializeField]
        private GameObject _overlayPanel;

        [SerializeField]
        private Text _titleText;

        [SerializeField]
        private Text _subtitleText;

        [SerializeField]
        private Button _resumeButton;

        [SerializeField]
        private Button _restartButton;

        private RunStateController _runStateController;
        private Action _onRestartRequested;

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
            Button restartButton = null)
        {
            UnsubscribeEvents();

            _runStateController = runStateController;
            _onRestartRequested = onRestartRequested;

            if (overlayPanel != null) _overlayPanel = overlayPanel;
            if (_overlayPanel == null) _overlayPanel = gameObject;

            if (titleText != null) _titleText = titleText;
            if (subtitleText != null) _subtitleText = subtitleText;
            if (resumeButton != null) _resumeButton = resumeButton;
            if (restartButton != null) _restartButton = restartButton;

            if (_resumeButton != null) _resumeButton.onClick.AddListener(OnResumeClicked);
            if (_restartButton != null) _restartButton.onClick.AddListener(OnRestartClicked);

            if (_runStateController != null)
            {
                _runStateController.StateChanged += OnRunStateChanged;
                ApplyState(_runStateController.CurrentState);
            }
        }

        public void OnResumeClicked()
        {
            _runStateController?.TryResume();
        }

        public void OnRestartClicked()
        {
            _onRestartRequested?.Invoke();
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

            if (_resumeButton != null)
            {
                _resumeButton.gameObject.SetActive(state == RunState.Paused);
            }

            if (_titleText != null)
            {
                switch (state)
                {
                    case RunState.Paused:
                        _titleText.text = "PAUSED";
                        break;
                    case RunState.GameOver:
                        _titleText.text = "YOU FELL IN THE ARENA";
                        break;
                    case RunState.Victory:
                        _titleText.text = "VICTORY — 100 WAVES SURVIVED!";
                        break;
                }
            }

            if (_subtitleText != null)
            {
                switch (state)
                {
                    case RunState.Paused:
                        _subtitleText.text = "Press Resume (or Escape) to return to the fight.";
                        break;
                    case RunState.GameOver:
                        _subtitleText.text = "Gold and Gore claimed another challenger.";
                        break;
                    case RunState.Victory:
                        _subtitleText.text = "You conquered all 100 waves of Gold and Gore!";
                        break;
                }
            }
        }

        private void UnsubscribeEvents()
        {
            if (_resumeButton != null) _resumeButton.onClick.RemoveListener(OnResumeClicked);
            if (_restartButton != null) _restartButton.onClick.RemoveListener(OnRestartClicked);

            if (_runStateController != null)
            {
                _runStateController.StateChanged -= OnRunStateChanged;
            }
        }
    }
}
