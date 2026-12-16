using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using BombTag.Sim;

namespace BombTag.Game
{
    /// <summary>
    /// Builds the look of the arena ("arcade training arena" theme): the court floor with painted markings,
    /// padded boundary walls and obstacles with glowing trims, corner posts, plus the surroundings
    /// (stands, banners, light towers) and ambient particles from <c>Resources/Arena/</c>
    /// (built by Tools ▸ Bomb Tag ▸ Rebuild Arena Theme). Visual only: geometry matches the sim's static boxes
    /// exactly, and nothing is added inside the play area that could block sight lines.
    /// Falls back to plain coloured blocks if the theme assets are missing.
    /// </summary>
    public static class ArenaDressing
    {
        public const float BoundaryHeight = 2.4f;
        public const float ObstacleHeight = 1.9f;

        const string MatPath = "Arena/Materials/";
        const float PanelSize = 1f;          // padded panels are ~1 m squares
        const float TrimThickness = 0.07f;
        const float KickPlateHeight = 0.22f;

        static readonly Color WallNavy = new Color(0.16f, 0.21f, 0.36f);
        static readonly Color PadOrange = new Color(1f, 0.52f, 0.18f);
        static readonly Color PadCyan = new Color(0.18f, 0.72f, 0.92f);
        static readonly Color GlowOrange = new Color(1f, 0.62f, 0.25f);
        static readonly Color GlowCyan = new Color(0.35f, 0.95f, 1f);
        static readonly Color GlowWhite = new Color(0.85f, 0.95f, 1f);

        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        static readonly Dictionary<(string, int), Material> tinted = new Dictionary<(string, int), Material>();
        static readonly Dictionary<int, Material> fallbacks = new Dictionary<int, Material>();
        static readonly Dictionary<(Vector3, bool), Mesh> boxMeshes = new Dictionary<(Vector3, bool), Mesh>();

        public static void Build(Transform parent, IReadOnlyList<Box> staticBoxes, float halfSize)
        {
            var root = new GameObject("ArenaDressing").transform;
            root.SetParent(parent, false);

            BuildFloor(root, halfSize);

            int obstacleIndex = 0;
            for (int i = 0; i < staticBoxes.Count; i++)
            {
                var b = staticBoxes[i];
                if (b.IsBoundary) BuildBoundary(root, b, i);
                else BuildObstacle(root, b, obstacleIndex++);
            }
            BuildCornerPosts(root, halfSize);

            Spawn("Arena/Arena_Surroundings", root);
            Spawn("Arena/Arena_AmbientMotes", root);
        }

        // ------------------------------------------------------------------ pieces

        static void BuildFloor(Transform root, float halfSize)
        {
            var floorMat = Mat("Arena_Floor");
            if (floorMat == null)
            {
                VisualUtils.CreatePrimitive(PrimitiveType.Plane, "Floor", Vector3.zero,
                    new Vector3(halfSize / 5f, 1f, halfSize / 5f), new Color(0.14f, 0.16f, 0.21f), root);
                return;
            }
            // A quad lying flat: uv u → +x, v → +z, so the painted court texture is upright from the camera.
            var floor = GameObject.CreatePrimitive(PrimitiveType.Quad);
            floor.name = "Floor";
            Object.Destroy(floor.GetComponent<Collider>());
            floor.transform.SetParent(root, false);
            floor.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            floor.transform.localScale = new Vector3(halfSize * 2f, halfSize * 2f, 1f);
            var r = floor.GetComponent<MeshRenderer>();
            r.sharedMaterial = floorMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        static void BuildBoundary(Transform root, Box b, int index)
        {
            var center = new Vector3(b.Center.x, 0f, b.Center.y);
            var size = new Vector3(b.Size.x, BoundaryHeight, b.Size.y);
            var block = PaddedBlock(root, "Boundary_" + index, center, size, WallNavy);

            // Team-coloured glowing trim along the top edge: orange on the left half, cyan on the right.
            Color glow = Mathf.Abs(b.Center.x) > Mathf.Abs(b.Center.y)
                ? (b.Center.x < 0f ? GlowOrange : GlowCyan)
                : GlowWhite;
            TrimFrame(block.transform, center, size, glow);
            KickPlate(block.transform, center, size);
        }

        static void BuildObstacle(Transform root, Box b, int index)
        {
            var center = new Vector3(b.Center.x, 0f, b.Center.y);
            var size = new Vector3(b.Size.x, ObstacleHeight, b.Size.y);
            bool orange = index % 2 == 0;
            var block = PaddedBlock(root, "Obstacle_" + index, center, size, orange ? PadOrange : PadCyan);
            TrimFrame(block.transform, center, size, orange ? GlowOrange : GlowCyan);
            KickPlate(block.transform, center, size);
        }

        static void BuildCornerPosts(Transform root, float halfSize)
        {
            float c = halfSize + 0.25f;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                var pos = new Vector3(sx * c, 0f, sz * c);
                var size = new Vector3(0.9f, BoundaryHeight + 0.45f, 0.9f);
                Block(root, "CornerPost", pos + Vector3.up * (size.y * 0.5f), size,
                    Mat("Arena_Metal"), new Color(0.32f, 0.35f, 0.42f));
                Block(root, "Cap", pos + Vector3.up * (size.y + 0.04f), new Vector3(0.96f, 0.12f, 0.96f),
                    Tint("Arena_Glow", sx < 0 ? GlowOrange : GlowCyan), Color.white, castShadows: false);
            }
        }

