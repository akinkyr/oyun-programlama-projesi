using System;
using System.Collections.Generic;
using UnityEngine;

namespace BombTag.Sim
{
    /// <summary>
    /// Deterministic, allocation-light simulation of one bomb-tag arena. It has no dependency on
    /// Unity physics or GameObjects, so dozens of arenas can run side by side at a high time scale
    /// for ML-Agents training, and views are attached only when something needs to be rendered.
    /// </summary>
    public sealed class ArenaSim
    {
        public event Action<int, int> Tagged;
        public event Action<int, int, bool> AbilityCast;
        public event Action<int, AbilityKind, int, Vector2> AbilityImpact;
        public event Action<int, AbilityKind> AbilityHitVictim;
        public event Action<int, TempWall> WallSpawned;
        public event Action<int> RoundEnded;

        public readonly SimCharacter[] Characters;
        public readonly List<SimProjectile> Projectiles = new List<SimProjectile>();
        public readonly List<TempWall> Walls = new List<TempWall>();
        public readonly List<Box> StaticBoxes;
        public readonly List<Box> Solids = new List<Box>();

        public float RoundDuration { get; private set; } = Rules.PlayRoundDuration;
        public float RemainingTime { get; private set; }
        public bool Live { get; private set; }
        public float TimeFraction => RoundDuration > 0f ? Mathf.Clamp01(RemainingTime / RoundDuration) : 0f;

        readonly System.Random rng;
        int nextId = 1;

        public ArenaSim(int playerCount, int seed)
        {
            rng = new System.Random(seed);
            Characters = new SimCharacter[playerCount];
            for (int i = 0; i < playerCount; i++)
            {
                Characters[i] = new SimCharacter(i) { Def = Roster.All[i % Roster.All.Length] };
            }
            StaticBoxes = ArenaLayout.CreateStaticBoxes();
            RebuildSolids();
        }

        public SimCharacter BombHolder
        {
            get
            {
                for (int i = 0; i < Characters.Length; i++)
                    if (Characters[i].HasBomb) return Characters[i];
                return null;
            }
        }

        public float NextRandom() => (float)rng.NextDouble();

        public int RandomRange(int minInclusive, int maxExclusive) => rng.Next(minInclusive, maxExclusive);

        public void StartRound(float duration, bool randomSpawns)
        {
            RoundDuration = duration;
            RemainingTime = duration;
            Projectiles.Clear();
            Walls.Clear();
            RebuildSolids();

            if (randomSpawns)
            {
                for (int i = 0; i < Characters.Length; i++)
                    Characters[i].ResetForRound(RandomFreePoint(i));
            }
            else
            {
                int offset = rng.Next(ArenaLayout.SpawnPoints.Length);
                for (int i = 0; i < Characters.Length; i++)
                    Characters[i].ResetForRound(ArenaLayout.SpawnPoints[(i + offset) % ArenaLayout.SpawnPoints.Length]);
            }

            Characters[rng.Next(Characters.Length)].HasBomb = true;
            Live = true;
        }

        Vector2 RandomFreePoint(int upToIndex)
        {
            float limit = Rules.ArenaHalfSize - 1f;
            for (int attempt = 0; attempt < 64; attempt++)
            {
                var p = new Vector2((NextRandom() * 2f - 1f) * limit, (NextRandom() * 2f - 1f) * limit);
                bool ok = true;
                for (int b = 0; b < Solids.Count && ok; b++)
                    if (Solids[b].OverlapsCircle(p, Rules.CharacterRadius + 0.3f)) ok = false;
                for (int c = 0; c < upToIndex && ok; c++)
                    if ((Characters[c].Position - p).sqrMagnitude < 9f) ok = false;
                if (ok) return p;
            }
            return ArenaLayout.SpawnPoints[upToIndex % ArenaLayout.SpawnPoints.Length];
        }

        public void Stop()
        {
            Live = false;
        }

