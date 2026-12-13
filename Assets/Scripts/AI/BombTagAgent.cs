using Unity.InferenceEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using UnityEngine;
using BombTag.Sim;

namespace BombTag.AI
{
    /// <summary>
    /// ML-Agents controller for one bot character in an <see cref="ArenaSim"/>.
    /// Each bot uses an independent <see cref="BotPersonality"/> brain (Aggressive, Evasive,
    /// or Trickster) with 60 tactical observations and counterplay-shaped competitive rewards.
    /// All movement and ability usage come directly from the neural network.
    /// </summary>
    public sealed class BombTagAgent : Agent
    {
        public const int ObservationSize = 60;
        public const int DecisionPeriod = 5;

        // Branch 0: Move direction (0 = stay, 1..8 = 8 compass directions; facing follows move).
        // Branch 1: Ability cast (0 = none, 1..3 = ability slots 0..2).
        public static readonly int[] DiscreteBranchSizes = { 9, 4 };

        ArenaSim sim;
        SimCharacter self;
        BotPersonality personality;
        int[] opponentOrder;
        float prevTrackDist = -1f;
        bool prevHadBomb;
        bool castLurchWhileSlowed;
        int stepsSinceDecision;

        public SimCharacter Character => self;
        public BotPersonality Personality => personality;

        public static BombTagAgent Create(
            Transform parent,
            ArenaSim arena,
            SimCharacter character,
            BotPersonality botPersonality,
            ModelAsset fallbackModel,
            bool inferenceOnly)
        {
            var chosen = botPersonality ?? BotPersonality.Aggressive;
            var go = new GameObject($"Agent_{character.Index}_{chosen.DisplayTitle}_{character.Def.Id}");
            go.SetActive(false);
            go.transform.SetParent(parent, false);

            var bp = go.AddComponent<BehaviorParameters>();
            bp.BehaviorName = chosen.BehaviorName;
            bp.TeamId = 0;
            bp.BrainParameters.VectorObservationSize = ObservationSize;
            bp.BrainParameters.NumStackedVectorObservations = 1;
            bp.BrainParameters.ActionSpec = ActionSpec.MakeDiscrete(DiscreteBranchSizes);
            bp.UseChildSensors = false;
            bp.UseChildActuators = false;
            bp.InferenceDevice = InferenceDevice.Default;
            bp.Model = fallbackModel;
            bp.BehaviorType = inferenceOnly ? BehaviorType.InferenceOnly : BehaviorType.Default;

            var agent = go.AddComponent<BombTagAgent>();
            agent.MaxStep = 0;
            agent.Bind(arena, character, chosen);

            go.SetActive(true);
            return agent;
        }

        void Bind(ArenaSim arena, SimCharacter character, BotPersonality botPersonality)
        {
            sim = arena;
            self = character;
            personality = botPersonality;
            opponentOrder = new int[Mathf.Max(0, arena.Characters.Length - 1)];

            sim.Tagged += OnTagged;
            sim.AbilityCast += OnAbilityCast;
            sim.AbilityImpact += OnAbilityImpact;
            sim.AbilityHitVictim += OnAbilityHitVictim;
            sim.WallSpawned += OnWallSpawned;
            sim.RoundEnded += OnRoundEnded;
        }

        protected override void OnDisable()
        {
            if (sim != null)
            {
                sim.Tagged -= OnTagged;
                sim.AbilityCast -= OnAbilityCast;
                sim.AbilityImpact -= OnAbilityImpact;
                sim.AbilityHitVictim -= OnAbilityHitVictim;
                sim.WallSpawned -= OnWallSpawned;
                sim.RoundEnded -= OnRoundEnded;
            }
            base.OnDisable();
        }

        public override void OnEpisodeBegin()
        {
            prevTrackDist = -1f;
            prevHadBomb = self != null && self.HasBomb;
            stepsSinceDecision = 0;
        }

        /// <summary>Called once per FixedUpdate before Academy.EnvironmentStep().</summary>
        public void TickDecisionRequest()
        {
            if (sim == null || !sim.Live) return;
            if (stepsSinceDecision == 0)
                RequestDecision();
            stepsSinceDecision = (stepsSinceDecision + 1) % DecisionPeriod;
        }

