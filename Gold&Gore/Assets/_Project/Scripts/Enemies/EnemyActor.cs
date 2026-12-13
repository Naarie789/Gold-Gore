using System;
using System.Collections.Generic;
using GoldAndGore.Combat;
using GoldAndGore.Core;
using GoldAndGore.Economy;
using GoldAndGore.Enemies.AI;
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
        Dead = 7,
        StrafeWait = 8,
        Guard = 9,
        SpecialWindup = 10,
        SpecialActive = 11
    }

    /// <summary>
    /// Runtime enemy instance controller implementing a 4-layer Game AI architecture:
    /// - **Perception &amp; Aggro (<see cref="EnemyThreatTable"/>):** Multi-target threat tracking across Player + Allies.
    /// - **Decision Layer (<see cref="EnemyUtilityBrain"/>):** Archetype-distinct Utility AI (Peasant Pack Morale,
    ///   Fast Skirmisher flank/disengage, Tank Iron Guard, Elite Queen Royal Rally &amp; standoff, Boss King Phase 2 Charge &amp; AoE Slam).
    /// - **Coordination (<see cref="EnemyCombatDirector"/>):** Attack Token Pool, Dynamic Flanking Ring Slots,
    ///   budgeted NavMesh repathing, and distance-based AI LOD.
    /// - **Locomotion &amp; Combat:** <see cref="NavMeshAgent"/> + throttled multi-ray <see cref="Physics.SphereCast"/> avoidance,
    ///   upright animations via <see cref="CharacterAnimatorBridge"/>, pooling reset, and single-award kill gold.
    /// </summary>
    [RequireComponent(typeof(HealthComponent))]
    public sealed class EnemyActor : MonoBehaviour
    {
        private const float DefaultNavMeshPathRefreshInterval = 0.15f;
        private const float UtilityEvalInterval = 0.20f;
        private const float PerceptionEvalInterval = 0.28f;
        private const float ObstacleAvoidanceCacheInterval = 0.10f;
        private const float ObstacleLookaheadDistance = 2.25f;
        private const float ObstacleProbeHeightOffset = 0.85f;
        private const float ObstacleProbeRadius = 0.32f;
        private const float GravityAcceleration = -20f;
        private const float BossPhaseTwoHealthThreshold = 0.60f;

        private static readonly float[] AvoidanceCandidateAngles =
        {
            0f, 30f, -30f, 60f, -60f, 90f, -90f, 125f, -125f
        };

        private static readonly object PackMoraleModifierSource = new object();
        private static readonly object TankGuardModifierSource = new object();
        private static readonly object BossEnrageModifierSource = new object();

        [SerializeField]
        private EnemyDefinition _definition;

        [SerializeField]
        private Transform _visualRoot;

        [SerializeField]
        private bool _enableObstacleAvoidance = true;

        private readonly EnemyThreatTable _threatTable = new EnemyThreatTable();

        private RuntimeStatBlock _stats;
        private HealthComponent _health;
        private NavMeshAgent _navAgent;
        private CharacterController _characterController;
        private CharacterAnimatorBridge _animatorBridge;
        private DamageCalculator _damageCalculator;
        private IRunStateProvider _runStateProvider;
        private IGoldWallet _goldWallet;
        private EnemyCombatDirector _combatDirector;

        private Transform _primaryPlayerTransform;
        private IDamageable _primaryPlayerDamageable;
        private Transform _targetTransform;
        private IDamageable _targetDamageable;
        private MeleeWeaponController _targetWeaponController;

        private EnemyAIState _currentState = EnemyAIState.Idle;
        private EnemyTacticalIntent _currentIntent = EnemyTacticalIntent.DirectEngage;
        private EnemyTacticalIntent _activeSpecialIntent = EnemyTacticalIntent.DirectEngage;

        private Vector3 _smoothedMoveDirection = Vector3.forward;
        private Vector3 _cachedSteeredDir = Vector3.forward;
        private Vector3 _lastRecordedPosition;
        private Vector3 _chargeTargetDirection = Vector3.forward;
        private float _stuckTimer;
        private float _offMeshBridgeTimer;
        private float _verticalVelocity;
        private float _stateTimer;
        private float _stunRemaining;
        private float _navPathTimer;
        private float _utilityEvalTimer;
        private float _perceptionTimer;
        private float _avoidanceCacheTimer;
        private float _specialCooldownRemaining;
        private float _disengageTimer;
        private float _strafeSign = 1f;
        private bool _hasDealtDamageThisSwing;
        private bool _hasAwardedGoldThisLife;
        private bool _justFinishedAttack;
        private bool _isBossEnragedPhaseTwo;
        private bool _hasPackMoraleBuff;
        private bool _isDespawning;
        private int _scaledGoldReward;
        private int _spawnWaveNumber = 1;
        private int _spawnGenerationId;
        private bool _isInitialized;

        public EnemyDefinition Definition => _definition;
        public IStatProvider Stats => _stats;
        public HealthComponent Health => _health;
        public EnemyAIState CurrentState => _currentState;
        public EnemyTacticalIntent CurrentIntent => _currentIntent;
        public EnemyThreatTable ThreatTable => _threatTable;
        public Transform CurrentTargetTransform => _targetTransform;
        public bool IsBossEnragedPhaseTwo => _isBossEnragedPhaseTwo;
        public bool IsGuarding => _currentState == EnemyAIState.Guard;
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
            _combatDirector?.UnregisterEnemy(this);
            if (_health != null)
            {
                _health.Died -= OnHealthDied;
                _health.Damaged -= OnHealthDamaged;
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
            int spawnGenerationId = 0,
            EnemyCombatDirector combatDirector = null)
        {
            EnsureComponentsCached();

            // Always enforce strictly upright rotation on spawn (no X/Z tilt!)
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            transform.localScale = Vector3.one;

            _definition = definition != null ? definition : (_definition != null ? _definition : EnemyDefinition.CreateRuntimeDefault());
            _spawnWaveNumber = waveScaling.WaveNumber;
            _spawnGenerationId = spawnGenerationId;
            _combatDirector = combatDirector;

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

            _primaryPlayerTransform = targetTransform;
            _primaryPlayerDamageable = targetDamageable;
            _targetTransform = targetTransform;
            _targetDamageable = targetDamageable;
            _targetWeaponController = targetTransform != null
                ? targetTransform.GetComponentInParent<MeleeWeaponController>()
                : null;
            _goldWallet = goldWallet;
            _runStateProvider = runStateProvider;
            _damageCalculator = damageCalculator ?? new DamageCalculator();

            _threatTable.Reset();
            _isDespawning = false;
            _hasAwardedGoldThisLife = false;
            _hasDealtDamageThisSwing = false;
            _justFinishedAttack = false;
            _isBossEnragedPhaseTwo = false;
            _hasPackMoraleBuff = false;
            _currentIntent = EnemyTacticalIntent.DirectEngage;
            _activeSpecialIntent = EnemyTacticalIntent.DirectEngage;

            // Jitter initial AI timers slightly across instances to spread NavMesh/perception load across frames
            float jitter = (Mathf.Abs(GetHashCode()) % 17) * 0.015f;
            _stateTimer = 0f;
            _stunRemaining = 0f;
            _navPathTimer = jitter;
            _utilityEvalTimer = jitter;
            _perceptionTimer = jitter;
            _avoidanceCacheTimer = 0f;
            _specialCooldownRemaining = 1.5f;
            _disengageTimer = 0f;
            _strafeSign = (GetHashCode() & 1) == 0 ? 1f : -1f;
            _stuckTimer = 0f;
            _offMeshBridgeTimer = 0f;
            _verticalVelocity = 0f;
            _lastRecordedPosition = transform.position;
            _smoothedMoveDirection = transform.forward.sqrMagnitude > 0.01f ? transform.forward : Vector3.forward;
            _cachedSteeredDir = _smoothedMoveDirection;

            _health.Team = CombatTeam.Enemy;
            _health.Died -= OnHealthDied;
            _health.Damaged -= OnHealthDamaged;
            _health.Initialize(_stats, _runStateProvider, healOnMaxHealthIncrease: false);
            _health.Died += OnHealthDied;
            _health.Damaged += OnHealthDamaged;

            if (_animatorBridge != null)
            {
                _animatorBridge.ResetPresentationForPool();
                _animatorBridge.Initialize(health: _health, enemyActor: this);
            }

            BindAndWarpNavAgent();
            _combatDirector?.RegisterEnemy(this);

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

            _combatDirector?.ReleaseAttackToken(this);
            _stats?.RemoveModifiersFromSource(TankGuardModifierSource);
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
                _combatDirector?.ReleaseAttackToken(this);
                StopNavigation();
                return;
            }

            _stats.Tick(deltaTime);
            _threatTable.TickDecay(deltaTime);

            if (_specialCooldownRemaining > 0f)
            {
                _specialCooldownRemaining = Mathf.Max(0f, _specialCooldownRemaining - deltaTime);
            }

            if (_avoidanceCacheTimer > 0f)
            {
                _avoidanceCacheTimer = Mathf.Max(0f, _avoidanceCacheTimer - deltaTime);
            }

            CheckBossPhaseTwoTransition();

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

            // Periodically re-evaluate multi-target Threat Table (Player + Allies) when a CombatDirector is active
            TickMultiTargetPerception(deltaTime);

            // Validate target is present and alive
            if (_targetTransform == null || _targetDamageable == null || !_targetDamageable.IsAlive)
            {
                if (!TryAcquireFallbackTargetFromDirector())
                {
                    _combatDirector?.ReleaseAttackToken(this);
                    StopNavigation();
                    _hasDealtDamageThisSwing = false;
                    _currentState = EnemyAIState.Idle;
                    return;
                }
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

                case EnemyAIState.StrafeWait:
                    TickStrafeWaitState(deltaTime);
                    break;

                case EnemyAIState.Guard:
                    TickGuardState(deltaTime);
                    break;

                case EnemyAIState.SpecialWindup:
                    TickSpecialWindupState(deltaTime);
                    break;

                case EnemyAIState.SpecialActive:
                    TickSpecialActiveState(deltaTime);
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
            _combatDirector?.UnregisterEnemy(this);
            StopNavigation();
            _hasDealtDamageThisSwing = false;
            Despawned?.Invoke(this);
        }

        private void TickMultiTargetPerception(float deltaTime)
        {
            if (_combatDirector == null)
            {
                return;
            }

            // Don't swap targets mid-swing
            if (_currentState == EnemyAIState.AttackWindup ||
                _currentState == EnemyAIState.AttackActive ||
                _currentState == EnemyAIState.SpecialWindup ||
                _currentState == EnemyAIState.SpecialActive)
            {
                return;
            }

            _perceptionTimer -= deltaTime;
            bool currentDead = _targetTransform == null || _targetDamageable == null || !_targetDamageable.IsAlive;
            if (!currentDead && _perceptionTimer > 0f)
            {
                return;
            }

            EnemyAILodTier lod = _combatDirector.EvaluateLodTier(transform.position);
            _perceptionTimer = lod == EnemyAILodTier.Near ? PerceptionEvalInterval : PerceptionEvalInterval * 2.0f;

            IReadOnlyList<ThreatTargetCandidate> candidates = _combatDirector.GetLivingTargetCandidates();
            ThreatTargetCandidate best = _threatTable.SelectBestTarget(
                transform.position,
                candidates,
                weatherVisibilityMultiplier: _combatDirector.WeatherVisibilityMultiplier,
                checkLineOfSight: lod != EnemyAILodTier.Far);

            if (best.Transform != null && best.Damageable != null && best.Damageable.IsAlive)
            {
                if (!ReferenceEquals(_targetDamageable, best.Damageable))
                {
                    SetTarget(best.Transform, best.Damageable);
                }
            }
        }

        private bool TryAcquireFallbackTargetFromDirector()
        {
            if (_combatDirector == null)
            {
                return false;
            }

            IReadOnlyList<ThreatTargetCandidate> candidates = _combatDirector.GetLivingTargetCandidates();
            ThreatTargetCandidate best = _threatTable.SelectBestTarget(
                transform.position,
                candidates,
                weatherVisibilityMultiplier: _combatDirector.WeatherVisibilityMultiplier,
                checkLineOfSight: false);

            if (best.Transform != null && best.Damageable != null && best.Damageable.IsAlive)
            {
                SetTarget(best.Transform, best.Damageable);
                return true;
            }

            return false;
        }

        private void CheckBossPhaseTwoTransition()
        {
            if (_isBossEnragedPhaseTwo || _definition == null || _definition.Category != EnemyArchetypeCategory.Boss)
            {
                return;
            }

            float maxHp = Mathf.Max(1f, _health.MaxHealth);
            if ((_health.CurrentHealth / maxHp) <= BossPhaseTwoHealthThreshold)
            {
                _isBossEnragedPhaseTwo = true;
                _specialCooldownRemaining = 0.2f; // Trigger Phase 2 ground slam / charge promptly

                _stats.AddModifier(new StatModifier(
                    stat: StatType.AttackSpeed,
                    operation: StatModifierOperation.AdditivePercent,
                    value: 0.25f,
                    source: BossEnrageModifierSource,
                    durationSeconds: null,
                    stackingPolicy: StatStackingPolicy.ReplaceSource));

                _stats.AddModifier(new StatModifier(
                    stat: StatType.MovementSpeed,
                    operation: StatModifierOperation.AdditivePercent,
                    value: 0.20f,
                    source: BossEnrageModifierSource,
                    durationSeconds: null,
                    stackingPolicy: StatStackingPolicy.ReplaceSource));

                CombatVfxSpawner.SpawnGoreDeathVfx(transform.position);
                GameAudioPresenter.Instance?.PlayBossWaveHorn();
                FloatingDamageNumberSpawner.SpawnStatusText(
                    transform.position + (Vector3.up * 2.6f),
                    "PHASE II — ENRAGED!",
                    new Color(1f, 0.22f, 0.14f, 1f));
            }
        }

        private void EvaluateUtilityDecisionIfDue(float deltaTime, float flatDistance)
        {
            _utilityEvalTimer -= deltaTime;
            if (_utilityEvalTimer > 0f && !_justFinishedAttack)
            {
                return;
            }

            _utilityEvalTimer = UtilityEvalInterval;

            int nearbyAllies = _combatDirector != null
                ? _combatDirector.CountLivingAlliesNear(transform.position, 8.5f, exclude: this)
                : 0;

            // Peasant Pack Morale: gain speed & courage when fighting in a mob of 3+
            if (_definition.Category == EnemyArchetypeCategory.Basic)
            {
                bool shouldHaveMorale = nearbyAllies >= 3;
                if (shouldHaveMorale && !_hasPackMoraleBuff)
                {
                    _hasPackMoraleBuff = true;
                    _stats.AddModifier(new StatModifier(
                        StatType.MovementSpeed,
                        StatModifierOperation.AdditivePercent,
                        0.15f,
                        source: PackMoraleModifierSource,
                        durationSeconds: null,
                        stackingPolicy: StatStackingPolicy.ReplaceSource));
                }
                else if (!shouldHaveMorale && _hasPackMoraleBuff)
                {
                    _hasPackMoraleBuff = false;
                    _stats.RemoveModifiersFromSource(PackMoraleModifierSource);
                }
            }

            bool hasToken = _combatDirector == null || _combatDirector.HasAttackToken(this);
            if (_combatDirector != null && !hasToken && flatDistance <= (_definition.AttackRange + 2.5f))
            {
                hasToken = _combatDirector.TryAcquireAttackToken(this);
            }

            float healthRatio = _health.MaxHealth > 0f ? (_health.CurrentHealth / _health.MaxHealth) : 1f;
            var ctx = new EnemyUtilityContext(
                category: _definition.Category,
                distanceToTarget: flatDistance,
                attackRange: _definition.AttackRange,
                healthRatio01: healthRatio,
                hasAttackToken: hasToken,
                hasCombatDirector: _combatDirector != null,
                nearbyAllyCount: nearbyAllies,
                isPlayerAttacking: _combatDirector != null && _combatDirector.IsPlayerCurrentlyAttacking,
                specialCooldownReady: _specialCooldownRemaining <= 0f,
                justFinishedAttack: _justFinishedAttack,
                isBossEnragedPhaseTwo: _isBossEnragedPhaseTwo,
                currentIntent: _currentIntent);

            EnemyUtilityDecision decision = EnemyUtilityBrain.Evaluate(in ctx);
            _currentIntent = decision.Intent;
            _justFinishedAttack = false;
        }

        private void TickMoveState(float deltaTime)
        {
            Vector3 toTarget = _targetTransform.position - transform.position;
            Vector3 flatToTarget = new Vector3(toTarget.x, 0f, toTarget.z);
            float flatDistance = flatToTarget.magnitude;

            EvaluateUtilityDecisionIfDue(deltaTime, flatDistance);

            // Execute special archetype Utility AI intents
            if (TryTransitionToUtilitySpecial(flatToTarget, flatDistance))
            {
                return;
            }

            // Transition to outer-ring encircle / commander standoff when waiting without an attack token
            if (_combatDirector != null &&
                (_currentIntent == EnemyTacticalIntent.FlankAndEncircle ||
                 _currentIntent == EnemyTacticalIntent.CommanderStandoff) &&
                flatDistance <= 7.5f &&
                !_combatDirector.HasAttackToken(this))
            {
                _stateTimer = 0f;
                _currentState = EnemyAIState.StrafeWait;
                TickStrafeWaitState(deltaTime);
                return;
            }

            // Melee engagement check (gated by Attack Token when CombatDirector is present)
            if (flatDistance <= _definition.AttackRange && Mathf.Abs(toTarget.y) <= 2.5f)
            {
                bool allowedToAttack = _combatDirector == null || _combatDirector.TryAcquireAttackToken(this);
                if (allowedToAttack)
                {
                    StopNavigation();
                    RotateTowardsHorizontal(flatToTarget, deltaTime);
                    _stateTimer = 0f;
                    _hasDealtDamageThisSwing = false;
                    _currentState = EnemyAIState.AttackWindup;
                    return;
                }

                // Token pool full -> step smoothly into StrafeWait encirclement
                _stateTimer = 0f;
                _currentState = EnemyAIState.StrafeWait;
                return;
            }

            // Compute tactical destination (Flanking Ring Slot + Velocity Prediction for Fast skirmishers)
            Vector3 destination = ComputeMoveDestination(flatDistance);
            float moveSpeed = _stats.GetValue(StatType.MovementSpeed);
            NavigateToDestination(destination, flatToTarget, flatDistance, moveSpeed, deltaTime);
        }

        private bool TryTransitionToUtilitySpecial(Vector3 flatToTarget, float flatDistance)
        {
            switch (_currentIntent)
            {
                case EnemyTacticalIntent.DisengageStrafe:
                    _disengageTimer = 0.72f;
                    _specialCooldownRemaining = 3.2f;
                    _strafeSign = -_strafeSign;
                    _combatDirector?.ReleaseAttackToken(this);
                    _stateTimer = 0f;
                    _currentState = EnemyAIState.StrafeWait;
                    return true;

                case EnemyTacticalIntent.GuardStance:
                    EnterGuardStance();
                    return true;

                case EnemyTacticalIntent.RoyalRally:
                case EnemyTacticalIntent.BossCharge:
                case EnemyTacticalIntent.BossGroundSlam:
                    _activeSpecialIntent = _currentIntent;
                    _chargeTargetDirection = flatToTarget.sqrMagnitude > 0.01f ? flatToTarget.normalized : transform.forward;
                    _stateTimer = 0f;
                    _hasDealtDamageThisSwing = false;
                    StopNavigation();
                    _currentState = EnemyAIState.SpecialWindup;
                    return true;

                default:
                    return false;
            }
        }

        private void EnterGuardStance()
        {
            StopNavigation();
            _stateTimer = 0f;
            _specialCooldownRemaining = 4.8f;
            _currentState = EnemyAIState.Guard;

            // Boost Armor significantly during frontal Iron Guard stance
            _stats.AddModifier(new StatModifier(
                stat: StatType.Armor,
                operation: StatModifierOperation.Flat,
                value: 85f,
                source: TankGuardModifierSource,
                durationSeconds: 1.25f,
                stackingPolicy: StatStackingPolicy.ReplaceSource));

            FloatingDamageNumberSpawner.SpawnStatusText(
                transform.position + (Vector3.up * 2.1f),
                "IRON GUARD!",
                new Color(0.85f, 0.78f, 0.56f, 1f));
        }

        private void TickGuardState(float deltaTime)
        {
            Vector3 toTarget = _targetTransform.position - transform.position;
            toTarget.y = 0f;
            RotateTowardsHorizontal(toTarget, deltaTime);

            _stateTimer += deltaTime;
            if (_stateTimer >= 1.15f)
            {
                _stats.RemoveModifiersFromSource(TankGuardModifierSource);
                _stateTimer = 0f;
                _currentIntent = EnemyTacticalIntent.DirectEngage;
                _currentState = EnemyAIState.Move;
            }
        }

        private void TickStrafeWaitState(float deltaTime)
        {
            Vector3 toTarget = _targetTransform.position - transform.position;
            Vector3 flatToTarget = new Vector3(toTarget.x, 0f, toTarget.z);
            float flatDistance = flatToTarget.magnitude;

            if (_disengageTimer > 0f)
            {
                _disengageTimer -= deltaTime;
                Vector3 awayDir = flatDistance > 0.01f ? (-flatToTarget / flatDistance) : -transform.forward;
                Vector3 sideDir = Vector3.Cross(Vector3.up, -awayDir) * _strafeSign;
                Vector3 retreatDir = (awayDir * 0.65f + sideDir * 0.75f).normalized;
                float strafeSpeed = _stats.GetValue(StatType.MovementSpeed) * 0.92f;
                MoveDirectlyWithObstacleAvoidanceAndGroundSnap(retreatDir * 3f, 3f, strafeSpeed, deltaTime, snapToGround: CanUseNavAgent());
                RotateTowardsHorizontal(flatToTarget, deltaTime);

                if (_disengageTimer <= 0f)
                {
                    _currentIntent = EnemyTacticalIntent.FlankAndEncircle;
                    _currentState = EnemyAIState.Move;
                }
                return;
            }

            EvaluateUtilityDecisionIfDue(deltaTime, flatDistance);

            if (TryTransitionToUtilitySpecial(flatToTarget, flatDistance))
            {
                return;
            }

            // Re-check if an attack token opened up -> immediately commit to DirectEngage!
            if (_combatDirector == null || _combatDirector.TryAcquireAttackToken(this))
            {
                _currentIntent = EnemyTacticalIntent.DirectEngage;
                _currentState = EnemyAIState.Move;
                return;
            }

            // If target moved far away, return to Move to pursue
            if (flatDistance > 8.5f)
            {
                _currentState = EnemyAIState.Move;
                return;
            }

            // Encircle via outer ring slot (or mid-range standoff for Elite Queen)
            bool preferRear = _definition.Category == EnemyArchetypeCategory.Fast;
            Vector3 desiredPos;
            if (_currentIntent == EnemyTacticalIntent.CommanderStandoff && flatDistance > 0.01f)
            {
                Vector3 standoffDir = -flatToTarget / flatDistance;
                desiredPos = _targetTransform.position + (standoffDir * 7.2f);
            }
            else
            {
                desiredPos = _combatDirector.AcquireTacticalRingPosition(
                    this,
                    _targetTransform,
                    useInnerRing: false,
                    preferRearFlank: preferRear,
                    preferFrontVanguard: false);
            }

            Vector3 toSlot = desiredPos - transform.position;
            Vector3 flatToSlot = new Vector3(toSlot.x, 0f, toSlot.z);
            float distToSlot = flatToSlot.magnitude;
            float moveSpeed = _stats.GetValue(StatType.MovementSpeed) * 0.80f;

            if (distToSlot > 0.55f)
            {
                NavigateToDestination(desiredPos, flatToSlot, distToSlot, moveSpeed, deltaTime);
            }
            else
            {
                // Subtle lateral stalking sway while holding ring position
                StopNavigation();
            }

            RotateTowardsHorizontal(flatToTarget, deltaTime);
        }

        private void TickSpecialWindupState(float deltaTime)
        {
            Vector3 toTarget = _targetTransform.position - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 0.01f)
            {
                RotateTowardsHorizontal(toTarget, deltaTime);
                if (_activeSpecialIntent == EnemyTacticalIntent.BossCharge)
                {
                    _chargeTargetDirection = toTarget.normalized;
                }
            }

            float windupDuration = _activeSpecialIntent == EnemyTacticalIntent.BossGroundSlam
                ? 0.62f
                : (_activeSpecialIntent == EnemyTacticalIntent.BossCharge ? 0.48f : 0.45f);

            _stateTimer += deltaTime;
            if (_stateTimer >= windupDuration)
            {
                _stateTimer = 0f;
                _hasDealtDamageThisSwing = false;
                _currentState = EnemyAIState.SpecialActive;
            }
        }

        private void TickSpecialActiveState(float deltaTime)
        {
            switch (_activeSpecialIntent)
            {
                case EnemyTacticalIntent.RoyalRally:
                    if (!_hasDealtDamageThisSwing)
                    {
                        _hasDealtDamageThisSwing = true;
                        _combatDirector?.ApplyRoyalRallyBuff(this, radius: 10.5f, durationSeconds: 5.5f);
                        _specialCooldownRemaining = 8.5f;
                    }

                    _stateTimer += deltaTime;
                    if (_stateTimer >= 0.30f)
                    {
                        _stateTimer = 0f;
                        _currentIntent = EnemyTacticalIntent.CommanderStandoff;
                        _currentState = EnemyAIState.Move;
                    }
                    break;

                case EnemyTacticalIntent.BossGroundSlam:
                    if (!_hasDealtDamageThisSwing)
                    {
                        _hasDealtDamageThisSwing = true;
                        if (_combatDirector != null)
                        {
                            _combatDirector.ResolveBossAoESlam(this, transform.position, radius: 4.8f, _damageCalculator);
                        }
                        else if (_targetDamageable != null && _targetDamageable.IsAlive)
                        {
                            Vector3 diff = _targetTransform.position - transform.position;
                            diff.y = 0f;
                            if (diff.magnitude <= 4.8f)
                            {
                                _damageCalculator.ResolveAttack(_stats, _targetDamageable, _health, new WeaponAttackModifier(8f, 1.25f), this);
                            }
                        }

                        _specialCooldownRemaining = 6.5f;
                    }

                    _stateTimer += deltaTime;
                    if (_stateTimer >= 0.35f)
                    {
                        _stateTimer = 0f;
                        _currentIntent = EnemyTacticalIntent.DirectEngage;
                        _currentState = EnemyAIState.AttackRecover;
                    }
                    break;

                case EnemyTacticalIntent.BossCharge:
                    float chargeSpeed = _stats.GetValue(StatType.MovementSpeed) * 2.45f;
                    MoveDirectlyWithObstacleAvoidanceAndGroundSnap(
                        _chargeTargetDirection * 4f,
                        4f,
                        chargeSpeed,
                        deltaTime,
                        snapToGround: true);

                    Vector3 toTarget = _targetTransform.position - transform.position;
                    toTarget.y = 0f;
                    if (!_hasDealtDamageThisSwing && toTarget.magnitude <= (_definition.AttackRange + 0.65f))
                    {
                        _hasDealtDamageThisSwing = true;
                        ResolveStandardOrParriedMeleeStrike(toTarget, bonusDamageMultiplier: 1.20f);
                        _specialCooldownRemaining = 7.0f;
                        _stateTimer = 0f;
                        _currentIntent = EnemyTacticalIntent.DirectEngage;
                        _currentState = EnemyAIState.AttackRecover;
                        return;
                    }

                    _stateTimer += deltaTime;
                    if (_stateTimer >= 0.75f)
                    {
                        _specialCooldownRemaining = 6.0f;
                        _stateTimer = 0f;
                        _currentIntent = EnemyTacticalIntent.DirectEngage;
                        _currentState = EnemyAIState.AttackRecover;
                    }
                    break;

                default:
                    _stateTimer = 0f;
                    _currentState = EnemyAIState.Move;
                    break;
            }
        }

        private Vector3 ComputeMoveDestination(float flatDistance)
        {
            Vector3 targetPos = _targetTransform.position;
            if (_combatDirector == null)
            {
                return targetPos;
            }

            // Fast skirmishers predict moving player velocity to cut off kiting paths
            if (_definition.Category == EnemyArchetypeCategory.Fast && flatDistance > 3.2f && flatDistance < 14f)
            {
                Vector3 leadOffset = _combatDirector.PlayerVelocity * Mathf.Clamp(flatDistance * 0.08f, 0.1f, 0.55f);
                return targetPos + leadOffset;
            }

            // Within 9m, claim an inner/outer tactical ring slot instead of stacking on targetPos
            if (flatDistance <= 9.0f)
            {
                bool useInner = _combatDirector.HasAttackToken(this) ||
                                _definition.Category == EnemyArchetypeCategory.Tank ||
                                _definition.Category == EnemyArchetypeCategory.Boss;
                bool preferRear = _definition.Category == EnemyArchetypeCategory.Fast;
                bool preferFront = _definition.Category == EnemyArchetypeCategory.Tank;

                return _combatDirector.AcquireTacticalRingPosition(
                    this,
                    _targetTransform,
                    useInnerRing: useInner,
                    preferRearFlank: preferRear,
                    preferFrontVanguard: preferFront);
            }

            return targetPos;
        }

        private void NavigateToDestination(
            Vector3 destination,
            Vector3 flatToFallback,
            float flatFallbackDist,
            float moveSpeed,
            float deltaTime)
        {
            if (_offMeshBridgeTimer > 0f)
            {
                _offMeshBridgeTimer -= deltaTime;
                MoveDirectlyWithObstacleAvoidanceAndGroundSnap(flatToFallback, flatFallbackDist, moveSpeed, deltaTime, snapToGround: true);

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
                    bool budgetGranted = _combatDirector == null || _combatDirector.TryConsumePathRequestBudget();
                    if (budgetGranted)
                    {
                        float nextInterval = _combatDirector != null
                            ? _combatDirector.GetRepathIntervalForLod(_combatDirector.EvaluateLodTier(transform.position))
                            : DefaultNavMeshPathRefreshInterval;
                        _navPathTimer = nextInterval;
                        _navAgent.SetDestination(destination);
                    }
                    else
                    {
                        // Retry on next frame without spiking NavMesh budget
                        _navPathTimer = 0.02f;
                    }
                }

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
                        _stuckTimer = 0f;
                        _offMeshBridgeTimer = 0.65f;
                        _navAgent.enabled = false;
                        MoveDirectlyWithObstacleAvoidanceAndGroundSnap(flatToFallback, flatFallbackDist, moveSpeed, deltaTime, snapToGround: true);
                        return;
                    }
                }
                else
                {
                    _stuckTimer = 0f;
                }

                Vector3 desiredVel = _navAgent.desiredVelocity;
                desiredVel.y = 0f;
                Vector3 lookDir = desiredVel.sqrMagnitude > 0.04f ? desiredVel : flatToFallback;
                RotateTowardsHorizontal(lookDir, deltaTime);
            }
            else if (flatFallbackDist > 0.001f)
            {
                MoveDirectlyWithObstacleAvoidanceAndGroundSnap(flatToFallback, flatFallbackDist, moveSpeed, deltaTime, snapToGround: false);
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
            Vector3 steeredDir = desiredDir;
            if (_enableObstacleAvoidance)
            {
                if (_avoidanceCacheTimer <= 0f)
                {
                    _cachedSteeredDir = ComputeObstacleAvoidanceDirection(desiredDir);
                    _avoidanceCacheTimer = ObstacleAvoidanceCacheInterval;
                }
                steeredDir = _cachedSteeredDir;
            }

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

            if (hit.collider == null || hit.collider.transform.root == selfRoot)
            {
                return false;
            }

            if (_targetTransform != null && hit.collider.transform.root == _targetTransform.root)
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
                    if (ResolveStandardOrParriedMeleeStrike(toTarget, bonusDamageMultiplier: 1f))
                    {
                        return;
                    }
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

        private bool ResolveStandardOrParriedMeleeStrike(Vector3 toTarget, float bonusDamageMultiplier)
        {
            if (_targetWeaponController == null && _targetTransform != null)
            {
                _targetWeaponController = _targetTransform.GetComponentInParent<MeleeWeaponController>();
            }

            if (_targetWeaponController != null && _targetWeaponController.TryParryIncomingAttack(this))
            {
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

                return true;
            }

            WeaponAttackModifier mod = Mathf.Approximately(bonusDamageMultiplier, 1f)
                ? WeaponAttackModifier.Default
                : new WeaponAttackModifier(0f, bonusDamageMultiplier);

            DamageResult hitResult = _damageCalculator.ResolveAttack(
                attackerStats: _stats,
                target: _targetDamageable,
                attackerHealth: _health,
                weaponModifier: mod,
                attackerSource: this);

            PlayerHitByEnemy?.Invoke(this, hitResult);
            return false;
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
                _justFinishedAttack = true;
                // Release attack token on recovery so another encircling enemy gets a turn
                _combatDirector?.ReleaseAttackToken(this);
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

        private void OnHealthDamaged(float damageAmount, object source)
        {
            _threatTable.RecordDamageThreat(source, damageAmount);
        }

        private void OnHealthDied(object killer)
        {
            _combatDirector?.UnregisterEnemy(this);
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
                if (_primaryPlayerDamageable is HealthComponent primaryHealth && primaryHealth.StatProvider != null)
                {
                    goldMultiplier = Mathf.Max(0.1f, primaryHealth.StatProvider.GetValue(StatType.GoldMultiplier));
                }
                else if (_targetDamageable is HealthComponent targetHealth && targetHealth.StatProvider != null)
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
