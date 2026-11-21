using System;
using GoldAndGore.Combat;
using GoldAndGore.Enemies;
using GoldAndGore.Player;
using GoldAndGore.Stats;
using UnityEngine;
using UnityEngine.Rendering;

namespace GoldAndGore.Presentation
{
    /// <summary>
    /// Bridges authoritative gameplay state from <see cref="PlayerActor"/> (Rio) or <see cref="EnemyActor"/>
    /// (Free Medieval 3D People Low Poly Pack) to a Unity <see cref="Animator"/> and forwards melee Animation Events.
    /// When no <see cref="RuntimeAnimatorController"/> is assigned, drives an upright, vector-aligned procedural
    /// skeletal animation across the rig's leg, knee, arm, forearm, hand, and spine bones—eliminating T-poses
    /// on both enemies and the player's ground shadow, and preventing pool-respawn distortion.
    /// </summary>
    public sealed class CharacterAnimatorBridge : MonoBehaviour
    {
        public static readonly int MoveSpeedHash = Animator.StringToHash("MoveSpeed");
        public static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
        public static readonly int AttackTriggerHash = Animator.StringToHash("Attack");
        public static readonly int HitTriggerHash = Animator.StringToHash("Hit");
        public static readonly int IsDeadHash = Animator.StringToHash("IsDead");
        public static readonly int AttackSpeedMultiplierHash = Animator.StringToHash("AttackSpeedMultiplier");

        private struct LimbBoneBinding
        {
            public Transform Bone;
            public Quaternion RestLocalRotation;
            public Quaternion RestRootSpaceRotation;
            public Vector3 RestRootSpaceDirection;
            public bool HasChildDirection;

            public static LimbBoneBinding Capture(Transform characterRoot, Transform bone, Transform childBone)
            {
                var binding = new LimbBoneBinding
                {
                    Bone = bone,
                    RestLocalRotation = bone != null ? bone.localRotation : Quaternion.identity,
                    RestRootSpaceRotation = Quaternion.identity,
                    RestRootSpaceDirection = Vector3.down,
                    HasChildDirection = false
                };

                if (bone == null || characterRoot == null)
                {
                    return binding;
                }

                Quaternion invRoot = Quaternion.Inverse(characterRoot.rotation);
                binding.RestRootSpaceRotation = invRoot * bone.rotation;

                if (childBone != null)
                {
                    Vector3 worldVec = childBone.position - bone.position;
                    if (worldVec.sqrMagnitude > 0.0001f)
                    {
                        binding.RestRootSpaceDirection = (invRoot * worldVec).normalized;
                        binding.HasChildDirection = true;
                    }
                }

                return binding;
            }

            public void RestoreRestLocal()
            {
                if (Bone != null)
                {
                    Bone.localRotation = RestLocalRotation;
                }
            }

            public void AlignToRootSpaceDirection(Transform characterRoot, Vector3 targetRootSpaceDir, float fallbackPitchDegrees)
            {
                if (Bone == null || characterRoot == null)
                {
                    return;
                }

                if (HasChildDirection && targetRootSpaceDir.sqrMagnitude > 0.0001f)
                {
                    Quaternion deltaRootSpace = Quaternion.FromToRotation(RestRootSpaceDirection, targetRootSpaceDir.normalized);
                    Bone.rotation = characterRoot.rotation * (deltaRootSpace * RestRootSpaceRotation);
                }
                else if (Bone.parent != null)
                {
                    Vector3 localRightAxis = Bone.parent.InverseTransformDirection(characterRoot.right);
                    Bone.localRotation = Quaternion.AngleAxis(fallbackPitchDegrees, localRightAxis) * RestLocalRotation;
                }
            }
        }

        [Header("Animator & Visual References")]
        [SerializeField]
        private Animator _animator;

        [SerializeField]
        private Transform _proceduralVisualTarget;

        [Header("Gameplay Components")]
        [SerializeField]
        private HealthComponent _health;

        [SerializeField]
        private MeleeWeaponController _weaponController;

