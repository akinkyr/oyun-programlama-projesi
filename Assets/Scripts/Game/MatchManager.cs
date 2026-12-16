using System;
using System.Collections;
using System.Collections.Generic;
using Unity.InferenceEngine;
using Unity.MLAgents;
using UnityEngine;
using BombTag.AI;
using BombTag.Sim;

namespace BombTag.Game
{
    public enum MatchState { Menu, StartingTrainer, Playing, RoundEnd, MatchEnd, ParallelTraining }

    /// <summary>
    /// Coordinates playable matches (1 human + 3 ML-Agents bots) and interactive multi-arena
    /// bot-vs-bot training, including automatic startup/shutdown of the local <c>mlagents-learn</c>
    /// trainer and ONNX fallback when Python is unavailable.
    /// </summary>
    public sealed class MatchManager : MonoBehaviour
    {
        public event Action<MatchState> StateChanged;
        public event Action<bool> PausedChanged;
        public event Action<string> StatusChanged;
        public event Action<int> RoundEnded;
        public event Action<SimCharacter> MatchWon;

        public MatchState State { get; private set; } = MatchState.Menu;
        public bool IsPaused { get; private set; }
        public bool CanPause => State == MatchState.Playing || State == MatchState.RoundEnd || State == MatchState.ParallelTraining;
        public string AiStatus { get; private set; } = "Idle";
        public ArenaSim CurrentSim { get; private set; }
        public SimCharacter HumanCharacter { get; private set; }
        public int CurrentRound { get; private set; }
        public int[] Scores { get; private set; } = new int[Rules.PlayersPerArena];
        public bool LastUsedPretrained { get; private set; }
        public int LastPlayerCharIndex { get; private set; }
        public bool LastIsDuel { get; private set; }
        public int LastDuelPersonalityIndex { get; private set; }
        public int LastDuelCharIndex { get; private set; }
        public int TrainingArenaCount => trainingHarness != null ? trainingHarness.ArenaCount : 0;
        public int TrainingAgentCount => trainingHarness != null ? trainingHarness.AgentCount : 0;

        TrainerLauncher trainerLauncher;
        TrainingHarness trainingHarness;
        ArenaView arenaView;
        readonly HumanInput humanInput = new HumanInput();
        readonly List<BombTagAgent> bots = new List<BombTagAgent>();
        GameObject matchRoot;
        readonly Dictionary<string, ModelAsset> fallbackModels = new Dictionary<string, ModelAsset>();
        bool connectedToTrainer;
        float prePauseTimeScale = 1f;

        public void Initialise(TrainerLauncher launcher)
        {
            trainerLauncher = launcher;
            for (int i = 0; i < BotPersonality.All.Length; i++)
            {
                string name = BotPersonality.All[i].BehaviorName;
                var model = Resources.Load<ModelAsset>("Models/" + name);
                if (model != null) fallbackModels[name] = model;
            }

            var harnessGo = new GameObject("TrainingHarness");
            harnessGo.transform.SetParent(transform, false);
            trainingHarness = harnessGo.AddComponent<TrainingHarness>();
        }

        public bool HasBundledOnnx => fallbackModels.Count > 0;

        ModelAsset GetFallbackModel(BotPersonality personality)
        {
            if (personality != null && fallbackModels.TryGetValue(personality.BehaviorName, out var m))
                return m;
            foreach (var kv in fallbackModels) return kv.Value;
            return null;
        }

        public void StartPlayableMatch(
            int playerCharacterIndex,
            bool usePretrained,
            bool isDuel = false,
            int duelPersonalityIndex = 0,
            int duelOpponentCharIndex = 0)
        {
            SetPaused(false);
            StopAllCoroutines();
            ClearMatchObjects();
            trainingHarness.StopTraining();
            Time.timeScale = 1f;

            LastPlayerCharIndex = Mathf.Clamp(playerCharacterIndex, 0, Roster.All.Length - 1);
            LastUsedPretrained = usePretrained;
            LastIsDuel = isDuel;
            LastDuelPersonalityIndex = Mathf.Clamp(duelPersonalityIndex, 0, BotPersonality.All.Length - 1);
            LastDuelCharIndex = Mathf.Clamp(duelOpponentCharIndex, 0, Roster.All.Length - 1);

            SetState(MatchState.StartingTrainer);
            SetStatus(usePretrained
                ? "Starting local ML-Agents trainer (Pre-trained)..."
                : "Starting local ML-Agents trainer (Untrained)...");

            trainerLauncher.StartLiveTrainer(usePretrained, (connected, status) =>
            {
                AcademyConnector.RestoreNormalClock();
                connectedToTrainer = connected;
                if (!connected)
                {
                    if (HasBundledOnnx && usePretrained)
                        SetStatus("ONNX Inference Fallback (Pre-trained) - local mlagents-learn not found");
                    else if (HasBundledOnnx && !usePretrained)
                        SetStatus("Python mlagents-learn not found - untrained live learning needs .venv (running random fallback)");
                    else
                        SetStatus("No local mlagents-learn or ONNX found - running random fallback");
                }
                else
                {
                    SetStatus(status);
                }

                BuildPlayableMatch(LastPlayerCharIndex, usePretrained, LastIsDuel, LastDuelPersonalityIndex, LastDuelCharIndex);
            });
        }

