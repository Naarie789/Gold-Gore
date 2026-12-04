using System;
using GoldAndGore.Combat;
using GoldAndGore.Core;
using GoldAndGore.Economy;
using GoldAndGore.Presentation;
using GoldAndGore.Stats;
using UnityEngine;
using UnityEngine.AI;

namespace GoldAndGore.Enemies
{
    public enum EnemyAIState
    {
        Idle = 0,
        AcquireTarget = 1,
        Move = 2,
        AttackWindup = 3,
        AttackActive = 4,
        AttackRecover = 5,
        Stunned = 6,
        Dead = 7
    }

    /// <summary>
    /// Runtime enemy instance controller implementing a readable state machine, wave-scaled attributes,
    /// <see cref="NavMeshAgent"/> A* pathfinding around buildings/fences/obstacles (with multi-ray fallback
    /// when no NavMesh is present), upright skeletal animations via <see cref="CharacterAnimatorBridge"/>,
    /// melee telegraph/active/recovery combat via <see cref="DamageCalculator"/>, pooling reset,
    /// and single-award gold on confirmed death (never on despawn/pool return).
    /// </summary>
    [RequireComponent(typeof(HealthComponent))]
    public sealed class EnemyActor : MonoBehaviour
    {
        private const float NavMeshPathRefreshInterval = 0.15f;
        private const float ObstacleLookaheadDistance = 2.25f;
        private const float ObstacleProbeHeightOffset = 0.85f;
        private const float ObstacleProbeRadius = 0.32f;
        private const float GravityAcceleration = -20f;

        private static readonly float[] AvoidanceCandidateAngles =
        {
            0f, 30f, -30f, 60f, -60f, 90f, -90f, 125f, -125f
        };

        [SerializeField]
        private EnemyDefinition _definition;

        [SerializeField]
        private Transform _visualRoot;

        [SerializeField]
        private bool _enableObstacleAvoidance = true;

        private RuntimeStatBlock _stats;
        private HealthComponent _health;
        private NavMeshAgent _navAgent;
        private CharacterController _characterController;
        private CharacterAnimatorBridge _animatorBridge;
        private DamageCalculator _damageCalculator;
        private IRunStateProvider _runStateProvider;
        private IGoldWallet _goldWallet;

        private Transform _targetTransform;
        private IDamageable _targetDamageable;
        private MeleeWeaponController _targetWeaponController;

        private EnemyAIState _currentState = EnemyAIState.Idle;
        private Vector3 _smoothedMoveDirection = Vector3.forward;
        private Vector3 _lastRecordedPosition;
        private float _stuckTimer;
        private float _offMeshBridgeTimer;
        private float _verticalVelocity;
        private float _stateTimer;
        private float _stunRemaining;
        private float _navPathTimer;
        private bool _hasDealtDamageThisSwing;
        private bool _hasAwardedGoldThisLife;
        private bool _isDespawning;
        private int _scaledGoldReward;
        private int _spawnWaveNumber = 1;
        private int _spawnGenerationId;
        private bool _isInitialized;

        public EnemyDefinition Definition => _definition;
        public IStatProvider Stats => _stats;
        public HealthComponent Health => _health;
        public EnemyAIState CurrentState => _currentState;
        public int ScaledGoldReward => _scaledGoldReward;
        public int SpawnWaveNumber => _spawnWaveNumber;
        public int SpawnGenerationId => _spawnGenerationId;
        public bool HasAwardedGoldThisLife => _hasAwardedGoldThisLife;
        public bool IsAlive => _health != null && _health.IsAlive && _currentState != EnemyAIState.Dead;

        /// <summary>
        /// Fired exactly once when this enemy dies from combat damage during a wave.
        /// </summary>
        public event Action<EnemyActor> ConfirmedDeath;

        /// <summary>
        /// Fired when this enemy is despawned/returned to the pool (does NOT award gold).
        /// </summary>
        public event Action<EnemyActor> Despawned;

