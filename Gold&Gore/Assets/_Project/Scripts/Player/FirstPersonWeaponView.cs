using GoldAndGore.Combat;
using UnityEngine;

namespace GoldAndGore.Player
{
    /// <summary>
    /// Displays the equipped melee weapon held by a first-person forearm &amp; gauntlet grip,
    /// applies locomotion view-bob while walking, animates a full horizontal/diagonal
    /// front sweep across the camera during <see cref="MeleeAttackPhase.Active"/>,
    /// raises the blade into a cross-guard block during <see cref="MeleeAttackPhase.ParryActive"/>,
    /// and tucks the blade into a streamlined lunge during <see cref="PlayerMovementController.IsDashing"/>.
    /// </summary>
    public sealed class FirstPersonWeaponView : MonoBehaviour
    {
        [SerializeField]
        private Transform _weaponSocket;

        [Header("First-Person Sweep Positions (Relative to Camera Pivot)")]
        [SerializeField]
        private Vector3 _idleLocalPosition = new Vector3(0.34f, -0.28f, 0.58f);

        [SerializeField]
        private Vector3 _windupLocalPosition = new Vector3(0.52f, -0.12f, 0.48f);

        [SerializeField]
        private Vector3 _sweepStartLocalPosition = new Vector3(0.58f, -0.10f, 0.92f);

        [SerializeField]
        private Vector3 _sweepApexLocalPosition = new Vector3(0.0f, -0.14f, 1.24f);

        [SerializeField]
        private Vector3 _sweepEndLocalPosition = new Vector3(-0.56f, -0.20f, 0.90f);

        [Header("First-Person Parry & Dash Poses")]
        [SerializeField]
        private Vector3 _parryLocalPosition = new Vector3(0.05f, -0.10f, 0.56f);

        [SerializeField]
        private Vector3 _parryLocalEuler = new Vector3(14f, -36f, 66f);

        [SerializeField]
        private Vector3 _dashLocalPosition = new Vector3(0.22f, -0.34f, 0.50f);

        [SerializeField]
        private Vector3 _dashLocalEuler = new Vector3(48f, -44f, 22f);

        [Header("First-Person Sweep Rotations")]
        [SerializeField]
        private Vector3 _idleLocalEuler = new Vector3(14f, -16f, 8f);

        [SerializeField]
        private Vector3 _windupLocalEuler = new Vector3(-18f, 40f, -52f);

        [SerializeField]
        private Vector3 _sweepStartLocalEuler = new Vector3(18f, 50f, -70f);

        [SerializeField]
        private Vector3 _sweepApexLocalEuler = new Vector3(32f, 0f, -84f);

        [SerializeField]
        private Vector3 _sweepEndLocalEuler = new Vector3(22f, -60f, -90f);

        [Header("Locomotion Sway & Arm Visual")]
        [SerializeField]
        private bool _showFirstPersonArmGrip = true;

        [SerializeField]
        private float _walkSwayFrequency = 9.5f;

        [SerializeField]
        private float _walkSwayHorizontalAmplitude = 0.022f;

        [SerializeField]
        private float _walkSwayVerticalAmplitude = 0.018f;

        [SerializeField]
        private float _idleReturnLerpSpeed = 16f;

        private MeleeWeaponController _weaponController;
        private PlayerMovementController _movementController;
        private GameObject _spawnedVisualInstance;
        private GameObject _armGripRoot;
        private WeaponDefinition _boundWeaponDefinition;
        private TrailRenderer _slashTrail;
        private Material _slashTrailMaterial;
        private Material _armSleeveMaterial;
        private Material _gauntletMaterial;
        private float _walkSwayPhase;
        private float _parryClashRecoilTimer;

        public Transform WeaponSocket => _weaponSocket;
        public GameObject SpawnedVisualInstance => _spawnedVisualInstance;
        public GameObject ArmGripRoot => _armGripRoot;

        public void Initialize(
            MeleeWeaponController weaponController,
            Transform cameraPivot,
            PlayerMovementController movementController = null)
        {
            if (_weaponController != null)
            {
                _weaponController.ParrySucceeded -= OnParrySucceeded;
            }

            _weaponController = weaponController;
            if (_weaponController != null)
            {
                _weaponController.ParrySucceeded += OnParrySucceeded;
            }

            _movementController = movementController != null
                ? movementController
                : GetComponentInParent<PlayerMovementController>();

            if (_weaponSocket == null && cameraPivot != null)
            {
                Transform existing = cameraPivot.Find("FirstPersonWeaponSocket");
                if (existing != null)
                {
                    _weaponSocket = existing;
                }
                else
                {
                    var socketGo = new GameObject("FirstPersonWeaponSocket");
                    _weaponSocket = socketGo.transform;
                    _weaponSocket.SetParent(cameraPivot, worldPositionStays: false);
                }

                _weaponSocket.localPosition = _idleLocalPosition;
                _weaponSocket.localRotation = Quaternion.Euler(_idleLocalEuler);
            }

            EnsureFirstPersonArmGripExists();
            EnsureSlashTrailExists();
            RefreshWeaponVisual();
        }

