using System;
using Unity.MLAgents;
using UnityEngine;
using BombTag.AI;
using BombTag.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace BombTag.Game
{
    /// <summary>
    /// Single runtime entry point. Press Play in any scene and the game initializes automatically.
    /// When launched by an external <c>mlagents-learn</c> process (<c>--mlagents-port</c> or batch mode),
    /// skips UI/rendering and immediately runs parallel arenas for maximum GPU training throughput.
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (IsRunningTests()) return;
            if (FindAnyObjectByType<GameBootstrap>() != null) return;
            var root = new GameObject("BombTagRuntime");
            var boot = root.AddComponent<GameBootstrap>();
            boot.Initialise();
        }

        static bool IsRunningTests()
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "-runTests", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(args[i], "-testPlatform", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
#endif
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (!string.IsNullOrEmpty(scene.name) &&
                scene.name.StartsWith("InitTestScene", StringComparison.Ordinal))
                return true;
            return GameObject.Find("Code-based tests runner") != null;
        }

        void Initialise()
        {
            Application.runInBackground = true;
            Time.fixedDeltaTime = 0.02f;

            if (AcademyConnector.LaunchedByExternalTrainer())
            {
                StartHeadlessTraining();
                return;
            }

            StartInteractiveApp();
        }

        void StartHeadlessTraining()
        {
            Debug.Log("[BombTag] External ML-Agents trainer detected — starting headless multi-arena training.");
            Academy.Instance.AutomaticSteppingEnabled = false;
            HideSceneRoots();

            int arenaCount = TrainingHarness.ReadArenaCountFromArgs();
            var trainOnly = TrainingHarness.ReadTrainOnlyFromArgs();
            var harnessGo = new GameObject("HeadlessTrainingHarness");
            harnessGo.transform.SetParent(transform, false);
            var harness = harnessGo.AddComponent<TrainingHarness>();
            harness.StartParallelTraining(arenaCount, renderFirstArena: false, fallbackModel: null, inferenceOnly: false, trainOnly: trainOnly);
        }

        void StartInteractiveApp()
        {
            if (QualitySettings.names.Length > 1)
                QualitySettings.SetQualityLevel(1, true);
            QualitySettings.shadowDistance = 100f;
            RenderSettings.fog = false;
            FpsCounter.Create(transform);

            SetupCamera();
            SetupLighting();
            HideSceneRoots();

            var launcherGo = new GameObject("TrainerLauncher");
            launcherGo.transform.SetParent(transform, false);
            var launcher = launcherGo.AddComponent<TrainerLauncher>();

            var matchGo = new GameObject("MatchManager");
            matchGo.transform.SetParent(transform, false);
            var match = matchGo.AddComponent<MatchManager>();
            match.Initialise(launcher);

            var hudGo = new GameObject("HudView");
            hudGo.transform.SetParent(transform, false);
            var hud = hudGo.AddComponent<HudView>();
            hud.Initialise(match);

            var pauseGo = new GameObject("PauseView");
            pauseGo.transform.SetParent(transform, false);
            var pause = pauseGo.AddComponent<PauseView>();
            pause.Initialise(match);

            var musicGo = new GameObject("RoundMusic");
            musicGo.transform.SetParent(transform, false);
            musicGo.AddComponent<RoundMusic>().Initialise(match);

            var menuGo = new GameObject("MenuView");
            menuGo.transform.SetParent(transform, false);
            var menu = menuGo.AddComponent<MenuView>();
            menu.Initialise(match);
        }

        void SetupCamera()
        {
            foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (c.transform.root != transform.root) c.enabled = false;
            foreach (var l in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (l.transform.root != transform.root) l.enabled = false;

            var go = new GameObject("Main Camera");
            go.tag = "MainCamera";
            go.transform.SetParent(transform, false);
            var cam = go.AddComponent<Camera>();
            go.AddComponent<AudioListener>();
            EnsureUrpCameraData(cam);

            cam.orthographic = false;
            cam.fieldOfView = 44f;
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 200f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.035f, 0.045f, 0.08f);
            cam.transform.position = new Vector3(0f, 22f, -16f);
            cam.transform.LookAt(new Vector3(0f, 0f, -0.5f));
        }

        void Update()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                bool f11 = kb.f11Key.wasPressedThisFrame;
                bool altEnter = (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed) && kb.enterKey.wasPressedThisFrame;
                if (f11 || altEnter)
                    ToggleFullscreen();
            }
#endif
        }

        public static void ToggleFullscreen() => UiHelpers.ToggleFullscreen();

        static void EnsureUrpCameraData(Camera cam)
        {
            var type = Type.GetType(
                "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
            if (type == null) return;
            var data = cam.GetComponent(type) ?? cam.gameObject.AddComponent(type);
            var prop = type.GetProperty("renderType");
            if (prop != null) prop.SetValue(data, Enum.Parse(prop.PropertyType, "Base"));
        }

        void SetupLighting()
        {
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.transform.root != transform.root) l.gameObject.SetActive(false);

            var go = new GameObject("Directional Light");
            go.transform.SetParent(transform, false);
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.45f;
            light.color = new Color(1f, 0.97f, 0.93f);
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.72f;
            // Steep key light keeps obstacle shadows short and readable from the top-down camera.
            go.transform.rotation = Quaternion.Euler(58f, -30f, 0f);
            // Arena gradient ambient: cool sky, neutral walls, dark ground bounce. The stadium spot lights
            // in Resources/Arena/Arena_Surroundings add the warm pools on the court.
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.42f, 0.48f, 0.62f);
            RenderSettings.ambientEquatorColor = new Color(0.30f, 0.32f, 0.40f);
            RenderSettings.ambientGroundColor = new Color(0.13f, 0.12f, 0.15f);
        }

        void HideSceneRoots()
        {
            var scene = gameObject.scene;
            var myRoot = transform.root.gameObject;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root == myRoot) continue;
                if (root.name == "Code-based tests runner") continue;
                if (root.GetComponentInChildren<GameBootstrap>(true) != null) continue;
                root.SetActive(false);
            }
        }
    }
}
