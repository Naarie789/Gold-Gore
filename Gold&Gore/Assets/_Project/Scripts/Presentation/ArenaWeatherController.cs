using System;
using GoldAndGore.Core;
using GoldAndGore.Enemies.AI;
using GoldAndGore.Waves;
using UnityEngine;

namespace GoldAndGore.Presentation
{
    public enum ArenaWeatherType
    {
        ClearMist = 0,
        Drizzle = 1,
        Rainstorm = 2,
        BossEmberStorm = 3
    }

    /// <summary>
    /// Lightweight URP dynamic weather system tailored to Slavica Free 2022:
    /// - 4 presets: <see cref="ArenaWeatherType.ClearMist"/>, <see cref="ArenaWeatherType.Drizzle"/>,
    ///   <see cref="ArenaWeatherType.Rainstorm"/> (with lightning flashes &amp; delayed thunder),
    ///   and <see cref="ArenaWeatherType.BossEmberStorm"/> on Boss Waves.
    /// - Uses player-centered local-volume procedural <see cref="ParticleSystem"/>s (capped particle budgets)
    ///   with world collider rain-collision + upward roof shelter detection so rain stays outside indoor halls.
    /// - Feeds weather tint/fog/lightning modifiers cleanly into <see cref="ArenaAtmosphereController"/>,
    ///   rain/thunder audio into <see cref="GameAudioPresenter"/>, and visibility scaling into <see cref="EnemyCombatDirector"/>.
    /// </summary>
    public sealed class ArenaWeatherController : MonoBehaviour
    {
        private const float IndoorCheckInterval = 0.25f;
        private const float WeatherVolumeHeight = 14.0f;

        private static readonly ArenaWeatherType[] StandardWaveRotation =
        {
            ArenaWeatherType.ClearMist,
            ArenaWeatherType.Drizzle,
            ArenaWeatherType.ClearMist,
            ArenaWeatherType.Rainstorm
        };

        private RunStateController _runStateController;
        private WaveManager _waveManager;
        private ArenaAtmosphereController _atmosphereController;
        private EnemyCombatDirector _combatDirector;
        private Transform _playerTransform;

        private ParticleSystem _rainParticles;
        private ParticleSystem _emberParticles;
        private Material _rainMaterial;
        private Material _emberMaterial;

        private ArenaWeatherType _currentWeather = ArenaWeatherType.ClearMist;
        private float _currentRainEmission;
        private float _targetRainEmission;
        private float _currentEmberEmission;
        private float _targetEmberEmission;
        private float _lightningFlashIntensity;
        private float _nextLightningTimer = 11f;
        private float _pendingThunderDelay = -1f;
        private float _indoorCheckTimer;
        private bool _isPlayerIndoors;
        private bool _isInitialized;

        public ArenaWeatherType CurrentWeather => _currentWeather;
        public bool IsPlayerIndoors => _isPlayerIndoors;
        public float CurrentLightningFlash => _lightningFlashIntensity;
        public float VisibilityPerceptionMultiplier => ComputeVisibilityMultiplier(_currentWeather);
        public ParticleSystem RainParticleSystem => _rainParticles;
        public ParticleSystem EmberParticleSystem => _emberParticles;

        public event Action<ArenaWeatherType> WeatherChanged;

        private void OnDestroy()
        {
            Unsubscribe();
            DestroyObjectSafe(_rainMaterial);
            DestroyObjectSafe(_emberMaterial);
        }

        private void Update()
        {
            if (!_isInitialized)
            {
                return;
            }

            TickWeather(Time.unscaledDeltaTime);
        }

        public void Initialize(
            RunStateController runStateController,
            WaveManager waveManager,
            ArenaAtmosphereController atmosphereController,
            Transform playerTransform,
            EnemyCombatDirector combatDirector = null)
        {
            Unsubscribe();

            _runStateController = runStateController;
            _waveManager = waveManager;
            _atmosphereController = atmosphereController;
            _playerTransform = playerTransform;
            _combatDirector = combatDirector;

            EnsureWeatherParticleSystems();

            if (_waveManager != null)
            {
                _waveManager.WaveStarted += OnWaveStarted;
            }

            if (_runStateController != null)
            {
                _runStateController.StateChanged += OnRunStateChanged;
            }

            _lightningFlashIntensity = 0f;
            _pendingThunderDelay = -1f;
            _nextLightningTimer = 9f;
            _indoorCheckTimer = 0f;
            _isPlayerIndoors = false;

            SetWeather(ArenaWeatherType.ClearMist, immediate: true);
            _isInitialized = true;
        }

