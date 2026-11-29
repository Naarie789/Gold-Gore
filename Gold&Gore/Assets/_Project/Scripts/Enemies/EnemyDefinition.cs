using UnityEngine;

namespace GoldAndGore.Enemies
{
    public enum EnemyArchetypeCategory
    {
        Basic = 0,
        Fast = 1,
        Tank = 2,
        Elite = 3,
        Boss = 4
    }

    /// <summary>
    /// Designer-configurable ScriptableObject definition for an enemy archetype
    /// (e.g., Peasant, City Dweller, Rich Citizen, Queen, King from Free Medieval 3D People Low Poly Pack).
    /// Wave scaling is applied to runtime <see cref="EnemyActor"/> instances; this asset is never mutated during play.
    /// </summary>
    [CreateAssetMenu(fileName = "EnemyDefinition", menuName = "GoldAndGore/Enemies/Enemy Definition")]
    public sealed class EnemyDefinition : ScriptableObject
    {
        [Header("Identity & Visuals")]
        [SerializeField]
        private string _archetypeId = "peasant_basic";

        [SerializeField]
        private string _displayName = "Mad Peasant";

        [SerializeField]
        private EnemyArchetypeCategory _category = EnemyArchetypeCategory.Basic;

        [Tooltip("Assign one of the models/prefabs from Assets/Free Medieval 3D People Low Poly Pack.")]
        [SerializeField]
        private GameObject _visualPrefab;

        [Tooltip("Optional palette texture (e.g. Assets/Free Medieval 3D People Low Poly Pack/texture/people_texture_map.png) applied to enemy renderers.")]
        [SerializeField]
        private Texture2D _visualTexture;

        [Header("Base Attributes (Wave 1)")]
        [SerializeField]
        [Min(1f)]
        private float _baseHealth = 60f;

        [SerializeField]
        private float _baseArmor = 10f;

        [SerializeField]
        [Min(1f)]
        private float _baseDamage = 8f;

        [SerializeField]
        [Range(0f, 1f)]
        private float _baseArmorPenetration;

        [SerializeField]
        [Min(0.1f)]
        private float _baseAttackSpeed = 1f;

        [SerializeField]
        [Range(0f, 1f)]
        private float _baseCriticalChance;

        [SerializeField]
        [Min(1f)]
        private float _baseCriticalDamage = 1.5f;

        [SerializeField]
        [Min(0.5f)]
        private float _baseMovementSpeed = 4.2f;

        [Header("Melee AI & Telegraph Timing")]
        [SerializeField]
        [Min(0.5f)]
        private float _attackRange = 1.85f;

        [SerializeField]
        [Min(0.3f)]
        private float _stoppingDistance = 1.45f;

        [Tooltip("Readable telegraph wind-up duration before the attack active window opens.")]
        [SerializeField]
        [Min(0.05f)]
        private float _attackWindupDuration = 0.35f;

        [SerializeField]
        [Min(0.02f)]
        private float _attackActiveDuration = 0.15f;

        [SerializeField]
        [Min(0.05f)]
        private float _attackRecoveryDuration = 0.65f;

        [SerializeField]
        [Min(30f)]
        private float _turnSpeedDegreesPerSecond = 360f;

        [Header("Economy")]
        [SerializeField]
        [Min(1)]
        private int _baseGoldReward = 10;

        public string ArchetypeId => _archetypeId;
        public string DisplayName => _displayName;
        public EnemyArchetypeCategory Category => _category;
        public GameObject VisualPrefab => _visualPrefab;
        public Texture2D VisualTexture => _visualTexture;

        public float BaseHealth => Mathf.Max(1f, _baseHealth);
        public float BaseArmor => _baseArmor;
        public float BaseDamage => Mathf.Max(1f, _baseDamage);
        public float BaseArmorPenetration => Mathf.Clamp01(_baseArmorPenetration);
        public float BaseAttackSpeed => Mathf.Max(0.1f, _baseAttackSpeed);
        public float BaseCriticalChance => Mathf.Clamp01(_baseCriticalChance);
        public float BaseCriticalDamage => Mathf.Max(1f, _baseCriticalDamage);
        public float BaseMovementSpeed => Mathf.Max(0.5f, _baseMovementSpeed);

        public float AttackRange => Mathf.Max(0.5f, _attackRange);
        public float StoppingDistance => Mathf.Clamp(_stoppingDistance, 0.3f, AttackRange);
        public float AttackWindupDuration => Mathf.Max(0.05f, _attackWindupDuration);
        public float AttackActiveDuration => Mathf.Max(0.02f, _attackActiveDuration);
        public float AttackRecoveryDuration => Mathf.Max(0.05f, _attackRecoveryDuration);
        public float TurnSpeedDegreesPerSecond => Mathf.Max(30f, _turnSpeedDegreesPerSecond);
        public int BaseGoldReward => Mathf.Max(1, _baseGoldReward);

        public static EnemyDefinition CreateRuntimeDefault(
            string archetypeId = "peasant_basic",
            string displayName = "Mad Peasant",
            EnemyArchetypeCategory category = EnemyArchetypeCategory.Basic,
            float baseHealth = 60f,
            float baseDamage = 8f,
            float baseArmor = 10f,
            float baseMoveSpeed = 4.2f,
            int baseGoldReward = 10)
        {
            var def = CreateInstance<EnemyDefinition>();
            def._archetypeId = archetypeId;
            def._displayName = displayName;
            def._category = category;
            def._baseHealth = Mathf.Max(1f, baseHealth);
            def._baseDamage = Mathf.Max(1f, baseDamage);
            def._baseArmor = baseArmor;
            def._baseMovementSpeed = Mathf.Max(0.5f, baseMoveSpeed);
            def._baseGoldReward = Mathf.Max(1, baseGoldReward);
            return def;
        }
    }
}
