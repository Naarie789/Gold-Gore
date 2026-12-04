using System;
using System.Collections.Generic;
using GoldAndGore.Presentation;
using GoldAndGore.Settings;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GoldAndGore.UI
{
    /// <summary>
    /// Full medieval Settings &amp; Controls panel:
    /// - Audio Mixing Sliders (Master, Combat SFX, Ambience, UI/Roulette)
    /// - Camera &amp; Display (Mouse Sensitivity, Field of View, Camera Shake, Invert Y, Quality, Fullscreen)
    /// - Interactive Key Rebinding powered by Unity Input System (<c>PerformInteractiveRebinding</c>)
    /// </summary>
    public sealed class SettingsMenuView : MonoBehaviour
    {
        private sealed class RebindRow
        {
            public string ActionName;
            public string FallbackDisplay;
            public Button Button;
            public Text KeyLabel;
        }

        private GameObject _rootPanel;
        private Slider _masterSlider;
        private Text _masterValueText;
        private Slider _sfxSlider;
        private Text _sfxValueText;
        private Slider _ambienceSlider;
        private Text _ambienceValueText;
        private Slider _uiSlider;
        private Text _uiValueText;

        private Slider _sensitivitySlider;
        private Text _sensitivityValueText;
        private Slider _fovSlider;
        private Text _fovValueText;
        private Slider _shakeSlider;
        private Text _shakeValueText;

        private Button _invertYButton;
        private Text _invertYLabel;
        private Button _fullscreenButton;
        private Text _fullscreenLabel;
        private Button _qualityButton;
        private Text _qualityLabel;

        private Text _rebindStatusText;
        private Button _resetDefaultsButton;
        private Button _closeButton;

        private readonly List<RebindRow> _rebindRows = new List<RebindRow>(8);
        private InputActionRebindingExtensions.RebindingOperation _activeRebindOp;
        private int _lastRebindCancelFrame = -10;

        private GameSettingsService _settingsService;
        private InputActionAsset _inputActionsAsset;
        private Action _onClosed;
        private Action _onBindingsChanged;
        private bool _suppressSliderCallbacks;

        public bool IsVisible => _rootPanel != null && _rootPanel.activeSelf;
        public bool IsOpen => IsVisible;
        public bool IsRebinding => _activeRebindOp != null || Time.frameCount <= _lastRebindCancelFrame + 1;

        private void OnDestroy()
        {
            CancelActiveRebind();
        }

        public static SettingsMenuView BuildRuntimeView(Transform canvasParent)
        {
            GameObject backdrop = MedievalUiTheme.CreatePlainPanel(
                "SettingsMenuBackdrop",
                canvasParent,
                new Color(0.03f, 0.01f, 0.01f, 0.80f),
                Vector2.zero,
                Vector2.one);

            var view = backdrop.AddComponent<SettingsMenuView>();
            view._rootPanel = backdrop;

            GameObject card = MedievalUiTheme.CreateGildedPanel(
                "SettingsCard",
                backdrop.transform,
                new Vector2(0.10f, 0.08f),
                new Vector2(0.90f, 0.92f));

            MedievalUiTheme.CreateStyledText(
                "SettingsTitle",
                card.transform,
                "✦  SETTINGS & CONTROLS  ✦",
                32,
                TextAnchor.MiddleCenter,
                MedievalUiTheme.BrightCoinGold,
                new Vector2(0.05f, 0.89f),
                new Vector2(0.95f, 0.97f),
                addOutline: true);

            // LEFT COLUMN: AUDIO & VIDEO
            GameObject leftCol = MedievalUiTheme.CreateIronPanel(
                "AudioVideoColumn",
                card.transform,
                new Vector2(0.04f, 0.14f),
                new Vector2(0.49f, 0.87f));

            MedievalUiTheme.CreateStyledText("AudioHeader", leftCol.transform, "AUDIO MIXING", 21, TextAnchor.MiddleCenter, MedievalUiTheme.AntiqueGold, new Vector2(0.05f, 0.89f), new Vector2(0.95f, 0.97f), addOutline: true);

            view.BuildSliderRow(leftCol.transform, "Master Volume", 0.79f, 0f, 1f, 0.80f, out view._masterSlider, out view._masterValueText);
            view.BuildSliderRow(leftCol.transform, "Combat SFX", 0.69f, 0f, 1f, 0.85f, out view._sfxSlider, out view._sfxValueText);
            view.BuildSliderRow(leftCol.transform, "Arena Ambience", 0.59f, 0f, 1f, 0.55f, out view._ambienceSlider, out view._ambienceValueText);
            view.BuildSliderRow(leftCol.transform, "UI & Roulette", 0.49f, 0f, 1f, 0.80f, out view._uiSlider, out view._uiValueText);

            MedievalUiTheme.CreateStyledText("DisplayHeader", leftCol.transform, "CAMERA & VIDEO", 21, TextAnchor.MiddleCenter, MedievalUiTheme.AntiqueGold, new Vector2(0.05f, 0.39f), new Vector2(0.95f, 0.46f), addOutline: true);

            view.BuildSliderRow(leftCol.transform, "Field of View", 0.30f, 55f, 105f, 72f, out view._fovSlider, out view._fovValueText);
            view.BuildSliderRow(leftCol.transform, "Camera Shake", 0.20f, 0f, 1f, 1.0f, out view._shakeSlider, out view._shakeValueText);

            view._qualityButton = MedievalUiTheme.CreateMedievalButton("QualityCycleBtn", leftCol.transform, "QUALITY: HIGH", new Color(0.32f, 0.26f, 0.20f, 1f), new Vector2(0.06f, 0.05f), new Vector2(0.49f, 0.16f), 16);
            view._qualityLabel = view._qualityButton.GetComponentInChildren<Text>();

            view._fullscreenButton = MedievalUiTheme.CreateMedievalButton("FullscreenToggleBtn", leftCol.transform, "FULLSCREEN: ON", new Color(0.32f, 0.26f, 0.20f, 1f), new Vector2(0.51f, 0.05f), new Vector2(0.94f, 0.16f), 16);
            view._fullscreenLabel = view._fullscreenButton.GetComponentInChildren<Text>();

            // RIGHT COLUMN: MOUSE & KEY REBINDING
            GameObject rightCol = MedievalUiTheme.CreateIronPanel(
                "ControlsColumn",
                card.transform,
                new Vector2(0.51f, 0.14f),
                new Vector2(0.96f, 0.87f));

            MedievalUiTheme.CreateStyledText("ControlsHeader", rightCol.transform, "CONTROLS & KEYBINDINGS", 21, TextAnchor.MiddleCenter, MedievalUiTheme.AntiqueGold, new Vector2(0.05f, 0.89f), new Vector2(0.95f, 0.97f), addOutline: true);

            view.BuildSliderRow(rightCol.transform, "Mouse Sensitivity", 0.79f, 0.04f, 0.55f, 0.15f, out view._sensitivitySlider, out view._sensitivityValueText);

            view._invertYButton = MedievalUiTheme.CreateMedievalButton("InvertYToggleBtn", rightCol.transform, "INVERT Y-AXIS: OFF", new Color(0.32f, 0.26f, 0.20f, 1f), new Vector2(0.06f, 0.67f), new Vector2(0.94f, 0.76f), 17);
            view._invertYLabel = view._invertYButton.GetComponentInChildren<Text>();

            view._rebindStatusText = MedievalUiTheme.CreateStyledText(
                "RebindStatusText",
                rightCol.transform,
                "Click any action below to rebind (ESC to cancel):",
                15,
                TextAnchor.MiddleCenter,
                MedievalUiTheme.WarmBone,
                new Vector2(0.05f, 0.59f),
                new Vector2(0.95f, 0.66f));

            string[,] actions =
            {
                { "Attack", "Slash Attack", "LMB" },
                { "Parry", "Timed Parry", "RMB" },
                { "Dash", "Burst Dash", "Q" },
                { "Sprint", "Sprint", "Left Shift" },
                { "Jump", "Jump", "Space" },
                { "Interact", "Interact", "E" }
            };

            float rowTop = 0.51f;
            float rowStep = 0.082f;
            for (int i = 0; i < actions.GetLength(0); i++)
            {
                string actionName = actions[i, 0];
                string displayLabel = actions[i, 1];
                string fallback = actions[i, 2];
                float yMin = rowTop - (i * rowStep);
                float yMax = yMin + 0.072f;

                MedievalUiTheme.CreateStyledText(
                    $"Label_{actionName}",
                    rightCol.transform,
                    displayLabel,
                    17,
                    TextAnchor.MiddleLeft,
                    MedievalUiTheme.ParchmentCream,
                    new Vector2(0.07f, yMin),
                    new Vector2(0.54f, yMax));

                Button keyBtn = MedievalUiTheme.CreateMedievalButton(
                    $"Rebind_{actionName}",
                    rightCol.transform,
                    fallback,
                    new Color(0.46f, 0.34f, 0.16f, 1f),
                    new Vector2(0.56f, yMin),
                    new Vector2(0.94f, yMax),
                    16,
                    MedievalUiTheme.BrightCoinGold);

                view._rebindRows.Add(new RebindRow
                {
                    ActionName = actionName,
                    FallbackDisplay = fallback,
                    Button = keyBtn,
                    KeyLabel = keyBtn.GetComponentInChildren<Text>()
                });
            }

            // BOTTOM BAR
            view._resetDefaultsButton = MedievalUiTheme.CreateMedievalButton("ResetDefaultsBtn", card.transform, "RESET DEFAULTS", new Color(0.54f, 0.18f, 0.14f, 1f), new Vector2(0.06f, 0.035f), new Vector2(0.34f, 0.115f), 18);
            view._closeButton = MedievalUiTheme.CreateMedievalButton("CloseSettingsBtn", card.transform, "SAVE & BACK", new Color(0.68f, 0.50f, 0.16f, 1f), new Vector2(0.66f, 0.035f), new Vector2(0.94f, 0.115f), 20);

            backdrop.SetActive(false);
            return view;
        }

        public void BuildAndBind(
            Transform canvasParent,
            GameSettingsService settingsService,
            InputActionAsset inputActionsAsset,
            Action onClosed = null,
            Action onBindingsChanged = null)
        {
            if (_rootPanel == null)
            {
                BuildUiHierarchyInto(canvasParent);
            }

            Bind(settingsService, inputActionsAsset, onClosed, onBindingsChanged);
        }

        private void BuildUiHierarchyInto(Transform canvasParent)
        {
            SettingsMenuView built = BuildRuntimeView(canvasParent);
            // Move constructed UI root under canvasParent and transfer references to this component
            _rootPanel = built._rootPanel;
            _masterSlider = built._masterSlider;
            _masterValueText = built._masterValueText;
            _sfxSlider = built._sfxSlider;
            _sfxValueText = built._sfxValueText;
            _ambienceSlider = built._ambienceSlider;
            _ambienceValueText = built._ambienceValueText;
            _uiSlider = built._uiSlider;
            _uiValueText = built._uiValueText;
            _sensitivitySlider = built._sensitivitySlider;
            _sensitivityValueText = built._sensitivityValueText;
            _fovSlider = built._fovSlider;
            _fovValueText = built._fovValueText;
            _shakeSlider = built._shakeSlider;
            _shakeValueText = built._shakeValueText;
            _invertYButton = built._invertYButton;
            _invertYLabel = built._invertYLabel;
            _fullscreenButton = built._fullscreenButton;
            _fullscreenLabel = built._fullscreenLabel;
            _qualityButton = built._qualityButton;
            _qualityLabel = built._qualityLabel;
            _rebindStatusText = built._rebindStatusText;
            _resetDefaultsButton = built._resetDefaultsButton;
            _closeButton = built._closeButton;
            _rebindRows.Clear();
            _rebindRows.AddRange(built._rebindRows);

            if (Application.isPlaying)
            {
                Destroy(built);
            }
            else
            {
                DestroyImmediate(built);
            }
        }

        public void Bind(
            GameSettingsService settingsService,
            InputActionAsset inputActionsAsset,
            Action onClosed = null,
            Action onBindingsChanged = null)
        {
            _settingsService = settingsService ?? GameSettingsService.Shared;
            _inputActionsAsset = inputActionsAsset;
            _onClosed = onClosed;
            _onBindingsChanged = onBindingsChanged;

            WireSlidersAndButtons();
            RefreshUiFromSettings();
        }

        public void Open(Action onClosed = null, Action onBindingsChanged = null)
        {
            if (onClosed != null) _onClosed = onClosed;
            if (onBindingsChanged != null) _onBindingsChanged = onBindingsChanged;

            RefreshUiFromSettings();
            if (_rootPanel != null)
            {
                _rootPanel.SetActive(true);
            }
        }

        public void Close()
        {
            CancelActiveRebind();
            if (_rootPanel != null)
            {
                _rootPanel.SetActive(false);
            }

            _onClosed?.Invoke();
        }

        private void BuildSliderRow(Transform parent, string title, float yMin, float minVal, float maxVal, float defaultVal, out Slider slider, out Text valueText)
        {
            float yMax = yMin + 0.085f;
            MedievalUiTheme.CreateStyledText($"Lbl_{title}", parent, title, 16, TextAnchor.MiddleLeft, MedievalUiTheme.ParchmentCream, new Vector2(0.06f, yMin), new Vector2(0.42f, yMax));
            slider = MedievalUiTheme.CreateMedievalSlider($"Sld_{title}", parent, new Vector2(0.43f, yMin + 0.015f), new Vector2(0.81f, yMax - 0.015f), minVal, maxVal, defaultVal);
            valueText = MedievalUiTheme.CreateStyledText($"Val_{title}", parent, string.Empty, 16, TextAnchor.MiddleRight, MedievalUiTheme.BrightCoinGold, new Vector2(0.82f, yMin), new Vector2(0.95f, yMax));
        }

        private void WireSlidersAndButtons()
        {
            _masterSlider?.onValueChanged.RemoveAllListeners();
            _masterSlider?.onValueChanged.AddListener(v => { if (!_suppressSliderCallbacks) UpdateSetting(d => d.MasterVolume = v); });

            _sfxSlider?.onValueChanged.RemoveAllListeners();
            _sfxSlider?.onValueChanged.AddListener(v => { if (!_suppressSliderCallbacks) UpdateSetting(d => d.SfxVolume = v); });

            _ambienceSlider?.onValueChanged.RemoveAllListeners();
            _ambienceSlider?.onValueChanged.AddListener(v => { if (!_suppressSliderCallbacks) UpdateSetting(d => d.AmbienceVolume = v); });

            _uiSlider?.onValueChanged.RemoveAllListeners();
            _uiSlider?.onValueChanged.AddListener(v => { if (!_suppressSliderCallbacks) UpdateSetting(d => d.UiVolume = v); });

            _sensitivitySlider?.onValueChanged.RemoveAllListeners();
            _sensitivitySlider?.onValueChanged.AddListener(v => { if (!_suppressSliderCallbacks) UpdateSetting(d => d.MouseSensitivity = v); });

            _fovSlider?.onValueChanged.RemoveAllListeners();
            _fovSlider?.onValueChanged.AddListener(v => { if (!_suppressSliderCallbacks) UpdateSetting(d => d.FieldOfView = v); });

            _shakeSlider?.onValueChanged.RemoveAllListeners();
            _shakeSlider?.onValueChanged.AddListener(v => { if (!_suppressSliderCallbacks) UpdateSetting(d => d.CameraShakeIntensity = v); });

            _invertYButton?.onClick.RemoveAllListeners();
            _invertYButton?.onClick.AddListener(() =>
            {
                GameAudioPresenter.Instance?.PlayUiClick();
                UpdateSetting(d => d.InvertY = !d.InvertY);
            });

            _fullscreenButton?.onClick.RemoveAllListeners();
            _fullscreenButton?.onClick.AddListener(() =>
            {
                GameAudioPresenter.Instance?.PlayUiClick();
                UpdateSetting(d => d.FullScreen = !d.FullScreen);
            });

            _qualityButton?.onClick.RemoveAllListeners();
            _qualityButton?.onClick.AddListener(() =>
            {
                GameAudioPresenter.Instance?.PlayUiClick();
                int count = QualitySettings.names != null ? QualitySettings.names.Length : 0;
                if (count > 0)
                {
                    UpdateSetting(d =>
                    {
                        int cur = d.QualityLevelIndex < 0 ? QualitySettings.GetQualityLevel() : d.QualityLevelIndex;
                        d.QualityLevelIndex = (cur + 1) % count;
                    });
                }
            });

            for (int i = 0; i < _rebindRows.Count; i++)
            {
                RebindRow row = _rebindRows[i];
                row.Button.onClick.RemoveAllListeners();
                row.Button.onClick.AddListener(() => StartInteractiveRebind(row));
            }

            _resetDefaultsButton?.onClick.RemoveAllListeners();
            _resetDefaultsButton?.onClick.AddListener(() =>
            {
                CancelActiveRebind();
                GameAudioPresenter.Instance?.PlayUiClick();
                _settingsService.ResetToDefaults(_inputActionsAsset);
                RefreshUiFromSettings();
                _onBindingsChanged?.Invoke();
            });

            _closeButton?.onClick.RemoveAllListeners();
            _closeButton?.onClick.AddListener(() =>
            {
                GameAudioPresenter.Instance?.PlayUiClick();
                Close();
            });
        }

        private void UpdateSetting(Action<GameSettingsData> mutator)
        {
            if (_settingsService == null) return;
            _settingsService.ApplyAndSave(mutator);
            RefreshUiFromSettings();
        }

        private void RefreshUiFromSettings()
        {
            if (_settingsService == null) return;
            GameSettingsData d = _settingsService.Current;

            _suppressSliderCallbacks = true;
            if (_masterSlider != null) _masterSlider.value = d.MasterVolume;
            if (_sfxSlider != null) _sfxSlider.value = d.SfxVolume;
            if (_ambienceSlider != null) _ambienceSlider.value = d.AmbienceVolume;
            if (_uiSlider != null) _uiSlider.value = d.UiVolume;
            if (_sensitivitySlider != null) _sensitivitySlider.value = d.MouseSensitivity;
            if (_fovSlider != null) _fovSlider.value = d.FieldOfView;
            if (_shakeSlider != null) _shakeSlider.value = d.CameraShakeIntensity;
            _suppressSliderCallbacks = false;

            if (_masterValueText != null) _masterValueText.text = $"{Mathf.RoundToInt(d.MasterVolume * 100f)}%";
            if (_sfxValueText != null) _sfxValueText.text = $"{Mathf.RoundToInt(d.SfxVolume * 100f)}%";
            if (_ambienceValueText != null) _ambienceValueText.text = $"{Mathf.RoundToInt(d.AmbienceVolume * 100f)}%";
            if (_uiValueText != null) _uiValueText.text = $"{Mathf.RoundToInt(d.UiVolume * 100f)}%";
            if (_sensitivityValueText != null) _sensitivityValueText.text = $"{d.MouseSensitivity:F2}";
            if (_fovValueText != null) _fovValueText.text = $"{Mathf.RoundToInt(d.FieldOfView)}°";
            if (_shakeValueText != null) _shakeValueText.text = $"{Mathf.RoundToInt(d.CameraShakeIntensity * 100f)}%";

            if (_invertYLabel != null) _invertYLabel.text = d.InvertY ? "INVERT Y-AXIS: ON" : "INVERT Y-AXIS: OFF";
            if (_fullscreenLabel != null) _fullscreenLabel.text = d.FullScreen ? "FULLSCREEN: ON" : "FULLSCREEN: OFF";

            if (_qualityLabel != null)
            {
                string[] names = QualitySettings.names;
                int qIdx = d.QualityLevelIndex >= 0 && names != null && d.QualityLevelIndex < names.Length
                    ? d.QualityLevelIndex
                    : QualitySettings.GetQualityLevel();
                string qName = (names != null && qIdx >= 0 && qIdx < names.Length) ? names[qIdx].ToUpperInvariant() : "DEFAULT";
                _qualityLabel.text = $"QUALITY: {qName}";
            }

            RefreshRebindLabels();
        }

        private void RefreshRebindLabels()
        {
            InputActionMap playerMap = _inputActionsAsset != null
                ? _inputActionsAsset.FindActionMap("Player", throwIfNotFound: false)
                : null;

            for (int i = 0; i < _rebindRows.Count; i++)
            {
                RebindRow row = _rebindRows[i];
                if (row.KeyLabel == null) continue;

                InputAction action = playerMap?.FindAction(row.ActionName, throwIfNotFound: false);
                int idx = FindPrimaryKeyboardMouseBindingIndex(action);
                if (action != null && idx >= 0)
                {
                    row.KeyLabel.text = action.GetBindingDisplayString(idx);
                }
                else
                {
                    row.KeyLabel.text = row.FallbackDisplay;
                }
            }
        }

        private void StartInteractiveRebind(RebindRow row)
        {
            CancelActiveRebind();
            GameAudioPresenter.Instance?.PlayUiClick();

            InputActionMap playerMap = _inputActionsAsset != null
                ? _inputActionsAsset.FindActionMap("Player", throwIfNotFound: false)
                : null;
            InputAction action = playerMap?.FindAction(row.ActionName, throwIfNotFound: false);
            int bindingIndex = FindPrimaryKeyboardMouseBindingIndex(action);

            if (action == null || bindingIndex < 0)
            {
                if (_rebindStatusText != null)
                {
                    _rebindStatusText.text = $"Cannot rebind '{row.ActionName}' (no InputActionAsset bound).";
                }
                return;
            }

            bool wasEnabled = action.enabled;
            if (wasEnabled) action.Disable();

            if (row.KeyLabel != null) row.KeyLabel.text = "PRESS KEY...";
            if (_rebindStatusText != null) _rebindStatusText.text = $"<color=#F5D264>Listening for new '{row.ActionName}' binding... (Press ESC to cancel)</color>";

            _activeRebindOp = action.PerformInteractiveRebinding(bindingIndex)
                .WithCancelingThrough("<Keyboard>/escape")
                .OnCancel(op =>
                {
                    op.Dispose();
                    _activeRebindOp = null;
                    _lastRebindCancelFrame = Time.frameCount;
                    if (wasEnabled) action.Enable();
                    if (_rebindStatusText != null) _rebindStatusText.text = "Rebinding cancelled.";
                    RefreshRebindLabels();
                })
                .OnComplete(op =>
                {
                    op.Dispose();
                    _activeRebindOp = null;
                    if (wasEnabled) action.Enable();
                    _settingsService.CaptureBindingOverridesFrom(_inputActionsAsset);
                    if (_rebindStatusText != null) _rebindStatusText.text = $"<color=#7AD45C>Bound '{row.ActionName}' to {action.GetBindingDisplayString(bindingIndex)}!</color>";
                    RefreshRebindLabels();
                    _onBindingsChanged?.Invoke();
                })
                .Start();
        }

        private void CancelActiveRebind()
        {
            if (_activeRebindOp != null)
            {
                _activeRebindOp.Cancel();
                _activeRebindOp = null;
            }
        }

        private static int FindPrimaryKeyboardMouseBindingIndex(InputAction action)
        {
            if (action == null) return -1;
            for (int i = 0; i < action.bindings.Count; i++)
            {
                InputBinding b = action.bindings[i];
                if (b.isComposite || b.isPartOfComposite) continue;
                if (string.IsNullOrEmpty(b.groups) || b.groups.Contains("Keyboard"))
                {
                    return i;
                }
            }

            return action.bindings.Count > 0 ? 0 : -1;
        }
    }
}
