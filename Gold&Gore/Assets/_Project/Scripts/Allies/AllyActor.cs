using System;
using System.Collections.Generic;
using GoldAndGore.Combat;
using GoldAndGore.Core;
using GoldAndGore.Enemies;
using GoldAndGore.Presentation;
using GoldAndGore.Stats;
using GoldAndGore.Waves;
using UnityEngine;
using UnityEngine.AI;

namespace GoldAndGore.Allies
{
    public enum AllyAIState
    {
        Idle = 0,
        FollowPlayer = 1,
        MoveToEnemy = 2,
        AttackWindup = 3,
        AttackActive = 4,
        AttackRecover = 5,
        Dead = 6
    }

    /// <summary>
    /// Sworn medieval companion recruited after clearing a Boss Wave.
    /// Follows the player in formation, avoids obstacles via <see cref="NavMeshAgent"/> plus multi-ray
    /// <see cref="Physics.SphereCast"/> fallback steering, engages hostile enemies within protect/attack range,
    /// and automatically upgrades its stats and 3D weapon whenever the player's stats or weapon upgrade.
    /// </summary>
    [RequireComponent(typeof(HealthComponent))]
    public sealed class AllyActor : MonoBehaviour
    {
        private const float NavMeshPathRefreshInterval = 0.15f;
        private const float TargetScanInterval = 0.18f;
        private const float ObstacleLookaheadDistance = 2.25f;
        private const float ObstacleProbeHeightOffset = 0.85f;
        private const float ObstacleProbeRadius = 0.32f;
        private const float GravityAcceleration = -20f;
        private const float TurnSpeedDegreesPerSecond = 540f;

        private static readonly float[] AvoidanceCandidateAngles =
        {
            0f, 30f, -30f, 60f, -60f, 90f, -90f, 125f, -125f
        };

        [Header("Follow & Protect Tuning")]
        [SerializeField] [Min(1f)] private float _followDistance = 3.2f;
        [SerializeField] [Min(0.5f)] private float _followStopDistance = 2.1f;
        [SerializeField] [Min(4f)] private float _protectRangeFromPlayer = 12.5f;
        [SerializeField] [Min(4f)] private float _selfDetectionRange = 10.5f;
        [SerializeField] [Min(8f)] private float _maxLeashDistanceFromPlayer = 20.0f;
        [SerializeField] [Min(12f)] private float _teleportCatchupDistance = 28.0f;
        [SerializeField] [Min(1.2f)] private float _baseAttackRange = 2.35f;
        [SerializeField] private bool _enableObstacleAvoidance = true;

        private AllyStatMirror _statMirror;
        private HealthComponent _health;
        private NavMeshAgent _navAgent;
        private CharacterController _characterController;
        private CharacterAnimatorBridge _animatorBridge;
        private DamageCalculator _damageCalculator;
        private IRunStateProvider _runStateProvider;
        private PlayerWeaponInventory _playerWeaponInventory;
        private WaveManager _waveManager;

        private Transform _playerTransform;
        private Transform _weaponMountTransform;
        private GameObject _spawnedWeaponVisual;
        private WeaponInstance _syncedWeapon;
        private EnemyActor _currentEnemyTarget;

        private string _displayName = "Sworn Vanguard";
        private int _formationIndex;
        private AllyAIState _currentState = AllyAIState.Idle;
        private Vector3 _smoothedMoveDirection = Vector3.forward;
        private Vector3 _lastRecordedPosition;
        private float _stuckTimer;
        private float _offMeshBridgeTimer;
        private float _verticalVelocity;
        private float _stateTimer;
        private float _navPathTimer;
        private float _targetScanTimer;
        private bool _hasDealtDamageThisSwing;
        private bool _isInitialized;

        public string DisplayName => _displayName;
        public IStatProvider Stats => _statMirror;
        public HealthComponent Health => _health;
        public AllyAIState CurrentState => _currentState;
        public WeaponInstance SyncedWeapon => _syncedWeapon;
        public EnemyActor CurrentEnemyTarget => _currentEnemyTarget;
        public bool IsAlive => _health != null && _health.IsAlive && _currentState != AllyAIState.Dead;
        public float ProtectRange => _protectRangeFromPlayer;
        public float EffectiveAttackRange => ComputeEffectiveAttackRange();

        public event Action<AllyActor, WeaponInstance> WeaponSynced;
        public event Action<AllyActor, EnemyActor, DamageResult> EnemyHitByAlly;
        public event Action<AllyActor> AllyDied;

        private void Awake()
        {
            EnsureComponentsCached();
        }

        private void OnDestroy()
        {
            UnsubscribeAll();
            _statMirror?.Dispose();
            DestroyWeaponVisual();
        }

        private void Update()
        {
            TickAI(Time.deltaTime);
        }

