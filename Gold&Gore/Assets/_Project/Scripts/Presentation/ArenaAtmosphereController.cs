using GoldAndGore.Core;
using GoldAndGore.Waves;
using UnityEngine;

namespace GoldAndGore.Presentation
{
    /// <summary>
    /// Dynamic arena lighting and atmospheric mood controller:
    /// transitions directional sunlight, ambient lighting, fog density/tint, and a warm flickering
    /// lantern light over the Gilded Fate Table based on run state, wave progression, and Boss Blood-Moon waves.
    /// </summary>
    public sealed class ArenaAtmosphereController : MonoBehaviour
    {
        private Light _sunLight;
        private Light _tableLanternLight;
        private RunStateController _runStateController;
        private WaveManager _waveManager;

        private Color _defaultSunColor = new Color(1f, 0.92f, 0.78f, 1f);
        private float _defaultSunIntensity = 1.15f;
        private Color _targetSunColor;
        private float _targetSunIntensity;
        private Color _targetFogColor;
        private float _targetFogDensity;
        private Color _targetAmbientColor;
        private float _targetTableLightIntensity;
        private bool _isBossAtmosphere;
        private bool _isInitialized;

        public bool IsBossAtmosphere => _isBossAtmosphere;
        public Light TableLanternLight => _tableLanternLight;

        private void OnDestroy()
        {
            Unsubscribe();
        }

        private void Update()
        {
            if (!_isInitialized)
            {
                return;
            }

            TickAtmosphere(Time.unscaledDeltaTime);
        }

        public void Initialize(
            RunStateController runStateController,
            WaveManager waveManager,
            Transform gamblingTableTransform)
        {
            Unsubscribe();

            _runStateController = runStateController;
            _waveManager = waveManager;

            FindPrimaryDirectionalLight();
            EnsureTableLanternLight(gamblingTableTransform);

            if (_runStateController != null)
            {
                _runStateController.StateChanged += OnRunStateChanged;
            }

            if (_waveManager != null)
            {
                _waveManager.WaveStarted += OnWaveStarted;
            }

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;

            RefreshTargetMood();
            ApplyImmediate();
            _isInitialized = true;
        }

        public void TickAtmosphere(float deltaTime)
        {
            float blend = deltaTime > 0f ? Mathf.Clamp01(deltaTime * 2.2f) : 1f;

            if (_sunLight != null)
            {
                _sunLight.color = Color.Lerp(_sunLight.color, _targetSunColor, blend);
                _sunLight.intensity = Mathf.Lerp(_sunLight.intensity, _targetSunIntensity, blend);
            }

            RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, _targetFogColor, blend);
            RenderSettings.fogDensity = Mathf.Lerp(RenderSettings.fogDensity, _targetFogDensity, blend);
            RenderSettings.ambientLight = Color.Lerp(RenderSettings.ambientLight, _targetAmbientColor, blend);

            if (_tableLanternLight != null)
            {
                float flicker = 1f + (Mathf.Sin(Time.unscaledTime * 7.5f) * 0.08f) + (Mathf.Sin(Time.unscaledTime * 19.3f) * 0.04f);
                _tableLanternLight.intensity = Mathf.Lerp(_tableLanternLight.intensity, _targetTableLightIntensity * flicker, blend * 2f);
            }
        }

        private void OnRunStateChanged(RunState previous, RunState current)
        {
            RefreshTargetMood();
        }

        private void OnWaveStarted(int waveNumber, int totalScheduled)
        {
            RefreshTargetMood();
        }

