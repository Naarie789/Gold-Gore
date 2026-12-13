using System;
using System.Collections.Generic;
using GoldAndGore.Combat;
using GoldAndGore.Core;
using GoldAndGore.Presentation;
using GoldAndGore.Stats;
using GoldAndGore.Waves;
using UnityEngine;
using UnityEngine.AI;

namespace GoldAndGore.Allies
{
    /// <summary>
    /// Coordinates boss-wave companion recruitment, spawning, wave-start rallying, and save/load restoration.
    /// Each cleared Boss Wave grants one ally engagement token so the player can recruit a new sworn ally
    /// whose stats and 3D weapon automatically scale with the player.
    /// </summary>
    public sealed class AllyManager : MonoBehaviour
    {
        private static readonly string[] DefaultAllyTitles =
        {
            "Sworn Vanguard",
            "Iron Halberdier",
            "Gilded Knight",
            "Slavica Warden",
            "Oathbound Blade",
            "Silver Sentinel",
            "Crownbreaker Guard",
            "Bastion Champion",
            "Dawnwatch Squire",
            "Marshal of Slavica"
        };

        [Header("Visual Presentation")]
        [SerializeField] private GameObject[] _allyVisualPrefabs;
        [SerializeField] private Texture2D _allyVisualTexture;

        [Header("Recruitment Tuning")]
        [SerializeField] [Min(1)] private int _maxAllies = 10;

        private readonly List<AllyActor> _activeAllies = new List<AllyActor>(10);
        private Transform _playerTransform;
        private IStatProvider _playerStats;
        private PlayerWeaponInventory _playerWeaponInventory;
        private WaveManager _waveManager;
        private IRunStateProvider _runStateProvider;
        private IRandomSource _random;
        private Material _cachedPaletteMaterial;
        private Material _cachedAuraMaterial;

        private int _availableRecruitTokens;
        private int _totalRecruitedThisRun;
        private bool _isInitialized;

