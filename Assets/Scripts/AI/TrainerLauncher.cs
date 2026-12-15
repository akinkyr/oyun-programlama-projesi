using System;
using System.Collections;
#if !UNITY_WEBGL || UNITY_EDITOR
using System.Diagnostics;
#endif
using System.IO;
using System.Text;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace BombTag.AI
{
    /// <summary>
    /// Spawns and manages the local <c>mlagents-learn</c> Python process for live in-game learning.
    /// Pre-trained mode uses <c>--initialize-from=BombTagPretrained</c> into a fresh run ID so the
    /// shipped pre-trained checkpoint is never overwritten. Untrained mode starts with fresh random
    /// weights. If Python/mlagents-learn is unavailable, reports fallback so the game can use ONNX.
    /// </summary>
    public sealed class TrainerLauncher : MonoBehaviour
    {
        public const string PretrainedRunId = "BombTagPretrained";
        const float StartupTimeoutSeconds = 30f;

#if !UNITY_WEBGL || UNITY_EDITOR
        Process process;
        volatile bool portListening;
        volatile bool processExited;
        readonly StringBuilder recentErrors = new StringBuilder();
        readonly object logLock = new object();

        public bool IsRunning => process != null && !process.HasExited;
#else
        public bool IsRunning => false;
#endif
        public string LastStatus { get; private set; } = "Idle";

        /// <summary>
        /// Launches <c>mlagents-learn</c> and connects <see cref="Unity.MLAgents.Academy"/>.
        /// Calls <paramref name="onComplete"/> with (connectedToTrainer, statusMessage).
        /// </summary>
        public void StartLiveTrainer(bool usePretrained, Action<bool, string> onComplete)
        {
            StopAllCoroutines();
            StopTrainer();
            StartCoroutine(StartRoutine(usePretrained, onComplete));
        }

        IEnumerator StartRoutine(bool usePretrained, Action<bool, string> onComplete)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            // Browsers can't launch the Python trainer: always play against the bundled ONNX models.
            LastStatus = "Web build - using local ONNX inference.";
            AcademyConnector.PrepareInferenceOnly();
            onComplete?.Invoke(false, LastStatus);
            yield break;
#else
            string mlDir = FindMLAgentsDir();
            string configPath = mlDir != null ? Path.Combine(mlDir, "live_play.yaml") : null;
            string exePath = FindMlAgentsExecutable(mlDir);

            if (string.IsNullOrEmpty(mlDir) || !File.Exists(configPath))
            {
                LastStatus = "MLAgents/live_play.yaml not found - using local ONNX inference.";
                Debug.LogWarning("[BombTag] " + LastStatus);
                AcademyConnector.PrepareInferenceOnly();
                onComplete?.Invoke(false, LastStatus);
                yield break;
            }

            if (string.IsNullOrEmpty(exePath))
            {
                LastStatus = "mlagents-learn not found - using local ONNX inference.";
                Debug.LogWarning("[BombTag] " + LastStatus);
                AcademyConnector.PrepareInferenceOnly();
                onComplete?.Invoke(false, LastStatus);
                yield break;
            }

            string resultsDir = Path.Combine(mlDir, "results");
            Directory.CreateDirectory(resultsDir);

            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string runId = (usePretrained ? "live_pretrained_" : "live_untrained_") + stamp;

            bool hasPretrainedCheckpoint = HasPretrainedCheckpoint(resultsDir);
            if (usePretrained && !hasPretrainedCheckpoint)
            {
                LastStatus = "No pre-trained checkpoint in MLAgents/results/BombTagPretrained - falling back to ONNX / fresh.";
                Debug.LogWarning("[BombTag] " + LastStatus);
            }

            var args = new StringBuilder();
            args.Append('"').Append(configPath).Append('"');
            args.Append(" --run-id=").Append(runId);
            args.Append(" --results-dir=\"").Append(resultsDir).Append('"');
            args.Append(" --force");
            args.Append(" --time-scale=1");
            args.Append(" --target-frame-rate=-1");
            if (usePretrained && hasPretrainedCheckpoint)
                args.Append(" --initialize-from=").Append(PretrainedRunId);

            portListening = false;
            processExited = false;
            lock (logLock) recentErrors.Clear();

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = args.ToString(),
                    WorkingDirectory = Path.GetDirectoryName(mlDir) ?? mlDir,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                psi.EnvironmentVariables["PYTHONUNBUFFERED"] = "1";

                process = new Process { StartInfo = psi, EnableRaisingEvents = true };
                process.OutputDataReceived += OnOutput;
                process.ErrorDataReceived += OnError;
                process.Exited += (_, __) => processExited = true;
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
            }
            catch (Exception ex)
            {
                LastStatus = "Failed to launch mlagents-learn (" + ex.Message + ") - using ONNX inference.";
                Debug.LogWarning("[BombTag] " + LastStatus);
                AcademyConnector.PrepareInferenceOnly();
                onComplete?.Invoke(false, LastStatus);
                yield break;
            }

            LastStatus = "Starting local ML-Agents trainer...";
            float elapsed = 0f;
            while (!portListening && !processExited && elapsed < StartupTimeoutSeconds)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            if (!portListening)
            {
                string err;
                lock (logLock) err = recentErrors.ToString().Trim();
                LastStatus = processExited
                    ? "mlagents-learn exited early - using ONNX inference."
                    : "Timed out waiting for mlagents-learn - using ONNX inference.";
                if (!string.IsNullOrEmpty(err))
                    Debug.LogWarning("[BombTag] " + LastStatus + "\n" + err);
                else
                    Debug.LogWarning("[BombTag] " + LastStatus);

                StopTrainer();
                AcademyConnector.PrepareInferenceOnly();
                onComplete?.Invoke(false, LastStatus);
                yield break;
            }

            // Brief pause so gRPC server finishes binding after logging "Listening on port".
            yield return new WaitForSecondsRealtime(0.25f);

            bool connected = AcademyConnector.ConnectToLocalTrainer(
                AcademyConnector.DefaultLivePort,
                preserveWindow: true);

            if (connected)
            {
                string mode = usePretrained && hasPretrainedCheckpoint ? "Pre-trained (Live Learning)" : "Untrained (Live Learning)";
                LastStatus = mode + " - connected to local ML-Agents trainer";
                Debug.Log("[BombTag] " + LastStatus + " (run-id: " + runId + ")");
                onComplete?.Invoke(true, LastStatus);
            }
            else
            {
                LastStatus = "Could not connect to mlagents-learn on port 5004 - using ONNX inference.";
                Debug.LogWarning("[BombTag] " + LastStatus);
                StopTrainer();
                AcademyConnector.PrepareInferenceOnly();
                onComplete?.Invoke(false, LastStatus);
            }
#endif
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        void OnOutput(object sender, DataReceivedEventArgs e)
        {
            if (string.IsNullOrEmpty(e.Data)) return;
            if (e.Data.IndexOf("Listening on port", StringComparison.OrdinalIgnoreCase) >= 0)
                portListening = true;
        }

        void OnError(object sender, DataReceivedEventArgs e)
        {
            if (string.IsNullOrEmpty(e.Data)) return;
            if (e.Data.IndexOf("Listening on port", StringComparison.OrdinalIgnoreCase) >= 0)
                portListening = true;
            lock (logLock)
            {
                if (recentErrors.Length < 2000) recentErrors.AppendLine(e.Data);
            }
        }
#endif

        public void StopTrainer()
        {
            AcademyConnector.ResetAcademy();

#if !UNITY_WEBGL || UNITY_EDITOR
            if (process == null) return;
            var p = process;
            process = null;
            try
            {
                if (!p.HasExited)
                {
                    // Academy.Dispose() sent status 400 to Python; give it a moment to save & exit.
                    if (!p.WaitForExit(1500))
                        p.Kill();
                }
            }
            catch (Exception) { }
            finally
            {
                try { p.Dispose(); } catch (Exception) { }
            }
#endif
        }

        void OnDestroy() => StopTrainer();
        void OnApplicationQuit() => StopTrainer();

        public static bool HasPretrainedCheckpoint(string resultsDir = null)
        {
            if (string.IsNullOrEmpty(resultsDir))
            {
                string mlDir = FindMLAgentsDir();
                if (string.IsNullOrEmpty(mlDir)) return false;
                resultsDir = Path.Combine(mlDir, "results");
            }
            for (int i = 0; i < BotPersonality.All.Length; i++)
            {
                string ckpt = Path.Combine(resultsDir, PretrainedRunId, BotPersonality.All[i].BehaviorName, "checkpoint.pt");
                if (File.Exists(ckpt)) return true;
            }
            return false;
        }

        public static string FindMLAgentsDir()
        {
            // Walk up to 5 parent directories from Application.dataPath to support Editor,
            // Linux/Windows players (<out>/BombTag_Data), and macOS .app bundles (<out>/BombTag.app/Contents).
            string dir = Application.dataPath;
            for (int depth = 0; depth < 5 && !string.IsNullOrEmpty(dir); depth++)
            {
                dir = Path.GetDirectoryName(dir);
                if (string.IsNullOrEmpty(dir)) break;
                string cand = Path.Combine(dir, "MLAgents");
                if (Directory.Exists(cand) && File.Exists(Path.Combine(cand, "live_play.yaml")))
                    return cand;
            }

            string[] fallbacks =
            {
                Path.Combine(Application.streamingAssetsPath, "MLAgents"),
                Path.GetFullPath("MLAgents")
            };
            for (int i = 0; i < fallbacks.Length; i++)
            {
                if (Directory.Exists(fallbacks[i]) && File.Exists(Path.Combine(fallbacks[i], "live_play.yaml")))
                    return fallbacks[i];
            }
            return null;
        }

        public static string FindMlAgentsExecutable(string mlDir)
        {
            string envOverride = Environment.GetEnvironmentVariable("BOMB_TAG_MLAGENTS");
            if (!string.IsNullOrEmpty(envOverride) && File.Exists(envOverride))
                return envOverride;

            bool isWin = Application.platform == RuntimePlatform.WindowsEditor ||
                         Application.platform == RuntimePlatform.WindowsPlayer;
            bool isMac = Application.platform == RuntimePlatform.OSXEditor ||
                         Application.platform == RuntimePlatform.OSXPlayer;
            string binName = isWin ? "mlagents-learn.exe" : "mlagents-learn";
            string venvSub = isWin ? Path.Combine(".venv", "Scripts", binName) : Path.Combine(".venv", "bin", binName);
            string venvWinSub = Path.Combine(".venv-win", "Scripts", binName);

            // Search upward from both mlDir's parent and Application.dataPath so standalone builds
            // under Builds/<folder>/ (including macOS .app bundles) still locate the repo's .venv.
            string[] startDirs =
            {
                !string.IsNullOrEmpty(mlDir) ? Path.GetDirectoryName(mlDir) : null,
                Application.dataPath
            };
            for (int s = 0; s < startDirs.Length; s++)
            {
                string dir = startDirs[s];
                for (int depth = 0; depth < 6 && !string.IsNullOrEmpty(dir); depth++)
                {
                    if (isWin)
                    {
                        string winVenv = Path.Combine(dir, venvWinSub);
                        if (File.Exists(winVenv)) return winVenv;
                        string mlWinVenv = Path.Combine(dir, "MLAgents", venvWinSub);
                        if (File.Exists(mlWinVenv)) return mlWinVenv;
                    }
                    string venv = Path.Combine(dir, venvSub);
                    if (File.Exists(venv)) return venv;
                    string mlVenv = Path.Combine(dir, "MLAgents", venvSub);
                    if (File.Exists(mlVenv)) return mlVenv;

                    dir = Path.GetDirectoryName(dir);
                }
            }

            // Fall back to searching PATH (plus common Homebrew / user bin paths on macOS where GUI apps strip PATH).
            string pathVar = Environment.GetEnvironmentVariable("PATH") ?? "";
            var dirs = new System.Collections.Generic.List<string>(pathVar.Split(Path.PathSeparator));
            if (isMac)
            {
                dirs.Add("/opt/homebrew/bin");
                dirs.Add("/usr/local/bin");
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(home))
                {
                    dirs.Add(Path.Combine(home, ".local", "bin"));
                    dirs.Add(Path.Combine(home, ".pyenv", "shims"));
                }
            }

            for (int i = 0; i < dirs.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(dirs[i])) continue;
                try
                {
                    string full = Path.Combine(dirs[i].Trim(), binName);
                    if (File.Exists(full)) return full;
                }
                catch (Exception) { }
            }
            return null;
        }
    }
}
