using UnityEngine;

namespace BombTag.Game
{
    /// <summary>Short, decaying positional camera shake (used by the bomb explosion).</summary>
    public sealed class CameraShake : MonoBehaviour
    {
        Vector3 basePosition;
        float amplitude;
        float duration;
        float elapsed;
        bool shaking;

        public static void Shake(Camera cam, float amplitude, float duration)
        {
            if (cam == null) return;
            var s = cam.GetComponent<CameraShake>();
            if (s == null) s = cam.gameObject.AddComponent<CameraShake>();
            s.Begin(amplitude, duration);
        }

        void Begin(float amp, float dur)
        {
            if (!shaking) basePosition = transform.localPosition;
            amplitude = Mathf.Max(amp, shaking ? amplitude : 0f);
            duration = Mathf.Max(0.01f, dur);
            elapsed = 0f;
            shaking = true;
        }

        void LateUpdate()
        {
            if (!shaking || Time.timeScale <= 0f) return;
            elapsed += Time.unscaledDeltaTime;
            float k = 1f - Mathf.Clamp01(elapsed / duration);
            if (k <= 0f)
            {
                transform.localPosition = basePosition;
                shaking = false;
                return;
            }
            float t = Time.unscaledTime * 38f;
            var offset = new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, Mathf.PerlinNoise(t, t) - 0.5f);
            transform.localPosition = basePosition + offset * (2f * amplitude * k * k);
        }

        void OnDisable()
        {
            if (shaking) transform.localPosition = basePosition;
            shaking = false;
        }
    }
}