        public void SetWeather(ArenaWeatherType weatherType, bool immediate = false)
        {
            bool changed = _currentWeather != weatherType || !_isInitialized;
            _currentWeather = weatherType;

            switch (weatherType)
            {
                case ArenaWeatherType.Drizzle:
                    _targetRainEmission = 165f;
                    _targetEmberEmission = 0f;
                    break;
                case ArenaWeatherType.Rainstorm:
                    _targetRainEmission = 460f;
                    _targetEmberEmission = 0f;
                    _nextLightningTimer = Mathf.Clamp(_nextLightningTimer, 4f, 12f);
                    break;
                case ArenaWeatherType.BossEmberStorm:
                    _targetRainEmission = 0f;
                    _targetEmberEmission = 110f;
                    break;
                default:
                    _targetRainEmission = 0f;
                    _targetEmberEmission = 0f;
                    break;
            }

            if (immediate)
            {
                _currentRainEmission = _targetRainEmission;
                _currentEmberEmission = _targetEmberEmission;
                ApplyParticleEmissionRates();
            }

            ApplyAtmosphereAndDirectorModifiers();

            if (changed)
            {
                WeatherChanged?.Invoke(_currentWeather);
            }
        }

        public void TickWeather(float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return;
            }

            // Keep local particle volume centered over the player so particle density stays high at tiny GPU cost
            if (_playerTransform != null)
            {
                Vector3 volumePos = _playerTransform.position + new Vector3(0f, WeatherVolumeHeight, 0f);
                if (_rainParticles != null) _rainParticles.transform.position = volumePos;
                if (_emberParticles != null) _emberParticles.transform.position = _playerTransform.position + new Vector3(0f, 3.2f, 0f);

                _indoorCheckTimer -= deltaTime;
                if (_indoorCheckTimer <= 0f)
                {
                    _indoorCheckTimer = IndoorCheckInterval;
                    _isPlayerIndoors = CheckPlayerUnderIndoorRoof(_playerTransform.position);
                }
            }

            float lerpStep = Mathf.Clamp01(deltaTime * 1.4f);
            _currentRainEmission = Mathf.Lerp(_currentRainEmission, _targetRainEmission, lerpStep);
            _currentEmberEmission = Mathf.Lerp(_currentEmberEmission, _targetEmberEmission, lerpStep);
            ApplyParticleEmissionRates();

            // Rainstorm distant lightning & delayed thunder rumble
            if (_currentWeather == ArenaWeatherType.Rainstorm && Application.isPlaying)
            {
                _nextLightningTimer -= deltaTime;
                if (_nextLightningTimer <= 0f)
                {
                    _lightningFlashIntensity = 1.0f;
                    _pendingThunderDelay = UnityEngine.Random.Range(0.45f, 1.35f);
                    _nextLightningTimer = UnityEngine.Random.Range(10f, 20f);
                }
            }

            if (_lightningFlashIntensity > 0f)
            {
                _lightningFlashIntensity = Mathf.Max(0f, _lightningFlashIntensity - (deltaTime * 3.8f));
            }

            if (_pendingThunderDelay >= 0f)
            {
                _pendingThunderDelay -= deltaTime;
                if (_pendingThunderDelay <= 0f)
                {
                    _pendingThunderDelay = -1f;
                    GameAudioPresenter.Instance?.PlayThunderRumble(_isPlayerIndoors ? 0.55f : 1.0f);
                }
            }

            float normalizedRain = Mathf.Clamp01(_currentRainEmission / 460f);
            float indoorMuffle = _isPlayerIndoors ? 0.40f : 1.0f;
            GameAudioPresenter.Instance?.SetWeatherRainIntensity(normalizedRain * indoorMuffle);

            ApplyAtmosphereAndDirectorModifiers();
        }

