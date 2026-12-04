using UnityEngine;
using UnityEngine.UI;

namespace GoldAndGore.UI
{
    public enum MedievalPanelStyle
    {
        IronHud = 0,
        GildedCasino = 1,
        GoreBanner = 2,
        GildedButton = 3
    }

    /// <summary>
    /// Procedural low-poly medieval visual theme for Gold &amp; Gore:
    /// - Hand-crafted 9-sliced chamfered hammered-iron frames for combat HUD.
    /// - Torn crimson blood-dripping gore banners for wave and boss announcements.
    /// - Warm antique hammered-gold, dark mahogany, and tavern-felt plaques for gambling and armory UI.
    /// - Radial arterial blood vignette for damage and low-health feedback.
    /// Designed to match low-poly medieval assets (warm parchment, iron, crimson, gold — zero neon/glassmorphism).
    /// </summary>
    public static class MedievalUiTheme
    {
        // Warm medieval low-poly palette (no neon!)
        public static readonly Color ParchmentCream = new Color(0.93f, 0.87f, 0.75f, 1f);
        public static readonly Color WarmBone = new Color(0.86f, 0.79f, 0.67f, 1f);
        public static readonly Color AntiqueGold = new Color(0.89f, 0.69f, 0.24f, 1f);
        public static readonly Color BurnishedGold = AntiqueGold;
        public static readonly Color BrightCoinGold = new Color(0.98f, 0.84f, 0.42f, 1f);
        public static readonly Color PaleGoldHighlight = BrightCoinGold;
        public static readonly Color TarnishedBronze = new Color(0.56f, 0.40f, 0.16f, 1f);
        public static readonly Color ArterialRed = new Color(0.76f, 0.12f, 0.10f, 1f);
        public static readonly Color FreshBloodBright = new Color(0.92f, 0.20f, 0.16f, 1f);
        public static readonly Color DriedBlood = new Color(0.38f, 0.05f, 0.05f, 1f);
        public static readonly Color DarkCharcoalIron = new Color(0.14f, 0.11f, 0.10f, 0.96f);
        public static readonly Color CasinoFeltGreen = new Color(0.11f, 0.25f, 0.15f, 0.98f);
        public static readonly Color MahoganyBrown = new Color(0.22f, 0.11f, 0.07f, 0.98f);
        public static readonly Color TextShadowDark = new Color(0.05f, 0.02f, 0.02f, 0.92f);
        public static readonly Color PositiveParchmentGreen = new Color(0.42f, 0.82f, 0.36f, 1f);
        public static readonly Color NegativeGoreRed = new Color(0.90f, 0.28f, 0.22f, 1f);

        private static Sprite _ironFrameSprite;
        private static Sprite _gildedCasinoSprite;
        private static Sprite _goreBannerSprite;
        private static Sprite _beveledButtonSprite;
        private static Sprite _bloodVignetteSprite;
        private static Sprite _solidWhiteSprite;
        private static Font _cachedFont;

        public static Sprite GetSprite(MedievalPanelStyle style)
        {
            switch (style)
            {
                case MedievalPanelStyle.GildedCasino:
                    return GetGildedCasinoSprite();
                case MedievalPanelStyle.GoreBanner:
                    return GetGoreBannerSprite();
                case MedievalPanelStyle.GildedButton:
                    return GetBeveledButtonSprite();
                default:
                    return GetIronFrameSprite();
            }
        }

