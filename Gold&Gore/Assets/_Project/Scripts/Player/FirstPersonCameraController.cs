using GoldAndGore.Core;
using GoldAndGore.Settings;
using GoldAndGore.Stats;
using UnityEngine;

namespace GoldAndGore.Player
{
    /// <summary>
    /// First-person camera controller with yaw/pitch look, settings-synced sensitivity/InvertY/FOV,
    /// trauma-based camera shake (hits, crits, parries, damage, boss horns), sprint/dash dynamic FOV kick,
    /// cinematic override support, and RunState-driven cursor management.
    /// </summary>
    public sealed class FirstPersonCameraController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform _playerBody;
        [SerializeField] private Transform _cameraPivot;
        [SerializeField] private Camera _firstPersonCamera;

        [Header("Look Settings")]
        [SerializeField] [Min(0.001f)] private float _lookSensitivity = 0.15f;
        [SerializeField] [Range(-89f, 0f)] private float _minPitch = -85f;
        [SerializeField] [Range(0f, 89f)] private float _maxPitch = 85f;
        [SerializeField] private bool _invertY;
        [SerializeField] private Vector3 _eyeLocalOffset = new Vector3(0f, 1.6f, 0.12f);
        [SerializeField] [Range(50f, 110f)] private float _firstPersonFieldOfView = 72f;
        [SerializeField] private bool _manageCursorLock = true;

        [Header("Camera Shake & Dynamic FOV Feedback")]
        [SerializeField] [Min(0f)] private float _maxShakePositionOffset = 0.14f;
        [SerializeField] [Min(0f)] private float _maxShakeRollDegrees = 2.8f;
        [SerializeField] [Min(0.2f)] private float _traumaDecayPerSecond = 2.4f;
        [SerializeField] [Min(0f)] private float _sprintFovBoost = 5.5f;
        [SerializeField] [Min(0f)] private float _dashFovBoost = 11.5f;

        private IRunStateProvider _runStateProvider;
        private HealthComponent _health;
        private PlayerMovementController _movement;
        private float _currentPitch;
        private float _currentYaw;
        private float _shakeTrauma;
        private float _shakeSeed;
        private float _shakeIntensitySetting = 1f;
        private float _currentDynamicFov;
        private bool _isCinematicOverrideActive;
        private bool _isInitialized;

        public Transform CameraPivot => _cameraPivot;
        public Camera FirstPersonCamera => _firstPersonCamera;
        public float CurrentPitch => _currentPitch;
        public float CurrentYaw => _currentYaw;
        public float CurrentTrauma => _shakeTrauma;
        public bool IsCinematicOverrideActive => _isCinematicOverrideActive;

        public float LookSensitivity
        {
            get => _lookSensitivity;
            set => _lookSensitivity = Mathf.Max(0.001f, value);
        }

        public bool InvertY
        {
            get => _invertY;
            set => _invertY = value;
        }

        public float BaseFieldOfView
        {
            get => _firstPersonFieldOfView;
            set
            {
                _firstPersonFieldOfView = Mathf.Clamp(value, 55f, 105f);
                if (_firstPersonCamera != null && !Application.isPlaying)
                {
                    _firstPersonCamera.fieldOfView = _firstPersonFieldOfView;
                }
            }
        }

        private void Awake()
        {
            if (!_isInitialized)
            {
                Initialize(_playerBody, _cameraPivot, null, GetComponent<HealthComponent>());
            }
        }

        private void OnDestroy()
        {
            if (_runStateProvider != null)
            {
                _runStateProvider.StateChanged -= OnRunStateChanged;
            }

            if (Application.isPlaying)
            {
                GameSettingsService.Shared.SettingsChanged -= OnSettingsChanged;
            }
        }

        private void LateUpdate()
        {
            if (!_isInitialized || !Application.isPlaying)
            {
                return;
            }

            TickCameraFeedback(Time.unscaledDeltaTime);
        }

