using System;
using System.Collections.Generic;
using GoldAndGore.Allies;
using GoldAndGore.Combat;
using GoldAndGore.Player;
using GoldAndGore.Presentation;
using GoldAndGore.Stats;
using UnityEngine;
using UnityEngine.AI;

namespace GoldAndGore.Enemies.AI
{
    public enum EnemyAILodTier
    {
        Near = 0,
        Mid = 1,
        Far = 2
    }

    /// <summary>
    /// Centralized Tactical Combat Director &amp; Optimization Coordinator (Phase A Game AI):
    /// - **Attack Token Pool:** Limits simultaneous melee attackers so crowds encircle &amp; pressure fairly
    ///   (giving the player readable Parry windows instead of unfair simultaneous dogpiles).
    /// - **Dynamic Flanking Ring Slots:** Assigns NavMesh-validated inner engagement &amp; outer surround slots
    ///   with archetype preference (Fast skirmishers claim rear blind-spot slots; Tanks claim frontal vanguard slots).
    /// - **Shared World Blackboard &amp; Multi-Target Registry:** Tracks player velocity/parry/attack state and
    ///   living recruited <see cref="AllyActor"/>s for dynamic aggro switching.
    /// - **Performance Budgeting:** Caps NavMesh <c>SetDestination</c> calls per frame and computes distance-based AI LOD tiers.
    /// </summary>
    public sealed class EnemyCombatDirector : MonoBehaviour
    {
        public const int DefaultInnerRingSlots = 6;
        public const int DefaultOuterRingSlots = 10;
        public const float InnerRingRadius = 2.05f;
        public const float OuterRingRadius = 4.65f;
        public const float NearLodDistance = 12.0f;
        public const float MidLodDistance = 28.0f;

        [Header("Attack Token Tuning")]
        [SerializeField] [Min(1)] private int _baseMeleeAttackTokens = 2;
        [SerializeField] [Min(1)] private int _maxMeleeAttackTokens = 4;

        [Header("Pathfinding Budget")]
        [SerializeField] [Min(1)] private int _maxPathRequestsPerFrame = 4;

        private readonly List<EnemyActor> _registeredEnemies = new List<EnemyActor>(64);
        private readonly HashSet<EnemyActor> _activeMeleeTokenHolders = new HashSet<EnemyActor>();
        private readonly HashSet<EnemyActor> _activeBossTokenHolders = new HashSet<EnemyActor>();
        private readonly Dictionary<EnemyActor, int> _innerSlotAssignments = new Dictionary<EnemyActor, int>(16);
        private readonly Dictionary<EnemyActor, int> _outerSlotAssignments = new Dictionary<EnemyActor, int>(32);
        private readonly List<ThreatTargetCandidate> _candidateBuffer = new List<ThreatTargetCandidate>(16);
        private readonly List<EnemyActor> _pruneBuffer = new List<EnemyActor>(16);

        private Transform _playerTransform;
        private IDamageable _playerDamageable;
        private PlayerActor _playerActor;
        private MeleeWeaponController _playerWeaponController;
        private AllyManager _allyManager;

        private Vector3 _lastPlayerPosition;
        private Vector3 _estimatedPlayerVelocity;
        private int _currentWaveNumber = 1;
        private int _pathRequestsUsedThisFrame;
        private int _lastBudgetFrame = -1;
        private float _weatherVisibilityMultiplier = 1f;

        public int ActiveMeleeTokenCount => _activeMeleeTokenHolders.Count;
        public int ActiveBossTokenCount => _activeBossTokenHolders.Count;
        public int MaxCurrentMeleeTokens => ComputeAllowedMeleeTokens();
        public int RegisteredEnemyCount => _registeredEnemies.Count;
        public Vector3 PlayerVelocity => _estimatedPlayerVelocity;
        public float WeatherVisibilityMultiplier
        {
            get => _weatherVisibilityMultiplier;
            set => _weatherVisibilityMultiplier = Mathf.Clamp(value, 0.45f, 1.25f);
        }

        public bool IsPlayerCurrentlyAttacking =>
            _playerWeaponController != null && _playerWeaponController.IsAttacking;

        public bool IsPlayerCurrentlyParrying =>
            _playerWeaponController != null && _playerWeaponController.IsParrying;