        public static Font GetFont()
        {
            if (_cachedFont == null)
            {
                _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            return _cachedFont;
        }

        public static Sprite GetWhiteSprite()
        {
            if (_solidWhiteSprite == null)
            {
                Texture2D tex = Texture2D.whiteTexture;
                _solidWhiteSprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            }

            return _solidWhiteSprite;
        }

        public static Sprite GetIronFrameSprite()
        {
            if (_ironFrameSprite != null) return _ironFrameSprite;

            const int size = 64;
            const int border = 14;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "UI_MedievalIronFrame",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[size * size];
            Color32 clear = new Color32(0, 0, 0, 0);
            Color32 outerEdge = new Color32(18, 13, 12, 255);
            Color32 ironRimLight = new Color32(106, 94, 82, 255);
            Color32 ironRimDark = new Color32(52, 44, 40, 255);
            Color32 bronzePin = new Color32(174, 132, 62, 255);
            Color32 innerFill = new Color32(34, 26, 24, 242);
            Color32 innerFillAlt = new Color32(40, 31, 28, 242);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int dx = Mathf.Min(x, size - 1 - x);
                    int dy = Mathf.Min(y, size - 1 - y);
                    int chamfer = dx + dy;

                    // Crisp 45-degree low-poly chamfered corners
                    if (chamfer < 5)
                    {
                        pixels[(y * size) + x] = clear;
                        continue;
                    }

                    if (chamfer == 5 || dx == 0 || dy == 0)
                    {
                        pixels[(y * size) + x] = outerEdge;
                        continue;
                    }

                    // Corner rivets
                    if ((dx >= 4 && dx <= 6) && (dy >= 4 && dy <= 6))
                    {
                        pixels[(y * size) + x] = bronzePin;
                        continue;
                    }

                    // Hammered iron bevel border
                    if (dx <= 4 || dy <= 4)
                    {
                        bool topOrLeft = y > size - 6 || x < 5;
                        pixels[(y * size) + x] = topOrLeft ? ironRimLight : ironRimDark;
                        continue;
                    }

                    if (dx == 5 || dy == 5)
                    {
                        pixels[(y * size) + x] = outerEdge;
                        continue;
                    }

                    // Subtle woven leather/wood grain
                    bool grain = ((x + (y * 2)) % 7 == 0);
                    pixels[(y * size) + x] = grain ? innerFillAlt : innerFill;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            _ironFrameSprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
            return _ironFrameSprite;
        }

        public static Sprite GetGildedCasinoSprite()
        {
            if (_gildedCasinoSprite != null) return _gildedCasinoSprite;

            const int size = 64;
            const int border = 16;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "UI_GildedCasinoFrame",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[size * size];
            Color32 clear = new Color32(0, 0, 0, 0);
            Color32 darkOutline = new Color32(36, 18, 8, 255);
            Color32 goldHighlight = new Color32(252, 222, 122, 255);
            Color32 goldMid = new Color32(218, 165, 52, 255);
            Color32 goldShadow = new Color32(128, 84, 22, 255);
            Color32 mahogany = new Color32(62, 26, 16, 252);
            Color32 velvetBase = new Color32(38, 20, 16, 248);
            Color32 velvetDiamond = new Color32(48, 26, 20, 248);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int dx = Mathf.Min(x, size - 1 - x);
                    int dy = Mathf.Min(y, size - 1 - y);
                    int chamfer = dx + dy;

                    if (chamfer < 6)
                    {
                        pixels[(y * size) + x] = clear;
                        continue;
                    }

                    if (chamfer == 6 || dx == 0 || dy == 0)
                    {
                        pixels[(y * size) + x] = darkOutline;
                        continue;
                    }

                    // Ornate golden corner studs
                    if (dx >= 4 && dx <= 7 && dy >= 4 && dy <= 7)
                    {
                        pixels[(y * size) + x] = (dx == 5 || dy == 5) ? goldHighlight : goldMid;
                        continue;
                    }

                    // Layered gilded brass/gold outer trim
                    if (dx <= 2 || dy <= 2)
                    {
                        bool topLeft = y >= size - 3 || x <= 2;
                        pixels[(y * size) + x] = topLeft ? goldHighlight : goldShadow;
                        continue;
                    }

                    if (dx <= 4 || dy <= 4)
                    {
                        pixels[(y * size) + x] = goldMid;
                        continue;
                    }

                    if (dx <= 7 || dy <= 7)
                    {
                        pixels[(y * size) + x] = mahogany;
                        continue;
                    }

                    if (dx == 8 || dy == 8)
                    {
                        pixels[(y * size) + x] = goldShadow;
                        continue;
                    }

                    if (dx == 9 || dy == 9)
                    {
                        pixels[(y * size) + x] = goldHighlight;
                        continue;
                    }

                    // Subtle quilted casino diamond backing
                    bool diamond = ((x + y) % 8 == 0) || ((x - y + 64) % 8 == 0);
                    pixels[(y * size) + x] = diamond ? velvetDiamond : velvetBase;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            _gildedCasinoSprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
            return _gildedCasinoSprite;
        }

        public static Sprite GetGoreBannerSprite()
        {
            if (_goreBannerSprite != null) return _goreBannerSprite;

            const int width = 256;
            const int height = 96;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false)
            {
                name = "UI_GoreWaveBanner",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[width * height];
            Color32 clear = new Color32(0, 0, 0, 0);
            Color32 outline = new Color32(26, 4, 4, 255);
            Color32 deepCrimson = new Color32(72, 10, 10, 244);
            Color32 freshBlood = new Color32(142, 16, 14, 252);
            Color32 ironBar = new Color32(78, 66, 60, 255);
            Color32 goldSpike = new Color32(188, 140, 56, 255);

            for (int x = 0; x < width; x++)
            {
                // Jagged torn bottom + blood drip silhouette
                float nx = x / (float)width;
                float jag = Mathf.Abs(Mathf.Sin(nx * 29f)) * 9f + Mathf.Abs(Mathf.Cos(nx * 53f)) * 5f;
                int dripColumn = (x % 19 == 5 || x % 31 == 11) ? 14 : 0;
                int bottomCut = Mathf.Clamp(Mathf.RoundToInt(14f - jag) + (dripColumn > 0 ? -Mathf.Min(12, dripColumn) : 0), 1, 20);
                int sideTaper = Mathf.RoundToInt(Mathf.Clamp01(1f - Mathf.Min(x, width - 1 - x) / 18f) * 14f);

                for (int y = 0; y < height; y++)
                {
                    // Tapered ragged heraldic ends
                    if (y < bottomCut + sideTaper || y > height - 2 - (sideTaper / 2))
                    {
                        pixels[(y * width) + x] = clear;
                        continue;
                    }

                    // Top forged iron rod & rivets
                    if (y >= height - 7 && x > 8 && x < width - 9)
                    {
                        bool stud = (x % 24 >= 10 && x % 24 <= 12 && y >= height - 5 && y <= height - 3);
                        pixels[(y * width) + x] = stud ? goldSpike : ironBar;
                        continue;
                    }

                    // Outline edge
                    if (y <= bottomCut + sideTaper + 2 || x <= 2 || x >= width - 3)
                    {
                        pixels[(y * width) + x] = outline;
                        continue;
                    }

                    // Blood streak splatters
                    float splatterNoise = Mathf.Sin(x * 0.18f + y * 0.09f) * Mathf.Cos(x * 0.07f - y * 0.21f);
                    bool nearBottomBlood = y < bottomCut + sideTaper + 16 || splatterNoise > 0.42f;
                    pixels[(y * width) + x] = nearBottomBlood ? freshBlood : deepCrimson;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            _goreBannerSprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, width, height),
                new Vector2(0.5f, 0.5f),
                100f);
            return _goreBannerSprite;
        }

        public static Sprite GetBeveledButtonSprite()
        {
            if (_beveledButtonSprite != null) return _beveledButtonSprite;

            const int size = 48;
            const int border = 12;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "UI_MedievalBeveledButton",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[size * size];
            Color32 clear = new Color32(0, 0, 0, 0);
            Color32 darkEdge = new Color32(28, 18, 14, 255);
            Color32 brightBevel = new Color32(255, 244, 214, 255);
            Color32 shadowBevel = new Color32(128, 112, 98, 255);
            Color32 centerLight = new Color32(240, 234, 224, 255);
            Color32 centerMid = new Color32(218, 210, 198, 255);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int dx = Mathf.Min(x, size - 1 - x);
                    int dy = Mathf.Min(y, size - 1 - y);
                    if (dx + dy < 4)
                    {
                        pixels[(y * size) + x] = clear;
                        continue;
                    }

                    if (dx + dy == 4 || dx == 0 || dy == 0)
                    {
                        pixels[(y * size) + x] = darkEdge;
                        continue;
                    }

                    if (dx <= 3 || dy <= 3)
                    {
                        bool topLeft = (y >= size - 4) || (x <= 3);
                        pixels[(y * size) + x] = topLeft ? brightBevel : shadowBevel;
                        continue;
                    }

                    bool upperBand = y > size * 0.55f;
                    pixels[(y * size) + x] = upperBand ? centerLight : centerMid;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            _beveledButtonSprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
            return _beveledButtonSprite;
        }

        public static Sprite GetBloodVignetteSprite()
        {
            if (_bloodVignetteSprite != null) return _bloodVignetteSprite;

            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "UI_BloodDamageVignette",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float radial = Mathf.Sqrt((nx * nx) + (ny * ny));
                    float angle = Mathf.Atan2(ny, nx);
                    float organicSpatter = 0.08f * Mathf.Sin(angle * 7f) + 0.05f * Mathf.Cos(angle * 13f);
                    float edgeFactor = Mathf.Clamp01((radial - 0.58f + organicSpatter) / 0.68f);
                    float alpha = edgeFactor * edgeFactor;

                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255);
                    byte r = (byte)Mathf.Lerp(175f, 105f, edgeFactor);
                    pixels[(y * size) + x] = new Color32(r, 12, 10, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            _bloodVignetteSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _bloodVignetteSprite;
        }

        public static GameObject CreateIronPanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Color? tint = null)
        {
            GameObject go = CreateBasePanel(name, parent, anchorMin, anchorMax);
            Image img = go.GetComponent<Image>();
            img.sprite = GetIronFrameSprite();
            img.type = Image.Type.Sliced;
            img.color = tint ?? Color.white;
            return go;
        }

