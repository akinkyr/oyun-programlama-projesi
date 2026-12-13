using System.Collections.Generic;
using UnityEngine;

namespace BombTag.Sim
{
    /// <summary>Axis-aligned box on the XZ plane (stored as Vector2 x/y = world x/z).</summary>
    public struct Box
    {
        public Vector2 Min;
        public Vector2 Max;
        public bool IsBoundary;

        public Box(Vector2 center, Vector2 size, bool boundary = false)
        {
            Min = center - size * 0.5f;
            Max = center + size * 0.5f;
            IsBoundary = boundary;
        }

        public Vector2 Center => (Min + Max) * 0.5f;
        public Vector2 Size => Max - Min;

        public Vector2 ClosestPoint(Vector2 p)
        {
            return new Vector2(Mathf.Clamp(p.x, Min.x, Max.x), Mathf.Clamp(p.y, Min.y, Max.y));
        }

        public float DistanceTo(Vector2 p)
        {
            return (p - ClosestPoint(p)).magnitude;
        }

        public bool OverlapsCircle(Vector2 c, float r)
        {
            return (c - ClosestPoint(c)).sqrMagnitude < r * r;
        }
    }

    public static class Geometry
    {
        /// <summary>Pushes a circle out of every box it overlaps. A few passes handle corners.</summary>
        public static Vector2 ResolveCircle(Vector2 p, float r, List<Box> boxes, bool boundariesOnly)
        {
            for (int pass = 0; pass < 3; pass++)
            {
                bool moved = false;
                for (int i = 0; i < boxes.Count; i++)
                {
                    var b = boxes[i];
                    if (boundariesOnly && !b.IsBoundary) continue;
                    Vector2 closest = b.ClosestPoint(p);
                    Vector2 d = p - closest;
                    float sq = d.sqrMagnitude;
                    if (sq >= r * r) continue;
                    moved = true;
                    if (sq > 1e-8f)
                    {
                        p = closest + d / Mathf.Sqrt(sq) * r;
                    }
                    else
                    {
                        // Centre is inside the box: leave along the axis of least penetration.
                        float left = p.x - b.Min.x, right = b.Max.x - p.x;
                        float down = p.y - b.Min.y, up = b.Max.y - p.y;
                        float m = Mathf.Min(Mathf.Min(left, right), Mathf.Min(down, up));
                        if (m == left) p.x = b.Min.x - r;
                        else if (m == right) p.x = b.Max.x + r;
                        else if (m == down) p.y = b.Min.y - r;
                        else p.y = b.Max.y + r;
                    }
                }
                if (!moved) break;
            }
            float limit = Rules.ArenaHalfSize - r;
            p.x = Mathf.Clamp(p.x, -limit, limit);
            p.y = Mathf.Clamp(p.y, -limit, limit);
            return p;
        }

        /// <summary>Slab-test ray cast. Returns hit distance or maxDistance.</summary>
        public static float Raycast(Vector2 origin, Vector2 dir, float maxDistance, List<Box> boxes)
        {
            float best = maxDistance;
            for (int i = 0; i < boxes.Count; i++)
            {
                float t = RayBox(origin, dir, boxes[i]);
                if (t >= 0f && t < best) best = t;
            }
            return best;
        }

        public static float RayBox(Vector2 o, Vector2 d, Box b)
        {
            float tmin = float.NegativeInfinity, tmax = float.PositiveInfinity;
            if (Mathf.Abs(d.x) < 1e-6f)
            {
                if (o.x < b.Min.x || o.x > b.Max.x) return -1f;
            }
            else
            {
                float inv = 1f / d.x;
                float t1 = (b.Min.x - o.x) * inv, t2 = (b.Max.x - o.x) * inv;
                tmin = Mathf.Max(tmin, Mathf.Min(t1, t2));
                tmax = Mathf.Min(tmax, Mathf.Max(t1, t2));
            }
            if (Mathf.Abs(d.y) < 1e-6f)
            {
                if (o.y < b.Min.y || o.y > b.Max.y) return -1f;
            }
            else
            {
                float inv = 1f / d.y;
                float t1 = (b.Min.y - o.y) * inv, t2 = (b.Max.y - o.y) * inv;
                tmin = Mathf.Max(tmin, Mathf.Min(t1, t2));
                tmax = Mathf.Min(tmax, Mathf.Max(t1, t2));
            }
            if (tmax < 0f || tmin > tmax) return -1f;
            return tmin >= 0f ? tmin : 0f;
        }

        public static Vector2 DirectionFromIndex(int index)
        {
            // 0 = none, 1..8 = compass directions starting east, counter-clockwise.
            if (index <= 0) return Vector2.zero;
            float angle = (index - 1) * Mathf.PI * 0.25f;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
    }

    /// <summary>The 20x20 arena: boundaries, mirrored cover and four spawn corners.</summary>
    public static class ArenaLayout
    {
        public static readonly Vector2[] SpawnPoints =
        {
            new Vector2(-7f, -7f), new Vector2(7f, 7f), new Vector2(7f, -7f), new Vector2(-7f, 7f)
        };

        public static List<Box> CreateStaticBoxes()
        {
            float h = Rules.ArenaHalfSize;
            var boxes = new List<Box>
            {
                new Box(new Vector2(0f, h + 0.25f), new Vector2(2f * h + 1f, 0.5f), true),
                new Box(new Vector2(0f, -h - 0.25f), new Vector2(2f * h + 1f, 0.5f), true),
                new Box(new Vector2(h + 0.25f, 0f), new Vector2(0.5f, 2f * h + 1f), true),
                new Box(new Vector2(-h - 0.25f, 0f), new Vector2(0.5f, 2f * h + 1f), true),

                new Box(new Vector2(-2.6f, 0f), new Vector2(1f, 2.4f)),
                new Box(new Vector2(2.6f, 0f), new Vector2(1f, 2.4f)),
                new Box(new Vector2(0f, 2.6f), new Vector2(2f, 1f)),
                new Box(new Vector2(0f, -2.6f), new Vector2(2f, 1f)),

                new Box(new Vector2(-6.2f, 6.2f), new Vector2(2.6f, 0.9f)),
                new Box(new Vector2(6.2f, 6.2f), new Vector2(2.6f, 0.9f)),
                new Box(new Vector2(-6.2f, -6.2f), new Vector2(2.6f, 0.9f)),
                new Box(new Vector2(6.2f, -6.2f), new Vector2(2.6f, 0.9f)),
            };
            return boxes;
        }
    }
}