        public void Initialize(
            string displayName,
            int formationIndex,
            Transform playerTransform,
            IStatProvider playerStats,
            PlayerWeaponInventory playerWeaponInventory,
            WaveManager waveManager = null,
            IRunStateProvider runStateProvider = null,
            DamageCalculator damageCalculator = null,
            WeaponInstance initialWeapon = null)
        {
            UnsubscribeAll();
            _statMirror?.Dispose();

            EnsureComponentsCached();

            _displayName = string.IsNullOrWhiteSpace(displayName) ? "Sworn Vanguard" : displayName;
            _formationIndex = Mathf.Max(0, formationIndex);
            _playerTransform = playerTransform;
            _playerWeaponInventory = playerWeaponInventory;
            _waveManager = waveManager;
            _runStateProvider = runStateProvider;
            _damageCalculator = damageCalculator ?? new DamageCalculator();

            // Always enforce strictly upright rotation
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

            // Mirror player stats live (with slight speed edge so companions keep up during sprints)
            _statMirror = new AllyStatMirror(
                playerStats: playerStats,
                healthScale: 1.0f,
                damageScale: 1.0f,
                armorScale: 1.0f,
                moveSpeedScale: 1.08f,
                attackSpeedScale: 1.0f);

            _health.Team = CombatTeam.Player;
            _health.Died -= OnHealthDied;
            _health.Initialize(_statMirror, _runStateProvider, healOnMaxHealthIncrease: true);
            _health.Died += OnHealthDied;

            if (_playerWeaponInventory != null)
            {
                _playerWeaponInventory.WeaponEquipped += OnPlayerWeaponEquipped;
                _playerWeaponInventory.WeaponUnlocked += OnPlayerWeaponUnlocked;
            }

            WeaponInstance weaponToMirror = initialWeapon
                ?? _playerWeaponInventory?.EquippedWeapon
                ?? new WeaponInstance(WeaponDefinition.CreateRuntimeDefault("Knight's Longsword", 15f), level: 1, acquiredWave: 1);
            SyncWeaponFromPlayer(weaponToMirror);

            _currentEnemyTarget = null;
            _hasDealtDamageThisSwing = false;
            _stateTimer = 0f;
            _navPathTimer = 0f;
            _targetScanTimer = 0f;
            _stuckTimer = 0f;
            _offMeshBridgeTimer = 0f;
            _verticalVelocity = 0f;
            _lastRecordedPosition = transform.position;
            _smoothedMoveDirection = transform.forward.sqrMagnitude > 0.01f ? transform.forward : Vector3.forward;

            if (_animatorBridge != null)
            {
                _animatorBridge.Initialize(health: _health, allyActor: this);
            }

            BindAndWarpNavAgent();
            _currentState = AllyAIState.FollowPlayer;
            _isInitialized = true;
        }

        /// <summary>
        /// Immediately mirrors <paramref name="playerWeapon"/> (stats, level, reach, cadence, and 3D held visual).
        /// </summary>
        public void SyncWeaponFromPlayer(WeaponInstance playerWeapon)
        {
            if (playerWeapon == null || playerWeapon.Definition == null)
            {
                return;
            }

            _syncedWeapon = new WeaponInstance(
                playerWeapon.Definition,
                level: playerWeapon.Level,
                acquiredWave: playerWeapon.AcquiredWave);

            RebuildHeldWeaponVisual();
            WeaponSynced?.Invoke(this, _syncedWeapon);
        }

        /// <summary>
        /// Forces a full stat &amp; weapon resync from the player (e.g., after loading a save or recruiting).
        /// </summary>
        public void SyncAllWithPlayer()
        {
            _statMirror?.SyncAllFromPlayer();
            if (_playerWeaponInventory != null && _playerWeaponInventory.EquippedWeapon != null)
            {
                SyncWeaponFromPlayer(_playerWeaponInventory.EquippedWeapon);
            }
        }

        /// <summary>
        /// Restores this ally to full health (and revives them near the player if downed during the prior wave).
        /// </summary>
        public void RallyAndRestoreFullHealth()
        {
            if (!_isInitialized)
            {
                return;
            }

            _statMirror?.SyncAllFromPlayer();
            _currentEnemyTarget = null;
            _hasDealtDamageThisSwing = false;
            _stateTimer = 0f;

            bool wasDead = !IsAlive;
            _health.ResetHealth();

            if (wasDead && _animatorBridge != null)
            {
                _animatorBridge.ResetPresentationForPool();
                _animatorBridge.Initialize(health: _health, allyActor: this);
            }

            if (_playerTransform != null)
            {
                Vector3 rallyPos = ComputeDesiredFormationPosition();
                WarpToPosition(rallyPos);
            }

            _currentState = AllyAIState.FollowPlayer;
        }

