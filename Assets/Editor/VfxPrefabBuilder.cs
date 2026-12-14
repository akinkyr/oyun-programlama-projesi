#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using MinMax = UnityEngine.ParticleSystem.MinMaxCurve;
using MinMaxGrad = UnityEngine.ParticleSystem.MinMaxGradient;

namespace BombTag.Editor
{
    /// <summary>
    /// Builds every skill / status / bomb VFX prefab (Shuriken particle systems) plus their materials.
    /// Tools ▸ Bomb Tag ▸ Rebuild VFX Prefabs. Prefabs go to Assets/Resources/VFX/ and are loaded by VfxLibrary.
    /// Re-running overwrites the prefabs; after that they're normal assets you can tweak in the Inspector.
    /// Textures come from ArtSources/VFX/gen_vfx_textures.py (Assets/VFX/Textures/).
    /// </summary>
    public static class VfxPrefabBuilder
    {
        const string TexDir = "Assets/VFX/Textures/";
        const string MatDir = "Assets/VFX/Materials/";
        const string PrefabDir = "Assets/Resources/VFX/";

        const int AlphaBlend = 0, Additive = 2;

        static Shader particleUnlit, particleLit, lit;
        static Mesh cubeMesh;

        // ---- palette ----
        static readonly Color GhostCyan = new Color(0.55f, 0.92f, 1f);
        static readonly Color GhostViolet = new Color(0.72f, 0.55f, 1f);
        static readonly Color HauntPurple = new Color(0.66f, 0.28f, 1f);
        static readonly Color HauntMagenta = new Color(1f, 0.35f, 0.85f);
        static readonly Color HauntDark = new Color(0.20f, 0.06f, 0.32f);
        static readonly Color Dust = new Color(0.62f, 0.56f, 0.50f);
        static readonly Color Ice = new Color(0.62f, 0.90f, 1f);
        static readonly Color IceDeep = new Color(0.30f, 0.65f, 1f);
        static readonly Color VortexOrange = new Color(1f, 0.52f, 0.15f);
        static readonly Color Ember = new Color(1f, 0.78f, 0.35f);
        static readonly Color Fire = new Color(1f, 0.55f, 0.15f);
        static readonly Color SmokeDark = new Color(0.13f, 0.12f, 0.13f);
        static readonly Color StarYellow = new Color(1f, 0.92f, 0.45f);

        // ---- materials (filled by BuildMaterials) ----
        static Material mGlow, mSpark, mRing, mStar, mSnow, mSwirlAdd, mWisp, mFireAdd, mTrail;
        static Material mSmoke, mShard, mSwirlAlpha, mGlowAlpha, mDebris, mBrick, mRock, mDecalAdd, mDecalAlpha;

        [MenuItem("Tools/Bomb Tag/Rebuild VFX Prefabs")]
        public static void Build()
        {
            particleUnlit = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            particleLit = Shader.Find("Universal Render Pipeline/Particles/Lit");
            lit = Shader.Find("Universal Render Pipeline/Lit");
            cubeMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

            Directory.CreateDirectory(MatDir);
            Directory.CreateDirectory(PrefabDir);
            ConfigureTextures();
            BuildMaterials();

            Save(GhostCast()); Save(GhostLoop()); Save(GhostEnd());
            Save(HauntProjectile()); Save(HauntImpact());
            Save(LurchStart()); Save(LurchLoop()); Save(LurchEnd());
            Save(WallBlock()); Save(WallProjectile()); Save(WallRise()); Save(WallCrumble());
            Save(SlowSlam()); Save(VortexLoop());
            Save(StatusSlow()); Save(StatusStun()); Save(StatusBlind());
            Save(TagHit()); Save(BombExplosion());

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[VfxPrefabBuilder] Rebuilt VFX prefabs in " + PrefabDir);
        }

        // =====================================================================
        // Assets
        // =====================================================================