        [SerializeField]
        private PlayerMovementController _playerMovement;

        [SerializeField]
        private EnemyActor _enemyActor;

        [Header("Procedural Skeletal Settings")]
        [SerializeField]
        private bool _enableProceduralFallback = true;

        [SerializeField]
        private float _walkCycleFrequency = 10f;

        [SerializeField]
        private float _walkBobAmplitude = 0.04f;

        [SerializeField]
        private float _legStrideDegrees = 36f;

        [SerializeField]
        private float _kneeFlexDegrees = 42f;

        [SerializeField]
        private float _deathPitchDegrees = -85f;

        private Vector3 _baseLocalPosition;
        private Quaternion _baseLocalRotation = Quaternion.identity;
        private float _walkPhase;
        private float _currentNormalizedSpeed;
        private bool _lastRecordedDeadState;
        private bool _hasCapturedOriginalRestPose;
        private bool _isInitialized;

        // Skeletal bindings (supports both Free Medieval 3D People and Rio bone hierarchies)
        private bool _hasRigBones;
        private LimbBoneBinding _thighL;
        private LimbBoneBinding _calfL;
        private LimbBoneBinding _thighR;
        private LimbBoneBinding _calfR;
        private LimbBoneBinding _upperArmL;
        private LimbBoneBinding _lowerArmL;
        private LimbBoneBinding _upperArmR;
        private LimbBoneBinding _lowerArmR;
        private Transform _handR;
        private Transform _spine01;
        private Transform _spine02;
        private Quaternion _spine01RestLocal;
        private Quaternion _spine02RestLocal;

        // Smoothed target directions in character root space
        private Vector3 _smoothedUpperArmLDir = new Vector3(-0.24f, -0.94f, 0.14f).normalized;
        private Vector3 _smoothedLowerArmLDir = new Vector3(-0.16f, -0.45f, 0.88f).normalized;
        private Vector3 _smoothedUpperArmRDir = new Vector3(0.24f, -0.94f, 0.18f).normalized;
        private Vector3 _smoothedLowerArmRDir = new Vector3(0.14f, -0.35f, 0.92f).normalized;
        private float _smoothedSpineYaw;

        private GameObject _shadowWeaponInstance;
        private WeaponDefinition _boundShadowWeaponDef;

        public bool HasActiveAnimatorController =>
            _animator != null && _animator.isActiveAndEnabled && _animator.runtimeAnimatorController != null;

        public bool HasProceduralRigBones => _hasRigBones;
        public float LastSyncedMoveSpeed => _currentNormalizedSpeed;
        public bool LastSyncedDeadState => _lastRecordedDeadState;

        private void Awake()
        {
            if (!_isInitialized)
            {
                Initialize();
            }
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
        }

        private void LateUpdate()
        {
            SyncPresentation(Time.deltaTime);
        }