        // ------------------------------------------------------------------ helpers

        static GameObject PaddedBlock(Transform root, string name, Vector3 center, Vector3 size, Color color)
        {
            var padMat = Tint("Arena_WallPad", color);
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.localPosition = center;
            go.AddComponent<MeshFilter>().sharedMesh = PanelBoxMesh(size);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = padMat != null ? padMat : FallbackMat(color);
            r.shadowCastingMode = ShadowCastingMode.On;
            return go;
        }

        /// <summary>Thin glowing strips around the top edge of a block.</summary>
        static void TrimFrame(Transform parent, Vector3 center, Vector3 size, Color glow)
        {
            var mat = Tint("Arena_Glow", glow);
            if (mat == null) return;
            float y = size.y - TrimThickness * 0.5f + 0.005f;
            float t = TrimThickness;
            var top = center + Vector3.up * y;
            Strip(parent, mat, top + new Vector3(0f, 0f, size.z * 0.5f), new Vector3(size.x + t, t, t));
            Strip(parent, mat, top - new Vector3(0f, 0f, size.z * 0.5f), new Vector3(size.x + t, t, t));
            Strip(parent, mat, top + new Vector3(size.x * 0.5f, 0f, 0f), new Vector3(t, t, size.z + t));
            Strip(parent, mat, top - new Vector3(size.x * 0.5f, 0f, 0f), new Vector3(t, t, size.z + t));
        }