        static void ConfigureTextures()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TexDir.TrimEnd('/') }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                bool brick = path.EndsWith("brick_wall.png");
                ti.textureType = TextureImporterType.Default;
                ti.alphaIsTransparency = !brick;
                ti.wrapMode = brick ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                ti.mipmapEnabled = true;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
        }

        static Texture2D Tex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + name + ".png");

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

        static Material ParticleMat(string name, string tex, int blend)
        {
            var m = LoadOrCreate(name, particleUnlit);
            m.SetTexture("_BaseMap", tex != null ? Tex(tex) : null);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", blend);
            m.SetFloat("_Cull", 0f);
            m.SetFloat("_SoftParticlesEnabled", 0f);
            UnityEditor.BaseShaderGUI.SetupMaterialBlendMode(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Transparent URP Unlit material for mesh decals (tinted per renderer via _BaseColor).</summary>
        static Material DecalMat(string name, int blend)
        {
            var m = LoadOrCreate(name, Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetTexture("_BaseMap", Tex("swirl"));
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", blend);
            m.SetFloat("_Cull", 0f);
            UnityEditor.BaseShaderGUI.SetupMaterialBlendMode(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A flat spinning quad on the ground, faded in/out by VfxSpinFade.</summary>
        static void SpinDecal(GameObject parent, string name, Material mat, float diameter, float height,
            Color color, float degreesPerSecond)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = name;
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(parent.transform, false);
            q.transform.localPosition = new Vector3(0f, height, 0f);
            q.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            q.transform.localScale = new Vector3(diameter, diameter, 1f);
            var r = q.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            var f = q.AddComponent<BombTag.Game.VfxSpinFade>();
            f.color = color;
            f.degreesPerSecond = degreesPerSecond;
        }

        static void BuildMaterials()
        {
            mGlow = ParticleMat("VFX_Glow_Add", "glow", Additive);
            mSpark = ParticleMat("VFX_Spark_Add", "spark", Additive);
            mRing = ParticleMat("VFX_Ring_Add", "ring", Additive);
            mStar = ParticleMat("VFX_Star_Add", "star", Additive);
            mSnow = ParticleMat("VFX_Snowflake_Add", "snowflake", Additive);
            mSwirlAdd = ParticleMat("VFX_Swirl_Add", "swirl", Additive);
            mWisp = ParticleMat("VFX_Wisp_Add", "wisp", Additive);
            mFireAdd = ParticleMat("VFX_Fire_Add", "smoke", Additive);
            mTrail = ParticleMat("VFX_Trail_Add", "glow", Additive);
            mSmoke = ParticleMat("VFX_Smoke_Alpha", "smoke", AlphaBlend);
            mShard = ParticleMat("VFX_Shard_Alpha", "shard", AlphaBlend);
            mSwirlAlpha = ParticleMat("VFX_Swirl_Alpha", "swirl", AlphaBlend);
            mGlowAlpha = ParticleMat("VFX_Glow_Alpha", "glow", AlphaBlend);

            mDecalAdd = DecalMat("VFX_SwirlDecal_Add", Additive);
            mDecalAlpha = DecalMat("VFX_SwirlDecal_Alpha", AlphaBlend);

            mDebris = LoadOrCreate("VFX_Debris_Lit", particleLit);
            mDebris.SetFloat("_Surface", 0f);
            mDebris.SetColor("_BaseColor", Color.white);
            UnityEditor.BaseShaderGUI.SetupMaterialBlendMode(mDebris);
            EditorUtility.SetDirty(mDebris);

            mBrick = LoadOrCreate("Wall_Brick", lit);
            mBrick.SetTexture("_BaseMap", Tex("brick_wall"));
            mBrick.SetColor("_BaseColor", Color.white);
            mBrick.SetFloat("_Smoothness", 0.12f);
            EditorUtility.SetDirty(mBrick);

            mRock = LoadOrCreate("Wall_Rock", lit);
            mRock.SetColor("_BaseColor", new Color(0.55f, 0.36f, 0.26f));
            mRock.SetFloat("_Smoothness", 0.1f);
            EditorUtility.SetDirty(mRock);
        }

        static void Save(GameObject go)
        {
            PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + go.name + ".prefab");
            Object.DestroyImmediate(go);
        }

        // =====================================================================
        // Particle helpers
        // =====================================================================

        static GameObject Root(string name) => new GameObject(name);

        static ParticleSystem Sys(GameObject parent, string name, Material mat, float duration, bool loop,
            Vector3 localPos = default, bool worldSpace = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = localPos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = duration;
            main.loop = loop;
            main.playOnAwake = true;
            main.simulationSpace = worldSpace ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startSpeed = 0f;
            main.startLifetime = 1f;
            main.startSize = 1f;
            main.maxParticles = 300;

            var em = ps.emission;
            em.rateOverTime = 0f;

            var sh = ps.shape;
            sh.enabled = false;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortingFudge = 0f;
            return ps;
        }

        static void Burst(ParticleSystem ps, int count, float time = 0f)
        {
            var em = ps.emission;
            em.SetBursts(new[] { new ParticleSystem.Burst(time, (short)count) });
        }

        static void Rate(ParticleSystem ps, float perSecond, float perMeter = 0f)
        {
            var em = ps.emission;
            em.rateOverTime = perSecond;
            em.rateOverDistance = perMeter;
        }

        static void Life(ParticleSystem ps, float a, float b) { var m = ps.main; m.startLifetime = new MinMax(a, b); }
        static void Size(ParticleSystem ps, float a, float b) { var m = ps.main; m.startSize = new MinMax(a, b); }
        static void Speed(ParticleSystem ps, float a, float b) { var m = ps.main; m.startSpeed = new MinMax(a, b); }
        static void Gravity(ParticleSystem ps, float g) { var m = ps.main; m.gravityModifier = g; }
        static void Col(ParticleSystem ps, Color a) { var m = ps.main; m.startColor = a; }
        static void Col(ParticleSystem ps, Color a, Color b) { var m = ps.main; m.startColor = new MinMaxGrad(a, b); }
        static void RandomRotation(ParticleSystem ps) { var m = ps.main; m.startRotation = new MinMax(0f, Mathf.PI * 2f); }

        /// <summary>Colour over lifetime: tint c0 → c1, alpha fades in by `inT` and out from `outT` to 1.</summary>
        static void Fade(ParticleSystem ps, Color c0, Color c1, float inT = 0.08f, float outT = 0.6f, float peak = 1f)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(c0, 0f), new GradientColorKey(c1, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peak, inT), new GradientAlphaKey(peak, outT), new GradientAlphaKey(0f, 1f) });
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = new MinMaxGrad(g);
        }

        static void Fade(ParticleSystem ps, float inT = 0.08f, float outT = 0.6f) => Fade(ps, Color.white, Color.white, inT, outT);

        static void Grow(ParticleSystem ps, float from, float to, float exp = 1f)
        {
            var curve = new AnimationCurve();
            for (int i = 0; i <= 6; i++)
            {
                float t = i / 6f;
                curve.AddKey(t, Mathf.Lerp(from, to, 1f - Mathf.Pow(1f - t, exp)));
            }
            var s = ps.sizeOverLifetime;
            s.enabled = true;
            s.size = new MinMax(1f, curve);
        }

        static void Spin(ParticleSystem ps, float degA, float degB)
        {
            var r = ps.rotationOverLifetime;
            r.enabled = true;
            r.z = new MinMax(degA * Mathf.Deg2Rad, degB * Mathf.Deg2Rad);
        }

        static void Drag(ParticleSystem ps, float dampen)
        {
            var l = ps.limitVelocityOverLifetime;
            l.enabled = true;
            l.limit = 0f;
            l.dampen = dampen;
        }

        static void Noise(ParticleSystem ps, float strength, float frequency)
        {
            var n = ps.noise;
            n.enabled = true;
            n.strength = strength;
            n.frequency = frequency;
            n.scrollSpeed = 0.6f;
            n.damping = true;
        }

        static void Orbit(ParticleSystem ps, float orbitalY, float radial, float up = 0f)
        {
            var v = ps.velocityOverLifetime;
            v.enabled = true;
            v.space = ParticleSystemSimulationSpace.Local;
            v.x = new MinMax(0f); v.y = new MinMax(up); v.z = new MinMax(0f);
            v.orbitalX = new MinMax(0f); v.orbitalY = new MinMax(orbitalY); v.orbitalZ = new MinMax(0f);
            v.radial = new MinMax(radial);
        }

        static void Shape(ParticleSystem ps, ParticleSystemShapeType type, float radius, Vector3 rotation = default,
            float thickness = 1f, float angle = 25f, Vector3 scale = default)
        {
            var s = ps.shape;
            s.enabled = true;
            s.shapeType = type;
            s.radius = radius;
            s.radiusThickness = thickness;
            s.angle = angle;
            s.rotation = rotation;
            if (scale != default) s.scale = scale;
        }

        static void Flat(ParticleSystem ps)
        {
            ps.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        }

        static void Stretch(ParticleSystem ps, float length, float velocityScale)
        {
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = length;
            r.velocityScale = velocityScale;
        }

        static void Flipbook(ParticleSystem ps)
        {
            var t = ps.textureSheetAnimation;
            t.enabled = true;
            t.mode = ParticleSystemAnimationMode.Grid;
            t.numTilesX = 2;
            t.numTilesY = 2;
            t.animation = ParticleSystemAnimationType.WholeSheet;
            t.frameOverTime = new MinMax(0f);
            t.startFrame = new MinMax(0f, 3.99f);
        }

        static void MeshDebris(ParticleSystem ps, GameObject root, float bounce, bool collideWithFloor = true)
        {
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = cubeMesh;
            r.sharedMaterial = mDebris;
            r.shadowCastingMode = ShadowCastingMode.On;
            var main = ps.main;
            main.startRotation3D = true;
            main.startRotationX = new MinMax(0f, Mathf.PI * 2f);
            main.startRotationY = new MinMax(0f, Mathf.PI * 2f);
            main.startRotationZ = new MinMax(0f, Mathf.PI * 2f);
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            rot.x = new MinMax(-6f, 6f); rot.y = new MinMax(-6f, 6f); rot.z = new MinMax(-6f, 6f);

            if (!collideWithFloor) return;
            // Bounce off the floor (y = 0 in the prefab's space).
            var ground = root.transform.Find("Ground");
            if (ground == null)
            {
                ground = new GameObject("Ground").transform;
                ground.SetParent(root.transform, false);
            }
            var c = ps.collision;
            c.enabled = true;
            c.type = ParticleSystemCollisionType.Planes;
            c.SetPlane(0, ground);
            c.bounce = bounce;
            c.dampen = 0.45f;
            c.lifetimeLoss = 0f;
        }

        // =====================================================================
        // GHAST
        // =====================================================================

        /// <summary>Ghost cast: spectral smoke burst, ring shockwave, twinkles.</summary>
        static GameObject GhostCast()
        {
            var root = Root("Ghost_Cast");
            var smoke = Sys(root, "SpectralSmoke", mSmoke, 0.6f, false, new Vector3(0f, 0.9f, 0f));
            Burst(smoke, 14); Life(smoke, 0.6f, 0.9f); Size(smoke, 0.9f, 1.5f); Speed(smoke, 1.2f, 2.6f);
            Shape(smoke, ParticleSystemShapeType.Sphere, 0.4f); Drag(smoke, 0.25f); RandomRotation(smoke); Spin(smoke, -60f, 60f);
            Col(smoke, new Color(GhostCyan.r, GhostCyan.g, GhostCyan.b, 0.55f), new Color(GhostViolet.r, GhostViolet.g, GhostViolet.b, 0.55f));
            Fade(smoke, 0.05f, 0.35f); Grow(smoke, 0.6f, 1.6f, 2f); Flipbook(smoke);

            var glow = Sys(root, "Flash", mGlow, 0.3f, false, new Vector3(0f, 1f, 0f));
            Burst(glow, 1); Life(glow, 0.25f, 0.25f); Size(glow, 3.2f, 3.2f); Col(glow, GhostCyan); Fade(glow, 0f, 0.1f); Grow(glow, 0.4f, 1f, 3f);

            var ring = Sys(root, "Shockwave", mRing, 0.4f, false, new Vector3(0f, 0.08f, 0f));
            Burst(ring, 1); Life(ring, 0.4f, 0.4f); Size(ring, 4f, 4f); Col(ring, GhostCyan); Flat(ring);
            Fade(ring, 0f, 0.2f); Grow(ring, 0.15f, 1f, 3f);

            var stars = Sys(root, "Twinkles", mStar, 0.5f, false, new Vector3(0f, 1f, 0f));
            Burst(stars, 14); Life(stars, 0.4f, 0.8f); Size(stars, 0.15f, 0.35f); Speed(stars, 1.5f, 3.5f);
            Shape(stars, ParticleSystemShapeType.Sphere, 0.5f); Drag(stars, 0.2f); Col(stars, Color.white, GhostCyan); Fade(stars, 0f, 0.4f);
            return root;
        }

        /// <summary>Ghost active (looping, parented to the character): trailing wisps and rising motes.</summary>
        static GameObject GhostLoop()
        {
            var root = Root("Ghost_Loop");
            var wisps = Sys(root, "Wisps", mWisp, 1f, true, new Vector3(0f, 0.9f, 0f));
            Rate(wisps, 10f, 5f); Life(wisps, 0.5f, 0.8f); Size(wisps, 0.7f, 1.2f); Speed(wisps, 0.2f, 0.6f);
            Shape(wisps, ParticleSystemShapeType.Sphere, 0.35f); RandomRotation(wisps); Spin(wisps, -90f, 90f);
            Col(wisps, new Color(GhostCyan.r, GhostCyan.g, GhostCyan.b, 0.6f), new Color(GhostViolet.r, GhostViolet.g, GhostViolet.b, 0.6f));
            Fade(wisps, 0.15f, 0.4f); Grow(wisps, 0.7f, 1.3f); Noise(wisps, 0.5f, 1.2f);

            var motes = Sys(root, "Motes", mGlow, 1f, true, new Vector3(0f, 0.5f, 0f));
            Rate(motes, 22f); Life(motes, 0.6f, 1.1f); Size(motes, 0.08f, 0.18f); Speed(motes, 0.6f, 1.4f);
            Shape(motes, ParticleSystemShapeType.Circle, 0.45f, new Vector3(-90f, 0f, 0f));
            var v = motes.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World;
            v.x = new MinMax(0f); v.y = new MinMax(1.2f); v.z = new MinMax(0f);
            Col(motes, Color.white, GhostCyan); Fade(motes, 0.1f, 0.5f);

            var aura = Sys(root, "FootGlow", mRing, 1f, true, new Vector3(0f, 0.05f, 0f), worldSpace: false);
            Rate(aura, 3f); Life(aura, 0.7f, 0.7f); Size(aura, 1.6f, 1.6f); Col(aura, new Color(GhostCyan.r, GhostCyan.g, GhostCyan.b, 0.7f));
            Flat(aura); Fade(aura, 0.2f, 0.5f); Grow(aura, 0.6f, 1.1f);
            return root;
        }

        /// <summary>Ghost ending: a small puff.</summary>
        static GameObject GhostEnd()
        {
            var root = Root("Ghost_End");
            var smoke = Sys(root, "Poof", mSmoke, 0.4f, false, new Vector3(0f, 0.9f, 0f));
            Burst(smoke, 7); Life(smoke, 0.4f, 0.6f); Size(smoke, 0.6f, 1f); Speed(smoke, 0.8f, 1.6f);
            Shape(smoke, ParticleSystemShapeType.Sphere, 0.3f); Drag(smoke, 0.3f); RandomRotation(smoke);
            Col(smoke, new Color(GhostCyan.r, GhostCyan.g, GhostCyan.b, 0.45f)); Fade(smoke, 0.05f, 0.3f); Grow(smoke, 0.7f, 1.4f, 2f); Flipbook(smoke);

            var stars = Sys(root, "Twinkles", mStar, 0.4f, false, new Vector3(0f, 1f, 0f));
            Burst(stars, 6); Life(stars, 0.3f, 0.5f); Size(stars, 0.12f, 0.25f); Speed(stars, 1f, 2f);
            Shape(stars, ParticleSystemShapeType.Sphere, 0.3f); Col(stars, GhostCyan); Fade(stars, 0f, 0.4f);
            return root;
        }

        /// <summary>Haunt orb (looping, moved by code): hot core, halo, spiralling motes and a ribbon trail.</summary>
        static GameObject HauntProjectile()
        {
            var root = Root("Haunt_Projectile");
            var core = Sys(root, "Core", mGlow, 1f, true, worldSpace: false);
            Rate(core, 40f); Life(core, 0.12f, 0.16f); Size(core, 0.55f, 0.75f); Col(core, Color.white, HauntMagenta); Fade(core, 0f, 0.5f);

            var halo = Sys(root, "Halo", mGlow, 1f, true, worldSpace: false);
            Rate(halo, 20f); Life(halo, 0.2f, 0.25f); Size(halo, 1.5f, 1.9f); Col(halo, new Color(HauntPurple.r, HauntPurple.g, HauntPurple.b, 0.6f)); Fade(halo, 0f, 0.4f);

            var motes = Sys(root, "Motes", mGlow, 1f, true);
            Rate(motes, 0f, 30f); Life(motes, 0.3f, 0.5f); Size(motes, 0.1f, 0.25f); Speed(motes, 0.3f, 0.8f);
            Shape(motes, ParticleSystemShapeType.Sphere, 0.25f); Col(motes, HauntMagenta, HauntPurple); Fade(motes, 0f, 0.4f); Noise(motes, 1f, 2f);

            var smoke = Sys(root, "DarkWake", mSmoke, 1f, true);
            Rate(smoke, 0f, 9f); Life(smoke, 0.35f, 0.5f); Size(smoke, 0.5f, 0.8f); RandomRotation(smoke); Spin(smoke, -120f, 120f);
            Col(smoke, new Color(HauntDark.r, HauntDark.g, HauntDark.b, 0.6f)); Fade(smoke, 0.1f, 0.3f); Grow(smoke, 1f, 1.6f); Flipbook(smoke);

            var trailGo = new GameObject("Ribbon");
            trailGo.transform.SetParent(root.transform, false);
            var trail = trailGo.AddComponent<TrailRenderer>();
            trail.sharedMaterial = mTrail;
            trail.time = 0.22f;
            trail.minVertexDistance = 0.05f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(1f, 0f));
            var tg = new Gradient();
            tg.SetKeys(new[] { new GradientColorKey(HauntMagenta, 0f), new GradientColorKey(HauntPurple, 1f) },
                       new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = tg;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.alignment = LineAlignment.View;
            return root;
        }

        /// <summary>Haunt burst (3u): dark smoke cloud, magenta sparks, ground ring, flash.</summary>
        static GameObject HauntImpact()
        {
            var root = Root("Haunt_Impact");
            var flash = Sys(root, "Flash", mGlow, 0.2f, false, new Vector3(0f, 0.9f, 0f));
            Burst(flash, 1); Life(flash, 0.2f, 0.2f); Size(flash, 5f, 5f); Col(flash, HauntMagenta); Fade(flash, 0f, 0.15f); Grow(flash, 0.3f, 1f, 3f);

            var smoke = Sys(root, "CurseCloud", mSmoke, 0.6f, false, new Vector3(0f, 0.8f, 0f));
            Burst(smoke, 18); Life(smoke, 0.8f, 1.2f); Size(smoke, 1.2f, 1.9f); Speed(smoke, 2.5f, 4.5f);
            Shape(smoke, ParticleSystemShapeType.Sphere, 0.4f); Drag(smoke, 0.18f); RandomRotation(smoke); Spin(smoke, -80f, 80f);
            Col(smoke, new Color(HauntDark.r, HauntDark.g, HauntDark.b, 0.85f), new Color(HauntPurple.r * 0.6f, HauntPurple.g * 0.6f, HauntPurple.b * 0.6f, 0.85f));
            Fade(smoke, 0.03f, 0.45f); Grow(smoke, 0.6f, 1.8f, 2f); Flipbook(smoke);

            var glowSmoke = Sys(root, "CurseGlow", mFireAdd, 0.4f, false, new Vector3(0f, 0.8f, 0f));
            Burst(glowSmoke, 10); Life(glowSmoke, 0.4f, 0.6f); Size(glowSmoke, 1f, 1.6f); Speed(glowSmoke, 2f, 4f);
            Shape(glowSmoke, ParticleSystemShapeType.Sphere, 0.3f); Drag(glowSmoke, 0.2f); RandomRotation(glowSmoke);
            Col(glowSmoke, HauntPurple, HauntMagenta); Fade(glowSmoke, 0f, 0.3f); Grow(glowSmoke, 0.5f, 1.5f, 2f); Flipbook(glowSmoke);

            var sparks = Sys(root, "Sparks", mSpark, 0.3f, false, new Vector3(0f, 0.9f, 0f));
            Burst(sparks, 30); Life(sparks, 0.3f, 0.55f); Size(sparks, 0.15f, 0.3f); Speed(sparks, 6f, 11f);
            Shape(sparks, ParticleSystemShapeType.Sphere, 0.2f); Drag(sparks, 0.12f); Stretch(sparks, 1f, 0.12f);
            Col(sparks, Color.white, HauntMagenta); Fade(sparks, 0f, 0.5f);

            var ring = Sys(root, "GroundRing", mRing, 0.5f, false, new Vector3(0f, 0.06f, 0f));
            Burst(ring, 1); Life(ring, 0.5f, 0.5f); Size(ring, 6.5f, 6.5f); Col(ring, HauntPurple); Flat(ring);
            Fade(ring, 0f, 0.3f); Grow(ring, 0.1f, 1f, 3f);
            return root;
        }

        /// <summary>Lurch start: ground dust kicked backward plus a small ring.</summary>
        static GameObject LurchStart()
        {
            var root = Root("Lurch_Start");
            var dust = Sys(root, "DustKick", mSmoke, 0.3f, false, new Vector3(0f, 0.2f, 0f));
            Burst(dust, 12); Life(dust, 0.45f, 0.75f); Size(dust, 0.6f, 1.1f); Speed(dust, 2f, 4f);
            Shape(dust, ParticleSystemShapeType.Cone, 0.25f, new Vector3(0f, 180f, 0f), 1f, 40f); Drag(dust, 0.25f); RandomRotation(dust);
            Col(dust, new Color(Dust.r, Dust.g, Dust.b, 0.7f)); Fade(dust, 0.03f, 0.4f); Grow(dust, 0.6f, 1.6f, 2f); Flipbook(dust);

            var ring = Sys(root, "Ring", mRing, 0.3f, false, new Vector3(0f, 0.06f, 0f));
            Burst(ring, 1); Life(ring, 0.3f, 0.3f); Size(ring, 2.4f, 2.4f); Col(ring, GhostCyan); Flat(ring); Fade(ring, 0f, 0.2f); Grow(ring, 0.2f, 1f, 3f);
            return root;
        }

        /// <summary>Lurch dash (looping while dashing): speed streaks and a cyan afterimage.</summary>
        static GameObject LurchLoop()
        {
            var root = Root("Lurch_Loop");
            var streaks = Sys(root, "Streaks", mSpark, 1f, true, new Vector3(0f, 0.9f, 0f));
            Rate(streaks, 0f, 14f); Life(streaks, 0.18f, 0.3f); Size(streaks, 0.12f, 0.22f);
            Shape(streaks, ParticleSystemShapeType.Box, 0f, scale: new Vector3(0.9f, 1.4f, 0.3f));
            var iv = streaks.inheritVelocity; iv.enabled = true; iv.mode = ParticleSystemInheritVelocityMode.Initial; iv.curve = new MinMax(0.45f);
            Stretch(streaks, 2.5f, 0.18f); Col(streaks, Color.white, GhostCyan); Fade(streaks, 0f, 0.5f);

            var after = Sys(root, "Afterimage", mGlow, 1f, true, new Vector3(0f, 0.9f, 0f));
            Rate(after, 0f, 10f); Life(after, 0.22f, 0.3f); Size(after, 1.6f, 2f);
            Col(after, new Color(GhostCyan.r, GhostCyan.g, GhostCyan.b, 0.45f)); Fade(after, 0f, 0.3f); Grow(after, 1f, 0.6f);

            var dust = Sys(root, "FootDust", mSmoke, 1f, true, new Vector3(0f, 0.15f, 0f));
            Rate(dust, 0f, 4f); Life(dust, 0.4f, 0.6f); Size(dust, 0.5f, 0.8f); RandomRotation(dust);
            Col(dust, new Color(Dust.r, Dust.g, Dust.b, 0.5f)); Fade(dust, 0.05f, 0.4f); Grow(dust, 0.8f, 1.6f); Flipbook(dust);
            return root;
        }

        /// <summary>Lurch end: landing dust ring.</summary>
        static GameObject LurchEnd()
        {
            var root = Root("Lurch_End");
            var dust = Sys(root, "LandingDust", mSmoke, 0.3f, false, new Vector3(0f, 0.15f, 0f));
            Burst(dust, 14); Life(dust, 0.5f, 0.8f); Size(dust, 0.6f, 1f); Speed(dust, 2.5f, 4f);
            Shape(dust, ParticleSystemShapeType.Circle, 0.3f, new Vector3(-90f, 0f, 0f), 0f); Drag(dust, 0.3f); RandomRotation(dust);
            Col(dust, new Color(Dust.r, Dust.g, Dust.b, 0.7f)); Fade(dust, 0.03f, 0.4f); Grow(dust, 0.6f, 1.5f, 2f); Flipbook(dust);
            return root;
        }

        // =====================================================================
        // WHELM
        // =====================================================================

        /// <summary>The barrier itself: a brick-textured lit block. Code scales it to the wall's size and animates it.</summary>
        static GameObject WallBlock()
        {
            var root = GameObject.CreatePrimitive(PrimitiveType.Cube);
            root.name = "Wall_Block";
            Object.DestroyImmediate(root.GetComponent<Collider>());
            var r = root.GetComponent<MeshRenderer>();
            r.sharedMaterial = mBrick;
            r.shadowCastingMode = ShadowCastingMode.On;
            return root;
        }

        /// <summary>Wall projectile: a tumbling rock (child "Rock", spun by code) leaving a dust trail.</summary>
        static GameObject WallProjectile()
        {
            var root = Root("Wall_Projectile");
            var rock = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rock.name = "Rock";
            Object.DestroyImmediate(rock.GetComponent<Collider>());
            rock.transform.SetParent(root.transform, false);
            rock.transform.localScale = new Vector3(0.42f, 0.34f, 0.38f);
            rock.GetComponent<MeshRenderer>().sharedMaterial = mRock;

            var dust = Sys(root, "DustTrail", mSmoke, 1f, true);
            Rate(dust, 0f, 10f); Life(dust, 0.35f, 0.55f); Size(dust, 0.35f, 0.6f); RandomRotation(dust);
            Col(dust, new Color(Dust.r, Dust.g, Dust.b, 0.65f)); Fade(dust, 0.05f, 0.3f); Grow(dust, 0.8f, 1.6f); Flipbook(dust);

            var bits = Sys(root, "Pebbles", mDebris, 1f, true);
            Rate(bits, 0f, 4f); Life(bits, 0.4f, 0.6f); Size(bits, 0.05f, 0.1f); Gravity(bits, 1.5f); Speed(bits, 0.5f, 1.2f);
            Shape(bits, ParticleSystemShapeType.Sphere, 0.15f); Col(bits, new Color(0.5f, 0.35f, 0.26f));
            MeshDebris(bits, root, 0.2f, collideWithFloor: false);
            return root;
        }

        /// <summary>Wall rising (one-shot, rotated so local X runs along the wall): dust wave and flying chunks.</summary>
        static GameObject WallRise()
        {
            var root = Root("Wall_Rise");
            var dust = Sys(root, "DustWave", mSmoke, 0.3f, false, new Vector3(0f, 0.3f, 0f));
            Burst(dust, 24); Life(dust, 0.6f, 1f); Size(dust, 0.8f, 1.4f); Speed(dust, 1.5f, 3f);
            Shape(dust, ParticleSystemShapeType.Box, 0f, scale: new Vector3(5f, 0.2f, 0.6f));
            Drag(dust, 0.25f); RandomRotation(dust); Spin(dust, -40f, 40f);
            Col(dust, new Color(Dust.r, Dust.g, Dust.b, 0.75f)); Fade(dust, 0.03f, 0.4f); Grow(dust, 0.6f, 1.8f, 2f); Flipbook(dust);

            var chunks = Sys(root, "Chunks", mDebris, 0.2f, false, new Vector3(0f, 0.4f, 0f));
            Burst(chunks, 16); Life(chunks, 0.9f, 1.3f); Size(chunks, 0.1f, 0.25f); Speed(chunks, 3f, 6f); Gravity(chunks, 2.2f);
            Shape(chunks, ParticleSystemShapeType.Box, 0f, new Vector3(-90f, 0f, 0f), scale: new Vector3(5f, 0.5f, 0.2f));
            var s = chunks.shape; s.randomDirectionAmount = 0.35f;
            Col(chunks, new Color(0.72f, 0.36f, 0.24f), new Color(0.55f, 0.45f, 0.38f));
            MeshDebris(chunks, root, 0.35f);
            return root;
        }

        /// <summary>Wall expiry (one-shot, same orientation as Wall_Rise): crumbling bricks and dust.</summary>
        static GameObject WallCrumble()
        {
            var root = Root("Wall_Crumble");
            var chunks = Sys(root, "FallingBricks", mDebris, 0.4f, false, new Vector3(0f, 0.9f, 0f));
            Rate(chunks, 60f); Life(chunks, 0.9f, 1.3f); Size(chunks, 0.15f, 0.32f); Speed(chunks, 0.3f, 1.5f); Gravity(chunks, 2f);
            Shape(chunks, ParticleSystemShapeType.Box, 0f, scale: new Vector3(5f, 1.6f, 0.5f));
            Col(chunks, new Color(0.72f, 0.36f, 0.24f), new Color(0.8f, 0.74f, 0.62f));
            MeshDebris(chunks, root, 0.25f);

            var dust = Sys(root, "Dust", mSmoke, 0.4f, false, new Vector3(0f, 0.5f, 0f));
            Rate(dust, 45f); Life(dust, 0.7f, 1.1f); Size(dust, 0.8f, 1.4f); Speed(dust, 0.4f, 1.2f);
            Shape(dust, ParticleSystemShapeType.Box, 0f, scale: new Vector3(5f, 1f, 0.6f)); RandomRotation(dust);
            Col(dust, new Color(Dust.r, Dust.g, Dust.b, 0.6f)); Fade(dust, 0.05f, 0.4f); Grow(dust, 0.7f, 1.7f, 2f); Flipbook(dust);
            return root;
        }

        /// <summary>Slow ground slam (4u): shockwave rings, ice shards, frost mist, snowflakes.</summary>
        static GameObject SlowSlam()
        {
            var root = Root("Slow_Slam");
            var flash = Sys(root, "GroundFlash", mGlow, 0.2f, false, new Vector3(0f, 0.05f, 0f));
            Burst(flash, 1); Life(flash, 0.25f, 0.25f); Size(flash, 4.5f, 4.5f); Col(flash, Ice); Flat(flash); Fade(flash, 0f, 0.1f);

            var ring = Sys(root, "Shockwave", mRing, 0.4f, false, new Vector3(0f, 0.07f, 0f));
            Burst(ring, 1); Life(ring, 0.35f, 0.35f); Size(ring, 8.6f, 8.6f); Col(ring, Ice); Flat(ring); Fade(ring, 0f, 0.4f); Grow(ring, 0.1f, 1f, 2.5f);

            var ring2 = Sys(root, "Shockwave2", mRing, 0.4f, false, new Vector3(0f, 0.06f, 0f));
            Burst(ring2, 1, 0.08f); Life(ring2, 0.45f, 0.45f); Size(ring2, 7f, 7f); Col(ring2, IceDeep); Flat(ring2); Fade(ring2, 0f, 0.3f); Grow(ring2, 0.1f, 1f, 2f);

            var shards = Sys(root, "IceShards", mShard, 0.2f, false, new Vector3(0f, 0.15f, 0f));
            Burst(shards, 26); Life(shards, 0.45f, 0.7f); Size(shards, 0.35f, 0.7f); Speed(shards, 5f, 9f); Gravity(shards, 2f);
            Shape(shards, ParticleSystemShapeType.Cone, 0.4f, new Vector3(-90f, 0f, 0f), 1f, 65f);
            Stretch(shards, 1.6f, 0f); Col(shards, Color.white, Ice); Fade(shards, 0f, 0.6f);

            var mist = Sys(root, "FrostMist", mSmoke, 0.3f, false, new Vector3(0f, 0.25f, 0f));
            Burst(mist, 20); Life(mist, 0.8f, 1.3f); Size(mist, 1f, 1.8f); Speed(mist, 3f, 5.5f);
            Shape(mist, ParticleSystemShapeType.Circle, 0.4f, new Vector3(-90f, 0f, 0f), 0f); Drag(mist, 0.3f); RandomRotation(mist);
            Col(mist, new Color(0.85f, 0.95f, 1f, 0.55f)); Fade(mist, 0.05f, 0.4f); Grow(mist, 0.6f, 1.8f, 2f); Flipbook(mist);

            var flakes = Sys(root, "Snowflakes", mSnow, 0.3f, false, new Vector3(0f, 0.5f, 0f));
            Burst(flakes, 22); Life(flakes, 0.8f, 1.4f); Size(flakes, 0.15f, 0.3f); Speed(flakes, 1.5f, 4f); Gravity(flakes, 0.25f);
            Shape(flakes, ParticleSystemShapeType.Hemisphere, 1f); RandomRotation(flakes); Spin(flakes, -180f, 180f); Drag(flakes, 0.2f);
            Col(flakes, Color.white, Ice); Fade(flakes, 0f, 0.6f);
            return root;
        }

        /// <summary>Vortex aura (looping, parented to the caster, 4u): rotating ground swirl, inward-collapsing rings,
        /// dust and embers spiralling in.</summary>
        static GameObject VortexLoop()
        {
            var root = Root("Vortex_Loop");
            // Two spinning decals (dark undertow + glowing arms) keep the spiral arms crisp.
            SpinDecal(root, "SwirlShadow", mDecalAlpha, 8.4f, 0.04f, new Color(0.22f, 0.07f, 0.03f, 0.55f), -150f);
            SpinDecal(root, "SwirlGlow", mDecalAdd, 7.8f, 0.06f, new Color(1f, 0.5f, 0.15f, 0.38f), -240f);

            var rings = Sys(root, "PullRings", mRing, 1f, true, new Vector3(0f, 0.08f, 0f), worldSpace: false);
            Rate(rings, 2.5f); Life(rings, 0.6f, 0.6f); Size(rings, 8.4f, 8.4f); Col(rings, Ember); Flat(rings);
            Fade(rings, 0.15f, 0.6f); Grow(rings, 1f, 0.25f, 1.5f);

            var dust = Sys(root, "InwardDust", mSmoke, 1f, true, new Vector3(0f, 0.25f, 0f), worldSpace: false);
            Rate(dust, 22f); Life(dust, 0.9f, 1.1f); Size(dust, 0.4f, 0.8f); RandomRotation(dust);
            Shape(dust, ParticleSystemShapeType.Circle, 4f, new Vector3(-90f, 0f, 0f), 0f); Orbit(dust, 3.2f, -3.4f, 0.3f);
            Col(dust, new Color(0.55f, 0.4f, 0.3f, 0.6f)); Fade(dust, 0.2f, 0.6f); Grow(dust, 1f, 0.5f); Flipbook(dust);

            var embers = Sys(root, "Embers", mGlow, 1f, true, new Vector3(0f, 0.4f, 0f), worldSpace: false);
            Rate(embers, 30f); Life(embers, 0.8f, 1.1f); Size(embers, 0.1f, 0.22f);
            Shape(embers, ParticleSystemShapeType.Circle, 4f, new Vector3(-90f, 0f, 0f), 0.15f); Orbit(embers, 4f, -3.8f, 0.6f);
            Col(embers, Ember, VortexOrange); Fade(embers, 0.15f, 0.7f);
            return root;
        }

        // =====================================================================
        // STATUS EFFECTS (looping, parented to the character)
        // =====================================================================

        static GameObject StatusSlow()
        {
            var root = Root("Status_Slow");
            var frost = Sys(root, "FrostRing", mRing, 1f, true, new Vector3(0f, 0.05f, 0f), worldSpace: false);
            Rate(frost, 3f); Life(frost, 0.6f, 0.6f); Size(frost, 1.4f, 1.4f); Col(frost, Ice); Flat(frost); Fade(frost, 0.2f, 0.5f); Grow(frost, 1.1f, 0.8f);

            var crystals = Sys(root, "Crystals", mShard, 1f, true, new Vector3(0f, 0.1f, 0f), worldSpace: false);
            Rate(crystals, 10f); Life(crystals, 0.5f, 0.8f); Size(crystals, 0.18f, 0.32f); Speed(crystals, 0.3f, 0.7f);
            Shape(crystals, ParticleSystemShapeType.Circle, 0.5f, new Vector3(-90f, 0f, 0f), 0f);
            var v = crystals.velocityOverLifetime; v.enabled = true; v.x = new MinMax(0f); v.y = new MinMax(0.8f); v.z = new MinMax(0f);
            Col(crystals, Ice, IceDeep); Fade(crystals, 0.1f, 0.5f);

            var flakes = Sys(root, "Snow", mSnow, 1f, true, new Vector3(0f, 2.1f, 0f));
            Rate(flakes, 7f); Life(flakes, 0.9f, 1.3f); Size(flakes, 0.12f, 0.2f); Speed(flakes, 0.1f, 0.3f);
            Shape(flakes, ParticleSystemShapeType.Circle, 0.5f, new Vector3(-90f, 0f, 0f)); Gravity(flakes, 0.18f);
            RandomRotation(flakes); Spin(flakes, -120f, 120f); Col(flakes, Color.white, Ice); Fade(flakes, 0.15f, 0.7f);
            return root;
        }

        static GameObject StatusStun()
        {
            var root = Root("Status_Stun");
            var stars = Sys(root, "DizzyStars", mStar, 1f, true, new Vector3(0f, 1.95f, 0f), worldSpace: false);
            Burst(stars, 3); Life(stars, 1f, 1f); Size(stars, 0.32f, 0.32f);
            Shape(stars, ParticleSystemShapeType.Circle, 0.45f, new Vector3(-90f, 0f, 0f), 0f);
            var s = stars.shape; s.arcMode = ParticleSystemShapeMultiModeValue.BurstSpread;
            Orbit(stars, 7f, 0f); Col(stars, StarYellow); Fade(stars, 0.05f, 0.95f); Spin(stars, 180f, 180f);

            var glints = Sys(root, "Glints", mGlow, 1f, true, new Vector3(0f, 1.95f, 0f), worldSpace: false);
            Rate(glints, 12f); Life(glints, 0.3f, 0.5f); Size(glints, 0.08f, 0.14f);
            Shape(glints, ParticleSystemShapeType.Circle, 0.45f, new Vector3(-90f, 0f, 0f), 0f); Orbit(glints, 7f, 0f);
            Col(glints, StarYellow); Fade(glints, 0f, 0.4f);
            return root;
        }

        static GameObject StatusBlind()
        {
            var root = Root("Status_Blind");
            var mist = Sys(root, "CurseMist", mSmoke, 1f, true, new Vector3(0f, 1.6f, 0f), worldSpace: false);
            Rate(mist, 14f); Life(mist, 0.6f, 0.9f); Size(mist, 0.5f, 0.8f);
            Shape(mist, ParticleSystemShapeType.Circle, 0.45f, new Vector3(-90f, 0f, 0f), 0f); Orbit(mist, 5f, 0f, 0.2f); RandomRotation(mist);
            Col(mist, new Color(HauntDark.r, HauntDark.g, HauntDark.b, 0.75f), new Color(HauntPurple.r * 0.5f, HauntPurple.g * 0.5f, HauntPurple.b * 0.5f, 0.75f));
            Fade(mist, 0.2f, 0.6f); Grow(mist, 0.8f, 1.3f); Flipbook(mist);

            var motes = Sys(root, "Motes", mGlow, 1f, true, new Vector3(0f, 1.6f, 0f), worldSpace: false);
            Rate(motes, 10f); Life(motes, 0.4f, 0.7f); Size(motes, 0.08f, 0.15f);
            Shape(motes, ParticleSystemShapeType.Circle, 0.5f, new Vector3(-90f, 0f, 0f), 0f); Orbit(motes, 5f, 0f, 0.3f);
            Col(motes, HauntMagenta); Fade(motes, 0.1f, 0.5f);
            return root;
        }

        // =====================================================================
        // EXTRAS
        // =====================================================================

        /// <summary>Bomb passed: white-orange flash, spark burst, ring and a few stars.</summary>
        static GameObject TagHit()
        {
            var root = Root("Tag_Hit");
            var flash = Sys(root, "Flash", mGlow, 0.15f, false, new Vector3(0f, 1.2f, 0f));
            Burst(flash, 1); Life(flash, 0.18f, 0.18f); Size(flash, 3.2f, 3.2f); Col(flash, new Color(1f, 0.85f, 0.6f)); Fade(flash, 0f, 0.1f); Grow(flash, 0.4f, 1f, 3f);

            var sparks = Sys(root, "Sparks", mSpark, 0.2f, false, new Vector3(0f, 1.2f, 0f));
            Burst(sparks, 22); Life(sparks, 0.25f, 0.45f); Size(sparks, 0.12f, 0.22f); Speed(sparks, 5f, 9f);
            Shape(sparks, ParticleSystemShapeType.Sphere, 0.2f); Drag(sparks, 0.15f); Stretch(sparks, 1f, 0.1f);
            Col(sparks, Color.white, Fire); Fade(sparks, 0f, 0.5f);

            var ring = Sys(root, "Ring", mRing, 0.3f, false, new Vector3(0f, 0.06f, 0f));
            Burst(ring, 1); Life(ring, 0.3f, 0.3f); Size(ring, 3f, 3f); Col(ring, Fire); Flat(ring); Fade(ring, 0f, 0.2f); Grow(ring, 0.15f, 1f, 3f);

            var stars = Sys(root, "Stars", mStar, 0.2f, false, new Vector3(0f, 1.4f, 0f));
            Burst(stars, 5); Life(stars, 0.35f, 0.5f); Size(stars, 0.25f, 0.4f); Speed(stars, 1.5f, 3f);
            Shape(stars, ParticleSystemShapeType.Sphere, 0.2f); Col(stars, StarYellow); Fade(stars, 0f, 0.5f); Spin(stars, -200f, 200f);
            return root;
        }

        /// <summary>The BOOM: flash, fireball, rising dark smoke, sparks/embers, scorch ring and debris.</summary>
        static GameObject BombExplosion()
        {
            var root = Root("Bomb_Explosion");
            var flash = Sys(root, "Flash", mGlow, 0.2f, false, new Vector3(0f, 1.5f, 0f));
            Burst(flash, 1); Life(flash, 0.22f, 0.22f); Size(flash, 9f, 9f); Col(flash, new Color(1f, 0.92f, 0.7f)); Fade(flash, 0f, 0.15f); Grow(flash, 0.4f, 1f, 3f);

            var fire = Sys(root, "Fireball", mFireAdd, 0.2f, false, new Vector3(0f, 1.3f, 0f));
            Burst(fire, 24); Life(fire, 0.45f, 0.75f); Size(fire, 1.4f, 2.4f); Speed(fire, 3f, 7f);
            Shape(fire, ParticleSystemShapeType.Sphere, 0.5f); Drag(fire, 0.22f); RandomRotation(fire); Spin(fire, -90f, 90f);
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.75f), 0f), new GradientColorKey(Fire, 0.35f), new GradientColorKey(new Color(0.6f, 0.12f, 0.05f), 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.4f), new GradientAlphaKey(0f, 1f) });
            var col = fire.colorOverLifetime; col.enabled = true; col.color = new MinMaxGrad(g);
            Grow(fire, 0.5f, 1.6f, 2f); Flipbook(fire);

            var smoke = Sys(root, "Smoke", mSmoke, 0.3f, false, new Vector3(0f, 1.2f, 0f));
            Burst(smoke, 18, 0.05f); Life(smoke, 1.4f, 2.2f); Size(smoke, 1.6f, 2.6f); Speed(smoke, 1.5f, 3.5f);
            Shape(smoke, ParticleSystemShapeType.Sphere, 0.8f); Drag(smoke, 0.15f); RandomRotation(smoke); Spin(smoke, -40f, 40f);
            var v = smoke.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World;
            v.x = new MinMax(0f); v.y = new MinMax(1.2f); v.z = new MinMax(0f);
            Col(smoke, new Color(SmokeDark.r, SmokeDark.g, SmokeDark.b, 0.85f), new Color(0.25f, 0.22f, 0.22f, 0.85f));
            Fade(smoke, 0.08f, 0.5f); Grow(smoke, 0.7f, 2f, 1.5f); Flipbook(smoke);

            var sparks = Sys(root, "Sparks", mSpark, 0.2f, false, new Vector3(0f, 1.3f, 0f));
            Burst(sparks, 60); Life(sparks, 0.5f, 1.1f); Size(sparks, 0.12f, 0.25f); Speed(sparks, 8f, 15f); Gravity(sparks, 1.2f);
            Shape(sparks, ParticleSystemShapeType.Sphere, 0.3f); Drag(sparks, 0.08f); Stretch(sparks, 1f, 0.08f);
            Col(sparks, Color.white, Ember); Fade(sparks, 0f, 0.6f);

            var embers = Sys(root, "Embers", mGlow, 0.2f, false, new Vector3(0f, 1.3f, 0f));
            Burst(embers, 30); Life(embers, 1f, 1.8f); Size(embers, 0.08f, 0.16f); Speed(embers, 2f, 5f); Gravity(embers, -0.15f);
            Shape(embers, ParticleSystemShapeType.Sphere, 0.6f); Drag(embers, 0.2f); Noise(embers, 1.2f, 1.5f);
            Col(embers, Ember, Fire); Fade(embers, 0f, 0.6f);

            var ring = Sys(root, "Shockwave", mRing, 0.3f, false, new Vector3(0f, 0.07f, 0f));
            Burst(ring, 1); Life(ring, 0.45f, 0.45f); Size(ring, 11f, 11f); Col(ring, Fire); Flat(ring); Fade(ring, 0f, 0.35f); Grow(ring, 0.1f, 1f, 3f);

            var scorch = Sys(root, "Scorch", mGlowAlpha, 0.2f, false, new Vector3(0f, 0.03f, 0f));
            Burst(scorch, 1); Life(scorch, 2.5f, 2.5f); Size(scorch, 4f, 4f); Col(scorch, new Color(0.05f, 0.04f, 0.04f, 0.85f)); Flat(scorch);
            Fade(scorch, 0.02f, 0.6f);

            var debris = Sys(root, "Debris", mDebris, 0.2f, false, new Vector3(0f, 0.8f, 0f));
            Burst(debris, 14); Life(debris, 1f, 1.5f); Size(debris, 0.08f, 0.2f); Speed(debris, 4f, 8f); Gravity(debris, 2.2f);
            Shape(debris, ParticleSystemShapeType.Hemisphere, 0.4f); Col(debris, new Color(0.18f, 0.16f, 0.2f));
            MeshDebris(debris, root, 0.3f);
            return root;
        }
    }
}
#endif
