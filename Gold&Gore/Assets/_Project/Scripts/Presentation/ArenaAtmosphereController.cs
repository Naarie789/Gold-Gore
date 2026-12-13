using GoldAndGore.Core;
using GoldAndGore.Waves;
using UnityEngine;
using UnityEngine.Rendering;

namespace GoldAndGore.Presentation
{
    /// <summary>
    /// Dynamic arena lighting and atmospheric mood controller:
    /// - Preserves the classic Slavic mountain Linear fog (<c>FogMode.Linear</c>, luminous sky-blue haze)
    ///   while subtly tinting for Intermission and Blood-Moon Boss waves.
    /// - Prevents pitch-black shadows when blocked from the sun by switching to bright Trilight ambient lighting,
    ///   capping directional sun <c>shadowStrength</c>, adding a shadowless bounce-fill directional light opposite
    ///   the sun, and attaching a soft shadowless proximity fill light to the player.
    /// - Drives the warm flickering lantern over the Gilded Fate Table.
    /// </summary>
    public sealed class ArenaAtmosphereController : MonoBehaviour
    {
        public static readonly Color DefaultSlavicaFogColor = new Color(0.647f, 0.931f, 1.000f, 1f);
        public const float DefaultSlavicaFogStart = -23.8f;
        public const float DefaultSlavicaFogEnd = 140.4f;
        public const float MaxReadableSunShadowStrength = 0.52f;

        private Light _sunLight;
        private Light _shadowFillLight;
        private Light _playerVisibilityLight;
        private Light _tableLanternLight;
        private RunStateController _runStateController;
        private WaveManager _waveManager;

        private Color _defaultSunColor = new Color(1f, 0.94f, 0.84f, 1f);
        private float _defaultSunIntensity = 1.2f;
        private Color _sceneBaseFogColor = DefaultSlavicaFogColor;
        private float _sceneBaseFogStart = DefaultSlavicaFogStart;
        private float _sceneBaseFogEnd = DefaultSlavicaFogEnd;

        private Color _targetSunColor;
        private float _targetSunIntensity;
        private Color _targetFillColor;
        private float _targetFillIntensity;
        private Color _targetFogColor;
        private float _targetFogStart;
        private float _targetFogEnd;
        private Color _targetAmbientSky;
        private Color _targetAmbientEquator;
        private Color _targetAmbientGround;
        private float _targetTableLightIntensity;
        private float _weatherSunIntensityMult = 1f;
        private Color _weatherFogTint = Color.white;
        private float _weatherFogTintWeight;
        private float _weatherFogEndMult = 1f;
        private float _weatherLightningFlashBoost;
        private bool _isBossAtmosphere;
        private bool _isInitialized;

        public bool IsBossAtmosphere => _isBossAtmosphere;
        public Light SunLight => _sunLight;
        public Light ShadowFillLight => _shadowFillLight;
        public Light PlayerVisibilityLight => _playerVisibilityLight;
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
            Transform gamblingTableTransform,
            Transform playerTransform = null)
        {
            Unsubscribe();

            _runStateController = runStateController;
            _waveManager = waveManager;

            CaptureOriginalSceneFogBaseline();
            FindPrimaryDirectionalLight();
            EnsureShadowFillLight();
            EnsurePlayerVisibilityLight(playerTransform);
            EnsureTableLanternLight(gamblingTableTransform);

            if (_runStateController != null)
            {
                _runStateController.StateChanged += OnRunStateChanged;
            }

            if (_waveManager != null)
            {
                _waveManager.WaveStarted += OnWaveStarted;
            }

            // Preserve the beloved Slavic Linear distance fog and enable bright Trilight ambient fill
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientIntensity = 1.2f;

            RefreshTargetMood();
            ApplyImmediate();
            _isInitialized = true;
        }

        public void SetWeatherModifiers(
            float sunIntensityMultiplier,
            Color fogTint,
            float fogTintWeight,
            float fogEndMultiplier,
            float lightningFlashBoost)
        {
            _weatherSunIntensityMult = Mathf.Clamp(sunIntensityMultiplier, 0.55f, 1.25f);
            _weatherFogTint = fogTint;
            _weatherFogTintWeight = Mathf.Clamp01(fogTintWeight);
            _weatherFogEndMult = Mathf.Clamp(fogEndMultiplier, 0.55f, 1.2f);
            _weatherLightningFlashBoost = Mathf.Max(0f, lightningFlashBoost);
        }