        public event Action<EnemyActor, DamageResult> PlayerHitByEnemy;

        private void Awake()
        {
            EnsureComponentsCached();
        }

        private void OnDestroy()
        {
            if (_health != null)
            {
                _health.Died -= OnHealthDied;
            }
        }

        private void Update()
        {
            TickAI(Time.deltaTime);
        }

        /// <summary>
        /// Initializes or resets this enemy instance for a new wave spawn or object pool reuse.
        /// Applies runtime wave scaling without mutating <paramref name="definition"/>.
        /// </summary>
        public void InitializeForSpawn(
            EnemyDefinition definition,
            EnemyWaveScaleMultipliers waveScaling,
            Transform targetTransform,
            IDamageable targetDamageable,
            IGoldWallet goldWallet = null,
            IRunStateProvider runStateProvider = null,
            DamageCalculator damageCalculator = null,
            int spawnGenerationId = 0)
        {
            EnsureComponentsCached();

            // Always enforce strictly upright rotation on spawn (no X/Z tilt!)
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            transform.localScale = Vector3.one;

            _definition = definition != null ? definition : (_definition != null ? _definition : EnemyDefinition.CreateRuntimeDefault());
            _spawnWaveNumber = waveScaling.WaveNumber;
            _spawnGenerationId = spawnGenerationId;

            // Scale Bosses (1.35x) and Elites (1.15x) so they stand out visually in the arena
            float archetypeScale = 1f;
            if (_definition.Category == EnemyArchetypeCategory.Boss)
            {
                archetypeScale = 1.35f;
            }
            else if (_definition.Category == EnemyArchetypeCategory.Elite)
            {
                archetypeScale = 1.15f;
            }

            transform.localScale = new Vector3(archetypeScale, archetypeScale, archetypeScale);

            _stats = EnemyRuntimeStatsFactory.CreateRuntimeStats(_definition, waveScaling);
            _scaledGoldReward = EnemyRuntimeStatsFactory.CalculateScaledGoldReward(_definition, waveScaling);

            _targetTransform = targetTransform;
            _targetDamageable = targetDamageable;
            _targetWeaponController = targetTransform != null
                ? targetTransform.GetComponentInParent<MeleeWeaponController>()
                : null;
            _goldWallet = goldWallet;
            _runStateProvider = runStateProvider;
            _damageCalculator = damageCalculator ?? new DamageCalculator();

            _isDespawning = false;
            _hasAwardedGoldThisLife = false;
            _hasDealtDamageThisSwing = false;
            _stateTimer = 0f;
            _stunRemaining = 0f;
            _navPathTimer = 0f;
            _stuckTimer = 0f;
            _offMeshBridgeTimer = 0f;
            _verticalVelocity = 0f;
            _lastRecordedPosition = transform.position;
            _smoothedMoveDirection = transform.forward.sqrMagnitude > 0.01f ? transform.forward : Vector3.forward;

            _health.Team = CombatTeam.Enemy;
            _health.Died -= OnHealthDied;
            _health.Initialize(_stats, _runStateProvider, healOnMaxHealthIncrease: false);
            _health.Died += OnHealthDied;

            if (_animatorBridge != null)
            {
                // Restore original rest pose FIRST before re-binding so a pooled enemy never captures a dead/tilted pose
                _animatorBridge.ResetPresentationForPool();
                _animatorBridge.Initialize(health: _health, enemyActor: this);
            }

            BindAndWarpNavAgent();

            _currentState = _targetTransform != null && _targetDamageable != null && _targetDamageable.IsAlive
                ? EnemyAIState.Move
                : EnemyAIState.AcquireTarget;

            _isInitialized = true;
        }

        public void SetTarget(Transform targetTransform, IDamageable targetDamageable)
        {
            _targetTransform = targetTransform;
            _targetDamageable = targetDamageable;
            _targetWeaponController = targetTransform != null
                ? targetTransform.GetComponentInParent<MeleeWeaponController>()
                : null;
        }