        public static GameObject CreateGildedPanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Color? tint = null)
        {
            GameObject go = CreateBasePanel(name, parent, anchorMin, anchorMax);
            Image img = go.GetComponent<Image>();
            img.sprite = GetGildedCasinoSprite();
            img.type = Image.Type.Sliced;
            img.color = tint ?? Color.white;
            return go;
        }

        public static GameObject CreateGoreBannerPanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax)
        {
            GameObject go = CreateBasePanel(name, parent, anchorMin, anchorMax);
            Image img = go.GetComponent<Image>();
            img.sprite = GetGoreBannerSprite();
            img.type = Image.Type.Simple;
            img.preserveAspect = false;
            img.color = Color.white;
            return go;
        }

        public static GameObject CreatePlainPanel(string name, Transform parent, Color color, Vector2 anchorMin, Vector2 anchorMax)
        {
            GameObject go = CreateBasePanel(name, parent, anchorMin, anchorMax);
            Image img = go.GetComponent<Image>();
            img.sprite = GetWhiteSprite();
            img.color = color;
            return go;
        }

        public static Text CreateStyledText(
            string name,
            Transform parent,
            string content,
            int fontSize,
            TextAnchor alignment,
            Color color,
            Vector2? anchorMin = null,
            Vector2? anchorMax = null,
            bool addOutline = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, worldPositionStays: false);

            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin ?? Vector2.zero;
            rt.anchorMax = anchorMax ?? Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Text text = go.AddComponent<Text>();
            text.font = GetFont();
            text.text = content;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = color;
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;

            Shadow shadow = go.AddComponent<Shadow>();
            shadow.effectColor = TextShadowDark;
            shadow.effectDistance = new Vector2(2f, -2f);

            if (addOutline)
            {
                Outline outline = go.AddComponent<Outline>();
                outline.effectColor = new Color(0.08f, 0.03f, 0.02f, 0.90f);
                outline.effectDistance = new Vector2(1.4f, -1.4f);
            }

            return text;
        }

        public static Button CreateMedievalButton(
            string name,
            Transform parent,
            string label,
            Color tintColor,
            Vector2 anchorMin,
            Vector2 anchorMax,
            int fontSize = 20,
            Color? textColor = null)
        {
            GameObject go = CreateBasePanel(name, parent, anchorMin, anchorMax);
            Image img = go.GetComponent<Image>();
            img.sprite = GetBeveledButtonSprite();
            img.type = Image.Type.Sliced;
            img.color = tintColor;

            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            ColorBlock colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.14f, 1.10f, 0.98f, 1f);
            colors.pressedColor = new Color(0.80f, 0.76f, 0.70f, 1f);
            colors.disabledColor = new Color(0.45f, 0.42f, 0.40f, 0.72f);
            colors.fadeDuration = 0.08f;
            btn.colors = colors;

            CreateStyledText(
                "Label",
                go.transform,
                label,
                fontSize,
                TextAnchor.MiddleCenter,
                textColor ?? ParchmentCream,
                new Vector2(0.04f, 0.06f),
                new Vector2(0.96f, 0.94f),
                addOutline: true);

            return btn;
        }

        public static Slider CreateMedievalSlider(
            string name,
            Transform parent,
            Vector2 anchorMin,
            Vector2 anchorMax,
            float minValue,
            float maxValue,
            float initialValue)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, worldPositionStays: false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            GameObject bg = CreatePlainPanel("Background", go.transform, new Color(0.10f, 0.07f, 0.06f, 0.95f), new Vector2(0f, 0.25f), new Vector2(1f, 0.75f));
            Outline bgOutline = bg.AddComponent<Outline>();
            bgOutline.effectColor = TarnishedBronze;
            bgOutline.effectDistance = new Vector2(1.5f, -1.5f);

            var fillArea = new GameObject("FillArea");
            fillArea.transform.SetParent(go.transform, worldPositionStays: false);
            RectTransform fillAreaRt = fillArea.AddComponent<RectTransform>();
            fillAreaRt.anchorMin = new Vector2(0.01f, 0.28f);
            fillAreaRt.anchorMax = new Vector2(0.99f, 0.72f);
            fillAreaRt.offsetMin = Vector2.zero;
            fillAreaRt.offsetMax = Vector2.zero;

            GameObject fill = CreatePlainPanel("Fill", fillArea.transform, AntiqueGold, Vector2.zero, Vector2.one);

            var handleArea = new GameObject("HandleSlideArea");
            handleArea.transform.SetParent(go.transform, worldPositionStays: false);
            RectTransform handleAreaRt = handleArea.AddComponent<RectTransform>();
            handleAreaRt.anchorMin = new Vector2(0.02f, 0f);
            handleAreaRt.anchorMax = new Vector2(0.98f, 1f);
            handleAreaRt.offsetMin = Vector2.zero;
            handleAreaRt.offsetMax = Vector2.zero;

            GameObject handle = CreatePlainPanel("Handle", handleArea.transform, BrightCoinGold, new Vector2(0f, 0f), new Vector2(0f, 1f));
            RectTransform handleRt = handle.GetComponent<RectTransform>();
            handleRt.sizeDelta = new Vector2(18f, 0f);
            Outline handleOutline = handle.AddComponent<Outline>();
            handleOutline.effectColor = new Color(0.18f, 0.08f, 0.04f, 1f);

            Slider slider = go.AddComponent<Slider>();
            slider.minValue = minValue;
            slider.maxValue = maxValue;
            slider.value = Mathf.Clamp(initialValue, minValue, maxValue);
            slider.fillRect = fill.GetComponent<RectTransform>();
            slider.handleRect = handleRt;
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.direction = Slider.Direction.LeftToRight;
            return slider;
        }

        private static GameObject CreateBasePanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, worldPositionStays: false);

            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            go.AddComponent<Image>();
            return go;
        }
    }

    /// <summary>
    /// Subtle warm candlelit shimmer pulse for antique-gold casino UI titles and wheel medallions
    /// (low-poly gilded sheen — never harsh or neon).
    /// </summary>
    public sealed class UiGoldShimmer : MonoBehaviour
    {
        [SerializeField] private Graphic _targetGraphic;
        [SerializeField] private Color _baseColor = new Color(0.89f, 0.69f, 0.24f, 1f);
        [SerializeField] private Color _highlightColor = new Color(1.0f, 0.90f, 0.56f, 1f);
        [SerializeField] private float _speed = 2.4f;

        private void Awake()
        {
            if (_targetGraphic == null)
            {
                _targetGraphic = GetComponent<Graphic>();
            }
        }

        private void Update()
        {
            if (_targetGraphic == null)
            {
                return;
            }

            float t = (Mathf.Sin(Time.unscaledTime * _speed) + 1f) * 0.5f;
            _targetGraphic.color = Color.Lerp(_baseColor, _highlightColor, t * t);
        }
    }
}
