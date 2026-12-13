using GoldAndGore.Allies;
using GoldAndGore.Core;
using GoldAndGore.Gambling;
using GoldAndGore.Presentation;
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

        [SerializeField]
        private Button _engageAllyButton;

        [SerializeField]
        private Text _engageAllyButtonLabel;

        [Header("Wheel Animation Presentation")]
        [Tooltip("Duration of the visual wheel spin animation before revealing the already-determined authoritative outcome.")]
        [SerializeField]
        [Min(0f)]
        private float _wheelSpinDurationSeconds = 1.45f;

        [SerializeField]
        private RectTransform _rouletteWheelDiscTransform;

        [SerializeField]
        private Image _rouletteWheelDiscImage;

        private RouletteGamblingController _gamblingController;
        private WaveManager _waveManager;
        private IRunStateProvider _runStateProvider;
        private AllyManager _allyManager;

        private GambleResult _pendingPresentationResult;
        private EuropeanRoulettePocket _targetPocket;
        private float _currentWheelAngle;
        private float _startWheelAngle;
        private float _targetWheelAngle;
        private int _lastTickedSlotIndex = -1;
        private float _spinTimer;
        private bool _isPlayingSpinAnimation;

        public bool IsMenuVisible => _menuRootPanel != null ? _menuRootPanel.activeSelf : gameObject.activeSelf;
        public bool IsPlayingSpinAnimation => _isPlayingSpinAnimation;
        public string LastOutcomeText => _outcomeSummaryText != null ? _outcomeSummaryText.text : string.Empty;
        public float CurrentWheelRotationZ => _currentWheelAngle;
        public int LastLandedPocketNumber => _targetPocket.PocketNumber;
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
            Button nextWaveButton = null,
            RectTransform rouletteWheelDiscTransform = null,
            Image rouletteWheelDiscImage = null,
            AllyManager allyManager = null,
            Button engageAllyButton = null,
            Text engageAllyButtonLabel = null)
        {
            UnsubscribeEvents();

            _gamblingController = gamblingController;
            _waveManager = waveManager;
            _runStateProvider = runStateProvider;
            _allyManager = allyManager;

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
            if (engageAllyButton != null) _engageAllyButton = engageAllyButton;
            if (engageAllyButtonLabel != null) _engageAllyButtonLabel = engageAllyButtonLabel;
            if (_engageAllyButtonLabel == null && _engageAllyButton != null)
            {
                _engageAllyButtonLabel = _engageAllyButton.GetComponentInChildren<Text>();
            }
            if (rouletteWheelDiscTransform != null) _rouletteWheelDiscTransform = rouletteWheelDiscTransform;
            if (rouletteWheelDiscImage != null) _rouletteWheelDiscImage = rouletteWheelDiscImage;

            if (_rouletteWheelDiscImage != null && _rouletteWheelDiscImage.sprite == null)
            {
                _rouletteWheelDiscImage.sprite = RouletteWheelVisualGenerator.GetOrCreateWheelSprite();
            }

            if (_rouletteWheelDiscTransform == null && _rouletteWheelDiscImage != null)
            {
                _rouletteWheelDiscTransform = _rouletteWheelDiscImage.rectTransform;
            }

            if (_betRedButton != null) _betRedButton.onClick.AddListener(OnBetRedClicked);
            if (_betBlackButton != null) _betBlackButton.onClick.AddListener(OnBetBlackClicked);
            if (_betGreenButton != null) _betGreenButton.onClick.AddListener(OnBetGreenClicked);
            if (_nextWaveButton != null) _nextWaveButton.onClick.AddListener(OnNextWaveClicked);
            if (_engageAllyButton != null) _engageAllyButton.onClick.AddListener(OnEngageAllyClicked);

            if (_runStateProvider != null)
            {
                _runStateProvider.StateChanged += OnRunStateChanged;
            }

            if (_gamblingController != null && _gamblingController.Wallet != null)
            {
                _gamblingController.Wallet.GoldChanged += OnGoldChanged;
            }

            if (_allyManager != null)
            {
                _allyManager.RecruitAvailabilityChanged += OnAllyAvailabilityChanged;
                _allyManager.AlliesChanged += RefreshMenuState;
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

            // Select an authentic European Roulette pocket matching the already-determined authoritative RolledColour
            int pocketSelectorSeed = (result.GambleNumber * 31) + Mathf.RoundToInt(result.BaseRolledStatAmount * 100f) + (int)result.AffectedStat;
            _targetPocket = RouletteWheelVisualGenerator.SelectTargetPocketAndRotation(
                result.RolledColour,
                pocketSelectorSeed,
                _currentWheelAngle,
                minFullRotations: 3,
                out _targetWheelAngle);
            _startWheelAngle = _currentWheelAngle;
            _lastTickedSlotIndex = -1;

            if (useTimedSpin)
            {
                _pendingPresentationResult = result;
                _spinTimer = 0f;
                _isPlayingSpinAnimation = true;
                if (_outcomeSummaryText != null)
                {
                    _outcomeSummaryText.text = $"Spinning the 37-pocket European wheel... (Bet {chosenColour.ToString().ToUpperInvariant()})";
                }

                RefreshButtonInteractability();
            }
            else
            {
                _currentWheelAngle = _targetWheelAngle;
                if (_rouletteWheelDiscTransform != null)
                {
                    _rouletteWheelDiscTransform.localEulerAngles = new Vector3(0f, 0f, _currentWheelAngle);
                }

                PlayWheelOutcomeAudio(result);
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

            // Smooth cubic deceleration onto the authoritative winning pocket
            float easeOut = 1f - Mathf.Pow(1f - t, 3.2f);
            _currentWheelAngle = Mathf.Lerp(_startWheelAngle, _targetWheelAngle, easeOut);
            if (_rouletteWheelDiscTransform != null)
            {
                _rouletteWheelDiscTransform.localEulerAngles = new Vector3(0f, 0f, _currentWheelAngle);
            }

            EuropeanRoulettePocket pocketUnderPointer = RouletteWheelVisualGenerator.GetPocketUnderTopPointer(_currentWheelAngle);
            if (pocketUnderPointer.WheelSlotIndex != _lastTickedSlotIndex)
            {
                _lastTickedSlotIndex = pocketUnderPointer.WheelSlotIndex;
                GameAudioPresenter.Instance?.PlayRouletteTick(Mathf.Lerp(1.22f, 0.85f, t));
            }

            ApplyWheelVisualPocket(pocketUnderPointer, isSpinning: t < 1f);

            if (_spinTimer >= duration)
            {
                _currentWheelAngle = _targetWheelAngle;
                if (_rouletteWheelDiscTransform != null)
                {
                    _rouletteWheelDiscTransform.localEulerAngles = new Vector3(0f, 0f, _currentWheelAngle);
                }

                _isPlayingSpinAnimation = false;
                PlayWheelOutcomeAudio(_pendingPresentationResult);
                _gamblingController?.CompleteWheelPresentation();
                DisplayAuthoritativeResult(_pendingPresentationResult);
                RefreshMenuState();
            }
        }

        private static void PlayWheelOutcomeAudio(GambleResult result)
        {
            if (result.IsWin || result.IsConsolationGain)
            {
                bool isGreenJackpot = result.IsWin && result.ChosenColour == RouletteColour.Green;
                GameAudioPresenter.Instance?.PlayRouletteWin(isGreenJackpot);
            }
            else
            {
                GameAudioPresenter.Instance?.PlayRouletteLoss();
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

        public void OnEngageAllyClicked()
        {
            if (_isPlayingSpinAnimation || _allyManager == null)
            {
                return;
            }

            if (_allyManager.TryEngageNewAlly(out AllyActor recruited) && recruited != null)
            {
                GameAudioPresenter.Instance?.PlayRouletteWin(true);
                if (_outcomeSummaryText != null)
                {
                    string weaponLabel = recruited.SyncedWeapon != null
                        ? $"Lv.{recruited.SyncedWeapon.Level} {recruited.SyncedWeapon.DisplayName}"
                        : "Synced Blade";
                    _outcomeSummaryText.text =
                        $"<color=#7AD45C><b>⚔ ALLY ENGAGED: {recruited.DisplayName.ToUpperInvariant()}! ⚔</b></color>\n" +
                        $"Mirrors your stats &amp; wields <b>{weaponLabel}</b> — follows and protects you in battle!";
                }
            }
            else if (_outcomeSummaryText != null)
            {
                int currentWave = _waveManager != null ? _waveManager.CurrentWaveNumber : 1;
                int nextBossWave = _allyManager.GetNextBossWaveNumber(currentWave);
                _outcomeSummaryText.text = $"Clear Boss Wave {nextBossWave} to engage a new sworn ally!";
            }

            RefreshMenuState();
        }

        public void RefreshMenuState()
        {
            if (_headerText != null && _waveManager != null)
            {
                int clearedWave = Mathf.Max(1, _waveManager.CurrentWaveNumber);
                _headerText.text = $"✦ WAVE {clearedWave} CLEARED — THE GILDED WHEEL ✦";
            }

            if (_goldAndCostText != null && _gamblingController != null)
            {
                _goldAndCostText.text = $"<color=#F2CB5E><b>PURSE: {_gamblingController.CurrentGold} GOLD</b></color>   ✦   <color=#EFE3C8>WAGER COST: {_gamblingController.NextGambleCost} GOLD</color>";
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

            if (_engageAllyButton != null)
            {
                bool canRecruit = !locked && _allyManager != null && _allyManager.CanRecruitAllyNow;
                _engageAllyButton.interactable = canRecruit;

                if (_engageAllyButtonLabel != null && _allyManager != null)
                {
                    if (_allyManager.AvailableRecruitTokens > 0 && _allyManager.ActiveAllyCount < _allyManager.MaxAllies)
                    {
                        _engageAllyButtonLabel.text = $"⚔ ENGAGE ALLY ({_allyManager.AvailableRecruitTokens})";
                    }
                    else if (_allyManager.ActiveAllyCount >= _allyManager.MaxAllies)
                    {
                        _engageAllyButtonLabel.text = $"ALLIES FULL ({_allyManager.ActiveAllyCount})";
                    }
                    else
                    {
                        int currentWave = _waveManager != null ? _waveManager.CurrentWaveNumber : 0;
                        int nextBoss = _allyManager.GetNextBossWaveNumber(currentWave);
                        _engageAllyButtonLabel.text = $"ALLIES: {_allyManager.ActiveAllyCount}\n(BOSS W{nextBoss})";
                    }
                }
            }
        }

        private void DisplayAuthoritativeResult(GambleResult result)
        {
            ApplyWheelVisualPocket(_targetPocket, isSpinning: false);

            if (_outcomeSummaryText == null)
            {
                return;
            }

            string outcomeLabel;
            if (result.IsWin)
            {
                outcomeLabel = result.ChosenColour == RouletteColour.Green
                    ? $"<color=#F5D566><b>✦ GREEN ZERO JACKPOT! ({result.ColourMultiplier * 100f:F0}% STAT BLESSING!) ✦</b></color>"
                    : "<color=#7AD45C><b>✦ FORTUNE FAVORS YOU! (+100% STAT BLESSING!) ✦</b></color>";
            }
            else if (result.IsConsolationGain)
            {
                outcomeLabel = "<color=#E8BE54><b>WHEEL MISSED — GILDED CONSOLATION (+25% STAT!)</b></color>";
            }
            else
            {
                outcomeLabel = "<color=#D63832><b>☠ BLOOD TAX COLLECTED! (10% CURSE — STAT LOST!) ☠</b></color>";
            }

            string sign = result.FinalStatDelta >= 0f ? "+" : string.Empty;
            string formattedDelta = FormatStatValue(result.AffectedStat, result.FinalStatDelta, includeSign: true);
            string formattedBefore = FormatStatValue(result.AffectedStat, result.StatValueBefore, includeSign: false);
            string formattedAfter = FormatStatValue(result.AffectedStat, result.StatValueAfter, includeSign: false);

            _outcomeSummaryText.text =
                $"{outcomeLabel}\nRolled <b>#{_targetPocket.PocketNumber} {result.RolledColour.ToString().ToUpperInvariant()}</b> " +
                $"(Bet {result.ChosenColour}) — " +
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

        private void ApplyWheelVisualPocket(EuropeanRoulettePocket pocket, bool isSpinning)
        {
            RouletteColour colour = pocket.Colour;
            if (_wheelPocketDisplayText != null)
            {
                _wheelPocketDisplayText.text = isSpinning
                    ? $"WHEEL: [ #{pocket.PocketNumber} {colour.ToString().ToUpperInvariant()} ... ]"
                    : $"WHEEL LANDED ON: [ #{pocket.PocketNumber} {colour.ToString().ToUpperInvariant()} ]";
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

            if (stat == StatType.GoldMultiplier)
            {
                return $"{value:F2}x";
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
                    if (_allyManager != null && _allyManager.CanRecruitAllyNow)
                    {
                        _outcomeSummaryText.text =
                            "<color=#7AD45C><b>✦ BOSS SLAIN — NEW SWORN ALLY READY TO ENGAGE! ✦</b></color>\n" +
                            "Click <b>ENGAGE ALLY</b> to recruit a companion matching your stats &amp; weapon, or spin the Wheel!";
                    }
                    else
                    {
                        _outcomeSummaryText.text = "Wager your gold on <b>Red (+100%)</b>, <b>Black (+100%)</b>, or <b>Green Zero (+500%)</b>, visit the Armory, or march into the next wave.";
                    }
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

        private void OnAllyAvailabilityChanged(int availableTokens)
        {
            RefreshMenuState();
        }

        private void UnsubscribeEvents()
        {
            if (_betRedButton != null) _betRedButton.onClick.RemoveListener(OnBetRedClicked);
            if (_betBlackButton != null) _betBlackButton.onClick.RemoveListener(OnBetBlackClicked);
            if (_betGreenButton != null) _betGreenButton.onClick.RemoveListener(OnBetGreenClicked);
            if (_nextWaveButton != null) _nextWaveButton.onClick.RemoveListener(OnNextWaveClicked);
            if (_engageAllyButton != null) _engageAllyButton.onClick.RemoveListener(OnEngageAllyClicked);

            if (_runStateProvider != null)
            {
                _runStateProvider.StateChanged -= OnRunStateChanged;
            }

            if (_gamblingController != null && _gamblingController.Wallet != null)
            {
                _gamblingController.Wallet.GoldChanged -= OnGoldChanged;
            }

            if (_allyManager != null)
            {
                _allyManager.RecruitAvailabilityChanged -= OnAllyAvailabilityChanged;
                _allyManager.AlliesChanged -= RefreshMenuState;
            }
        }
    }
}
