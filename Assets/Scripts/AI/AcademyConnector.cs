using System;
using System.Reflection;
using Unity.MLAgents;
using Unity.MLAgents.SideChannels;
using UnityEngine;

namespace BombTag.AI
{
    /// <summary>
    /// Manages the ML-Agents <see cref="Academy"/> lifecycle for both external headless training
    /// and in-game live learning (Editor and Standalone builds).
    /// </summary>
    public static class AcademyConnector
    {
        public const int DefaultLivePort = 5004;
        const string ApiVersion = "1.5.0";
        const string PackageVersion = "4.2.0";
        static readonly Guid EngineConfigGuid = new Guid("e951342c-4f7e-11ea-b238-784f4387d1f7");

        /// <summary>True when Unity was launched by an external mlagents-learn process or headless CLI.</summary>
        public static bool LaunchedByExternalTrainer()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return false;
#else
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "-runTests", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(args[i], "-testPlatform", StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--mlagents-port" || args[i] == "--train-headless")
                    return true;
            }
            return Application.isBatchMode;
#endif
        }

        /// <summary>Disposes any existing Academy cleanly so a new session can reconnect.</summary>
        public static void ResetAcademy()
        {
            if (Academy.IsInitialized)
            {
                try { Academy.Instance.Dispose(); }
                catch (Exception ex) { Debug.LogWarning("[BombTag] Academy dispose warning: " + ex.Message); }
            }
        }

        /// <summary>
        /// Initializes the Academy and connects to an already-listening local mlagents-learn server
        /// on <paramref name="port"/>. Suppresses EngineConfigurationChannel when <paramref name="preserveWindow"/>
        /// is true so the trainer cannot resize the player's window or override Time.timeScale.
        /// </summary>
        public static bool ConnectToLocalTrainer(int port, bool preserveWindow)
        {
            ResetAcademy();

            var academy = Academy.Instance;
            academy.AutomaticSteppingEnabled = false;

            if (preserveWindow)
            {
                SuppressEngineConfigChannel();
                RestoreNormalClock();
            }

            if (academy.IsCommunicatorOn)
                return true;

            // Standalone builds return port=-1 from ReadPortFromArgs(), so attach RpcCommunicator directly.
            bool ok = AttachCommunicator(academy, port);
            if (preserveWindow) RestoreNormalClock();
            return ok;
        }

        public static void RestoreNormalClock()
        {
            Time.timeScale = 1f;
            Time.captureFramerate = 0;
            Application.targetFrameRate = -1;
            if (QualitySettings.names.Length > 1)
                QualitySettings.SetQualityLevel(1, true);
            QualitySettings.shadowDistance = 100f;
        }

        /// <summary>Initializes the Academy in local inference-only mode (no Python communicator).</summary>
        public static void PrepareInferenceOnly()
        {
            ResetAcademy();
            var academy = Academy.Instance;
            academy.AutomaticSteppingEnabled = false;
        }

        static void SuppressEngineConfigChannel()
        {
            var dummy = new NoOpChannel(EngineConfigGuid);
            SideChannelManager.UnregisterSideChannel(dummy);
            SideChannelManager.RegisterSideChannel(dummy);
        }

        static bool AttachCommunicator(Academy academy, int port)
        {
#if !UNITY_EDITOR && !UNITY_STANDALONE
            return false;   // ML-Agents has no gRPC trainer connection outside Editor/Standalone
#else
            try
            {
                var communicator = RpcCommunicator.Create();
                if (communicator == null) return false;

                var initParams = new CommunicatorInitParameters
                {
                    port = port,
                    unityCommunicationVersion = ApiVersion,
                    unityPackageVersion = PackageVersion,
                    name = "AcademySingleton",
                    CSharpCapabilities = new UnityRLCapabilities()
                };

                if (!communicator.Initialize(initParams, out var rlInit))
                {
                    communicator.Dispose();
                    return false;
                }

                var flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                var type = typeof(Academy);
                type.GetField("Communicator", flags)?.SetValue(academy, communicator);
                type.GetField("m_InferenceSeed", flags)?.SetValue(academy, rlInit.seed);
                type.GetField("m_NumAreas", flags)?.SetValue(academy, rlInit.numAreas);
                type.GetProperty("TrainerCapabilities", flags)?.SetValue(academy, rlInit.TrainerCapabilities);
                UnityEngine.Random.InitState(rlInit.seed);
                return academy.IsCommunicatorOn;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[BombTag] Direct communicator attach failed: " + ex.Message);
                return false;
            }
#endif
        }

        sealed class NoOpChannel : SideChannel
        {
            public NoOpChannel(Guid id) { ChannelId = id; }
            protected override void OnMessageReceived(IncomingMessage msg) { }
        }
    }
}
