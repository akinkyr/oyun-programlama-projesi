#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using MinMax = UnityEngine.ParticleSystem.MinMaxCurve;

namespace BombTag.Editor
{
    /// <summary>
    /// Builds the "arcade training arena" theme: materials (Assets/Resources/Arena/Materials/), the surroundings
    /// prefab (outer ground, sideline props, banner boards, crowd stands, light towers) and the ambient particle
    /// prefab. Tools ▸ Bomb Tag ▸ Rebuild Arena Theme. Re-running overwrites them; afterwards they're normal
    /// assets to tweak. Textures come from ArtSources/Arena/gen_arena_textures.py. ArenaDressing uses all of it.
    /// </summary>
    public static class ArenaThemeBuilder
    {
        const string TexDir = "Assets/Resources/Arena/Textures/";
        const string MatDir = "Assets/Resources/Arena/Materials/";
        const string PrefabDir = "Assets/Resources/Arena/";

        static Shader lit, unlit, particleUnlit;
        // The crowd is background: dimmed and slightly desaturated so the court stays the focus.
        static readonly Color CrowdTint = new Color(0.52f, 0.55f, 0.66f);

        [MenuItem("Tools/Bomb Tag/Rebuild Arena Theme")]
        public static void Build()
        {
            lit = Shader.Find("Universal Render Pipeline/Lit");
            unlit = Shader.Find("Universal Render Pipeline/Unlit");
            particleUnlit = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (!AssetDatabase.IsValidFolder(MatDir.TrimEnd('/')))
                AssetDatabase.CreateFolder("Assets/Resources/Arena", "Materials");

            ConfigureTextures();
            BuildMaterials();
            Save(Surroundings());
            Save(AmbientMotes());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ArenaThemeBuilder] Arena theme rebuilt.");
        }

        // =====================================================================
        // Textures & materials
        // =====================================================================

