using GoldAndGore.Core;
using GoldAndGore.Gambling;
using GoldAndGore.Stats;
using GoldAndGore.Waves;
using UnityEngine;
using UnityEngine.UI;

namespace GoldAndGore.UI
{
    /// <summary>
    /// Intermission roulette gambling menu UI.
    /// Displays the authoritative <see cref="GambleResult"/> computed by <see cref="RouletteGamblingController"/>
    /// before playing the wheel spin animation, blocks double-clicks while resolving, and starts the next wave.
    /// </summary>
    public sealed class IntermissionGamblingMenuView : MonoBehaviour
    {
        [Header("Panel & Controls")]
        [SerializeField]
        private GameObject _menuRootPanel;

        [SerializeField]
        private Text _headerText;

        [SerializeField]
        private Text _goldAndCostText;

        [SerializeField]
        private Text _wheelPocketDisplayText;

        [SerializeField]
        private Image _wheelPocketBannerImage;

        [SerializeField]
        private Text _outcomeSummaryText;

        [SerializeField]
        private Button _betRedButton;

        [SerializeField]
        private Button _betBlackButton;

        [SerializeField]
        private Button _betGreenButton;

        [SerializeField]
        private Button _nextWaveButton;

        [Header("Wheel Animation Presentation")]
        [Tooltip("Duration of the visual wheel spin animation before revealing the already-determined authoritative outcome.")]
        [SerializeField]
        [Min(0f)]
        private float _wheelSpinDurationSeconds = 1.0f;

        private RouletteGamblingController _gamblingController;
        private WaveManager _waveManager;
        private IRunStateProvider _runStateProvider;

        private GambleResult _pendingPresentationResult;
        private float _spinTimer;
        private bool _isPlayingSpinAnimation;

        public bool IsMenuVisible => _menuRootPanel != null ? _menuRootPanel.activeSelf : gameObject.activeSelf;
        public bool IsPlayingSpinAnimation => _isPlayingSpinAnimation;
        public string LastOutcomeText => _outcomeSummaryText != null ? _outcomeSummaryText.text : string.Empty;
        public float WheelSpinDurationSeconds
        {
            get => _wheelSpinDurationSeconds;
            set => _wheelSpinDurationSeconds = Mathf.Max(0f, value);
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
        }

        private void Update()
        {
            TickSpinPresentation(Time.unscaledDeltaTime);
        }

        public void Bind(
            RouletteGamblingController gamblingController,
            WaveManager waveManager,
            IRunStateProvider runStateProvider,
            GameObject menuRootPanel = null,
            Text headerText = null,
            Text goldAndCostText = null,
            Text wheelPocketDisplayText = null,
            Image wheelPocketBannerImage = null,
            Text outcomeSummaryText = null,
            Button betRedButton = null,
            Button betBlackButton = null,
            Button betGreenButton = null,
            Button nextWaveButton = null)
        {
            UnsubscribeEvents();

            _gamblingController = gamblingController;
            _waveManager = waveManager;
            _runStateProvider = runStateProvider;

            if (menuRootPanel != null) _menuRootPanel = menuRootPanel;
            if (_menuRootPanel == null) _menuRootPanel = gameObject;

            if (headerText != null) _headerText = headerText;
            if (goldAndCostText != null) _goldAndCostText = goldAndCostText;
            if (wheelPocketDisplayText != null) _wheelPocketDisplayText = wheelPocketDisplayText;
            if (wheelPocketBannerImage != null) _wheelPocketBannerImage = wheelPocketBannerImage;
            if (outcomeSummaryText != null) _outcomeSummaryText = outcomeSummaryText;
            if (betRedButton != null) _betRedButton = betRedButton;
            if (betBlackButton != null) _betBlackButton = betBlackButton;
            if (betGreenButton != null) _betGreenButton = betGreenButton;
            if (nextWaveButton != null) _nextWaveButton = nextWaveButton;

            if (_betRedButton != null) _betRedButton.onClick.AddListener(OnBetRedClicked);
            if (_betBlackButton != null) _betBlackButton.onClick.AddListener(OnBetBlackClicked);
            if (_betGreenButton != null) _betGreenButton.onClick.AddListener(OnBetGreenClicked);
            if (_nextWaveButton != null) _nextWaveButton.onClick.AddListener(OnNextWaveClicked);

            if (_runStateProvider != null)
            {
                _runStateProvider.StateChanged += OnRunStateChanged;
            }

            if (_gamblingController != null && _gamblingController.Wallet != null)
            {
                _gamblingController.Wallet.GoldChanged += OnGoldChanged;
            }

            UpdateVisibility(_runStateProvider != null ? _runStateProvider.CurrentState : RunState.Playing);
            RefreshMenuState();
        }