        public void Initialize(
            Transform playerTransform,
            IDamageable playerDamageable,
            AllyManager allyManager = null)
        {
            _playerTransform = playerTransform;
            _playerDamageable = playerDamageable;
            _allyManager = allyManager;

            _playerActor = playerTransform != null ? playerTransform.GetComponentInParent<PlayerActor>() : null;
            _playerWeaponController = _playerActor != null
                ? _playerActor.WeaponController
                : (playerTransform != null ? playerTransform.GetComponentInParent<MeleeWeaponController>() : null);

            _lastPlayerPosition = _playerTransform != null ? _playerTransform.position : Vector3.zero;
            _estimatedPlayerVelocity = Vector3.zero;
            ResetForNewWave(1);
        }

        public void SetAllyManager(AllyManager allyManager)
        {
            _allyManager = allyManager;
        }

        public void ResetForNewWave(int waveNumber)
        {
            _currentWaveNumber = Mathf.Max(1, waveNumber);
            _registeredEnemies.Clear();
            _activeMeleeTokenHolders.Clear();
            _activeBossTokenHolders.Clear();
            _innerSlotAssignments.Clear();
            _outerSlotAssignments.Clear();
            _pathRequestsUsedThisFrame = 0;
        }

        private void Update()
        {
            TickBlackboard(Time.deltaTime);
        }

        public void TickBlackboard(float deltaTime)
        {
            if (_playerTransform != null && deltaTime > 0.0001f)
            {
                Vector3 currentPos = _playerTransform.position;
                Vector3 rawVel = (currentPos - _lastPlayerPosition) / deltaTime;
                rawVel.y = 0f;
                _estimatedPlayerVelocity = Vector3.Lerp(_estimatedPlayerVelocity, rawVel, Mathf.Clamp01(deltaTime * 10f));
                _lastPlayerPosition = currentPos;
            }

            PruneInactiveHolders();
        }

        public void RegisterEnemy(EnemyActor enemy)
        {
            if (enemy != null && !_registeredEnemies.Contains(enemy))
            {
                _registeredEnemies.Add(enemy);
            }
        }

        public void UnregisterEnemy(EnemyActor enemy)
        {
            if (enemy == null)
            {
                return;
            }

            _registeredEnemies.Remove(enemy);
            ReleaseAttackToken(enemy);
            ReleaseRingSlots(enemy);
        }

        /// <summary>
        /// Attempts to grant an Attack Token to <paramref name="enemy"/>.
        /// Bosses use a dedicated Boss Token pool so they always maintain pressure without starving standard enemies.
        /// </summary>
        public bool TryAcquireAttackToken(EnemyActor enemy)
        {
            if (enemy == null || !enemy.IsAlive)
            {
                return false;
            }

            PruneInactiveHolders();

            bool isBoss = enemy.Definition != null && enemy.Definition.Category == EnemyArchetypeCategory.Boss;
            if (isBoss)
            {
                if (_activeBossTokenHolders.Contains(enemy))
                {
                    return true;
                }

                if (_activeBossTokenHolders.Count < 2)
                {
                    _activeBossTokenHolders.Add(enemy);
                    return true;
                }

                return false;
            }

            if (_activeMeleeTokenHolders.Contains(enemy))
            {
                return true;
            }

            if (_activeMeleeTokenHolders.Count < ComputeAllowedMeleeTokens())
            {
                _activeMeleeTokenHolders.Add(enemy);
                return true;
            }

            return false;
        }

        public bool HasAttackToken(EnemyActor enemy)
        {
            if (enemy == null)
            {
                return false;
            }

            return _activeMeleeTokenHolders.Contains(enemy) || _activeBossTokenHolders.Contains(enemy);
        }

        public void ReleaseAttackToken(EnemyActor enemy)
        {
            if (enemy == null)
            {
                return;
            }

            _activeMeleeTokenHolders.Remove(enemy);
            _activeBossTokenHolders.Remove(enemy);
        }

        /// <summary>
        /// Frame-budgeted permission for calling <c>NavMeshAgent.SetDestination</c> so bursts of spawns
        /// never spike pathfinding CPU time on the same frame.
        /// </summary>
        public bool TryConsumePathRequestBudget()
        {
            int frame = Time.frameCount;
            if (frame != _lastBudgetFrame)
            {
                _lastBudgetFrame = frame;
                _pathRequestsUsedThisFrame = 0;
            }

            if (_pathRequestsUsedThisFrame >= Mathf.Max(1, _maxPathRequestsPerFrame))
            {
                return false;
            }

            _pathRequestsUsedThisFrame++;
            return true;
        }