        /// <summary>
        /// Assigns an explicit enemy target (useful for direct commands or deterministic EditMode tests).
        /// </summary>
        public void SetEnemyTarget(EnemyActor enemy)
        {
            _currentEnemyTarget = enemy != null && enemy.IsAlive ? enemy : null;
        }

        /// <summary>
        /// Advances the ally AI state machine by <paramref name="deltaTime"/> seconds.
        /// </summary>
        public void TickAI(float deltaTime)
        {
            if (!_isInitialized || deltaTime <= 0f || _currentState == AllyAIState.Dead)
            {
                return;
            }

            if (_runStateProvider != null && !_runStateProvider.IsGameplayActive)
            {
                StopNavigation();
                return;
            }

            if (!_health.IsAlive)
            {
                _currentState = AllyAIState.Dead;
                StopNavigation();
                return;
            }

            // Catch-up teleport if the player dashed/ran far across the village
            if (_playerTransform != null)
            {
                Vector3 toPlayer = _playerTransform.position - transform.position;
                toPlayer.y = 0f;
                if (toPlayer.magnitude > _teleportCatchupDistance)
                {
                    _currentEnemyTarget = null;
                    WarpToPosition(ComputeDesiredFormationPosition());
                    _currentState = AllyAIState.FollowPlayer;
                    return;
                }
            }

            // Periodically scan for threats inside protect/detection range
            _targetScanTimer -= deltaTime;
            if (_targetScanTimer <= 0f || !IsTargetStillValid(_currentEnemyTarget))
            {
                _targetScanTimer = TargetScanInterval;
                if (_currentState == AllyAIState.Idle ||
                    _currentState == AllyAIState.FollowPlayer ||
                    _currentState == AllyAIState.MoveToEnemy)
                {
                    _currentEnemyTarget = FindBestEnemyInProtectRange();
                }
            }

            switch (_currentState)
            {
                case AllyAIState.Idle:
                case AllyAIState.FollowPlayer:
                    TickFollowPlayerState(deltaTime);
                    break;

                case AllyAIState.MoveToEnemy:
                    TickMoveToEnemyState(deltaTime);
                    break;

                case AllyAIState.AttackWindup:
                    TickAttackWindupState(deltaTime);
                    break;

                case AllyAIState.AttackActive:
                    TickAttackActiveState(deltaTime);
                    break;

                case AllyAIState.AttackRecover:
                    TickAttackRecoverState(deltaTime);
                    break;
            }
        }

        /// <summary>
        /// Probes forward and fan angles around <paramref name="desiredDirection"/> to steer cleanly
        /// around walls, fences, and props when moving off-NavMesh or without a baked NavMesh.
        /// </summary>
        public Vector3 ComputeObstacleAvoidanceDirection(Vector3 desiredDirection)
        {
            Vector3 probeOrigin = transform.position + (Vector3.up * ObstacleProbeHeightOffset);
            Transform selfRoot = transform.root;

            if (!IsDirectionBlockedByObstacle(probeOrigin, desiredDirection, ObstacleLookaheadDistance, selfRoot))
            {
                return desiredDirection;
            }

            Vector3 bestDirection = desiredDirection;
            float bestClearDistance = -1f;

            for (int i = 1; i < AvoidanceCandidateAngles.Length; i++)
            {
                float angle = AvoidanceCandidateAngles[i];
                Vector3 candidateDir = Quaternion.Euler(0f, angle, 0f) * desiredDirection;
                if (!IsDirectionBlockedByObstacle(probeOrigin, candidateDir, ObstacleLookaheadDistance, selfRoot, out float hitDist))
                {
                    return candidateDir;
                }

                if (hitDist > bestClearDistance)
                {
                    bestClearDistance = hitDist;
                    bestDirection = candidateDir;
                }
            }

            return bestDirection;
        }

