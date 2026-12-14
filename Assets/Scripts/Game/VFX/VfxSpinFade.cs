using UnityEngine;

namespace BombTag.Game
{
    /// <summary>
    /// A spinning ground decal (e.g. the Vortex swirl) that fades in and out instead of popping.
    /// Looping effects switch it with <see cref="SetVisible"/>; it starts hidden.
    /// </summary>
    [RequireComponent(typeof(Renderer))]
    public sealed class VfxSpinFade : MonoBehaviour
    {
        [Tooltip("Spin around the decal's facing axis, degrees per second.")]
        public float degreesPerSecond = -220f;
        public Color color = Color.white;
        public float fadeTime = 0.3f;
        [Tooltip("Scale breathing amplitude (0 = none).")]
        public float pulse = 0.04f;
        public float pulseSpeed = 6f;

        Renderer rend;
        MaterialPropertyBlock props;
        Vector3 baseScale;
        float alpha;
        float target;

        void Awake()
        {
            rend = GetComponent<Renderer>();
            props = new MaterialPropertyBlock();
            baseScale = transform.localScale;
            Apply();
        }

        public void SetVisible(bool visible) => target = visible ? 1f : 0f;

        void Update()
        {
            alpha = Mathf.MoveTowards(alpha, target, Time.deltaTime / Mathf.Max(0.01f, fadeTime));
            rend.enabled = alpha > 0.001f;
            if (!rend.enabled) return;
            transform.Rotate(0f, 0f, degreesPerSecond * Time.deltaTime, Space.Self);
            transform.localScale = baseScale * (1f + pulse * Mathf.Sin(Time.time * pulseSpeed));
            Apply();
        }

        void Apply()
        {
            var c = color;
            c.a *= alpha;
            rend.GetPropertyBlock(props);
            props.SetColor("_BaseColor", c);
            rend.SetPropertyBlock(props);
        }
    }
}
