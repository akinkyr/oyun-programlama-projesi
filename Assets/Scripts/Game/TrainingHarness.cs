using System;
using System.Collections.Generic;
using Unity.InferenceEngine;
using Unity.MLAgents;
using UnityEngine;
using BombTag.AI;
using BombTag.Sim;

namespace BombTag.Game
{
    /// <summary>
    /// Runs parallel 1v1 Duel and 4-Player FFA <see cref="ArenaSim"/> environments in lockstep
    /// inside one Unity process. Supports selective training (<c>--train-only &lt;Personality&gt;</c>)
    /// where the chosen personality trains via PPO while the other personalities spar using their
    /// frozen <c>Assets/Resources/Models/*.onnx</c> policies.
    /// </summary>
    public sealed class TrainingHarness : MonoBehaviour
    {
        public const int DefaultArenaCount = 16;

        readonly List<ArenaSim> arenas = new List<ArenaSim>();
        readonly List<BombTagAgent> agents = new List<BombTagAgent>();
        ArenaView watchedView;
        bool running;

        public int ArenaCount => arenas.Count;
        public int AgentCount => agents.Count;
        public int CompletedRounds { get; private set; }

        public void StartParallelTraining(
            int arenaCount,
            bool renderFirstArena,
            ModelAsset fallbackModel,
            bool inferenceOnly,
            BotPersonality trainOnly = null)
        {
            StopTraining();
            arenaCount = Mathf.Clamp(arenaCount, 1, 64);

            // Load frozen ONNX sparring models for selective training if available.
            var frozenModels = new Dictionary<string, ModelAsset>();
            if (trainOnly != null)
            {
                for (int i = 0; i < BotPersonality.All.Length; i++)
                {
                    var p = BotPersonality.All[i];
                    if (p == trainOnly) continue;
                    var m = Resources.Load<ModelAsset>("Models/" + p.BehaviorName);
                    if (m != null) frozenModels[p.BehaviorName] = m;
                }
            }

            var agentsRoot = new GameObject("TrainingAgents").transform;
            agentsRoot.SetParent(transform, false);

            int baseSeed = Environment.TickCount;
            int duelCount = arenaCount;
            int ffaCount = Mathf.Max(1, arenaCount / 2);
            int totalArenas = duelCount + ffaCount;
            int trainingAgents = 0;
            int frozenAgents = 0;

            for (int a = 0; a < totalArenas; a++)
            {
                bool isDuel = a < duelCount;
                int players = isDuel ? 2 : Rules.PlayersPerArena;
                var sim = new ArenaSim(players, baseSeed + a * 997);

                for (int c = 0; c < sim.Characters.Length; c++)
                {
                    sim.Characters[c].Def = Roster.All[(a + c) % Roster.All.Length];
                }

                for (int c = 0; c < sim.Characters.Length; c++)
                {
                    BotPersonality personality;
                    ModelAsset modelForSlot = fallbackModel;
                    bool slotInferenceOnly = inferenceOnly;

                    if (trainOnly != null)
                    {
                        bool isTrainSlot = (c % 2 == 0) || frozenModels.Count == 0;
                        if (isTrainSlot)
                        {
                            personality = trainOnly;
                            modelForSlot = null;
                            slotInferenceOnly = false;
                            trainingAgents++;
                        }
                        else
                        {
                            personality = PickOtherPersonality(trainOnly, a + c);
                            if (frozenModels.TryGetValue(personality.BehaviorName, out var frozen))
                            {
                                modelForSlot = frozen;
                                slotInferenceOnly = true;
                                frozenAgents++;
                            }
                            else
                            {
                                // Fallback: keep Python focused strictly on trainOnly if sparring ONNX isn't built yet.
                                personality = trainOnly;
                                modelForSlot = null;
                                slotInferenceOnly = false;
                                trainingAgents++;
                            }
                        }
                    }
                    else
                    {
                        personality = BotPersonality.All[(a + c) % BotPersonality.All.Length];
                        trainingAgents++;
                    }

                    sim.Characters[c].DisplayName = personality.DisplayTitle + " (" + sim.Characters[c].Def.Name + ")";
                    var agent = BombTagAgent.Create(agentsRoot, sim, sim.Characters[c], personality, modelForSlot, slotInferenceOnly);
                    agents.Add(agent);
                }

                // Subscribe AFTER agents so every agent receives its terminal reward + EndEpisode()
                // before StartRound() resets the arena state.
                ArenaSim captured = sim;
                sim.RoundEnded += _ =>
                {
                    CompletedRounds++;
                    RandomiseKit(captured);
                    captured.StartRound(Rules.TrainingRoundDuration, randomSpawns: true);
                };

                sim.StartRound(Rules.TrainingRoundDuration, randomSpawns: true);
                arenas.Add(sim);
            }

            if (renderFirstArena && arenas.Count > 0)
            {
                var viewGo = new GameObject("WatchedArenaView");
                viewGo.transform.SetParent(transform, false);
                watchedView = viewGo.AddComponent<ArenaView>();
                watchedView.Bind(arenas[0]);
            }

            running = true;
            string modeDesc = trainOnly != null
                ? $"selective={trainOnly.BehaviorName} (training={trainingAgents}, frozenSparring={frozenAgents})"
                : $"all 3 personalities (agents={agents.Count})";
            Debug.Log($"[BombTag] TrainingHarness started: {arenas.Count} arenas, {modeDesc}.");
        }

        static BotPersonality PickOtherPersonality(BotPersonality excluded, int index)
        {
            int count = BotPersonality.All.Length;
            int offset = Mathf.Abs(index) % (count - 1);
            int seen = 0;
            for (int i = 0; i < count; i++)
            {
                if (BotPersonality.All[i] == excluded) continue;
                if (seen == offset) return BotPersonality.All[i];
                seen++;
            }
            return excluded;
        }

        public void StopTraining()
        {
            running = false;
            arenas.Clear();
            agents.Clear();
            watchedView = null;
            for (int i = transform.childCount - 1; i >= 0; i--)
                Destroy(transform.GetChild(i).gameObject);
            CompletedRounds = 0;
        }

        void FixedUpdate()
        {
            if (!running) return;

            for (int i = 0; i < agents.Count; i++)
                agents[i].TickDecisionRequest();

            Academy.Instance.EnvironmentStep();

            float dt = Time.fixedDeltaTime;
            for (int i = 0; i < arenas.Count; i++)
                arenas[i].Step(dt);

            for (int i = 0; i < agents.Count; i++)
                agents[i].StepShaping(dt);
        }

        static void RandomiseKit(ArenaSim sim)
        {
            for (int i = 0; i < sim.Characters.Length; i++)
                sim.Characters[i].Def = Roster.All[sim.RandomRange(0, Roster.All.Length)];
        }

        public static int ReadArenaCountFromArgs()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return DefaultArenaCount;
#else
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--arenas" && int.TryParse(args[i + 1], out int n) && n > 0)
                    return n;
            }
            return DefaultArenaCount;
#endif
        }

        public static BotPersonality ReadTrainOnlyFromArgs()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return null;
#else
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--train-only")
                    return BotPersonality.FindByName(args[i + 1]);
            }
            return null;
#endif
        }
    }
}
