using System;
using System.Collections.Generic;
using GoldAndGore.Core;
using GoldAndGore.Presentation;
using GoldAndGore.Stats;
using UnityEngine;

namespace GoldAndGore.Combat
{
    public enum MeleeAttackPhase
    {
        Idle = 0,
        Windup = 1,
        Active = 2,
        Recovery = 3,
        ParryActive = 4,
        ParryRecovery = 5
    }

    /// <summary>
    /// Controls melee weapon attack cadence, active hit windows, non-allocating hitbox queries,
    /// per-swing target deduplication, timed defensive Parry windows, and damage resolution through <see cref="DamageCalculator"/>.
    /// </summary>
    public sealed class MeleeWeaponController : MonoBehaviour
    {
        private const int MaxOverlapColliders = 32;

        [Header("Dependencies")]
        [SerializeField]
        private WeaponDefinition _equippedWeapon;

        [SerializeField]
        private Transform _attackOrigin;

        [SerializeField]
        private LayerMask _targetLayers = ~0;

        [SerializeField]
        private Animator _animator;

        [SerializeField]
        private HealthComponent _ownerHealth;

        [SerializeField]
        private RunStateController _runStateController;

        [Header("Parry Tuning")]
        [SerializeField]
        [Min(0.05f)]
        private float _parryActiveDuration = 0.28f;

        [SerializeField]
        [Min(0.05f)]
        private float _parryRecoveryDuration = 0.20f;

        [SerializeField]
        [Min(0.1f)]
        private float _parryCooldownDuration = 0.85f;

        [SerializeField]
        [Min(0.2f)]
        private float _parryStunDurationSeconds = 1.6f;

        private readonly Collider[] _overlapBuffer = new Collider[MaxOverlapColliders];
        private readonly Dictionary<IDamageable, int> _hitsThisSwing = new Dictionary<IDamageable, int>();

        private IStatProvider _attackerStats;
        private IDamageable _attackerDamageable;
        private IRunStateProvider _runStateProvider;
        private DamageCalculator _damageCalculator;
        private WeaponInstance _equippedWeaponInstance;

        private MeleeAttackPhase _currentPhase = MeleeAttackPhase.Idle;
        private float _phaseTimer;
        private float _currentWindupDuration;
        private float _currentActiveDuration;
        private float _currentRecoveryDuration;
        private float _parryCooldownTimer;
        private bool _isInitialized;

        public WeaponDefinition EquippedWeapon => _equippedWeapon;
        public WeaponInstance EquippedWeaponInstance => _equippedWeaponInstance;
        public MeleeAttackPhase CurrentPhase => _currentPhase;
        public bool IsAttacking =>
            _currentPhase == MeleeAttackPhase.Windup ||
            _currentPhase == MeleeAttackPhase.Active ||
            _currentPhase == MeleeAttackPhase.Recovery;

        public bool IsHitWindowActive => _currentPhase == MeleeAttackPhase.Active;
        public bool IsParrying =>
            _currentPhase == MeleeAttackPhase.ParryActive ||
            _currentPhase == MeleeAttackPhase.ParryRecovery;

        public bool IsParryWindowActive => _currentPhase == MeleeAttackPhase.ParryActive;
        public float ParryCooldownRemaining => _parryCooldownTimer;
        public float ParryCooldownDuration => Mathf.Max(0.1f, _parryCooldownDuration);
        public float ParryStunDurationSeconds => Mathf.Max(0.2f, _parryStunDurationSeconds);

        /// <summary>
        /// Normalized [0..1] progress through the current <see cref="MeleeAttackPhase"/>.
        /// </summary>
        public float CurrentPhaseNormalizedProgress
        {
            get
            {
                switch (_currentPhase)
                {
                    case MeleeAttackPhase.Windup:
                        return _currentWindupDuration > 0.0001f ? Mathf.Clamp01(_phaseTimer / _currentWindupDuration) : 1f;
                    case MeleeAttackPhase.Active:
                        return _currentActiveDuration > 0.0001f ? Mathf.Clamp01(_phaseTimer / _currentActiveDuration) : 1f;
                    case MeleeAttackPhase.Recovery:
                        return _currentRecoveryDuration > 0.0001f ? Mathf.Clamp01(_phaseTimer / _currentRecoveryDuration) : 1f;
                    case MeleeAttackPhase.ParryActive:
                        return _parryActiveDuration > 0.0001f ? Mathf.Clamp01(_phaseTimer / _parryActiveDuration) : 1f;
                    case MeleeAttackPhase.ParryRecovery:
                        return _parryRecoveryDuration > 0.0001f ? Mathf.Clamp01(_phaseTimer / _parryRecoveryDuration) : 1f;
                    default:
                        return 0f;
                }
            }
        }