        private void TickFollowPlayerState(float deltaTime)
        {
            if (IsTargetStillValid(_currentEnemyTarget))
            {
                _currentState = AllyAIState.MoveToEnemy;
                TickMoveToEnemyState(deltaTime);
                return;
            }

            if (_playerTransform == null)
            {
                StopNavigation();
                _currentState = AllyAIState.Idle;
                return;
            }

            Vector3 formationTarget = ComputeDesiredFormationPosition();
            Vector3 toFormation = formationTarget - transform.position;
            Vector3 flatToFormation = new Vector3(toFormation.x, 0f, toFormation.z);
            float distToFormation = flatToFormation.magnitude;

            Vector3 toPlayer = _playerTransform.position - transform.position;
            toPlayer.y = 0f;
            float distToPlayer = toPlayer.magnitude;

            if (distToFormation <= 0.75f || (distToPlayer <= _followStopDistance && distToFormation <= _followDistance))
            {
                StopNavigation();
                _currentState = AllyAIState.Idle;
                // Face the same forward direction as the player while standing guard
                Vector3 watchDir = _playerTransform.forward;
                watchDir.y = 0f;
                if (watchDir.sqrMagnitude > 0.01f)
                {
                    RotateTowardsHorizontal(watchDir, deltaTime);
                }
                return;
            }

            _currentState = AllyAIState.FollowPlayer;
            float moveSpeed = _statMirror != null ? _statMirror.GetValue(StatType.MovementSpeed) : 5.5f;
            // Boost catchup speed slightly if lagging behind a sprinting player
            if (distToPlayer > _followDistance * 2.2f)
            {
                moveSpeed *= 1.18f;
            }

            NavigateTowardsPosition(formationTarget, stoppingDistance: 0.65f, moveSpeed: moveSpeed, deltaTime: deltaTime);
        }

        private void TickMoveToEnemyState(float deltaTime)
        {
            if (!IsTargetStillValid(_currentEnemyTarget))
            {
                _currentEnemyTarget = FindBestEnemyInProtectRange();
                if (_currentEnemyTarget == null)
                {
                    _currentState = AllyAIState.FollowPlayer;
                    return;
                }
            }

            Vector3 toEnemy = _currentEnemyTarget.transform.position - transform.position;
            Vector3 flatToEnemy = new Vector3(toEnemy.x, 0f, toEnemy.z);
            float flatDistance = flatToEnemy.magnitude;
            float attackRange = ComputeEffectiveAttackRange();

            if (flatDistance <= attackRange && Mathf.Abs(toEnemy.y) <= 2.6f)
            {
                StopNavigation();
                RotateTowardsHorizontal(flatToEnemy, deltaTime);
                _stateTimer = 0f;
                _hasDealtDamageThisSwing = false;
                _currentState = AllyAIState.AttackWindup;
                return;
            }

            float moveSpeed = _statMirror != null ? _statMirror.GetValue(StatType.MovementSpeed) : 5.5f;
            NavigateTowardsPosition(
                _currentEnemyTarget.transform.position,
                stoppingDistance: Mathf.Max(1.1f, attackRange * 0.75f),
                moveSpeed: moveSpeed,
                deltaTime: deltaTime);
        }

        private void TickAttackWindupState(float deltaTime)
        {
            if (!IsTargetStillValid(_currentEnemyTarget))
            {
                _currentEnemyTarget = FindBestEnemyInProtectRange();
                _currentState = _currentEnemyTarget != null ? AllyAIState.MoveToEnemy : AllyAIState.FollowPlayer;
                return;
            }

            Vector3 toEnemy = _currentEnemyTarget.transform.position - transform.position;
            toEnemy.y = 0f;
            RotateTowardsHorizontal(toEnemy, deltaTime);

            float attackSpeed = _statMirror != null ? Mathf.Max(0.1f, _statMirror.GetValue(StatType.AttackSpeed)) : 1f;
            float baseWindup = _syncedWeapon != null && _syncedWeapon.Definition != null
                ? _syncedWeapon.Definition.WindupDuration
                : 0.14f;
            float windupDuration = Mathf.Max(0.05f, baseWindup / attackSpeed);

            _stateTimer += deltaTime;
            if (_stateTimer >= windupDuration)
            {
                _stateTimer -= windupDuration;
                _hasDealtDamageThisSwing = false;
                _currentState = AllyAIState.AttackActive;
                GameAudioPresenter.Instance?.PlaySwordSwing();
            }
        }