        /// <summary>
        /// Deterministically selects the weather preset for <paramref name="waveNumber"/>
        /// (changing smoothly every 2 waves; Boss Waves always summon a dramatic Boss Ember Storm).
        /// </summary>
        public static ArenaWeatherType SelectWeatherForWave(int waveNumber, bool isBossWave)
        {
            if (isBossWave)
            {
                return ArenaWeatherType.BossEmberStorm;
            }

            int blockIndex = Mathf.Max(0, (waveNumber - 1) / 2);
            return StandardWaveRotation[blockIndex % StandardWaveRotation.Length];
        }

        public static float ComputeVisibilityMultiplier(ArenaWeatherType weather)
        {
            switch (weather)
            {
                case ArenaWeatherType.Drizzle:
                    return 0.92f;
                case ArenaWeatherType.Rainstorm:
                    return 0.80f;
                case ArenaWeatherType.BossEmberStorm:
                    return 0.88f;
                default:
                    return 1.0f;
            }
        }

        private void ApplyAtmosphereAndDirectorModifiers()
        {
            if (_combatDirector != null)
            {
                _combatDirector.WeatherVisibilityMultiplier = VisibilityPerceptionMultiplier;
            }

            if (_atmosphereController == null)
            {
                return;
            }

            switch (_currentWeather)
            {
                case ArenaWeatherType.Drizzle:
                    _atmosphereController.SetWeatherModifiers(
                        sunIntensityMultiplier: 0.90f,
                        fogTint: new Color(0.56f, 0.72f, 0.82f, 1f),
                        fogTintWeight: 0.35f,
                        fogEndMultiplier: 0.86f,
                        lightningFlashBoost: 0f);
                    break;

                case ArenaWeatherType.Rainstorm:
                    _atmosphereController.SetWeatherModifiers(
                        sunIntensityMultiplier: 0.82f,
                        fogTint: new Color(0.46f, 0.58f, 0.70f, 1f),
                        fogTintWeight: 0.52f,
                        fogEndMultiplier: 0.72f,
                        lightningFlashBoost: _lightningFlashIntensity * 1.45f);
                    break;

                case ArenaWeatherType.BossEmberStorm:
                    _atmosphereController.SetWeatherModifiers(
                        sunIntensityMultiplier: 0.95f,
                        fogTint: new Color(0.76f, 0.34f, 0.28f, 1f),
                        fogTintWeight: 0.28f,
                        fogEndMultiplier: 0.88f,
                        lightningFlashBoost: 0f);
                    break;

                default:
                    _atmosphereController.SetWeatherModifiers(
                        sunIntensityMultiplier: 1.0f,
                        fogTint: Color.white,
                        fogTintWeight: 0f,
                        fogEndMultiplier: 1.0f,
                        lightningFlashBoost: 0f);
                    break;
            }
        }

        private void OnWaveStarted(int waveNumber, int totalScheduled)
        {
            bool isBoss = _waveManager != null && _waveManager.Config != null && _waveManager.Config.IsBossWave(waveNumber);
            SetWeather(SelectWeatherForWave(waveNumber, isBoss), immediate: false);
        }

        private void OnRunStateChanged(RunState previous, RunState current)
        {
            if (current == RunState.MainMenu || current == RunState.IntroCinematic)
            {
                SetWeather(ArenaWeatherType.ClearMist, immediate: false);
            }
            else if (current == RunState.Intermission && _currentWeather == ArenaWeatherType.BossEmberStorm)
            {
                // Settle storm cleanly after slaying a boss wave
                SetWeather(ArenaWeatherType.Drizzle, immediate: false);
            }
        }

        private void ApplyParticleEmissionRates()
        {
            if (_rainParticles != null)
            {
                ParticleSystem.EmissionModule em = _rainParticles.emission;
                em.rateOverTime = _currentRainEmission;
            }

            if (_emberParticles != null)
            {
                ParticleSystem.EmissionModule em = _emberParticles.emission;
                em.rateOverTime = _currentEmberEmission;
            }
        }