        public void Initialize(
            HealthComponent health = null,
            MeleeWeaponController weaponController = null,
            PlayerMovementController playerMovement = null,
            EnemyActor enemyActor = null,
            Animator animator = null,
            Transform proceduralVisualTarget = null)
        {
            UnsubscribeEvents();

            _health = health != null ? health : (_health != null ? _health : GetComponentInParent<HealthComponent>());
            _weaponController = weaponController != null ? weaponController : (_weaponController != null ? _weaponController : GetComponentInParent<MeleeWeaponController>());
            _playerMovement = playerMovement != null ? playerMovement : (_playerMovement != null ? _playerMovement : GetComponentInParent<PlayerMovementController>());
            _enemyActor = enemyActor != null ? enemyActor : (_enemyActor != null ? _enemyActor : GetComponentInParent<EnemyActor>());
            _animator = animator != null ? animator : (_animator != null ? _animator : GetComponentInChildren<Animator>());

            // Disable any empty Animator without a controller so Unity Mecanim never forces a T-pose over our procedural bones
            if (_animator != null && _animator.runtimeAnimatorController == null)
            {
                _animator.enabled = false;
            }

            if (proceduralVisualTarget != null)
            {
                _proceduralVisualTarget = proceduralVisualTarget;
            }
            else if (_proceduralVisualTarget == null)
            {
                Transform namedVisual = transform.Find("VisualModel") ?? transform.Find("Rio");
                _proceduralVisualTarget = namedVisual != null
                    ? namedVisual
                    : (transform.childCount > 0 ? transform.GetChild(0) : null);
            }

            // Capture original rest pose ONLY ONCE before any procedural animation rotates bones
            if (!_hasCapturedOriginalRestPose)
            {
                if (_proceduralVisualTarget != null)
                {
                    _baseLocalPosition = _proceduralVisualTarget.localPosition;
                    _baseLocalRotation = _proceduralVisualTarget.localRotation;
                }

                CaptureOriginalRigBones();
                _hasCapturedOriginalRestPose = true;
            }

            if (_health != null)
            {
                _health.Damaged += OnDamaged;
                _health.Died += OnDied;
            }

            if (_weaponController != null)
            {
                _weaponController.AttackStarted += OnWeaponAttackStarted;
            }

            _lastRecordedDeadState = _health != null && !_health.IsAlive;
            _isInitialized = true;

            // Immediately apply the upright non-T-pose combat stance on initialization
            if (!HasActiveAnimatorController && _enableProceduralFallback && !_lastRecordedDeadState)
            {
                ApplyProceduralFallback(isDead: false, isMoving: false, moveSpeed: 0f, deltaTime: 1f);
            }
        }

        public void ResetPresentationForPool()
        {
            _walkPhase = 0f;
            _currentNormalizedSpeed = 0f;
            _lastRecordedDeadState = false;
            _smoothedSpineYaw = 0f;

            _smoothedUpperArmLDir = new Vector3(-0.24f, -0.94f, 0.14f).normalized;
            _smoothedLowerArmLDir = new Vector3(-0.16f, -0.45f, 0.88f).normalized;
            _smoothedUpperArmRDir = new Vector3(0.24f, -0.94f, 0.18f).normalized;
            _smoothedLowerArmRDir = new Vector3(0.14f, -0.35f, 0.92f).normalized;

            if (_hasCapturedOriginalRestPose)
            {
                if (_proceduralVisualTarget != null)
                {
                    _proceduralVisualTarget.localPosition = _baseLocalPosition;
                    _proceduralVisualTarget.localRotation = _baseLocalRotation;
                }

                RestoreRestBoneRotations();
            }

            if (HasActiveAnimatorController)
            {
                _animator.SetBool(IsDeadHash, false);
                _animator.SetBool(IsMovingHash, false);
                _animator.SetFloat(MoveSpeedHash, 0f);
            }
        }

        public void SyncPresentation(float deltaTime)
        {
            if (!_isInitialized)
            {
                Initialize();
            }

            EnsurePlayerShadowWeaponMounted();

            bool isDead = _health != null && !_health.IsAlive;
            _lastRecordedDeadState = isDead;

            float moveSpeed = ComputeAuthoritativeMoveSpeed();
            _currentNormalizedSpeed = moveSpeed;
            bool isMoving = !isDead && moveSpeed > 0.05f;

            float attackSpeedMult = 1f;
            if (_health != null && _health.StatProvider != null)
            {
                attackSpeedMult = Mathf.Max(0.1f, _health.StatProvider.GetValue(StatType.AttackSpeed));
            }

            if (HasActiveAnimatorController)
            {
                _animator.SetBool(IsDeadHash, isDead);
                _animator.SetBool(IsMovingHash, isMoving);
                _animator.SetFloat(MoveSpeedHash, moveSpeed);
                _animator.SetFloat(AttackSpeedMultiplierHash, attackSpeedMult);
            }
            else if (_enableProceduralFallback && deltaTime > 0f)
            {
                ApplyProceduralFallback(isDead, isMoving, moveSpeed, deltaTime);
            }
        }

