using System;
using System.Collections.Generic;
using UnityEngine;
using BombTag.Sim;

namespace BombTag.Game
{
    /// <summary>
    /// All particle VFX for one arena: skill casts and impacts, projectiles, Whelm's walls, per-character
    /// status effects (ghost, dash, slow, stun, blind, vortex), the tag hit and the bomb explosion.
    /// Visual only: it reads <see cref="ArenaSim"/> state and events and never changes the simulation.
    /// ArenaView binds it and calls <see cref="Tick"/> every frame after positioning the characters.
    /// </summary>
    public sealed class SkillVfxView : MonoBehaviour
    {
        /// <summary>A Whelm wall ran out of time (not removed by a round reset).</summary>
        public event Action<TempWall> WallExpired;

        /// <summary>Shake the camera on the bomb explosion (real matches only).</summary>
        public bool CameraShakeEnabled;

        const float WallHeight = 1.7f;
        const float WallRiseTime = 0.28f;
        const float WallSinkTime = 0.35f;
        const float ProjectileHeight = 0.9f;

        /// <summary>One looping effect parented to a character, switched on and off from sim state.</summary>
        sealed class LoopFx
        {
            public GameObject Go;
            public ParticleSystem[] Systems;
            public VfxSpinFade[] Decals;
            public bool On;

            public void Set(bool on)
            {
                if (Go == null) return;
                foreach (var d in Decals) d.SetVisible(on);
                if (on && !On)
                {
                    foreach (var ps in Systems) ps.Play(false);
                }
                else if (!on)
                {
                    // Also re-stop after the character root is re-enabled (playOnAwake restarts it).
                    foreach (var ps in Systems)
                        if (ps.isEmitting) ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                }
                On = on;
            }
        }

        sealed class CharFx
        {
            public Transform Root;
            public readonly Dictionary<string, LoopFx> Loops = new Dictionary<string, LoopFx>();
            public bool WasGhost, WasDashing;
        }

        sealed class WallFx
        {
            public TempWall Wall;
            public GameObject Block;
            public Vector3 Size;
            public Vector3 Center;
            public float Age;
            public float SinkAge = -1f;
        }

        sealed class ProjectileFx
        {
            public GameObject Go;
            public Transform Rock;
        }

        ArenaSim sim;
        Transform root;
        CharFx[] chars;
        readonly Dictionary<int, ProjectileFx> projectiles = new Dictionary<int, ProjectileFx>();
        readonly Dictionary<int, WallFx> walls = new Dictionary<int, WallFx>();
        readonly List<WallFx> sinking = new List<WallFx>();
        readonly List<int> stale = new List<int>();
        SimCharacter viewer;
        MaterialPropertyBlock wallProps;

        public void Bind(ArenaSim arena, Transform effectsRoot, Transform[] characterRoots)
        {
            Unbind();
            sim = arena;
            root = effectsRoot;
            chars = new CharFx[characterRoots.Length];
            for (int i = 0; i < chars.Length; i++) chars[i] = new CharFx { Root = characterRoots[i] };
            wallProps = new MaterialPropertyBlock();

            sim.AbilityImpact += OnAbilityImpact;
            sim.Tagged += OnTagged;
            sim.RoundEnded += OnRoundEnded;
        }

        public void Unbind()
        {
            if (sim != null)
            {
                sim.AbilityImpact -= OnAbilityImpact;
                sim.Tagged -= OnTagged;
                sim.RoundEnded -= OnRoundEnded;
                sim = null;
            }
            // The GameObjects live under ArenaView's hierarchy, which ArenaView destroys on unbind.
            projectiles.Clear();
            walls.Clear();
            sinking.Clear();
            chars = null;
        }

        void OnDestroy() => Unbind();

        // ------------------------------------------------------------------ per frame

        public void Tick(float dt)
        {
            if (sim == null || chars == null) return;
            viewer = null;
            for (int i = 0; i < sim.Characters.Length; i++)
                if (sim.Characters[i].IsHuman) { viewer = sim.Characters[i]; break; }

            for (int i = 0; i < chars.Length; i++) TickCharacter(i);
            SyncProjectiles(dt);
            SyncWalls(dt);
        }

        bool Hidden(SimCharacter c) => viewer != null && !c.IsHuman && !viewer.CanSee(c);

        static Vector3 Ground(Vector2 p) => new Vector3(p.x, 0f, p.y);

