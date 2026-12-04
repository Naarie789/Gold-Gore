using System.Collections.Generic;
using GoldAndGore.Combat;
using GoldAndGore.Core;
using GoldAndGore.Economy;
using GoldAndGore.Presentation;
using GoldAndGore.Waves;
using UnityEngine;
using UnityEngine.UI;

namespace GoldAndGore.UI
{
    /// <summary>
    /// Intermission-only Armory panel allowing the player to inspect owned leveled weapons,
    /// switch equipped weapons between waves, and sell unwanted weapons for gold based on rarity and wave.
    /// </summary>
    public sealed class IntermissionArmoryView : MonoBehaviour
    {
        [SerializeField]
        private GameObject _armoryRootPanel;

        [SerializeField]
        private Text _headerText;

        [SerializeField]
        private Text _equippedSummaryText;

        [SerializeField]
        private Transform _weaponListContainer;

        [SerializeField]
        private Button _closeButton;

        private readonly List<GameObject> _spawnedEntries = new List<GameObject>(32);

        private PlayerWeaponInventory _inventory;
        private IRunStateProvider _runStateProvider;
        private IGoldWallet _wallet;
        private WaveManager _waveManager;
        private Font _font;

        public bool IsArmoryOpen => _armoryRootPanel != null && _armoryRootPanel.activeSelf;

        private void OnDestroy()
        {
            UnsubscribeEvents();
        }

        public void Bind(
            PlayerWeaponInventory inventory,
            IRunStateProvider runStateProvider,
            IGoldWallet wallet,
            WaveManager waveManager,
            GameObject armoryRootPanel,
            Text headerText,
            Text equippedSummaryText,
            Transform weaponListContainer,
            Button closeButton,
            Font font = null)
        {
            UnsubscribeEvents();

            _inventory = inventory;
            _runStateProvider = runStateProvider;
            _wallet = wallet;
            _waveManager = waveManager;
            _armoryRootPanel = armoryRootPanel;
            _headerText = headerText;
            _equippedSummaryText = equippedSummaryText;
            _weaponListContainer = weaponListContainer;
            _closeButton = closeButton;
            _font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            if (_closeButton != null)
            {
                _closeButton.onClick.AddListener(CloseArmory);
            }

            if (_inventory != null)
            {
                _inventory.WeaponUnlocked += OnInventoryChanged;
                _inventory.WeaponEquipped += OnInventoryChanged;
                _inventory.WeaponSold += OnWeaponSold;
            }

            if (_runStateProvider != null)
            {
                _runStateProvider.StateChanged += OnRunStateChanged;
            }

            CloseArmory();
            RefreshArmoryList();
        }

        public void OpenArmory()
        {
            if (_runStateProvider != null && _runStateProvider.CurrentState != RunState.Intermission)
            {
                return;
            }

            RefreshArmoryList();
            if (_armoryRootPanel != null)
            {
                _armoryRootPanel.SetActive(true);
            }
        }

        public void CloseArmory()
        {
            if (_armoryRootPanel != null)
            {
                _armoryRootPanel.SetActive(false);
            }
        }

        public void ToggleArmory()
        {
            if (IsArmoryOpen)
            {
                CloseArmory();
            }
            else
            {
                OpenArmory();
            }
        }

        public void RefreshArmoryList()
        {
            if (_inventory == null)
            {
                return;
            }

            int currentWave = Mathf.Max(1, _waveManager != null ? _waveManager.CurrentWaveNumber : 1);
            int currentGold = _wallet != null ? _wallet.CurrentGold : 0;

            if (_headerText != null)
            {
                _headerText.text = $"ARMORY — OWNED WEAPONS ({_inventory.OwnedCount})   |   GOLD: {currentGold}";
            }

            WeaponInstance current = _inventory.EquippedWeapon;
            if (_equippedSummaryText != null)
            {
                _equippedSummaryText.text = current != null
                    ? $"EQUIPPED: <color={GetRarityHex(current.Rarity)}><b>Lv.{current.Level} {current.DisplayName.ToUpperInvariant()}</b></color> — {FormatStatsLine(current)}"
                    : "EQUIPPED: None";
            }

            if (_weaponListContainer == null)
            {
                return;
            }

            for (int i = 0; i < _spawnedEntries.Count; i++)
            {
                if (_spawnedEntries[i] != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(_spawnedEntries[i]);
                    }
                    else
                    {
                        DestroyImmediate(_spawnedEntries[i]);
                    }
                }
            }
            _spawnedEntries.Clear();