        // Animation Event forwarding receivers
        public void AnimationEvent_OpenHitWindow() => _weaponController?.AnimationEvent_OpenHitWindow();
        public void AnimationEvent_CloseHitWindow() => _weaponController?.AnimationEvent_CloseHitWindow();
        public void AnimationEvent_EndAttack() => _weaponController?.AnimationEvent_EndAttack();

        private float ComputeAuthoritativeMoveSpeed()
        {
            if (_playerMovement != null)
            {
                return _playerMovement.CurrentHorizontalVelocity.magnitude;
            }

            if (_enemyActor != null)
            {
                if (_enemyActor.CurrentState == EnemyAIState.Move && _enemyActor.Stats != null)
                {
                    return _enemyActor.Stats.GetValue(StatType.MovementSpeed);
                }

                return 0f;
            }

            return 0f;
        }

        private void ApplyProceduralFallback(bool isDead, bool isMoving, float moveSpeed, float deltaTime)
        {
            if (_proceduralVisualTarget != null)
            {
                if (isDead)
                {
                    Quaternion deadRotation = _baseLocalRotation * Quaternion.Euler(_deathPitchDegrees, 0f, 0f);
                    _proceduralVisualTarget.localRotation = Quaternion.Slerp(
                        _proceduralVisualTarget.localRotation,
                        deadRotation,
                        Mathf.Clamp01(deltaTime * 12f));
                    return;
                }

                // Keep visual root 100% upright while alive so characters NEVER bend like butter!
                _proceduralVisualTarget.localRotation = _baseLocalRotation;

                Vector3 targetPos = _baseLocalPosition;
                if (isMoving)
                {
                    float speedFactor = Mathf.Clamp(moveSpeed / 4.2f, 0.55f, 2.2f);
                    _walkPhase += deltaTime * _walkCycleFrequency * speedFactor;
                    targetPos.y += Mathf.Abs(Mathf.Sin(_walkPhase)) * _walkBobAmplitude;
                }
                else
                {
                    _walkPhase = Mathf.MoveTowards(_walkPhase, 0f, deltaTime * 6f);
                }

                _proceduralVisualTarget.localPosition = Vector3.Lerp(
                    _proceduralVisualTarget.localPosition,
                    targetPos,
                    Mathf.Clamp01(deltaTime * 16f));
            }

            if (!_hasRigBones)
            {
                return;
            }

            // 1. Leg & Knee Stride Directions (in character root space: +X right, +Y up, +Z forward)
            float sinPhase = isMoving ? Mathf.Sin(_walkPhase) : 0f;
            float leftThighDeg = sinPhase * _legStrideDegrees;
            float rightThighDeg = -sinPhase * _legStrideDegrees;

            float leftKneeBendDeg = isMoving ? (Mathf.Max(0f, -Mathf.Sin(_walkPhase + 0.35f)) * _kneeFlexDegrees + 6f) : 4f;
            float rightKneeBendDeg = isMoving ? (Mathf.Max(0f, Mathf.Sin(_walkPhase + 0.35f)) * _kneeFlexDegrees + 6f) : 4f;

            float leftThighRad = leftThighDeg * Mathf.Deg2Rad;
            float rightThighRad = rightThighDeg * Mathf.Deg2Rad;
            float leftCalfRad = (leftThighDeg - leftKneeBendDeg) * Mathf.Deg2Rad;
            float rightCalfRad = (rightThighDeg - rightKneeBendDeg) * Mathf.Deg2Rad;

            Vector3 leftThighDir = new Vector3(-0.07f, -Mathf.Cos(leftThighRad), Mathf.Sin(leftThighRad)).normalized;
            Vector3 rightThighDir = new Vector3(0.07f, -Mathf.Cos(rightThighRad), Mathf.Sin(rightThighRad)).normalized;
            Vector3 leftCalfDir = new Vector3(-0.07f, -Mathf.Cos(leftCalfRad), Mathf.Sin(leftCalfRad)).normalized;
            Vector3 rightCalfDir = new Vector3(0.07f, -Mathf.Cos(rightCalfRad), Mathf.Sin(rightCalfRad)).normalized;

            _thighL.AlignToRootSpaceDirection(transform, leftThighDir, leftThighDeg);
            _thighR.AlignToRootSpaceDirection(transform, rightThighDir, rightThighDeg);
            _calfL.AlignToRootSpaceDirection(transform, leftCalfDir, leftThighDeg - leftKneeBendDeg);
            _calfR.AlignToRootSpaceDirection(transform, rightCalfDir, rightThighDeg - rightKneeBendDeg);

            // 2. Arms & Forearms (Lowered from T-pose to the sides of the body, swinging with walk and cleaving on attack)
            float armWalkSwingZ = isMoving ? (sinPhase * 0.36f) : 0f;

            Vector3 targetUpperArmLDir = new Vector3(-0.24f, -0.94f, -armWalkSwingZ + 0.12f).normalized;
            Vector3 targetLowerArmLDir = new Vector3(-0.16f, -0.45f, 0.88f).normalized;
            Vector3 targetUpperArmRDir = new Vector3(0.24f, -0.94f, armWalkSwingZ + 0.16f).normalized;
            Vector3 targetLowerArmRDir = new Vector3(0.14f, -0.32f, 0.93f).normalized;
            float targetSpineYaw = isMoving ? (-sinPhase * 5f) : 0f;

            // Check attack state from either EnemyActor OR Player's MeleeWeaponController
            bool isAttackWindup = (_enemyActor != null && _enemyActor.CurrentState == EnemyAIState.AttackWindup) ||
                                  (_weaponController != null && _weaponController.CurrentPhase == MeleeAttackPhase.Windup);

            bool isAttackActive = (_enemyActor != null && _enemyActor.CurrentState == EnemyAIState.AttackActive) ||
                                  (_weaponController != null && _weaponController.CurrentPhase == MeleeAttackPhase.Active);

            bool isAttackRecover = (_enemyActor != null && _enemyActor.CurrentState == EnemyAIState.AttackRecover) ||
                                   (_weaponController != null && _weaponController.CurrentPhase == MeleeAttackPhase.Recovery);

            if (isAttackWindup)
            {
                // Raise right striking arm high up and back to telegraph the blow
                targetUpperArmRDir = new Vector3(0.42f, 0.72f, -0.35f).normalized;
                targetLowerArmRDir = new Vector3(0.18f, 0.88f, 0.22f).normalized;
                targetUpperArmLDir = new Vector3(-0.32f, -0.85f, -0.25f).normalized;
                targetLowerArmLDir = new Vector3(-0.22f, -0.55f, 0.78f).normalized;
                targetSpineYaw = 18f;
            }
            else if (isAttackActive)
            {
                // Cleave right arm forcefully forward and across the front
                targetUpperArmRDir = new Vector3(-0.18f, -0.22f, 0.96f).normalized;
                targetLowerArmRDir = new Vector3(-0.42f, -0.30f, 0.86f).normalized;
                targetUpperArmLDir = new Vector3(-0.38f, -0.82f, -0.35f).normalized;
                targetLowerArmLDir = new Vector3(-0.28f, -0.60f, 0.72f).normalized;
                targetSpineYaw = -20f;
            }
            else if (isAttackRecover)
            {
                targetUpperArmRDir = new Vector3(0.18f, -0.78f, 0.55f).normalized;
                targetLowerArmRDir = new Vector3(0.05f, -0.35f, 0.93f).normalized;
                targetSpineYaw = -6f;
            }

            float blend = Mathf.Clamp01(deltaTime * 18f);
            _smoothedUpperArmLDir = Vector3.Slerp(_smoothedUpperArmLDir, targetUpperArmLDir, blend).normalized;
            _smoothedLowerArmLDir = Vector3.Slerp(_smoothedLowerArmLDir, targetLowerArmLDir, blend).normalized;
            _smoothedUpperArmRDir = Vector3.Slerp(_smoothedUpperArmRDir, targetUpperArmRDir, blend).normalized;
            _smoothedLowerArmRDir = Vector3.Slerp(_smoothedLowerArmRDir, targetLowerArmRDir, blend).normalized;
            _smoothedSpineYaw = Mathf.Lerp(_smoothedSpineYaw, targetSpineYaw, blend);

            // Apply spine twist first (pure horizontal yaw around character Up so the torso stays upright!)
            if (_spine01 != null && _spine01.parent != null)
            {
                Vector3 localUp = _spine01.parent.InverseTransformDirection(transform.up);
                _spine01.localRotation = Quaternion.AngleAxis(_smoothedSpineYaw * 0.5f, localUp) * _spine01RestLocal;
            }

            if (_spine02 != null && _spine02.parent != null)
            {
                Vector3 localUp = _spine02.parent.InverseTransformDirection(transform.up);
                _spine02.localRotation = Quaternion.AngleAxis(_smoothedSpineYaw * 0.5f, localUp) * _spine02RestLocal;
            }

            // Apply upper arms then forearms in parent-to-child order
            float rightArmFallbackDeg = isAttackWindup ? -110f : (isAttackActive ? 55f : (-sinPhase * 25f));
            _upperArmL.AlignToRootSpaceDirection(transform, _smoothedUpperArmLDir, sinPhase * 25f);
            _lowerArmL.AlignToRootSpaceDirection(transform, _smoothedLowerArmLDir, -25f);
            _upperArmR.AlignToRootSpaceDirection(transform, _smoothedUpperArmRDir, rightArmFallbackDeg);
            _lowerArmR.AlignToRootSpaceDirection(transform, _smoothedLowerArmRDir, -25f);
        }