        void TickCharacter(int i)
        {
            var c = sim.Characters[i];
            var fx = chars[i];
            bool hidden = Hidden(c);
            var pos = Ground(c.Position);
            var facing = c.Facing.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(new Vector3(c.Facing.x, 0f, c.Facing.y), Vector3.up)
                : Quaternion.identity;

            // Ghost: burst in, wisps while active, puff out.
            if (c.IsGhost != fx.WasGhost)
            {
                if (!hidden) Spawn(c.IsGhost ? "Ghost_Cast" : "Ghost_End", pos, Quaternion.identity);
                fx.WasGhost = c.IsGhost;
            }
            Loop(fx, "Ghost_Loop").Set(c.IsGhost);

            // Lurch: dust kick, streaks while dashing, landing dust.
            if (c.IsDashing != fx.WasDashing)
            {
                if (!hidden) Spawn(c.IsDashing ? "Lurch_Start" : "Lurch_End", pos, facing);
                fx.WasDashing = c.IsDashing;
            }
            Loop(fx, "Lurch_Loop").Set(c.IsDashing);

            Loop(fx, "Vortex_Loop").Set(c.HasPullAura);
            Loop(fx, "Status_Slow").Set(c.IsSlowed);
            Loop(fx, "Status_Stun").Set(c.IsRooted);
            Loop(fx, "Status_Blind").Set(c.IsBlind);
        }