        public void Initialize(
            Transform playerBody,
            Transform cameraPivot,
            IRunStateProvider runStateProvider = null,
            HealthComponent health = null)
        {
            if (_runStateProvider != null)
            {
                _runStateProvider.StateChanged -= OnRunStateChanged;
            }

            _playerBody = playerBody != null ? playerBody : transform;
            _health = health;
            _runStateProvider = runStateProvider;
            _movement = _playerBody.GetComponent<PlayerMovementController>();

            if (cameraPivot != null)
            {
                _cameraPivot = cameraPivot;
            }

            if (_cameraPivot == null)
            {
                Transform existingPivot = _playerBody.Find("FirstPersonCameraPivot");
                if (existingPivot != null)
                {
                    _cameraPivot = existingPivot;
                }
                else
                {
                    var pivotGo = new GameObject("FirstPersonCameraPivot");
                    _cameraPivot = pivotGo.transform;
                    _cameraPivot.SetParent(_playerBody, worldPositionStays: false);
                }
            }

            _cameraPivot.localPosition = _eyeLocalOffset;
            AttachAndConfigureFirstPersonCamera();

            _currentYaw = _playerBody.eulerAngles.y;
            _currentPitch = NormalizeAngle(_cameraPivot.localEulerAngles.x);
            _currentPitch = Mathf.Clamp(_currentPitch, _minPitch, _maxPitch);
            _cameraPivot.localRotation = Quaternion.Euler(_currentPitch, 0f, 0f);
            _currentDynamicFov = _firstPersonFieldOfView;
            _shakeSeed = UnityEngine.Random.Range(1f, 999f);

            if (Application.isPlaying)
            {
                ApplySettings(GameSettingsService.Shared.Current);
                GameSettingsService.Shared.SettingsChanged -= OnSettingsChanged;
                GameSettingsService.Shared.SettingsChanged += OnSettingsChanged;
            }

            if (_runStateProvider != null)
            {
                _runStateProvider.StateChanged += OnRunStateChanged;
                UpdateCursorState(_runStateProvider.CurrentState);
            }

            _isInitialized = true;
        }

        public void SetCinematicOverride(bool active)
        {
            _isCinematicOverrideActive = active;
            if (!active && _firstPersonCamera != null && _cameraPivot != null)
            {
                _firstPersonCamera.transform.SetParent(_cameraPivot, worldPositionStays: false);
                _firstPersonCamera.transform.localPosition = Vector3.zero;
                _firstPersonCamera.transform.localRotation = Quaternion.identity;
                _firstPersonCamera.fieldOfView = _firstPersonFieldOfView;
            }
        }

        public void SetOrientation(float yawDegrees, float pitchDegrees = 0f)
        {
            _currentYaw = Mathf.Repeat(yawDegrees, 360f);
            _currentPitch = Mathf.Clamp(pitchDegrees, _minPitch, _maxPitch);
            if (_playerBody != null)
            {
                _playerBody.rotation = Quaternion.Euler(0f, _currentYaw, 0f);
            }
            if (_cameraPivot != null)
            {
                _cameraPivot.localRotation = Quaternion.Euler(_currentPitch, 0f, 0f);
            }
        }

        /// <summary>
        /// Adds quadratic camera shake trauma in [0..1] (e.g., 0.25 on melee hit, 0.45 on crit/hurt, 0.65 on boss arrival).
        /// </summary>
        public void AddCameraShake(float traumaAmount)
        {
            if (traumaAmount <= 0f)
            {
                return;
            }

            _shakeTrauma = Mathf.Clamp01(_shakeTrauma + traumaAmount);
        }

        public void TickCameraFeedback(float deltaTime)
        {
            if (_isCinematicOverrideActive || _firstPersonCamera == null)
            {
                return;
            }

            if (deltaTime > 0f && _shakeTrauma > 0f)
            {
                _shakeTrauma = Mathf.Max(0f, _shakeTrauma - (_traumaDecayPerSecond * deltaTime));
            }

            float shakePower = _shakeTrauma * _shakeTrauma * _shakeIntensitySetting;
            if (shakePower > 0.0001f)
            {
                float t = Time.unscaledTime * 28f;
                float offsetX = (Mathf.PerlinNoise(_shakeSeed, t) * 2f - 1f) * _maxShakePositionOffset * shakePower;
                float offsetY = (Mathf.PerlinNoise(_shakeSeed + 17.3f, t) * 2f - 1f) * _maxShakePositionOffset * shakePower;
                float roll = (Mathf.PerlinNoise(_shakeSeed + 41.7f, t) * 2f - 1f) * _maxShakeRollDegrees * shakePower;

                _firstPersonCamera.transform.localPosition = new Vector3(offsetX, offsetY, 0f);
                _firstPersonCamera.transform.localRotation = Quaternion.Euler(0f, 0f, roll);
            }
            else
            {
                _firstPersonCamera.transform.localPosition = Vector3.zero;
                _firstPersonCamera.transform.localRotation = Quaternion.identity;
            }

            float targetFov = _firstPersonFieldOfView;
            bool gameplayActive = _runStateProvider == null || _runStateProvider.IsGameplayActive;
            if (gameplayActive && _movement != null)
            {
                if (_movement.IsDashing)
                {
                    targetFov += _dashFovBoost;
                }
                else if (_movement.IsSprinting)
                {
                    targetFov += _sprintFovBoost;
                }
            }

            float blend = deltaTime > 0f ? Mathf.Clamp01(deltaTime * 11f) : 1f;
            _currentDynamicFov = Mathf.Lerp(_currentDynamicFov, targetFov, blend);
            _firstPersonCamera.fieldOfView = Mathf.Clamp(_currentDynamicFov, 50f, 118f);
        }