        private void EnsureWeatherParticleSystems()
        {
            if (_rainParticles == null)
            {
                var rainGo = new GameObject("Weather_SlavicaRainVolume");
                rainGo.transform.SetParent(transform, worldPositionStays: false);
                _rainParticles = rainGo.AddComponent<ParticleSystem>();

                ParticleSystem.MainModule main = _rainParticles.main;
                main.loop = true;
                main.playOnAwake = true;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.25f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(15f, 20f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.055f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.76f, 0.88f, 0.96f, 0.45f),
                    new Color(0.90f, 0.95f, 1.00f, 0.65f));
                main.maxParticles = 600;
                main.gravityModifier = 0.25f;

                ParticleSystem.ShapeModule shape = _rainParticles.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(26f, 1f, 26f);
                rainGo.transform.rotation = Quaternion.Euler(96f, 12f, 0f); // Slight atmospheric wind slant downward

                ParticleSystem.EmissionModule emission = _rainParticles.emission;
                emission.rateOverTime = 0f;

                // World collision kills raindrops on roof/building colliders so it never rains indoors!
                ParticleSystem.CollisionModule collision = _rainParticles.collision;
                collision.enabled = true;
                collision.type = ParticleSystemCollisionType.World;
                collision.mode = ParticleSystemCollisionMode.Collision3D;
                collision.dampen = 1f;
                collision.bounce = 0f;
                collision.lifetimeLoss = 1.0f;
                collision.quality = ParticleSystemCollisionQuality.Low;

                ParticleSystemRenderer renderer = rainGo.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.lengthScale = 6.5f;
                renderer.velocityScale = 0.08f;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                _rainMaterial = CreateParticleMaterial("WeatherRainMat", new Color(0.82f, 0.90f, 0.98f, 0.55f));
                if (_rainMaterial != null) renderer.sharedMaterial = _rainMaterial;
            }

            if (_emberParticles == null)
            {
                var emberGo = new GameObject("Weather_BossEmberVolume");
                emberGo.transform.SetParent(transform, worldPositionStays: false);
                _emberParticles = emberGo.AddComponent<ParticleSystem>();

                ParticleSystem.MainModule main = _emberParticles.main;
                main.loop = true;
                main.playOnAwake = true;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 4.0f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(1.0f, 0.34f, 0.12f, 0.90f),
                    new Color(1.0f, 0.78f, 0.24f, 0.85f));
                main.maxParticles = 240;
                main.gravityModifier = -0.06f; // Gentle upward ember drift

                ParticleSystem.ShapeModule shape = _emberParticles.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(24f, 4f, 24f);

                ParticleSystem.NoiseModule noise = _emberParticles.noise;
                noise.enabled = true;
                noise.strength = 0.75f;
                noise.frequency = 0.45f;

                ParticleSystem.EmissionModule emission = _emberParticles.emission;
                emission.rateOverTime = 0f;

                ParticleSystemRenderer renderer = emberGo.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                _emberMaterial = CreateParticleMaterial("WeatherEmberMat", new Color(1f, 0.55f, 0.20f, 0.90f));
                if (_emberMaterial != null) renderer.sharedMaterial = _emberMaterial;
            }
        }

        private static bool CheckPlayerUnderIndoorRoof(Vector3 playerPos)
        {
            Vector3 headOrigin = playerPos + new Vector3(0f, 1.65f, 0f);
            if (Physics.Raycast(headOrigin, Vector3.up, out RaycastHit hit, 8.5f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider != null && hit.normal.y < -0.25f)
                {
                    return true;
                }

                // Also detect thin mesh ceilings/roofs that may have upward-facing normals on single-sided boxes
                string nm = hit.collider != null ? hit.collider.gameObject.name : string.Empty;
                if (nm.IndexOf("Roof", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    nm.IndexOf("Ceiling", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    nm.IndexOf("Administrative", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    nm.IndexOf("Floor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    nm.IndexOf("House", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static Material CreateParticleMaterial(string name, Color tint)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                            ?? Shader.Find("Particles/Standard Unlit")
                            ?? Shader.Find("Sprites/Default");
            if (shader == null)
            {
                return null;
            }

            var mat = new Material(shader) { name = name, color = tint };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
            return mat;
        }

        private void Unsubscribe()
        {
            if (_waveManager != null)
            {
                _waveManager.WaveStarted -= OnWaveStarted;
            }

            if (_runStateController != null)
            {
                _runStateController.StateChanged -= OnRunStateChanged;
            }
        }

        private static void DestroyObjectSafe(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