        private void TickAttackActiveState(float deltaTime)
        {
            if (!_hasDealtDamageThisSwing && IsTargetStillValid(_currentEnemyTarget))
            {
                Vector3 toEnemy = _currentEnemyTarget.transform.position - transform.position;
                toEnemy.y = 0f;
                float strikeRange = ComputeEffectiveAttackRange() + 0.55f;

                if (toEnemy.magnitude <= strikeRange)
                {
                    _hasDealtDamageThisSwing = true;

                    WeaponAttackModifier weaponMod = _syncedWeapon != null
                        ? _syncedWeapon.ToAttackModifier()
                        : WeaponAttackModifier.Default;

                    DamageResult result = _damageCalculator.ResolveAttack(
                        attackerStats: _statMirror,
                        target: _currentEnemyTarget.Health,
                        attackerHealth: _health,
                        weaponModifier: weaponMod,
                        attackerSource: this);

                    if (result.ActualDamageDealt > 0f)
                    {
                        Vector3 hitPos = _currentEnemyTarget.transform.position + (Vector3.up * 1.05f);
                        CombatVfxSpawner.SpawnBloodHitVfx(hitPos, transform.forward);
                        FloatingDamageNumberSpawner.SpawnDamageNumber(
                            hitPos + (Vector3.up * 0.45f),
                            result.ActualDamageDealt,
                            result.IsCritical);
                        GameAudioPresenter.Instance?.PlayMeleeHitAt(hitPos, result.IsCritical);

                        // Apply light weapon knockback push to enemy
                        if (toEnemy.sqrMagnitude > 0.001f && _currentEnemyTarget.IsAlive)
                        {
                            float knockback = _syncedWeapon != null ? Mathf.Clamp(_syncedWeapon.ScaledKnockbackForce * 0.08f, 0.15f, 0.75f) : 0.25f;
                            NavMeshAgent enemyAgent = _currentEnemyTarget.GetComponent<NavMeshAgent>();
                            Vector3 push = toEnemy.normalized * knockback;
                            if (enemyAgent != null && enemyAgent.enabled && enemyAgent.isOnNavMesh)
                            {
                                enemyAgent.Move(push);
                            }
                            else
                            {
                                _currentEnemyTarget.transform.position += push;
                            }
                        }

                        EnemyHitByAlly?.Invoke(this, _currentEnemyTarget, result);
                    }
                }
            }

            float attackSpeed = _statMirror != null ? Mathf.Max(0.1f, _statMirror.GetValue(StatType.AttackSpeed)) : 1f;
            float baseActive = _syncedWeapon != null && _syncedWeapon.Definition != null
                ? _syncedWeapon.Definition.ActiveDuration
                : 0.15f;
            float activeDuration = Mathf.Max(0.05f, baseActive / attackSpeed);

            _stateTimer += deltaTime;
            if (_stateTimer >= activeDuration)
            {
                _stateTimer -= activeDuration;
                _currentState = AllyAIState.AttackRecover;
            }
        }

        private void TickAttackRecoverState(float deltaTime)
        {
            float attackSpeed = _statMirror != null ? Mathf.Max(0.1f, _statMirror.GetValue(StatType.AttackSpeed)) : 1f;
            float baseRecovery = _syncedWeapon != null && _syncedWeapon.Definition != null
                ? _syncedWeapon.Definition.RecoveryDuration
                : 0.20f;
            float recoveryDuration = Mathf.Max(0.06f, baseRecovery / attackSpeed);

            _stateTimer += deltaTime;
            if (_stateTimer >= recoveryDuration)
            {
                _stateTimer = 0f;
                _hasDealtDamageThisSwing = false;
                _currentState = IsTargetStillValid(_currentEnemyTarget)
                    ? AllyAIState.MoveToEnemy
                    : AllyAIState.FollowPlayer;
            }
        }

        private void NavigateTowardsPosition(Vector3 destination, float stoppingDistance, float moveSpeed, float deltaTime)
        {
            Vector3 toDest = destination - transform.position;
            Vector3 flatToDest = new Vector3(toDest.x, 0f, toDest.z);
            float flatDistance = flatToDest.magnitude;

            if (flatDistance <= 0.01f)
            {
                return;
            }

            // If bridging across a disconnected NavMesh seam/curb, step directly across ground until timer completes
            if (_offMeshBridgeTimer > 0f)
            {
                _offMeshBridgeTimer -= deltaTime;
                MoveDirectlyWithObstacleAvoidanceAndGroundSnap(flatToDest, flatDistance, moveSpeed, deltaTime, snapToGround: true);
                if (_offMeshBridgeTimer <= 0f)
                {
                    BindAndWarpNavAgent();
                }
                return;
            }

            if (CanUseNavAgent())
            {
                _navAgent.speed = moveSpeed;
                _navAgent.stoppingDistance = stoppingDistance;
                _navAgent.updateRotation = false;
                _navAgent.isStopped = false;

                _navPathTimer -= deltaTime;
                if (_navPathTimer <= 0f)
                {
                    _navPathTimer = NavMeshPathRefreshInterval;
                    _navAgent.SetDestination(destination);
                }

                float movedDist = (transform.position - _lastRecordedPosition).magnitude;
                _lastRecordedPosition = transform.position;
                float actualSpeed = deltaTime > 0.0001f ? (movedDist / deltaTime) : moveSpeed;

                bool pathDisconnected = !_navAgent.pathPending &&
                                        (_navAgent.pathStatus == NavMeshPathStatus.PathPartial ||
                                         _navAgent.pathStatus == NavMeshPathStatus.PathInvalid);
                bool reachedPartialEdge = pathDisconnected && _navAgent.remainingDistance <= (stoppingDistance + 0.85f);
                bool physicallyStuck = flatDistance > (stoppingDistance + 0.5f) && actualSpeed < (moveSpeed * 0.15f);

                if (reachedPartialEdge || physicallyStuck)
                {
                    _stuckTimer += deltaTime;
                    if (_stuckTimer >= 0.32f)
                    {
                        _stuckTimer = 0f;
                        _offMeshBridgeTimer = 0.65f;
                        _navAgent.enabled = false;
                        MoveDirectlyWithObstacleAvoidanceAndGroundSnap(flatToDest, flatDistance, moveSpeed, deltaTime, snapToGround: true);
                        return;
                    }
                }
                else
                {
                    _stuckTimer = 0f;
                }

                Vector3 desiredVel = _navAgent.desiredVelocity;
                desiredVel.y = 0f;
                Vector3 lookDir = desiredVel.sqrMagnitude > 0.04f ? desiredVel : flatToDest;
                RotateTowardsHorizontal(lookDir, deltaTime);
            }
            else
            {
                MoveDirectlyWithObstacleAvoidanceAndGroundSnap(flatToDest, flatDistance, moveSpeed, deltaTime, snapToGround: false);
            }
        }

