using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace BombTag.UI
{
    /// <summary>F3 toggles a small FPS / frame-time readout in the top-left corner (menu and game).</summary>
    public sealed class FpsCounter : MonoBehaviour
    {
        const float SampleWindow = 0.5f;

        Canvas canvas;
        Text label;
        int frames;
        float elapsed, worst;

        public static FpsCounter Create(Transform parent)
        {
            var go = new GameObject("FpsCounter");
            go.transform.SetParent(parent, false);
            var c = go.AddComponent<FpsCounter>();
            c.Build();
            return c;
        }

        void Build()
        {
            canvas = UiHelpers.CreateOverlayCanvas(transform, "FpsCanvas", 50);
            var panel = UiHelpers.CreatePanel(canvas.transform, "Panel", new Color(0f, 0f, 0f, 0.7f));
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0f);
            panel.anchoredPosition = new Vector2(0f, 150f);
            panel.sizeDelta = new Vector2(280f, 34f);
            panel.GetComponent<Image>().raycastTarget = false;
            label = UiHelpers.CreateText(panel, "Label", "", 20, TextAnchor.MiddleCenter, Color.white);
            label.fontStyle = FontStyle.Bold;
            label.raycastTarget = false;
            var r = label.rectTransform;
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
            canvas.enabled = false;
        }

        void Update()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame)
            {
                canvas.enabled = !canvas.enabled;
                frames = 0;
                elapsed = worst = 0f;
            }
#endif
            if (!canvas.enabled) return;

            float dt = Time.unscaledDeltaTime;
            frames++;
            elapsed += dt;
            worst = Mathf.Max(worst, dt);
            if (elapsed < SampleWindow) return;

            float fps = frames / elapsed;
            string color = fps >= 55f ? "#7CFF7C" : fps >= 40f ? "#FFD34D" : "#FF6A50";
            label.text = $"<color={color}>{fps:0} FPS</color>   {1000f * elapsed / frames:0.0} ms  (worst {1000f * worst:0})";
            frames = 0;
            elapsed = worst = 0f;
        }
    }
}
