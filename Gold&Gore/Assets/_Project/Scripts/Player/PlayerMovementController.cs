using GoldAndGore.Core;
using GoldAndGore.Stats;
using UnityEngine;

namespace GoldAndGore.Player
{
    /// <summary>
    /// Handles first-person player locomotion using <see cref="CharacterController"/>.
    /// Movement speed is dynamically read from <see cref="StatType.MovementSpeed"/> so any stat
    /// changes from roulette gambling or modifiers take effect immediately.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerMovementController : MonoBehaviour
    {
        [Header("Movement Tuning")]
        [SerializeField]
        [Min(1f)]
        private float _sprintSpeedMultiplier = 1.35f;

        [SerializeField]
        [Min(0.1f)]
        private float _jumpHeight = 1.25f;

        [SerializeField]
        private float _gravity = -22f;

        [SerializeField]
        private float _groundedPullVelocity = -2f;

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
        private float _verticalVelocity;
        private bool _isInitialized;

        public CharacterController CharacterController => _characterController;
        public Vector3 CurrentHorizontalVelocity => _currentHorizontalVelocity;
        public float VerticalVelocity => _verticalVelocity;
        public bool IsGrounded => _characterController != null && _characterController.isGrounded;

        public float CurrentMoveSpeedStat =>
            _statProvider != null
                ? _statProvider.GetValue(StatType.MovementSpeed)
                : EntityStatsDefinition.GetDefaultEntry(StatType.MovementSpeed).BaseValue;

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
            _verticalVelocity = 0f;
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

        /// <summary>
        /// Computes the world-space horizontal velocity vector for a 2D move input and sprint state.
        /// Clamps diagonal input magnitude to 1 so diagonal movement is never faster than cardinal movement.
        /// </summary>
        public Vector3 ComputeHorizontalVelocity(Vector2 moveInput, bool isSprinting)
        {
            if (!CanMove())
            {
                return Vector3.zero;
            }

            if (float.IsNaN(moveInput.x) || float.IsNaN(moveInput.y) ||
                float.IsInfinity(moveInput.x) || float.IsInfinity(moveInput.y))
            {
                return Vector3.zero;
            }

            Vector2 clampedInput = Vector2.ClampMagnitude(moveInput, 1f);
            Vector3 localDirection = new Vector3(clampedInput.x, 0f, clampedInput.y);
            Vector3 worldDirection = transform.TransformDirection(localDirection);

            float speed = Mathf.Max(0f, CurrentMoveSpeedStat);
            if (isSprinting && clampedInput.sqrMagnitude > 0.0001f)
            {
                speed *= Mathf.Max(1f, _sprintSpeedMultiplier);
            }

            return worldDirection * speed;
        }

        /// <summary>
        /// Advances player movement by <paramref name="deltaTime"/> seconds.
        /// </summary>
        public void StepMovement(Vector2 moveInput, bool isSprinting, bool jumpPressed, float deltaTime)
        {
            if (!_isInitialized)
            {
                Awake();
            }

            if (deltaTime <= 0f || _characterController == null || !_characterController.enabled)
            {
                return;
            }

            if (!CanMove())
            {
                _currentHorizontalVelocity = Vector3.zero;
                return;
            }

            bool grounded = _characterController.isGrounded;
            if (grounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = _groundedPullVelocity;
            }

            if (grounded && jumpPressed && _jumpHeight > 0f && _gravity < 0f)
            {
                _verticalVelocity = Mathf.Sqrt(_jumpHeight * -2f * _gravity);
            }

            _verticalVelocity += _gravity * deltaTime;
            _currentHorizontalVelocity = ComputeHorizontalVelocity(moveInput, isSprinting);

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
