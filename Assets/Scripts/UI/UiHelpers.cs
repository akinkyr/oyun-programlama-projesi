using System;
using UnityEngine;
using UnityEngine.UI;

namespace BombTag.UI
{
    public static class UiHelpers
    {
        static Font cachedFont;

        public static Font DefaultFont
        {
            get
            {
                if (cachedFont == null)
                    cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (cachedFont == null)
                    cachedFont = Font.CreateDynamicFontFromOSFont("Arial", 20);
                return cachedFont;
            }
        }

        public static Canvas CreateOverlayCanvas(Transform parent, string name, int sortingOrder)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;

            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        public static RectTransform CreatePanel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            return go.GetComponent<RectTransform>();
        }

        public static Text CreateText(
            Transform parent,
            string name,
            string content,
            int fontSize,
            TextAnchor alignment,
            Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = DefaultFont;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = color;
            text.text = content;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        public static Button CreateButton(
            Transform parent,
            string name,
            string label,
            Vector2 anchoredPos,
            Vector2 size,
            Color normalColor,
            Action onClick,
            out Text labelText)
        {
            var rect = CreatePanel(parent, name, normalColor);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;

            var btn = rect.gameObject.AddComponent<Button>();
            var img = rect.GetComponent<Image>();
            btn.targetGraphic = img;

            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.18f, 1.18f, 1.18f, 1f);
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            btn.colors = colors;

            if (onClick != null) btn.onClick.AddListener(() => onClick());

            labelText = CreateText(rect, "Label", label, 26, TextAnchor.MiddleCenter, Color.white);
            var tr = labelText.rectTransform;
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(18f, 4f);
            tr.offsetMax = new Vector2(-18f, -4f);
            return btn;
        }

        static Sprite circle;
        static Sprite gradientUp, gradientDown;

        /// <summary>Anti-aliased white disc (tint with Image.color).</summary>
        public static Sprite Circle()
        {
            if (circle != null) return circle;
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f));
                px[y * n + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(n * 0.5f - d));
            }
            tex.SetPixels(px);
            tex.Apply();
            circle = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
            return circle;
        }

        static Sprite chevron;

        /// <summary>
        /// Anti-aliased white chevron pointing right (flip with a negative X scale for left).
        /// Drawn as a sprite rather than a font glyph: web builds can't fall back to system fonts,
        /// so characters like ‹ › missing from the built-in font would render as nothing.
        /// </summary>
        public static Sprite Chevron()
        {
            if (chevron != null) return chevron;
            const int n = 128;
            const float thickness = 17f;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var a = new Vector2(34f, 112f);
            var tip = new Vector2(94f, 64f);
            var b = new Vector2(34f, 16f);
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float d = Mathf.Min(DistanceToSegment(p, a, tip), DistanceToSegment(p, tip, b));
                px[y * n + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(thickness - d));
            }
            tex.SetPixels(px);
            tex.Apply();
            chevron = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
            return chevron;
        }

        static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>Vertical white alpha gradient: opaque at the top (or bottom), clear at the other end.</summary>
        public static Sprite VerticalGradient(bool opaqueAtTop)
        {
            ref Sprite cached = ref opaqueAtTop ? ref gradientUp : ref gradientDown;
            if (cached != null) return cached;
            const int h = 64;
            var tex = new Texture2D(1, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
            {
                float t = y / (h - 1f);
                float a = opaqueAtTop ? t : 1f - t;
                tex.SetPixel(0, y, new Color(1f, 1f, 1f, a * a));
            }
            tex.Apply();
            cached = Sprite.Create(tex, new Rect(0, 0, 1, h), new Vector2(0.5f, 0.5f));
            return cached;
        }

        /// <summary>Thick dark outline for the big fighting-game style text.</summary>
        public static void Punch(Text t, float width)
        {
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0.02f, 0.02f, 0.05f, 1f);
            o.effectDistance = new Vector2(width, -width);
        }

        /// <summary>Screen-edge glow (clear centre, white edges); tint it, e.g. red for the bomb alert.</summary>
        public static Texture2D CreateEdgeGlow()
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Abs(x - size * 0.5f) / (size * 0.5f);
                float dy = Mathf.Abs(y - size * 0.5f) / (size * 0.5f);
                // Rounded-rectangle distance to the edge, so all four sides glow evenly.
                float e = Mathf.Pow(Mathf.Pow(dx, 6f) + Mathf.Pow(dy, 6f), 1f / 6f);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 1f, e));
                pixels[y * size + x] = new Color(1f, 1f, 1f, a);
            }
            tex.SetPixels(pixels);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }

        public static void ToggleFullscreen()
        {
            if (Application.platform == RuntimePlatform.WebGLPlayer)
            {
                Screen.fullScreen = !Screen.fullScreen;
                return;
            }
            if (Screen.fullScreen)
            {
                Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
            }
            else
            {
                var res = Screen.currentResolution;
                int w = res.width > 0 ? res.width : 1920;
                int h = res.height > 0 ? res.height : 1080;
                Screen.SetResolution(w, h, FullScreenMode.FullScreenWindow);
            }
        }

        public static Texture2D CreateBlindVignette()
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x - size * 0.5f) / (size * 0.5f);
                float dy = (y - size * 0.5f) / (size * 0.5f);
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.SmoothStep(0f, 0.94f, Mathf.InverseLerp(0.28f, 0.60f, r));
                pixels[y * size + x] = new Color(0.01f, 0.01f, 0.03f, a);
            }
            tex.SetPixels(pixels);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }
    }
}