        private void CaptureOriginalRigBones()
        {
            Transform searchRoot = _proceduralVisualTarget != null ? _proceduralVisualTarget : transform;
            Transform[] allTransforms = searchRoot.GetComponentsInChildren<Transform>(includeInactive: true);

            // Supports both Free Medieval 3D People Low Poly Pack and Rio.fbx bone names
            Transform thighL = FindBone(allTransforms, "Thigh_L", "thigh_stretch.l", "UpLeg_L", "LeftUpLeg");
            Transform calfL = FindBone(allTransforms, "Calf_L", "leg_stretch.l", "Leg_L", "LeftLeg");
            Transform footL = FindBone(allTransforms, "Foot_L", "foot.l", "LeftFoot");

            Transform thighR = FindBone(allTransforms, "Thigh_R", "thigh_stretch.r", "UpLeg_R", "RightUpLeg");
            Transform calfR = FindBone(allTransforms, "Calf_R", "leg_stretch.r", "Leg_R", "RightLeg");
            Transform footR = FindBone(allTransforms, "Foot_R", "foot.r", "RightFoot");

            Transform upperArmL = FindBone(allTransforms, "Upperarm_L", "arm_stretch.l", "Arm_L", "LeftArm");
            Transform lowerArmL = FindBone(allTransforms, "Lowerarm_L", "forearm_stretch.l", "ForeArm_L", "LeftForeArm");
            Transform handL = FindBone(allTransforms, "Hand_L", "hand.l", "LeftHand");

            Transform upperArmR = FindBone(allTransforms, "Upperarm_R", "arm_stretch.r", "Arm_R", "RightArm");
            Transform lowerArmR = FindBone(allTransforms, "Lowerarm_R", "forearm_stretch.r", "ForeArm_R", "RightForeArm");
            _handR = FindBone(allTransforms, "Hand_R", "hand.r", "RightHand");

            _spine01 = FindBone(allTransforms, "Spine_01", "spine_01.x", "Spine1", "Spine");
            _spine02 = FindBone(allTransforms, "Spine_02", "spine_02.x", "Spine2", "Chest");

            _thighL = LimbBoneBinding.Capture(transform, thighL, calfL);
            _calfL = LimbBoneBinding.Capture(transform, calfL, footL);
            _thighR = LimbBoneBinding.Capture(transform, thighR, calfR);
            _calfR = LimbBoneBinding.Capture(transform, calfR, footR);
            _upperArmL = LimbBoneBinding.Capture(transform, upperArmL, lowerArmL);
            _lowerArmL = LimbBoneBinding.Capture(transform, lowerArmL, handL);
            _upperArmR = LimbBoneBinding.Capture(transform, upperArmR, lowerArmR);
            _lowerArmR = LimbBoneBinding.Capture(transform, lowerArmR, _handR);

            if (_spine01 != null) _spine01RestLocal = _spine01.localRotation;
            if (_spine02 != null) _spine02RestLocal = _spine02.localRotation;

            _hasRigBones = thighL != null || thighR != null || upperArmR != null || _spine01 != null;
        }