        private void OnDestroy()
        {
            if (_weaponController != null)
            {
                _weaponController.ParrySucceeded -= OnParrySucceeded;
            }

            DestroyMaterialSafe(_slashTrailMaterial);
            DestroyMaterialSafe(_armSleeveMaterial);
            DestroyMaterialSafe(_gauntletMaterial);
        }

        private void LateUpdate()
        {
            if (_weaponController == null || _weaponSocket == null)
            {
                return;
            }

            if (_weaponController.EquippedWeapon != _boundWeaponDefinition)
            {
                RefreshWeaponVisual();
            }

            MeleeAttackPhase phase = _weaponController.CurrentPhase;
            float progress = _weaponController.CurrentPhaseNormalizedProgress;
            float reachScale = ComputeReachScale();
            bool isDashing = _movementController != null && _movementController.IsDashing;

            if (_parryClashRecoilTimer > 0f)
            {
                _parryClashRecoilTimer = Mathf.Max(0f, _parryClashRecoilTimer - Time.deltaTime);
            }

            if (_slashTrail != null)
            {
                _slashTrail.emitting = phase == MeleeAttackPhase.Active || isDashing || _parryClashRecoilTimer > 0f;
            }

            Vector3 walkBobOffset = Vector3.zero;
            if (phase == MeleeAttackPhase.Idle && !isDashing && _movementController != null)
            {
                float speed = _movementController.CurrentHorizontalVelocity.magnitude;
                if (speed > 0.1f)
                {
                    float speedFactor = Mathf.Clamp(speed / 6f, 0.5f, 1.8f);
                    _walkSwayPhase += Time.deltaTime * _walkSwayFrequency * speedFactor;
                    walkBobOffset = new Vector3(
                        Mathf.Sin(_walkSwayPhase) * _walkSwayHorizontalAmplitude,
                        -Mathf.Abs(Mathf.Cos(_walkSwayPhase)) * _walkSwayVerticalAmplitude,
                        0f);
                }
            }

            switch (phase)
            {
                case MeleeAttackPhase.Windup:
                {
                    float t = SmoothStep01(progress);
                    _weaponSocket.localPosition = Vector3.Lerp(_idleLocalPosition, _windupLocalPosition, t);
                    _weaponSocket.localRotation = Quaternion.Slerp(
                        Quaternion.Euler(_idleLocalEuler),
                        Quaternion.Euler(_windupLocalEuler),
                        t);
                    break;
                }

                case MeleeAttackPhase.Active:
                {
                    Vector3 startPos = ScaleForwardReach(_sweepStartLocalPosition, reachScale);
                    Vector3 apexPos = ScaleForwardReach(_sweepApexLocalPosition, reachScale);
                    Vector3 endPos = ScaleForwardReach(_sweepEndLocalPosition, reachScale);

                    _weaponSocket.localPosition = EvaluateQuadraticBezier(startPos, apexPos, endPos, progress);

                    Quaternion targetRot;
                    if (progress < 0.5f)
                    {
                        float halfT = progress * 2f;
                        targetRot = Quaternion.Slerp(
                            Quaternion.Euler(_sweepStartLocalEuler),
                            Quaternion.Euler(_sweepApexLocalEuler),
                            halfT);
                    }
                    else
                    {
                        float halfT = (progress - 0.5f) * 2f;
                        targetRot = Quaternion.Slerp(
                            Quaternion.Euler(_sweepApexLocalEuler),
                            Quaternion.Euler(_sweepEndLocalEuler),
                            halfT);
                    }

                    _weaponSocket.localRotation = targetRot;
                    break;
                }

                case MeleeAttackPhase.Recovery:
                {
                    float t = SmoothStep01(progress);
                    Vector3 endPos = ScaleForwardReach(_sweepEndLocalPosition, reachScale);
                    _weaponSocket.localPosition = Vector3.Lerp(endPos, _idleLocalPosition, t);
                    _weaponSocket.localRotation = Quaternion.Slerp(
                        Quaternion.Euler(_sweepEndLocalEuler),
                        Quaternion.Euler(_idleLocalEuler),
                        t);
                    break;
                }

                case MeleeAttackPhase.ParryActive:
                {
                    float snapT = Mathf.Clamp01(Time.deltaTime * 28f);
                    _weaponSocket.localPosition = Vector3.Lerp(_weaponSocket.localPosition, _parryLocalPosition, snapT);
                    _weaponSocket.localRotation = Quaternion.Slerp(
                        _weaponSocket.localRotation,
                        Quaternion.Euler(_parryLocalEuler),
                        snapT);
                    break;
                }

                case MeleeAttackPhase.ParryRecovery:
                {
                    float t = SmoothStep01(progress);
                    _weaponSocket.localPosition = Vector3.Lerp(_parryLocalPosition, _idleLocalPosition, t);
                    _weaponSocket.localRotation = Quaternion.Slerp(
                        Quaternion.Euler(_parryLocalEuler),
                        Quaternion.Euler(_idleLocalEuler),
                        t);
                    break;
                }

                default:
                {
                    if (_parryClashRecoilTimer > 0f)
                    {
                        Vector3 recoilPos = _parryLocalPosition + new Vector3(0.08f, 0.06f, -0.10f);
                        Quaternion recoilRot = Quaternion.Euler(_parryLocalEuler + new Vector3(-18f, 15f, -12f));
                        float recoilT = Mathf.Clamp01(Time.deltaTime * 26f);
                        _weaponSocket.localPosition = Vector3.Lerp(_weaponSocket.localPosition, recoilPos, recoilT);
                        _weaponSocket.localRotation = Quaternion.Slerp(_weaponSocket.localRotation, recoilRot, recoilT);
                    }
                    else if (isDashing)
                    {
                        float dashT = Mathf.Clamp01(Time.deltaTime * 22f);
                        _weaponSocket.localPosition = Vector3.Lerp(_weaponSocket.localPosition, _dashLocalPosition, dashT);
                        _weaponSocket.localRotation = Quaternion.Slerp(
                            _weaponSocket.localRotation,
                            Quaternion.Euler(_dashLocalEuler),
                            dashT);
                    }
                    else
                    {
                        float dt = Mathf.Clamp01(Time.deltaTime * _idleReturnLerpSpeed);
                        Vector3 targetIdlePos = _idleLocalPosition + walkBobOffset;
                        _weaponSocket.localPosition = Vector3.Lerp(_weaponSocket.localPosition, targetIdlePos, dt);
                        _weaponSocket.localRotation = Quaternion.Slerp(
                            _weaponSocket.localRotation,
                            Quaternion.Euler(_idleLocalEuler),
                            dt);
                    }
                    break;
                }
            }
        }