        public void ApplySettings(GameSettingsData settings)
        {
            if (settings == null)
            {
                return;
            }

            _lookSensitivity = Mathf.Clamp(settings.MouseSensitivity, 0.03f, 0.65f);
            _invertY = settings.InvertY;
            _firstPersonFieldOfView = Mathf.Clamp(settings.FieldOfView, 55f, 105f);
            _shakeIntensitySetting = Mathf.Clamp01(settings.CameraShakeIntensity);
        }

        public void AttachAndConfigureFirstPersonCamera()
        {
            if (_cameraPivot == null)
            {
                return;
            }

            if (_firstPersonCamera == null) _firstPersonCamera = _cameraPivot.GetComponentInChildren<Camera>();
            if (_firstPersonCamera == null) _firstPersonCamera = Camera.main;
            if (_firstPersonCamera == null) _firstPersonCamera = FindAnyObjectByType<Camera>();

            if (_firstPersonCamera != null)
            {
                _firstPersonCamera.transform.SetParent(_cameraPivot, worldPositionStays: false);
                _firstPersonCamera.transform.localPosition = Vector3.zero;
                _firstPersonCamera.transform.localRotation = Quaternion.identity;
                _firstPersonCamera.transform.localScale = Vector3.one;

                _firstPersonCamera.tag = "MainCamera";
                _firstPersonCamera.orthographic = false;
                _firstPersonCamera.fieldOfView = Mathf.Clamp(_firstPersonFieldOfView, 50f, 110f);
                _firstPersonCamera.nearClipPlane = 0.08f;
                _firstPersonCamera.enabled = true;

                MonoBehaviour[] cameraBehaviours = _firstPersonCamera.GetComponents<MonoBehaviour>();
                for (int i = 0; i < cameraBehaviours.Length; i++)
                {
                    MonoBehaviour mb = cameraBehaviours[i];
                    if (mb == null) continue;
                    string typeName = mb.GetType().Name;
                    if (typeName == "PostProcessLayer" || typeName == "PostProcessVolume")
                    {
                        mb.enabled = false;
                    }
                }

                Camera[] allCameras = FindObjectsByType<Camera>();
                for (int i = 0; i < allCameras.Length; i++)
                {
                    Camera cam = allCameras[i];
                    if (cam != null && cam != _firstPersonCamera && cam.targetTexture == null)
                    {
                        cam.enabled = false;
                    }
                }
            }
        }

        public void ApplyLookInput(Vector2 lookInput)
        {
            if (!_isInitialized)
            {
                Awake();
            }

            if (!CanLook())
            {
                return;
            }

            if (float.IsNaN(lookInput.x) || float.IsNaN(lookInput.y) ||
                float.IsInfinity(lookInput.x) || float.IsInfinity(lookInput.y))
            {
                return;
            }

            float yawDelta = lookInput.x * _lookSensitivity;
            float pitchDelta = lookInput.y * _lookSensitivity * (_invertY ? 1f : -1f);

            _currentYaw = Mathf.Repeat(_currentYaw + yawDelta, 360f);
            _currentPitch = Mathf.Clamp(_currentPitch + pitchDelta, _minPitch, _maxPitch);

            if (_playerBody != null)
            {
                _playerBody.rotation = Quaternion.Euler(0f, _currentYaw, 0f);
            }

            if (_cameraPivot != null)
            {
                _cameraPivot.localRotation = Quaternion.Euler(_currentPitch, 0f, 0f);
            }
        }

        public bool CanLook()
        {
            if (_isCinematicOverrideActive)
            {
                return false;
            }

            if (_health != null && !_health.IsAlive)
            {
                return false;
            }

            if (_runStateProvider != null && !_runStateProvider.IsGameplayActive)
            {
                return false;
            }

            return true;
        }

        private void OnSettingsChanged(GameSettingsData settings)
        {
            ApplySettings(settings);
        }

        private void OnRunStateChanged(RunState previous, RunState current)
        {
            UpdateCursorState(current);
        }

        private void UpdateCursorState(RunState state)
        {
            if (!_manageCursorLock || !Application.isPlaying)
            {
                return;
            }

            bool lockCursor = state == RunState.Playing;
            Cursor.lockState = lockCursor ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !lockCursor;
        }

        private static float NormalizeAngle(float angleDegrees)
        {
            angleDegrees %= 360f;
            if (angleDegrees > 180f)
            {
                angleDegrees -= 360f;
            }

            return angleDegrees;
        }
    }
}
