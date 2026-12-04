using System.Collections.Generic;
using GoldAndGore.Gambling;
using UnityEngine;

namespace GoldAndGore.UI
{
    /// <summary>
    /// Represents a single pocket on the 37-pocket European Roulette wheel.
    /// </summary>
    public readonly struct EuropeanRoulettePocket
    {
        public readonly int WheelSlotIndex;
        public readonly int PocketNumber;
        public readonly RouletteColour Colour;
        public readonly float CenterAngleDegrees;

        public EuropeanRoulettePocket(int wheelSlotIndex, int pocketNumber, RouletteColour colour, float centerAngleDegrees)
        {
            WheelSlotIndex = wheelSlotIndex;
            PocketNumber = pocketNumber;
            Colour = colour;
            CenterAngleDegrees = centerAngleDegrees;
        }
    }

    /// <summary>
    /// Generates a procedural 37-pocket European Roulette wheel Sprite (1 Green, 18 Red, 18 Black
    /// in authentic European clockwise sequence) and calculates deterministic target rotation angles
    /// so the UI wheel spin animation always lands smoothly on the authoritative <see cref="GambleResult.RolledColour"/>.
    /// </summary>
    public static class RouletteWheelVisualGenerator
    {
        public const int TotalPocketCount = 37;
        public const float DegreesPerPocket = 360f / TotalPocketCount;

        // Authentic 37-number clockwise sequence of a European single-zero roulette wheel
        private static readonly int[] EuropeanWheelPocketNumbers =
        {
            0, 32, 15, 19, 4, 21, 2, 25, 17, 34, 6, 27, 13, 36, 11, 30, 8, 23, 10,
            5, 24, 16, 33, 1, 20, 14, 31, 9, 22, 18, 29, 7, 28, 12, 35, 3, 26
        };

        private static readonly EuropeanRoulettePocket[] Pockets = BuildPocketTable();
        private static Sprite _cachedWheelSprite;

        public static IReadOnlyList<EuropeanRoulettePocket> AllPockets => Pockets;

        public static EuropeanRoulettePocket GetPocketAtSlot(int slotIndex)
        {
            int wrapped = ((slotIndex % TotalPocketCount) + TotalPocketCount) % TotalPocketCount;
            return Pockets[wrapped];
        }

        /// <summary>
        /// Given the current wheel Z rotation in degrees, returns which of the 37 pockets is currently under the 12 o'clock top pointer.
        /// </summary>
        public static EuropeanRoulettePocket GetPocketUnderTopPointer(float currentWheelZRotationDegrees)
        {
            float normalizedAngle = Mathf.Repeat(currentWheelZRotationDegrees, 360f);
            int slotIndex = Mathf.FloorToInt((normalizedAngle + (DegreesPerPocket * 0.5f)) / DegreesPerPocket) % TotalPocketCount;
            return Pockets[slotIndex];
        }

        /// <summary>
        /// Selects a target wheel pocket matching <paramref name="authoritativeColour"/> and computes
        /// the exact cumulative Z rotation angle so that after <paramref name="minFullRotations"/> full spins,
        /// that pocket stops centered under the 12 o'clock top pointer.
        /// </summary>
        public static EuropeanRoulettePocket SelectTargetPocketAndRotation(
            RouletteColour authoritativeColour,
            int seedIndex,
            float currentWheelZRotationDegrees,
            int minFullRotations,
            out float targetWheelZRotationDegrees)
        {
            var matchingSlots = new List<EuropeanRoulettePocket>(18);
            for (int i = 0; i < Pockets.Length; i++)
            {
                if (Pockets[i].Colour == authoritativeColour)
                {
                    matchingSlots.Add(Pockets[i]);
                }
            }

            EuropeanRoulettePocket selected = matchingSlots.Count > 0
                ? matchingSlots[Mathf.Abs(seedIndex) % matchingSlots.Count]
                : Pockets[0];

            // When the wheel's RectTransform localEulerAngles.z == selected.CenterAngleDegrees,
            // that pocket's clockwise offset from 12 o'clock is rotated counterclockwise right back to 12 o'clock!
            float currentMod = Mathf.Repeat(currentWheelZRotationDegrees, 360f);
            float deltaToTarget = Mathf.Repeat(selected.CenterAngleDegrees - currentMod, 360f);
            float extraSpins = Mathf.Max(2, minFullRotations) * 360f;

            targetWheelZRotationDegrees = currentWheelZRotationDegrees + extraSpins + deltaToTarget;
            return selected;
        }