        public void RefreshWeaponVisual()
        {
            if (_spawnedVisualInstance != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_spawnedVisualInstance);
                }
                else
                {
                    DestroyImmediate(_spawnedVisualInstance);
                }

                _spawnedVisualInstance = null;
            }

            _boundWeaponDefinition = _weaponController != null ? _weaponController.EquippedWeapon : null;
            if (_boundWeaponDefinition == null || _boundWeaponDefinition.VisualPrefab == null || _weaponSocket == null)
            {
                return;
            }

            _spawnedVisualInstance = Instantiate(_boundWeaponDefinition.VisualPrefab, _weaponSocket);
            _spawnedVisualInstance.transform.localPosition = Vector3.zero;
            _spawnedVisualInstance.transform.localRotation = Quaternion.identity;

            Collider[] colliders = _spawnedVisualInstance.GetComponentsInChildren<Collider>(includeInactive: true);
            for (int i = 0; i < colliders.Length; i++)
            {
                colliders[i].enabled = false;
            }
        }

        private void OnParrySucceeded(object attacker)
        {
            _parryClashRecoilTimer = 0.16f;
        }

        private void EnsureFirstPersonArmGripExists()
        {
            if (!_showFirstPersonArmGrip || _weaponSocket == null || _armGripRoot != null)
            {
                return;
            }

            Transform existing = _weaponSocket.Find("FirstPersonArmGrip");
            if (existing != null)
            {
                _armGripRoot = existing.gameObject;
                return;
            }

            _armGripRoot = new GameObject("FirstPersonArmGrip");
            _armGripRoot.transform.SetParent(_weaponSocket, worldPositionStays: false);
            _armGripRoot.transform.localPosition = Vector3.zero;
            _armGripRoot.transform.localRotation = Quaternion.identity;

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (litShader != null)
            {
                _gauntletMaterial = new Material(litShader)
                {
                    color = new Color(0.28f, 0.24f, 0.22f, 1f)
                };
                _armSleeveMaterial = new Material(litShader)
                {
                    color = new Color(0.18f, 0.14f, 0.13f, 1f)
                };
            }

            CreateArmPart(
                "GauntletGrip",
                PrimitiveType.Capsule,
                _armGripRoot.transform,
                localPos: new Vector3(0f, -0.055f, 0.01f),
                localEuler: Vector3.zero,
                localScale: new Vector3(0.085f, 0.075f, 0.095f),
                _gauntletMaterial);

            CreateArmPart(
                "WristBracer",
                PrimitiveType.Cylinder,
                _armGripRoot.transform,
                localPos: new Vector3(0.03f, -0.14f, -0.09f),
                localEuler: new Vector3(52f, -14f, 10f),
                localScale: new Vector3(0.095f, 0.09f, 0.095f),
                _gauntletMaterial);

            CreateArmPart(
                "ForearmSleeve",
                PrimitiveType.Capsule,
                _armGripRoot.transform,
                localPos: new Vector3(0.10f, -0.27f, -0.28f),
                localEuler: new Vector3(56f, -18f, 14f),
                localScale: new Vector3(0.115f, 0.24f, 0.115f),
                _armSleeveMaterial);
        }

        private static void CreateArmPart(
            string name,
            PrimitiveType primitiveType,
            Transform parent,
            Vector3 localPos,
            Vector3 localEuler,
            Vector3 localScale,
            Material material)
        {
            GameObject part = GameObject.CreatePrimitive(primitiveType);
            part.name = name;
            part.transform.SetParent(parent, worldPositionStays: false);
            part.transform.localPosition = localPos;
            part.transform.localRotation = Quaternion.Euler(localEuler);
            part.transform.localScale = localScale;

            Collider col = part.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(col);
                }
                else
                {
                    DestroyImmediate(col);
                }
            }

            Renderer renderer = part.GetComponent<Renderer>();
            if (renderer != null)
            {
                if (material != null)
                {
                    renderer.sharedMaterial = material;
                }

                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        private float ComputeReachScale()
        {
            if (_boundWeaponDefinition == null)
            {
                return 1f;
            }

            float maxForwardRange = _boundWeaponDefinition.HitboxShape == MeleeHitboxShape.Sphere
                ? _boundWeaponDefinition.HitboxLocalOffset.z + _boundWeaponDefinition.HitboxSphereRadius
                : _boundWeaponDefinition.HitboxLocalOffset.z + (_boundWeaponDefinition.HitboxBoxSize.z * 0.5f);

            return Mathf.Clamp(maxForwardRange / 2.15f, 0.75f, 1.45f);
        }

        private static Vector3 ScaleForwardReach(Vector3 localPos, float reachScale)
        {
            return new Vector3(localPos.x, localPos.y, localPos.z * reachScale);
        }

        private static Vector3 EvaluateQuadraticBezier(Vector3 p0, Vector3 p1, Vector3 p2, float t)
        {
            float u = 1f - t;
            return (u * u * p0) + (2f * u * t * p1) + (t * t * p2);
        }

        private static float SmoothStep01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - (2f * t));
        }

        private void EnsureSlashTrailExists()
        {
            if (_weaponSocket == null || _slashTrail != null)
            {
                return;
            }

            Transform existingTip = _weaponSocket.Find("BladeSlashTrailTip");
            GameObject tipGo;
            if (existingTip != null)
            {
                tipGo = existingTip.gameObject;
            }
            else
            {
                tipGo = new GameObject("BladeSlashTrailTip");
                tipGo.transform.SetParent(_weaponSocket, worldPositionStays: false);
                tipGo.transform.localPosition = new Vector3(0f, 0.78f, 0.15f);
            }

            _slashTrail = tipGo.GetComponent<TrailRenderer>();
            if (_slashTrail == null)
            {
                _slashTrail = tipGo.AddComponent<TrailRenderer>();
            }

            _slashTrail.time = 0.16f;
            _slashTrail.minVertexDistance = 0.02f;
            _slashTrail.startWidth = 0.14f;
            _slashTrail.endWidth = 0.01f;
            _slashTrail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _slashTrail.receiveShadows = false;
            _slashTrail.emitting = false;

            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.92f, 0.68f), 0f),
                    new GradientColorKey(new Color(0.95f, 0.35f, 0.15f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.85f, 0f),
                    new GradientAlphaKey(0.0f, 1f)
                });
            _slashTrail.colorGradient = gradient;

            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                _slashTrailMaterial = new Material(shader);
                _slashTrail.sharedMaterial = _slashTrailMaterial;
            }
        }

        private static void DestroyMaterialSafe(Material mat)
        {
            if (mat == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(mat);
            }
            else
            {
                DestroyImmediate(mat);
            }
        }
    }
}
