using System;
using UnityEngine;

namespace GoldAndGore.Presentation
{
    /// <summary>
    /// Synthesizes and plays responsive dark-fantasy combat and roulette sound effects
    /// (sword swing, meaty hit, critical clang, enemy kill + gold clink, player hurt,
    /// parry metallic clash, dash wind burst, roulette pocket tick, win chime, green jackpot fanfare,
    /// loss horn, and boss wave war horn).
    /// Also supports assigning custom AudioClips in the Inspector.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class GameAudioPresenter : MonoBehaviour
    {
        private const int SampleRate = 44100;

        public static GameAudioPresenter Instance { get; private set; }

        [Header("Volume Settings")]
        [SerializeField]
        [Range(0f, 1f)]
        private float _masterVolume = 0.75f;

        [Header("Optional Custom AudioClips (Auto-Synthesized if Unassigned)")]
        [SerializeField]
        private AudioClip _swordSwingClip;

        [SerializeField]
        private AudioClip _meleeHitClip;

        [SerializeField]
        private AudioClip _criticalHitClip;

        [SerializeField]
        private AudioClip _enemyKillClip;

        [SerializeField]
        private AudioClip _playerHurtClip;

        [SerializeField]
        private AudioClip _parryClashClip;

        [SerializeField]
        private AudioClip _dashWhooshClip;

        [SerializeField]
        private AudioClip _rouletteTickClip;

        [SerializeField]
        private AudioClip _rouletteWinClip;

        [SerializeField]
        private AudioClip _rouletteJackpotClip;

        [SerializeField]
        private AudioClip _rouletteLossClip;

        [SerializeField]
        private AudioClip _bossWaveHornClip;

        private AudioSource _audioSource;
        private bool _isInitialized;

        private void Awake()
        {
            Initialize();
        }

        public void Initialize()
        {
            if (_isInitialized)
            {
                return;
            }

            Instance = this;
            _audioSource = GetComponent<AudioSource>();
            if (_audioSource == null)
            {
                _audioSource = gameObject.AddComponent<AudioSource>();
            }

            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;

            EnsureClipsSynthesized();
            _isInitialized = true;
        }

        public void PlaySwordSwing() => PlayOneShotSafe(_swordSwingClip, 0.45f, UnityEngine.Random.Range(0.92f, 1.08f));
        public void PlayMeleeHit(bool isCritical) => PlayOneShotSafe(isCritical ? _criticalHitClip : _meleeHitClip, isCritical ? 0.85f : 0.65f, UnityEngine.Random.Range(0.95f, 1.05f));
        public void PlayEnemyKill() => PlayOneShotSafe(_enemyKillClip, 0.80f, UnityEngine.Random.Range(0.95f, 1.05f));
        public void PlayPlayerHurt() => PlayOneShotSafe(_playerHurtClip, 0.85f, UnityEngine.Random.Range(0.94f, 1.04f));
        public void PlayParryClash() => PlayOneShotSafe(_parryClashClip, 0.90f, UnityEngine.Random.Range(0.96f, 1.06f));
        public void PlayDashWhoosh() => PlayOneShotSafe(_dashWhooshClip, 0.55f, UnityEngine.Random.Range(0.95f, 1.05f));
        public void PlayRouletteTick(float pitch = 1f) => PlayOneShotSafe(_rouletteTickClip, 0.40f, Mathf.Clamp(pitch, 0.7f, 1.35f));
        public void PlayRouletteWin(bool isGreenJackpot) => PlayOneShotSafe(isGreenJackpot ? _rouletteJackpotClip : _rouletteWinClip, 0.85f, 1f);
        public void PlayRouletteLoss() => PlayOneShotSafe(_rouletteLossClip, 0.75f, 1f);
        public void PlayBossWaveHorn() => PlayOneShotSafe(_bossWaveHornClip, 0.85f, 1f);

        private void PlayOneShotSafe(AudioClip clip, float volumeScale, float pitch)
        {
            if (!_isInitialized)
            {
                Initialize();
            }

            if (_audioSource == null || clip == null || !Application.isPlaying)
            {
                return;
            }

            _audioSource.pitch = pitch;
            _audioSource.PlayOneShot(clip, Mathf.Clamp01(_masterVolume * volumeScale));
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

                // Gore thud in first half + bright gold coin clink in second half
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

        private static AudioClip CreateClip(string name, float[] data)
        {
            AudioClip clip = AudioClip.Create(name, data.Length, 1, SampleRate, stream: false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