        /// <summary>
        /// Computes distance-based AI LOD tier for throttling repath and perception frequencies.
        /// </summary>
        public EnemyAILodTier EvaluateLodTier(Vector3 enemyPosition)
        {
            if (_playerTransform == null)
            {
                return EnemyAILodTier.Near;
            }

            float dist = FlatDistance(enemyPosition, _playerTransform.position);
            if (dist <= NearLodDistance)
            {
                return EnemyAILodTier.Near;
            }

            if (dist <= MidLodDistance)
            {
                return EnemyAILodTier.Mid;
            }

            return EnemyAILodTier.Far;
        }

        public float GetRepathIntervalForLod(EnemyAILodTier lod)
        {
            switch (lod)
            {
                case EnemyAILodTier.Near:
                    return 0.14f;
                case EnemyAILodTier.Mid:
                    return 0.30f;
                default:
                    return 0.58f;
            }
        }

        /// <summary>
        /// Populates a reusable buffer of all living hostile targets (Player + recruited Allies)
        /// for multi-target threat/perception evaluation.
        /// </summary>
        public IReadOnlyList<ThreatTargetCandidate> GetLivingTargetCandidates()
        {
            _candidateBuffer.Clear();

            if (_playerTransform != null && _playerDamageable != null && _playerDamageable.IsAlive)
            {
                _candidateBuffer.Add(new ThreatTargetCandidate(_playerTransform, _playerDamageable, isPlayer: true));
            }

            if (_allyManager != null)
            {
                IReadOnlyList<AllyActor> allies = _allyManager.ActiveAllies;
                for (int i = 0; i < allies.Count; i++)
                {
                    AllyActor ally = allies[i];
                    if (ally != null && ally.gameObject.activeInHierarchy && ally.IsAlive && ally.Health != null)
                    {
                        _candidateBuffer.Add(new ThreatTargetCandidate(ally.transform, ally.Health, isPlayer: false));
                    }
                }
            }

            return _candidateBuffer;
        }

        /// <summary>
        /// Computes a tactical NavMesh-validated ring slot around <paramref name="targetTransform"/>.
        /// - <paramref name="preferRearFlank"/> biases Fast skirmishers toward the target's blind spot.
        /// - <paramref name="preferFrontVanguard"/> biases Tank brutes directly in front of the target.
        /// </summary>
        public Vector3 AcquireTacticalRingPosition(
            EnemyActor enemy,
            Transform targetTransform,
            bool useInnerRing,
            bool preferRearFlank = false,
            bool preferFrontVanguard = false)
        {
            if (targetTransform == null)
            {
                return enemy != null ? enemy.transform.position : Vector3.zero;
            }

            Dictionary<EnemyActor, int> map = useInnerRing ? _innerSlotAssignments : _outerSlotAssignments;
            Dictionary<EnemyActor, int> otherMap = useInnerRing ? _outerSlotAssignments : _innerSlotAssignments;
            int slotCount = useInnerRing ? DefaultInnerRingSlots : DefaultOuterRingSlots;
            float ringRadius = useInnerRing ? InnerRingRadius : OuterRingRadius;

            if (enemy != null)
            {
                otherMap.Remove(enemy);
            }

            Vector3 targetPos = targetTransform.position;
            Vector3 targetForward = targetTransform.forward;
            targetForward.y = 0f;
            if (targetForward.sqrMagnitude < 0.001f)
            {
                targetForward = Vector3.forward;
            }
            targetForward.Normalize();

            int bestSlot = -1;
            float bestCost = float.MaxValue;
            Vector3 bestPos = targetPos;

            for (int slot = 0; slot < slotCount; slot++)
            {
                if (IsSlotOccupiedByOther(map, slot, enemy))
                {
                    continue;
                }

                Vector3 slotDir = ComputeSlotDirection(slot, slotCount, targetForward);
                Vector3 candidatePos = targetPos + (slotDir * ringRadius);

                // Validate on NavMesh if a baked NavMesh exists around the target
                if (NavMesh.SamplePosition(candidatePos, out NavMeshHit hit, 1.8f, NavMesh.AllAreas))
                {
                    candidatePos = hit.position;
                }

                float travelDist = enemy != null ? FlatDistance(enemy.transform.position, candidatePos) : 0f;
                float facingDot = Vector3.Dot(slotDir, targetForward); // +1 in front of target, -1 behind target

                float roleBias = 0f;
                if (preferRearFlank)
                {
                    // Strongly reward slots behind or flanking the target
                    roleBias = facingDot * 4.5f;
                }
                else if (preferFrontVanguard)
                {
                    // Strongly reward frontal slots directly blocking the target
                    roleBias = -facingDot * 4.5f;
                }

                float cost = travelDist + roleBias;
                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestSlot = slot;
                    bestPos = candidatePos;
                }
            }

