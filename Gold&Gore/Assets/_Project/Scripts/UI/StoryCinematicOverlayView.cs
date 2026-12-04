using System;
using GoldAndGore.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GoldAndGore.UI
{
    /// <summary>
    /// Cinema letterbox overlay driven by <see cref="CinematicCameraController"/> during the 3-chapter
    /// opening story fly-in over Slavica, with instant skip via Space, Enter, Click, or the Skip button.
    /// </summary>
    public sealed class StoryCinematicOverlayView : MonoBehaviour
    {
        private GameObject _rootPanel;
        private Text _chapterTitleText;
        private Text _bodyCaptionText;
        private Image _progressFillImage;
        private Button _skipButton;
        private Action _onSkipRequested;

        public bool IsVisible => _rootPanel != null && _rootPanel.activeSelf;

        private void OnDestroy()
        {
            if (_skipButton != null)
            {
                _skipButton.onClick.RemoveListener(OnSkipClicked);
            }
        }

        private void Update()
        {
            if (!IsVisible)
            {
                return;
            }

            if (Keyboard.current != null &&
                (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame))
            {
                OnSkipClicked();
            }
        }

        public void Bind(
            GameObject rootPanel,
            Text chapterTitleText,
            Text bodyCaptionText,
            Image progressFillImage,
            Button skipButton,
            Action onSkipRequested)
        {
            if (_skipButton != null)
            {
                _skipButton.onClick.RemoveListener(OnSkipClicked);
            }

            _rootPanel = rootPanel != null ? rootPanel : gameObject;
            _chapterTitleText = chapterTitleText;
            _bodyCaptionText = bodyCaptionText;
            _progressFillImage = progressFillImage;
            _skipButton = skipButton;
            _onSkipRequested = onSkipRequested;

            if (_skipButton != null)
            {
                _skipButton.onClick.AddListener(OnSkipClicked);
            }

            SetVisible(false);
        }

        public void SetVisible(bool visible)
        {
            if (_rootPanel != null)
            {
                _rootPanel.SetActive(visible);
            }
        }

        public void ApplyCaptionFrame(StoryCaptionFrame frame)
        {
            if (_chapterTitleText != null)
            {
                _chapterTitleText.text = frame.ChapterHeading ?? string.Empty;
            }

            if (_bodyCaptionText != null)
            {
                _bodyCaptionText.text = frame.BodyText ?? string.Empty;
            }

            if (_progressFillImage != null)
            {
                RectTransform rt = _progressFillImage.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = new Vector2(Mathf.Clamp01(frame.NormalizedProgress), 1f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }
        }

        private void OnSkipClicked()
        {
            GameAudioPresenter.Instance?.PlayUiClick();
            _onSkipRequested?.Invoke();
        }
    }
}
