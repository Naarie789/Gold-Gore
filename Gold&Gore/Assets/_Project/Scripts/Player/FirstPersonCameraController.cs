using GoldAndGore.Core;
using GoldAndGore.Stats;
using UnityEngine;

namespace GoldAndGore.Player
{
    /// <summary>
    /// First-person camera look controller. Rotates the player body horizontally (yaw)
    /// and the camera pivot vertically (clamped pitch). Automatically attaches the scene camera
    /// (even if untagged or orthographic like in Slavica Free 2022 Version) to the player's eye pivot
    /// and manages cursor lock based on <see cref="RunState"/>.
    /// </summary>
    public sealed class FirstPersonCameraController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField]
        private Transform _playerBody;

        [SerializeField]
        private Transform _cameraPivot;

        [SerializeField]
        private Camera _firstPersonCamera;

        [Header("Look Settings")]
        [SerializeField]
        [Min(0.001f)]
        private float _lookSensitivity = 0.15f;

        [SerializeField]
        [Range(-89f, 0f)]
        private float _minPitch = -85f;

        [SerializeField]
        [Range(0f, 89f)]
        private float _maxPitch = 85f;

        [SerializeField]
        private bool _invertY;

        [SerializeField]
        private Vector3 _eyeLocalOffset = new Vector3(0f, 1.6f, 0.12f);

        [SerializeField]
        [Range(50f, 110f)]
        private float _firstPersonFieldOfView = 72f;

        [SerializeField]
        private bool _manageCursorLock = true;

        private IRunStateProvider _runStateProvider;
        private HealthComponent _health;
        private float _currentPitch;
        private float _currentYaw;
        private bool _isInitialized;

        public Transform CameraPivot => _cameraPivot;
        public Camera FirstPersonCamera => _firstPersonCamera;
        public float CurrentPitch => _currentPitch;
        public float CurrentYaw => _currentYaw;
        public float LookSensitivity
        {
            get => _lookSensitivity;
            set => _lookSensitivity = Mathf.Max(0.001f, value);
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

            if (_runStateProvider != null)
            {
                _runStateProvider.StateChanged += OnRunStateChanged;
                UpdateCursorState(_runStateProvider.CurrentState);
            }

            _isInitialized = true;
        }

        /// <summary>
        /// Ensures a perspective camera is parented directly to <see cref="_cameraPivot"/> at (0,0,0),
        /// even when the scene's camera was untagged or orthographic (e.g. Slavica Free 2022 Version).
        /// </summary>
        public void AttachAndConfigureFirstPersonCamera()
        {
            if (_cameraPivot == null)
            {
                return;
            }

            if (_firstPersonCamera == null)
            {
                _firstPersonCamera = _cameraPivot.GetComponentInChildren<Camera>();
            }

            if (_firstPersonCamera == null)
            {
                _firstPersonCamera = Camera.main;
            }

            if (_firstPersonCamera == null)
            {
                _firstPersonCamera = FindAnyObjectByType<Camera>();
            }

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

                // Disable any legacy Built-in Render Pipeline PostProcessLayer on the camera if present in a URP project
                MonoBehaviour[] cameraBehaviours = _firstPersonCamera.GetComponents<MonoBehaviour>();
                for (int i = 0; i < cameraBehaviours.Length; i++)
                {
                    MonoBehaviour mb = cameraBehaviours[i];
                    if (mb == null)
                    {
                        continue;
                    }

                    string typeName = mb.GetType().Name;
                    if (typeName == "PostProcessLayer" || typeName == "PostProcessVolume")
                    {
                        mb.enabled = false;
                    }
                }

                // Ensure no other stray scene cameras override our first-person camera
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

        /// <summary>
        /// Applies raw 2D look input delta (e.g. from mouse or gamepad right stick).
        /// Ignored when dead or when <see cref="RunState"/> is not <see cref="RunState.Playing"/>.
        /// </summary>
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
