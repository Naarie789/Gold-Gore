using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GoldAndGore.Settings
{
    /// <summary>
    /// Serializable user preferences for audio mixing channels, controls, camera, graphics quality,
    /// and Unity Input System binding overrides.
    /// </summary>
    [Serializable]
    public sealed class GameSettingsData
    {
        public int Version = 1;

        // Audio channels [0..1]
        public float MasterVolume = 0.80f;
        public float SfxVolume = 0.85f;
        public float AmbienceVolume = 0.55f;
        public float UiVolume = 0.80f;

        // Controls & Camera
        public float MouseSensitivity = 0.15f;
        public bool InvertY;
        public float FieldOfView = 72f;
        public float CameraShakeIntensity = 1.0f;

        // Display & Quality
        public int QualityLevelIndex = -1;
        public bool FullScreen = true;

        // Input System JSON binding overrides
        public string InputBindingOverridesJson = string.Empty;

        public GameSettingsData Clone()
        {
            return new GameSettingsData
            {
                Version = Version,
                MasterVolume = MasterVolume,
                SfxVolume = SfxVolume,
                AmbienceVolume = AmbienceVolume,
                UiVolume = UiVolume,
                MouseSensitivity = MouseSensitivity,
                InvertY = InvertY,
                FieldOfView = FieldOfView,
                CameraShakeIntensity = CameraShakeIntensity,
                QualityLevelIndex = QualityLevelIndex,
                FullScreen = FullScreen,
                InputBindingOverridesJson = InputBindingOverridesJson ?? string.Empty
            };
        }

        public void ClampValues()
        {
            MasterVolume = Mathf.Clamp01(MasterVolume);
            SfxVolume = Mathf.Clamp01(SfxVolume);
            AmbienceVolume = Mathf.Clamp01(AmbienceVolume);
            UiVolume = Mathf.Clamp01(UiVolume);
            MouseSensitivity = Mathf.Clamp(MouseSensitivity, 0.03f, 0.65f);
            FieldOfView = Mathf.Clamp(FieldOfView, 55f, 105f);
            CameraShakeIntensity = Mathf.Clamp01(CameraShakeIntensity);
            InputBindingOverridesJson ??= string.Empty;
        }
    }

    /// <summary>
    /// Centralized settings repository handling JSON persistence, live change notifications,
    /// Unity Quality/Display application, and Input System rebinding override storage.
    /// </summary>
    public sealed class GameSettingsService
    {
        private static GameSettingsService _shared;

        private readonly string _settingsFilePath;
        private GameSettingsData _current;

        public static GameSettingsService Shared
        {
            get
            {
                if (_shared == null)
                {
                    _shared = new GameSettingsService();
                    _shared.Load();
                }

                return _shared;
            }
        }

        public GameSettingsData Current => _current;
        public string SettingsFilePath => _settingsFilePath;

        public event Action<GameSettingsData> SettingsChanged;

        public GameSettingsService(string customFilePath = null)
        {
            _settingsFilePath = string.IsNullOrEmpty(customFilePath)
                ? Path.Combine(Application.persistentDataPath, "gold_and_gore_settings.json")
                : customFilePath;

            _current = new GameSettingsData();
            _current.ClampValues();
        }

        public GameSettingsData Load()
        {
            try
            {
                if (File.Exists(_settingsFilePath))
                {
                    string json = File.ReadAllText(_settingsFilePath);
                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        GameSettingsData loaded = JsonUtility.FromJson<GameSettingsData>(json);
                        if (loaded != null)
                        {
                            loaded.ClampValues();
                            _current = loaded;
                            ApplySystemSettings();
                            SettingsChanged?.Invoke(_current);
                            return _current;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Gold & Gore] Failed to load settings from '{_settingsFilePath}': {ex.Message}");
            }

            _current = new GameSettingsData();
            if (QualitySettings.names != null && QualitySettings.names.Length > 0)
            {
                _current.QualityLevelIndex = QualitySettings.GetQualityLevel();
            }

            _current.ClampValues();
            SettingsChanged?.Invoke(_current);
            return _current;
        }

        public void Save()
        {
            _current.ClampValues();
            try
            {
                string dir = Path.GetDirectoryName(_settingsFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string json = JsonUtility.ToJson(_current, prettyPrint: true);
                File.WriteAllText(_settingsFilePath, json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Gold & Gore] Failed to save settings to '{_settingsFilePath}': {ex.Message}");
            }
        }

        public void ApplyAndSave(Action<GameSettingsData> mutator)
        {
            mutator?.Invoke(_current);
            _current.ClampValues();
            ApplySystemSettings();
            Save();
            SettingsChanged?.Invoke(_current);
        }

        public void ResetToDefaults(InputActionAsset inputActions = null)
        {
            _current = new GameSettingsData();
            if (QualitySettings.names != null && QualitySettings.names.Length > 0)
            {
                _current.QualityLevelIndex = Mathf.Clamp(QualitySettings.names.Length - 1, 0, QualitySettings.names.Length - 1);
            }

            _current.InputBindingOverridesJson = string.Empty;
            if (inputActions != null)
            {
                inputActions.RemoveAllBindingOverrides();
            }

            ApplySystemSettings();
            Save();
            SettingsChanged?.Invoke(_current);
        }

        public void ApplyBindingOverridesTo(InputActionAsset asset)
        {
            if (asset == null)
            {
                return;
            }

            asset.RemoveAllBindingOverrides();
            if (!string.IsNullOrWhiteSpace(_current.InputBindingOverridesJson))
            {
                try
                {
                    asset.LoadBindingOverridesFromJson(_current.InputBindingOverridesJson);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[Gold & Gore] Could not apply input binding overrides: {ex.Message}");
                }
            }
        }

        public void CaptureBindingOverridesFrom(InputActionAsset asset)
        {
            if (asset == null)
            {
                return;
            }

            ApplyAndSave(data =>
            {
                data.InputBindingOverridesJson = asset.SaveBindingOverridesAsJson();
            });
        }

        public void ApplySystemSettings()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            if (QualitySettings.names != null &&
                _current.QualityLevelIndex >= 0 &&
                _current.QualityLevelIndex < QualitySettings.names.Length &&
                QualitySettings.GetQualityLevel() != _current.QualityLevelIndex)
            {
                QualitySettings.SetQualityLevel(_current.QualityLevelIndex, applyExpensiveChanges: true);
            }

            if (Screen.fullScreen != _current.FullScreen)
            {
                Screen.fullScreen = _current.FullScreen;
            }
        }
    }
}