        /// <summary>Called once per FixedUpdate after sim.Step() to apply personality-shaped rewards.</summary>
        public void StepShaping(float dt)
        {
            if (sim == null || !sim.Live || self == null) return;

            // Discourage corner camping or standing idle (unless stunned).
            bool inCorner = Mathf.Abs(self.Position.x) > Rules.ArenaHalfSize - 1.8f &&
                            Mathf.Abs(self.Position.y) > Rules.ArenaHalfSize - 1.8f;
            if (inCorner || (!self.IsStunned && self.Velocity.sqrMagnitude < 0.5f))
                AddReward(-0.05f * dt);

            // Reward Ghost wall-phasing counterplay (extra bonus for phasing through a player-spawned Wall).
            if (self.IsGhost)
            {
                if (sim.IsOverlappingTempWall(self.Position))
                    AddReward(0.70f * dt);
                else if (sim.IsOverlappingObstacle(self.Position))
                    AddReward(0.30f * dt);
            }

            if (self.HasBomb)
            {
                float urgency = 1f + (1f - sim.TimeFraction) * 0.75f;
                AddReward(-0.10f * urgency * dt);
                var target = FindNearestChaseTarget();
                float dist = target != null ? (target.Position - self.Position).magnitude : -1f;
                if (!self.IsStunned && prevHadBomb && prevTrackDist >= 0f && dist >= 0f)
                {
                    float delta = Mathf.Clamp((prevTrackDist - dist) * personality.ChaseScale * urgency, -0.18f, 0.18f);
                    AddReward(delta);
                }
                prevTrackDist = dist;
            }
            else
            {
                var holder = FindVisibleBombHolder();
                float dist = holder != null ? (holder.Position - self.Position).magnitude : -1f;

                // Strong danger penalty for hugging the bomb holder (stops bunching!).
                if (dist >= 0f && dist < 5.0f)
                    AddReward(personality.DangerPenaltyPerSec * dt);

                // Evade shaping out to 14u so runners spread out and kite across the arena.
                if (!prevHadBomb && prevTrackDist >= 0f && dist >= 0f && (dist < 14f || prevTrackDist < 14f))
                {
                    float delta = Mathf.Clamp((dist - prevTrackDist) * personality.EvadeScale, -0.16f, 0.16f);
                    AddReward(delta);
                }
                prevTrackDist = dist;
            }
            prevHadBomb = self.HasBomb;
        }