        public void ApplyStun(float durationSeconds)
        {
            if (!IsAlive || durationSeconds <= 0f)
            {
                return;
            }

            _stunRemaining = Mathf.Max(_stunRemaining, durationSeconds);
            _hasDealtDamageThisSwing = false;
            _stateTimer = 0f;
            _currentState = EnemyAIState.Stunned;
            StopNavigation();
        }

        /// <summary>
        /// Advances the enemy AI state machine by <paramref name="deltaTime"/> seconds.
        /// Gated when paused, during intermission, or after death.
        /// </summary>
        public void TickAI(float deltaTime)
        {
            if (!_isInitialized || deltaTime <= 0f || _currentState == EnemyAIState.Dead)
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
                _currentState = EnemyAIState.Dead;
                StopNavigation();
                return;
            }

            _stats.Tick(deltaTime);

            if (_currentState == EnemyAIState.Stunned)
            {
                _stunRemaining -= deltaTime;
                if (_stunRemaining <= 0f)
                {
                    _stunRemaining = 0f;
                    _currentState = EnemyAIState.AcquireTarget;
                }
                return;
            }

            // Validate target is present and alive
            if (_targetTransform == null || _targetDamageable == null || !_targetDamageable.IsAlive)
            {
                StopNavigation();
                _hasDealtDamageThisSwing = false;
                _currentState = EnemyAIState.Idle;
                return;
            }

            switch (_currentState)
            {
                case EnemyAIState.Idle:
                case EnemyAIState.AcquireTarget:
                    _currentState = EnemyAIState.Move;
                    break;

                case EnemyAIState.Move:
                    TickMoveState(deltaTime);
                    break;

                case EnemyAIState.AttackWindup:
                    TickAttackWindupState(deltaTime);
                    break;

                case EnemyAIState.AttackActive:
                    TickAttackActiveState(deltaTime);
                    break;

                case EnemyAIState.AttackRecover:
                    TickAttackRecoverState(deltaTime);
                    break;
            }
        }

        /// <summary>
        /// Safely despawns this enemy (e.g. for pool return or wave cleanup) without awarding kill gold.
        /// </summary>
        public void DespawnToPool()
        {
            if (_isDespawning)
            {
                return;
            }

            _isDespawning = true;
            StopNavigation();
            _hasDealtDamageThisSwing = false;
            Despawned?.Invoke(this);
        }

