using UnityEngine;

namespace BombTag.Sim
{
    public enum AbilityKind { None = 0, Ghost, Haunt, Lurch, Wall, Slow, Quake }

    /// <summary>Tuning numbers for one ability. Behaviour lives in <see cref="ArenaSim"/>.</summary>
    public sealed class AbilityDef
    {
        public AbilityKind Kind;
        public string Name;
        public string Description;
        public float Cooldown;
        public float Duration;
        /// <summary>Projectile speed, dash speed bonus or speed multiplier depending on kind.</summary>
        public float Speed;
        public float Range;
        public float Radius;
        /// <summary>Slow fraction, blind vision range, root duration … depending on kind.</summary>
        public float Magnitude;
    }

    public sealed class CharacterDef
    {
        public int TypeIndex;
        public string Id;
        public string Name;
        public string Description;
        public Color Color;
        public float MoveSpeed = 6f;
        public AbilityDef[] Abilities;
    }

    /// <summary>
    /// Every playable/AI character. Both characters are driven by the same ML-Agents behaviour;
    /// the character type is part of the observation so one network learns both kits.
    /// </summary>
    public static class Roster
    {
        public static readonly CharacterDef Ghast = new CharacterDef
        {
            TypeIndex = 0,
            Id = "Ghast",
            Name = "Ghast",
            Description = "Elusive phantom: phase, blind and dash.",
            Color = new Color(0.45f, 0.85f, 1f),
            Abilities = new[]
            {
                new AbilityDef
                {
                    Kind = AbilityKind.Ghost, Name = "Ghost", Cooldown = 9f, Duration = 1.25f, Speed = 0.15f,
                    Description = "Halves enemy sight (10u; 5u if blinded), untaggable, phases through walls & +15% speed."
                },
                new AbilityDef
                {
                    Kind = AbilityKind.Haunt, Name = "Haunt", Cooldown = 7f, Duration = 3f, Speed = 16f, Range = 9f,
                    Radius = 3f, Magnitude = 0.5f,
                    Description = "Projectile that blinds enemies within 3u for 3s (halves vision to 10u; 5u vs Ghost)."
                },
                new AbilityDef
                {
                    Kind = AbilityKind.Lurch, Name = "Lurch", Cooldown = 8f, Duration = 0.42f, Speed = 16f, Range = 6.5f,
                    Magnitude = 0.5f,
                    Description = "Fast unstoppable 6.5u forward dash (immune to slow/stun/pull), then stunned 0.5s."
                }
            }
        };

        public static readonly CharacterDef Whelm = new CharacterDef
        {
            TypeIndex = 1,
            Id = "Whelm",
            Name = "Whelm",
            Description = "Zone controller: barriers, slows and quakes.",
            Color = new Color(1f, 0.65f, 0.3f),
            Abilities = new[]
            {
                new AbilityDef
                {
                    Kind = AbilityKind.Wall, Name = "Wall", Cooldown = 7f, Duration = 5f, Speed = 18f, Range = 9f,
                    Radius = 2.5f, Magnitude = 0.5f,
                    Description = "Projectile that raises a 5u barrier for 5s where it lands."
                },
                new AbilityDef
                {
                    Kind = AbilityKind.Slow, Name = "Slow", Cooldown = 7f, Duration = 1.5f, Radius = 4f,
                    Magnitude = 0.35f,
                    Description = "Slows every enemy within 4u by 35% for 1.5s."
                },
                new AbilityDef
                {
                    Kind = AbilityKind.Quake, Name = "Vortex", Cooldown = 9f, Duration = 2.5f, Speed = 1.2f, Radius = 4f,
                    Magnitude = 0.20f,
                    Description = "Creates a 4u aura for 2.5s that pulls enemies toward you at 20% base speed."
                }
            }
        };

        public static readonly CharacterDef[] All = { Ghast, Whelm };
    }

    /// <summary>Global rules. Kept as constants so training and play always agree.</summary>
    public static class Rules
    {
        public const float ArenaHalfSize = 10f;
        public const float BaseVisionRange = 20f;
        public const float CharacterRadius = 0.4f;
        public const float TagRadius = 1.0f;
        public const float TagBackImmunity = 0.75f;
        public const float TagStunDuration = 1.0f;
        public const float HolderSpeedBonus = 0.10f;
        public const float BackwardSpeedMultiplier = 0.9f;
        public const float PlayRoundDuration = 45f;
        public const float TrainingRoundDuration = 20f;
        public const int RoundsPerMatch = 3;
        public const int PlayersPerArena = 4;
        public const float ProjectileRadius = 0.2f;
        public const float MaxSpeed = 14f;
    }
}
