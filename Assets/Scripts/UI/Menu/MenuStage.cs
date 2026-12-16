using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using BombTag.Game;

namespace BombTag.UI
{
    /// <summary>
    /// The 3D backdrop behind the title and character-select screens: a dark stage far below the arena with two
    /// glowing team pedestals (orange = you, cyan = enemy), spot lights, a padded back wall with glowing trims and
    /// drifting embers, seen by its own camera. Holds the two <see cref="MenuFighter"/>s.
    /// </summary>
    public sealed class MenuStage : MonoBehaviour
    {
        static readonly Vector3 Origin = new Vector3(0f, -500f, 0f);
        const float FighterX = 1.9f;
        const float PedestalHeight = 0.22f;

        static readonly Color Orange = new Color(1f, 0.55f, 0.2f);
        static readonly Color Cyan = new Color(0.3f, 0.85f, 1f);

        readonly List<Material> ownedMaterials = new List<Material>();
        Camera cam;
        public MenuFighter Left { get; private set; }
        public MenuFighter Right { get; private set; }

        public static MenuStage Create(Transform parent)
        {
            var go = new GameObject("MenuStage");
            go.transform.SetParent(parent, false);
            var stage = go.AddComponent<MenuStage>();
            stage.Build();
            stage.SetVisible(false);
            return stage;
        }

        public void SetVisible(bool visible) => gameObject.SetActive(visible);

        void Build()
        {
            transform.position = Origin;

            var camGo = new GameObject("MenuCamera");
            camGo.transform.SetParent(transform, false);
            cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.025f, 0.05f);
            cam.fieldOfView = 36f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 60f;
            cam.depth = 5f;   // draws over the (empty) gameplay camera while the menu is up
            camGo.transform.position = Origin + new Vector3(0f, 1.45f, -5.8f);
            camGo.transform.LookAt(Origin + new Vector3(0f, 1.05f, 0f));

            // Floor: dark glossy court.
            var floor = Prim(PrimitiveType.Plane, "Floor", new Vector3(0f, 0f, 2f), new Vector3(3f, 1f, 2f),
                Lit(new Color(0.025f, 0.03f, 0.05f), 0.45f));
            floor.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            // Back wall: the arena's padded navy panels with orange / cyan glowing trims.
            var pad = Resources.Load<Material>("Arena/Materials/Arena_WallPad");
            var wallMat = pad != null ? Track(new Material(pad)) : Lit(Color.white, 0.2f);
            wallMat.SetColor("_BaseColor", new Color(0.12f, 0.15f, 0.27f));
            wallMat.mainTextureScale = new Vector2(8f, 4f);
            Prim(PrimitiveType.Cube, "BackWall", new Vector3(0f, 2f, 5.5f), new Vector3(18f, 4f, 0.4f), wallMat);
            Glow("TrimL", new Vector3(-4.5f, 1.2f, 5.28f), new Vector3(9f, 0.06f, 0.06f), Orange);
            Glow("TrimR", new Vector3(4.5f, 1.2f, 5.28f), new Vector3(9f, 0.06f, 0.06f), Cyan);
            Glow("TrimL2", new Vector3(-4.5f, 3.1f, 5.28f), new Vector3(9f, 0.04f, 0.04f), Orange * 0.8f);
            Glow("TrimR2", new Vector3(4.5f, 3.1f, 5.28f), new Vector3(9f, 0.04f, 0.04f), Cyan * 0.8f);

            Left = Pedestal("Left", -FighterX, Orange, 125f);
            Right = Pedestal("Right", FighterX, Cyan, -125f);

            // Rim / fill: a cool light from behind-above so silhouettes read against the dark wall.
            Spot("Rim", new Vector3(0f, 4.5f, 3.5f), new Vector3(0f, 1f, 0f), new Color(0.7f, 0.75f, 1f), 18f, 70f);

            var motes = Resources.Load<GameObject>("Arena/Arena_AmbientMotes");
            if (motes != null)
            {
                var m = Instantiate(motes, transform, false);
                m.transform.localPosition = Vector3.zero;
                foreach (var ps in m.GetComponentsInChildren<ParticleSystem>())
                {
                    if (ps.name != "Motes") { Destroy(ps.gameObject); continue; }
                    var shape = ps.shape;
                    shape.scale = new Vector3(9f, 3f, 4f);
                    ps.transform.localPosition = new Vector3(0f, 1.6f, 1f);
                    var main = ps.main;
                    main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
                    var em = ps.emission;
                    em.rateOverTime = 9f;
                }
            }
        }

        MenuFighter Pedestal(string name, float x, Color color, float yaw)
        {
            var basePos = new Vector3(x, 0f, 0f);
            Prim(PrimitiveType.Cylinder, name + "Pedestal", basePos + Vector3.up * (PedestalHeight * 0.5f),
                new Vector3(1.7f, PedestalHeight * 0.5f, 1.7f), Lit(new Color(0.16f, 0.18f, 0.24f), 0.6f, 0.5f));
            Glow(name + "Ring", basePos + Vector3.up * (PedestalHeight - 0.01f), new Vector3(1.78f, 0.012f, 1.78f), color, PrimitiveType.Cylinder);
            Prim(PrimitiveType.Cylinder, name + "Top", basePos + Vector3.up * PedestalHeight, new Vector3(1.6f, 0.012f, 1.6f),
                Lit(new Color(0.05f, 0.055f, 0.08f), 0.35f, 0.2f));

            // Coloured key spot from the front-side, plus a white top light.
            Spot(name + "Key", basePos + new Vector3(-x * 0.6f, 4f, -2.5f), basePos + Vector3.up, color, 26f, 38f);
            Spot(name + "Top", basePos + new Vector3(0f, 5f, -0.5f), basePos, new Color(1f, 0.96f, 0.9f), 16f, 30f, shadows: true);

            var slot = new GameObject(name + "Fighter");
            slot.transform.SetParent(transform, false);
            slot.transform.localPosition = basePos + Vector3.up * PedestalHeight;
            slot.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return slot.AddComponent<MenuFighter>();
        }

        // ------------------------------------------------------------------ helpers

        GameObject Prim(PrimitiveType type, string name, Vector3 localPos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        void Glow(string name, Vector3 localPos, Vector3 scale, Color color, PrimitiveType type = PrimitiveType.Cube)
        {
            var go = Prim(type, name, localPos, scale, Track(VisualUtils.CreateMaterial(color, unlit: true)));
            go.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        void Spot(string name, Vector3 localPos, Vector3 localTarget, Color color, float intensity, float angle, bool shadows = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            go.transform.rotation = Quaternion.LookRotation(localTarget - localPos);
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = color;
            l.intensity = intensity;
            l.range = 14f;
            l.spotAngle = angle;
            l.innerSpotAngle = angle * 0.5f;
            // Only the overhead spots cast (the fighters' ground shadows); the rest are fill, kept cheap.
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        }

        Material Lit(Color color, float smoothness, float metallic = 0f)
        {
            var m = Track(VisualUtils.CreateMaterial(color));
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            return m;
        }

        Material Track(Material mat)
        {
            if (mat != null) ownedMaterials.Add(mat);
            return mat;
        }

        void OnDestroy()
        {
            for (int i = 0; i < ownedMaterials.Count; i++)
                if (ownedMaterials[i] != null) Destroy(ownedMaterials[i]);
            ownedMaterials.Clear();
        }
    }
}