        public void OnBetRedClicked() => SubmitGambleFromUI(RouletteColour.Red);
        public void OnBetBlackClicked() => SubmitGambleFromUI(RouletteColour.Black);
        public void OnBetGreenClicked() => SubmitGambleFromUI(RouletteColour.Green);

        public void SubmitGambleFromUI(RouletteColour chosenColour)
        {
            if (_gamblingController == null || _isPlayingSpinAnimation)
            {
                return;
            }

            bool useTimedSpin = _wheelSpinDurationSeconds > 0f;
            GambleResult result = _gamblingController.TryGamble(chosenColour, waitForPresentation: useTimedSpin);

            if (!result.IsSuccess)
            {
                DisplayFailureMessage(result.FailureReason);
                RefreshMenuState();
                return;
            }

            if (useTimedSpin)
            {
                _pendingPresentationResult = result;
                _spinTimer = 0f;
                _isPlayingSpinAnimation = true;
                if (_outcomeSummaryText != null)
                {
                    _outcomeSummaryText.text = $"Spinning the wheel... (Bet {chosenColour.ToString().ToUpperInvariant()})";
                }

                RefreshButtonInteractability();
            }
            else
            {
                DisplayAuthoritativeResult(result);
                RefreshMenuState();
            }
        }

        public void TickSpinPresentation(float deltaTime)
        {
            if (!_isPlayingSpinAnimation || deltaTime <= 0f)
            {
                return;
            }

            _spinTimer += deltaTime;
            float duration = Mathf.Max(0.01f, _wheelSpinDurationSeconds);
            float t = Mathf.Clamp01(_spinTimer / duration);

            // Cycle preview colours during spin, then settle on the already-determined authoritative RolledColour
            int cycleIndex = Mathf.FloorToInt(t * 14f) % 3;
            RouletteColour previewColour = t >= 0.85f
                ? _pendingPresentationResult.RolledColour
                : (RouletteColour)cycleIndex;

            ApplyWheelVisualColour(previewColour, isSpinning: t < 1f);

            if (_spinTimer >= duration)
            {
                _isPlayingSpinAnimation = false;
                _gamblingController?.CompleteWheelPresentation();
                DisplayAuthoritativeResult(_pendingPresentationResult);
                RefreshMenuState();
            }
        }

        public void OnNextWaveClicked()
        {
            if (_isPlayingSpinAnimation || (_gamblingController != null && _gamblingController.IsResolving))
            {
                return;
            }

            _waveManager?.StartNextWaveFromIntermission();
        }

        public void RefreshMenuState()
        {
            if (_headerText != null && _waveManager != null)
            {
                int clearedWave = Mathf.Max(1, _waveManager.CurrentWaveNumber);
                _headerText.text = $"WAVE {clearedWave} CLEARED — ROULETTE GAMBLE";
            }

            if (_goldAndCostText != null && _gamblingController != null)
            {
                _goldAndCostText.text = $"GOLD: {_gamblingController.CurrentGold}   |   NEXT GAMBLE COST: {_gamblingController.NextGambleCost}";
            }

            RefreshButtonInteractability();
        }

        private void RefreshButtonInteractability()
        {
            bool locked = _isPlayingSpinAnimation || (_gamblingController != null && _gamblingController.IsResolving);
            bool canAfford = _gamblingController != null && _gamblingController.CurrentGold >= _gamblingController.NextGambleCost;
            bool canBet = !locked && canAfford;

            if (_betRedButton != null) _betRedButton.interactable = canBet;
            if (_betBlackButton != null) _betBlackButton.interactable = canBet;
            if (_betGreenButton != null) _betGreenButton.interactable = canBet;
            if (_nextWaveButton != null) _nextWaveButton.interactable = !locked;
        }