        void RebuildSolids()
        {
            Solids.Clear();
            Solids.AddRange(StaticBoxes);
            for (int i = 0; i < Walls.Count; i++) Solids.Add(Walls[i].Box);
        }

        public void Step(float dt)
        {
            if (!Live) return;

            TickTimers(dt);

            for (int i = 0; i < Characters.Length; i++)
            {
                var c = Characters[i];
                int slot = c.Input.Ability;
                c.Input.Ability = -1;
                if (slot >= 0 && slot < c.Def.Abilities.Length) TryCast(c, slot);
            }

            for (int i = 0; i < Characters.Length; i++) MoveCharacter(Characters[i], dt);
            ApplyPullAuras(dt);

            StepProjectiles(dt);
            CheckTags();

            RemainingTime -= dt;
            if (RemainingTime <= 0f)
            {
                RemainingTime = 0f;
                Live = false;
                var holder = BombHolder;
                RoundEnded?.Invoke(holder != null ? holder.Index : -1);
            }
        }

        void TickTimers(float dt)
        {
            for (int i = 0; i < Characters.Length; i++)
            {
                var c = Characters[i];
                for (int s = 0; s < c.Cooldown.Length; s++)
                    if (c.Cooldown[s] > 0f) c.Cooldown[s] = Mathf.Max(0f, c.Cooldown[s] - dt);

                if (c.GhostTime > 0f) c.GhostTime -= dt;
                if (c.BlindTime > 0f) c.BlindTime -= dt;
                if (c.RootTime > 0f) c.RootTime -= dt;
                if (c.PullAuraTime > 0f) c.PullAuraTime -= dt;
                if (c.SlowTime > 0f)
                {
                    c.SlowTime -= dt;
                    if (c.SlowTime <= 0f) c.SlowAmount = 0f;
                }
                if (c.ImmuneTime > 0f)
                {
                    c.ImmuneTime -= dt;
                    if (c.ImmuneTime <= 0f) c.ImmuneFrom = -1;
                }
                if (c.DashTime > 0f)
                {
                    c.DashTime -= dt;
                    if (c.DashTime <= 0f) EndDash(c);
                }
            }

            bool wallsChanged = false;
            for (int i = Walls.Count - 1; i >= 0; i--)
            {
                Walls[i].Remaining -= dt;
                if (Walls[i].Remaining > 0f) continue;
                Walls.RemoveAt(i);
                wallsChanged = true;
            }
            if (wallsChanged) RebuildSolids();
        }

        void TryCast(SimCharacter c, int slot)
        {
            var ability = c.Def.Abilities[slot];
            bool ok = c.AbilityReady(slot) && !(ability.Kind == AbilityKind.Lurch && (c.IsRooted || c.IsDashing));
            if (ok)
            {
                c.Cooldown[slot] = ability.Cooldown;
                Execute(c, ability);
            }
            AbilityCast?.Invoke(c.Index, slot, ok);
        }