        private void RestoreRestBoneRotations()
        {
            if (!_hasRigBones)
            {
                return;
            }

            _thighL.RestoreRestLocal();
            _calfL.RestoreRestLocal();
            _thighR.RestoreRestLocal();
            _calfR.RestoreRestLocal();
            _upperArmL.RestoreRestLocal();
            _lowerArmL.RestoreRestLocal();
            _upperArmR.RestoreRestLocal();
            _lowerArmR.RestoreRestLocal();

            if (_spine01 != null) _spine01.localRotation = _spine01RestLocal;
            if (_spine02 != null) _spine02.localRotation = _spine02RestLocal;
        }

        private void EnsurePlayerShadowWeaponMounted()
        {
            if (_playerMovement == null || _weaponController == null || _handR == null)
            {
                return;
            }

            WeaponDefinition currentWeapon = _weaponController.EquippedWeapon;
            if (currentWeapon == _boundShadowWeaponDef)
            {
                return;
            }

            if (_shadowWeaponInstance != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_shadowWeaponInstance);
                }
                else
                {
                    DestroyImmediate(_shadowWeaponInstance);
                }

                _shadowWeaponInstance = null;
            }

            _boundShadowWeaponDef = currentWeapon;
            if (_boundShadowWeaponDef == null || _boundShadowWeaponDef.VisualPrefab == null)
            {
                return;
            }