        private void MoveDirectlyWithObstacleAvoidanceAndGroundSnap(
            Vector3 flatToTarget,
            float flatDistance,
            float moveSpeed,
            float deltaTime,
            bool snapToGround)
        {
            if (flatDistance <= 0.001f)
            {
                return;
            }

            Vector3 desiredDir = flatToTarget / flatDistance;
            Vector3 steeredDir = _enableObstacleAvoidance
                ? ComputeObstacleAvoidanceDirection(desiredDir)
                : desiredDir;

            _smoothedMoveDirection = Vector3.Slerp(
                _smoothedMoveDirection,
                steeredDir,
                Mathf.Clamp01(deltaTime * 12f));

            if (_smoothedMoveDirection.sqrMagnitude < 0.001f)
            {
                _smoothedMoveDirection = desiredDir;
            }
            else
            {
                _smoothedMoveDirection.y = 0f;
                _smoothedMoveDirection.Normalize();
            }

            RotateTowardsHorizontal(_smoothedMoveDirection, deltaTime);
            Vector3 horizontalStep = _smoothedMoveDirection * (moveSpeed * deltaTime);

            if (_characterController != null && _characterController.enabled)
            {
                if (_characterController.isGrounded && _verticalVelocity < 0f)
                {
                    _verticalVelocity = -2f;
                }
                else
                {
                    _verticalVelocity += GravityAcceleration * deltaTime;
                }

                _characterController.Move(horizontalStep + (Vector3.up * (_verticalVelocity * deltaTime)));
            }
            else
            {
                Vector3 nextPos = transform.position + horizontalStep;
                if (snapToGround)
                {
                    Vector3 rayOrigin = nextPos + (Vector3.up * 4f);
                    if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit groundHit, 12f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (groundHit.normal.y >= 0.45f && groundHit.collider.transform.root != transform.root)
                        {
                            nextPos.y = Mathf.MoveTowards(transform.position.y, groundHit.point.y, 6f * deltaTime);
                        }
                    }
                }

                transform.position = nextPos;
            }
        }

        private EnemyActor FindBestEnemyInProtectRange()
        {
            EnemyActor bestEnemy = null;
            float bestScore = float.MaxValue;
            Vector3 anchorPos = _playerTransform != null ? _playerTransform.position : transform.position;

            if (_waveManager != null)
            {
                IReadOnlyCollection<EnemyActor> activeEnemies = _waveManager.ActiveLivingEnemies;
                if (activeEnemies != null)
                {
                    foreach (EnemyActor enemy in activeEnemies)
                    {
                        EvaluateCandidateEnemy(enemy, anchorPos, ref bestEnemy, ref bestScore);
                    }

                    return bestEnemy;
                }
            }

            EnemyActor[] sceneEnemies = FindObjectsByType<EnemyActor>();
            for (int i = 0; i < sceneEnemies.Length; i++)
            {
                EvaluateCandidateEnemy(sceneEnemies[i], anchorPos, ref bestEnemy, ref bestScore);
            }

            return bestEnemy;
        }

        private void EvaluateCandidateEnemy(
            EnemyActor candidate,
            Vector3 playerAnchor,
            ref EnemyActor bestEnemy,
            ref float bestScore)
        {
            if (candidate == null || !candidate.gameObject.activeInHierarchy || !candidate.IsAlive)
            {
                return;
            }

            Vector3 enemyPos = candidate.transform.position;
            float distToPlayer = FlatDistance(playerAnchor, enemyPos);
            float distToSelf = FlatDistance(transform.position, enemyPos);

            bool inProtectRange = distToPlayer <= _protectRangeFromPlayer;
            bool inSelfRange = distToSelf <= _selfDetectionRange && distToPlayer <= _maxLeashDistanceFromPlayer;

            if (!inProtectRange && !inSelfRange)
            {
                return;
            }

            // Prioritize enemies closest to the player (bodyguard priority), weighted slightly by self proximity
            float score = (distToPlayer * 0.72f) + (distToSelf * 0.28f);
            if (score < bestScore)
            {
                bestScore = score;
                bestEnemy = candidate;
            }
        }

