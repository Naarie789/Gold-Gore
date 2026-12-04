using System;
using GoldAndGore.Core;
using GoldAndGore.Presentation;
using GoldAndGore.Stats;
using UnityEngine;

namespace GoldAndGore.Player
{
    /// <summary>
    /// Handles first-person player locomotion and burst Dash dodging using <see cref="CharacterController"/>.
    /// Movement and Dash speeds dynamically scale with <see cref="StatType.MovementSpeed"/>.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerMovementController : MonoBehaviour
    {
        [Header("Movement Tuning")]
        [SerializeField]
        [Min(1f)]
        private float _sprintSpeedMultiplier = 1.35f;

        [SerializeField]
        [Min(1f)]
        private float _groundAcceleration = 32f;

        [SerializeField]
        [Min(1f)]
        private float _airAcceleration = 14f;

        [SerializeField]
        [Min(0f)]
        private float _coyoteTimeSeconds = 0.12f;

        [SerializeField]
        [Min(0f)]
        private float _jumpBufferSeconds = 0.12f;

        [SerializeField]
        [Min(0.1f)]
        private float _jumpHeight = 1.25f;

        [SerializeField]
        private float _gravity = -22f;

        [SerializeField]
        private float _groundedPullVelocity = -2f;

        [Header("Dash Mobility Tuning")]
        [SerializeField]
        [Min(1.2f)]
        private float _dashSpeedMultiplier = 2.85f;

        [SerializeField]
        [Min(0.05f)]
        private float _dashDurationSeconds = 0.22f;

        [SerializeField]
        [Min(0.1f)]
        private float _dashCooldownSeconds = 1.45f;

        [Header("CharacterController Capsule Defaults")]
        [SerializeField]
        private float _capsuleHeight = 1.8f;

        [SerializeField]
        private float _capsuleRadius = 0.35f;

        [SerializeField]
        private Vector3 _capsuleCenter = new Vector3(0f, 0.9f, 0f);

        private CharacterController _characterController;
        private IStatProvider _statProvider;
        private IRunStateProvider _runStateProvider;
        private HealthComponent _health;

        private Vector3 _currentHorizontalVelocity;
        private Vector3 _dashWorldDirection;
        private float _dashTimeRemaining;
        private float _dashCooldownRemaining;
        private float _coyoteTimeRemaining;
        private float _jumpBufferRemaining;
        private float _verticalVelocity;
        private bool _isSprinting;
        private bool _isInitialized;

        public CharacterController CharacterController => _characterController;
        public Vector3 CurrentHorizontalVelocity => _currentHorizontalVelocity;
        public float VerticalVelocity => _verticalVelocity;
        public bool IsGrounded => _characterController != null && _characterController.isGrounded;
        public bool IsDashing => _dashTimeRemaining > 0f;
        public bool IsSprinting => _isSprinting;
        public float DashCooldownRemaining => _dashCooldownRemaining;
        public float DashCooldownDuration => Mathf.Max(0.1f, _dashCooldownSeconds);
        public Vector3 CurrentDashDirection => _dashWorldDirection;

        public float DashNormalizedProgress =>
            IsDashing && _dashDurationSeconds > 0.0001f
                ? Mathf.Clamp01(1f - (_dashTimeRemaining / _dashDurationSeconds))
                : 0f;

        public float CurrentMoveSpeedStat =>
            _statProvider != null
                ? _statProvider.GetValue(StatType.MovementSpeed)
                : EntityStatsDefinition.GetDefaultEntry(StatType.MovementSpeed).BaseValue;

        public event Action<Vector3> DashStarted;
        public event Action DashCompleted;

        private void Awake()
        {
            if (!_isInitialized)
            {
                var health = GetComponent<HealthComponent>();
                Initialize(health != null ? health.StatProvider : null, null, health);
            }
        }

        public void Initialize(
            IStatProvider statProvider,
            IRunStateProvider runStateProvider = null,
            HealthComponent health = null)
        {
            _characterController = GetComponent<CharacterController>();
            if (_characterController == null)
            {
                _characterController = gameObject.AddComponent<CharacterController>();
            }

            ConfigureCharacterControllerDefaults(_characterController);

            _statProvider = statProvider ?? new RuntimeStatBlock();
            _runStateProvider = runStateProvider;
            _health = health;
            _currentHorizontalVelocity = Vector3.zero;
            _dashWorldDirection = transform.forward;
            _dashTimeRemaining = 0f;
            _dashCooldownRemaining = 0f;
            _coyoteTimeRemaining = 0f;
            _jumpBufferRemaining = 0f;
            _verticalVelocity = 0f;
            _isSprinting = false;
            _isInitialized = true;
        }

        public bool CanMove()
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

        public bool CanStartDash()
        {
            return CanMove() && !IsDashing && _dashCooldownRemaining <= 0f;
        }

        /// <summary>
        /// Starts a high-speed horizontal dash in the direction of <paramref name="moveInput"/>
        /// (or forward along <c>transform.forward</c> if <paramref name="moveInput"/> is zero).
        /// </summary>
        public bool TryStartDash(Vector2 moveInput)
        {
            if (!_isInitialized)
            {
                Awake();
            }

            if (!CanStartDash())
            {
                return false;
            }

            Vector3 localDir = Vector3.forward;
            if (!float.IsNaN(moveInput.x) && !float.IsNaN(moveInput.y) &&
                !float.IsInfinity(moveInput.x) && !float.IsInfinity(moveInput.y) &&
                moveInput.sqrMagnitude > 0.01f)
            {
                Vector2 normalized = moveInput.normalized;
                localDir = new Vector3(normalized.x, 0f, normalized.y);
            }

            Vector3 worldDir = transform.TransformDirection(localDir);
            worldDir.y = 0f;
            _dashWorldDirection = worldDir.sqrMagnitude > 0.001f ? worldDir.normalized : Vector3.forward;

            _dashTimeRemaining = Mathf.Max(0.05f, _dashDurationSeconds);
            _dashCooldownRemaining = Mathf.Max(_dashTimeRemaining, _dashCooldownSeconds);
            _currentHorizontalVelocity = _dashWorldDirection * (Mathf.Max(1f, CurrentMoveSpeedStat) * Mathf.Max(1.2f, _dashSpeedMultiplier));

            CombatVfxSpawner.SpawnDashWindVfx(transform.position, _dashWorldDirection);
            GameAudioPresenter.Instance?.PlayDashWhoosh();
            DashStarted?.Invoke(_dashWorldDirection);
            return true;
        }

        /// <summary>
        /// Computes the world-space horizontal velocity vector for a 2D move input, sprint state, or active Dash.
        /// Clamps diagonal input magnitude to 1 so diagonal movement is never faster than cardinal movement.
        /// </summary>
        public Vector3 ComputeHorizontalVelocity(Vector2 moveInput, bool isSprinting)
        {
            if (!CanMove())
            {
                return Vector3.zero;
            }

            float baseSpeed = Mathf.Max(0f, CurrentMoveSpeedStat);
            if (IsDashing)
            {
                return _dashWorldDirection * (baseSpeed * Mathf.Max(1.2f, _dashSpeedMultiplier));
            }

            if (float.IsNaN(moveInput.x) || float.IsNaN(moveInput.y) ||
                float.IsInfinity(moveInput.x) || float.IsInfinity(moveInput.y))
            {
                return Vector3.zero;
            }

            Vector2 clampedInput = Vector2.ClampMagnitude(moveInput, 1f);
            Vector3 localDirection = new Vector3(clampedInput.x, 0f, clampedInput.y);
            Vector3 worldDirection = transform.TransformDirection(localDirection);

            float speed = baseSpeed;
            if (isSprinting && clampedInput.sqrMagnitude > 0.0001f)
            {
                speed *= Mathf.Max(1f, _sprintSpeedMultiplier);
            }

            return worldDirection * speed;
        }

        /// <summary>
        /// Advances player movement and dash timers by <paramref name="deltaTime"/> seconds.
        /// </summary>
        public void StepMovement(Vector2 moveInput, bool isSprinting, bool jumpPressed, float deltaTime)
        {
            if (!_isInitialized)
            {
                Awake();
            }

            if (deltaTime <= 0f)
            {
                return;
            }

            if (!CanMove())
            {
                _dashTimeRemaining = 0f;
                _currentHorizontalVelocity = Vector3.zero;
                return;
            }

            if (_dashCooldownRemaining > 0f)
            {
                _dashCooldownRemaining = Mathf.Max(0f, _dashCooldownRemaining - deltaTime);
            }

            if (_dashTimeRemaining > 0f)
            {
                _dashTimeRemaining = Mathf.Max(0f, _dashTimeRemaining - deltaTime);
                if (_dashTimeRemaining <= 0f)
                {
                    DashCompleted?.Invoke();
                }
            }

            Vector3 targetHorizontalVelocity = ComputeHorizontalVelocity(moveInput, isSprinting);
            _isSprinting = isSprinting && !IsDashing && moveInput.sqrMagnitude > 0.01f && CanMove();

            if (IsDashing)
            {
                _currentHorizontalVelocity = targetHorizontalVelocity;
            }
            else
            {
                bool groundedNow = _characterController == null || _characterController.isGrounded;
                float accel = groundedNow ? _groundAcceleration : _airAcceleration;
                _currentHorizontalVelocity = Vector3.MoveTowards(
                    _currentHorizontalVelocity,
                    targetHorizontalVelocity,
                    accel * deltaTime);
            }

            if (_characterController == null || !_characterController.enabled)
            {
                return;
            }

            bool grounded = _characterController.isGrounded;
            if (grounded)
            {
                _coyoteTimeRemaining = _coyoteTimeSeconds;
                if (_verticalVelocity < 0f)
                {
                    _verticalVelocity = _groundedPullVelocity;
                }
            }
            else if (_coyoteTimeRemaining > 0f)
            {
                _coyoteTimeRemaining = Mathf.Max(0f, _coyoteTimeRemaining - deltaTime);
            }

            if (jumpPressed)
            {
                _jumpBufferRemaining = _jumpBufferSeconds;
            }
            else if (_jumpBufferRemaining > 0f)
            {
                _jumpBufferRemaining = Mathf.Max(0f, _jumpBufferRemaining - deltaTime);
            }

            if (_coyoteTimeRemaining > 0f && _jumpBufferRemaining > 0f && !IsDashing && _jumpHeight > 0f && _gravity < 0f)
            {
                _verticalVelocity = Mathf.Sqrt(_jumpHeight * -2f * _gravity);
                _coyoteTimeRemaining = 0f;
                _jumpBufferRemaining = 0f;
            }

            _verticalVelocity += _gravity * deltaTime;

            Vector3 fullVelocity = _currentHorizontalVelocity + (Vector3.up * _verticalVelocity);
            _characterController.Move(fullVelocity * deltaTime);
        }

        private void ConfigureCharacterControllerDefaults(CharacterController controller)
        {
            if (controller == null)
            {
                return;
            }

            controller.height = Mathf.Max(0.5f, _capsuleHeight);
            controller.radius = Mathf.Max(0.1f, _capsuleRadius);
            controller.center = _capsuleCenter;
        }
    }
}