        public override void CollectObservations(VectorSensor sensor)
        {
            if (sim == null || self == null)
            {
                for (int i = 0; i < ObservationSize; i++) sensor.AddObservation(0f);
                return;
            }

            float half = Rules.ArenaHalfSize;
            float invHalf = 1f / half;
            float invSpan = 1f / (2f * half);
            float invSpeed = 1f / Rules.MaxSpeed;

            // 1. Self state (12 floats)
            sensor.AddObservation(self.Position.x * invHalf);
            sensor.AddObservation(self.Position.y * invHalf);
            sensor.AddObservation(self.Velocity.x * invSpeed);
            sensor.AddObservation(self.Velocity.y * invSpeed);
            sensor.AddObservation(self.Facing.x);
            sensor.AddObservation(self.Facing.y);
            sensor.AddObservation(self.HasBomb ? 1f : 0f);
            sensor.AddObservation(sim.TimeFraction);
            sensor.AddObservation(self.Def.TypeIndex == 0 ? 1f : 0f);
            sensor.AddObservation(self.Def.TypeIndex == 1 ? 1f : 0f);
            sensor.AddObservation(Rules.TagBackImmunity > 0f ? Mathf.Clamp01(self.ImmuneTime / Rules.TagBackImmunity) : 0f);
            sensor.AddObservation(self.IsDashing ? 1f : 0f);

            // 2. Primary target direction & distance (4 floats)
            SimCharacter primary = self.HasBomb ? FindNearestChaseTarget() : FindVisibleBombHolder();
            bool losBlocked = false;
            bool losBlockedByTempWall = false;
            if (primary != null)
            {
                Vector2 toPrimary = primary.Position - self.Position;
                float dist = toPrimary.magnitude;
                Vector2 dir = dist > 1e-4f ? toPrimary / dist : Vector2.zero;
                sensor.AddObservation(dir.x);
                sensor.AddObservation(dir.y);
                sensor.AddObservation(Mathf.Clamp01(dist * invSpan));
                sensor.AddObservation(1f);
                losBlocked = sim.IsLineBlocked(self.Position, primary.Position, out losBlockedByTempWall);
            }
            else
            {
                sensor.AddObservation(0f);
                sensor.AddObservation(0f);
                sensor.AddObservation(1f);
                sensor.AddObservation(0f);
            }

            // 3. Tactical counterplay cues (8 floats):
            //    LOS wall block (2) + primary stunned & enemy pull aura (2) + incoming projectile (4)
            sensor.AddObservation(losBlocked ? 1f : 0f);
            sensor.AddObservation(losBlockedByTempWall ? 1f : 0f);
            sensor.AddObservation(primary != null && primary.IsStunned ? 1f : 0f);
            sensor.AddObservation(sim.IsInsideEnemyPullAura(self) ? 1f : 0f);

            var proj = sim.FindNearestIncomingProjectile(self);
            if (proj != null)
            {
                Vector2 toProj = proj.Position - self.Position;
                float pDist = toProj.magnitude;
                Vector2 pDir = pDist > 1e-4f ? toProj / pDist : Vector2.zero;
                sensor.AddObservation(pDir.x);
                sensor.AddObservation(pDir.y);
                sensor.AddObservation(Mathf.Clamp01(pDist / 12f));
                sensor.AddObservation(1f);
            }
            else
            {
                sensor.AddObservation(0f);
                sensor.AddObservation(0f);
                sensor.AddObservation(1f);
                sensor.AddObservation(0f);
            }

            // 4. Cooldowns & status (7 floats)
            for (int i = 0; i < 3; i++)
                sensor.AddObservation(self.CooldownProgress(i));
            sensor.AddObservation(self.IsGhost ? 1f : 0f);
            sensor.AddObservation(self.IsBlind ? 1f : 0f);
            sensor.AddObservation(self.IsRooted ? 1f : 0f);
            sensor.AddObservation(self.IsSlowed ? self.SlowAmount : 0f);

            // 5. Opponents sorted by distance (3 x 7 = 21 floats)
            int count = FillSortedOpponents();
            for (int slot = 0; slot < 3; slot++)
            {
                if (slot >= count)
                {
                    for (int k = 0; k < 7; k++) sensor.AddObservation(0f);
                    continue;
                }

                var other = sim.Characters[opponentOrder[slot]];
                bool visible = self.CanSee(other);
                if (!visible)
                {
                    for (int k = 0; k < 7; k++) sensor.AddObservation(0f);
                    continue;
                }

                Vector2 delta = other.Position - self.Position;
                bool tagRelevant = self.HasBomb
                    ? ArenaSim.CanTag(self, other)
                    : (other.HasBomb && ArenaSim.CanTag(other, self));

                sensor.AddObservation(delta.x * invSpan);
                sensor.AddObservation(delta.y * invSpan);
                sensor.AddObservation(other.Velocity.x * invSpeed);
                sensor.AddObservation(other.Velocity.y * invSpeed);
                sensor.AddObservation(other.HasBomb ? 1f : 0f);
                sensor.AddObservation(tagRelevant ? 1f : 0f);
                sensor.AddObservation(1f);
            }

            // 6. 8 compass wall rays (8 floats)
            float maxRay = half * 1.4f;
            float invRay = 1f / maxRay;
            for (int i = 0; i < 8; i++)
            {
                Vector2 dir = Geometry.DirectionFromIndex(i + 1);
                float dist = Geometry.Raycast(self.Position, dir, maxRay, sim.Solids);
                sensor.AddObservation(Mathf.Clamp01(dist * invRay));
            }
        }

        public override void WriteDiscreteActionMask(IDiscreteActionMask actionMask)
        {
            if (self == null) return;
            for (int slot = 0; slot < 3; slot++)
            {
                var def = self.Def.Abilities[slot];
                bool canCast = self.AbilityReady(slot) &&
                               !(def.Kind == AbilityKind.Lurch && (self.IsRooted || self.IsDashing));
                actionMask.SetActionEnabled(1, slot + 1, canCast);
            }
        }

        public override void OnActionReceived(ActionBuffers actions)
        {
            if (self == null) return;
            var d = actions.DiscreteActions;
            Vector2 move = Geometry.DirectionFromIndex(d[0]);
            int abilityIdx = d[1];

            int slot = abilityIdx - 1;
            castLurchWhileSlowed = slot >= 0 && slot < self.Def.Abilities.Length &&
                                   self.Def.Abilities[slot].Kind == AbilityKind.Lurch && self.IsSlowed;

            self.Input = new SimInput
            {
                Move = move,
                Aim = move,
                Ability = slot
            };
        }

