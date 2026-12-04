using System;
using GoldAndGore.Combat;
using GoldAndGore.Core;
using GoldAndGore.Presentation;
using GoldAndGore.Settings;
using GoldAndGore.Stats;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GoldAndGore.Player
{
    /// <summary>
    /// Root player coordinator for Rio in first-person mode.
    /// Wires together player stats, health, movement, Dash, first-person look, melee combat, Parry, and Input System actions.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(HealthComponent))]
    [RequireComponent(typeof(PlayerMovementController))]
    [RequireComponent(typeof(FirstPersonCameraController))]
    [RequireComponent(typeof(MeleeWeaponController))]
    public sealed class PlayerActor : MonoBehaviour
    {
        [Header("Data Definitions")]
        [SerializeField]
        private EntityStatsDefinition _playerStatsDefinition;

        [SerializeField]
        private WeaponDefinition _startingWeaponDefinition;

        [Header("Input System")]
        [Tooltip("Assign Assets/InputSystem_Actions.inputactions here. If unassigned, default bindings are created at runtime.")]
        [SerializeField]
        private InputActionAsset _inputActionsAsset;

        [Header("Scene Dependencies")]
        [SerializeField]
        private RunStateController _runStateController;

        [SerializeField]
        private Transform _cameraPivot;

        [Tooltip("Optional character meshes (e.g. Rio's body/head SkinnedMeshRenderers) to hide from the first-person camera via ShadowCastingMode.ShadowsOnly.")]
        [SerializeField]
        private Renderer[] _firstPersonHiddenRenderers;

        private RuntimeStatBlock _stats;
        private HealthComponent _health;
        private PlayerMovementController _movement;
        private FirstPersonCameraController _cameraController;
        private MeleeWeaponController _weaponController;
        private FirstPersonWeaponView _weaponView;
        private CharacterAnimatorBridge _animatorBridge;
        private IRunStateProvider _runStateProvider;

        private InputActionMap _playerActionMap;
        private InputAction _moveAction;
        private InputAction _lookAction;
        private InputAction _attackAction;
        private InputAction _parryAction;
        private InputAction _dashAction;
        private InputAction _sprintAction;
        private InputAction _jumpAction;
        private InputAction _interactAction;
        private InputAction _pauseAction;
        private bool _ownsRuntimeActionMap;
        private bool _ownsDedicatedParryAction;
        private bool _ownsDedicatedDashAction;
        private bool _ownsDedicatedInteractAction;
        private bool _ownsDedicatedPauseAction;
        private bool _isInitialized;

        public IStatProvider Stats => _stats;
        public HealthComponent Health => _health;
        public PlayerMovementController Movement => _movement;
        public FirstPersonCameraController CameraController => _cameraController;
        public MeleeWeaponController WeaponController => _weaponController;
        public InputActionAsset InputActionsAsset => _inputActionsAsset;
        public InputActionMap PlayerActionMap => _playerActionMap;

        public event Action InteractPressed;
        public event Action PausePressed;

        private void Awake()
        {
            if (!_isInitialized)
            {
                Initialize(_playerStatsDefinition, _startingWeaponDefinition, _runStateController);
            }
        }

        private void OnEnable()
        {
            EnableInputActions();
        }

        private void OnDisable()
        {
            DisableInputActions();
        }

        private void OnDestroy()
        {
            if (_health != null)
            {
                _health.Died -= OnPlayerDied;
            }

            DisposeCustomActions();
        }

        private void Update()
        {
            if (!_isInitialized)
            {
                return;
            }

            if (_pauseAction != null && _pauseAction.WasPressedThisFrame())
            {
                PausePressed?.Invoke();
            }

            if (_interactAction != null && _interactAction.WasPressedThisFrame())
            {
                InteractPressed?.Invoke();
            }

            float dt = Time.deltaTime;
            if (_runStateProvider == null || _runStateProvider.IsGameplayActive)
            {
                _stats.Tick(dt);
            }

            Vector2 lookInput = _lookAction != null ? _lookAction.ReadValue<Vector2>() : Vector2.zero;
            _cameraController.ApplyLookInput(lookInput);

            Vector2 moveInput = _moveAction != null ? _moveAction.ReadValue<Vector2>() : Vector2.zero;

            if (_dashAction != null && _dashAction.WasPressedThisFrame())
            {
                _movement.TryStartDash(moveInput);
            }

            bool isSprinting = _sprintAction != null && _sprintAction.IsPressed();
            bool jumpPressed = _jumpAction != null && _jumpAction.WasPressedThisFrame();
            _movement.StepMovement(moveInput, isSprinting, jumpPressed, dt);

            if (_parryAction != null && _parryAction.WasPressedThisFrame())
            {
                _weaponController.TryStartParry();
            }
            else if (_attackAction != null && (_attackAction.IsPressed() || _attackAction.WasPressedThisFrame()))
            {
                _weaponController.TryStartAttack();
            }
        }

        public string GetActionBindingDisplay(string actionName, string fallback)
        {
            InputAction action = _playerActionMap != null ? _playerActionMap.FindAction(actionName, throwIfNotFound: false) : null;
            if (action == null)
            {
                return fallback;
            }

            for (int i = 0; i < action.bindings.Count; i++)
            {
                InputBinding b = action.bindings[i];
                if (b.isComposite || b.isPartOfComposite)
                {
                    continue;
                }

                if (string.IsNullOrEmpty(b.groups) || b.groups.Contains("Keyboard"))
                {
                    string display = action.GetBindingDisplayString(i);
                    if (!string.IsNullOrEmpty(display))
                    {
                        return display;
                    }
                }
            }

            string anyDisplay = action.GetBindingDisplayString();
            return string.IsNullOrEmpty(anyDisplay) ? fallback : anyDisplay;
        }

        public void Initialize(
            EntityStatsDefinition statsDefinition = null,
            WeaponDefinition startingWeapon = null,
            RunStateController runStateController = null,
            IRandomSource randomSource = null)
        {
            if (_health != null)
            {
                _health.Died -= OnPlayerDied;
            }

            _playerStatsDefinition = statsDefinition != null ? statsDefinition : _playerStatsDefinition;
            _startingWeaponDefinition = startingWeapon != null ? startingWeapon : _startingWeaponDefinition;
            _runStateController = runStateController != null ? runStateController : _runStateController;
            _runStateProvider = _runStateController;

            _stats = new RuntimeStatBlock(_playerStatsDefinition);

            _health = GetComponent<HealthComponent>();
            _health.Team = CombatTeam.Player;
            _health.Initialize(_stats, _runStateProvider, healOnMaxHealthIncrease: false);
            _health.Died += OnPlayerDied;

            _cameraController = GetComponent<FirstPersonCameraController>();
            _cameraController.Initialize(transform, _cameraPivot, _runStateProvider, _health);
            _cameraPivot = _cameraController.CameraPivot;

            _movement = GetComponent<PlayerMovementController>();
            _movement.Initialize(_stats, _runStateProvider, _health);

            _weaponController = GetComponent<MeleeWeaponController>();
            _weaponController.SetAttackOrigin(_cameraPivot != null ? _cameraPivot : transform);
            _weaponController.Initialize(
                attackerStats: _stats,
                attackerDamageable: _health,
                damageCalculator: new DamageCalculator(randomSource),
                runStateProvider: _runStateProvider,
                initialWeapon: _startingWeaponDefinition);

            _weaponView = GetComponent<FirstPersonWeaponView>();
            if (_weaponView == null)
            {
                _weaponView = gameObject.AddComponent<FirstPersonWeaponView>();
            }

            _weaponView.Initialize(_weaponController, _cameraPivot, _movement);

            _animatorBridge = GetComponent<CharacterAnimatorBridge>();
            if (_animatorBridge == null)
            {
                _animatorBridge = gameObject.AddComponent<CharacterAnimatorBridge>();
            }

            _animatorBridge.Initialize(
                health: _health,
                weaponController: _weaponController,
                playerMovement: _movement);

            ConfigureFirstPersonBodyRenderers();
            BindInputActions();

            _isInitialized = true;
        }

        private void ConfigureFirstPersonBodyRenderers()
        {
            if (_firstPersonHiddenRenderers == null)
            {
                return;
            }

            for (int i = 0; i < _firstPersonHiddenRenderers.Length; i++)
            {
                Renderer r = _firstPersonHiddenRenderers[i];
                if (r != null)
                {
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                }
            }
        }

        private void BindInputActions()
        {
            DisposeCustomActions();

            if (_inputActionsAsset != null)
            {
                if (Application.isPlaying)
                {
                    GameSettingsService.Shared.ApplyBindingOverridesTo(_inputActionsAsset);
                }

                _playerActionMap = _inputActionsAsset.FindActionMap("Player", throwIfNotFound: false);
                _ownsRuntimeActionMap = false;
            }

            if (_playerActionMap == null)
            {
                _playerActionMap = CreateFallbackPlayerActionMap();
                _ownsRuntimeActionMap = true;
            }

            _moveAction = _playerActionMap.FindAction("Move", throwIfNotFound: false);
            _lookAction = _playerActionMap.FindAction("Look", throwIfNotFound: false);
            _attackAction = _playerActionMap.FindAction("Attack", throwIfNotFound: false);
            _parryAction = _playerActionMap.FindAction("Parry", throwIfNotFound: false);
            _dashAction = _playerActionMap.FindAction("Dash", throwIfNotFound: false);
            _sprintAction = _playerActionMap.FindAction("Sprint", throwIfNotFound: false);
            _jumpAction = _playerActionMap.FindAction("Jump", throwIfNotFound: false);
            _interactAction = _playerActionMap.FindAction("Interact", throwIfNotFound: false);
            _pauseAction = _playerActionMap.FindAction("Pause", throwIfNotFound: false);

            // If the assigned InputActionAsset didn't define "Parry", "Dash", "Interact", or "Pause" yet, create dedicated fallback actions
            if (_parryAction == null)
            {
                _parryAction = new InputAction("Parry", InputActionType.Button);
                _parryAction.AddBinding("<Mouse>/rightButton");
                _parryAction.AddBinding("<Keyboard>/f");
                _parryAction.AddBinding("<Gamepad>/leftShoulder");
                _ownsDedicatedParryAction = true;
            }

            if (_dashAction == null)
            {
                _dashAction = new InputAction("Dash", InputActionType.Button);
                _dashAction.AddBinding("<Keyboard>/q");
                _dashAction.AddBinding("<Keyboard>/leftAlt");
                _dashAction.AddBinding("<Gamepad>/buttonEast");
                _ownsDedicatedDashAction = true;
            }

            if (_interactAction == null)
            {
                _interactAction = new InputAction("Interact", InputActionType.Button);
                _interactAction.AddBinding("<Keyboard>/e");
                _interactAction.AddBinding("<Gamepad>/buttonNorth");
                _ownsDedicatedInteractAction = true;
            }

            if (_pauseAction == null)
            {
                _pauseAction = new InputAction("Pause", InputActionType.Button);
                _pauseAction.AddBinding("<Keyboard>/escape");
                _pauseAction.AddBinding("<Gamepad>/start");
                _ownsDedicatedPauseAction = true;
            }

            if (isActiveAndEnabled)
            {
                EnableInputActions();
            }
        }

        private static InputActionMap CreateFallbackPlayerActionMap()
        {
            var map = new InputActionMap("Player");

            InputAction move = map.AddAction("Move", InputActionType.Value);
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            move.AddBinding("<Gamepad>/leftStick");

            InputAction look = map.AddAction("Look", InputActionType.Value);
            look.AddBinding("<Pointer>/delta");
            look.AddBinding("<Gamepad>/rightStick");

            InputAction attack = map.AddAction("Attack", InputActionType.Button);
            attack.AddBinding("<Mouse>/leftButton");
            attack.AddBinding("<Gamepad>/buttonWest");

            InputAction parry = map.AddAction("Parry", InputActionType.Button);
            parry.AddBinding("<Mouse>/rightButton");
            parry.AddBinding("<Keyboard>/f");
            parry.AddBinding("<Gamepad>/leftShoulder");

            InputAction dash = map.AddAction("Dash", InputActionType.Button);
            dash.AddBinding("<Keyboard>/leftAlt");
            dash.AddBinding("<Keyboard>/q");
            dash.AddBinding("<Gamepad>/buttonEast");

            InputAction sprint = map.AddAction("Sprint", InputActionType.Button);
            sprint.AddBinding("<Keyboard>/leftShift");
            sprint.AddBinding("<Gamepad>/leftStickPress");

            InputAction jump = map.AddAction("Jump", InputActionType.Button);
            jump.AddBinding("<Keyboard>/space");
            jump.AddBinding("<Gamepad>/buttonSouth");

            return map;
        }

        private void EnableInputActions()
        {
            _playerActionMap?.Enable();
            if (_ownsDedicatedParryAction) _parryAction?.Enable();
            if (_ownsDedicatedDashAction) _dashAction?.Enable();
            if (_ownsDedicatedInteractAction) _interactAction?.Enable();
            if (_ownsDedicatedPauseAction) _pauseAction?.Enable();
        }

        private void DisableInputActions()
        {
            _playerActionMap?.Disable();
            if (_ownsDedicatedParryAction) _parryAction?.Disable();
            if (_ownsDedicatedDashAction) _dashAction?.Disable();
            if (_ownsDedicatedInteractAction) _interactAction?.Disable();
            if (_ownsDedicatedPauseAction) _pauseAction?.Disable();
        }

        private void DisposeCustomActions()
        {
            if (_ownsDedicatedParryAction && _parryAction != null)
            {
                _parryAction.Dispose();
                _parryAction = null;
                _ownsDedicatedParryAction = false;
            }

            if (_ownsDedicatedDashAction && _dashAction != null)
            {
                _dashAction.Dispose();
                _dashAction = null;
                _ownsDedicatedDashAction = false;
            }

            if (_ownsDedicatedInteractAction && _interactAction != null)
            {
                _interactAction.Dispose();
                _interactAction = null;
                _ownsDedicatedInteractAction = false;
            }

            if (_ownsDedicatedPauseAction && _pauseAction != null)
            {
                _pauseAction.Dispose();
                _pauseAction = null;
                _ownsDedicatedPauseAction = false;
            }

            if (_ownsRuntimeActionMap && _playerActionMap != null)
            {
                _playerActionMap.Dispose();
                _playerActionMap = null;
                _ownsRuntimeActionMap = false;
            }
        }

        private void OnPlayerDied(object killer)
        {
            if (_runStateController != null)
            {
                _runStateController.TrySetState(RunState.GameOver);
            }
        }
    }
}