        public static Sprite GetOrCreateWheelSprite()
        {
            if (_cachedWheelSprite != null)
            {
                return _cachedWheelSprite;
            }

            const int size = 384;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "EuropeanRouletteWheel_37Pockets",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[size * size];
            float center = (size - 1) * 0.5f;
            float maxRadius = center - 2f;

            Color32 transparent = new Color32(0, 0, 0, 0);
            Color32 woodRim = new Color32(82, 36, 16, 255);
            Color32 goldTrim = new Color32(236, 192, 72, 255);
            Color32 goldSheen = new Color32(255, 232, 138, 255);
            Color32 pocketGreen = new Color32(28, 136, 52, 255);
            Color32 pocketRed = new Color32(178, 26, 24, 255);
            Color32 pocketBlack = new Color32(26, 22, 24, 255);
            Color32 innerFelt = new Color32(58, 16, 18, 255);
            Color32 centerBrass = new Color32(224, 174, 56, 255);

            for (int y = 0; y < size; y++)
            {
                float dy = y - center;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dist = Mathf.Sqrt((dx * dx) + (dy * dy));
                    float normR = dist / maxRadius;

                    if (normR > 1.0f)
                    {
                        pixels[(y * size) + x] = transparent;
                        continue;
                    }

                    // Warm top-left golden metallic sheen across gold bezel & brass hub
                    float sheenFactor = Mathf.Clamp01(((dy - dx * 0.45f) / maxRadius + 0.5f) * 0.65f);
                    Color32 litGold = new Color32(
                        (byte)Mathf.Lerp(goldTrim.r, goldSheen.r, sheenFactor),
                        (byte)Mathf.Lerp(goldTrim.g, goldSheen.g, sheenFactor),
                        (byte)Mathf.Lerp(goldTrim.b, goldSheen.b, sheenFactor),
                        255);

                    // Outer mahogany rim & shiny gold bezel
                    if (normR > 0.945f)
                    {
                        pixels[(y * size) + x] = litGold;
                        continue;
                    }

                    if (normR > 0.875f)
                    {
                        pixels[(y * size) + x] = woodRim;
                        continue;
                    }

                    if (normR > 0.850f)
                    {
                        pixels[(y * size) + x] = litGold;
                        continue;
                    }

                    // 37 Pocket Ring (0.50 .. 0.850)
                    if (normR >= 0.50f)
                    {
                        // Clockwise angle from 12 o'clock (+Y): atan2(dx, dy)
                        float clockwiseDeg = Mathf.Repeat(Mathf.Atan2(dx, dy) * Mathf.Rad2Deg, 360f);
                        float shifted = Mathf.Repeat(clockwiseDeg + (DegreesPerPocket * 0.5f), 360f);
                        int slotIdx = Mathf.FloorToInt(shifted / DegreesPerPocket) % TotalPocketCount;
                        float withinPocketFrac = (shifted % DegreesPerPocket) / DegreesPerPocket;

                        // Gold fret lines between consecutive pockets and inner ring border
                        if (withinPocketFrac < 0.05f || withinPocketFrac > 0.95f || normR < 0.53f || (normR > 0.66f && normR < 0.678f))
                        {
                            pixels[(y * size) + x] = litGold;
                            continue;
                        }

                        RouletteColour col = Pockets[slotIdx].Colour;
                        switch (col)
                        {
                            case RouletteColour.Green:
                                pixels[(y * size) + x] = pocketGreen;
                                break;
                            case RouletteColour.Red:
                                pixels[(y * size) + x] = pocketRed;
                                break;
                            default:
                                pixels[(y * size) + x] = pocketBlack;
                                break;
                        }
                        continue;
                    }

                    // Inner ornate brass turret hub & 4 spokes (0.0 .. 0.50)
                    if (normR < 0.15f)
                    {
                        pixels[(y * size) + x] = litGold;
                        continue;
                    }

                    if (Mathf.Abs(dx) < 4.5f || Mathf.Abs(dy) < 4.5f)
                    {
                        pixels[(y * size) + x] = centerBrass;
                        continue;
                    }

                    pixels[(y * size) + x] = innerFelt;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            _cachedWheelSprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f);

            return _cachedWheelSprite;
        }

        private static EuropeanRoulettePocket[] BuildPocketTable()
        {
            var table = new EuropeanRoulettePocket[TotalPocketCount];
            for (int i = 0; i < TotalPocketCount; i++)
            {
                int number = EuropeanWheelPocketNumbers[i];
                RouletteColour colour;
                if (number == 0)
                {
                    colour = RouletteColour.Green;
                }
                else
                {
                    // In European roulette wheel sequence, odd slot indices (1, 3, 5..35) are Red and even slot indices (2, 4, 6..36) are Black
                    colour = (i % 2 == 1) ? RouletteColour.Red : RouletteColour.Black;
                }

                float centerAngle = i * DegreesPerPocket;
                table[i] = new EuropeanRoulettePocket(i, number, colour, centerAngle);
            }

            return table;
        }
    }
}