        public void StartWatchTraining(bool usePretrained, int arenaCount = 16)
        {
            SetPaused(false);
            StopAllCoroutines();
            ClearMatchObjects();
            trainingHarness.StopTraining();
            LastUsedPretrained = usePretrained;

            SetState(MatchState.StartingTrainer);
            SetStatus("Starting local ML-Agents trainer for " + arenaCount + " parallel arenas...");

            trainerLauncher.StartLiveTrainer(usePretrained, (connected, status) =>
            {
                AcademyConnector.RestoreNormalClock();
                connectedToTrainer = connected;
                bool inferenceOnly = !connected && HasBundledOnnx && usePretrained;
                if (!connected)
                    SetStatus("mlagents-learn not found - watching " + (inferenceOnly ? "ONNX inference" : "random") + " bots");
                else
                    SetStatus(status + " (" + arenaCount + " parallel arenas)");

                Time.timeScale = connected ? 4f : 2f;
                trainingHarness.StartParallelTraining(arenaCount, renderFirstArena: true, GetFallbackModel(BotPersonality.Aggressive), inferenceOnly);
                SetState(MatchState.ParallelTraining);
            });
        }

        void BuildPlayableMatch(
            int playerCharIndex,
            bool usePretrained,
            bool isDuel,
            int duelPersonalityIndex,
            int duelCharIndex)
        {
            matchRoot = new GameObject("MatchRoot");
            matchRoot.transform.SetParent(transform, false);

            int playerCount = isDuel ? 2 : Rules.PlayersPerArena;
            Scores = new int[playerCount];
            CurrentSim = new ArenaSim(playerCount, Environment.TickCount);
            CurrentSim.RoundEnded += OnPlayableRoundEnded;

            // Bot slots: the selected enemy (character + personality) is always bot 1. In 4-player mode the other
            // bots take the remaining personalities in random order, with random characters.
            int personalities = BotPersonality.All.Length;
            int chosenPersonality = duelPersonalityIndex % personalities;
            var rng = new System.Random();
            var otherPersonalities = new List<int>();
            for (int k = 0; k < personalities; k++) if (k != chosenPersonality) otherPersonalities.Add(k);
            for (int k = otherPersonalities.Count - 1; k > 0; k--)
            {
                int j = rng.Next(k + 1);
                (otherPersonalities[k], otherPersonalities[j]) = (otherPersonalities[j], otherPersonalities[k]);
            }
            var botPersonality = new int[playerCount];
            var botCharacter = new int[playerCount];
            for (int i = 1; i < playerCount; i++)
            {
                bool featured = isDuel || i == 1;
                botPersonality[i] = featured || otherPersonalities.Count == 0
                    ? chosenPersonality
                    : otherPersonalities[(i - 2) % otherPersonalities.Count];
                botCharacter[i] = featured ? duelCharIndex % Roster.All.Length : rng.Next(Roster.All.Length);
            }

            for (int i = 0; i < CurrentSim.Characters.Length; i++)
            {
                var c = CurrentSim.Characters[i];
                c.IsHuman = (i == 0);
                if (c.IsHuman)
                {
                    c.Def = Roster.All[playerCharIndex % Roster.All.Length];
                    c.DisplayName = "Player (" + c.Def.Name + ")";
                }
                else
                {
                    var p = BotPersonality.All[botPersonality[i]];
                    c.Def = Roster.All[botCharacter[i]];
                    c.DisplayName = p.DisplayTitle + " (" + c.Def.Name + ")";
                }
            }
            HumanCharacter = CurrentSim.Characters[0];

            bool inferenceOnly = !connectedToTrainer && usePretrained && HasBundledOnnx;
            bool forceRandom = !connectedToTrainer && !inferenceOnly;

            bots.Clear();
            for (int i = 1; i < CurrentSim.Characters.Length; i++)
            {
                var personality = BotPersonality.All[botPersonality[i]];
                var agent = BombTagAgent.Create(
                    matchRoot.transform,
                    CurrentSim,
                    CurrentSim.Characters[i],
                    personality,
                    inferenceOnly ? GetFallbackModel(personality) : null,
                    inferenceOnly);

                if (forceRandom)
                {
                    var bp = agent.GetComponent<Unity.MLAgents.Policies.BehaviorParameters>();
                    if (bp != null) bp.BehaviorType = Unity.MLAgents.Policies.BehaviorType.HeuristicOnly;
                }
                bots.Add(agent);
            }

            var viewGo = new GameObject("ArenaView");
            viewGo.transform.SetParent(matchRoot.transform, false);
            arenaView = viewGo.AddComponent<ArenaView>();
            arenaView.AudioEnabled = true;
            arenaView.Bind(CurrentSim);

            Array.Clear(Scores, 0, Scores.Length);
            CurrentRound = 0;
            StartNextRound();
        }

