using System;
using GoldAndGore.Settings;
using UnityEngine;

namespace GoldAndGore.Presentation
{
    /// <summary>
    /// Multi-channel procedural and clip-based audio system for Gold &amp; Gore:
    /// - Independent Master, SFX, Ambience, and UI volume channels synced with <see cref="GameSettingsService"/>.
    /// - 3D spatial sound emitter pool for world-positioned combat impacts, enemy deaths, parry clashes, and war horns.
    /// - Subtle dark-medieval ambient arena wind/drone loop that adapts to wave/intermission/boss states.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class GameAudioPresenter : MonoBehaviour
    {
        private const int SampleRate = 44100;
        private const int SpatialPoolSize = 8;

        public static GameAudioPresenter Instance { get; private set; }

        [Header("Channel Volume Settings")]
        [SerializeField]
        [Range(0f, 1f)]
        private float _masterVolume = 0.80f;

        [SerializeField]
        [Range(0f, 1f)]
        private float _sfxVolume = 0.85f;

        [SerializeField]
        [Range(0f, 1f)]
        private float _ambienceVolume = 0.55f;

        [SerializeField]
        [Range(0f, 1f)]
        private float _uiVolume = 0.80f;

        [Header("Optional Custom AudioClips (Auto-Synthesized if Unassigned)")]
        [SerializeField] private AudioClip _swordSwingClip;
        [SerializeField] private AudioClip _meleeHitClip;
        [SerializeField] private AudioClip _criticalHitClip;
        [SerializeField] private AudioClip _enemyKillClip;
        [SerializeField] private AudioClip _playerHurtClip;
        [SerializeField] private AudioClip _parryClashClip;
        [SerializeField] private AudioClip _dashWhooshClip;
        [SerializeField] private AudioClip _rouletteTickClip;
        [SerializeField] private AudioClip _rouletteWinClip;
        [SerializeField] private AudioClip _rouletteJackpotClip;
        [SerializeField] private AudioClip _rouletteLossClip;
        [SerializeField] private AudioClip _bossWaveHornClip;
        [SerializeField] private AudioClip _uiClickClip;
        [SerializeField] private AudioClip _saveChimeClip;
        [SerializeField] private AudioClip _arenaAmbienceClip;
        [SerializeField] private AudioClip _rainAmbienceClip;
        [SerializeField] private AudioClip _thunderRumbleClip;

        private AudioSource _sfx2DSource;
        private AudioSource _ui2DSource;
        private AudioSource _ambienceSource;
        private AudioSource _weatherRainSource;
        private AudioSource[] _spatialPool;
        private int _nextSpatialIndex;
        private float _ambienceIntensityScale = 1f;
        private float _weatherRainIntensity01;
        private bool _isInitialized;

        public float MasterVolume => _masterVolume;
        public float SfxVolume => _sfxVolume;
        public float AmbienceVolume => _ambienceVolume;
        public float UiVolume => _uiVolume;

        private void Awake()
        {
            Initialize();
        }

        private void OnDestroy()
        {
            if (Application.isPlaying)
            {
                GameSettingsService.Shared.SettingsChanged -= OnSettingsChanged;
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void Initialize()
        {
            if (_isInitialized)
            {
                return;
            }

            Instance = this;
            _sfx2DSource = GetComponent<AudioSource>();
            if (_sfx2DSource == null)
            {
                _sfx2DSource = gameObject.AddComponent<AudioSource>();
            }
            _sfx2DSource.playOnAwake = false;
            _sfx2DSource.spatialBlend = 0f;

            _ui2DSource = CreateChildAudioSource("AudioChannel_UI", spatialBlend: 0f, loop: false);
            _ambienceSource = CreateChildAudioSource("AudioChannel_Ambience", spatialBlend: 0f, loop: true);
            _weatherRainSource = CreateChildAudioSource("AudioChannel_WeatherRain", spatialBlend: 0f, loop: true);

            _spatialPool = new AudioSource[SpatialPoolSize];
            for (int i = 0; i < SpatialPoolSize; i++)
            {
                AudioSource src = CreateChildAudioSource($"AudioChannel_Spatial3D_{i}", spatialBlend: 1f, loop: false);
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = 2.5f;
                src.maxDistance = 38f;
                src.dopplerLevel = 0.2f;
                _spatialPool[i] = src;
            }

            EnsureClipsSynthesized();

            if (Application.isPlaying)
            {
                ApplySettings(GameSettingsService.Shared.Current);
                GameSettingsService.Shared.SettingsChanged -= OnSettingsChanged;
                GameSettingsService.Shared.SettingsChanged += OnSettingsChanged;

                if (_ambienceSource != null && _arenaAmbienceClip != null)
                {
                    _ambienceSource.clip = _arenaAmbienceClip;
                    _ambienceSource.volume = ComputeAmbienceGain();
                    _ambienceSource.Play();
                }

                if (_weatherRainSource != null && _rainAmbienceClip != null)
                {
                    _weatherRainSource.clip = _rainAmbienceClip;
                    _weatherRainSource.volume = 0f;
                    _weatherRainSource.Play();
                }
            }

            _isInitialized = true;
        }

        public void ApplySettings(GameSettingsData settings)
        {
            if (settings == null)
            {
                return;
            }

            _masterVolume = Mathf.Clamp01(settings.MasterVolume);
            _sfxVolume = Mathf.Clamp01(settings.SfxVolume);
            _ambienceVolume = Mathf.Clamp01(settings.AmbienceVolume);
            _uiVolume = Mathf.Clamp01(settings.UiVolume);

            if (_ambienceSource != null)
            {
                _ambienceSource.volume = ComputeAmbienceGain();
            }

            if (_weatherRainSource != null)
            {
                _weatherRainSource.volume = ComputeWeatherRainGain();
            }
        }

        public void SetAmbienceIntensity(float intensityScale)
        {
            _ambienceIntensityScale = Mathf.Clamp(intensityScale, 0.25f, 1.5f);
            if (_ambienceSource != null)
            {
                _ambienceSource.volume = ComputeAmbienceGain();
            }
        }

        public void SetWeatherRainIntensity(float intensity01)
        {
            _weatherRainIntensity01 = Mathf.Clamp01(intensity01);
            if (_weatherRainSource != null)
            {
                _weatherRainSource.volume = ComputeWeatherRainGain();
            }
        }

        public void PlayThunderRumble(float volumeScale = 1f)
        {
            PlaySfx2D(_thunderRumbleClip, Mathf.Clamp01(0.68f * volumeScale), UnityEngine.Random.Range(0.86f, 1.06f));
        }

        // Gameplay SFX (2D + optional 3D spatial overload)
        public void PlaySwordSwing() => PlaySfx2D(_swordSwingClip, 0.45f, UnityEngine.Random.Range(0.92f, 1.08f));
        public void PlayMeleeHit(bool isCritical) => PlaySfx2D(isCritical ? _criticalHitClip : _meleeHitClip, isCritical ? 0.85f : 0.65f, UnityEngine.Random.Range(0.95f, 1.05f));
        public void PlayMeleeHitAt(Vector3 worldPos, bool isCritical) => PlaySpatialSfx(isCritical ? _criticalHitClip : _meleeHitClip, worldPos, isCritical ? 0.90f : 0.70f, UnityEngine.Random.Range(0.94f, 1.06f));
        public void PlayEnemyKill() => PlaySfx2D(_enemyKillClip, 0.80f, UnityEngine.Random.Range(0.95f, 1.05f));
        public void PlayEnemyKillAt(Vector3 worldPos) => PlaySpatialSfx(_enemyKillClip, worldPos, 0.88f, UnityEngine.Random.Range(0.94f, 1.06f));
        public void PlayPlayerHurt() => PlaySfx2D(_playerHurtClip, 0.85f, UnityEngine.Random.Range(0.94f, 1.04f));
        public void PlayParryClash() => PlaySfx2D(_parryClashClip, 0.90f, UnityEngine.Random.Range(0.96f, 1.06f));
        public void PlayDashWhoosh() => PlaySfx2D(_dashWhooshClip, 0.55f, UnityEngine.Random.Range(0.95f, 1.05f));
        public void PlayBossWaveHorn() => PlaySfx2D(_bossWaveHornClip, 0.88f, 1f);

        // UI & Gambling Channel
        public void PlayRouletteTick(float pitch = 1f) => PlayUi(_rouletteTickClip, 0.42f, Mathf.Clamp(pitch, 0.7f, 1.35f));
        public void PlayRouletteWin(bool isGreenJackpot) => PlayUi(isGreenJackpot ? _rouletteJackpotClip : _rouletteWinClip, 0.85f, 1f);
        public void PlayRouletteLoss() => PlayUi(_rouletteLossClip, 0.75f, 1f);
        public void PlayUiClick() => PlayUi(_uiClickClip, 0.52f, UnityEngine.Random.Range(0.96f, 1.04f));
        public void PlaySaveChime() => PlayUi(_saveChimeClip, 0.72f, 1f);

        private void OnSettingsChanged(GameSettingsData settings)
        {
            ApplySettings(settings);
        }

        private float ComputeAmbienceGain()
        {
            return Mathf.Clamp01(_masterVolume * _ambienceVolume * 0.28f * _ambienceIntensityScale);
        }

        private float ComputeWeatherRainGain()
        {
            return Mathf.Clamp01(_masterVolume * _ambienceVolume * 0.34f * _weatherRainIntensity01);
        }

        private void PlaySfx2D(AudioClip clip, float volumeScale, float pitch)
        {
            if (!_isInitialized)
            {
                Initialize();
            }

            if (_sfx2DSource == null || clip == null || !Application.isPlaying)
            {
                return;
            }

            _sfx2DSource.pitch = pitch;
            _sfx2DSource.PlayOneShot(clip, Mathf.Clamp01(_masterVolume * _sfxVolume * volumeScale));
        }

        private void PlayUi(AudioClip clip, float volumeScale, float pitch)
        {
            if (!_isInitialized)
            {
                Initialize();
            }

            AudioSource source = _ui2DSource != null ? _ui2DSource : _sfx2DSource;
            if (source == null || clip == null || !Application.isPlaying)
            {
                return;
            }

            source.pitch = pitch;
            source.PlayOneShot(clip, Mathf.Clamp01(_masterVolume * _uiVolume * volumeScale));
        }

        public void PlaySpatialSfx(AudioClip clip, Vector3 worldPosition, float volumeScale = 0.8f, float pitch = 1f)
        {
            if (!_isInitialized)
            {
                Initialize();
            }

            if (_spatialPool == null || _spatialPool.Length == 0 || clip == null || !Application.isPlaying)
            {
                return;
            }

            AudioSource src = _spatialPool[_nextSpatialIndex % _spatialPool.Length];
            _nextSpatialIndex = (_nextSpatialIndex + 1) % _spatialPool.Length;

            if (src == null)
            {
                return;
            }

            src.transform.position = worldPosition;
            src.pitch = pitch;
            src.PlayOneShot(clip, Mathf.Clamp01(_masterVolume * _sfxVolume * volumeScale));
        }

        private AudioSource CreateChildAudioSource(string childName, float spatialBlend, bool loop)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(transform, worldPositionStays: false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = spatialBlend;
            src.loop = loop;
            return src;
        }

        private void EnsureClipsSynthesized()
        {
            if (_swordSwingClip == null) _swordSwingClip = SynthesizeWhoosh("SFX_SwordSwing", 0.16f, 380f, 140f);
            if (_dashWhooshClip == null) _dashWhooshClip = SynthesizeWhoosh("SFX_DashWhoosh", 0.22f, 520f, 180f);
            if (_meleeHitClip == null) _meleeHitClip = SynthesizeMeleeImpact("SFX_MeleeHit", isCrit: false);
            if (_criticalHitClip == null) _criticalHitClip = SynthesizeMeleeImpact("SFX_CritHit", isCrit: true);
            if (_enemyKillClip == null) _enemyKillClip = SynthesizeEnemyKillAndCoin("SFX_EnemyKill");
            if (_playerHurtClip == null) _playerHurtClip = SynthesizePlayerHurt("SFX_PlayerHurt");
            if (_parryClashClip == null) _parryClashClip = SynthesizeParryClash("SFX_ParryClash");
            if (_rouletteTickClip == null) _rouletteTickClip = SynthesizeRouletteTick("SFX_RouletteTick");
            if (_rouletteWinClip == null) _rouletteWinClip = SynthesizeChime("SFX_RouletteWin", new[] { 523.25f, 659.25f, 783.99f }, 0.45f);
            if (_rouletteJackpotClip == null) _rouletteJackpotClip = SynthesizeChime("SFX_RouletteJackpot", new[] { 523.25f, 659.25f, 783.99f, 1046.50f }, 0.85f);
            if (_rouletteLossClip == null) _rouletteLossClip = SynthesizeLossThud("SFX_RouletteLoss");
            if (_bossWaveHornClip == null) _bossWaveHornClip = SynthesizeWarHorn("SFX_BossWaveHorn");
            if (_uiClickClip == null) _uiClickClip = SynthesizeUiClick("SFX_UiClick");
            if (_saveChimeClip == null) _saveChimeClip = SynthesizeChime("SFX_SaveChime", new[] { 440f, 554.37f, 659.25f }, 0.42f);
            if (_arenaAmbienceClip == null) _arenaAmbienceClip = SynthesizeDarkArenaAmbience("AMB_SlavicArenaDrone");
            if (_rainAmbienceClip == null) _rainAmbienceClip = SynthesizeRainAmbience("AMB_SlavicaRainLoop");
            if (_thunderRumbleClip == null) _thunderRumbleClip = SynthesizeThunderRumble("SFX_DistantThunder");
        }

        private static AudioClip SynthesizeUiClick(string name)
        {
            const float duration = 0.045f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float timeSec = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 18f);
                float body = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(780f, 320f, t) * timeSec);
                float overtone = 0.35f * Mathf.Sin(2f * Mathf.PI * 1620f * timeSec) * Mathf.Exp(-t * 28f);
                data[i] = Mathf.Clamp((body * 0.65f + overtone) * env, -1f, 1f);
            }

            return CreateClip(name, data);
        }