        private void RefreshTargetMood()
        {
            RunState state = _runStateController != null ? _runStateController.CurrentState : RunState.Playing;
            int wave = _waveManager != null ? Mathf.Max(1, _waveManager.CurrentWaveNumber) : 1;
            bool isBossWave = _waveManager != null && _waveManager.Config != null && _waveManager.Config.IsBossWave(wave);

            _isBossAtmosphere = state == RunState.Playing && isBossWave;

            if (state == RunState.MainMenu || state == RunState.IntroCinematic)
            {
                _targetSunColor = new Color(0.95f, 0.72f, 0.48f, 1f);
                _targetSunIntensity = _defaultSunIntensity * 0.85f;
                _targetFogColor = new Color(0.24f, 0.17f, 0.14f, 1f);
                _targetFogDensity = 0.011f;
                _targetAmbientColor = new Color(0.32f, 0.25f, 0.22f, 1f);
                _targetTableLightIntensity = 4.2f;
                GameAudioPresenter.Instance?.SetAmbienceIntensity(0.75f);
                return;
            }

            if (state == RunState.Intermission)
            {
                // Golden gilded casino warmth around the table
                _targetSunColor = new Color(0.98f, 0.84f, 0.56f, 1f);
                _targetSunIntensity = _defaultSunIntensity * 0.72f;
                _targetFogColor = new Color(0.20f, 0.15f, 0.10f, 1f);
                _targetFogDensity = 0.010f;
                _targetAmbientColor = new Color(0.35f, 0.28f, 0.19f, 1f);
                _targetTableLightIntensity = 5.8f;
                GameAudioPresenter.Instance?.SetAmbienceIntensity(0.60f);
                return;
            }

            if (_isBossAtmosphere)
            {
                // Crimson Blood-Moon Boss Wave
                _targetSunColor = new Color(0.92f, 0.24f, 0.18f, 1f);
                _targetSunIntensity = _defaultSunIntensity * 0.78f;
                _targetFogColor = new Color(0.26f, 0.05f, 0.05f, 1f);
                _targetFogDensity = 0.017f;
                _targetAmbientColor = new Color(0.32f, 0.11f, 0.11f, 1f);
                _targetTableLightIntensity = 2.4f;
                GameAudioPresenter.Instance?.SetAmbienceIntensity(1.35f);
                return;
            }

            // Standard wave lighting shifts progressively deeper into dusk as wave climbs toward 100
            float t = Mathf.Clamp01((wave - 1) / 99f);
            _targetSunColor = Color.Lerp(_defaultSunColor, new Color(0.92f, 0.50f, 0.36f, 1f), t);
            _targetSunIntensity = Mathf.Lerp(_defaultSunIntensity, _defaultSunIntensity * 0.80f, t);
            _targetFogColor = Color.Lerp(new Color(0.42f, 0.40f, 0.36f, 1f), new Color(0.22f, 0.10f, 0.10f, 1f), t);
            _targetFogDensity = Mathf.Lerp(0.0055f, 0.013f, t);
            _targetAmbientColor = Color.Lerp(new Color(0.38f, 0.36f, 0.33f, 1f), new Color(0.28f, 0.17f, 0.15f, 1f), t);
            _targetTableLightIntensity = 2.2f;
            GameAudioPresenter.Instance?.SetAmbienceIntensity(1.0f);
        }

        private void ApplyImmediate()
        {
            if (_sunLight != null)
            {
                _sunLight.color = _targetSunColor;
                _sunLight.intensity = _targetSunIntensity;
            }

            RenderSettings.fogColor = _targetFogColor;
            RenderSettings.fogDensity = _targetFogDensity;
            RenderSettings.ambientLight = _targetAmbientColor;

            if (_tableLanternLight != null)
            {
                _tableLanternLight.intensity = _targetTableLightIntensity;
            }
        }

        private void FindPrimaryDirectionalLight()
        {
            Light[] lights = FindObjectsByType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].type == LightType.Directional)
                {
                    _sunLight = lights[i];
                    _defaultSunColor = _sunLight.color;
                    _defaultSunIntensity = Mathf.Max(0.4f, _sunLight.intensity);
                    return;
                }
            }
        }

        private void EnsureTableLanternLight(Transform tableTransform)
        {
            if (tableTransform == null)
            {
                return;
            }

            Transform existing = tableTransform.Find("GildedTableLanternLight");
            if (existing != null)
            {
                _tableLanternLight = existing.GetComponent<Light>();
                return;
            }

            var lightGo = new GameObject("GildedTableLanternLight");
            lightGo.transform.SetParent(tableTransform, worldPositionStays: false);
            lightGo.transform.localPosition = new Vector3(0f, 2.8f, 0f);

            _tableLanternLight = lightGo.AddComponent<Light>();
            _tableLanternLight.type = LightType.Point;
            _tableLanternLight.color = new Color(1f, 0.78f, 0.32f, 1f);
            _tableLanternLight.range = 14f;
            _tableLanternLight.intensity = 3.2f;
            _tableLanternLight.shadows = LightShadows.None;
        }

        private void Unsubscribe()
        {
            if (_runStateController != null)
            {
                _runStateController.StateChanged -= OnRunStateChanged;
            }

            if (_waveManager != null)
            {
                _waveManager.WaveStarted -= OnWaveStarted;
            }
        }
    }
}