        void StartNextRound()
        {
            CurrentRound++;
            humanInput.Reset();
            CurrentSim.StartRound(Rules.PlayRoundDuration, randomSpawns: false);
            if (arenaView != null) arenaView.ResetForNewRound();
            SetState(MatchState.Playing);
        }

        public void TogglePause()
        {
            if (IsPaused) SetPaused(false);
            else if (CanPause) SetPaused(true);
        }

        public void SetPaused(bool paused)
        {
            if (paused && !CanPause) return;
            if (IsPaused == paused) return;

            if (paused)
            {
                prePauseTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
                IsPaused = true;
                Time.timeScale = 0f;
                AudioListener.pause = true;
                humanInput.Reset();
            }
            else
            {
                IsPaused = false;
                Time.timeScale = prePauseTimeScale > 0f ? prePauseTimeScale : 1f;
                AudioListener.pause = false;
                humanInput.Reset();
            }
            PausedChanged?.Invoke(IsPaused);
        }

        public void ReplayMatch()
        {
            if (CurrentSim == null) return;
            bool wasMidRound = CurrentSim.Live;
            SetPaused(false);
            Time.timeScale = 1f;
            StopAllCoroutines();
            if (wasMidRound)
            {
                for (int i = 0; i < bots.Count; i++)
                    if (bots[i] != null) bots[i].EndEpisode();
            }
            Array.Clear(Scores, 0, Scores.Length);
            CurrentRound = 0;
            StartNextRound();
        }

        public void ReturnToMenu()
        {
            SetPaused(false);
            StopAllCoroutines();
            Time.timeScale = 1f;
            trainingHarness.StopTraining();
            ClearMatchObjects();
            trainerLauncher.StopTrainer();
            connectedToTrainer = false;
            SetStatus("Idle");
            SetState(MatchState.Menu);
        }

        void OnDestroy()
        {
            AudioListener.pause = false;
            Time.timeScale = 1f;
        }

        void ClearMatchObjects()
        {
            if (CurrentSim != null)
            {
                CurrentSim.RoundEnded -= OnPlayableRoundEnded;
                CurrentSim.Stop();
                CurrentSim = null;
            }
            HumanCharacter = null;
            bots.Clear();
            arenaView = null;
            if (matchRoot != null)
            {
                Destroy(matchRoot);
                matchRoot = null;
            }
        }

        void Update()
        {
            if (IsPaused) return;

            if (State == MatchState.Playing)
            {
                if (Time.timeScale != 1f) Time.timeScale = 1f;
                if (HumanCharacter != null)
                    humanInput.SampleUpdate(HumanCharacter);
            }
        }

        void FixedUpdate()
        {
            if (IsPaused || State != MatchState.Playing || CurrentSim == null || !CurrentSim.Live) return;

            if (HumanCharacter != null)
                HumanCharacter.Input = humanInput.ConsumeForFixedStep();

            for (int i = 0; i < bots.Count; i++)
                bots[i].TickDecisionRequest();

            Academy.Instance.EnvironmentStep();

            float dt = Time.fixedDeltaTime;
            CurrentSim.Step(dt);

            for (int i = 0; i < bots.Count; i++)
                bots[i].StepShaping(dt);
        }

        void OnPlayableRoundEnded(int loserIndex)
        {
            if (State != MatchState.Playing) return;
            for (int i = 0; i < Scores.Length; i++)
                if (i != loserIndex) Scores[i]++;

            SetState(MatchState.RoundEnd);
            RoundEnded?.Invoke(loserIndex);
            StartCoroutine(AfterRoundRoutine());
        }

        IEnumerator AfterRoundRoutine()
        {
            float elapsed = 0f;
            while (elapsed < 2.5f)
            {
                if (!IsPaused) elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            var leader = GetLeader();
            if (CurrentRound < Rules.RoundsPerMatch || leader == null)
            {
                StartNextRound();
                yield break;
            }
            SetPaused(false);
            SetState(MatchState.MatchEnd);
            MatchWon?.Invoke(leader);
        }

        public SimCharacter GetLeader()
        {
            if (CurrentSim == null) return null;
            int best = int.MinValue;
            SimCharacter winner = null;
            bool tie = false;
            for (int i = 0; i < CurrentSim.Characters.Length; i++)
            {
                int s = Scores[i];
                if (s > best) { best = s; winner = CurrentSim.Characters[i]; tie = false; }
                else if (s == best) tie = true;
            }
            return tie ? null : winner;
        }

        void SetState(MatchState next)
        {
            State = next;
            StateChanged?.Invoke(next);
        }

        void SetStatus(string msg)
        {
            AiStatus = msg;
            StatusChanged?.Invoke(msg);
        }
    }
}
