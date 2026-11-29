using System;
using GoldAndGore.Core;
using GoldAndGore.Economy;
using GoldAndGore.Player;
using GoldAndGore.Stats;
using UnityEngine;

namespace GoldAndGore.Gambling
{
    /// <summary>
    /// MonoBehaviour adapter exposing <see cref="RouletteGamblingService"/> and the player's <see cref="GoldWallet"/>
    /// to scene wiring and the intermission gambling menu UI.
    /// </summary>
    public sealed class RouletteGamblingController : MonoBehaviour
    {
        [SerializeField]
        private GamblingConfig _gamblingConfig;

        [SerializeField]
        private int _startingGold;

        [SerializeField]
        private PlayerActor _playerActor;

        [SerializeField]
        private RunStateController _runStateController;

        private GoldWallet _wallet;
        private RouletteGamblingService _gamblingService;
        private bool _isInitialized;

        public IGoldWallet Wallet => _wallet;
        public RouletteGamblingService GamblingService => _gamblingService;
        public int CurrentGold => _wallet != null ? _wallet.CurrentGold : 0;
        public int NextGambleCost => _gamblingService != null ? _gamblingService.NextGambleCost : 0;
        public bool IsResolving => _gamblingService != null && _gamblingService.IsResolving;

        public event Action<GambleResult> GambleResolved;
        public event Action<GambleResult> GamblePresentationCompleted;

        private void Awake()
        {
            if (!_isInitialized && _playerActor != null && _playerActor.Stats != null)
            {
                Initialize(_playerActor.Stats, _runStateController, null, _startingGold);
            }
        }

        private void OnDestroy()
        {
            UnsubscribeServiceEvents();
        }

        public void Initialize(
            IStatProvider playerStats,
            IRunStateProvider runStateProvider = null,
            IRandomSource randomSource = null,
            int startingGold = 0,
            GamblingConfig configOverride = null,
            Func<int> waveNumberProvider = null)
        {
            UnsubscribeServiceEvents();

            if (configOverride != null)
            {
                _gamblingConfig = configOverride;
            }
            else if (_gamblingConfig == null)
            {
                _gamblingConfig = GamblingConfig.CreateRuntimeDefault();
            }

            _wallet = new GoldWallet(startingGold);
            _gamblingService = new RouletteGamblingService(
                config: _gamblingConfig,
                wallet: _wallet,
                playerStats: playerStats ?? new RuntimeStatBlock(),
                random: randomSource,
                runStateProvider: runStateProvider ?? _runStateController,
                waveNumberProvider: waveNumberProvider);

            _gamblingService.GambleResolved += OnServiceGambleResolved;
            _gamblingService.GamblePresentationCompleted += OnServicePresentationCompleted;
            _isInitialized = true;
        }

        public GambleResult TryGambleRed(bool waitForPresentation = false) =>
            TryGamble(RouletteColour.Red, waitForPresentation);

        public GambleResult TryGambleBlack(bool waitForPresentation = false) =>
            TryGamble(RouletteColour.Black, waitForPresentation);

        public GambleResult TryGambleGreen(bool waitForPresentation = false) =>
            TryGamble(RouletteColour.Green, waitForPresentation);

        public GambleResult TryGamble(RouletteColour colour, bool waitForPresentation = false)
        {
            if (!_isInitialized)
            {
                IStatProvider stats = _playerActor != null ? _playerActor.Stats : new RuntimeStatBlock();
                Initialize(stats, _runStateController, null, _startingGold);
            }

            return _gamblingService.TryGamble(colour, waitForPresentation);
        }

        public void CompleteWheelPresentation()
        {
            _gamblingService?.CompleteCurrentResolution();
        }

        private void OnServiceGambleResolved(GambleResult result)
        {
            GambleResolved?.Invoke(result);
        }

        private void OnServicePresentationCompleted(GambleResult result)
        {
            GamblePresentationCompleted?.Invoke(result);
        }

        private void UnsubscribeServiceEvents()
        {
            if (_gamblingService != null)
            {
                _gamblingService.GambleResolved -= OnServiceGambleResolved;
                _gamblingService.GamblePresentationCompleted -= OnServicePresentationCompleted;
            }
        }
    }
}
