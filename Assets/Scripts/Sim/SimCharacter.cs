using UnityEngine;

namespace BombTag.Sim
{
    /// <summary>Input for one simulation step. Produced by a human or by the ML-Agents policy.</summary>
    public struct SimInput
    {
        public Vector2 Move;
        public Vector2 Aim;
        /// <summary>-1 = no ability, 0..2 = ability slot. Consumed by the simulation.</summary>
        public int Ability;

        public static SimInput None => new SimInput { Ability = -1 };
    }

    /// <summary>Plain data for one character. No Unity objects, so arenas are cheap to simulate.</summary>
    public sealed class SimCharacter
    {
        public readonly int Index;
        public CharacterDef Def;
        public string DisplayName;
        public bool IsHuman;

        public Vector2 Position;
        public Vector2 Velocity;
        public Vector2 Facing = Vector2.up;
        public bool HasBomb;
        public SimInput Input = SimInput.None;

        public readonly float[] Cooldown = new float[3];

        public float GhostTime;
        public float GhostSpeedBonus;
        public float BlindTime;
        public float BlindRange = 3.5f;
        public float RootTime;
        public float DashTime;
        public float DashSpeed;
        public float DashRemainingDist;
        public float DashRoot;
        public float SlowTime;
        public float SlowAmount;
        public float PullAuraTime;
        public float PullAuraRadius;
        public float PullAuraSpeed;

        public int ImmuneFrom = -1;
        public float ImmuneTime;

        public SimCharacter(int index)
        {
            Index = index;
        }

        public bool IsGhost => GhostTime > 0f;
        public bool IsBlind => BlindTime > 0f;
        public bool IsRooted => RootTime > 0f;
        public bool IsStunned => RootTime > 0f;
        public bool IsDashing => DashTime > 0f;
        public bool IsUnstoppable => DashTime > 0f;
        public bool IsSlowed => SlowTime > 0f;
        public bool HasPullAura => PullAuraTime > 0f;

        public float CooldownProgress(int slot)
        {
            float total = Def.Abilities[slot].Cooldown;
            return total <= 0f ? 1f : Mathf.Clamp01(1f - Cooldown[slot] / total);
        }

        public bool AbilityReady(int slot) => Cooldown[slot] <= 0f;

        public float EffectiveSpeed()
        {
            // Unstoppable dash moves at a constant high speed, ignoring slows and stuns.
            if (IsDashing) return DashSpeed;
            if (IsRooted) return 0f;
            float speed = Def.MoveSpeed;
            if (HasBomb) speed *= 1f + Rules.HolderSpeedBonus;
            if (IsGhost) speed *= 1f + GhostSpeedBonus;
            if (IsSlowed) speed *= 1f - Mathf.Clamp01(SlowAmount);
            return speed;
        }

        /// <summary>
        /// Multiplicative vision score: starts at 1.0 (full arena = 20u) and halves for each active
        /// visibility restriction (viewer Blind = x0.5 -> 10u, target Camouflage = x0.5 -> 10u,
        /// both together = x0.25 -> 5u). Extensible to any future vision debuff/buff.
        /// </summary>
        public float VisionFactorAgainst(SimCharacter other)
        {
            float factor = 1f;
            if (IsBlind) factor *= 0.5f;
            if (other != null && other.IsGhost) factor *= 0.5f;
            return factor;
        }

        public float VisionRangeAgainst(SimCharacter other)
        {
            return Rules.BaseVisionRange * VisionFactorAgainst(other);
        }

        /// <summary>True if this character can currently see <paramref name="other"/>.</summary>
        public bool CanSee(SimCharacter other)
        {
            if (other == this) return true;
            float range = VisionRangeAgainst(other);
            if (range >= Rules.BaseVisionRange) return true;
            return (other.Position - Position).sqrMagnitude <= range * range;
        }

        public void ResetForRound(Vector2 spawn)
        {
            Position = spawn;
            Velocity = Vector2.zero;
            Facing = (-spawn).sqrMagnitude > 0.01f ? (-spawn).normalized : Vector2.up;
            HasBomb = false;
            Input = SimInput.None;
            for (int i = 0; i < Cooldown.Length; i++) Cooldown[i] = 0f;
            GhostTime = BlindTime = RootTime = DashTime = SlowTime = PullAuraTime = 0f;
            DashRemainingDist = 0f;
            SlowAmount = 0f;
            ImmuneFrom = -1;
            ImmuneTime = 0f;
        }
    }

    public sealed class SimProjectile
    {
        public int Id;
        public int Owner;
        public AbilityDef Ability;
        public Vector2 Position;
        public Vector2 Direction;
        public float Travelled;
        public bool Dead;
    }

    public sealed class TempWall
    {
        public int Id;
        public Box Box;
        public float Remaining;
        public int Owner;
    }
}
