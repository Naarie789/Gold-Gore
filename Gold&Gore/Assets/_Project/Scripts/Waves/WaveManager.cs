using System;
using System.Collections.Generic;
using GoldAndGore.Combat;
using GoldAndGore.Core;
using GoldAndGore.Economy;
using GoldAndGore.Enemies;
using GoldAndGore.Enemies.AI;
using UnityEngine;
using UnityEngine.AI;

namespace GoldAndGore.Waves
{
    /// <summary>
    /// Controls the 100-wave survival loop, enemy spawn scheduling, simultaneous alive limits,
    /// active/pending enemy tracking, intermission gambling transitions, and Wave 100 victory.
    /// </summary>
    public sealed class WaveManager : MonoBehaviour
    {
        [Header("Configuration")]
        [SerializeField]
        private WaveProgressionConfig _config;

        [SerializeField]
        private EnemyDefinition _fallbackEnemyDefinition;

        [Header("Arena Spawn Points")]
        [SerializeField]
        private Transform[] _spawnPoints;

        [SerializeField]
        private float _fallbackSpawnRadius = 14f;

        [Header("Dependencies")]
        [SerializeField]
        private RunStateController _runStateController;

        [SerializeField]
        private Transform _playerTransform;

        private readonly List<EnemyDefinition> _waveBuildBuffer = new List<EnemyDefinition>(256);
        private readonly Queue<EnemyDefinition> _pendingSpawns = new Queue<EnemyDefinition>(256);
        private readonly HashSet<EnemyActor> _activeLivingEnemies = new HashSet<EnemyActor>();
        private readonly List<EnemyActor> _cleanupBuffer = new List<EnemyActor>(64);
        private NavMeshPath _reusableSpawnVerifyPath;

        private EnemyPool _enemyPool;
        private EnemyCombatDirector _combatDirector;
        private IDamageable _playerDamageable;
        private IGoldWallet _goldWallet;
        private IRandomSource _random;
        private DamageCalculator _damageCalculator;

        private WaveProgressionState _currentState = WaveProgressionState.WaitingToStart;
        private EnemyWaveScaleMultipliers _currentWaveScaling = EnemyWaveScaleMultipliers.WaveOne;
        private int _currentWaveNumber;
        private int _totalWaveEnemiesScheduled;
        private int _killedThisWaveCount;
        private int _waveGenerationId;
        private float _stateTimer;
        private float _spawnTimer;
        private float _currentSpawnInterval;
        private int _nextSpawnPointIndex;
        private bool _isInitialized;

        public WaveProgressionConfig Config => _config;
        public WaveProgressionState CurrentState => _currentState;
        public int CurrentWaveNumber => _currentWaveNumber;
        public int TotalWaves => _config != null ? _config.TotalWaves : WaveProgressionConfig.RequiredTotalWaves;
        public int PendingSpawnCount => _pendingSpawns.Count;
        public int ActiveLivingEnemyCount => _activeLivingEnemies.Count;
        public IReadOnlyCollection<EnemyActor> ActiveLivingEnemies => _activeLivingEnemies;
        public int RemainingWaveEnemyCount => _pendingSpawns.Count + _activeLivingEnemies.Count;
        public int TotalWaveEnemiesScheduled => _totalWaveEnemiesScheduled;
        public int KilledThisWaveCount => _killedThisWaveCount;
        public EnemyWaveScaleMultipliers CurrentWaveScaling => _currentWaveScaling;
        public EnemyCombatDirector CombatDirector => _combatDirector;

        public event Action<int, WaveProgressionState> WaveStateChanged;
        public event Action<int, int> WaveStarted;
        public event Action<EnemyActor> EnemySpawned;
        public event Action<EnemyActor, int> EnemyKilledInWave;
        public event Action<int> WaveCompleted;
        public event Action<int> IntermissionStarted;
        public event Action AllWavesVictory;

