using System;
using UnityEngine;

namespace GoldAndGore.Core
{
    /// <summary>
    /// Coordinates high-level run state transitions (Playing, Intermission, Paused, GameOver, Victory)
    /// without owning domain-specific combat, stat, or gambling rules.
    /// </summary>
    public sealed class RunStateController : MonoBehaviour, IRunStateProvider
    {
        [SerializeField]
        private RunState _initialState = RunState.Playing;

        [SerializeField]
        private bool _manageTimeScaleOnPause = true;

        private RunState _currentState;
        private RunState _stateBeforePause = RunState.Playing;
        private bool _isInitialized;

        public RunState CurrentState
        {
            get
            {
                EnsureInitialized();
                return _currentState;
            }
        }

        public bool IsGameplayActive => CurrentState == RunState.Playing;
        public bool IsIntermission => CurrentState == RunState.Intermission;
        public bool IsRunEnded => CurrentState == RunState.GameOver || CurrentState == RunState.Victory;

        public event Action<RunState, RunState> StateChanged;

        private void Awake()
        {
            EnsureInitialized();
        }

        public void Initialize(RunState initialState)
        {
            _initialState = initialState;
            _currentState = initialState;
            _stateBeforePause = initialState == RunState.Paused ? RunState.Playing : initialState;
            _isInitialized = true;
            ApplyTimeScale(_currentState);
        }

        /// <summary>
        /// Attempts to transition to <paramref name="nextState"/>.
        /// Once a run reaches <see cref="RunState.GameOver"/> or <see cref="RunState.Victory"/>,
        /// only an explicit <see cref="ResetRun"/> call can leave that terminal state.
        /// </summary>
        public bool TrySetState(RunState nextState)
        {
            EnsureInitialized();

            if (_currentState == nextState)
            {
                return false;
            }

            if (IsRunEnded)
            {
                return false;
            }

            if (nextState == RunState.Paused)
            {
                _stateBeforePause = _currentState;
            }

            TransitionTo(nextState);
            return true;
        }

        public bool TryPause()
        {
            EnsureInitialized();
            if (_currentState != RunState.Playing && _currentState != RunState.Intermission)
            {
                return false;
            }

            _stateBeforePause = _currentState;
            TransitionTo(RunState.Paused);
            return true;
        }

        public bool TryResume()
        {
            EnsureInitialized();
            if (_currentState != RunState.Paused)
            {
                return false;
            }

            TransitionTo(_stateBeforePause);
            return true;
        }

        public void ResetRun(RunState startState = RunState.Playing)
        {
            EnsureInitialized();
            _stateBeforePause = startState == RunState.Paused ? RunState.Playing : startState;
            TransitionTo(startState);
        }

        private void EnsureInitialized()
        {
            if (_isInitialized)
            {
                return;
            }

            _currentState = _initialState;
            _stateBeforePause = _initialState == RunState.Paused ? RunState.Playing : _initialState;
            _isInitialized = true;
        }

        private void TransitionTo(RunState nextState)
        {
            RunState previous = _currentState;
            _currentState = nextState;
            ApplyTimeScale(_currentState);
            StateChanged?.Invoke(previous, _currentState);
        }

        private void ApplyTimeScale(RunState state)
        {
            if (!_manageTimeScaleOnPause)
            {
                return;
            }

            Time.timeScale = state == RunState.Paused ? 0f : 1f;
        }

        private void OnDestroy()
        {
            if (_manageTimeScaleOnPause && Time.timeScale == 0f)
            {
                Time.timeScale = 1f;
            }
        }
    }
}