        /// <summary>Creates a character's looping effect the first time it's needed (stopped).</summary>
        LoopFx Loop(CharFx fx, string name)
        {
            if (fx.Loops.TryGetValue(name, out var loop)) return loop;
            loop = new LoopFx();
            var prefab = VfxLibrary.Prefab(name);
            if (prefab != null)
            {
                loop.Go = Instantiate(prefab, fx.Root, false);
                loop.Systems = loop.Go.GetComponentsInChildren<ParticleSystem>();
                loop.Decals = loop.Go.GetComponentsInChildren<VfxSpinFade>();
                foreach (var ps in loop.Systems) ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            fx.Loops[name] = loop;
            return loop;
        }

        GameObject Spawn(string name, Vector3 position, Quaternion rotation) =>
            VfxLibrary.Spawn(name, position, rotation, root);

        // ------------------------------------------------------------------ events

        void OnAbilityImpact(int casterIndex, AbilityKind kind, int affected, Vector2 point)
        {
            var caster = casterIndex >= 0 && casterIndex < sim.Characters.Length ? sim.Characters[casterIndex] : null;
            switch (kind)
            {
                case AbilityKind.Haunt:
                    Spawn("Haunt_Impact", Ground(point), Quaternion.identity);
                    break;
                case AbilityKind.Slow:
                    if (caster != null && !Hidden(caster)) Spawn("Slow_Slam", Ground(point), Quaternion.identity);
                    break;
                // Wall: the rise effect plays when the wall appears (SyncWalls). Quake: the aura loop covers it.
            }
        }

        void OnTagged(int fromIndex, int toIndex)
        {
            if (toIndex < 0 || toIndex >= sim.Characters.Length) return;
            var to = sim.Characters[toIndex];
            if (!Hidden(to)) Spawn("Tag_Hit", Ground(to.Position), Quaternion.identity);
        }

        void OnRoundEnded(int loserIndex)
        {
            if (loserIndex < 0 || loserIndex >= sim.Characters.Length) return;
            Spawn("Bomb_Explosion", Ground(sim.Characters[loserIndex].Position), Quaternion.identity);
            if (CameraShakeEnabled) CameraShake.Shake(Camera.main, 0.35f, 0.6f);
        }

        // ------------------------------------------------------------------ projectiles

        void SyncProjectiles(float dt)
        {
            stale.Clear();
            foreach (var kv in projectiles)
            {
                bool alive = false;
                for (int i = 0; i < sim.Projectiles.Count; i++)
                    if (sim.Projectiles[i].Id == kv.Key) { alive = true; break; }
                if (!alive) stale.Add(kv.Key);
            }
            foreach (int id in stale)
            {
                var p = projectiles[id];
                if (p.Rock != null) p.Rock.gameObject.SetActive(false);
                VfxLibrary.StopAndRelease(p.Go, 0.8f);   // let the trail and smoke fade where it stopped
                projectiles.Remove(id);
            }

            for (int i = 0; i < sim.Projectiles.Count; i++)
            {
                var sp = sim.Projectiles[i];
                var pos = new Vector3(sp.Position.x, ProjectileHeight, sp.Position.y);
                if (!projectiles.TryGetValue(sp.Id, out var p))
                {
                    string name = sp.Ability.Kind == AbilityKind.Haunt ? "Haunt_Projectile" : "Wall_Projectile";
                    var go = Spawn(name, pos, Quaternion.LookRotation(new Vector3(sp.Direction.x, 0f, sp.Direction.y)));
                    p = new ProjectileFx { Go = go, Rock = go != null ? go.transform.Find("Rock") : null };
                    projectiles[sp.Id] = p;
                }
                if (p.Go != null) p.Go.transform.position = pos;
                if (p.Rock != null) p.Rock.Rotate(new Vector3(540f, 210f, 90f) * dt, Space.Self);
            }
        }

        // ------------------------------------------------------------------ walls

        void SyncWalls(float dt)
        {
            stale.Clear();
            foreach (var kv in walls)
                if (!sim.Walls.Contains(kv.Value.Wall)) stale.Add(kv.Key);
            foreach (int id in stale)
            {
                var w = walls[id];
                walls.Remove(id);
                // Remaining <= 0 means it ran out naturally; a round reset clears walls that still had time left.
                if (w.Wall.Remaining <= 0f)
                {
                    Spawn("Wall_Crumble", w.Center, WallRotation(w.Size));
                    w.SinkAge = 0f;
                    sinking.Add(w);
                    WallExpired?.Invoke(w.Wall);
                }
                else if (w.Block != null)
                {
                    Destroy(w.Block);
                }
            }

            for (int i = 0; i < sim.Walls.Count; i++)
            {
                var wall = sim.Walls[i];
                if (!walls.TryGetValue(wall.Id, out var w))
                {
                    w = CreateWall(wall);
                    walls[wall.Id] = w;
                }
                AnimateWall(w, dt);
            }

            for (int i = sinking.Count - 1; i >= 0; i--)
            {
                var w = sinking[i];
                w.SinkAge += dt;
                float k = 1f - Mathf.Clamp01(w.SinkAge / WallSinkTime);
                if (k <= 0f || w.Block == null)
                {
                    if (w.Block != null) Destroy(w.Block);
                    sinking.RemoveAt(i);
                    continue;
                }
                float h = WallHeight * k * k;
                w.Block.transform.localScale = new Vector3(w.Size.x, h, w.Size.z);
                w.Block.transform.position = new Vector3(w.Center.x, h * 0.5f, w.Center.z);
            }
        }

        static Quaternion WallRotation(Vector3 size) =>
            size.x >= size.z ? Quaternion.identity : Quaternion.Euler(0f, 90f, 0f);

        WallFx CreateWall(TempWall wall)
        {
            var w = new WallFx
            {
                Wall = wall,
                Size = new Vector3(wall.Box.Size.x, WallHeight, wall.Box.Size.y),
                Center = new Vector3(wall.Box.Center.x, 0f, wall.Box.Center.y),
            };
            w.Block = Spawn("Wall_Block", w.Center, Quaternion.identity);
            if (w.Block != null)
            {
                var r = w.Block.GetComponent<Renderer>();
                float length = Mathf.Max(w.Size.x, w.Size.z);
                r.GetPropertyBlock(wallProps);
                wallProps.SetVector("_BaseMap_ST", new Vector4(length / 3f, WallHeight / 1.4f, 0f, 0f));
                r.SetPropertyBlock(wallProps);
                w.Block.transform.localScale = new Vector3(w.Size.x, 0.01f, w.Size.z);
            }
            Spawn("Wall_Rise", w.Center, WallRotation(w.Size));
            return w;
        }

        void AnimateWall(WallFx w, float dt)
        {
            if (w.Block == null) return;
            w.Age += dt;
            float t = Mathf.Clamp01(w.Age / WallRiseTime);
            float rise = EaseOutBack(t);
            float h = WallHeight * rise;
            var pos = new Vector3(w.Center.x, h * 0.5f, w.Center.z);

            // Tremble during the last second before it crumbles.
            if (w.Wall.Remaining < 1f)
            {
                float amp = 0.05f * (1f - Mathf.Clamp01(w.Wall.Remaining));
                pos.x += (Mathf.PerlinNoise(Time.time * 40f, w.Wall.Id) - 0.5f) * 2f * amp;
                pos.z += (Mathf.PerlinNoise(w.Wall.Id, Time.time * 40f) - 0.5f) * 2f * amp;
            }
            w.Block.transform.localScale = new Vector3(w.Size.x, h, w.Size.z);
            w.Block.transform.position = pos;
        }

        static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }
    }
}