        public IReadOnlyList<AllyActor> ActiveAllies => _activeAllies;
        public int ActiveAllyCount => _activeAllies.Count;
        public int LivingAllyCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _activeAllies.Count; i++)
                {
                    if (_activeAllies[i] != null && _activeAllies[i].IsAlive)
                    {
                        count++;
                    }
                }
                return count;
            }
        }

        public int MaxAllies => Mathf.Max(1, _maxAllies);
        public int AvailableRecruitTokens => _availableRecruitTokens;
        public bool CanRecruitAllyNow => _isInitialized && _availableRecruitTokens > 0 && _activeAllies.Count < MaxAllies;

        public event Action<int> RecruitAvailabilityChanged;
        public event Action<AllyActor> AllyRecruited;
        public event Action AlliesChanged;

        private void OnDestroy()
        {
            Unsubscribe();
            ClearAllAllies();
            DestroyMaterialSafe(_cachedPaletteMaterial);
            DestroyMaterialSafe(_cachedAuraMaterial);
        }

        public void Initialize(
            Transform playerTransform,
            IStatProvider playerStats,
            PlayerWeaponInventory playerWeaponInventory,
            WaveManager waveManager,
            IRunStateProvider runStateProvider = null,
            IRandomSource randomSource = null,
            GameObject[] visualPrefabsOverride = null,
            Texture2D visualTextureOverride = null)
        {
            Unsubscribe();
            ClearAllAllies();

            _playerTransform = playerTransform;
            _playerStats = playerStats;
            _playerWeaponInventory = playerWeaponInventory;
            _waveManager = waveManager;
            _runStateProvider = runStateProvider;
            _random = randomSource ?? new SystemRandomSource();

            if (visualPrefabsOverride != null && visualPrefabsOverride.Length > 0)
            {
                _allyVisualPrefabs = visualPrefabsOverride;
            }

            if (visualTextureOverride != null)
            {
                _allyVisualTexture = visualTextureOverride;
            }

            _availableRecruitTokens = 0;
            _totalRecruitedThisRun = 0;

            if (_waveManager != null)
            {
                _waveManager.WaveCompleted += OnWaveCompleted;
                _waveManager.WaveStarted += OnWaveStarted;
            }

            _isInitialized = true;
            RecruitAvailabilityChanged?.Invoke(_availableRecruitTokens);
            AlliesChanged?.Invoke();
        }

        /// <summary>
        /// Grants a recruitment opportunity (called automatically after each cleared Boss Wave).
        /// </summary>
        public void GrantBossWaveRecruitToken()
        {
            if (_activeAllies.Count + _availableRecruitTokens >= MaxAllies)
            {
                return;
            }

            _availableRecruitTokens++;
            RecruitAvailabilityChanged?.Invoke(_availableRecruitTokens);
        }

        /// <summary>
        /// Engages a new sworn ally if a boss-wave recruitment token is available.
        /// Immediately spawns the companion near the player synced with the player's current stats and weapon.
        /// </summary>
        public bool TryEngageNewAlly(out AllyActor recruitedAlly)
        {
            recruitedAlly = null;
            if (!CanRecruitAllyNow)
            {
                return false;
            }

            _availableRecruitTokens = Mathf.Max(0, _availableRecruitTokens - 1);
            recruitedAlly = SpawnSyncedAllyInternal();

            RecruitAvailabilityChanged?.Invoke(_availableRecruitTokens);
            AllyRecruited?.Invoke(recruitedAlly);
            AlliesChanged?.Invoke();
            return recruitedAlly != null;
        }

        /// <summary>
        /// Clears all active allies and resets boss-wave recruitment tokens for a new run.
        /// </summary>
        public void ResetRun()
        {
            ClearAllAllies();
            _availableRecruitTokens = 0;
            _totalRecruitedThisRun = 0;
            RecruitAvailabilityChanged?.Invoke(_availableRecruitTokens);
            AlliesChanged?.Invoke();
        }

        /// <summary>
        /// Restores recruited allies and pending boss-wave tokens from a saved run snapshot.
        /// </summary>
        public void RestoreFromSave(int recruitedCount, int availableRecruitTokens)
        {
            ClearAllAllies();
            _totalRecruitedThisRun = 0;
            _availableRecruitTokens = Mathf.Clamp(availableRecruitTokens, 0, MaxAllies);

            int safeRecruited = Mathf.Clamp(recruitedCount, 0, MaxAllies);
            for (int i = 0; i < safeRecruited; i++)
            {
                SpawnSyncedAllyInternal();
            }

            RecruitAvailabilityChanged?.Invoke(_availableRecruitTokens);
            AlliesChanged?.Invoke();
        }

        /// <summary>
        /// Returns the next upcoming boss wave number after <paramref name="currentWave"/>.
        /// </summary>
        public int GetNextBossWaveNumber(int currentWave)
        {
            int interval = _waveManager != null && _waveManager.Config != null
                ? _waveManager.Config.BossWaveInterval
                : 10;
            int totalWaves = _waveManager != null ? _waveManager.TotalWaves : WaveProgressionConfig.RequiredTotalWaves;

            int next = ((Mathf.Max(0, currentWave) / interval) + 1) * interval;
            return Mathf.Min(totalWaves, Mathf.Max(interval, next));
        }

        private AllyActor SpawnSyncedAllyInternal()
        {
            int slotIndex = _activeAllies.Count;
            string title = DefaultAllyTitles[_totalRecruitedThisRun % DefaultAllyTitles.Length];
            _totalRecruitedThisRun++;

            Vector3 spawnPos = ComputeAllySpawnPosition(slotIndex);
            Quaternion spawnRot = _playerTransform != null
                ? Quaternion.Euler(0f, _playerTransform.eulerAngles.y, 0f)
                : Quaternion.identity;

            var allyGo = new GameObject($"Ally_{slotIndex + 1}_{title.Replace(" ", string.Empty)}");
            allyGo.transform.SetParent(transform, worldPositionStays: false);
            allyGo.transform.SetPositionAndRotation(spawnPos, spawnRot);

            Transform visualTransform = AttachVisualModel(allyGo.transform, slotIndex);
            AttachAlliedFootAuraRing(allyGo.transform);

            var capsule = allyGo.AddComponent<CapsuleCollider>();
            capsule.height = 1.8f;
            capsule.radius = 0.36f;
            capsule.center = new Vector3(0f, 0.9f, 0f);

            var agent = allyGo.AddComponent<NavMeshAgent>();
            agent.radius = 0.34f;
            agent.height = 1.8f;
            agent.baseOffset = 0f;
            agent.acceleration = 30f;
            agent.angularSpeed = 540f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
            agent.avoidancePriority = 25 + (slotIndex % 15);
            agent.autoBraking = false;
            agent.updateRotation = false;
            agent.enabled = false;

            HealthComponent health = allyGo.AddComponent<HealthComponent>();
            AllyActor ally = allyGo.AddComponent<AllyActor>();
            CharacterAnimatorBridge animBridge = allyGo.AddComponent<CharacterAnimatorBridge>();

            if (visualTransform != null)
            {
                animBridge.Initialize(
                    health: health,
                    allyActor: ally,
                    proceduralVisualTarget: visualTransform);
            }

            ally.Initialize(
                displayName: title,
                formationIndex: slotIndex,
                playerTransform: _playerTransform,
                playerStats: _playerStats,
                playerWeaponInventory: _playerWeaponInventory,
                waveManager: _waveManager,
                runStateProvider: _runStateProvider,
                damageCalculator: new DamageCalculator(_random),
                initialWeapon: _playerWeaponInventory?.EquippedWeapon);

            _activeAllies.Add(ally);
            return ally;
        }

        private Transform AttachVisualModel(Transform allyRoot, int slotIndex)
        {
            GameObject chosenPrefab = ResolveVisualPrefab(slotIndex);
            if (chosenPrefab != null)
            {
                GameObject visual = Instantiate(chosenPrefab, allyRoot);
                visual.name = "VisualModel";
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
                visual.transform.localScale = Vector3.one;

                if (_allyVisualTexture != null)
                {
                    Material paletteMat = GetOrCreatePaletteMaterial(_allyVisualTexture);
                    if (paletteMat != null)
                    {
                        Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(includeInactive: true);
                        for (int i = 0; i < renderers.Length; i++)
                        {
                            if (renderers[i] != null)
                            {
                                renderers[i].sharedMaterial = paletteMat;
                            }
                        }
                    }
                }

                return visual.transform;
            }

            // Clean low-poly fallback visual when no character FBX is assigned (e.g., EditMode unit tests)
            var fallback = new GameObject("VisualModel");
            fallback.transform.SetParent(allyRoot, worldPositionStays: false);
            return fallback.transform;
        }

        private void AttachAlliedFootAuraRing(Transform allyRoot)
        {
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "AllyGildedCrestRing";
            ring.transform.SetParent(allyRoot, worldPositionStays: false);
            ring.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            ring.transform.localScale = new Vector3(1.15f, 0.02f, 1.15f);

            Collider col = ring.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }

            Renderer r = ring.GetComponent<Renderer>();
            if (r != null)
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                Material auraMat = GetOrCreateAuraMaterial();
                if (auraMat != null)
                {
                    r.sharedMaterial = auraMat;
                }
            }
        }

        private GameObject ResolveVisualPrefab(int slotIndex)
        {
            if (_allyVisualPrefabs == null || _allyVisualPrefabs.Length == 0)
            {
                return null;
            }

            for (int attempt = 0; attempt < _allyVisualPrefabs.Length; attempt++)
            {
                GameObject candidate = _allyVisualPrefabs[(slotIndex + attempt) % _allyVisualPrefabs.Length];
                if (candidate != null)
                {
                    return candidate;
                }
            }

            return null;
        }

        private Vector3 ComputeAllySpawnPosition(int slotIndex)
        {
            Vector3 center = _playerTransform != null ? _playerTransform.position : transform.position;
            Vector3 forward = _playerTransform != null ? _playerTransform.forward : Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;

            int ring = slotIndex / 2;
            float sideSign = (slotIndex % 2 == 0) ? -1f : 1f;
            Vector3 desired = center + (right * ((2.2f + (ring * 1.3f)) * sideSign)) - (forward * (1.8f + (ring * 1.3f)));

            if (NavMesh.SamplePosition(desired, out NavMeshHit navHit, 8f, NavMesh.AllAreas))
            {
                return navHit.position;
            }

            Vector3 rayOrigin = desired + (Vector3.up * 20f);
            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 50f, ~0, QueryTriggerInteraction.Ignore) &&
                hit.normal.y >= 0.45f)
            {
                return hit.point + new Vector3(0f, 0.05f, 0f);
            }

            return desired;
        }

        private void OnWaveCompleted(int clearedWaveNumber)
        {
            if (_waveManager != null && _waveManager.Config != null && _waveManager.Config.IsBossWave(clearedWaveNumber))
            {
                GrantBossWaveRecruitToken();
            }

            // Sync and heal surviving allies during Intermission
            for (int i = 0; i < _activeAllies.Count; i++)
            {
                AllyActor ally = _activeAllies[i];
                if (ally != null)
                {
                    ally.RallyAndRestoreFullHealth();
                }
            }

            AlliesChanged?.Invoke();
        }

        private void OnWaveStarted(int waveNumber, int totalScheduled)
        {
            for (int i = 0; i < _activeAllies.Count; i++)
            {
                AllyActor ally = _activeAllies[i];
                if (ally != null)
                {
                    ally.RallyAndRestoreFullHealth();
                }
            }

            AlliesChanged?.Invoke();
        }

        private void ClearAllAllies()
        {
            for (int i = 0; i < _activeAllies.Count; i++)
            {
                AllyActor ally = _activeAllies[i];
                if (ally != null)
                {
                    if (Application.isPlaying) Destroy(ally.gameObject);
                    else DestroyImmediate(ally.gameObject);
                }
            }

            _activeAllies.Clear();
        }

        private Material GetOrCreatePaletteMaterial(Texture2D texture)
        {
            if (_cachedPaletteMaterial != null)
            {
                return _cachedPaletteMaterial;
            }

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit")
                               ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                               ?? Shader.Find("Standard");
            if (litShader == null)
            {
                return null;
            }

            _cachedPaletteMaterial = new Material(litShader)
            {
                name = $"AllyPalette_{texture.name}",
                mainTexture = texture,
                color = Color.white
            };

            if (_cachedPaletteMaterial.HasProperty("_BaseMap")) _cachedPaletteMaterial.SetTexture("_BaseMap", texture);
            if (_cachedPaletteMaterial.HasProperty("_MainTex")) _cachedPaletteMaterial.SetTexture("_MainTex", texture);
            if (_cachedPaletteMaterial.HasProperty("_BaseColor")) _cachedPaletteMaterial.SetColor("_BaseColor", Color.white);
            if (_cachedPaletteMaterial.HasProperty("_Color")) _cachedPaletteMaterial.SetColor("_Color", Color.white);
            if (_cachedPaletteMaterial.HasProperty("_Smoothness")) _cachedPaletteMaterial.SetFloat("_Smoothness", 0.14f);
            return _cachedPaletteMaterial;
        }

        private Material GetOrCreateAuraMaterial()
        {
            if (_cachedAuraMaterial != null)
            {
                return _cachedAuraMaterial;
            }

            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit")
                                 ?? Shader.Find("Unlit/Color")
                                 ?? Shader.Find("Standard");
            if (unlitShader == null)
            {
                return null;
            }

            Color allyGold = new Color(0.28f, 0.86f, 0.62f, 0.85f);
            _cachedAuraMaterial = new Material(unlitShader)
            {
                name = "AllyCrestRingMat",
                color = allyGold
            };

            if (_cachedAuraMaterial.HasProperty("_BaseColor")) _cachedAuraMaterial.SetColor("_BaseColor", allyGold);
            if (_cachedAuraMaterial.HasProperty("_Color")) _cachedAuraMaterial.SetColor("_Color", allyGold);
            return _cachedAuraMaterial;
        }

        private void Unsubscribe()
        {
            if (_waveManager != null)
            {
                _waveManager.WaveCompleted -= OnWaveCompleted;
                _waveManager.WaveStarted -= OnWaveStarted;
            }
        }

        private static void DestroyMaterialSafe(Material mat)
        {
            if (mat == null) return;
            if (Application.isPlaying) Destroy(mat);
            else DestroyImmediate(mat);
        }
    }
}