        private void DisplayAuthoritativeResult(GambleResult result)
        {
            ApplyWheelVisualColour(result.RolledColour, isSpinning: false);

            if (_outcomeSummaryText == null)
            {
                return;
            }

            string outcomeLabel = result.IsWin ? "<color=#44FF66>WIN!</color>" : "<color=#FF5555>LOSS!</color>";
            string sign = result.FinalStatDelta >= 0f ? "+" : string.Empty;
            string formattedDelta = FormatStatValue(result.AffectedStat, result.FinalStatDelta, includeSign: true);
            string formattedBefore = FormatStatValue(result.AffectedStat, result.StatValueBefore, includeSign: false);
            string formattedAfter = FormatStatValue(result.AffectedStat, result.StatValueAfter, includeSign: false);

            _outcomeSummaryText.text =
                $"{outcomeLabel} Rolled <b>{result.RolledColour.ToString().ToUpperInvariant()}</b> " +
                $"(Bet {result.ChosenColour} x{result.ColourMultiplier:F0}) — " +
                $"<b>{result.AffectedStat}</b> {sign}{formattedDelta} ({formattedBefore} → {formattedAfter})";
        }

        private void DisplayFailureMessage(GambleFailureReason reason)
        {
            if (_outcomeSummaryText == null)
            {
                return;
            }

            switch (reason)
            {
                case GambleFailureReason.InsufficientGold:
                    _outcomeSummaryText.text = "Insufficient Gold for the next roulette gamble!";
                    break;
                case GambleFailureReason.AlreadyResolving:
                    _outcomeSummaryText.text = "Wait for the current roulette spin to finish.";
                    break;
                case GambleFailureReason.NoEligibleStats:
                    _outcomeSummaryText.text = "All player stats have reached their caps!";
                    break;
                default:
                    _outcomeSummaryText.text = $"Cannot gamble right now ({reason}).";
                    break;
            }
        }

        private void ApplyWheelVisualColour(RouletteColour colour, bool isSpinning)
        {
            if (_wheelPocketDisplayText != null)
            {
                _wheelPocketDisplayText.text = isSpinning
                    ? $"WHEEL: [ {colour.ToString().ToUpperInvariant()} ... ]"
                    : $"WHEEL LANDED ON: [ {colour.ToString().ToUpperInvariant()} ]";
            }

            if (_wheelPocketBannerImage != null)
            {
                switch (colour)
                {
                    case RouletteColour.Red:
                        _wheelPocketBannerImage.color = new Color(0.75f, 0.14f, 0.14f, 0.95f);
                        break;
                    case RouletteColour.Black:
                        _wheelPocketBannerImage.color = new Color(0.14f, 0.14f, 0.16f, 0.95f);
                        break;
                    case RouletteColour.Green:
                        _wheelPocketBannerImage.color = new Color(0.12f, 0.65f, 0.24f, 0.95f);
                        break;
                }
            }
        }

        private static string FormatStatValue(StatType stat, float value, bool includeSign)
        {
            bool isFractionPercent =
                stat == StatType.ArmorPenetration ||
                stat == StatType.CriticalChance ||
                stat == StatType.LifeSteal ||
                stat == StatType.CriticalDamage;

            if (isFractionPercent)
            {
                return $"{value * 100f:F1}%";
            }

            return $"{value:F2}";
        }

        private void OnRunStateChanged(RunState previous, RunState current)
        {
            UpdateVisibility(current);
            if (current == RunState.Intermission)
            {
                if (_outcomeSummaryText != null)
                {
                    _outcomeSummaryText.text = "Choose Red (x2), Black (x2), or Green (x37) to gamble your gold, or start the next wave.";
                }

                RefreshMenuState();
            }
        }

        private void OnGoldChanged(int previous, int current, int delta)
        {
            RefreshMenuState();
        }

        private void UpdateVisibility(RunState state)
        {
            if (_menuRootPanel != null)
            {
                _menuRootPanel.SetActive(state == RunState.Intermission);
            }
        }

        private void UnsubscribeEvents()
        {
            if (_betRedButton != null) _betRedButton.onClick.RemoveListener(OnBetRedClicked);
            if (_betBlackButton != null) _betBlackButton.onClick.RemoveListener(OnBetBlackClicked);
            if (_betGreenButton != null) _betGreenButton.onClick.RemoveListener(OnBetGreenClicked);
            if (_nextWaveButton != null) _nextWaveButton.onClick.RemoveListener(OnNextWaveClicked);

            if (_runStateProvider != null)
            {
                _runStateProvider.StateChanged -= OnRunStateChanged;
            }

            if (_gamblingController != null && _gamblingController.Wallet != null)
            {
                _gamblingController.Wallet.GoldChanged -= OnGoldChanged;
            }
        }
    }
}