        private bool IsTargetStillValid(EnemyActor enemy)
        {
            if (enemy == null || !enemy.gameObject.activeInHierarchy || !enemy.IsAlive)
            {
                return false;
            }

            if (_playerTransform != null)
            {
                float distToPlayer = FlatDistance(_playerTransform.position, enemy.transform.position);
                if (distToPlayer > _maxLeashDistanceFromPlayer)
                {
                    return false;
                }
            }

            return true;
        }

        private Vector3 ComputeDesiredFormationPosition()
        {
            if (_playerTransform == null)
            {
                return transform.position;
            }

            // Fan companions neatly behind the player's left and right shoulders
            int ring = _formationIndex / 2;
            float sideSign = (_formationIndex % 2 == 0) ? -1f : 1f;
            float lateralOffset = (2.2f + (ring * 1.4f)) * sideSign;
            float rearOffset = -(1.8f + (ring * 1.6f));

            Vector3 forward = _playerTransform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
            {
                forward = Vector3.forward;
            }
            forward.Normalize();

            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            return _playerTransform.position + (right * lateralOffset) + (forward * rearOffset);
        }

        private float ComputeEffectiveAttackRange()
        {
            if (_syncedWeapon != null && _syncedWeapon.Definition != null)
            {
                float weaponReach = _syncedWeapon.Definition.HitboxLocalOffset.z + (_syncedWeapon.Definition.HitboxBoxSize.z * 0.45f);
                return Mathf.Max(_baseAttackRange, weaponReach + 0.35f);
            }

            return _baseAttackRange;
        }

        private bool IsDirectionBlockedByObstacle(
            Vector3 origin,
            Vector3 direction,
            float distance,
            Transform selfRoot)
        {
            return IsDirectionBlockedByObstacle(origin, direction, distance, selfRoot, out _);
        }