        public event Action<WeaponDefinition> AttackStarted;
        public event Action HitWindowOpened;
        public event Action HitWindowClosed;
        public event Action<IDamageable, DamageResult> TargetHit;
        public event Action AttackCompleted;
        public event Action AttackCancelled;
        public event Action ParryStarted;
        public event Action<object> ParrySucceeded;
        public event Action ParryCompleted;

        private void Awake()
        {
            if (!_isInitialized)
            {
                if (_ownerHealth == null)
                {
                    _ownerHealth = GetComponent<HealthComponent>();
                }

                Initialize(
                    attackerStats: _ownerHealth != null ? _ownerHealth.StatProvider : null,
                    attackerDamageable: _ownerHealth,
                    damageCalculator: new DamageCalculator(),
                    runStateProvider: _runStateController,
                    initialWeapon: _equippedWeapon);
            }
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        public void Initialize(
            IStatProvider attackerStats,
            IDamageable attackerDamageable,
            DamageCalculator damageCalculator = null,
            IRunStateProvider runStateProvider = null,
            WeaponDefinition initialWeapon = null)
        {
            UnsubscribeEvents();

            _attackerStats = attackerStats ?? new RuntimeStatBlock();
            _attackerDamageable = attackerDamageable;
            _damageCalculator = damageCalculator ?? new DamageCalculator();
            _runStateProvider = runStateProvider ?? _runStateController;

            if (initialWeapon != null)
            {
                _equippedWeapon = initialWeapon;
            }
            else if (_equippedWeapon == null)
            {
                _equippedWeapon = WeaponDefinition.CreateRuntimeDefault();
            }

            _equippedWeaponInstance = new WeaponInstance(_equippedWeapon, level: 1, acquiredWave: 1);

            if (_attackOrigin == null)
            {
                _attackOrigin = transform;
            }

            if (_attackerDamageable != null)
            {
                _attackerDamageable.Died += OnOwnerDied;
            }

            if (_runStateProvider != null)
            {
                _runStateProvider.StateChanged += OnRunStateChanged;
            }

            _parryCooldownTimer = 0f;
            CancelAttackInternal(notify: false);
            _isInitialized = true;
        }

        public void EquipWeapon(WeaponDefinition newWeapon)
        {
            if (newWeapon == null)
            {
                return;
            }

            EquipWeapon(new WeaponInstance(newWeapon, level: 1, acquiredWave: 1));
        }

        public void EquipWeapon(WeaponInstance weaponInstance)
        {
            if (weaponInstance == null || weaponInstance.Definition == null)
            {
                return;
            }

            if (_currentPhase != MeleeAttackPhase.Idle)
            {
                CancelAttack();
            }

            _equippedWeaponInstance = weaponInstance;
            _equippedWeapon = weaponInstance.Definition;
        }

        public void SetAttackOrigin(Transform origin)
        {
            _attackOrigin = origin != null ? origin : transform;
        }

        public bool CanStartAttack()
        {
            if (!_isInitialized)
            {
                return false;
            }

            if (_currentPhase != MeleeAttackPhase.Idle || _equippedWeapon == null)
            {
                return false;
            }

            if (_attackerDamageable != null && !_attackerDamageable.IsAlive)
            {
                return false;
            }

            if (_runStateProvider != null && !_runStateProvider.IsGameplayActive)
            {
                return false;
            }

            return true;
        }

        public bool TryStartAttack()
        {
            if (!_isInitialized)
            {
                Awake();
            }

            if (!CanStartAttack())
            {
                return false;
            }

            float attackSpeed = _attackerStats != null
                ? Mathf.Max(0.1f, _attackerStats.GetValue(StatType.AttackSpeed))
                : 1f;

            _currentWindupDuration = _equippedWeapon.WindupDuration / attackSpeed;
            _currentActiveDuration = _equippedWeapon.ActiveDuration / attackSpeed;
            _currentRecoveryDuration = _equippedWeapon.RecoveryDuration / attackSpeed;

            _hitsThisSwing.Clear();
            _currentPhase = MeleeAttackPhase.Windup;
            _phaseTimer = 0f;

            if (_animator != null && !string.IsNullOrEmpty(_equippedWeapon.AttackTriggerParameter))
            {
                _animator.SetTrigger(_equippedWeapon.AttackTriggerParameter);
            }

            GameAudioPresenter.Instance?.PlaySwordSwing();
            AttackStarted?.Invoke(_equippedWeapon);
            return true;
        }

        public bool CanStartParry()
        {
            if (!_isInitialized)
            {
                return false;
            }

            if (_parryCooldownTimer > 0f)
            {
                return false;
            }

            // Allow parrying from Idle or canceling an attack Windup into a defensive parry
            if (_currentPhase != MeleeAttackPhase.Idle && _currentPhase != MeleeAttackPhase.Windup)
            {
                return false;
            }

            if (_attackerDamageable != null && !_attackerDamageable.IsAlive)
            {
                return false;
            }

            if (_runStateProvider != null && !_runStateProvider.IsGameplayActive)
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Enters the active defensive Parry stance (<see cref="MeleeAttackPhase.ParryActive"/>).
        /// Any enemy attack striking during this window is negated and stuns the attacker.
        /// </summary>
        public bool TryStartParry()
        {
            if (!_isInitialized)
            {
                Awake();
            }

            if (!CanStartParry())
            {
                return false;
            }

            _hitsThisSwing.Clear();
            _currentPhase = MeleeAttackPhase.ParryActive;
            _phaseTimer = 0f;
            _parryCooldownTimer = Mathf.Max(0.1f, _parryCooldownDuration);

            ParryStarted?.Invoke();
            return true;
        }

        /// <summary>
        /// Evaluates an incoming enemy attack against the active parry window.
        /// If <see cref="IsParryWindowActive"/> is true, negates the attack, spawns parry sparks,
        /// resets the weapon to <see cref="MeleeAttackPhase.Idle"/> for an instant riposte, and returns true.
        /// </summary>
        public bool TryParryIncomingAttack(object attackerSource)
        {
            if (!IsParryWindowActive)
            {
                return false;
            }

            Transform origin = _attackOrigin != null ? _attackOrigin : transform;
            CombatVfxSpawner.SpawnParrySparksVfx(
                origin.position + (origin.forward * 0.85f),
                origin.forward);

            if (attackerSource is Component attackerComp && attackerComp != null)
            {
                FloatingDamageNumberSpawner.SpawnStatusText(
                    attackerComp.transform.position + (Vector3.up * 1.85f),
                    "PARRIED!",
                    new Color(1f, 0.86f, 0.22f, 1f));
            }

            GameAudioPresenter.Instance?.PlayParryClash();

            // Reward a successful parry by refunding cooldown and opening instant counter-attack readiness
            _parryCooldownTimer = 0.15f;
            _currentPhase = MeleeAttackPhase.Idle;
            _phaseTimer = 0f;

            ParrySucceeded?.Invoke(attackerSource);
            return true;
        }

        /// <summary>
        /// Advances the attack &amp; parry state machine and executes physics hit detection while in <see cref="MeleeAttackPhase.Active"/>.
        /// </summary>
        public void Tick(float deltaTime, bool performPhysicsQuery = true)
        {
            if (!_isInitialized || deltaTime <= 0f)
            {
                return;
            }

            if ((_attackerDamageable != null && !_attackerDamageable.IsAlive) ||
                (_runStateProvider != null && !_runStateProvider.IsGameplayActive))
            {
                CancelAttack();
                return;
            }

            if (_parryCooldownTimer > 0f)
            {
                _parryCooldownTimer = Mathf.Max(0f, _parryCooldownTimer - deltaTime);
            }

            if (_currentPhase == MeleeAttackPhase.Idle)
            {
                return;
            }

            _phaseTimer += deltaTime;

            if (_currentPhase == MeleeAttackPhase.ParryActive)
            {
                if (_phaseTimer >= _parryActiveDuration)
                {
                    _phaseTimer -= _parryActiveDuration;
                    _currentPhase = MeleeAttackPhase.ParryRecovery;
                }
                return;
            }

            if (_currentPhase == MeleeAttackPhase.ParryRecovery)
            {
                if (_phaseTimer >= _parryRecoveryDuration)
                {
                    _currentPhase = MeleeAttackPhase.Idle;
                    _phaseTimer = 0f;
                    ParryCompleted?.Invoke();
                }
                return;
            }

            if (_currentPhase == MeleeAttackPhase.Windup && _phaseTimer >= _currentWindupDuration)
            {
                _phaseTimer -= _currentWindupDuration;
                EnterActivePhase();
            }

            if (_currentPhase == MeleeAttackPhase.Active)
            {
                if (performPhysicsQuery)
                {
                    PerformHitDetection();
                }

                if (_phaseTimer >= _currentActiveDuration)
                {
                    _phaseTimer -= _currentActiveDuration;
                    EnterRecoveryPhase();
                }
            }

            if (_currentPhase == MeleeAttackPhase.Recovery && _phaseTimer >= _currentRecoveryDuration)
            {
                CompleteAttack();
            }
        }

        /// <summary>
        /// Performs a physics overlap query using the equipped weapon's hitbox configuration
        /// and resolves damage against any valid <see cref="IDamageable"/> targets found.
        /// </summary>
        public int PerformHitDetection()
        {
            if (_currentPhase != MeleeAttackPhase.Active || _equippedWeapon == null)
            {
                return 0;
            }

            Transform origin = _attackOrigin != null ? _attackOrigin : transform;
            Vector3 center = origin.TransformPoint(_equippedWeapon.HitboxLocalOffset);
            int colliderCount;

            if (_equippedWeapon.HitboxShape == MeleeHitboxShape.Sphere)
            {
                colliderCount = Physics.OverlapSphereNonAlloc(
                    center,
                    _equippedWeapon.HitboxSphereRadius,
                    _overlapBuffer,
                    _targetLayers,
                    QueryTriggerInteraction.Collide);
            }
            else
            {
                Vector3 halfExtents = _equippedWeapon.HitboxBoxSize * 0.5f;
                colliderCount = Physics.OverlapBoxNonAlloc(
                    center,
                    halfExtents,
                    _overlapBuffer,
                    origin.rotation,
                    _targetLayers,
                    QueryTriggerInteraction.Collide);
            }

            int hitsApplied = 0;
            for (int i = 0; i < colliderCount; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null)
                {
                    continue;
                }

                IDamageable target = ResolveDamageableFromCollider(col);
                if (TryHitTarget(target))
                {
                    hitsApplied++;
                }
            }

            return hitsApplied;
        }

        /// <summary>
        /// Evaluates a candidate <see cref="IDamageable"/> target during the active hit window.
        /// </summary>
        public bool TryHitTarget(IDamageable target)
        {
            if (_currentPhase != MeleeAttackPhase.Active || _equippedWeapon == null || target == null)
            {
                return false;
            }

            if (ReferenceEquals(target, _attackerDamageable) || !target.IsAlive)
            {
                return false;
            }

            if (_attackerDamageable != null &&
                _attackerDamageable.Team != CombatTeam.Neutral &&
                target.Team == _attackerDamageable.Team)
            {
                return false;
            }

            _hitsThisSwing.TryGetValue(target, out int existingHits);
            if (existingHits >= _equippedWeapon.MaxHitsPerTargetPerSwing)
            {
                return false;
            }

            _hitsThisSwing[target] = existingHits + 1;

            WeaponAttackModifier modifier = _equippedWeaponInstance != null
                ? _equippedWeaponInstance.ToAttackModifier()
                : _equippedWeapon.ToAttackModifier();

            DamageResult result = _damageCalculator.ResolveAttack(
                attackerStats: _attackerStats,
                target: target,
                attackerHealth: _attackerDamageable,
                weaponModifier: modifier,
                attackerSource: this);

            if (target is Component targetComponent && targetComponent != null)
            {
                Transform origin = _attackOrigin != null ? _attackOrigin : transform;
                Vector3 hitPos = targetComponent.transform.position + (Vector3.up * 1.05f);
                CombatVfxSpawner.SpawnBloodHitVfx(hitPos, origin.forward);
                FloatingDamageNumberSpawner.SpawnDamageNumber(
                    hitPos + (Vector3.up * 0.45f),
                    result.ActualDamageDealt,
                    result.IsCritical);
                GameAudioPresenter.Instance?.PlayMeleeHitAt(hitPos, result.IsCritical);
            }
            else
            {
                GameAudioPresenter.Instance?.PlayMeleeHit(result.IsCritical);
            }

            TargetHit?.Invoke(target, result);
            return true;
        }

        public void CancelAttack()
        {
            if (_currentPhase == MeleeAttackPhase.Idle)
            {
                return;
            }

            CancelAttackInternal(notify: true);
        }

        // Animation Event Hooks (with timed state fallback so missing events never lock hitboxes on)
        public void AnimationEvent_OpenHitWindow()
        {
            if (_currentPhase == MeleeAttackPhase.Windup)
            {
                _phaseTimer = 0f;
                EnterActivePhase();
            }
        }

        public void AnimationEvent_CloseHitWindow()
        {
            if (_currentPhase == MeleeAttackPhase.Active)
            {
                _phaseTimer = 0f;
                EnterRecoveryPhase();
            }
        }

        public void AnimationEvent_EndAttack()
        {
            if (_currentPhase != MeleeAttackPhase.Idle)
            {
                CompleteAttack();
            }
        }

        private void EnterActivePhase()
        {
            _currentPhase = MeleeAttackPhase.Active;
            HitWindowOpened?.Invoke();
        }

        private void EnterRecoveryPhase()
        {
            if (_currentPhase == MeleeAttackPhase.Active)
            {
                HitWindowClosed?.Invoke();
            }

            _currentPhase = MeleeAttackPhase.Recovery;
        }

        private void CompleteAttack()
        {
            if (_currentPhase == MeleeAttackPhase.Active)
            {
                HitWindowClosed?.Invoke();
            }

            _currentPhase = MeleeAttackPhase.Idle;
            _phaseTimer = 0f;
            _hitsThisSwing.Clear();
            AttackCompleted?.Invoke();
        }

        private void CancelAttackInternal(bool notify)
        {
            bool wasActive = _currentPhase == MeleeAttackPhase.Active;
            _currentPhase = MeleeAttackPhase.Idle;
            _phaseTimer = 0f;
            _hitsThisSwing.Clear();

            if (wasActive && notify)
            {
                HitWindowClosed?.Invoke();
            }

            if (notify)
            {
                AttackCancelled?.Invoke();
            }
        }

        private static IDamageable ResolveDamageableFromCollider(Collider col)
        {
            IDamageable direct = col.GetComponent<IDamageable>();
            if (direct != null)
            {
                return direct;
            }

            if (col.attachedRigidbody != null)
            {
                IDamageable rbTarget = col.attachedRigidbody.GetComponent<IDamageable>();
                if (rbTarget != null)
                {
                    return rbTarget;
                }
            }

            return col.GetComponentInParent<IDamageable>();
        }

        private void OnOwnerDied(object killer)
        {
            CancelAttack();
        }

        private void OnRunStateChanged(RunState previous, RunState current)
        {
            if (current != RunState.Playing)
            {
                CancelAttack();
            }
        }

        private void UnsubscribeEvents()
        {
            if (_attackerDamageable != null)
            {
                _attackerDamageable.Died -= OnOwnerDied;
            }

            if (_runStateProvider != null)
            {
                _runStateProvider.StateChanged -= OnRunStateChanged;
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (_equippedWeapon == null)
            {
                return;
            }

            Transform origin = _attackOrigin != null ? _attackOrigin : transform;
            Gizmos.color = _currentPhase == MeleeAttackPhase.Active
                ? new Color(0.1f, 1f, 0.2f, 0.45f)
                : new Color(1f, 0.85f, 0.1f, 0.35f);

            Matrix4x4 oldMatrix = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(
                origin.TransformPoint(_equippedWeapon.HitboxLocalOffset),
                origin.rotation,
                Vector3.one);

            if (_equippedWeapon.HitboxShape == MeleeHitboxShape.Sphere)
            {
                Gizmos.DrawWireSphere(Vector3.zero, _equippedWeapon.HitboxSphereRadius);
            }
            else
            {
                Gizmos.DrawWireCube(Vector3.zero, _equippedWeapon.HitboxBoxSize);
            }

            Gizmos.matrix = oldMatrix;
        }
    }
}
