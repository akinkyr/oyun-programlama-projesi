using UnityEngine;
using UnityEngine.Rendering;

namespace BombTag.Game
{
    /// <summary>
    /// URP-safe procedural material and primitive helpers. Always clones from the active render
    /// pipeline's default Lit material so 3D lighting and shadows are never stripped in standalone builds.
    /// </summary>
    public static class VisualUtils
    {
        public static Material CreateMaterial(Color color, bool unlit = false, bool transparent = false)
        {
            var pipeline = GraphicsSettings.currentRenderPipeline;
            Material mat;
            if (!unlit && pipeline != null && pipeline.defaultMaterial != null)
            {
                mat = new Material(pipeline.defaultMaterial);
            }
            else
            {
                Shader shader = FindShader(unlit);
                mat = shader != null ? new Material(shader) : new Material(Shader.Find("Sprites/Default"));
            }

            if (transparent) ConfigureTransparent(mat);
            SetColor(mat, color);
            return mat;
        }

        public static void SetColor(Material mat, Color color)
        {
            if (mat == null) return;
            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        }

        public static GameObject CreatePrimitive(
            PrimitiveType type,
            string name,
            Vector3 position,
            Vector3 scale,
            Color color,
            Transform parent,
            bool unlit = false,
            bool transparent = false,
            bool castShadows = true)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;

            // Pure simulation handles collisions; strip Unity colliders for zero physics overhead.
            var col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);

            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = CreateMaterial(color, unlit, transparent);
                r.shadowCastingMode = castShadows && !unlit
                    ? ShadowCastingMode.On
                    : ShadowCastingMode.Off;
                r.receiveShadows = !unlit;
            }
            return go;
        }

        static Shader FindShader(bool unlit)
        {
            if (unlit)
            {
                return Shader.Find("Universal Render Pipeline/Unlit")
                    ?? Shader.Find("Unlit/Color")
                    ?? Shader.Find("Sprites/Default");
            }
            return Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Sprites/Default");
        }

        public static void ConfigureTransparent(Material mat)
        {
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
        }
    }
}