        public override void Heuristic(in ActionBuffers actionsOut)
        {
            var d = actionsOut.DiscreteActions;
            d[0] = UnityEngine.Random.Range(0, DiscreteBranchSizes[0]);
            d[1] = UnityEngine.Random.Range(0, DiscreteBranchSizes[1]);
        }

        void OnTagged(int fromIndex, int toIndex)
        {
            if (self == null) return;
            if (fromIndex == self.Index) AddReward(personality.PassBombReward);
            else if (toIndex == self.Index) AddReward(personality.ReceiveBombPenalty);
            prevTrackDist = -1f;
        }

        void OnAbilityCast(int casterIndex, int slot, bool ok)
        {
            if (!ok || self == null || casterIndex != self.Index) return;
            var kind = self.Def.Abilities[slot].Kind;

            if (kind == AbilityKind.Ghost)
            {
                var primary = self.HasBomb ? FindNearestChaseTarget() : FindVisibleBombHolder();
                if (!self.HasBomb && primary != null && (primary.Position - self.Position).sqrMagnitude < 25f)
                    AddReward(personality.GhostEscapeReward);
                else if (primary != null && sim.IsLineBlocked(self.Position, primary.Position, out bool byTempWall) && byTempWall)
                    AddReward(personality.CounterplayReward);
            }
            else if (kind == AbilityKind.Lurch)
            {
                // Unstoppable Lurch counterplay: breaking out of Slow or enemy Vortex pull aura!
                if (castLurchWhileSlowed || sim.IsInsideEnemyPullAura(self))
                    AddReward(personality.CounterplayReward);
                castLurchWhileSlowed = false;
            }
        }

        void OnWallSpawned(int ownerIndex, TempWall wall)
        {
            if (self == null || ownerIndex != self.Index) return;
            // Reward Whelm when its spawned Wall immediately blocks line-of-sight to the primary target/chaser!
            var primary = self.HasBomb ? FindNearestChaseTarget() : FindVisibleBombHolder();
            if (primary != null && sim.IsLineBlocked(self.Position, primary.Position, out bool byTempWall) && byTempWall)
                AddReward(personality.CounterplayReward);
        }

        void OnAbilityImpact(int casterIndex, AbilityKind kind, int affectedCount, Vector2 point)
        {
            if (self == null || casterIndex != self.Index || affectedCount <= 0) return;
            // Cap ability hit bonus at 1 target worth so clumping never farms extra points.
            AddReward(personality.AbilityHitReward);
        }

        void OnAbilityHitVictim(int victimIndex, AbilityKind kind)
        {
            if (self == null || victimIndex != self.Index) return;
            AddReward(personality.AbilityVictimPenalty);
        }

        void OnRoundEnded(int loserIndex)
        {
            if (self == null) return;
            int n = sim != null ? sim.Characters.Length : 4;
            if (n <= 2)
                AddReward(loserIndex == self.Index ? -2.0f : 2.0f);
            else
                AddReward(loserIndex == self.Index ? -3.0f : 1.0f);
            EndEpisode();
        }

        int FillSortedOpponents()
        {
            int n = 0;
            for (int i = 0; i < sim.Characters.Length; i++)
            {
                if (i == self.Index) continue;
                opponentOrder[n++] = i;
            }
            for (int i = 1; i < n; i++)
            {
                int key = opponentOrder[i];
                float keyDist = SortKey(key);
                int j = i - 1;
                while (j >= 0 && SortKey(opponentOrder[j]) > keyDist)
                {
                    opponentOrder[j + 1] = opponentOrder[j];
                    j--;
                }
                opponentOrder[j + 1] = key;
            }
            return n;
        }

        float SortKey(int index)
        {
            var other = sim.Characters[index];
            if (!self.CanSee(other)) return float.MaxValue;
            return (other.Position - self.Position).sqrMagnitude;
        }

        SimCharacter FindNearestChaseTarget()
        {
            SimCharacter best = null;
            float bestSq = float.MaxValue;
            for (int i = 0; i < sim.Characters.Length; i++)
            {
                var o = sim.Characters[i];
                if (o == self || !self.CanSee(o) || o.IsGhost) continue;
                if (self.ImmuneTime > 0f && self.ImmuneFrom == o.Index) continue;
                float sq = (o.Position - self.Position).sqrMagnitude;
                if (sq < bestSq) { bestSq = sq; best = o; }
            }
            return best;
        }

        SimCharacter FindVisibleBombHolder()
        {
            var holder = sim.BombHolder;
            if (holder == null || holder == self || !self.CanSee(holder)) return null;
            return holder;
        }
    }
}
