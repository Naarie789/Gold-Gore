using System.Collections.Generic;
using GoldAndGore.Allies;
using GoldAndGore.Combat;
using GoldAndGore.Stats;
using UnityEngine;

namespace GoldAndGore.Enemies.AI
{
    public readonly struct ThreatTargetCandidate
    {
        public readonly Transform Transform;
        public readonly IDamageable Damageable;
        public readonly bool IsPlayer;

        public ThreatTargetCandidate(Transform transform, IDamageable damageable, bool isPlayer)
        {
            Transform = transform;
            Damageable = damageable;
            IsPlayer = isPlayer;
        }
    }

    /// <summary>
    /// Multi-target perception and aggro/threat table for an <see cref="EnemyActor"/>.
    /// Tracks decaying damage-based threat, proximity urgency, line-of-sight awareness (modulated by weather visibility),
    /// and target-switch hysteresis so enemies naturally react to both the player and recruited <see cref="AllyActor"/>s
    /// without flickering back and forth.
    /// </summary>
    public sealed class EnemyThreatTable
    {
        private const float ThreatDecayPerSecond = 8.0f;
        private const float CurrentTargetHysteresisMultiplier = 1.18f;
        private const float PlayerBaseBias = 5.5f;
        private const float BaseLineOfSightRange = 22.0f;

        private struct ThreatEntry
        {
            public IDamageable Target;
            public float AccumulatedDamageThreat;
        }

        private readonly List<ThreatEntry> _entries = new List<ThreatEntry>(8);
        private IDamageable _currentTarget;

        public IDamageable CurrentTarget => _currentTarget;

        public void Reset()
        {
            _entries.Clear();
            _currentTarget = null;
        }

        /// <summary>
        /// Decays stored damage threat over time so older hits gradually fade.
        /// </summary>
        public void TickDecay(float deltaTime)
        {
            if (deltaTime <= 0f || _entries.Count == 0)
            {
                return;
            }

            float decay = ThreatDecayPerSecond * deltaTime;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                ThreatEntry entry = _entries[i];
                if (entry.Target == null || !entry.Target.IsAlive)
                {
                    _entries.RemoveAt(i);
                    continue;
                }

                entry.AccumulatedDamageThreat = Mathf.Max(0f, entry.AccumulatedDamageThreat - decay);
                if (entry.AccumulatedDamageThreat <= 0.01f)
                {
                    _entries.RemoveAt(i);
                }
                else
                {
                    _entries[i] = entry;
                }
            }
        }

        /// <summary>
        /// Adds aggro threat when an attacker (player weapon controller, ally actor, or damageable) damages this enemy.
        /// </summary>
        public void RecordDamageThreat(object attackerSource, float damageAmount)
        {
            if (attackerSource == null || damageAmount <= 0f)
            {
                return;
            }

            IDamageable attackerDamageable = ResolveAttackerDamageable(attackerSource);
            if (attackerDamageable == null || !attackerDamageable.IsAlive)
            {
                return;
            }

            // Allies generate slightly higher peel threat per hit so bodyguard companions can genuinely draw aggro
            float threatWeight = attackerSource is AllyActor ? 1.45f : 1.10f;
            float addedThreat = damageAmount * threatWeight;

            for (int i = 0; i < _entries.Count; i++)
            {
                if (ReferenceEquals(_entries[i].Target, attackerDamageable))
                {
                    ThreatEntry updated = _entries[i];
                    updated.AccumulatedDamageThreat = Mathf.Min(400f, updated.AccumulatedDamageThreat + addedThreat);
                    _entries[i] = updated;
                    return;
                }
            }

            _entries.Add(new ThreatEntry
            {
                Target = attackerDamageable,
                AccumulatedDamageThreat = Mathf.Min(400f, addedThreat)
            });
        }

        public float GetRecordedDamageThreat(IDamageable target)
        {
            if (target == null)
            {
                return 0f;
            }

            for (int i = 0; i < _entries.Count; i++)
            {
                if (ReferenceEquals(_entries[i].Target, target))
                {
                    return _entries[i].AccumulatedDamageThreat;
                }
            }

            return 0f;
        }

        /// <summary>
        /// Evaluates all living candidates (player + recruited allies) and returns the highest-threat target.
        /// </summary>
        public ThreatTargetCandidate SelectBestTarget(
            Vector3 observerPosition,
            IReadOnlyList<ThreatTargetCandidate> candidates,
            float weatherVisibilityMultiplier = 1f,
            bool checkLineOfSight = true)
        {
            ThreatTargetCandidate best = default;
            float bestScore = float.MinValue;
            float effectiveLosRange = BaseLineOfSightRange * Mathf.Clamp(weatherVisibilityMultiplier, 0.45f, 1.2f);

            if (candidates == null || candidates.Count == 0)
            {
                _currentTarget = null;
                return default;
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                ThreatTargetCandidate cand = candidates[i];
                if (cand.Transform == null || cand.Damageable == null || !cand.Damageable.IsAlive)
                {
                    continue;
                }

                Vector3 toCand = cand.Transform.position - observerPosition;
                float flatDist = new Vector2(toCand.x, toCand.z).magnitude;

                float proximityScore = 26f / (1f + (flatDist * 0.42f));
                float damageThreat = GetRecordedDamageThreat(cand.Damageable);
                float baseBias = cand.IsPlayer ? PlayerBaseBias : 0f;

                float losBonus = 0f;
                if (checkLineOfSight && flatDist <= effectiveLosRange)
                {
                    if (HasClearLineOfSight(observerPosition, cand.Transform))
                    {
                        losBonus = 6.5f;
                    }
                }
                else if (!checkLineOfSight && flatDist <= effectiveLosRange)
                {
                    losBonus = 4.0f;
                }

                float totalScore = proximityScore + damageThreat + baseBias + losBonus;

                // Apply stickiness hysteresis to the currently locked target to prevent target thrashing
                if (ReferenceEquals(cand.Damageable, _currentTarget))
                {
                    totalScore *= CurrentTargetHysteresisMultiplier;
                }

                if (totalScore > bestScore)
                {
                    bestScore = totalScore;
                    best = cand;
                }
            }

            _currentTarget = best.Damageable;
            return best;
        }

        private static bool HasClearLineOfSight(Vector3 observerPosition, Transform targetTransform)
        {
            Vector3 eyeOrigin = observerPosition + (Vector3.up * 1.45f);
            Vector3 targetChest = targetTransform.position + (Vector3.up * 1.15f);
            Vector3 dir = targetChest - eyeOrigin;
            float dist = dir.magnitude;
            if (dist <= 0.35f)
            {
                return true;
            }

            if (Physics.Raycast(eyeOrigin, dir / dist, out RaycastHit hit, dist, ~0, QueryTriggerInteraction.Ignore))
            {
                return hit.collider == null || hit.collider.transform.root == targetTransform.root;
            }

            return true;
        }

        private static IDamageable ResolveAttackerDamageable(object attackerSource)
        {
            if (attackerSource is IDamageable directDamageable)
            {
                return directDamageable;
            }

            if (attackerSource is AllyActor ally && ally != null)
            {
                return ally.Health;
            }

            if (attackerSource is Component comp && comp != null)
            {
                return comp.GetComponentInParent<HealthComponent>() ?? comp.GetComponentInParent<IDamageable>();
            }

            return null;
        }
    }
}