        static void KickPlate(Transform parent, Vector3 center, Vector3 size)
        {
            var mat = Mat("Arena_Hazard");
            if (mat == null) return;
            var go = new GameObject("KickPlate");
            go.transform.SetParent(parent, true);
            var plateSize = new Vector3(size.x + 0.04f, KickPlateHeight, size.z + 0.04f);
            go.transform.position = center;
            go.AddComponent<MeshFilter>().sharedMesh = StripeBoxMesh(plateSize);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        static void Strip(Transform parent, Material mat, Vector3 pos, Vector3 size) =>
            Block(parent, "Trim", pos, size, mat, Color.white, castShadows: false);

        /// <summary>A cube centred at <paramref name="worldCenter"/>.</summary>
        static GameObject Block(Transform parent, string name, Vector3 worldCenter, Vector3 size, Material mat,
            Color fallback, bool castShadows = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, true);
            go.transform.position = worldCenter;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat != null ? mat : FallbackMat(fallback);
            r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        static int PackColor(Color color)
        {
            Color32 c = color;
            return (c.r << 24) | (c.g << 16) | (c.b << 8) | c.a;
        }

        static Material FallbackMat(Color color)
        {
            int key = PackColor(color);
            if (fallbacks.TryGetValue(key, out var m) && m != null) return m;
            m = VisualUtils.CreateMaterial(color);
            fallbacks[key] = m;
            return m;
        }

        static void Spawn(string path, Transform parent)
        {
            var prefab = Resources.Load<GameObject>(path);
            if (prefab != null) Object.Instantiate(prefab, parent, false);
        }

        static Material Mat(string name)
        {
            if (materials.TryGetValue(name, out var m)) return m;
            m = Resources.Load<Material>(MatPath + name);
            if (m == null) Debug.LogWarning("[ArenaDressing] Resources/" + MatPath + name + " missing. Run Tools > Bomb Tag > Rebuild Arena Theme.");
            materials[name] = m;
            return m;
        }

        /// <summary>A cached tinted copy of a theme material (one per colour, shared by all blocks).</summary>
        static Material Tint(string name, Color color)
        {
            var baseMat = Mat(name);
            if (baseMat == null) return null;
            var key = (name, PackColor(color));
            if (tinted.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(baseMat) { name = name + "_" + ColorUtility.ToHtmlStringRGB(color) };
            m.SetColor("_BaseColor", color);
            tinted[key] = m;
            return m;
        }

        // ------------------------------------------------------------------ meshes

        /// <summary>
        /// A box (pivot at the bottom centre, no bottom face) whose UVs fit whole padded panels on every face:
        /// each face is split into ~1 m panels, two panels per texture tile horizontally, one per tile vertically.
        /// </summary>
        static Mesh PanelBoxMesh(Vector3 size)
        {
            var key = (size, false);
            if (boxMeshes.TryGetValue(key, out var m) && m != null) return m;
            m = BoxMesh(size, (w, h) =>
                new Vector2(Mathf.Max(1, Mathf.RoundToInt(w / PanelSize)) * 0.5f, Mathf.Max(1, Mathf.RoundToInt(h / PanelSize))));
            boxMeshes[key] = m;
            return m;
        }

        /// <summary>A box for hazard stripes: 1 tile per metre horizontally, one tile vertically.</summary>
        static Mesh StripeBoxMesh(Vector3 size)
        {
            var key = (size, true);
            if (boxMeshes.TryGetValue(key, out var m) && m != null) return m;
            m = BoxMesh(size, (w, h) => new Vector2(w, 1f));
            boxMeshes[key] = m;
            return m;
        }

        static Mesh BoxMesh(Vector3 size, System.Func<float, float, Vector2> tiles)
        {
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            Vector3 h = new Vector3(size.x * 0.5f, 0f, size.z * 0.5f);

            void Face(Vector3 n, Vector3 u, Vector3 v, Vector3 center, float width, float height, Vector2 tile)
            {
                int start = verts.Count;
                var p0 = center - u * (width * 0.5f) - v * (height * 0.5f);
                verts.Add(p0); verts.Add(p0 + v * height); verts.Add(p0 + v * height + u * width); verts.Add(p0 + u * width);
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(0f, tile.y)); uvs.Add(new Vector2(tile.x, tile.y)); uvs.Add(new Vector2(tile.x, 0f));
                for (int k = 0; k < 4; k++) normals.Add(n);
                tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
                tris.Add(start); tris.Add(start + 2); tris.Add(start + 3);
            }

            float y = size.y * 0.5f;
            // Sides: v = up, u = cross(n, up) so each face reads left-to-right from outside.
            Face(Vector3.forward, Vector3.left, Vector3.up, new Vector3(0f, y, h.z), size.x, size.y, tiles(size.x, size.y));
            Face(Vector3.back, Vector3.right, Vector3.up, new Vector3(0f, y, -h.z), size.x, size.y, tiles(size.x, size.y));
            Face(Vector3.right, Vector3.forward, Vector3.up, new Vector3(h.x, y, 0f), size.z, size.y, tiles(size.z, size.y));
            Face(Vector3.left, Vector3.back, Vector3.up, new Vector3(-h.x, y, 0f), size.z, size.y, tiles(size.z, size.y));
            Face(Vector3.up, Vector3.right, Vector3.forward, new Vector3(0f, size.y, 0f), size.x, size.z, tiles(size.x, size.z));

            var mesh = new Mesh { name = "ArenaBox" };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