        private bool IsDirectionBlockedByObstacle(
            Vector3 origin,
            Vector3 direction,
            float distance,
            Transform selfRoot,
            out float clearDistance)
        {
            clearDistance = distance;
            if (!Physics.SphereCast(
                    origin,
                    ObstacleProbeRadius,
                    direction,
                    out RaycastHit hit,
                    distance,
                    ~0,
                    QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            if (hit.collider == null || hit.collider.transform.root == selfRoot)
            {
                return false;
            }

            // Do not treat the player or the target enemy as an impenetrable wall obstacle
            if (_playerTransform != null && hit.collider.transform.root == _playerTransform.root)
            {
                return false;
            }

            if (_currentEnemyTarget != null && hit.collider.transform.root == _currentEnemyTarget.transform.root)
            {
                return false;
            }

            if (hit.normal.y > 0.65f)
            {
                return false;
            }

            clearDistance = hit.distance;
            return true;
        }

        private void RebuildHeldWeaponVisual()
        {
            DestroyWeaponVisual();

            if (_syncedWeapon == null || _syncedWeapon.Definition == null || _syncedWeapon.Definition.VisualPrefab == null)
            {
                return;
            }

            Transform mount = ResolveWeaponMountTransform();
            if (mount == null)
            {
                return;
            }

            _spawnedWeaponVisual = Instantiate(_syncedWeapon.Definition.VisualPrefab, mount);
            _spawnedWeaponVisual.name = $"AllyWeapon_{_syncedWeapon.DisplayName}";
            _spawnedWeaponVisual.transform.localPosition = new Vector3(0.02f, 0.04f, 0.04f);
            _spawnedWeaponVisual.transform.localRotation = Quaternion.Euler(78f, 0f, 0f);
            _spawnedWeaponVisual.transform.localScale = Vector3.one * 0.92f;

            Collider[] cols = _spawnedWeaponVisual.GetComponentsInChildren<Collider>(includeInactive: true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null)
                {
                    cols[i].enabled = false;
                }
            }
        }

        private Transform ResolveWeaponMountTransform()
        {
            if (_weaponMountTransform != null)
            {
                return _weaponMountTransform;
            }

            Transform[] all = GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < all.Length; i++)
            {
                string n = all[i].name;
                if (string.Equals(n, "Hand_R", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(n, "hand.r", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(n, "RightHand", StringComparison.OrdinalIgnoreCase))
                {
                    _weaponMountTransform = all[i];
                    return _weaponMountTransform;
                }
            }

            var fallbackSocket = new GameObject("AllyWeaponSocket");
            fallbackSocket.transform.SetParent(transform, worldPositionStays: false);
            fallbackSocket.transform.localPosition = new Vector3(0.38f, 1.02f, 0.32f);
            fallbackSocket.transform.localRotation = Quaternion.identity;
            _weaponMountTransform = fallbackSocket.transform;
            return _weaponMountTransform;
        }

        private void DestroyWeaponVisual()
        {
            if (_spawnedWeaponVisual == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(_spawnedWeaponVisual);
            }
            else
            {
                DestroyImmediate(_spawnedWeaponVisual);
            }

            _spawnedWeaponVisual = null;
        }

        private void RotateTowardsHorizontal(Vector3 flatDirection, float deltaTime)
        {
            flatDirection.y = 0f;
            if (flatDirection.sqrMagnitude < 0.0001f)
            {
                return;
            }

            Quaternion targetRot = Quaternion.LookRotation(flatDirection.normalized, Vector3.up);
            Quaternion currentUpright = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            transform.rotation = Quaternion.RotateTowards(
                currentUpright,
                targetRot,
                TurnSpeedDegreesPerSecond * deltaTime);
        }

        private void OnPlayerWeaponEquipped(WeaponInstance equippedWeapon)
        {
            SyncWeaponFromPlayer(equippedWeapon);
        }

        private void OnPlayerWeaponUnlocked(WeaponInstance unlockedWeapon)
        {
            // Keep synced to the player's currently equipped weapon (or upgrade automatically if no weapon was synced yet)
            if (_syncedWeapon == null && unlockedWeapon != null)
            {
                SyncWeaponFromPlayer(unlockedWeapon);
            }
        }

        private void OnHealthDied(object killer)
        {
            StopNavigation();
            _hasDealtDamageThisSwing = false;
            _currentEnemyTarget = null;
            _currentState = AllyAIState.Dead;
            AllyDied?.Invoke(this);
        }

        private void EnsureComponentsCached()
        {
            if (_health == null)
            {
                _health = GetComponent<HealthComponent>() ?? gameObject.AddComponent<HealthComponent>();
            }

            if (_navAgent == null)
            {
                _navAgent = GetComponent<NavMeshAgent>();
            }

            if (_characterController == null)
            {
                _characterController = GetComponent<CharacterController>();
            }

            if (_animatorBridge == null)
            {
                _animatorBridge = GetComponent<CharacterAnimatorBridge>();
            }
        }

        private void BindAndWarpNavAgent()
        {
            if (_navAgent == null)
            {
                return;
            }

            if (NavMesh.SamplePosition(transform.position, out NavMeshHit navHit, 12f, NavMesh.AllAreas))
            {
                if (_navAgent.enabled)
                {
                    _navAgent.enabled = false;
                }

                transform.position = navHit.position;
                _navAgent.enabled = true;
                _navAgent.Warp(navHit.position);

                if (_navAgent.isOnNavMesh)
                {
                    _navAgent.updateRotation = false;
                    _navAgent.speed = _statMirror != null ? _statMirror.GetValue(StatType.MovementSpeed) : 5.5f;
                    _navAgent.stoppingDistance = 0.8f;
                    _navAgent.isStopped = false;
                }
            }
            else
            {
                _navAgent.enabled = false;
            }
        }

        private void WarpToPosition(Vector3 desiredPosition)
        {
            if (_navAgent != null && NavMesh.SamplePosition(desiredPosition, out NavMeshHit navHit, 10f, NavMesh.AllAreas))
            {
                if (_navAgent.enabled)
                {
                    _navAgent.enabled = false;
                }

                transform.position = navHit.position;
                _navAgent.enabled = true;
                _navAgent.Warp(navHit.position);
                return;
            }

            Vector3 rayStart = desiredPosition + (Vector3.up * 20f);
            if (Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit, 50f, ~0, QueryTriggerInteraction.Ignore) &&
                hit.normal.y >= 0.45f)
            {
                transform.position = hit.point + new Vector3(0f, 0.05f, 0f);
            }
            else
            {
                transform.position = desiredPosition;
            }
        }

        private void StopNavigation()
        {
            if (CanUseNavAgent())
            {
                _navAgent.isStopped = true;
                _navAgent.ResetPath();
            }
        }

        private bool CanUseNavAgent()
        {
            return _navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh;
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt((dx * dx) + (dz * dz));
        }

        private void UnsubscribeAll()
        {
            if (_health != null)
            {
                _health.Died -= OnHealthDied;
            }

            if (_playerWeaponInventory != null)
            {
                _playerWeaponInventory.WeaponEquipped -= OnPlayerWeaponEquipped;
                _playerWeaponInventory.WeaponUnlocked -= OnPlayerWeaponUnlocked;
            }
        }
    }
}
