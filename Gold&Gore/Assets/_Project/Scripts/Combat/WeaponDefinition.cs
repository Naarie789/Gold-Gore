using UnityEngine;

namespace GoldAndGore.Combat
{
    public enum MeleeHitboxShape
    {
        Box = 0,
        Sphere = 1
    }

    /// <summary>
    /// Designer-configurable ScriptableObject definition for a melee weapon.
    /// Runtime attack state lives in <see cref="MeleeWeaponController"/> so this asset is never mutated at runtime.
    /// </summary>
    [CreateAssetMenu(fileName = "WeaponDefinition", menuName = "GoldAndGore/Combat/Weapon Definition")]
    public sealed class WeaponDefinition : ScriptableObject
    {
        [Header("Identity & Visuals")]
        [SerializeField]
        private string _displayName = "Longsword";

        [SerializeField]
        private Sprite _icon;

        [Tooltip("Optional weapon visual prefab (e.g., from Assets/VertexModeler/LowpolyMedievalWeaponPack/Prefab).")]
        [SerializeField]
        private GameObject _visualPrefab;

        [Header("Combat Stats")]
        [SerializeField]
        [Min(0f)]
        private float _bonusBaseDamage = 10f;

        [SerializeField]
        [Min(0.01f)]
        private float _damageMultiplier = 1f;

        [SerializeField]
        [Range(0f, 1f)]
        private float _bonusCriticalChance;

        [SerializeField]
        [Min(0f)]
        private float _bonusCriticalDamage;

        [SerializeField]
        [Min(0f)]
        private float _knockbackForce = 3f;

        [Tooltip("Maximum times a single attack swing can damage the same target. Defaults to 1.")]
        [SerializeField]
        [Min(1)]
        private int _maxHitsPerTargetPerSwing = 1;

        [Header("Attack Timing (at 1.0 Attack Speed)")]
        [SerializeField]
        [Min(0.01f)]
        private float _windupDuration = 0.12f;

        [SerializeField]
        [Min(0.02f)]
        private float _activeDuration = 0.16f;

        [SerializeField]
        [Min(0.01f)]
        private float _recoveryDuration = 0.22f;

        [Tooltip("If true, Animation Events can open/close the hit window early, while timed durations act as a safety fallback if clips or events are missing.")]
        [SerializeField]
        private bool _useAnimationEvents;

        [SerializeField]
        private string _attackTriggerParameter = "Attack";

        [Header("Hitbox Geometry (Relative to Attack Origin)")]
        [SerializeField]
        private MeleeHitboxShape _hitboxShape = MeleeHitboxShape.Box;

        [SerializeField]
        private Vector3 _hitboxLocalOffset = new Vector3(0f, 0f, 1.35f);

        [SerializeField]
        private Vector3 _hitboxBoxSize = new Vector3(1.2f, 1.0f, 1.6f);

        [SerializeField]
        [Min(0.05f)]
        private float _hitboxSphereRadius = 0.9f;

        public string DisplayName => _displayName;
        public Sprite Icon => _icon;
        public GameObject VisualPrefab => _visualPrefab;
        public float BonusBaseDamage => _bonusBaseDamage;
        public float DamageMultiplier => _damageMultiplier;
        public float BonusCriticalChance => _bonusCriticalChance;
        public float BonusCriticalDamage => _bonusCriticalDamage;
        public float KnockbackForce => _knockbackForce;
        public int MaxHitsPerTargetPerSwing => Mathf.Max(1, _maxHitsPerTargetPerSwing);
        public float WindupDuration => Mathf.Max(0.01f, _windupDuration);
        public float ActiveDuration => Mathf.Max(0.02f, _activeDuration);
        public float RecoveryDuration => Mathf.Max(0.01f, _recoveryDuration);
        public float TotalBaseAttackDuration => WindupDuration + ActiveDuration + RecoveryDuration;
        public bool UseAnimationEvents => _useAnimationEvents;
        public string AttackTriggerParameter => _attackTriggerParameter;
        public MeleeHitboxShape HitboxShape => _hitboxShape;
        public Vector3 HitboxLocalOffset => _hitboxLocalOffset;
        public Vector3 HitboxBoxSize => _hitboxBoxSize;
        public float HitboxSphereRadius => Mathf.Max(0.05f, _hitboxSphereRadius);

        public WeaponAttackModifier ToAttackModifier()
        {
            return new WeaponAttackModifier(
                bonusBaseDamage: _bonusBaseDamage,
                damageMultiplier: _damageMultiplier,
                bonusCriticalChance: _bonusCriticalChance,
                bonusCriticalDamage: _bonusCriticalDamage);
        }

        public static WeaponDefinition CreateRuntimeDefault(
            string displayName = "Longsword",
            float bonusBaseDamage = 10f,
            float windupDuration = 0.12f,
            float activeDuration = 0.16f,
            float recoveryDuration = 0.22f,
            int maxHitsPerTargetPerSwing = 1)
        {
            var def = CreateInstance<WeaponDefinition>();
            def._displayName = displayName;
            def._bonusBaseDamage = Mathf.Max(0f, bonusBaseDamage);
            def._damageMultiplier = 1f;
            def._windupDuration = Mathf.Max(0.01f, windupDuration);
            def._activeDuration = Mathf.Max(0.02f, activeDuration);
            def._recoveryDuration = Mathf.Max(0.01f, recoveryDuration);
            def._maxHitsPerTargetPerSwing = Mathf.Max(1, maxHitsPerTargetPerSwing);
            return def;
        }
    }
}