        private void OnDestroy()
        {
            DespawnAllActiveEnemies();
            _enemyPool?.ClearAndDestroyAll();
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        public void Initialize(
            WaveProgressionConfig config,
            Transform playerTransform,
            IDamageable playerDamageable,
            IGoldWallet goldWallet,
            RunStateController runStateController = null,
            EnemyPool enemyPool = null,
            IRandomSource randomSource = null,
            EnemyDefinition fallbackEnemyDefinition = null,
            Transform[] spawnPoints = null,
            EnemyCombatDirector combatDirector = null)
        {
            _config = config != null ? config : (_config != null ? _config : WaveProgressionConfig.CreateRuntimeDefault(fallbackEnemyDefinition));
            _fallbackEnemyDefinition = fallbackEnemyDefinition != null
                ? fallbackEnemyDefinition
                : (_fallbackEnemyDefinition != null ? _fallbackEnemyDefinition : EnemyDefinition.CreateRuntimeDefault());

            _playerTransform = playerTransform != null ? playerTransform : _playerTransform;
            _playerDamageable = playerDamageable;
            _goldWallet = goldWallet;
            _runStateController = runStateController != null ? runStateController : _runStateController;
            _enemyPool = enemyPool ?? new EnemyPool(transform);
            _combatDirector = combatDirector;
            _random = randomSource ?? new SystemRandomSource();
            _damageCalculator = new DamageCalculator(_random);

            if (spawnPoints != null && spawnPoints.Length > 0)
            {
                _spawnPoints = spawnPoints;
            }

            DespawnAllActiveEnemies();
            _pendingSpawns.Clear();
            _currentWaveNumber = 0;
            _totalWaveEnemiesScheduled = 0;
            _killedThisWaveCount = 0;
            _stateTimer = 0f;
            _spawnTimer = 0f;
            _currentState = WaveProgressionState.WaitingToStart;
            _isInitialized = true;
        }

        /// <summary>
        /// Starts Wave 1 from <see cref="WaveProgressionState.WaitingToStart"/>.
        /// </summary>
        public bool StartRun()
        {
            if (!_isInitialized)
            {
                Initialize(_config, _playerTransform, _playerDamageable, _goldWallet, _runStateController);
            }

            return StartWave(1);
        }

        /// <summary>
        /// Called by the Intermission gambling menu "Next Wave" button to begin the next wave.
        /// </summary>
        public bool StartNextWaveFromIntermission()
        {
            if (!_isInitialized || _currentState != WaveProgressionState.Intermission)
            {
                return false;
            }

            if (_currentWaveNumber >= TotalWaves)
            {
                return false;
            }

            return StartWave(_currentWaveNumber + 1);
        }

        /// <summary>
        /// Restores the wave manager directly into the Intermission checkpoint following <paramref name="clearedWaveNumber"/>,
        /// allowing a loaded save to immediately gamble, visit the armory, or launch the next wave.
        /// </summary>
        public bool RestoreToIntermissionAfterWave(int clearedWaveNumber)
        {
            if (!_isInitialized)
            {
                return false;
            }

            int safeWave = Mathf.Clamp(clearedWaveNumber, 1, Mathf.Max(1, TotalWaves - 1));
            DespawnAllActiveEnemies();
            _pendingSpawns.Clear();
            _waveGenerationId++;
            _currentWaveNumber = safeWave;
            _currentWaveScaling = _config.GetScalingForWave(safeWave);
            _currentSpawnInterval = _config.GetSpawnIntervalForWave(safeWave);
            _totalWaveEnemiesScheduled = 0;
            _killedThisWaveCount = 0;
            _stateTimer = 0f;
            _spawnTimer = 0f;

            SetWaveState(WaveProgressionState.Intermission);
            _runStateController?.ResetRun(RunState.Intermission);
            IntermissionStarted?.Invoke(_currentWaveNumber);
            return true;
        }

        public bool StartWave(int waveNumber)
        {
            if (!_isInitialized)
            {
                return false;
            }

            if (waveNumber < 1 || waveNumber > TotalWaves)
            {
                return false;
            }

            if (_playerDamageable != null && !_playerDamageable.IsAlive)
            {
                return false;
            }

            if (_runStateController != null && _runStateController.IsRunEnded)
            {
                return false;
            }

            DespawnAllActiveEnemies();
            _pendingSpawns.Clear();
            _combatDirector?.ResetForNewWave(waveNumber);

            _waveGenerationId++;
            _currentWaveNumber = waveNumber;
            _currentWaveScaling = _config.GetScalingForWave(waveNumber);
            _currentSpawnInterval = _config.GetSpawnIntervalForWave(waveNumber);

            _config.BuildWaveSpawnList(waveNumber, _waveBuildBuffer, _fallbackEnemyDefinition, _random);
            for (int i = 0; i < _waveBuildBuffer.Count; i++)
            {
                _pendingSpawns.Enqueue(_waveBuildBuffer[i]);
            }

            _totalWaveEnemiesScheduled = _pendingSpawns.Count;
            _killedThisWaveCount = 0;
            _stateTimer = 0f;
            _spawnTimer = 0f;

            _runStateController?.TrySetState(RunState.Playing);

            SetWaveState(WaveProgressionState.Preparing);
            WaveStarted?.Invoke(_currentWaveNumber, _totalWaveEnemiesScheduled);

            if (_config.PreparationDurationSeconds <= 0f)
            {
                SetWaveState(WaveProgressionState.Spawning);
            }

            return true;
        }

        public void Tick(float deltaTime)
        {
            if (!_isInitialized || deltaTime <= 0f)
            {
                return;
            }

            if (_currentState == WaveProgressionState.WaitingToStart ||
                _currentState == WaveProgressionState.Finished)
            {
                return;
            }

            if (_runStateController != null &&
                (_runStateController.CurrentState == RunState.Paused || _runStateController.IsRunEnded))
            {
                return;
            }

            if (_playerDamageable != null && !_playerDamageable.IsAlive)
            {
                return;
            }

            switch (_currentState)
            {
                case WaveProgressionState.Preparing:
                    _stateTimer += deltaTime;
                    if (_stateTimer >= _config.PreparationDurationSeconds)
                    {
                        _stateTimer = 0f;
                        _spawnTimer = _currentSpawnInterval; // Spawn first enemy immediately on entering Spawning
                        SetWaveState(WaveProgressionState.Spawning);
                    }
                    break;

                case WaveProgressionState.Spawning:
                    TickSpawningState(deltaTime);
                    break;

                case WaveProgressionState.InProgress:
                    CheckForWaveClearTransition();
                    break;

                case WaveProgressionState.Completing:
                    _stateTimer += deltaTime;
                    if (_stateTimer >= _config.CompletionDelaySeconds)
                    {
                        FinalizeWaveCompletion();
                    }
                    break;

                case WaveProgressionState.Intermission:
                    if (_config.AutoAdvanceFromIntermission)
                    {
                        _stateTimer += deltaTime;
                        if (_stateTimer >= _config.AutoIntermissionDurationSeconds)
                        {
                            StartNextWaveFromIntermission();
                        }
                    }
                    break;
            }
        }

        /// <summary>
        /// Immediately spawns the next pending enemy if capacity and pending queue allow.
        /// </summary>
        public EnemyActor TrySpawnNextPendingEnemy()
        {
            if (_pendingSpawns.Count == 0)
            {
                return null;
            }

            if (_activeLivingEnemies.Count >= _config.MaxSimultaneousAliveEnemies)
            {
                return null;
            }

            EnemyDefinition nextDef = _pendingSpawns.Dequeue();
            GetNextSpawnTransform(out Vector3 spawnPos, out Quaternion spawnRot);

            EnemyActor enemy = _enemyPool.Acquire(nextDef, spawnPos, spawnRot);
            enemy.ConfirmedDeath -= OnEnemyConfirmedDeath;
            enemy.Despawned -= OnEnemyDespawned;

            enemy.InitializeForSpawn(
                definition: nextDef,
                waveScaling: _currentWaveScaling,
                targetTransform: _playerTransform,
                targetDamageable: _playerDamageable,
                goldWallet: _goldWallet,
                runStateProvider: _runStateController,
                damageCalculator: _damageCalculator,
                spawnGenerationId: _waveGenerationId,
                combatDirector: _combatDirector);

            enemy.ConfirmedDeath += OnEnemyConfirmedDeath;
            enemy.Despawned += OnEnemyDespawned;

            _activeLivingEnemies.Add(enemy);
            EnemySpawned?.Invoke(enemy);

            if (_pendingSpawns.Count == 0 && _currentState == WaveProgressionState.Spawning)
            {
                SetWaveState(WaveProgressionState.InProgress);
            }

            return enemy;
        }

        public void DespawnAllActiveEnemies()
        {
            if (_activeLivingEnemies.Count == 0)
            {
                return;
            }

            _cleanupBuffer.Clear();
            foreach (EnemyActor enemy in _activeLivingEnemies)
            {
                _cleanupBuffer.Add(enemy);
            }

            _activeLivingEnemies.Clear();

            for (int i = 0; i < _cleanupBuffer.Count; i++)
            {
                EnemyActor enemy = _cleanupBuffer[i];
                if (enemy == null)
                {
                    continue;
                }

                enemy.ConfirmedDeath -= OnEnemyConfirmedDeath;
                enemy.Despawned -= OnEnemyDespawned;
                enemy.DespawnToPool();
                _enemyPool?.Release(enemy);
            }

            _cleanupBuffer.Clear();
        }

        private void TickSpawningState(float deltaTime)
        {
            _spawnTimer += deltaTime;

            while (_pendingSpawns.Count > 0 &&
                   _activeLivingEnemies.Count < _config.MaxSimultaneousAliveEnemies &&
                   _spawnTimer >= _currentSpawnInterval)
            {
                _spawnTimer -= _currentSpawnInterval;
                TrySpawnNextPendingEnemy();
            }

            CheckForWaveClearTransition();
        }

        private void CheckForWaveClearTransition()
        {
            // A wave CANNOT finish while either pending spawns or living enemies remain
            if (_pendingSpawns.Count == 0 && _activeLivingEnemies.Count == 0)
            {
                _stateTimer = 0f;
                SetWaveState(WaveProgressionState.Completing);
                if (_config.CompletionDelaySeconds <= 0f)
                {
                    FinalizeWaveCompletion();
                }
            }
        }

        private void FinalizeWaveCompletion()
        {
            if (_pendingSpawns.Count > 0 || _activeLivingEnemies.Count > 0)
            {
                return;
            }

            WaveCompleted?.Invoke(_currentWaveNumber);

            if (_currentWaveNumber >= TotalWaves)
            {
                SetWaveState(WaveProgressionState.Finished);
                _runStateController?.TrySetState(RunState.Victory);
                AllWavesVictory?.Invoke();
                return;
            }

            _stateTimer = 0f;
            SetWaveState(WaveProgressionState.Intermission);
            _runStateController?.TrySetState(RunState.Intermission);
            IntermissionStarted?.Invoke(_currentWaveNumber);
        }

        private void OnEnemyConfirmedDeath(EnemyActor enemy)
        {
            if (enemy == null)
            {
                return;
            }

            enemy.ConfirmedDeath -= OnEnemyConfirmedDeath;
            enemy.Despawned -= OnEnemyDespawned;

            // Prevent callbacks from stale wave generations from affecting the current wave
            if (enemy.SpawnGenerationId != _waveGenerationId)
            {
                _enemyPool?.Release(enemy);
                return;
            }

            if (_activeLivingEnemies.Remove(enemy))
            {
                _killedThisWaveCount++;
                EnemyKilledInWave?.Invoke(enemy, RemainingWaveEnemyCount);
            }

            _enemyPool?.Release(enemy);

            if (_currentState == WaveProgressionState.Spawning || _currentState == WaveProgressionState.InProgress)
            {
                CheckForWaveClearTransition();
            }
        }

        private void OnEnemyDespawned(EnemyActor enemy)
        {
            if (enemy == null)
            {
                return;
            }

            enemy.ConfirmedDeath -= OnEnemyConfirmedDeath;
            enemy.Despawned -= OnEnemyDespawned;

            if (enemy.SpawnGenerationId == _waveGenerationId)
            {
                _activeLivingEnemies.Remove(enemy);
            }
        }

        private void GetNextSpawnTransform(out Vector3 position, out Quaternion rotation)
        {
            Vector3 center = _playerTransform != null ? _playerTransform.position : transform.position;

            if (_spawnPoints != null && _spawnPoints.Length > 0)
            {
                for (int i = 0; i < _spawnPoints.Length; i++)
                {
                    int idx = (_nextSpawnPointIndex + i) % _spawnPoints.Length;
                    Transform pt = _spawnPoints[idx];
                    if (pt != null)
                    {
                        _nextSpawnPointIndex = (idx + 1) % _spawnPoints.Length;
                        position = SnapToValidGroundPosition(pt.position, center);
                        Vector3 lookDir = center - position;
                        lookDir.y = 0f;
                        rotation = lookDir.sqrMagnitude > 0.001f
                            ? Quaternion.LookRotation(lookDir.normalized, Vector3.up)
                            : pt.rotation;
                        return;
                    }
                }
            }

            float angleRadians = (_nextSpawnPointIndex * 137.5f) * Mathf.Deg2Rad;
            _nextSpawnPointIndex++;

            Vector3 offset = new Vector3(Mathf.Cos(angleRadians), 0f, Mathf.Sin(angleRadians)) * Mathf.Max(2f, _fallbackSpawnRadius);
            position = SnapToValidGroundPosition(center + offset, center);
            Vector3 toCenter = center - position;
            toCenter.y = 0f;
            rotation = toCenter.sqrMagnitude > 0.001f ? Quaternion.LookRotation(toCenter.normalized, Vector3.up) : Quaternion.identity;
        }

        private Vector3 SnapToValidGroundPosition(Vector3 candidate, Vector3 fallbackCenter)
        {
            bool hasPlayerNavMesh = NavMesh.SamplePosition(fallbackCenter, out NavMeshHit playerNavHit, 10f, NavMesh.AllAreas);
            NavMeshPath verifyPath = null;
            if (hasPlayerNavMesh)
            {
                if (_reusableSpawnVerifyPath == null)
                {
                    _reusableSpawnVerifyPath = new NavMeshPath();
                }

                verifyPath = _reusableSpawnVerifyPath;
            }

            // Probe candidate and angular alternatives to find a reachable NavMesh / ground position
            for (int attempt = 0; attempt < 8; attempt++)
            {
                Vector3 testPos = candidate;
                if (attempt > 0)
                {
                    Vector3 offsetFromCenter = candidate - fallbackCenter;
                    offsetFromCenter.y = 0f;
                    if (offsetFromCenter.sqrMagnitude < 1f)
                    {
                        offsetFromCenter = new Vector3(12f, 0f, 0f);
                    }

                    float angleOffset = attempt * 40f * (attempt % 2 == 0 ? 1f : -1f);
                    testPos = fallbackCenter + (Quaternion.Euler(0f, angleOffset, 0f) * offsetFromCenter);
                }

                // Prefer a point on the baked NavMesh that has a valid path to the player
                if (hasPlayerNavMesh && NavMesh.SamplePosition(testPos, out NavMeshHit spawnNavHit, 10f, NavMesh.AllAreas))
                {
                    if (NavMesh.CalculatePath(spawnNavHit.position, playerNavHit.position, NavMesh.AllAreas, verifyPath) &&
                        verifyPath.status == NavMeshPathStatus.PathComplete)
                    {
                        return spawnNavHit.position;
                    }
                }

                Vector3 rayStart = new Vector3(testPos.x, Mathf.Max(testPos.y, fallbackCenter.y) + 45f, testPos.z);
                if (Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit, 120f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.normal.y >= 0.55f)
                    {
                        if (hasPlayerNavMesh && NavMesh.SamplePosition(hit.point, out NavMeshHit groundNavHit, 4f, NavMesh.AllAreas))
                        {
                            return groundNavHit.position;
                        }

                        return hit.point + new Vector3(0f, 0.05f, 0f);
                    }
                }
                else if (attempt == 0 && !hasPlayerNavMesh)
                {
                    // No colliders or NavMesh in scene (e.g. unit test environment) -> return original candidate directly
                    return candidate;
                }
            }

            return candidate;
        }

        private void SetWaveState(WaveProgressionState nextState)
        {
            if (_currentState == nextState)
            {
                return;
            }

            _currentState = nextState;
            WaveStateChanged?.Invoke(_currentWaveNumber, _currentState);
        }
    }
}