        public void TickAtmosphere(float deltaTime)
        {
            float blend = deltaTime > 0f ? Mathf.Clamp01(deltaTime * 2.2f) : 1f;

            float effectiveSunIntensity = (_targetSunIntensity * _weatherSunIntensityMult) + _weatherLightningFlashBoost;
            Color effectiveSunColor = _weatherLightningFlashBoost > 0.05f
                ? Color.Lerp(_targetSunColor, new Color(0.88f, 0.94f, 1.0f, 1f), Mathf.Clamp01(_weatherLightningFlashBoost * 0.7f))
                : _targetSunColor;

            Color effectiveFogColor = Color.Lerp(_targetFogColor, _weatherFogTint, _weatherFogTintWeight);
            float effectiveFogEnd = _targetFogEnd * _weatherFogEndMult;

            if (_sunLight != null)
            {
                _sunLight.color = Color.Lerp(_sunLight.color, effectiveSunColor, _weatherLightningFlashBoost > 0.05f ? 0.85f : blend);
                _sunLight.intensity = Mathf.Lerp(_sunLight.intensity, effectiveSunIntensity, _weatherLightningFlashBoost > 0.05f ? 0.85f : blend);
                if (_sunLight.shadowStrength > MaxReadableSunShadowStrength)
                {
                    _sunLight.shadowStrength = MaxReadableSunShadowStrength;
                }
            }

            if (_shadowFillLight != null)
            {
                _shadowFillLight.color = Color.Lerp(_shadowFillLight.color, _targetFillColor, blend);
                _shadowFillLight.intensity = Mathf.Lerp(_shadowFillLight.intensity, _targetFillIntensity + (_weatherLightningFlashBoost * 0.35f), blend);
            }

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, effectiveFogColor, blend);
            RenderSettings.fogStartDistance = Mathf.Lerp(RenderSettings.fogStartDistance, _targetFogStart, blend);
            RenderSettings.fogEndDistance = Mathf.Lerp(RenderSettings.fogEndDistance, effectiveFogEnd, blend);

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(RenderSettings.ambientSkyColor, _targetAmbientSky, blend);
            RenderSettings.ambientEquatorColor = Color.Lerp(RenderSettings.ambientEquatorColor, _targetAmbientEquator, blend);
            RenderSettings.ambientGroundColor = Color.Lerp(RenderSettings.ambientGroundColor, _targetAmbientGround, blend);
            RenderSettings.ambientLight = RenderSettings.ambientEquatorColor;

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
                _targetSunColor = Color.Lerp(_defaultSunColor, new Color(1f, 0.88f, 0.72f, 1f), 0.35f);
                _targetSunIntensity = Mathf.Max(1.05f, _defaultSunIntensity);
                _targetFillColor = new Color(0.76f, 0.86f, 0.96f, 1f);
                _targetFillIntensity = 0.45f;
                _targetFogColor = Color.Lerp(_sceneBaseFogColor, new Color(0.78f, 0.84f, 0.88f, 1f), 0.20f);
                _targetFogStart = _sceneBaseFogStart;
                _targetFogEnd = _sceneBaseFogEnd;
                _targetAmbientSky = new Color(0.64f, 0.76f, 0.86f, 1f);
                _targetAmbientEquator = new Color(0.60f, 0.62f, 0.62f, 1f);
                _targetAmbientGround = new Color(0.46f, 0.45f, 0.42f, 1f);
                _targetTableLightIntensity = 4.2f;
                GameAudioPresenter.Instance?.SetAmbienceIntensity(0.75f);
                return;
            }

            if (state == RunState.Intermission)
            {
                // Sunlit gilded warmth while preserving crisp Slavic linear fog & bright shadow fill
                _targetSunColor = new Color(1f, 0.92f, 0.74f, 1f);
                _targetSunIntensity = Mathf.Max(1.0f, _defaultSunIntensity * 0.96f);
                _targetFillColor = new Color(0.84f, 0.84f, 0.80f, 1f);
                _targetFillIntensity = 0.48f;
                _targetFogColor = Color.Lerp(_sceneBaseFogColor, new Color(0.84f, 0.82f, 0.72f, 1f), 0.24f);
                _targetFogStart = _sceneBaseFogStart;
                _targetFogEnd = _sceneBaseFogEnd;
                _targetAmbientSky = new Color(0.66f, 0.74f, 0.80f, 1f);
                _targetAmbientEquator = new Color(0.64f, 0.62f, 0.56f, 1f);
                _targetAmbientGround = new Color(0.48f, 0.46f, 0.40f, 1f);
                _targetTableLightIntensity = 5.8f;
                GameAudioPresenter.Instance?.SetAmbienceIntensity(0.60f);
                return;
            }

            if (_isBossAtmosphere)
            {
                // Dramatic crimson-tinted Blood-Moon haze while keeping shadows brightly readable
                _targetSunColor = new Color(1f, 0.52f, 0.42f, 1f);
                _targetSunIntensity = Mathf.Max(1.05f, _defaultSunIntensity * 0.95f);
                _targetFillColor = new Color(0.86f, 0.62f, 0.60f, 1f);
                _targetFillIntensity = 0.48f;
                _targetFogColor = Color.Lerp(_sceneBaseFogColor, new Color(0.68f, 0.34f, 0.32f, 1f), 0.58f);
                _targetFogStart = Mathf.Max(_sceneBaseFogStart, -16f);
                _targetFogEnd = Mathf.Min(_sceneBaseFogEnd, 112f);
                _targetAmbientSky = new Color(0.68f, 0.50f, 0.50f, 1f);
                _targetAmbientEquator = new Color(0.60f, 0.46f, 0.44f, 1f);
                _targetAmbientGround = new Color(0.46f, 0.36f, 0.35f, 1f);
                _targetTableLightIntensity = 3.0f;
                GameAudioPresenter.Instance?.SetAmbienceIntensity(1.35f);
                return;
            }

            // Standard wave lighting preserves the bright Slavic mountain fog & clear shadows across all 100 waves
            float t = Mathf.Clamp01((wave - 1) / 99f);
            _targetSunColor = Color.Lerp(_defaultSunColor, new Color(1f, 0.78f, 0.62f, 1f), t * 0.55f);
            _targetSunIntensity = Mathf.Lerp(Mathf.Max(1.15f, _defaultSunIntensity), Mathf.Max(1.0f, _defaultSunIntensity * 0.92f), t);
            _targetFillColor = Color.Lerp(new Color(0.74f, 0.86f, 0.98f, 1f), new Color(0.82f, 0.76f, 0.74f, 1f), t);
            _targetFillIntensity = 0.45f;
            _targetFogColor = Color.Lerp(_sceneBaseFogColor, new Color(0.64f, 0.72f, 0.78f, 1f), t * 0.45f);
            _targetFogStart = _sceneBaseFogStart;
            _targetFogEnd = Mathf.Lerp(_sceneBaseFogEnd, Mathf.Max(95f, _sceneBaseFogEnd * 0.82f), t);
            _targetAmbientSky = Color.Lerp(new Color(0.64f, 0.78f, 0.88f, 1f), new Color(0.62f, 0.66f, 0.72f, 1f), t);
            _targetAmbientEquator = Color.Lerp(new Color(0.60f, 0.64f, 0.64f, 1f), new Color(0.58f, 0.56f, 0.54f, 1f), t);
            _targetAmbientGround = Color.Lerp(new Color(0.46f, 0.46f, 0.44f, 1f), new Color(0.44f, 0.42f, 0.40f, 1f), t);
            _targetTableLightIntensity = 2.8f;
            GameAudioPresenter.Instance?.SetAmbienceIntensity(1.0f);
        }

        private void ApplyImmediate()
        {
            if (_sunLight != null)
            {
                _sunLight.color = _targetSunColor;
                _sunLight.intensity = _targetSunIntensity;
                _sunLight.shadowStrength = Mathf.Min(_sunLight.shadowStrength, MaxReadableSunShadowStrength);
            }

            if (_shadowFillLight != null)
            {
                _shadowFillLight.color = _targetFillColor;
                _shadowFillLight.intensity = _targetFillIntensity;
            }

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = _targetFogColor;
            RenderSettings.fogStartDistance = _targetFogStart;
            RenderSettings.fogEndDistance = _targetFogEnd;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientIntensity = 1.2f;
            RenderSettings.ambientSkyColor = _targetAmbientSky;
            RenderSettings.ambientEquatorColor = _targetAmbientEquator;
            RenderSettings.ambientGroundColor = _targetAmbientGround;
            RenderSettings.ambientLight = _targetAmbientEquator;

            if (_tableLanternLight != null)
            {
                _tableLanternLight.intensity = _targetTableLightIntensity;
            }
        }

        private void CaptureOriginalSceneFogBaseline()
        {
            // Keep the scene's original Linear fog if present; otherwise apply the canonical Slavica 2022 linear mist
            if (RenderSettings.fog && RenderSettings.fogMode == FogMode.Linear && RenderSettings.fogEndDistance > 10f)
            {
                _sceneBaseFogColor = RenderSettings.fogColor;
                _sceneBaseFogStart = RenderSettings.fogStartDistance;
                _sceneBaseFogEnd = RenderSettings.fogEndDistance;
            }
            else
            {
                _sceneBaseFogColor = DefaultSlavicaFogColor;
                _sceneBaseFogStart = DefaultSlavicaFogStart;
                _sceneBaseFogEnd = DefaultSlavicaFogEnd;
            }
        }

        private void FindPrimaryDirectionalLight()
        {
            Light[] lights = FindObjectsByType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                Light candidate = lights[i];
                if (candidate != null &&
                    candidate.type == LightType.Directional &&
                    !string.Equals(candidate.gameObject.name, "Arena_ShadowFillLight", System.StringComparison.Ordinal))
                {
                    _sunLight = candidate;
                    _defaultSunColor = _sunLight.color;
                    _defaultSunIntensity = Mathf.Max(0.85f, _sunLight.intensity);
                    if (_sunLight.shadowStrength > MaxReadableSunShadowStrength)
                    {
                        _sunLight.shadowStrength = MaxReadableSunShadowStrength;
                    }
                    return;
                }
            }
        }

        private void EnsureShadowFillLight()
        {
            Transform existing = transform.Find("Arena_ShadowFillLight");
            if (existing == null)
            {
                GameObject globalExisting = GameObject.Find("Arena_ShadowFillLight");
                if (globalExisting != null)
                {
                    existing = globalExisting.transform;
                }
            }

            if (existing != null)
            {
                _shadowFillLight = existing.GetComponent<Light>();
            }

            if (_shadowFillLight == null)
            {
                var fillGo = new GameObject("Arena_ShadowFillLight");
                fillGo.transform.SetParent(transform, worldPositionStays: false);
                _shadowFillLight = fillGo.AddComponent<Light>();
            }

            _shadowFillLight.type = LightType.Directional;
            _shadowFillLight.shadows = LightShadows.None;
            _shadowFillLight.color = new Color(0.74f, 0.86f, 0.98f, 1f);
            _shadowFillLight.intensity = 0.45f;

            // Aim from the opposite hemisphere of the primary sun so shadowed backfaces stay cleanly illuminated
            if (_sunLight != null)
            {
                Vector3 sunDir = _sunLight.transform.forward;
                Vector3 oppositeHoriz = new Vector3(-sunDir.x, 0f, -sunDir.z);
                if (oppositeHoriz.sqrMagnitude < 0.01f)
                {
                    oppositeHoriz = Vector3.back;
                }

                Vector3 fillForward = (oppositeHoriz.normalized + (Vector3.down * 0.72f)).normalized;
                _shadowFillLight.transform.rotation = Quaternion.LookRotation(fillForward, Vector3.up);
            }
            else
            {
                _shadowFillLight.transform.rotation = Quaternion.Euler(42f, -135f, 0f);
            }
        }

        private void EnsurePlayerVisibilityLight(Transform playerTransform)
        {
            if (playerTransform == null)
            {
                return;
            }

            Transform existing = playerTransform.Find("Player_ShadowVisibilityFillLight");
            if (existing != null)
            {
                _playerVisibilityLight = existing.GetComponent<Light>();
            }

            if (_playerVisibilityLight == null)
            {
                var lightGo = new GameObject("Player_ShadowVisibilityFillLight");
                lightGo.transform.SetParent(playerTransform, worldPositionStays: false);
                lightGo.transform.localPosition = new Vector3(0f, 1.85f, 0.35f);
                _playerVisibilityLight = lightGo.AddComponent<Light>();
            }

            _playerVisibilityLight.type = LightType.Point;
            _playerVisibilityLight.color = new Color(1f, 0.93f, 0.82f, 1f);
            _playerVisibilityLight.range = 11.5f;
            _playerVisibilityLight.intensity = 0.95f;
            _playerVisibilityLight.shadows = LightShadows.None;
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