        void Execute(SimCharacter c, AbilityDef a)
        {
            switch (a.Kind)
            {
                case AbilityKind.Ghost:
                    c.GhostTime = a.Duration;
                    c.GhostSpeedBonus = a.Speed;
                    break;
                case AbilityKind.Lurch:
                    c.DashTime = a.Duration;
                    c.DashSpeed = a.Speed;
                    c.DashRemainingDist = a.Range;
                    c.DashRoot = a.Magnitude;
                    // Unstoppable clears active slows/stuns while dashing.
                    c.SlowTime = 0f;
                    c.SlowAmount = 0f;
                    c.RootTime = 0f;
                    break;
                case AbilityKind.Haunt:
                case AbilityKind.Wall:
                    Projectiles.Add(new SimProjectile
                    {
                        Id = nextId++,
                        Owner = c.Index,
                        Ability = a,
                        Position = c.Position + c.Facing * (Rules.CharacterRadius + 0.15f),
                        Direction = c.Facing,
                    });
                    break;
                case AbilityKind.Slow:
                {
                    int affected = 0;
                    for (int i = 0; i < Characters.Length; i++)
                    {
                        var o = Characters[i];
                        if (o == c || o.IsUnstoppable || (o.Position - c.Position).sqrMagnitude > a.Radius * a.Radius) continue;
                        ApplySlow(o, a.Magnitude, a.Duration);
                        AbilityHitVictim?.Invoke(o.Index, a.Kind);
                        affected++;
                    }
                    AbilityImpact?.Invoke(c.Index, a.Kind, affected, c.Position);
                    break;
                }
                case AbilityKind.Quake:
                {
                    // Vortex: creates a 4u pull aura around the caster for 2.5s.
                    c.PullAuraTime = a.Duration;
                    c.PullAuraRadius = a.Radius;
                    c.PullAuraSpeed = a.Speed;
                    int affected = 0;
                    for (int i = 0; i < Characters.Length; i++)
                    {
                        var o = Characters[i];
                        if (o == c || o.IsGhost || o.IsUnstoppable) continue;
                        if ((o.Position - c.Position).sqrMagnitude <= a.Radius * a.Radius)
                        {
                            AbilityHitVictim?.Invoke(o.Index, a.Kind);
                            affected++;
                        }
                    }
                    AbilityImpact?.Invoke(c.Index, a.Kind, affected, c.Position);
                    break;
                }
            }
        }

        static void EndDash(SimCharacter c)
        {
            c.DashTime = 0f;
            c.DashRemainingDist = 0f;
            c.RootTime = Mathf.Max(c.RootTime, c.DashRoot);
        }

        static void ApplySlow(SimCharacter o, float amount, float duration)
        {
            if (o.IsUnstoppable) return;
            o.SlowAmount = Mathf.Max(o.SlowAmount, amount);
            o.SlowTime = Mathf.Max(o.SlowTime, duration);
        }

        void ApplyPullAuras(float dt)
        {
            for (int i = 0; i < Characters.Length; i++)
            {
                var caster = Characters[i];
                if (!caster.HasPullAura) continue;
                float r2 = caster.PullAuraRadius * caster.PullAuraRadius;
                float pullStep = caster.PullAuraSpeed * dt;

                for (int j = 0; j < Characters.Length; j++)
                {
                    if (i == j) continue;
                    var o = Characters[j];
                    if (o.IsGhost || o.IsUnstoppable) continue;

                    Vector2 toCaster = caster.Position - o.Position;
                    float distSq = toCaster.sqrMagnitude;
                    if (distSq > r2 || distSq < 0.01f) continue;

                    float dist = Mathf.Sqrt(distSq);
                    float moveDist = Mathf.Min(pullStep, dist - 0.1f);
                    if (moveDist <= 0f) continue;

                    Vector2 next = o.Position + (toCaster / dist) * moveDist;
                    o.Position = Geometry.ResolveCircle(next, Rules.CharacterRadius, Solids, false);
                }
            }
        }

        void MoveCharacter(SimCharacter c, float dt)
        {
            Vector2 move = c.Input.Move;
            if (move.sqrMagnitude > 1f) move.Normalize();

            if (!c.IsDashing)
            {
                if (c.Input.Aim.sqrMagnitude > 0.01f) c.Facing = c.Input.Aim.normalized;
                else if (move.sqrMagnitude > 0.01f) c.Facing = move.normalized;
            }
            Vector2 dir = c.IsDashing ? c.Facing : move;

            Vector2 old = c.Position;
            float speed = c.EffectiveSpeed();
            if (!c.IsDashing && move.sqrMagnitude > 0.01f && Vector2.Dot(move.normalized, c.Facing) < -0.25f)
                speed *= Rules.BackwardSpeedMultiplier;

            float stepDist = speed * dt;
            if (c.IsDashing)
            {
                stepDist = Mathf.Min(stepDist, c.DashRemainingDist);
                c.DashRemainingDist -= stepDist;
            }

            Vector2 target = old + dir * stepDist;
            c.Position = Geometry.ResolveCircle(target, Rules.CharacterRadius, Solids, c.IsGhost);
            c.Velocity = dt > 0f ? (c.Position - old) / dt : Vector2.zero;

            if (c.IsDashing && c.DashRemainingDist <= 0.001f)
                EndDash(c);
        }