            if (bestSlot >= 0 && enemy != null)
            {
                map[enemy] = bestSlot;
                return bestPos;
            }

            // Fallback radial position if all slots are full
            float fallbackAngle = enemy != null ? (Mathf.Abs(enemy.GetHashCode()) & 15) * (360f / 16f) : 0f;
            Vector3 fallbackDir = Quaternion.Euler(0f, fallbackAngle, 0f) * targetForward;
            return targetPos + (fallbackDir * ringRadius);
        }

        public void ReleaseRingSlots(EnemyActor enemy)
        {
            if (enemy == null)
            {
                return;
            }

            _innerSlotAssignments.Remove(enemy);
            _outerSlotAssignments.Remove(enemy);
        }

        /// <summary>
        /// Counts living allied enemies within <paramref name="radius"/> of <paramref name="center"/>
        /// (used for Peasant Pack Morale and Elite Queen tactical rally evaluation).
        /// </summary>
        public int CountLivingAlliesNear(Vector3 center, float radius, EnemyActor exclude = null)
        {
            float rSq = radius * radius;
            int count = 0;
            for (int i = 0; i < _registeredEnemies.Count; i++)
            {
                EnemyActor other = _registeredEnemies[i];
                if (other == null || ReferenceEquals(other, exclude) || !other.IsAlive || !other.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Vector3 diff = other.transform.position - center;
                diff.y = 0f;
                if (diff.sqrMagnitude <= rSq)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// Applies the Crimson Queen's Royal Rally buff (temporary MovementSpeed + AttackSpeed modifiers)
        /// to all living enemies within <paramref name="radius"/> of <paramref name="caster"/>.
        /// </summary>
        public int ApplyRoyalRallyBuff(EnemyActor caster, float radius = 10.5f, float durationSeconds = 5.5f)
        {
            if (caster == null)
            {
                return 0;
            }

            float rSq = radius * radius;
            int buffedCount = 0;
            Vector3 origin = caster.transform.position;

            for (int i = 0; i < _registeredEnemies.Count; i++)
            {
                EnemyActor ally = _registeredEnemies[i];
                if (ally == null || !ally.IsAlive || !ally.gameObject.activeInHierarchy || ally.Stats == null)
                {
                    continue;
                }

                Vector3 diff = ally.transform.position - origin;
                diff.y = 0f;
                if (diff.sqrMagnitude > rSq)
                {
                    continue;
                }

                ally.Stats.AddModifier(new StatModifier(
                    stat: StatType.MovementSpeed,
                    operation: StatModifierOperation.AdditivePercent,
                    value: 0.22f,
                    source: caster,
                    durationSeconds: durationSeconds,
                    stackingPolicy: StatStackingPolicy.ReplaceSource));

                ally.Stats.AddModifier(new StatModifier(
                    stat: StatType.AttackSpeed,
                    operation: StatModifierOperation.AdditivePercent,
                    value: 0.25f,
                    source: caster,
                    durationSeconds: durationSeconds,
                    stackingPolicy: StatStackingPolicy.ReplaceSource));

                buffedCount++;
            }

            CombatVfxSpawner.SpawnWeaponDropBeaconVfx(origin, new Color(0.95f, 0.22f, 0.34f, 1f));
            FloatingDamageNumberSpawner.SpawnStatusText(
                origin + (Vector3.up * 2.35f),
                "ROYAL RALLY!",
                new Color(1f, 0.35f, 0.42f, 1f));

            return buffedCount;
        }

        /// <summary>
        /// Applies AoE Boss Ground Slam damage to all living hostile targets (Player + Allies) within <paramref name="radius"/>.
        /// </summary>
        public int ResolveBossAoESlam(
            EnemyActor boss,
            Vector3 slamCenter,
            float radius,
            DamageCalculator damageCalculator)
        {
            if (boss == null || boss.Stats == null || damageCalculator == null)
            {
                return 0;
            }

            IReadOnlyList<ThreatTargetCandidate> targets = GetLivingTargetCandidates();
            int hits = 0;
            float rSq = radius * radius;
            var slamModifier = new WeaponAttackModifier(bonusBaseDamage: 8f, damageMultiplier: 1.25f);

            for (int i = 0; i < targets.Count; i++)
            {
                ThreatTargetCandidate cand = targets[i];
                if (cand.Transform == null || cand.Damageable == null || !cand.Damageable.IsAlive)
                {
                    continue;
                }

                Vector3 diff = cand.Transform.position - slamCenter;
                diff.y = 0f;
                if (diff.sqrMagnitude > rSq)
                {
                    continue;
                }

                damageCalculator.ResolveAttack(
                    attackerStats: boss.Stats,
                    target: cand.Damageable,
                    attackerHealth: boss.Health,
                    weaponModifier: slamModifier,
                    attackerSource: boss);

                hits++;
            }

            CombatVfxSpawner.SpawnGoreDeathVfx(slamCenter);
            CombatVfxSpawner.SpawnParrySparksVfx(slamCenter + (Vector3.up * 0.4f), Vector3.up);
            FloatingDamageNumberSpawner.SpawnStatusText(
                slamCenter + (Vector3.up * 2.4f),
                "GROUND SLAM!",
                new Color(1f, 0.42f, 0.16f, 1f));

            if (_playerActor != null && _playerActor.CameraController != null &&
                FlatDistance(_playerActor.transform.position, slamCenter) <= radius * 2.2f)
            {
                _playerActor.CameraController.AddCameraShake(0.55f);
            }

            return hits;
        }

        private int ComputeAllowedMeleeTokens()
        {
            int waveBonus = _currentWaveNumber >= 25 ? 2 : (_currentWaveNumber >= 6 ? 1 : 0);
            return Mathf.Clamp(_baseMeleeAttackTokens + waveBonus, 1, Mathf.Max(1, _maxMeleeAttackTokens));
        }

        private void PruneInactiveHolders()
        {
            PruneTokenSet(_activeMeleeTokenHolders);
            PruneTokenSet(_activeBossTokenHolders);

            for (int i = _registeredEnemies.Count - 1; i >= 0; i--)
            {
                EnemyActor e = _registeredEnemies[i];
                if (e == null || !e.IsAlive || !e.gameObject.activeInHierarchy)
                {
                    _registeredEnemies.RemoveAt(i);
                    if (e != null)
                    {
                        _innerSlotAssignments.Remove(e);
                        _outerSlotAssignments.Remove(e);
                    }
                }
            }
        }

        private void PruneTokenSet(HashSet<EnemyActor> set)
        {
            if (set.Count == 0)
            {
                return;
            }

            _pruneBuffer.Clear();
            foreach (EnemyActor holder in set)
            {
                if (holder == null ||
                    !holder.IsAlive ||
                    !holder.gameObject.activeInHierarchy ||
                    holder.CurrentState == EnemyAIState.Stunned ||
                    holder.CurrentState == EnemyAIState.Dead)
                {
                    _pruneBuffer.Add(holder);
                }
            }

            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                set.Remove(_pruneBuffer[i]);
            }

            _pruneBuffer.Clear();
        }

        private static bool IsSlotOccupiedByOther(Dictionary<EnemyActor, int> map, int slotIndex, EnemyActor requester)
        {
            foreach (KeyValuePair<EnemyActor, int> pair in map)
            {
                if (pair.Value == slotIndex &&
                    pair.Key != null &&
                    !ReferenceEquals(pair.Key, requester) &&
                    pair.Key.IsAlive &&
                    pair.Key.gameObject.activeInHierarchy)
                {
                    return true;
                }
            }

            return false;
        }

        private static Vector3 ComputeSlotDirection(int slotIndex, int slotCount, Vector3 referenceForward)
        {
            float angleDeg = (slotIndex / (float)slotCount) * 360f;
            return (Quaternion.Euler(0f, angleDeg, 0f) * referenceForward).normalized;
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt((dx * dx) + (dz * dz));
        }
    }
}