            IReadOnlyList<WeaponInstance> weapons = _inventory.OwnedWeapons;
            // Show equipped weapon first, then newest/highest-level weapons
            if (current != null)
            {
                CreateWeaponCard(current, isEquipped: true, currentWave: currentWave);
            }

            for (int i = weapons.Count - 1; i >= 0; i--)
            {
                WeaponInstance weapon = weapons[i];
                if (weapon == null || weapon == current)
                {
                    continue;
                }

                CreateWeaponCard(weapon, isEquipped: false, currentWave: currentWave);
            }
        }

        private void CreateWeaponCard(WeaponInstance weapon, bool isEquipped, int currentWave)
        {
            var cardGo = new GameObject($"WeaponCard_{weapon.DisplayName}_Lv{weapon.Level}");
            cardGo.transform.SetParent(_weaponListContainer, worldPositionStays: false);

            var layoutElem = cardGo.AddComponent<LayoutElement>();
            layoutElem.preferredHeight = 76f;
            layoutElem.minHeight = 76f;

            Image bg = cardGo.AddComponent<Image>();
            bg.sprite = isEquipped ? MedievalUiTheme.GetGildedCasinoSprite() : MedievalUiTheme.GetIronFrameSprite();
            bg.type = Image.Type.Sliced;
            bg.color = isEquipped
                ? new Color(1f, 0.96f, 0.84f, 0.98f)
                : new Color(0.92f, 0.88f, 0.82f, 0.95f);

            string rarityHex = GetRarityHex(weapon.Rarity);
            string title = $"<color={rarityHex}><b>[Lv.{weapon.Level} {weapon.Rarity.ToString().ToUpperInvariant()}] {weapon.DisplayName}</b></color>\n" +
                           $"<color=#D6D0C4>{FormatStatsLine(weapon)}</color>";

            var textGo = new GameObject("Info");
            textGo.transform.SetParent(cardGo.transform, worldPositionStays: false);
            RectTransform textRt = textGo.AddComponent<RectTransform>();
            textRt.anchorMin = new Vector2(0.02f, 0.06f);
            textRt.anchorMax = new Vector2(0.64f, 0.94f);
            textRt.offsetMin = Vector2.zero;
            textRt.offsetMax = Vector2.zero;

            Text infoText = textGo.AddComponent<Text>();
            infoText.font = _font;
            infoText.fontSize = 16;
            infoText.alignment = TextAnchor.MiddleLeft;
            infoText.supportRichText = true;
            infoText.text = title;

            // EQUIP button
            CreateCardButton(
                parent: cardGo.transform,
                name: "EquipButton",
                anchorMin: new Vector2(0.65f, 0.16f),
                anchorMax: new Vector2(0.81f, 0.84f),
                bgColor: isEquipped ? new Color(0.24f, 0.52f, 0.24f, 1f) : new Color(0.55f, 0.40f, 0.14f, 1f),
                labelText: isEquipped ? "EQUIPPED" : "EQUIP",
                interactable: !isEquipped,
                onClick: () => OnEquipClicked(weapon));

            // SELL button
            int sellValue = weapon.CalculateSellValue(currentWave);
            bool canSell = !isEquipped && _inventory.OwnedCount > 1 && _wallet != null;
            CreateCardButton(
                parent: cardGo.transform,
                name: "SellButton",
                anchorMin: new Vector2(0.825f, 0.16f),
                anchorMax: new Vector2(0.985f, 0.84f),
                bgColor: canSell ? new Color(0.58f, 0.20f, 0.16f, 1f) : new Color(0.22f, 0.22f, 0.22f, 0.65f),
                labelText: canSell ? $"SELL\n+{sellValue}g" : "IN USE",
                interactable: canSell,
                onClick: () => OnSellClicked(weapon));

            _spawnedEntries.Add(cardGo);
        }

        private void CreateCardButton(
            Transform parent,
            string name,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Color bgColor,
            string labelText,
            bool interactable,
            UnityEngine.Events.UnityAction onClick)
        {
            var btnGo = new GameObject(name);
            btnGo.transform.SetParent(parent, worldPositionStays: false);
            RectTransform btnRt = btnGo.AddComponent<RectTransform>();
            btnRt.anchorMin = anchorMin;
            btnRt.anchorMax = anchorMax;
            btnRt.offsetMin = Vector2.zero;
            btnRt.offsetMax = Vector2.zero;

            Image btnBg = btnGo.AddComponent<Image>();
            btnBg.sprite = MedievalUiTheme.GetBeveledButtonSprite();
            btnBg.type = Image.Type.Sliced;
            btnBg.color = bgColor;

            Button btn = btnGo.AddComponent<Button>();
            btn.targetGraphic = btnBg;
            btn.interactable = interactable;
            btn.onClick.AddListener(onClick);

            var btnLabelGo = new GameObject("Label");
            btnLabelGo.transform.SetParent(btnGo.transform, worldPositionStays: false);
            RectTransform lblRt = btnLabelGo.AddComponent<RectTransform>();
            lblRt.anchorMin = Vector2.zero;
            lblRt.anchorMax = Vector2.one;
            lblRt.offsetMin = Vector2.zero;
            lblRt.offsetMax = Vector2.zero;

            Text btnLabel = btnLabelGo.AddComponent<Text>();
            btnLabel.font = _font;
            btnLabel.fontSize = 15;
            btnLabel.alignment = TextAnchor.MiddleCenter;
            btnLabel.color = Color.white;
            btnLabel.text = labelText;
        }