            _shadowWeaponInstance = Instantiate(_boundShadowWeaponDef.VisualPrefab, _handR);
            _shadowWeaponInstance.name = "Rio_ShadowWeapon";
            _shadowWeaponInstance.transform.localPosition = Vector3.zero;
            _shadowWeaponInstance.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            Collider[] cols = _shadowWeaponInstance.GetComponentsInChildren<Collider>(includeInactive: true);
            for (int i = 0; i < cols.Length; i++)
            {
                cols[i].enabled = false;
            }

            Renderer[] renderers = _shadowWeaponInstance.GetComponentsInChildren<Renderer>(includeInactive: true);
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            }
        }

        private static Transform FindBone(Transform[] transforms, params string[] candidateNames)
        {
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform t = transforms[i];
                if (t == null)
                {
                    continue;
                }

                string n = t.name;
                for (int c = 0; c < candidateNames.Length; c++)
                {
                    if (string.Equals(n, candidateNames[c], StringComparison.OrdinalIgnoreCase))
                    {
                        return t;
                    }
                }
            }

            return null;
        }

        private void OnWeaponAttackStarted(WeaponDefinition weapon)
        {
            if (HasActiveAnimatorController)
            {
                _animator.SetTrigger(AttackTriggerHash);
            }
        }

        private void OnDamaged(float damageAmount, object source)
        {
            if (HasActiveAnimatorController && _health != null && _health.IsAlive)
            {
                _animator.SetTrigger(HitTriggerHash);
            }
        }

        private void OnDied(object killer)
        {
            _lastRecordedDeadState = true;
            if (HasActiveAnimatorController)
            {
                _animator.SetBool(IsDeadHash, true);
            }
        }

        private void UnsubscribeEvents()
        {
            if (_health != null)
            {
                _health.Damaged -= OnDamaged;
                _health.Died -= OnDied;
            }

            if (_weaponController != null)
            {
                _weaponController.AttackStarted -= OnWeaponAttackStarted;
            }
        }
    }
}