        private void TickMoveState(float deltaTime)
        {
            Vector3 toTarget = _targetTransform.position - transform.position;
            Vector3 flatToTarget = new Vector3(toTarget.x, 0f, toTarget.z);
            float flatDistance = flatToTarget.magnitude;

            if (flatDistance <= _definition.AttackRange && Mathf.Abs(toTarget.y) <= 2.5f)
            {
                StopNavigation();
                RotateTowardsHorizontal(flatToTarget, deltaTime);
                _stateTimer = 0f;
                _hasDealtDamageThisSwing = false;
                _currentState = EnemyAIState.AttackWindup;
                return;
            }

            float moveSpeed = _stats.GetValue(StatType.MovementSpeed);

            // If bridging across a disconnected NavMesh seam/curb, step directly across ground until timer completes
            if (_offMeshBridgeTimer > 0f)
            {
                _offMeshBridgeTimer -= deltaTime;
                MoveDirectlyWithObstacleAvoidanceAndGroundSnap(flatToTarget, flatDistance, moveSpeed, deltaTime, snapToGround: true);

                if (_offMeshBridgeTimer <= 0f)
                {
                    BindAndWarpNavAgent();
                }
                return;
            }

            if (CanUseNavAgent())
            {
                _navAgent.speed = moveSpeed;
                _navAgent.stoppingDistance = _definition.StoppingDistance;
                _navAgent.updateRotation = false;
                _navAgent.isStopped = false;

                _navPathTimer -= deltaTime;
                if (_navPathTimer <= 0f)
                {
                    _navPathTimer = NavMeshPathRefreshInterval;
                    _navAgent.SetDestination(_targetTransform.position);
                }

                // Detect if the NavMesh path is partial/invalid or if the enemy is stuck at a disconnected NavMesh seam
                float movedDist = (transform.position - _lastRecordedPosition).magnitude;
                _lastRecordedPosition = transform.position;
                float actualSpeed = deltaTime > 0.0001f ? (movedDist / deltaTime) : moveSpeed;

                bool pathDisconnected = !_navAgent.pathPending &&
                                        (_navAgent.pathStatus == NavMeshPathStatus.PathPartial ||
                                         _navAgent.pathStatus == NavMeshPathStatus.PathInvalid);

                bool reachedPartialEdge = pathDisconnected && _navAgent.remainingDistance <= (_definition.StoppingDistance + 0.75f);
                bool physicallyStuck = actualSpeed < (moveSpeed * 0.15f);

                if (reachedPartialEdge || physicallyStuck)
                {
                    _stuckTimer += deltaTime;
                    if (_stuckTimer >= 0.30f)
                    {
                        // Bridge across the disconnected NavMesh seam using direct ground-snapped movement
                        _stuckTimer = 0f;
                        _offMeshBridgeTimer = 0.65f;
                        _navAgent.enabled = false;
                        MoveDirectlyWithObstacleAvoidanceAndGroundSnap(flatToTarget, flatDistance, moveSpeed, deltaTime, snapToGround: true);
                        return;
                    }
                }
                else
                {
                    _stuckTimer = 0f;
                }

                // Face the NavMesh path steering direction smoothly while staying strictly upright
                Vector3 desiredVel = _navAgent.desiredVelocity;
                desiredVel.y = 0f;
                Vector3 lookDir = desiredVel.sqrMagnitude > 0.04f ? desiredVel : flatToTarget;
                RotateTowardsHorizontal(lookDir, deltaTime);
            }
            else if (flatDistance > 0.001f)
            {
                MoveDirectlyWithObstacleAvoidanceAndGroundSnap(flatToTarget, flatDistance, moveSpeed, deltaTime, snapToGround: false);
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

                Vector3 fullDisplacement = horizontalStep + (Vector3.up * (_verticalVelocity * deltaTime));
                _characterController.Move(fullDisplacement);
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

        /// <summary>
        /// Probes forward and fan angles around <paramref name="desiredDirection"/> to steer around
        /// map obstacles when no baked NavMesh is active.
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

            if (hit.collider == null)
            {
                return false;
            }

            if (hit.collider.transform.root == selfRoot)
            {
                return false;
            }

            IDamageable hitDamageable = hit.collider.GetComponentInParent<IDamageable>();
            if (hitDamageable != null && ReferenceEquals(hitDamageable, _targetDamageable))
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

        private void TickAttackWindupState(float deltaTime)
        {
            Vector3 toTarget = _targetTransform.position - transform.position;
            toTarget.y = 0f;
            RotateTowardsHorizontal(toTarget, deltaTime);

            float attackSpeed = Mathf.Max(0.1f, _stats.GetValue(StatType.AttackSpeed));
            float windupDuration = _definition.AttackWindupDuration / attackSpeed;

            _stateTimer += deltaTime;
            if (_stateTimer >= windupDuration)
            {
                _stateTimer -= windupDuration;
                _hasDealtDamageThisSwing = false;
                _currentState = EnemyAIState.AttackActive;
            }
        }

        private void TickAttackActiveState(float deltaTime)
        {
            if (!_hasDealtDamageThisSwing && _targetDamageable != null && _targetDamageable.IsAlive)
            {
                Vector3 toTarget = _targetTransform.position - transform.position;
                toTarget.y = 0f;

                if (toTarget.magnitude <= _definition.AttackRange)
                {
                    _hasDealtDamageThisSwing = true;

                    // Check if the player target is actively parrying this blow
                    if (_targetWeaponController == null && _targetTransform != null)
                    {
                        _targetWeaponController = _targetTransform.GetComponentInParent<MeleeWeaponController>();
                    }

                    if (_targetWeaponController != null && _targetWeaponController.TryParryIncomingAttack(this))
                    {
                        // Parried! Deal 0 damage, stun this enemy, and knock back slightly
                        ApplyStun(_targetWeaponController.ParryStunDurationSeconds);
                        if (toTarget.sqrMagnitude > 0.001f)
                        {
                            Vector3 pushBack = (-toTarget.normalized) * 0.65f;
                            if (CanUseNavAgent())
                            {
                                _navAgent.Move(pushBack);
                            }
                            else
                            {
                                transform.position += pushBack;
                            }
                        }

                        return;
                    }

                    DamageResult hitResult = _damageCalculator.ResolveAttack(
                        attackerStats: _stats,
                        target: _targetDamageable,
                        attackerHealth: _health,
                        weaponModifier: WeaponAttackModifier.Default,
                        attackerSource: this);

                    PlayerHitByEnemy?.Invoke(this, hitResult);
                }
            }

            float attackSpeed = Mathf.Max(0.1f, _stats.GetValue(StatType.AttackSpeed));
            float activeDuration = _definition.AttackActiveDuration / attackSpeed;

            _stateTimer += deltaTime;
            if (_stateTimer >= activeDuration)
            {
                _stateTimer -= activeDuration;
                _currentState = EnemyAIState.AttackRecover;
            }
        }

        private void TickAttackRecoverState(float deltaTime)
        {
            float attackSpeed = Mathf.Max(0.1f, _stats.GetValue(StatType.AttackSpeed));
            float recoveryDuration = _definition.AttackRecoveryDuration / attackSpeed;

            _stateTimer += deltaTime;
            if (_stateTimer >= recoveryDuration)
            {
                _stateTimer = 0f;
                _hasDealtDamageThisSwing = false;
                _currentState = EnemyAIState.Move;
            }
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
                _definition.TurnSpeedDegreesPerSecond * deltaTime);
        }

        private void OnHealthDied(object killer)
        {
            StopNavigation();
            _hasDealtDamageThisSwing = false;
            _currentState = EnemyAIState.Dead;

            if (_isDespawning || _hasAwardedGoldThisLife)
            {
                return;
            }

            _hasAwardedGoldThisLife = true;

            if (_goldWallet != null && _scaledGoldReward > 0)
            {
                float goldMultiplier = 1f;
                if (_targetDamageable is HealthComponent targetHealth && targetHealth.StatProvider != null)
                {
                    goldMultiplier = Mathf.Max(0.1f, targetHealth.StatProvider.GetValue(StatType.GoldMultiplier));
                }
                else if (killer is Component killerComp && killerComp != null)
                {
                    HealthComponent killerHealth = killerComp.GetComponentInParent<HealthComponent>();
                    if (killerHealth != null && killerHealth.StatProvider != null)
                    {
                        goldMultiplier = Mathf.Max(0.1f, killerHealth.StatProvider.GetValue(StatType.GoldMultiplier));
                    }
                }

                int finalGoldReward = Mathf.Max(1, Mathf.RoundToInt(_scaledGoldReward * goldMultiplier));
                _goldWallet.TryAddGold(finalGoldReward, this);
            }

            CombatVfxSpawner.SpawnGoldCoinBurstVfx(transform.position);
            GameAudioPresenter.Instance?.PlayEnemyKillAt(transform.position);
            ConfirmedDeath?.Invoke(this);
        }

        private void EnsureComponentsCached()
        {
            if (_health == null)
            {
                _health = GetComponent<HealthComponent>();
                if (_health == null)
                {
                    _health = gameObject.AddComponent<HealthComponent>();
                }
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
                    _navAgent.speed = _stats.GetValue(StatType.MovementSpeed);
                    _navAgent.stoppingDistance = _definition.StoppingDistance;
                    _navAgent.isStopped = false;
                }
            }
            else
            {
                _navAgent.enabled = false;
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
    }
}