        private void OnEquipClicked(WeaponInstance weapon)
        {
            if (_inventory != null && _inventory.TryEquipWeapon(weapon))
            {
                GameAudioPresenter.Instance?.PlayParryClash();
                RefreshArmoryList();
            }
        }

        private void OnSellClicked(WeaponInstance weapon)
        {
            if (_inventory == null || _wallet == null)
            {
                return;
            }

            int currentWave = Mathf.Max(1, _waveManager != null ? _waveManager.CurrentWaveNumber : 1);
            if (_inventory.TrySellWeapon(weapon, currentWave, _wallet, out _))
            {
                GameAudioPresenter.Instance?.PlayRouletteWin(isGreenJackpot: false);
                RefreshArmoryList();
            }
        }

        private void OnInventoryChanged(WeaponInstance _)
        {
            RefreshArmoryList();
        }

        private void OnWeaponSold(WeaponInstance _, int __)
        {
            RefreshArmoryList();
        }

        private void OnRunStateChanged(RunState previous, RunState current)
        {
            if (current != RunState.Intermission)
            {
                CloseArmory();
            }
            else
            {
                RefreshArmoryList();
            }
        }

        public static string GetRarityHex(WeaponRarity rarity)
        {
            switch (rarity)
            {
                case WeaponRarity.Common:
                    return "#DCD2BE";
                case WeaponRarity.Uncommon:
                    return "#76C75E";
                case WeaponRarity.Rare:
                    return "#6BA5D8";
                case WeaponRarity.Epic:
                    return "#C47CE0";
                case WeaponRarity.Legendary:
                    return "#F2C44D";
                default:
                    return "#EFE3C8";
            }
        }

        public static Color GetRarityColor(WeaponRarity rarity)
        {
            switch (rarity)
            {
                case WeaponRarity.Uncommon:
                    return new Color(0.46f, 0.78f, 0.37f, 1f);
                case WeaponRarity.Rare:
                    return new Color(0.42f, 0.65f, 0.85f, 1f);
                case WeaponRarity.Epic:
                    return new Color(0.77f, 0.49f, 0.88f, 1f);
                case WeaponRarity.Legendary:
                    return new Color(0.95f, 0.77f, 0.30f, 1f);
                default:
                    return new Color(0.86f, 0.82f, 0.75f, 1f);
            }
        }

        private static string FormatStatsLine(WeaponInstance weapon)
        {
            WeaponDefinition def = weapon.Definition;
            float reach = def.HitboxShape == MeleeHitboxShape.Sphere
                ? def.HitboxLocalOffset.z + def.HitboxSphereRadius
                : def.HitboxLocalOffset.z + (def.HitboxBoxSize.z * 0.5f);

            string multiHit = def.MaxHitsPerTargetPerSwing > 1
                ? $"  |  {def.MaxHitsPerTargetPerSwing}x Hit"
                : string.Empty;

            return $"+{weapon.ScaledBonusBaseDamage:F1} DMG (x{weapon.ScaledDamageMultiplier:F2})  |  " +
                   $"{def.TotalBaseAttackDuration:F2}s Swing  |  " +
                   $"+{weapon.ScaledBonusCriticalChance * 100f:F1}% Crit  |  " +
                   $"{reach:F1}m Reach  |  KB {weapon.ScaledKnockbackForce:F1}{multiHit}";
        }

        private void UnsubscribeEvents()
        {
            if (_closeButton != null)
            {
                _closeButton.onClick.RemoveListener(CloseArmory);
            }

            if (_inventory != null)
            {
                _inventory.WeaponUnlocked -= OnInventoryChanged;
                _inventory.WeaponEquipped -= OnInventoryChanged;
                _inventory.WeaponSold -= OnWeaponSold;
            }

            if (_runStateProvider != null)
            {
                _runStateProvider.StateChanged -= OnRunStateChanged;
            }
        }
    }
}
