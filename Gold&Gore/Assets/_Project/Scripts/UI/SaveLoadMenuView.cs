using System;
using System.Collections.Generic;
using GoldAndGore.Persistence;
using GoldAndGore.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace GoldAndGore.UI
{
    /// <summary>
    /// Stylized medieval Save &amp; Load Ledger managing Auto-Save (Slot 0) and 3 Manual Save Slots (Slots 1..3).
    /// Displays cleared wave, gold purse, weapon count, equipped weapon, and UTC timestamp for every slot.
    /// </summary>
    public sealed class SaveLoadMenuView : MonoBehaviour
    {
        private GameObject _rootPanel;
        private Text _headerText;
        private Text _statusBannerText;
        private Transform _slotsContainer;
        private Button _closeButton;

        private readonly List<GameObject> _spawnedSlotCards = new List<GameObject>(8);
        private SaveLoadService _saveService;
        private Func<int, bool> _onSaveToSlotRequested;
        private Func<int, bool> _onLoadFromSlotRequested;
        private Action _onClosed;
        private bool _allowSaving;

        public bool IsOpen => _rootPanel != null && _rootPanel.activeSelf;
        public bool IsVisible => IsOpen;

        private void OnDestroy()
        {
            if (_closeButton != null)
            {
                _closeButton.onClick.RemoveListener(Close);
            }
        }

        public void BuildAndBind(
            Transform canvasParent,
            SaveLoadService saveService,
            Func<int, bool> onSaveToSlotRequested,
            Func<int, bool> onLoadFromSlotRequested,
            Action onClosed = null)
        {
            _saveService = saveService ?? SaveLoadService.Shared;
            _onSaveToSlotRequested = onSaveToSlotRequested;
            _onLoadFromSlotRequested = onLoadFromSlotRequested;
            _onClosed = onClosed;

            if (_rootPanel == null)
            {
                BuildUiHierarchy(canvasParent);
            }

            RefreshSlots();
        }

        public void Open(bool allowSaving)
        {
            _allowSaving = allowSaving && _onSaveToSlotRequested != null;
            if (_headerText != null)
            {
                _headerText.text = _allowSaving
                    ? "✦  SAVE & LOAD CHRONICLE  ✦"
                    : "✦  LOAD SAVED RUN  ✦";
            }

            if (_statusBannerText != null)
            {
                _statusBannerText.text = _allowSaving
                    ? "Save your current wave checkpoint to Slots 1–3, or load any prior checkpoint."
                    : "Choose any saved checkpoint to resume at the Gilded Roulette intermission.";
            }

            RefreshSlots();
            if (_rootPanel != null)
            {
                _rootPanel.SetActive(true);
            }
        }

        public void Close()
        {
            if (_rootPanel != null)
            {
                _rootPanel.SetActive(false);
            }

            _onClosed?.Invoke();
        }

        public void RefreshSlots()
        {
            if (_slotsContainer == null || _saveService == null)
            {
                return;
            }

            for (int i = 0; i < _spawnedSlotCards.Count; i++)
            {
                if (_spawnedSlotCards[i] != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(_spawnedSlotCards[i]);
                    }
                    else
                    {
                        DestroyImmediate(_spawnedSlotCards[i]);
                    }
                }
            }
            _spawnedSlotCards.Clear();

            List<SaveSlotSummary> summaries = _saveService.GetAllSlotSummaries();
            for (int i = 0; i < summaries.Count; i++)
            {
                CreateSlotCard(summaries[i]);
            }
        }

        private void BuildUiHierarchy(Transform canvasParent)
        {
            _rootPanel = MedievalUiTheme.CreatePlainPanel(
                "SaveLoadBackdrop",
                canvasParent,
                new Color(0.03f, 0.01f, 0.01f, 0.82f),
                Vector2.zero,
                Vector2.one);

            GameObject card = MedievalUiTheme.CreateGildedPanel(
                "SaveLoadLedgerCard",
                _rootPanel.transform,
                new Vector2(0.14f, 0.10f),
                new Vector2(0.86f, 0.90f));

            _headerText = MedievalUiTheme.CreateStyledText(
                "SaveLoadHeader",
                card.transform,
                "✦  SAVE & LOAD CHRONICLE  ✦",
                31,
                TextAnchor.MiddleCenter,
                MedievalUiTheme.BrightCoinGold,
                new Vector2(0.05f, 0.88f),
                new Vector2(0.95f, 0.97f),
                addOutline: true);

            _statusBannerText = MedievalUiTheme.CreateStyledText(
                "SaveLoadStatusText",
                card.transform,
                string.Empty,
                17,
                TextAnchor.MiddleCenter,
                MedievalUiTheme.WarmBone,
                new Vector2(0.06f, 0.80f),
                new Vector2(0.94f, 0.88f));

            var slotsGo = new GameObject("SlotsContainer");
            slotsGo.transform.SetParent(card.transform, worldPositionStays: false);
            RectTransform slotsRt = slotsGo.AddComponent<RectTransform>();
            slotsRt.anchorMin = new Vector2(0.05f, 0.16f);
            slotsRt.anchorMax = new Vector2(0.95f, 0.79f);
            slotsRt.offsetMin = Vector2.zero;
            slotsRt.offsetMax = Vector2.zero;

            VerticalLayoutGroup vlg = slotsGo.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 12f;
            vlg.padding = new RectOffset(6, 6, 6, 6);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = true;
            _slotsContainer = slotsGo.transform;

            _closeButton = MedievalUiTheme.CreateMedievalButton(
                "CloseSaveLoadBtn",
                card.transform,
                "BACK",
                new Color(0.56f, 0.20f, 0.16f, 1f),
                new Vector2(0.34f, 0.045f),
                new Vector2(0.66f, 0.135f),
                20);
            _closeButton.onClick.AddListener(() =>
            {
                GameAudioPresenter.Instance?.PlayUiClick();
                Close();
            });

            _rootPanel.SetActive(false);
        }

        private void CreateSlotCard(SaveSlotSummary summary)
        {
            bool isAutoSlot = summary.SlotIndex == SaveLoadService.AutoSaveSlotIndex;
            GameObject card = isAutoSlot
                ? MedievalUiTheme.CreateGildedPanel($"SaveSlotCard_{summary.SlotIndex}", _slotsContainer, Vector2.zero, Vector2.one)
                : MedievalUiTheme.CreateIronPanel($"SaveSlotCard_{summary.SlotIndex}", _slotsContainer, Vector2.zero, Vector2.one);

            LayoutElement le = card.AddComponent<LayoutElement>();
            le.minHeight = 90f;
            le.preferredHeight = 104f;

            string infoLine;
            if (summary.Exists)
            {
                string waveLabel = summary.ClearedWaveNumber <= 0
                    ? "WAVE 1 (ACTIVE)"
                    : $"WAVE {summary.ClearedWaveNumber} CLEARED";
                infoLine =
                    $"<color=#F2CB5E><b>{summary.SlotLabel}</b></color>   —   <b>{waveLabel}</b>   |   <color=#F2CB5E>{summary.CurrentGold} GOLD</color>\n" +
                    $"<color=#DCD0BC>Weapon: {summary.EquippedWeaponName} ({summary.OwnedWeaponCount} owned)   •   {summary.SavedTimestampUtc}</color>";
            }
            else
            {
                infoLine =
                    $"<color=#E8BE54><b>{summary.SlotLabel}</b></color>\n" +
                    "<color=#9C8E7A><i>— Empty Ledger Slot —</i></color>";
            }

            MedievalUiTheme.CreateStyledText(
                "SlotInfo",
                card.transform,
                infoLine,
                16,
                TextAnchor.MiddleLeft,
                MedievalUiTheme.ParchmentCream,
                new Vector2(0.03f, 0.08f),
                new Vector2(0.56f, 0.92f));

            // SAVE button (Slots 1..3 when saving is allowed)
            if (_allowSaving && !isAutoSlot)
            {
                Button saveBtn = MedievalUiTheme.CreateMedievalButton(
                    "SaveBtn",
                    card.transform,
                    summary.Exists ? "OVERWRITE" : "SAVE",
                    new Color(0.66f, 0.48f, 0.14f, 1f),
                    new Vector2(0.575f, 0.16f),
                    new Vector2(0.715f, 0.84f),
                    15);
                int slotIdx = summary.SlotIndex;
                saveBtn.onClick.AddListener(() => OnSaveSlotClicked(slotIdx));
            }

            // LOAD button
            Button loadBtn = MedievalUiTheme.CreateMedievalButton(
                "LoadBtn",
                card.transform,
                "LOAD",
                summary.Exists ? new Color(0.24f, 0.48f, 0.24f, 1f) : new Color(0.22f, 0.20f, 0.18f, 0.6f),
                new Vector2(0.725f, 0.16f),
                new Vector2(0.855f, 0.84f),
                16);
            loadBtn.interactable = summary.Exists;
            int loadIdx = summary.SlotIndex;
            loadBtn.onClick.AddListener(() => OnLoadSlotClicked(loadIdx));

            // DELETE button
            Button delBtn = MedievalUiTheme.CreateMedievalButton(
                "DeleteBtn",
                card.transform,
                "DELETE",
                summary.Exists ? new Color(0.56f, 0.16f, 0.14f, 1f) : new Color(0.22f, 0.20f, 0.18f, 0.6f),
                new Vector2(0.865f, 0.16f),
                new Vector2(0.975f, 0.84f),
                14);
            delBtn.interactable = summary.Exists;
            int delIdx = summary.SlotIndex;
            delBtn.onClick.AddListener(() => OnDeleteSlotClicked(delIdx));

            _spawnedSlotCards.Add(card);
        }

        private void OnSaveSlotClicked(int slotIndex)
        {
            if (_onSaveToSlotRequested != null && _onSaveToSlotRequested(slotIndex))
            {
                GameAudioPresenter.Instance?.PlaySaveChime();
                if (_statusBannerText != null)
                {
                    _statusBannerText.text = $"<color=#7AD45C><b>Run saved to SLOT {slotIndex}!</b></color>";
                }
                RefreshSlots();
            }
            else if (_statusBannerText != null)
            {
                _statusBannerText.text = "<color=#D63832>Could not write save slot.</color>";
            }
        }

        private void OnLoadSlotClicked(int slotIndex)
        {
            GameAudioPresenter.Instance?.PlayUiClick();
            if (_onLoadFromSlotRequested != null && _onLoadFromSlotRequested(slotIndex))
            {
                Close();
            }
            else if (_statusBannerText != null)
            {
                _statusBannerText.text = "<color=#D63832>Failed to load saved run from that slot.</color>";
            }
        }

        private void OnDeleteSlotClicked(int slotIndex)
        {
            GameAudioPresenter.Instance?.PlayUiClick();
            if (_saveService != null && _saveService.DeleteSlot(slotIndex))
            {
                if (_statusBannerText != null)
                {
                    _statusBannerText.text = $"Deleted save slot {slotIndex}.";
                }
                RefreshSlots();
            }
        }
    }
}