        private static AudioClip SynthesizeDarkArenaAmbience(string name)
        {
            const float duration = 4.0f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[samples];
            var rng = new System.Random(909);
            float windFilter = 0f;

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float timeSec = i / (float)SampleRate;

                // Seamless looping low dark-fantasy drone (D2 = 73.42 Hz, A2 = 110 Hz) + gentle wind bed
                float lfo = 0.72f + (0.28f * Mathf.Sin(2f * Mathf.PI * t));
                float drone =
                    0.42f * Mathf.Sin(2f * Mathf.PI * 73.5f * timeSec) +
                    0.24f * Mathf.Sin(2f * Mathf.PI * 110.25f * timeSec) +
                    0.12f * Mathf.Sin(2f * Mathf.PI * 147.0f * timeSec);

                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                windFilter += 0.015f * (noise - windFilter);
                float wind = windFilter * 0.85f * lfo;

                data[i] = Mathf.Clamp((drone * 0.45f * lfo) + wind, -1f, 1f);
            }

            return CreateClip(name, data);
        }

        private static AudioClip SynthesizeWhoosh(string name, float duration, float startFreq, float endFreq)
        {
            int samples = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[samples];
            var rng = new System.Random(101);
            float filterState = 0f;

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float env = Mathf.Sin(t * Mathf.PI);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float cutoff = Mathf.Lerp(0.28f, 0.08f, t);
                filterState += cutoff * (noise - filterState);

                float freq = Mathf.Lerp(startFreq, endFreq, t);
                float tone = Mathf.Sin(2f * Mathf.PI * freq * (i / (float)SampleRate)) * 0.25f;
                data[i] = Mathf.Clamp((filterState * 0.85f + tone) * env, -1f, 1f);
            }

            return CreateClip(name, data);
        }

        private static AudioClip SynthesizeMeleeImpact(string name, bool isCrit)
        {
            float duration = isCrit ? 0.28f : 0.16f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[samples];
            var rng = new System.Random(isCrit ? 202 : 203);

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float timeSec = i / (float)SampleRate;
                float punchEnv = Mathf.Exp(-t * 14f);
                float lowPunch = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(160f, 52f, t) * timeSec) * punchEnv;
                float crunchNoise = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 22f) * 0.65f;

                float metalRing = 0f;
                if (isCrit)
                {
                    float ringEnv = Mathf.Exp(-t * 6.5f);
                    metalRing = (Mathf.Sin(2f * Mathf.PI * 1480f * timeSec) +
                                 0.6f * Mathf.Sin(2f * Mathf.PI * 2210f * timeSec)) * ringEnv * 0.45f;
                }

                data[i] = Mathf.Clamp(lowPunch * 0.75f + crunchNoise + metalRing, -1f, 1f);
            }

            return CreateClip(name, data);
        }

        private static AudioClip SynthesizeEnemyKillAndCoin(string name)
        {
            const float duration = 0.36f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[samples];
            var rng = new System.Random(303);

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float timeSec = i / (float)SampleRate;

                float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(130f, 42f, t) * timeSec) * Mathf.Exp(-t * 12f) * 0.7f;
                float splat = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 18f) * 0.4f;

                float coin = 0f;
                if (timeSec > 0.07f)
                {
                    float ct = (timeSec - 0.07f) / (duration - 0.07f);
                    float coinEnv = Mathf.Exp(-ct * 8f);
                    coin = (Mathf.Sin(2f * Mathf.PI * 2450f * timeSec) +
                            0.5f * Mathf.Sin(2f * Mathf.PI * 3680f * timeSec)) * coinEnv * 0.42f;
                }

                data[i] = Mathf.Clamp(thud + splat + coin, -1f, 1f);
            }

            return CreateClip(name, data);
        }

        private static AudioClip SynthesizePlayerHurt(string name)
        {
            const float duration = 0.22f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[samples];
            var rng = new System.Random(404);

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float timeSec = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 10f);
                float body = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(115f, 48f, t) * timeSec) * 0.85f;
                float grit = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 20f) * 0.45f;
                data[i] = Mathf.Clamp((body + grit) * env, -1f, 1f);
            }

            return CreateClip(name, data);
        }

        private static AudioClip SynthesizeParryClash(string name)
        {
            const float duration = 0.35f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[samples];
            var rng = new System.Random(505);

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float timeSec = i / (float)SampleRate;
                float ringEnv = Mathf.Exp(-t * 7.5f);
                float transient = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 45f) * 0.7f;
                float clang =
                    0.50f * Mathf.Sin(2f * Mathf.PI * 1180f * timeSec) +
                    0.35f * Mathf.Sin(2f * Mathf.PI * 1795f * timeSec) +
                    0.25f * Mathf.Sin(2f * Mathf.PI * 2640f * timeSec);

                data[i] = Mathf.Clamp(transient + (clang * ringEnv), -1f, 1f);
            }

            return CreateClip(name, data);
        }

        private static AudioClip SynthesizeRouletteTick(string name)
        {
            const float duration = 0.032f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float timeSec = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 16f);
                float woodClick = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(950f, 420f, t) * timeSec);
                data[i] = Mathf.Clamp(woodClick * env * 0.8f, -1f, 1f);
            }

            return CreateClip(name, data);
        }

        private static AudioClip SynthesizeChime(string name, float[] notesHz, float duration)
        {
            int samples = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float timeSec = i / (float)SampleRate;
                int noteIdx = Mathf.Clamp(Mathf.FloorToInt(t * notesHz.Length), 0, notesHz.Length - 1);
                float freq = notesHz[noteIdx];
                float env = Mathf.Exp(-t * 3.8f);
                float sample =
                    0.6f * Mathf.Sin(2f * Mathf.PI * freq * timeSec) +
                    0.25f * Mathf.Sin(2f * Mathf.PI * (freq * 2f) * timeSec);

                data[i] = Mathf.Clamp(sample * env, -1f, 1f);
            }

            return CreateClip(name, data);
        }

        private static AudioClip SynthesizeLossThud(string name)
        {
            const float duration = 0.38f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float timeSec = i / (float)SampleRate;
                float freq = t < 0.45f ? 196f : 146.83f;
                float env = Mathf.Exp(-t * 4.5f);
                float sample =
                    0.65f * Mathf.Sin(2f * Mathf.PI * freq * timeSec) +
                    0.25f * Mathf.Sin(2f * Mathf.PI * (freq * 1.5f) * timeSec);

                data[i] = Mathf.Clamp(sample * env, -1f, 1f);
            }

            return CreateClip(name, data);
        }

        private static AudioClip SynthesizeWarHorn(string name)
        {
            const float duration = 0.90f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float timeSec = i / (float)SampleRate;
                float env = Mathf.Sin(Mathf.Clamp01(t * 4f) * (Mathf.PI * 0.5f)) * Mathf.Exp(-Mathf.Max(0f, t - 0.25f) * 2.5f);
                float f0 = Mathf.Lerp(108f, 114f, Mathf.Clamp01(t * 2f));
                float horn =
                    0.50f * Mathf.Sin(2f * Mathf.PI * f0 * timeSec) +
                    0.35f * Mathf.Sin(2f * Mathf.PI * (f0 * 2f) * timeSec) +
                    0.20f * Mathf.Sin(2f * Mathf.PI * (f0 * 3f) * timeSec);

                data[i] = Mathf.Clamp(horn * env, -1f, 1f);
            }

            return CreateClip(name, data);
        }

        private static AudioClip SynthesizeRainAmbience(string name)
        {
            const float duration = 2.4f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[samples];
            var rng = new System.Random(7331);
            float lp = 0f;
            float hp = 0f;

            for (int i = 0; i < samples; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Soft band-passed rain patter with seamless crossfade envelope at loop edges
                lp += (white - lp) * 0.16f;
                hp += (lp - hp) * 0.03f;
                float filtered = (lp - hp) * 0.55f;

                float t = i / (float)samples;
                float swell = 0.88f + (0.12f * Mathf.Sin(2f * Mathf.PI * t));
                data[i] = Mathf.Clamp(filtered * swell, -1f, 1f);
            }

            return CreateClip(name, data);
        }

        private static AudioClip SynthesizeThunderRumble(string name)
        {
            const float duration = 2.1f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[samples];
            var rng = new System.Random(9001);
            float lp = 0f;

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float timeSec = i / (float)SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (white - lp) * 0.025f;

                float attack = Mathf.Clamp01(t * 10f);
                float decay = Mathf.Exp(-t * 2.1f);
                float subBass = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(58f, 34f, t) * timeSec) * 0.35f;
                float crack = Mathf.Exp(-t * 14f) * white * 0.25f;
                data[i] = Mathf.Clamp(((lp * 2.6f) + subBass + crack) * attack * decay, -1f, 1f);
            }

            return CreateClip(name, data);
        }

        private static AudioClip CreateClip(string name, float[] data)
        {
            AudioClip clip = AudioClip.Create(name, data.Length, 1, SampleRate, stream: false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