        static void ConfigureTextures()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TexDir.TrimEnd('/') }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                string file = System.IO.Path.GetFileNameWithoutExtension(path);
                bool normal = file.EndsWith("_n");
                bool clamp = file.StartsWith("banner") || file == "confetti" || file.StartsWith("arena_floor");
                ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.alphaIsTransparency = file == "confetti";
                ti.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                ti.mipmapEnabled = true;
                ti.anisoLevel = file.StartsWith("arena_floor") || file.StartsWith("concrete") ? 8 : 4;
                ti.maxTextureSize = 2048;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
        }

        static Texture2D Tex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + name + ".png");
        static Material M(string name) => AssetDatabase.LoadAssetAtPath<Material>(MatDir + name + ".mat");

        static Material LoadOrCreate(string name, Shader shader)
        {
            string path = MatDir + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            return m;
        }

        static Material Lit(string name, Color color, string tex = null, string normal = null, float smoothness = 0.3f,
            float metallic = 0f, Vector2 tiling = default, float bump = 1f)
        {
            var m = LoadOrCreate(name, lit);
            m.SetColor("_BaseColor", color);
            m.SetTexture("_BaseMap", tex != null ? Tex(tex) : null);
            if (tiling != default) m.SetTextureScale("_BaseMap", tiling);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            if (normal != null)
            {
                m.SetTexture("_BumpMap", Tex(normal));
                m.SetFloat("_BumpScale", bump);
                m.EnableKeyword("_NORMALMAP");
            }
            else
            {
                m.SetTexture("_BumpMap", null);
                m.DisableKeyword("_NORMALMAP");
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Unlit(string name, Color color, string tex = null)
        {
            var m = LoadOrCreate(name, unlit);
            m.SetColor("_BaseColor", color);
            m.SetTexture("_BaseMap", tex != null ? Tex(tex) : null);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void BuildMaterials()
        {
            // Used by ArenaDressing at runtime (court, walls, obstacles, corner posts).
            Lit("Arena_Floor", Color.white, "arena_floor", "arena_floor_n", 0.38f, bump: 0.7f);
            Lit("Arena_WallPad", Color.white, "wall_pad", "wall_pad_n", 0.18f);
            Lit("Arena_Hazard", Color.white, "hazard", null, 0.35f);
            Lit("Arena_Metal", new Color(0.36f, 0.39f, 0.46f), null, null, 0.55f, 0.65f);
            Unlit("Arena_Glow", Color.white);

            // Surroundings.
            Lit("Arena_Concrete", Color.white, "concrete", "concrete_n", 0.12f, tiling: new Vector2(25f, 25f), bump: 0.6f);
            Lit("Arena_StandBase", new Color(0.13f, 0.16f, 0.26f), null, null, 0.2f);
            Lit("Arena_CrowdSide", CrowdTint, "crowd", null, 0.1f, tiling: new Vector2(6f, 1f));
            Lit("Arena_CrowdTop", CrowdTint, "crowd", null, 0.1f, tiling: new Vector2(10f, 1f));
            Unlit("Arena_BannerOrange", Color.white, "banner_orange");
            Unlit("Arena_BannerCyan", Color.white, "banner_cyan");
            Unlit("Arena_LightPanel", new Color(1f, 0.95f, 0.82f));
            Lit("Arena_PropOrange", new Color(1f, 0.50f, 0.16f), null, null, 0.55f);
            Lit("Arena_PropCyan", new Color(0.16f, 0.70f, 0.92f), null, null, 0.55f);
            Lit("Arena_PropWhite", new Color(0.90f, 0.92f, 0.95f), null, null, 0.5f);
            Lit("Arena_PropDark", new Color(0.10f, 0.11f, 0.15f), null, null, 0.4f);

            var confetti = LoadOrCreate("Arena_Confetti", particleUnlit);
            confetti.SetTexture("_BaseMap", Tex("confetti"));
            confetti.SetColor("_BaseColor", Color.white);
            confetti.SetFloat("_Surface", 1f);
            confetti.SetFloat("_Blend", 0f);
            confetti.SetFloat("_Cull", 0f);
            UnityEditor.BaseShaderGUI.SetupMaterialBlendMode(confetti);
            EditorUtility.SetDirty(confetti);
        }

        static void Save(GameObject go)
        {
            PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + go.name + ".prefab");
            Object.DestroyImmediate(go);
        }

        // =====================================================================
        // Surroundings
        // =====================================================================

        static GameObject Prim(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale,
            Material mat, Quaternion rot = default, bool shadows = true)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot == default ? Quaternion.identity : rot;
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        static Transform Group(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        static GameObject Surroundings()
        {
            var root = new GameObject("Arena_Surroundings");
            var t = root.transform;

            Prim(PrimitiveType.Plane, t, "OuterGround", new Vector3(0f, -0.02f, 0f), new Vector3(10f, 1f, 10f),
                M("Arena_Concrete"), shadows: false);

            // Three sides get boards + stands; the near (camera) side stays open.
            Side(t, "Left", Vector3.left, 24f, 24f, 1f, M("Arena_CrowdSide"));
            Side(t, "Right", Vector3.right, 24f, 24f, 1f, M("Arena_CrowdSide"));
            Side(t, "Far", Vector3.forward, 24f, 40f, 0f, M("Arena_CrowdTop"));

            Sideline(t, -1f);
            Sideline(t, 1f);
            FarSideline(t);

            LightTower(t, new Vector3(-17f, 0f, 15f), new Color(1f, 0.78f, 0.55f), 140f);
            LightTower(t, new Vector3(17f, 0f, 15f), new Color(0.65f, 0.90f, 1f), 140f);
            LightTower(t, new Vector3(-17f, 0f, -15f), new Color(1f, 0.93f, 0.82f), 110f);
            LightTower(t, new Vector3(17f, 0f, -15f), new Color(1f, 0.93f, 0.82f), 110f);
            return root;
        }

        /// <summary>Banner boards just outside the wall, then 5 tiers of crowd stands rising away from the court.</summary>
        static void Side(Transform parent, string name, Vector3 outDir, float boardLength, float length, float alongOffset, Material crowd)
        {
            var g = Group(parent, name);
            var along = Vector3.Cross(Vector3.up, outDir);   // left-to-right as seen from the court
            var facing = Quaternion.LookRotation(outDir);

            // Banner boards (4 m each), alternating orange / cyan, facing the court.
            const float boardDist = 12.4f;
            int boards = Mathf.FloorToInt(boardLength / 4f);
            for (int i = 0; i < boards; i++)
            {
                float s = (i - (boards - 1) * 0.5f) * 4f + alongOffset;
                var basePos = outDir * boardDist + along * s;
                Prim(PrimitiveType.Cube, g, "Board", basePos + Vector3.up * 0.6f, new Vector3(4f, 1.2f, 0.18f),
                    M("Arena_StandBase"), facing);
                Prim(PrimitiveType.Quad, g, "Banner", basePos + Vector3.up * 0.62f - outDir * 0.1f,
                    new Vector3(3.9f, 0.95f, 1f), M(i % 2 == 0 ? "Arena_BannerOrange" : "Arena_BannerCyan"), facing,
                    shadows: false);
            }

            // Stands: each tier a block with a crowd row on top.
            for (int k = 0; k < 5; k++)
            {
                float inner = 13.0f + 1.2f * k;
                float height = 1.1f + 0.5f * k;
                var c = outDir * (inner + 0.6f) + along * alongOffset;
                Prim(PrimitiveType.Cube, g, "Tier" + k, c + Vector3.up * (height * 0.5f), new Vector3(length, height, 1.2f),
                    M("Arena_StandBase"), facing);
                var row = Prim(PrimitiveType.Quad, g, "Crowd" + k, c + Vector3.up * (height + 0.01f),
                    new Vector3(k % 2 == 0 ? length : -length, 1.2f, 1f), crowd, facing * Quaternion.Euler(90f, 0f, 0f),
                    shadows: false);
                row.GetComponent<MeshRenderer>().receiveShadows = true;
            }
        }

        /// <summary>Team bench, cooler, ball rack and cones between the side wall and the boards.</summary>
        static void Sideline(Transform parent, float side)
        {
            var g = Group(parent, side < 0f ? "SidelineLeft" : "SidelineRight");
            var team = M(side < 0f ? "Arena_PropOrange" : "Arena_PropCyan");
            float x = side * 11.55f;

            // Bench: seat, cushion, legs.
            var benchZ = -2.5f;
            Prim(PrimitiveType.Cube, g, "BenchSeat", new Vector3(x, 0.42f, benchZ), new Vector3(0.5f, 0.08f, 3.2f), M("Arena_PropDark"));
            Prim(PrimitiveType.Cube, g, "BenchCushion", new Vector3(x, 0.5f, benchZ), new Vector3(0.44f, 0.08f, 3.1f), team);
            for (int i = -1; i <= 1; i += 2)
                Prim(PrimitiveType.Cube, g, "BenchLeg", new Vector3(x, 0.2f, benchZ + i * 1.35f), new Vector3(0.4f, 0.4f, 0.08f), M("Arena_Metal"));

            // Water cooler.
            Prim(PrimitiveType.Cylinder, g, "Cooler", new Vector3(x, 0.35f, 1.6f), new Vector3(0.55f, 0.35f, 0.55f), team);
            Prim(PrimitiveType.Cylinder, g, "CoolerLid", new Vector3(x, 0.73f, 1.6f), new Vector3(0.58f, 0.04f, 0.58f), M("Arena_PropWhite"));

            // Ball rack.
            var rackZ = 5.2f;
            Prim(PrimitiveType.Cube, g, "Rack", new Vector3(x, 0.3f, rackZ), new Vector3(0.6f, 0.06f, 1.6f), M("Arena_Metal"));
            for (int i = 0; i < 3; i++)
                Prim(PrimitiveType.Sphere, g, "Ball", new Vector3(x, 0.55f, rackZ - 0.5f + i * 0.5f), Vector3.one * 0.44f,
                    i == 1 ? M("Arena_PropWhite") : team);
            Prim(PrimitiveType.Cube, g, "RackLegs", new Vector3(x, 0.14f, rackZ), new Vector3(0.5f, 0.28f, 1.4f), M("Arena_PropDark"));

            // Cones.
            foreach (float z in new[] { -7.5f, -6.6f, 8.4f })
                Cone(g, new Vector3(x + side * 0.1f, 0f, z));
        }

        static void FarSideline(Transform parent)
        {
            var g = Group(parent, "SidelineFar");
            // Scorer's table with a glowing front panel.
            Prim(PrimitiveType.Cube, g, "ScoreTable", new Vector3(0f, 0.45f, 11.6f), new Vector3(3.2f, 0.9f, 0.7f), M("Arena_PropDark"));
            Prim(PrimitiveType.Cube, g, "ScoreTableTop", new Vector3(0f, 0.92f, 11.6f), new Vector3(3.3f, 0.05f, 0.8f), M("Arena_PropWhite"));
            Prim(PrimitiveType.Quad, g, "ScoreTablePanel", new Vector3(0f, 0.46f, 11.24f), new Vector3(3.0f, 0.75f, 1f),
                M("Arena_BannerOrange"), Quaternion.identity, shadows: false);
            foreach (float x in new[] { -8.5f, -7.6f, 7.6f, 8.5f })
                Cone(g, new Vector3(x, 0f, 11.4f));
        }

        static void Cone(Transform parent, Vector3 pos)
        {
            var c = Group(parent, "Cone");
            c.localPosition = pos;
            Prim(PrimitiveType.Cube, c, "Base", new Vector3(0f, 0.03f, 0f), new Vector3(0.42f, 0.06f, 0.42f), M("Arena_PropOrange"));
            Prim(PrimitiveType.Cylinder, c, "Body", new Vector3(0f, 0.24f, 0f), new Vector3(0.26f, 0.18f, 0.26f), M("Arena_PropOrange"));
            Prim(PrimitiveType.Cylinder, c, "Stripe", new Vector3(0f, 0.3f, 0f), new Vector3(0.22f, 0.04f, 0.22f), M("Arena_PropWhite"));
            Prim(PrimitiveType.Cylinder, c, "Tip", new Vector3(0f, 0.45f, 0f), new Vector3(0.14f, 0.05f, 0.14f), M("Arena_PropOrange"));
        }

        /// <summary>Pole, lamp head with a glowing panel, and a spot light aimed at the court.</summary>
        static void LightTower(Transform parent, Vector3 pos, Color color, float intensity)
        {
            var g = Group(parent, "LightTower");
            g.localPosition = pos;
            const float h = 11f;
            Prim(PrimitiveType.Cylinder, g, "Pole", new Vector3(0f, h * 0.5f, 0f), new Vector3(0.35f, h * 0.5f, 0.35f), M("Arena_Metal"));
            var aim = Quaternion.LookRotation(new Vector3(-pos.x, 0f, -pos.z).normalized);
            var head = Group(g, "Head");
            head.localPosition = new Vector3(0f, h, 0f);
            head.localRotation = aim * Quaternion.Euler(25f, 0f, 0f);
            Prim(PrimitiveType.Cube, head, "Housing", Vector3.zero, new Vector3(2.6f, 1.3f, 0.4f), M("Arena_Metal"));
            Prim(PrimitiveType.Quad, head, "Panel", new Vector3(0f, 0f, 0.21f), new Vector3(2.4f, 1.1f, 1f),
                M("Arena_LightPanel"), Quaternion.Euler(0f, 180f, 0f), shadows: false);

            var lightGo = new GameObject("Spot");
            lightGo.transform.SetParent(g, false);
            lightGo.transform.localPosition = new Vector3(0f, h, 0f);
            var target = new Vector3(-pos.x * 0.15f, 0f, -pos.z * 0.15f);
            lightGo.transform.rotation = Quaternion.LookRotation(target - (pos + Vector3.up * h));
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = color;
            light.intensity = intensity;
            light.range = 45f;
            light.spotAngle = 75f;
            light.innerSpotAngle = 35f;
            light.shadows = LightShadows.None;
        }

        // =====================================================================
        // Ambient particles
        // =====================================================================

        static GameObject AmbientMotes()
        {
            var root = new GameObject("Arena_AmbientMotes");

            var glow = AssetDatabase.LoadAssetAtPath<Material>("Assets/VFX/Materials/VFX_Glow_Add.mat");
            var motes = Sys(root, "Motes", glow, new Vector3(0f, 1.8f, 0f), new Vector3(19f, 2.6f, 19f), 7f, 120);
            var m = motes.main;
            m.startLifetime = new MinMax(7f, 10f);
            m.startSize = new MinMax(0.06f, 0.15f);
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.5f, 0.92f, 1f, 0.55f), new Color(1f, 0.78f, 0.45f, 0.55f));
            FadeInOut(motes, 0.2f, 0.75f);
            var noise = motes.noise;
            noise.enabled = true;
            noise.strength = 0.25f;
            noise.frequency = 0.25f;
            noise.scrollSpeed = 0.1f;

            var confetti = Sys(root, "Confetti", M("Arena_Confetti"), new Vector3(0f, 7f, 0f), new Vector3(24f, 0.2f, 24f), 2.2f, 60);
            var c = confetti.main;
            c.startLifetime = new MinMax(9f, 12f);
            c.startSize = new MinMax(0.13f, 0.2f);
            c.gravityModifier = 0.025f;
            c.startRotation3D = true;
            c.startRotationX = new MinMax(0f, Mathf.PI * 2f);
            c.startRotationY = new MinMax(0f, Mathf.PI * 2f);
            c.startRotationZ = new MinMax(0f, Mathf.PI * 2f);
            var colors = new Gradient();
            colors.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.45f, 0.15f), 0f), new GradientColorKey(new Color(1f, 0.85f, 0.2f), 0.25f),
                    new GradientColorKey(new Color(0.25f, 0.85f, 1f), 0.5f), new GradientColorKey(new Color(1f, 0.35f, 0.65f), 0.75f),
                    new GradientColorKey(new Color(0.5f, 1f, 0.5f), 1f),
                },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0.85f, 1f) });
            c.startColor = new ParticleSystem.MinMaxGradient(colors) { mode = ParticleSystemGradientMode.RandomColor };
            FadeInOut(confetti, 0.05f, 0.85f);
            var rot = confetti.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            rot.x = new MinMax(-4f, 4f);
            rot.y = new MinMax(-3f, 3f);
            rot.z = new MinMax(-4f, 4f);
            var cn = confetti.noise;
            cn.enabled = true;
            cn.strength = 0.5f;
            cn.frequency = 0.4f;
            var r = confetti.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            r.alignment = ParticleSystemRenderSpace.World;
            return root;
        }

        static ParticleSystem Sys(GameObject parent, string name, Material mat, Vector3 pos, Vector3 box, float rate, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = pos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 10f;
            main.loop = true;
            main.prewarm = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.maxParticles = max;
            var em = ps.emission;
            em.rateOverTime = rate;
            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = box;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        static void FadeInOut(ParticleSystem ps, float inT, float outT)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, inT), new GradientAlphaKey(1f, outT), new GradientAlphaKey(0f, 1f) });
            col.color = g;
        }
    }
}
#endif
