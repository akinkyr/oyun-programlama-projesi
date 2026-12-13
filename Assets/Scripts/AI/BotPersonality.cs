using System;

namespace BombTag.AI
{
    /// <summary>
    /// Defines an independent ML-Agents behavior/personality. Each personality trains its own
    /// separate PPO neural network (no shared-policy collusion) with its own reward priorities,
    /// while using the exact same observation/action schema and zero rule-based logic.
    /// </summary>
    public sealed class BotPersonality
    {
        public string BehaviorName;
        public string DisplayTitle;

        public float ChaseScale;
        public float EvadeScale;
        public float DangerPenaltyPerSec;
        public float PassBombReward;
        public float ReceiveBombPenalty;
        public float AbilityHitReward;
        public float AbilityVictimPenalty;
        public float GhostEscapeReward;
        public float CounterplayReward;

        public static readonly BotPersonality Aggressive = new BotPersonality
        {
            BehaviorName = "BombTag_Aggressive",
            DisplayTitle = "Aggressive",
            ChaseScale = 0.15f,
            EvadeScale = 0.09f,
            DangerPenaltyPerSec = -0.15f,
            PassBombReward = 1.25f,
            ReceiveBombPenalty = -1.25f,
            AbilityHitReward = 0.18f,
            AbilityVictimPenalty = -0.08f,
            GhostEscapeReward = 0.12f,
            CounterplayReward = 0.35f
        };

        public static readonly BotPersonality Evasive = new BotPersonality
        {
            BehaviorName = "BombTag_Evasive",
            DisplayTitle = "Evasive",
            ChaseScale = 0.14f,
            EvadeScale = 0.16f,
            DangerPenaltyPerSec = -0.24f,
            PassBombReward = 1.25f,
            ReceiveBombPenalty = -1.50f,
            AbilityHitReward = 0.10f,
            AbilityVictimPenalty = -0.12f,
            GhostEscapeReward = 0.30f,
            CounterplayReward = 0.35f
        };

        public static readonly BotPersonality Trickster = new BotPersonality
        {
            BehaviorName = "BombTag_Trickster",
            DisplayTitle = "Trickster",
            ChaseScale = 0.12f,
            EvadeScale = 0.12f,
            DangerPenaltyPerSec = -0.18f,
            PassBombReward = 1.15f,
            ReceiveBombPenalty = -1.35f,
            AbilityHitReward = 0.24f,
            AbilityVictimPenalty = -0.08f,
            GhostEscapeReward = 0.20f,
            CounterplayReward = 0.45f
        };

        public static readonly BotPersonality[] All = { Aggressive, Evasive, Trickster };

        public static BotPersonality FindByName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            for (int i = 0; i < All.Length; i++)
            {
                if (string.Equals(All[i].DisplayTitle, name, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(All[i].BehaviorName, name, StringComparison.OrdinalIgnoreCase))
                    return All[i];
            }
            return null;
        }
    }
}