        void StepProjectiles(float dt)
        {
            for (int i = 0; i < Projectiles.Count; i++)
            {
                var p = Projectiles[i];
                float step = p.Ability.Speed * dt;
                Vector2 next = p.Position + p.Direction * step;
                p.Travelled += step;

                bool hit = false;
                for (int b = 0; b < Solids.Count && !hit; b++)
                    if (Solids[b].OverlapsCircle(next, Rules.ProjectileRadius)) hit = true;
                for (int c = 0; c < Characters.Length && !hit; c++)
                {
                    var o = Characters[c];
                    if (o.Index == p.Owner || o.IsGhost) continue;
                    float r = Rules.CharacterRadius + Rules.ProjectileRadius;
                    if ((o.Position - next).sqrMagnitude <= r * r) hit = true;
                }

                if (hit)
                {
                    // Detonate where the projectile was, so walls spawn in front of the obstacle.
                    Detonate(p, p.Position);
                }
                else
                {
                    p.Position = next;
                    if (p.Travelled >= p.Ability.Range) Detonate(p, p.Position);
                }
            }
            Projectiles.RemoveAll(x => x.Dead);
        }

        void Detonate(SimProjectile p, Vector2 point)
        {
            p.Dead = true;
            var a = p.Ability;
            if (a.Kind == AbilityKind.Haunt)
            {
                int affected = 0;
                for (int i = 0; i < Characters.Length; i++)
                {
                    var o = Characters[i];
                    if (o.Index == p.Owner || (o.Position - point).sqrMagnitude > a.Radius * a.Radius) continue;
                    o.BlindTime = Mathf.Max(o.BlindTime, a.Duration);
                    o.BlindRange = a.Magnitude;
                    AbilityHitVictim?.Invoke(o.Index, a.Kind);
                    affected++;
                }
                AbilityImpact?.Invoke(p.Owner, a.Kind, affected, point);
            }
            else if (a.Kind == AbilityKind.Wall)
            {
                float half = a.Radius;
                float thick = a.Magnitude;
                bool alongX = Mathf.Abs(p.Direction.y) >= Mathf.Abs(p.Direction.x);
                Vector2 size = alongX ? new Vector2(half * 2f, thick) : new Vector2(thick, half * 2f);
                float limitX = Rules.ArenaHalfSize - size.x * 0.5f;
                float limitY = Rules.ArenaHalfSize - size.y * 0.5f;
                Vector2 c = new Vector2(Mathf.Clamp(point.x, -limitX, limitX), Mathf.Clamp(point.y, -limitY, limitY));
                var wall = new TempWall { Id = nextId++, Box = new Box(c, size), Remaining = a.Duration, Owner = p.Owner };
                Walls.Add(wall);
                RebuildSolids();

                int blocked = 0;
                for (int i = 0; i < Characters.Length; i++)
                {
                    var o = Characters[i];
                    if (o.Index == p.Owner) continue;
                    if (wall.Box.DistanceTo(o.Position) < 2.5f) blocked++;
                    if (!o.IsGhost) o.Position = Geometry.ResolveCircle(o.Position, Rules.CharacterRadius, Solids, false);
                }
                WallSpawned?.Invoke(p.Owner, wall);
                AbilityImpact?.Invoke(p.Owner, a.Kind, blocked, c);
            }
        }

        void CheckTags()
        {
            var holder = BombHolder;
            if (holder == null || holder.IsStunned) return;
            float r2 = Rules.TagRadius * Rules.TagRadius;
            for (int i = 0; i < Characters.Length; i++)
            {
                var o = Characters[i];
                if (o == holder || o.IsGhost) continue;
                if (holder.ImmuneTime > 0f && holder.ImmuneFrom == o.Index) continue;
                if ((o.Position - holder.Position).sqrMagnitude > r2) continue;

                holder.HasBomb = false;
                o.HasBomb = true;
                o.ImmuneFrom = holder.Index;
                o.ImmuneTime = Rules.TagBackImmunity;
                if (!o.IsUnstoppable)
                    o.RootTime = Mathf.Max(o.RootTime, Rules.TagStunDuration);
                Tagged?.Invoke(holder.Index, o.Index);
                return;
            }
        }

        /// <summary>True when <paramref name="p"/> overlaps any non-boundary obstacle or spawned wall.</summary>
        public bool IsOverlappingObstacle(Vector2 p)
        {
            for (int i = 0; i < Solids.Count; i++)
            {
                if (Solids[i].IsBoundary) continue;
                if (Solids[i].OverlapsCircle(p, Rules.CharacterRadius)) return true;
            }
            return false;
        }

        /// <summary>True when <paramref name="p"/> overlaps a player-spawned temporary wall.</summary>
        public bool IsOverlappingTempWall(Vector2 p)
        {
            for (int i = 0; i < Walls.Count; i++)
            {
                if (Walls[i].Box.OverlapsCircle(p, Rules.CharacterRadius)) return true;
            }
            return false;
        }

        /// <summary>
        /// Checks whether any obstacle or spawned wall blocks the straight line from <paramref name="from"/>
        /// to <paramref name="to"/>, and sets <paramref name="blockedByTempWall"/> if a spawned wall is hit.
        /// </summary>
        public bool IsLineBlocked(Vector2 from, Vector2 to, out bool blockedByTempWall)
        {
            blockedByTempWall = false;
            Vector2 delta = to - from;
            float dist = delta.magnitude;
            if (dist < 1e-4f) return false;
            Vector2 dir = delta / dist;

            for (int i = 0; i < Walls.Count; i++)
            {
                float t = Geometry.RayBox(from, dir, Walls[i].Box);
                if (t >= 0f && t < dist)
                {
                    blockedByTempWall = true;
                    return true;
                }
            }

            for (int i = 0; i < StaticBoxes.Count; i++)
            {
                if (StaticBoxes[i].IsBoundary) continue;
                float t = Geometry.RayBox(from, dir, StaticBoxes[i]);
                if (t >= 0f && t < dist) return true;
            }
            return false;
        }

        /// <summary>True when any opponent currently has an active Vortex pull aura covering <paramref name="self"/>.</summary>
        public bool IsInsideEnemyPullAura(SimCharacter self)
        {
            for (int i = 0; i < Characters.Length; i++)
            {
                var other = Characters[i];
                if (other == self || !other.HasPullAura) continue;
                float r = other.PullAuraRadius + 0.5f;
                if ((other.Position - self.Position).sqrMagnitude <= r * r) return true;
            }
            return false;
        }

        /// <summary>Returns the closest active enemy projectile travelling generally toward <paramref name="self"/>.</summary>
        public SimProjectile FindNearestIncomingProjectile(SimCharacter self)
        {
            SimProjectile best = null;
            float bestSq = 12f * 12f;
            for (int i = 0; i < Projectiles.Count; i++)
            {
                var p = Projectiles[i];
                if (p.Dead || p.Owner == self.Index) continue;
                Vector2 toSelf = self.Position - p.Position;
                float sq = toSelf.sqrMagnitude;
                if (sq >= bestSq || sq < 1e-4f) continue;
                if (Vector2.Dot(toSelf, p.Direction) <= 0f) continue;
                bestSq = sq;
                best = p;
            }
            return best;
        }

        /// <summary>True when <paramref name="holder"/> is currently allowed to pass the bomb to <paramref name="target"/>.</summary>
        public static bool CanTag(SimCharacter holder, SimCharacter target)
        {
            if (holder.IsStunned || target.IsGhost) return false;
            return !(holder.ImmuneTime > 0f && holder.ImmuneFrom == target.Index);
        }
    }
}
